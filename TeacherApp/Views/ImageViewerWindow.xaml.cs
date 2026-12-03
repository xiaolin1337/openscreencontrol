using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TeacherApp.Views;

public partial class ImageViewerWindow : Window
{
	private readonly string _base64Data;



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

}
