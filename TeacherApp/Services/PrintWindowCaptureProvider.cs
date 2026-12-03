using System;
using System.Runtime.InteropServices;
using Shared.Utilities;

namespace TeacherApp.Services;

public class PrintWindowCaptureProvider : ICaptureProvider, IDisposable
{
	private struct POINT
	{
		public int X;

		public int Y;
	}

	private struct CURSORINFO
	{
		public uint cbSize;

		public uint flags;

		public nint hCursor;

		public POINT ptScreenPos;
	}

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct BITMAPINFOHEADER
	{
		public uint biSize;

		public int biWidth;

		public int biHeight;

		public ushort biPlanes;

		public ushort biBitCount;

		public uint biCompression;

		public uint biSizeImage;

		public int biXPelsPerMeter;

		public int biYPelsPerMeter;

		public uint biClrUsed;

		public uint biClrImportant;
	}

	private struct BITMAPINFO
	{
		public BITMAPINFOHEADER bmiHeader;

		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 1)]
		public uint[] bmiColors;
	}

	private const uint CURSOR_SHOWING = 1u;

	private const uint DI_NORMAL = 3u;

	private const uint PW_RENDERFULLCONTENT = 2u;

	private const uint DIB_RGB_COLORS = 0u;

	private readonly nint _windowHandle;

	private byte[]? _frameBuffer;

	private GCHandle _pinnedHandle;

	public string Name => "PrintWindow(PW_RENDERFULLCONTENT)";

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out RECT rect);

	[DllImport("user32.dll")]
	private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

	[DllImport("user32.dll")]
	private static extern nint GetDC(nint hwnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint hwnd, nint hdc);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleBitmap(nint hdc, int w, int h);

	[DllImport("gdi32.dll")]
	private static extern nint SelectObject(nint hdc, nint hobj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hobj);

	[DllImport("gdi32.dll")]
	private static extern int GetDIBits(nint hdc, nint hbm, uint start, uint lines, nint bits, ref BITMAPINFO bmi, uint usage);

	[DllImport("user32.dll")]
	private static extern bool GetCursorInfo(ref CURSORINFO ci);

	[DllImport("user32.dll")]
	private static extern bool DrawIconEx(nint hdc, int x, int y, nint hIcon, int cx, int cy, uint istepIfAniCur, nint hbrFlickerFreeDraw, uint diFlags);

	public PrintWindowCaptureProvider(nint windowHandle)
	{
		_windowHandle = windowHandle;
	}

	public bool Initialize(int adapterIndex = 0, int outputIndex = 0)
	{
		if (!IsWindow(_windowHandle))
		{
			SimpleLogger.Warn("PrintWindowCaptureProvider: 目标窗口句柄无效");
			return false;
		}
		SimpleLogger.Info($"PrintWindow 采集器初始化成功 (HWND=0x{_windowHandle:X})");
		return true;
	}

	public bool CaptureFrame(out nint buffer, out int size, out int width, out int height, int timeoutMs = 100)
	{
		buffer = IntPtr.Zero;
		size = 0;
		width = 0;
		height = 0;
		if (!IsWindow(_windowHandle))
		{
			return false;
		}
		if (!GetWindowRect(_windowHandle, out var rect))
		{
			return false;
		}
		width = rect.Right - rect.Left;
		height = rect.Bottom - rect.Top;
		if (width <= 0 || height <= 0)
		{
			return false;
		}
		nint dC = GetDC(IntPtr.Zero);
		nint hdc = CreateCompatibleDC(dC);
		nint num = CreateCompatibleBitmap(dC, width, height);
		nint hobj = SelectObject(hdc, num);
		try
		{
			bool flag = PrintWindow(_windowHandle, hdc, 2u);
			if (!flag)
			{
				flag = PrintWindow(_windowHandle, hdc, 0u);
			}
			if (!flag)
			{
				return false;
			}
			DrawCursorOnDC(hdc, rect);
			int num2 = width * height * 4;
			EnsureBuffer(num2);
			BITMAPINFO bmi = new BITMAPINFO
			{
				bmiHeader = new BITMAPINFOHEADER
				{
					biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
					biWidth = width,
					biHeight = -height,
					biPlanes = 1,
					biBitCount = 32,
					biCompression = 0u
				},
				bmiColors = new uint[1]
			};
			if (GetDIBits(hdc, num, 0u, (uint)height, _pinnedHandle.AddrOfPinnedObject(), ref bmi, 0u) <= 0)
			{
				return false;
			}
			Span<byte> span = new Span<byte>(_frameBuffer, 0, num2);
			for (int i = 3; i < num2; i += 4)
			{
				span[i] = byte.MaxValue;
			}
			buffer = _pinnedHandle.AddrOfPinnedObject();
			size = num2;
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("PrintWindow 采集异常: " + ex.Message);
			return false;
		}
		finally
		{
			SelectObject(hdc, hobj);
			DeleteObject(num);
			DeleteDC(hdc);
			ReleaseDC(IntPtr.Zero, dC);
		}
	}

	private static void DrawCursorOnDC(nint hdc, RECT winRect)
	{
		try
		{
			CURSORINFO ci = new CURSORINFO
			{
				cbSize = (uint)Marshal.SizeOf<CURSORINFO>()
			};
			if (GetCursorInfo(ref ci) && (ci.flags & 1) != 0 && ci.hCursor != IntPtr.Zero)
			{
				int num = ci.ptScreenPos.X - winRect.Left;
				int num2 = ci.ptScreenPos.Y - winRect.Top;
				int num3 = winRect.Right - winRect.Left;
				int num4 = winRect.Bottom - winRect.Top;
				if (num >= -32 && num2 >= -32 && num <= num3 + 32 && num2 <= num4 + 32)
				{
					DrawIconEx(hdc, num, num2, ci.hCursor, 0, 0, 0u, IntPtr.Zero, 3u);
				}
			}
		}
		catch
		{
		}
	}

	public bool CaptureFrameWithCrop(out nint buffer, out int size, out int width, out int height, int cropX, int cropY, int cropW, int cropH, int timeoutMs = 100)
	{
		return CaptureFrame(out buffer, out size, out width, out height, timeoutMs);
	}

	private void EnsureBuffer(int dataSize)
	{
		if (_frameBuffer == null || _frameBuffer.Length < dataSize)
		{
			if (_pinnedHandle.IsAllocated)
			{
				_pinnedHandle.Free();
			}
			_frameBuffer = new byte[dataSize];
			_pinnedHandle = GCHandle.Alloc(_frameBuffer, GCHandleType.Pinned);
		}
	}

	public void Cleanup()
	{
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
