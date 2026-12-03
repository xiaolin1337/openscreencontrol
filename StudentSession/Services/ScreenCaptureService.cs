using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Shared.Utilities;

namespace StudentAgent.Services;

public static class ScreenCaptureService
{
	private struct CURSORINFO
	{
		public int cbSize;

		public int flags;

		public nint hCursor;

		public POINT ptScreenPos;
	}

	private struct POINT
	{
		public int x;

		public int y;
	}

	private struct ICONINFO
	{
		public bool fIcon;

		public int xHotspot;

		public int yHotspot;

		public nint hbmMask;

		public nint hbmColor;
	}

	private const int SM_CXSCREEN = 0;

	private const int SM_CYSCREEN = 1;

	private const int CURSOR_SHOWING = 1;

	private const uint DI_NORMAL = 3u;

	private static bool _nativeAvailable;

	private static bool _nativeChecked;

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll")]
	private static extern bool GetCursorInfo(ref CURSORINFO pci);

	[DllImport("user32.dll")]
	private static extern bool DrawIconEx(nint hdc, int xLeft, int yTop, nint hIcon, int cxWidth, int cyHeight, uint istepIfAniCur, nint hbrFlickerFreeDraw, uint diFlags);

	[DllImport("user32.dll")]
	private static extern bool GetIconInfo(nint hIcon, out ICONINFO piconinfo);

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(nint hIcon);

	[DllImport("user32.dll")]
	private static extern nint CopyIcon(nint hIcon);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);

	[DllImport("ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern bool NativeCaptureScreenAsJpeg(int quality, double scale, out nint outBuffer, out int outSize, out int outWidth, out int outHeight);

	[DllImport("ScreenCapture.dll", CallingConvention = CallingConvention.Cdecl)]
	private static extern void NativeFreeBuffer(nint buffer);

	public static (string ImageData, int Width, int Height) CaptureScreen(int quality = 30, double scale = 0.25)
	{
		if (_nativeAvailable)
		{
			try
			{
				(string, int, int) result = CaptureScreenNative(quality, scale);
				if (!string.IsNullOrEmpty(result.Item1))
				{
					return result;
				}
			}
			catch (DllNotFoundException)
			{
				_nativeAvailable = false;
				if (!_nativeChecked)
				{
					SimpleLogger.Info("NativeCaster DLL 不可用，使用托管 GDI+ 截屏");
					_nativeChecked = true;
				}
			}
			catch (Exception ex2)
			{
				_nativeAvailable = false;
				if (!_nativeChecked)
				{
					SimpleLogger.Warn("NativeCaster 调用失败: " + ex2.Message + "，永久回退 GDI+");
					_nativeChecked = true;
				}
			}
		}
		return CaptureScreenManaged(quality, scale);
	}

	private static (string ImageData, int Width, int Height) CaptureScreenNative(int quality, double scale)
	{
		if (NativeCaptureScreenAsJpeg(quality, scale, out var outBuffer, out var outSize, out var outWidth, out var outHeight))
		{
			try
			{
				byte[] array = new byte[outSize];
				Marshal.Copy(outBuffer, array, 0, outSize);
				return (ImageData: Convert.ToBase64String(array), Width: outWidth, Height: outHeight);
			}
			finally
			{
				NativeFreeBuffer(outBuffer);
			}
		}
		return (ImageData: string.Empty, Width: 0, Height: 0);
	}

	private static (string ImageData, int Width, int Height) CaptureScreenManaged(int quality, double scale)
	{
		try
		{
			int num = GetSystemMetrics(0);
			int num2 = GetSystemMetrics(1);
			if (num == 0 || num2 == 0)
			{
				num = 1920;
				num2 = 1080;
			}
			using Bitmap image = new Bitmap(num, num2, PixelFormat.Format32bppArgb);
			using (Graphics graphics = Graphics.FromImage(image))
			{
				graphics.CopyFromScreen(0, 0, 0, 0, new Size(num, num2), CopyPixelOperation.SourceCopy);
				try
				{
					CURSORINFO pci = new CURSORINFO
					{
						cbSize = Marshal.SizeOf<CURSORINFO>()
					};
					if (GetCursorInfo(ref pci) && (pci.flags & 1) != 0)
					{
						nint num3 = CopyIcon(pci.hCursor);
						if (num3 != IntPtr.Zero)
						{
							if (GetIconInfo(num3, out var piconinfo))
							{
								try
								{
									nint hdc = graphics.GetHdc();
									try
									{
										DrawIconEx(hdc, pci.ptScreenPos.x - piconinfo.xHotspot, pci.ptScreenPos.y - piconinfo.yHotspot, num3, 0, 0, 0u, IntPtr.Zero, 3u);
									}
									finally
									{
										graphics.ReleaseHdc(hdc);
									}
								}
								finally
								{
									if (piconinfo.hbmMask != IntPtr.Zero)
									{
										DeleteObject(piconinfo.hbmMask);
									}
									if (piconinfo.hbmColor != IntPtr.Zero)
									{
										DeleteObject(piconinfo.hbmColor);
									}
								}
							}
							DestroyIcon(num3);
						}
					}
				}
				catch
				{
				}
			}
			int width = (int)((double)num * scale);
			int height = (int)((double)num2 * scale);
			using Bitmap bitmap = new Bitmap(width, height);
			using (Graphics graphics2 = Graphics.FromImage(bitmap))
			{
				graphics2.InterpolationMode = InterpolationMode.Low;
				graphics2.CompositingQuality = CompositingQuality.HighSpeed;
				graphics2.SmoothingMode = SmoothingMode.HighSpeed;
				graphics2.DrawImage(image, 0, 0, width, height);
			}
			using MemoryStream memoryStream = new MemoryStream();
			ImageCodecInfo jpegCodec = GetJpegCodec();
			if (jpegCodec != null)
			{
				EncoderParameters encoderParameters = new EncoderParameters(1);
				encoderParameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
				bitmap.Save(memoryStream, jpegCodec, encoderParameters);
			}
			else
			{
				bitmap.Save(memoryStream, ImageFormat.Jpeg);
			}
			return (ImageData: Convert.ToBase64String(memoryStream.ToArray()), Width: num, Height: num2);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("屏幕截图失败", ex);
			return (ImageData: string.Empty, Width: 0, Height: 0);
		}
	}

	private static ImageCodecInfo? GetJpegCodec()
	{
		ImageCodecInfo[] imageDecoders = ImageCodecInfo.GetImageDecoders();
		foreach (ImageCodecInfo imageCodecInfo in imageDecoders)
		{
			if (imageCodecInfo.FormatID == ImageFormat.Jpeg.Guid)
			{
				return imageCodecInfo;
			}
		}
		return null;
	}
}
