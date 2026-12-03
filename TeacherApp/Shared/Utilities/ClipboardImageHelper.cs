using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shared.Utilities;

public static class ClipboardImageHelper
{
	private static readonly string[] ImageExtensions = new string[6] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

	public static (BitmapSource? bitmap, string? base64) TryGetImageFromClipboard()
	{
		try
		{
			BitmapSource bitmapSource = null;
			if (Clipboard.ContainsImage())
			{
				bitmapSource = Clipboard.GetImage();
			}
			if (bitmapSource == null && Clipboard.ContainsFileDropList())
			{
				StringEnumerator enumerator = Clipboard.GetFileDropList().GetEnumerator();
				try
				{
					while (enumerator.MoveNext())
					{
						string current = enumerator.Current;
						if (!string.IsNullOrWhiteSpace(current) && File.Exists(current))
						{
							string value = Path.GetExtension(current).ToLowerInvariant();
							if (ImageExtensions.Contains(value))
							{
								BitmapImage bitmapImage = new BitmapImage();
								bitmapImage.BeginInit();
								bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
								bitmapImage.UriSource = new Uri(current, UriKind.Absolute);
								bitmapImage.EndInit();
								bitmapImage.Freeze();
								bitmapSource = bitmapImage;
								break;
							}
						}
					}
				}
				finally
				{
					if (enumerator is IDisposable disposable)
					{
						disposable.Dispose();
					}
				}
			}
			if (bitmapSource == null)
			{
				return (bitmap: null, base64: null);
			}
			int pixelWidth = bitmapSource.PixelWidth;
			int pixelHeight = bitmapSource.PixelHeight;
			if (pixelWidth <= 0 || pixelHeight <= 0)
			{
				return (bitmap: null, base64: null);
			}
			BitmapSource source = bitmapSource;
			int num = Math.Max(pixelWidth, pixelHeight);
			if (num > 1920)
			{
				double num2 = 1920.0 / (double)num;
				ScaleTransform newTransform = new ScaleTransform(num2, num2);
				TransformedBitmap transformedBitmap = new TransformedBitmap(bitmapSource, newTransform);
				transformedBitmap.Freeze();
				source = transformedBitmap;
			}
			JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
			{
				QualityLevel = 75
			};
			jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(source));
			using MemoryStream memoryStream = new MemoryStream();
			jpegBitmapEncoder.Save(memoryStream);
			byte[] array = memoryStream.ToArray();
			string item = Convert.ToBase64String(array);
			BitmapImage bitmapImage2 = new BitmapImage();
			using (MemoryStream streamSource = new MemoryStream(array))
			{
				bitmapImage2.BeginInit();
				bitmapImage2.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage2.StreamSource = streamSource;
				bitmapImage2.EndInit();
				bitmapImage2.Freeze();
			}
			return (bitmap: bitmapImage2, base64: item);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("从剪贴板读取图片失败: " + ex.Message);
			return (bitmap: null, base64: null);
		}
	}
}
