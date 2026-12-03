using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Shared.Utilities;

namespace StudentAgent.Services;

public class ScreenRecordingService : IDisposable
{
	private readonly record struct RecordingFrame(BitmapSource? Bitmap, byte[]? Pixels, byte[]? JpegData, int Width, int Height);

	private string? _mp4Path;

	private int _frameCount;

	private bool _isRecording;

	private DateTime _startTime;

	private readonly object _syncRoot = new object();

	private Channel<RecordingFrame>? _frameChannel;

	private Task? _frameConsumerTask;

	private Process? _ffmpegProcess;

	private Stream? _ffmpegStdin;

	private CancellationTokenSource? _cts;

	private readonly StringBuilder _stderrBuffer = new StringBuilder();

	public bool IsRecording => _isRecording;

	public string? RecordingPath => _mp4Path;

	public event Action<bool, string, string?>? OnMp4Generated;

	public bool StartRecording(string sessionName)
	{
		lock (_syncRoot)
		{
			if (_isRecording)
			{
				return true;
			}
			string text = FindFfmpeg();
			if (text == null)
			{
				SimpleLogger.Warn("未找到ffmpeg，无法开始流式录屏");
				this.OnMp4Generated?.Invoke(arg1: false, string.Empty, "未找到 ffmpeg.exe。请确保安装包附带的 ffmpeg 存在，或将其加入系统 PATH。");
				return false;
			}
			string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "课堂录像");
			if (!Directory.Exists(text2))
			{
				Directory.CreateDirectory(text2);
			}
			string value = string.Join("_", sessionName.Split(Path.GetInvalidFileNameChars()));
			_mp4Path = Path.Combine(text2, $"{value}_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
			try
			{
				string arguments = "-y -nostats -loglevel error -use_wallclock_as_timestamps 1 -f image2pipe -vcodec mjpeg -framerate 15 -i - -vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" -c:v libx264 -crf 28 -preset veryfast -pix_fmt yuv420p -an \"" + _mp4Path + "\"";
				Process process = Process.Start(new ProcessStartInfo
				{
					FileName = text,
					Arguments = arguments,
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardInput = true,
					RedirectStandardError = true
				});
				if (process == null)
				{
					SimpleLogger.Error("启动 FFmpeg 录屏管道失败");
					this.OnMp4Generated?.Invoke(arg1: false, _mp4Path, "无法启动 FFmpeg 进程");
					return false;
				}
				_ffmpegProcess = process;
				_ffmpegStdin = process.StandardInput.BaseStream;
				_frameCount = 0;
				_startTime = DateTime.Now;
				_cts = new CancellationTokenSource();
				_stderrBuffer.Clear();
				process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
				{
					if (e.Data != null)
					{
						lock (_stderrBuffer)
						{
							if (_stderrBuffer.Length < 4096)
							{
								_stderrBuffer.AppendLine(e.Data);
							}
						}
					}
				};
				process.BeginErrorReadLine();
				_frameChannel = Channel.CreateBounded<RecordingFrame>(new BoundedChannelOptions(15)
				{
					SingleReader = true,
					SingleWriter = false,
					FullMode = BoundedChannelFullMode.Wait
				});
				_frameConsumerTask = Task.Run(() => ConsumeFramesAsync(_frameChannel.Reader, _ffmpegStdin, _cts.Token));
				_isRecording = true;
				SimpleLogger.Info("课堂内存流式录屏已开始: " + _mp4Path);
				return true;
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("开始录屏发生异常", ex);
				CleanupProcess();
				this.OnMp4Generated?.Invoke(arg1: false, _mp4Path ?? string.Empty, ex.Message);
				return false;
			}
		}
	}

	public void SaveFrame(byte[] jpegData, int width, int height)
	{
		lock (_syncRoot)
		{
			if (_isRecording && _frameChannel != null)
			{
				_frameChannel.Writer.TryWrite(new RecordingFrame(null, null, jpegData, width, height));
			}
		}
	}

	public bool TryQueueFrame(BitmapSource bitmap, byte[] pixels, int width, int height)
	{
		lock (_syncRoot)
		{
			if (!_isRecording || _frameChannel == null)
			{
				return false;
			}
			return _frameChannel.Writer.TryWrite(new RecordingFrame(bitmap, pixels, null, width, height));
		}
	}

	private async Task ConsumeFramesAsync(ChannelReader<RecordingFrame> reader, Stream stdin, CancellationToken ct)
	{
		_ = 2;
		try
		{
			await foreach (RecordingFrame frame in reader.ReadAllAsync(ct))
			{
				try
				{
					byte[] array = frame.JpegData;
					if (array == null && frame.Bitmap != null)
					{
						JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
						{
							QualityLevel = 80
						};
						jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(frame.Bitmap));
						using MemoryStream memoryStream = new MemoryStream();
						jpegBitmapEncoder.Save(memoryStream);
						array = memoryStream.ToArray();
					}
					if (array != null && array.Length != 0)
					{
						await stdin.WriteAsync(array, 0, array.Length, ct);
						_frameCount++;
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("录像帧管道写入失败", ex2);
				}
				finally
				{
					if (frame.Pixels != null)
					{
						ArrayPool<byte>.Shared.Return(frame.Pixels);
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex4)
		{
			SimpleLogger.Error("录屏消费线程异常退出", ex4);
		}
	}

	public void StopRecording()
	{
		Channel<RecordingFrame> frameChannel;
		Task frameConsumerTask;
		Process ffmpegProcess;
		Stream ffmpegStdin;
		string mp4Path;
		int frameCount;
		lock (_syncRoot)
		{
			if (!_isRecording)
			{
				return;
			}
			_isRecording = false;
			frameChannel = _frameChannel;
			frameConsumerTask = _frameConsumerTask;
			ffmpegProcess = _ffmpegProcess;
			ffmpegStdin = _ffmpegStdin;
			mp4Path = _mp4Path;
			frameCount = _frameCount;
			_frameChannel = null;
			_frameConsumerTask = null;
			_ffmpegProcess = null;
			_ffmpegStdin = null;
			frameChannel?.Writer.TryComplete();
		}
		FinishRecordingAsync(ffmpegProcess, ffmpegStdin, frameConsumerTask, frameChannel, mp4Path, frameCount);
	}

	private async Task FinishRecordingAsync(Process? process, Stream? stdin, Task? frameConsumerTask, Channel<RecordingFrame>? frameChannel, string? mp4Path, int frameCount)
	{
		string stderr = null;
		bool success = false;
		try
		{
			if (frameConsumerTask != null)
			{
				await Task.WhenAny(frameConsumerTask, Task.Delay(3000));
			}
			if (frameChannel != null)
			{
				RecordingFrame item;
				while (frameChannel.Reader.TryRead(out item))
				{
					if (item.Pixels != null)
					{
						ArrayPool<byte>.Shared.Return(item.Pixels);
					}
				}
			}
			if (_frameCount < 5)
			{
				SimpleLogger.Warn($"[ScreenRecording] 录制帧数过少 ({_frameCount} 帧)，未达到合成标准，自动取消");
				try
				{
					stdin?.Close();
				}
				catch
				{
				}
				if (process != null && !process.HasExited)
				{
					try
					{
						process.Kill();
					}
					catch
					{
					}
				}
				try
				{
					if (!string.IsNullOrEmpty(mp4Path) && File.Exists(mp4Path))
					{
						File.Delete(mp4Path);
					}
				}
				catch
				{
				}
				this.OnMp4Generated?.Invoke(arg1: false, mp4Path ?? string.Empty, "录制时间过短（写入帧数不足），已自动取消");
				return;
			}
			if (stdin != null)
			{
				try
				{
					await stdin.FlushAsync();
					stdin.Close();
				}
				catch
				{
				}
			}
			if (process != null)
			{
				if (!process.WaitForExit(10000))
				{
					try
					{
						process.Kill();
					}
					catch
					{
					}
				}
				lock (_stderrBuffer)
				{
					stderr = _stderrBuffer.ToString();
				}
				success = process.ExitCode == 0 && !string.IsNullOrEmpty(mp4Path) && File.Exists(mp4Path);
			}
			SimpleLogger.Info($"课堂录制完成: {frameCount} 帧, 成功={success}, 路径={mp4Path}");
			if (mp4Path != null)
			{
				this.OnMp4Generated?.Invoke(success, mp4Path, success ? null : ("FFmpeg退出码异常: " + stderr));
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("完成录屏封包异常", ex);
			if (mp4Path != null)
			{
				this.OnMp4Generated?.Invoke(arg1: false, mp4Path, ex.Message);
			}
		}
		finally
		{
			process?.Dispose();
			_cts?.Dispose();
			_cts = null;
		}
	}

	private void CleanupProcess()
	{
		try
		{
			_ffmpegStdin?.Close();
		}
		catch
		{
		}
		_ffmpegStdin = null;
		try
		{
			if (_ffmpegProcess != null && !_ffmpegProcess.HasExited)
			{
				_ffmpegProcess.Kill();
			}
		}
		catch
		{
		}
		_ffmpegProcess?.Dispose();
		_ffmpegProcess = null;
		_cts?.Dispose();
		_cts = null;
	}

	private static string? FindFfmpeg()
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
			for (int i = 0; i < 6; i++)
			{
				if (directoryInfo == null)
				{
					break;
				}
				string text = Path.Combine(directoryInfo.FullName, "ffmpeg.exe");
				if (File.Exists(text))
				{
					return text;
				}
				string text2 = Path.Combine(directoryInfo.FullName, "ffmpeg", "ffmpeg.exe");
				if (File.Exists(text2))
				{
					return text2;
				}
				string text3 = Path.Combine(directoryInfo.FullName, "Student", "ffmpeg", "ffmpeg.exe");
				if (File.Exists(text3))
				{
					return text3;
				}
				string text4 = Path.Combine(directoryInfo.FullName, "ScreenBroadcastSDK", "deps", "ffmpeg-master-latest-win64-gpl-shared", "bin", "ffmpeg.exe");
				if (File.Exists(text4))
				{
					return text4;
				}
				directoryInfo = directoryInfo.Parent;
			}
		}
		catch
		{
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = "ffmpeg",
				Arguments = "-version",
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process != null)
			{
				process.WaitForExit(5000);
				if (process.ExitCode == 0)
				{
					return "ffmpeg";
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public void Dispose()
	{
		StopRecording();
	}
}
