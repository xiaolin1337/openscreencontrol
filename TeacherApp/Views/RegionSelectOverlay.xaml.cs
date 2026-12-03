using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace TeacherApp.Views;

public partial class RegionSelectOverlay : Window
{
	private Point _startPoint;

	private bool _isDragging;









	public Rect? SelectedRegion { get; private set; }

	public RegionSelectOverlay(string title = "拖动选择广播区域", string subTitle = "按 ESC 取消")
	{
		InitializeComponent();
		HintTitle.Text = title;
		HintSubTitle.Text = subTitle;
		base.PreviewKeyDown += delegate(object _, System.Windows.Input.KeyEventArgs e)
		{
			if (e.Key == Key.Escape)
			{
				Close();
			}
		};
		base.Loaded += OnLoaded;
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		Screen[] allScreens = Screen.AllScreens;
		double num = allScreens.Min((Screen s) => s.Bounds.Left);
		double num2 = allScreens.Min((Screen s) => s.Bounds.Top);
		double num3 = allScreens.Max((Screen s) => s.Bounds.Right);
		double num4 = allScreens.Max((Screen s) => s.Bounds.Bottom);
		base.Left = num;
		base.Top = num2;
		base.Width = num3 - num;
		base.Height = num4 - num2;
		Canvas.SetLeft(HintBorder, (base.Width - 260.0) / 2.0);
		Canvas.SetTop(HintBorder, (base.Height - 80.0) / 2.0);
	}

	private void Canvas_MouseDown(object sender, MouseButtonEventArgs e)
	{
		_startPoint = e.GetPosition(RootCanvas);
		_isDragging = true;
		HintBorder.Visibility = Visibility.Collapsed;
		SelectRect.Visibility = Visibility.Visible;
		SizeBadge.Visibility = Visibility.Visible;
		RootCanvas.CaptureMouse();
		UpdateRect(e.GetPosition(RootCanvas));
	}

	private void Canvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (_isDragging)
		{
			UpdateRect(e.GetPosition(RootCanvas));
		}
	}

	private void Canvas_MouseUp(object sender, MouseButtonEventArgs e)
	{
		if (_isDragging)
		{
			_isDragging = false;
			RootCanvas.ReleaseMouseCapture();
			Point position = e.GetPosition(RootCanvas);
			double num = Math.Min(_startPoint.X, position.X);
			double num2 = Math.Min(_startPoint.Y, position.Y);
			double num3 = Math.Abs(position.X - _startPoint.X);
			double num4 = Math.Abs(position.Y - _startPoint.Y);
			if (num3 < 20.0 || num4 < 20.0)
			{
				Close();
				return;
			}
			SelectedRegion = new Rect(num + base.Left, num2 + base.Top, num3, num4);
			base.DialogResult = true;
			Close();
		}
	}

	private void UpdateRect(Point current)
	{
		double num = Math.Min(_startPoint.X, current.X);
		double length = Math.Min(_startPoint.Y, current.Y);
		double num2 = Math.Abs(current.X - _startPoint.X);
		double num3 = Math.Abs(current.Y - _startPoint.Y);
		Canvas.SetLeft(SelectRect, num);
		Canvas.SetTop(SelectRect, length);
		SelectRect.Width = Math.Max(num2, 1.0);
		SelectRect.Height = Math.Max(num3, 1.0);
		SizeLabel.Text = $"{(int)num2} × {(int)num3}";
		Canvas.SetLeft(SizeBadge, num + num2 + 6.0);
		Canvas.SetTop(SizeBadge, length);
	}

}
