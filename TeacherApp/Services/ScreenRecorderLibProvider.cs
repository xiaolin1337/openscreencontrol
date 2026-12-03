using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using ScreenRecorderLib;
using Shared.Utilities;

namespace TeacherApp.Services;

public class ScreenRecorderLibProvider : ICaptureProvider, IDisposable
{
	private Recorder? _recorder;

	private nint _windowHandle;

	private byte[]? _frameBuffer;

	private GCHandle _pinnedHandle;

	private bool _initialized;

	public string Name
	{
		get
		{
			if (_windowHandle == IntPtr.Zero)
			{
				return "ScreenRecorderLib (WGC Display)";
			}
			return "ScreenRecorderLib (WGC Window)";
		}
	}

	public ScreenRecorderLibProvider(nint windowHandle = 0)
	{
		_windowHandle = windowHandle;
	}

	public bool Initialize(int adapterIndex = 0, int outputIndex = 0)
	{
		try
		{
			Cleanup();
			SourceOptions sourceOptions = new SourceOptions();
			if (_windowHandle != IntPtr.Zero)
			{
				sourceOptions.RecordingSources.Add(new WindowRecordingSource(_windowHandle)
				{
					IsCursorCaptureEnabled = true
				});
			}
			else
			{
				DisplayRecordingSource mainMonitor = DisplayRecordingSource.MainMonitor;
				mainMonitor.IsCursorCaptureEnabled = true;
				mainMonitor.RecorderApi = RecorderApi.DesktopDuplication;
				sourceOptions.RecordingSources.Add(mainMonitor);
			}
			RecorderOptions options = new RecorderOptions
			{
				SourceOptions = sourceOptions,
				OutputOptions = new OutputOptions
				{
					RecorderMode = RecorderMode.Screenshot
				},
				MouseOptions = new MouseOptions
				{
					IsMousePointerEnabled = true
				},
				SnapshotOptions = new SnapshotOptions
				{
					SnapshotFormat = ScreenRecorderLib.ImageFormat.BMP
				}
			};
			_recorder = Recorder.CreateRecorder(options);
			_initialized = true;
			SimpleLogger.Info("ScreenRecorderLib 采集器初始化成功: " + Name);
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("ScreenRecorderLib 初始化失败: " + ex.Message);
			return false;
		}
	}

	public bool CaptureFrame(out nint buffer, out int size, out int width, out int height, int timeoutMs = 100)
	{
		return CaptureInternal(out buffer, out size, out width, out height, 0, 0, 0, 0);
	}

	public bool CaptureFrameWithCrop(out nint buffer, out int size, out int width, out int height, int cropX, int cropY, int cropW, int cropH, int timeoutMs = 100)
	{
		return CaptureInternal(out buffer, out size, out width, out height, cropX, cropY, cropW, cropH);
	}

	private bool CaptureInternal(out nint buffer, out int size, out int width, out int height, int cropX, int cropY, int cropW, int cropH)
	{
		buffer = IntPtr.Zero;
		size = 0;
		width = 0;
		height = 0;
		if (_recorder == null || !_initialized)
		{
			return false;
		}
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			if (!_recorder.TakeSnapshot(memoryStream) || memoryStream.Length == 0L)
			{
				return false;
			}
			memoryStream.Position = 0L;
			using Bitmap bitmap = new Bitmap(memoryStream);
			Bitmap bitmap2 = null;
			Bitmap bitmap3 = bitmap;
			if (cropW > 0 && cropH > 0)
			{
				int num = Math.Clamp(cropX, 0, bitmap.Width - 1);
				int num2 = Math.Clamp(cropY, 0, bitmap.Height - 1);
				int num3 = Math.Min(cropW, bitmap.Width - num);
				int num4 = Math.Min(cropH, bitmap.Height - num2);
				if (num3 <= 0 || num4 <= 0)
				{
					return false;
				}
				bitmap2 = bitmap.Clone(new Rectangle(num, num2, num3, num4), PixelFormat.Format32bppArgb);
				bitmap3 = bitmap2;
			}
			int width2 = bitmap3.Width;
			int height2 = bitmap3.Height;
			int num5 = width2 * height2 * 4;
			BitmapData bitmapData = bitmap3.LockBits(new Rectangle(0, 0, width2, height2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			if (_frameBuffer == null || _frameBuffer.Length < num5)
			{
				if (_pinnedHandle.IsAllocated)
				{
					_pinnedHandle.Free();
				}
				_frameBuffer = new byte[num5];
				_pinnedHandle = GCHandle.Alloc(_frameBuffer, GCHandleType.Pinned);
			}
			int num6 = width2 * 4;
			for (int i = 0; i < height2; i++)
			{
				Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, _frameBuffer, i * num6, num6);
			}
			bitmap3.UnlockBits(bitmapData);
			bitmap2?.Dispose();
			buffer = _pinnedHandle.AddrOfPinnedObject();
			size = num5;
			width = width2;
			height = height2;
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Debug("ScreenRecorderLib 采集失败: " + ex.Message);
			return false;
		}
	}

	public void Cleanup()
	{
		_recorder?.Dispose();
		_recorder = null;
		_initialized = false;
		if (_pinnedHandle.IsAllocated)
		{
			_pinnedHandle.Free();
		}
		_frameBuffer = null;
	}

	public void Dispose()
	{
		Cleanup();
	}
}
