using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using TeacherApp.Services;

namespace TeacherApp.Views;

public partial class InspectionAlertWindow : Window
{
	private readonly DispatcherTimer _countdownTimer;

	private int _remainSeconds;

	private readonly int _totalSeconds;

	private readonly string _roomId;

	private readonly string _senderId;

	private int _clicksRemaining = 3;




	public string RoomId => _roomId;

	public string SenderId => _senderId;

	public InspectionAlertWindow(InspectionNoticeMessage notice)
	{
		InitializeComponent();
		_totalSeconds = ((notice.DismissAfter > 0) ? notice.DismissAfter : 300);
		_remainSeconds = _totalSeconds;
		_roomId = notice.RoomId;
		_senderId = notice.SenderId;
		RoomText.Text = $" 【{_roomId}】   点击{_clicksRemaining}次关闭";
		_countdownTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_countdownTimer.Tick += OnTick;
	}

	private void OnTick(object? sender, EventArgs e)
	{
		_remainSeconds--;
		if (_remainSeconds <= 0)
		{
			_countdownTimer.Stop();
			Close();
		}
	}

	private void Window_Loaded(object sender, RoutedEventArgs e)
	{
		Rect workArea = SystemParameters.WorkArea;
		base.Left = workArea.Right - base.ActualWidth - 12.0;
		base.Top = workArea.Bottom - base.ActualHeight - 12.0;
		_countdownTimer.Start();
	}

	private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		_clicksRemaining--;
		if (_clicksRemaining <= 0)
		{
			_countdownTimer.Stop();
			Close();
			return;
		}
		RoomText.Text = $" 【{_roomId}】   点击{_clicksRemaining}次关闭";
	}

}
