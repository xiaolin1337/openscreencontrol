using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Shared.Utilities;

namespace StudentAgent.Views;

public partial class LockScreenWindow : Window
{
	private bool _canClose;

	private DispatcherTimer? _topmostTimer;












	public LockScreenWindow(string teacherName, string courseName, string displayText)
	{
		InitializeComponent();
		TeacherNameBlock.Text = "教师：" + teacherName;
		CourseNameBlock.Text = "课程：" + courseName;
		DisplayTextBlock.Text = displayText;
		base.PreviewKeyDown += LockScreenWindow_PreviewKeyDown;
		_topmostTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2.0)
		};
		_topmostTimer.Tick += delegate
		{
			if (base.IsVisible && !_canClose)
			{
				base.Topmost = false;
				base.Topmost = true;
				if (base.WindowState != WindowState.Maximized)
				{
					base.WindowState = WindowState.Maximized;
				}
				Activate();
			}
		};
		_topmostTimer.Start();
	}

	public void SetBlackScreenMode(string? displayText = null)
	{
		base.Background = new SolidColorBrush(Colors.Black);
		SeatCalibrationContainer.Visibility = Visibility.Collapsed;
		IconBlock.Visibility = Visibility.Collapsed;
		CourseInfoPanel.Visibility = Visibility.Collapsed;
		DisplayTextBlock.Text = ((!string.IsNullOrWhiteSpace(displayText)) ? displayText : "教师已开启黑屏，请认真听讲");
		DisplayTextBlock.Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249));
		DisplayTextBlock.FontSize = 32.0;
		DisplayTextBlock.Visibility = Visibility.Visible;
		HintBlock.Text = "请保持教室安静，注意听讲";
		HintBlock.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
		HintBlock.FontSize = 16.0;
		HintBlock.Visibility = Visibility.Visible;
	}

	public void SetSeatCalibrationMode(string seatNum, string ip)
	{
		base.Background = new SolidColorBrush(Color.FromRgb(5, 27, 20));
		IconBlock.Visibility = Visibility.Collapsed;
		DisplayTextBlock.Visibility = Visibility.Collapsed;
		CourseInfoPanel.Visibility = Visibility.Collapsed;
		SeatCalibrationContainer.Visibility = Visibility.Visible;
		SeatNumberBlock.Text = seatNum;
		string text = ((!string.IsNullOrWhiteSpace(ip)) ? ip : NetworkHelper.GetLocalIPAddress());
		SeatIpBlock.Text = text;
		SeatMachineNameBlock.Text = "计算机名: " + Environment.MachineName;
		HintBlock.Text = "\ud83d\udca1 管理员正在编排机位，请勿操作计算机";
		HintBlock.FontSize = 18.0;
		HintBlock.Foreground = new SolidColorBrush(Color.FromRgb(110, 231, 183));
		HintBlock.Visibility = Visibility.Visible;
	}

	public void SetPauseShutdownMode()
	{
		base.Background = new SolidColorBrush(Color.FromRgb(28, 16, 0));
		SeatCalibrationContainer.Visibility = Visibility.Collapsed;
		IconBlock.Visibility = Visibility.Visible;
		IconBlock.Text = "⏸";
		IconBlock.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
		DisplayTextBlock.Visibility = Visibility.Visible;
		DisplayTextBlock.Text = "已暂停关机";
		CourseInfoPanel.Visibility = Visibility.Collapsed;
		HintBlock.Text = "请联系教师重新开始上课，或等待网络自动恢复";
		HintBlock.Foreground = new SolidColorBrush(Color.FromRgb(253, 216, 53));
		HintBlock.Visibility = Visibility.Visible;
	}

	private void LockScreenWindow_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.System && e.SystemKey == Key.F4)
		{
			e.Handled = true;
		}
		if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Alt)
		{
			e.Handled = true;
		}
	}

	public void ForceClose()
	{
		_canClose = true;
		_topmostTimer?.Stop();
		_topmostTimer = null;
		base.Dispatcher.Invoke(delegate
		{
			Close();
		});
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!_canClose)
		{
			e.Cancel = true;
		}
		else
		{
			base.OnClosing(e);
		}
	}

}
