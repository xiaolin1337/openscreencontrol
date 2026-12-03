using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace StudentAgent.Views;

public partial class ImageViewerWindow : Window
{
	private readonly string _base64Data;

	private bool _isDragging;

	private Point _startPoint;

	private double _originX;

	private double _originY;






	public ImageViewerWindow(string base64Data)
	{
		InitializeComponent();
		_base64Data = base64Data;
		LoadImage(base64Data);
	}

	private void LoadImage(string base64)
	{
		try
		{
			using MemoryStream streamSource = new MemoryStream(Convert.FromBase64String(base64));
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.StreamSource = streamSource;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			ViewerImage.Source = bitmapImage;
		}
		catch
		{
		}
	}

	private void ImageGrid_MouseWheel(object sender, MouseWheelEventArgs e)
	{
		Point position = e.GetPosition(ViewerImage);
		double num = ((e.Delta > 0) ? 1.15 : 0.8695652173913044);
		double num2 = ImageScale.ScaleX * num;
		if (num2 < 0.5)
		{
			num = 0.5 / ImageScale.ScaleX;
		}
		if (num2 > 10.0)
		{
			num = 10.0 / ImageScale.ScaleX;
		}
		ImageTranslate.X -= position.X * (num - 1.0) * ImageScale.ScaleX;
		ImageTranslate.Y -= position.Y * (num - 1.0) * ImageScale.ScaleY;
		ImageScale.ScaleX *= num;
		ImageScale.ScaleY *= num;
	}

	private void ImageGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ClickCount == 2)
		{
			ResetView();
			return;
		}
		_isDragging = true;
		_startPoint = e.GetPosition(ImageGrid);
		_originX = ImageTranslate.X;
		_originY = ImageTranslate.Y;
		ImageGrid.CaptureMouse();
		ImageGrid.Cursor = Cursors.Hand;
	}

	private void ImageGrid_MouseMove(object sender, MouseEventArgs e)
	{
		if (_isDragging)
		{
			Point position = e.GetPosition(ImageGrid);
			double num = position.X - _startPoint.X;
			double num2 = position.Y - _startPoint.Y;
			ImageTranslate.X = _originX + num;
			ImageTranslate.Y = _originY + num2;
		}
	}

	private void ImageGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (_isDragging)
		{
			_isDragging = false;
			ImageGrid.ReleaseMouseCapture();
			ImageGrid.Cursor = Cursors.Arrow;
		}
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			Close();
		}
	}

	private void Save_Click(object sender, RoutedEventArgs e)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "保存图片",
			Filter = "JPEG 图片 (*.jpg)|*.jpg|PNG 图片 (*.png)|*.png",
			FileName = $"chat_{DateTime.Now:yyyyMMdd_HHmmss}.jpg"
		};
		if (saveFileDialog.ShowDialog() != true)
		{
			return;
		}
		try
		{
			byte[] bytes = Convert.FromBase64String(_base64Data);
			File.WriteAllBytes(saveFileDialog.FileName, bytes);
		}
		catch (Exception ex)
		{
			MessageBox.Show("保存失败：" + ex.Message, "错误");
		}
	}

	private void ZoomIn_Click(object sender, RoutedEventArgs e)
	{
		Zoom(1.2);
	}

	private void ZoomOut_Click(object sender, RoutedEventArgs e)
	{
		Zoom(5.0 / 6.0);
	}

	private void Reset_Click(object sender, RoutedEventArgs e)
	{
		ResetView();
	}

	private void ResetView()
	{
		ImageScale.ScaleX = 1.0;
		ImageScale.ScaleY = 1.0;
		ImageTranslate.X = 0.0;
		ImageTranslate.Y = 0.0;
	}

	private void Zoom(double scaleChange)
	{
		double num = ImageScale.ScaleX * scaleChange;
		if (num < 0.5)
		{
			scaleChange = 0.5 / ImageScale.ScaleX;
		}
		if (num > 10.0)
		{
			scaleChange = 10.0 / ImageScale.ScaleX;
		}
		double num2 = ViewerImage.ActualWidth / 2.0;
		double num3 = ViewerImage.ActualHeight / 2.0;
		ImageTranslate.X -= num2 * (scaleChange - 1.0) * ImageScale.ScaleX;
		ImageTranslate.Y -= num3 * (scaleChange - 1.0) * ImageScale.ScaleY;
		ImageScale.ScaleX *= scaleChange;
		ImageScale.ScaleY *= scaleChange;
	}

}
