using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TeacherApp.Views;

public partial class ImageAnnotationWindow : Window
{
	private Bitmap? _originalBitmap;

	private bool _isHighlighter;









	public string? ResultImageData { get; private set; }

	public ImageAnnotationWindow(Bitmap screenshot)
	{
		InitializeComponent();
		_originalBitmap = screenshot;
		LoadScreenshot(screenshot);
		SetDefaultDrawingAttributes();
	}

	private void LoadScreenshot(Bitmap bitmap)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bitmap.Save(memoryStream, ImageFormat.Png);
		memoryStream.Seek(0L, SeekOrigin.Begin);
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.StreamSource = memoryStream;
		bitmapImage.EndInit();
		bitmapImage.Freeze();
		double width = bitmapImage.Width;
		double height = bitmapImage.Height;
		ScreenshotImage.Source = bitmapImage;
		ScreenshotImage.Width = width;
		ScreenshotImage.Height = height;
		DrawCanvas.Width = width;
		DrawCanvas.Height = height;
		CanvasContainer.Width = width;
		CanvasContainer.Height = height;
	}

	private void SetDefaultDrawingAttributes()
	{
		DrawCanvas.DefaultDrawingAttributes = new DrawingAttributes
		{
			Color = Colors.Red,
			Width = 3.0,
			Height = 3.0,
			StylusTip = StylusTip.Ellipse,
			IsHighlighter = false
		};
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			CancelAndClose();
		}
		else if (e.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			SendAndClose();
		}
	}

	private void ColorBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag })
		{
			DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
			System.Windows.Media.Color color = tag switch
			{
				"Red" => Colors.Red, 
				"Blue" => Colors.DodgerBlue, 
				"Green" => Colors.LimeGreen, 
				"Yellow" => Colors.Yellow, 
				"Black" => Colors.Black, 
				_ => Colors.Red, 
			};
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			drawingAttributes.Color = color;
			drawingAttributes.IsHighlighter = _isHighlighter;
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		}
	}

	private void SizeBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag } && double.TryParse(tag, out var result))
		{
			DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			if (_isHighlighter)
			{
				double height = (drawingAttributes.Width = ((result <= 2.0) ? 12 : ((result >= 14.0) ? 36 : ((result >= 8.0) ? 28 : 20))));
				drawingAttributes.Height = height;
			}
			else
			{
				drawingAttributes.Width = result;
				drawingAttributes.Height = result;
			}
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		}
	}

	private void Pen_Click(object sender, RoutedEventArgs e)
	{
		_isHighlighter = false;
		DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
		DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
		drawingAttributes.IsHighlighter = false;
		drawingAttributes.Width = 3.0;
		drawingAttributes.Height = 3.0;
		DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		SetActiveToolStyle(PenBtn);
	}

	private void Highlighter_Click(object sender, RoutedEventArgs e)
	{
		_isHighlighter = true;
		DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
		DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
		drawingAttributes.IsHighlighter = true;
		drawingAttributes.Width = 20.0;
		drawingAttributes.Height = 8.0;
		DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		SetActiveToolStyle(HighlightBtn);
	}

	private void Arrow_Click(object sender, RoutedEventArgs e)
	{
		_isHighlighter = false;
		DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
		DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
		drawingAttributes.IsHighlighter = false;
		drawingAttributes.Width = 5.0;
		drawingAttributes.Height = 5.0;
		DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		SetActiveToolStyle(ArrowBtn);
	}

	private void Eraser_Click(object sender, RoutedEventArgs e)
	{
		DrawCanvas.EditingMode = InkCanvasEditingMode.EraseByStroke;
		SetActiveToolStyle(EraserBtn);
	}

	private void Undo_Click(object sender, RoutedEventArgs e)
	{
		if (DrawCanvas.Strokes.Count > 0)
		{
			DrawCanvas.Strokes.RemoveAt(DrawCanvas.Strokes.Count - 1);
		}
	}

	private void Clear_Click(object sender, RoutedEventArgs e)
	{
		DrawCanvas.Strokes.Clear();
	}

	private void SetActiveToolStyle(Button activeBtn)
	{
		Button[] array = new Button[4] { PenBtn, HighlightBtn, ArrowBtn, EraserBtn };
		foreach (Button button in array)
		{
			if (button != null)
			{
				button.Background = System.Windows.Media.Brushes.Transparent;
			}
		}
		if (activeBtn != null)
		{
			activeBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 95));
		}
	}

	private void Send_Click(object sender, RoutedEventArgs e)
	{
		SendAndClose();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		CancelAndClose();
	}

	private void SendAndClose()
	{
		ResultImageData = RenderToBase64Jpeg();
		base.DialogResult = true;
		Close();
	}

	private void CancelAndClose()
	{
		ResultImageData = null;
		base.DialogResult = false;
		Close();
	}

	private string RenderToBase64Jpeg()
	{
		int num = (int)DrawCanvas.ActualWidth;
		int num2 = (int)DrawCanvas.ActualHeight;
		if (num <= 0 || num2 <= 0)
		{
			return string.Empty;
		}
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num2, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(CanvasContainer);
		JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
		{
			QualityLevel = 72
		};
		jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using MemoryStream memoryStream = new MemoryStream();
		jpegBitmapEncoder.Save(memoryStream);
		return Convert.ToBase64String(memoryStream.ToArray());
	}

	protected override void OnClosed(EventArgs e)
	{
		_originalBitmap?.Dispose();
		_originalBitmap = null;
		base.OnClosed(e);
	}

}
