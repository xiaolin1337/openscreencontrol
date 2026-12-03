using System;
using System.Runtime.InteropServices;

namespace TeacherApp.Services;

public class DxgiCaptureProvider : ICaptureProvider, IDisposable
{
	private bool _initialized;

	public string Name => "DXGI Desktop Duplication";

	[DllImport("NativeCaster/ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern bool DxgiInitialize(int adapterIndex, int outputIndex);

	[DllImport("NativeCaster/ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern bool DxgiCaptureFrame(out nint outBuffer, out int outSize, out int outWidth, out int outHeight, int timeoutMs);

	[DllImport("NativeCaster/ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern bool DxgiCaptureFrameWithCrop(out nint outBuffer, out int outSize, out int outWidth, out int outHeight, int timeoutMs, int cropX, int cropY, int cropW, int cropH);

	[DllImport("NativeCaster/ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern void DxgiCleanup();

	public bool Initialize(int adapterIndex = 0, int outputIndex = 0)
	{
		_initialized = DxgiInitialize(adapterIndex, outputIndex);
		return _initialized;
	}

	public bool CaptureFrame(out nint buffer, out int size, out int width, out int height, int timeoutMs = 100)
	{
		buffer = IntPtr.Zero;
		size = 0;
		width = 0;
		height = 0;
		if (!_initialized)
		{
			return false;
		}
		return DxgiCaptureFrame(out buffer, out size, out width, out height, timeoutMs);
	}

	public bool CaptureFrameWithCrop(out nint buffer, out int size, out int width, out int height, int cropX, int cropY, int cropW, int cropH, int timeoutMs = 100)
	{
		buffer = IntPtr.Zero;
		size = 0;
		width = 0;
		height = 0;
		if (!_initialized)
		{
			return false;
		}
		return DxgiCaptureFrameWithCrop(out buffer, out size, out width, out height, timeoutMs, cropX, cropY, cropW, cropH);
	}

	public void Cleanup()
	{
		if (_initialized)
		{
			DxgiCleanup();
			_initialized = false;
		}
	}

	public void Dispose()
	{
		Cleanup();
	}
}
