using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TeacherApp.Views;

public partial class ConfirmShutdownDialog : Window
{
	private static readonly BrushConverter BrushConv = new BrushConverter();

	private readonly bool _isShutdown;

	private readonly string _actionName;

	private int _remainLockSeconds = 3;

	private DispatcherTimer? _timer;















	public int CountdownSeconds { get; private set; }

	private static SolidColorBrush HexBrush(string hex)
	{
		return (SolidColorBrush)BrushConv.ConvertFromString(hex);
	}

	public ConfirmShutdownDialog(string title, string description = "", bool showCountdown = true, int targetCount = 0, bool isShutdown = true, int lockSeconds = -1)
	{
		InitializeComponent();
		if (title.Contains("开机") || (!string.IsNullOrEmpty(description) && description.Contains("开机")))
		{
			isShutdown = false;
		}
		_isShutdown = isShutdown;
		_actionName = ((!string.IsNullOrEmpty(title)) ? title : (isShutdown ? "全体关机" : "全体开机"));
		base.Title = _actionName;
		if (lockSeconds <= 0)
		{
			_remainLockSeconds = (_isShutdown ? 5 : 3);
		}
		else
		{
			_remainLockSeconds = lockSeconds;
		}
		if (_isShutdown)
		{
			HeaderIconBorder.Background = HexBrush("#FEE2E2");
			DialogTitleText.Text = _actionName + "确认";
			OkButton.Background = HexBrush("#DC2626");
			if (_actionName.Contains("重启"))
			{
				HeaderIconPath.Data = Geometry.Parse("M21 12a9 9 0 0 1-15.5 6.2 M3 12A9 9 0 0 1 18.5 5.8 M18 3v4h-4 M6 21v-4h4");
				HeaderIconPath.Stroke = HexBrush("#DC2626");
				HeaderIconPath.Fill = Brushes.Transparent;
				HeaderIconPath.StrokeThickness = 2.0;
			}
			else
			{
				HeaderIconPath.Data = Geometry.Parse("M12 2v10 M18.36 6.64a9 9 0 1 1-12.73 0");
				HeaderIconPath.Stroke = HexBrush("#DC2626");
				HeaderIconPath.Fill = Brushes.Transparent;
				HeaderIconPath.StrokeThickness = 2.2;
			}
		}
		else
		{
			HeaderIconBorder.Background = HexBrush("#DCFCE7");
			HeaderIconPath.Data = Geometry.Parse("M13 2L3 14h9l-1 8 10-12h-9l1-8z");
			HeaderIconPath.Stroke = HexBrush("#16A34A");
			HeaderIconPath.Fill = HexBrush("#16A34A");
			HeaderIconPath.StrokeThickness = 1.0;
			DialogTitleText.Text = _actionName + "确认";
			OkButton.Background = HexBrush("#16A34A");
		}
		if (string.IsNullOrWhiteSpace(description) || description == "我确认关机" || description == "我确认开机")
		{
			description = (_isShutdown ? "即将向当前机房内所有在线学生机发送关机指令，请确保学生已保存作业。" : "即将向所有已记录物理 MAC 地址的离线机位发送局域网远程开机（WOL）数据包。");
		}
		DescriptionText.Text = description;
		if (targetCount > 0)
		{
			DeviceCountPanel.Visibility = Visibility.Visible;
			DeviceCountText.Text = $"{targetCount} 台设备";
		}
		else
		{
			DeviceCountPanel.Visibility = Visibility.Collapsed;
		}
		CountdownPanel.Visibility = ((!showCountdown || !_isShutdown) ? Visibility.Collapsed : Visibility.Visible);
		UpdateOkButtonState();
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_timer.Tick += Timer_Tick;
		_timer.Start();
		base.Closed += delegate
		{
			_timer?.Stop();
			_timer = null;
		};
	}

	private void Timer_Tick(object? sender, EventArgs e)
	{
		_remainLockSeconds--;
		if (_remainLockSeconds <= 0)
		{
			_timer?.Stop();
			_timer = null;
			UpdateOkButtonState();
		}
		else
		{
			UpdateOkButtonState();
		}
	}

	private void UpdateOkButtonState()
	{
		if (_remainLockSeconds > 0)
		{
			OkButton.IsEnabled = false;
			OkButton.Content = $"{_actionName} ({_remainLockSeconds}s)";
		}
		else
		{
			OkButton.IsEnabled = true;
			OkButton.Content = _actionName;
			OkButton.Focus();
		}
	}

	private void DelayOption_Checked(object sender, RoutedEventArgs e)
	{
		if (CustomDelayBox == null)
		{
			return;
		}
		RadioButton radioZero = RadioZero;
		if (radioZero != null && radioZero.IsChecked == true)
		{
			CustomDelayBox.IsEnabled = false;
			CustomDelayBox.Text = "0";
			return;
		}
		RadioButton radio = Radio30;
		if (radio != null && radio.IsChecked == true)
		{
			CustomDelayBox.IsEnabled = false;
			CustomDelayBox.Text = "30";
			return;
		}
		RadioButton radio2 = Radio60;
		if (radio2 != null && radio2.IsChecked == true)
		{
			CustomDelayBox.IsEnabled = false;
			CustomDelayBox.Text = "60";
			return;
		}
		RadioButton radioCustom = RadioCustom;
		if (radioCustom != null && radioCustom.IsChecked == true)
		{
			CustomDelayBox.IsEnabled = true;
			CustomDelayBox.Focus();
			CustomDelayBox.SelectAll();
		}
	}

	private void OK_Click(object sender, RoutedEventArgs e)
	{
		if (_remainLockSeconds > 0)
		{
			return;
		}
		if (CountdownPanel.Visibility == Visibility.Visible)
		{
			int result;
			if (RadioZero.IsChecked == true)
			{
				CountdownSeconds = 0;
			}
			else if (Radio30.IsChecked == true)
			{
				CountdownSeconds = 30;
			}
			else if (Radio60.IsChecked == true)
			{
				CountdownSeconds = 60;
			}
			else if (int.TryParse(CustomDelayBox.Text.Trim(), out result) && result >= 0)
			{
				CountdownSeconds = result;
			}
			else
			{
				CountdownSeconds = 0;
			}
		}
		base.DialogResult = true;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		_timer?.Stop();
		base.DialogResult = false;
	}

}
