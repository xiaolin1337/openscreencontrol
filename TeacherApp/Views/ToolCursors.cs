using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TeacherApp.Views;

public static class ToolCursors
{
	private const int Size = 48;

	public static Cursor CreatePen(Color color)
	{
		return FromVisual(NewVisual(delegate(DrawingContext dc)
		{
			Point point = new Point(5.0, 35.0);
			Point point2 = new Point(30.0, 10.0);
			Vector vector = Normalize(point2 - point);
			Vector vector2 = new Vector(0.0 - vector.Y, vector.X);
			Point point3 = point + vector * 7.0;
			double num = 3.7;
			Point point4 = point3 + vector2 * num;
			Point point5 = point3 - vector2 * num;
			Point point6 = point2 - vector2 * num;
			Point point7 = point2 + vector2 * num;
			DrawShape(dc, Poly(point4, point7, point6, point5), new SolidColorBrush(BodyTint(color)));
			Point point8 = point3 + vector2 * 2.6;
			Point point9 = point3 - vector2 * 2.6;
			DrawShape(dc, Poly(point, point8, point9), new SolidColorBrush(Darken(color, 0.72)));
			dc.DrawEllipse(new SolidColorBrush(color), new Pen(Brushes.White, 1.0), point, 1.9, 1.9);
		}), 5, 35);
	}

	public static Cursor CreateHighlighter(Color color)
	{
		return FromVisual(NewVisual(delegate(DrawingContext dc)
		{
			Point point = new Point(9.0, 35.0);
			Point point2 = new Point(30.0, 11.0);
			Vector vector = Normalize(point2 - point);
			Vector vector2 = new Vector(0.0 - vector.Y, vector.X);
			Point point3 = point + vector * 14.0;
			Point point4 = point2;
			double num = 5.4;
			DrawShape(dc, Poly(point3 + vector2 * num, point4 + vector2 * num, point4 - vector2 * num, point3 - vector2 * num), new SolidColorBrush(Color.FromArgb(byte.MaxValue, color.R, color.G, color.B)));
			Point point5 = point + vector * 8.5;
			Point point6 = point + vector * 14.0;
			DrawShape(dc, Poly(point5 + vector2 * 4.5, point6 + vector2 * 5.4, point6 - vector2 * 5.4, point5 - vector2 * 4.5), new SolidColorBrush(Darken(color, 0.82)));
			DrawShape(dc, Poly(point + vector2 * 4.3, point5 + vector2 * 4.5, point5 - vector2 * 4.5, point - vector2 * 4.3), new SolidColorBrush(color));
		}), 9, 35);
	}

	public static Cursor CreateEraser()
	{
		return FromVisual(NewVisual(delegate(DrawingContext dc)
		{
			dc.PushTransform(new RotateTransform(-24.0, 20.0, 21.0));
			Geometry g = RoundRect(new Rect(7.0, 13.0, 26.0, 15.0), 3.5);
			DrawShape(dc, g, new SolidColorBrush(Color.FromRgb(250, 250, 250)));
			Geometry geometry = RoundRect(new Rect(7.0, 13.0, 10.0, 15.0), 3.0);
			dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(134, 170, 216)), null, geometry);
			dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(120, 40, 40, 40)), 0.8), new Point(17.0, 14.5), new Point(17.0, 26.5));
			dc.Pop();
		}), 20, 21);
	}

	private static DrawingVisual NewVisual(Action<DrawingContext> draw)
	{
		DrawingVisual drawingVisual = new DrawingVisual();
		using DrawingContext obj = drawingVisual.RenderOpen();
		draw(obj);
		return drawingVisual;
	}

	private static void DrawShape(DrawingContext dc, Geometry g, Brush fill)
	{
		dc.DrawGeometry(null, new Pen(Brushes.White, 2.6)
		{
			LineJoin = PenLineJoin.Round
		}, g);
		dc.DrawGeometry(fill, null, g);
		dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 40, 40, 40)), 0.8), g);
	}

	private static Geometry Poly(params Point[] pts)
	{
		StreamGeometry streamGeometry = new StreamGeometry();
		using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
		{
			streamGeometryContext.BeginFigure(pts[0], isFilled: true, isClosed: true);
			for (int i = 1; i < pts.Length; i++)
			{
				streamGeometryContext.LineTo(pts[i], isStroked: true, isSmoothJoin: true);
			}
		}
		streamGeometry.Freeze();
		return streamGeometry;
	}

	private static Geometry RoundRect(Rect r, double radius)
	{
		RectangleGeometry rectangleGeometry = new RectangleGeometry(r, radius, radius);
		rectangleGeometry.Freeze();
		return rectangleGeometry;
	}

	private static Vector Normalize(Vector v)
	{
		double length = v.Length;
		if (!(length < 1E-06))
		{
			return new Vector(v.X / length, v.Y / length);
		}
		return new Vector(0.0, 0.0);
	}

	private static Color Darken(Color c, double f)
	{
		return Color.FromRgb((byte)((double)(int)c.R * f), (byte)((double)(int)c.G * f), (byte)((double)(int)c.B * f));
	}

	private static Color BodyTint(Color c)
	{
		if (c.R <= 235 || c.G <= 235 || c.B <= 235)
		{
			return c;
		}
		return Color.FromRgb(221, 221, 221);
	}

	private static Cursor FromVisual(Visual visual, int hotX, int hotY)
	{
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(48, 48, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(visual);
		FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(renderTargetBitmap, PixelFormats.Bgra32, null, 0.0);
		int pixelWidth = formatConvertedBitmap.PixelWidth;
		int pixelHeight = formatConvertedBitmap.PixelHeight;
		int num = pixelWidth * 4;
		byte[] array = new byte[pixelHeight * num];
		formatConvertedBitmap.CopyPixels(array, num, 0);
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write((ushort)0);
		binaryWriter.Write((ushort)2);
		binaryWriter.Write((ushort)1);
		binaryWriter.Write((byte)((pixelWidth < 256) ? ((uint)pixelWidth) : 0u));
		binaryWriter.Write((byte)((pixelHeight < 256) ? ((uint)pixelHeight) : 0u));
		binaryWriter.Write((byte)0);
		binaryWriter.Write((byte)0);
		binaryWriter.Write((ushort)hotX);
		binaryWriter.Write((ushort)hotY);
		int num2 = (pixelWidth + 31) / 32 * 4;
		int value = 40 + pixelHeight * num + pixelHeight * num2;
		binaryWriter.Write((uint)value);
		binaryWriter.Write(22u);
		binaryWriter.Write(40u);
		binaryWriter.Write(pixelWidth);
		binaryWriter.Write(pixelHeight * 2);
		binaryWriter.Write((ushort)1);
		binaryWriter.Write((ushort)32);
		binaryWriter.Write(0u);
		binaryWriter.Write(0u);
		binaryWriter.Write(0);
		binaryWriter.Write(0);
		binaryWriter.Write(0u);
		binaryWriter.Write(0u);
		for (int num3 = pixelHeight - 1; num3 >= 0; num3--)
		{
			binaryWriter.Write(array, num3 * num, num);
		}
		byte[] buffer = new byte[num2];
		for (int i = 0; i < pixelHeight; i++)
		{
			binaryWriter.Write(buffer, 0, num2);
		}
		binaryWriter.Flush();
		memoryStream.Position = 0L;
		return new Cursor(memoryStream);
	}
}
