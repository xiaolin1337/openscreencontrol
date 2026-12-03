using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class ToastNotificationWindow : Window
{
	private readonly DispatcherTimer _autoCloseTimer;





	public Action? OnClicked { get; set; }

	public ToastNotificationWindow(NotificationItem notification)
	{
		InitializeComponent();
		TitleText.Text = notification.Title;
		MessageText.Text = notification.Message;
		PriorityIcon.Text = notification.PriorityIcon;
		_autoCloseTimer = new DispatcherTimer
		{
			Interval = ((notification.Priority == NotificationPriority.High) ? TimeSpan.FromSeconds(6.0) : TimeSpan.FromSeconds(4.0))
		};
		_autoCloseTimer.Tick += delegate
		{
			_autoCloseTimer.Stop();
			Close();
		};
	}

	private void Window_Loaded(object sender, RoutedEventArgs e)
	{
		Rect workArea = SystemParameters.WorkArea;
		base.Left = workArea.Right - base.ActualWidth - 10.0;
		base.Top = workArea.Bottom - base.ActualHeight - 10.0;
		_autoCloseTimer.Start();
	}

	private void Window_Click(object sender, MouseButtonEventArgs e)
	{
		_autoCloseTimer.Stop();
		OnClicked?.Invoke();
		Close();
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		_autoCloseTimer.Stop();
		Close();
	}

}
