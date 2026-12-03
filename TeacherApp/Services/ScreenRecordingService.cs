using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Shared.Utilities;

namespace TeacherApp.Services;

public class ScreenRecordingService : IDisposable
{
	public static readonly TimeSpan MaxRecordingDuration = TimeSpan.FromHours(1.0);

	public const long MinDiskSpaceToStartBytes = 1073741824L;

	public const long MinDiskSpaceEmergencyStopBytes = 524288000L;

	private bool _isRecording;

	private bool _isTimeLimitReached;

	private bool _isLowDiskSpaceStopped;

	private string? _currentMp4Path;

	private DateTime _startTime;

	private Process? _ffmpegProcess;

	private StreamWriter? _ffmpegStdin;

	private DispatcherTimer? _durationTimer;

	private readonly object _syncLock = new object();

	private readonly StringBuilder _stderrBuffer = new StringBuilder();

	private Task? _finishTask;

	private const int DESKTOPHORZRES = 118;

	private const int DESKTOPVERTRES = 117;

	public bool IsRecording => _isRecording;

	public bool IsTimeLimitReached => _isTimeLimitReached;

	public bool IsLowDiskSpaceStopped => _isLowDiskSpaceStopped;

	public string? CurrentMp4Path => _currentMp4Path;

	public TimeSpan ElapsedDuration
	{
		get
		{
			if (!_isRecording)
			{
				return TimeSpan.Zero;
			}
			return DateTime.Now - _startTime;
		}
	}

	public event Action<bool>? OnRecordingStateChanged;

	public event Action<string>? OnDurationTick;

	public event Action<bool, string, string?>? OnRecordingFinished;

	public ScreenRecordingService()
	{
		if (Application.Current == null)
		{
			return;
		}
		_durationTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_durationTimer.Tick += delegate
		{
			if (_isRecording)
			{
				TimeSpan timeSpan = DateTime.Now - _startTime;
				if (timeSpan >= MaxRecordingDuration)
				{
					_isTimeLimitReached = true;
					string obj = $"{(int)MaxRecordingDuration.TotalMinutes:D2}:00";
					this.OnDurationTick?.Invoke(obj);
					SimpleLogger.Info($"教师端录屏时长已达最长限制({MaxRecordingDuration.TotalMinutes}分钟)，自动停止录制并保存。");
					StopRecording();
				}
				else
				{
					if (timeSpan.Seconds % 5 == 0 && !string.IsNullOrEmpty(_currentMp4Path))
					{
						long availableFreeSpace = GetAvailableFreeSpace(_currentMp4Path);
						if (availableFreeSpace < 524288000)
						{
							_isLowDiskSpaceStopped = true;
							double value = (double)availableFreeSpace / 1048576.0;
							SimpleLogger.Warn($"磁盘剩余空间仅剩 {value:F1} MB（低于安全阈值 500 MB），触发紧急自动停止录屏。");
							StopRecording();
							return;
						}
					}
					string obj2 = $"{(int)timeSpan.TotalMinutes:D2}:{timeSpan.Seconds:D2}";
					this.OnDurationTick?.Invoke(obj2);
				}
			}
		};
	}

	public bool StartRecording(string sessionName = "教师广播")
	{
		lock (_syncLock)
		{
			if (_isRecording)
			{
				return false;
			}
			_isTimeLimitReached = false;
			_isLowDiskSpaceStopped = false;
			string text = FindFfmpeg();
			if (text == null)
			{
				SimpleLogger.Warn("未找到 ffmpeg.exe，无法启动录屏");
				this.OnRecordingFinished?.Invoke(arg1: false, string.Empty, "未找到 FFmpeg 工具。请确保安装目录附带 ffmpeg.exe 或将其加入系统环境变量。");
				return false;
			}
			string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "课堂录像");
			if (!Directory.Exists(text2))
			{
				Directory.CreateDirectory(text2);
			}
			long availableFreeSpace = GetAvailableFreeSpace(text2);
			if (availableFreeSpace < 1073741824)
			{
				double value = (double)availableFreeSpace / 1048576.0;
				string text3 = $"系统磁盘可用空间仅剩 {value:F1} MB（不足 1 GB），无法开始录屏。请先清理磁盘空间。";
				SimpleLogger.Warn(text3);
				this.OnRecordingFinished?.Invoke(arg1: false, string.Empty, text3);
				return false;
			}
			string value2 = string.Join("_", sessionName.Split(Path.GetInvalidFileNameChars()));
			string path = $"{value2}_{DateTime.Now:yyyyMMdd_HHmmss}.mp4";
			string text4 = Path.Combine(text2, path);
			if (File.Exists(text4))
			{
				path = $"{value2}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 4)}.mp4";
				text4 = Path.Combine(text2, path);
			}
			_currentMp4Path = text4;
			try
			{
				(int Width, int Height) primaryScreenPhysicalResolution = GetPrimaryScreenPhysicalResolution();
				int item = primaryScreenPhysicalResolution.Width;
				int item2 = primaryScreenPhysicalResolution.Height;
				int num = Math.Max(800, item);
				int num2 = Math.Max(600, item2);
				num = num / 2 * 2;
				num2 = num2 / 2 * 2;
				string arguments = $"-y -nostats -loglevel error -f gdigrab -framerate 15 -offset_x 0 -offset_y 0 -video_size {num}x{num2} -draw_mouse 1 -i desktop -vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" -c:v libx264 -crf 28 -preset veryfast -pix_fmt yuv420p -movflags +faststart -an \"{_currentMp4Path}\"";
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
					SimpleLogger.Error("启动 FFmpeg 录屏进程失败");
					this.OnRecordingFinished?.Invoke(arg1: false, _currentMp4Path, "无法启动 FFmpeg 录屏进程");
					return false;
				}
				_ffmpegProcess = process;
				_ffmpegStdin = process.StandardInput;
				_startTime = DateTime.Now;
				_isRecording = true;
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
				_durationTimer?.Start();
				this.OnRecordingStateChanged?.Invoke(obj: true);
				this.OnDurationTick?.Invoke("00:00");
				SimpleLogger.Info("教师端本地全流式录屏已开始: " + _currentMp4Path);
				return true;
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("开始录制屏幕失败", ex);
				CleanupProcess();
				this.OnRecordingFinished?.Invoke(arg1: false, _currentMp4Path ?? string.Empty, ex.Message);
				return false;
			}
		}
	}

	public void StopRecording()
	{
		Process process;
		StreamWriter stdin;
		string mp4Path;
		lock (_syncLock)
		{
			if (!_isRecording)
			{
				return;
			}
			_isRecording = false;
			_durationTimer?.Stop();
			process = _ffmpegProcess;
			stdin = _ffmpegStdin;
			mp4Path = _currentMp4Path;
			_ffmpegProcess = null;
			_ffmpegStdin = null;
			this.OnRecordingStateChanged?.Invoke(obj: false);
		}
		_finishTask = Task.Run(delegate
		{
			FinishRecording(process, stdin, mp4Path);
		});
	}

	private void FinishRecording(Process? process, StreamWriter? stdin, string? mp4Path)
	{
		string text = null;
		bool flag = false;
		try
		{
			if (stdin != null && process != null && !process.HasExited)
			{
				try
				{
					stdin.WriteLine("q");
					stdin.Flush();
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
					text = _stderrBuffer.ToString();
				}
				flag = (process.ExitCode == 0 || File.Exists(mp4Path)) && !string.IsNullOrEmpty(mp4Path) && File.Exists(mp4Path) && new FileInfo(mp4Path).Length > 1024;
			}
			SimpleLogger.Info($"教师端录像已结束: 成功={flag}, 路径={mp4Path}");
			if (mp4Path != null)
			{
				this.OnRecordingFinished?.Invoke(flag, mp4Path, flag ? null : ("FFmpeg退出异常: " + text));
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("停止录屏处理异常", ex);
			if (mp4Path != null)
			{
				this.OnRecordingFinished?.Invoke(arg1: false, mp4Path, ex.Message);
			}
		}
		finally
		{
			process?.Dispose();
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
	}

	public static List<RecordingFileInfo> GetRecordings()
	{
		List<RecordingFileInfo> list = new List<RecordingFileInfo>();
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "课堂录像");
		if (!Directory.Exists(path))
		{
			return list;
		}
		try
		{
			foreach (FileInfo item in from f in Directory.GetFiles(path, "*.mp4")
				select new FileInfo(f) into f
				orderby f.CreationTime descending
				select f)
			{
				list.Add(new RecordingFileInfo
				{
					Name = Path.GetFileNameWithoutExtension(item.Name),
					FilePath = item.FullName,
					CreatedTime = item.CreationTime,
					FileSizeBytes = item.Length
				});
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("获取录像列表失败", ex);
		}
		return list;
	}

	public static string? FindFfmpeg()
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
				process.WaitForExit(3000);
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

	public static long GetAvailableFreeSpace(string path)
	{
		try
		{
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(path));
			if (!string.IsNullOrEmpty(pathRoot))
			{
				DriveInfo driveInfo = new DriveInfo(pathRoot);
				if (driveInfo.IsReady)
				{
					return driveInfo.AvailableFreeSpace;
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("获取磁盘剩余空间失败(" + path + "): " + ex.Message);
		}
		return long.MaxValue;
	}

	[DllImport("gdi32.dll")]
	private static extern int GetDeviceCaps(nint hdc, int nIndex);

	[DllImport("user32.dll")]
	private static extern nint GetDC(nint hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint hWnd, nint hDC);

	public static (int Width, int Height) GetPrimaryScreenPhysicalResolution()
	{
		try
		{
			nint dC = GetDC(IntPtr.Zero);
			if (dC != IntPtr.Zero)
			{
				try
				{
					int deviceCaps = GetDeviceCaps(dC, 118);
					int deviceCaps2 = GetDeviceCaps(dC, 117);
					if (deviceCaps > 0 && deviceCaps2 > 0)
					{
						return (Width: deviceCaps, Height: deviceCaps2);
					}
				}
				finally
				{
					ReleaseDC(IntPtr.Zero, dC);
				}
			}
		}
		catch
		{
		}
		int val = (int)SystemParameters.PrimaryScreenWidth;
		int val2 = (int)SystemParameters.PrimaryScreenHeight;
		return (Width: Math.Max(800, val), Height: Math.Max(600, val2));
	}

	public void Dispose()
	{
		StopRecording();
		_durationTimer?.Stop();
		try
		{
			_finishTask?.Wait(2500);
		}
		catch
		{
		}
	}
}
