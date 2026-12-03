using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class BroadcastAnnotationWindow : Window
{




	public BroadcastAnnotationWindow()
	{
		InitializeComponent();
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			Close();
		}
	}

	private void DrawCanvas_StrokeCollected(object sender, InkCanvasStrokeCollectedEventArgs e)
	{
	}

	private void DrawCanvas_StrokeErased(object sender, RoutedEventArgs e)
	{
	}

	private void Laser_Click(object sender, RoutedEventArgs e)
	{
	}

	private void ColorBtn_Click(object sender, RoutedEventArgs e)
	{
	}

	private void SizeBtn_Click(object sender, RoutedEventArgs e)
	{
	}

	private void Highlighter_Click(object sender, RoutedEventArgs e)
	{
	}

	private void Eraser_Click(object sender, RoutedEventArgs e)
	{
	}

	private void Undo_Click(object sender, RoutedEventArgs e)
	{
	}

	private void Redo_Click(object sender, RoutedEventArgs e)
	{
	}

	private void Clear_Click(object sender, RoutedEventArgs e)
	{
		DrawCanvas.Strokes.Clear();
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

}
