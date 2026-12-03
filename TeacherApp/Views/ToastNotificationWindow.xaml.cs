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
		string text = notification.Title.Replace("\ud83d\udcac", "").Replace("\ud83d\ude4b", "").Replace("\ud83d\udea8", "")
			.Replace("⚠\ufe0f", "")
			.Replace("\ud83d\udd14", "")
			.Trim();
		TitleText.Text = text;
		MessageText.Text = notification.Message;
		if (notification.Category == "leave" || notification.Title.Contains("请假"))
		{
			AvatarImg.Source = AvatarManager.LeaveAvatar;
		}
		else if (notification.Category == "hand" || notification.Title.Contains("举手"))
		{
			AvatarImg.Source = AvatarManager.StudentMeAvatar;
		}
		else if (notification.Category == "chat" || notification.Title.Contains("私聊") || notification.Title.Contains("聊天"))
		{
			AvatarImg.Source = AvatarManager.StudentOtherAvatar;
		}
		else
		{
			AvatarImg.Source = ((notification.Priority == NotificationPriority.High) ? AvatarManager.StudentMeAvatar : AvatarManager.StudentOtherAvatar);
		}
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
		double num = ((base.ActualWidth > 0.0) ? base.ActualWidth : ((base.Width > 0.0) ? base.Width : 320.0));
		double num2 = ((base.ActualHeight > 0.0) ? base.ActualHeight : ((base.Height > 0.0) ? base.Height : 90.0));
		base.Left = workArea.Right - num - 10.0;
		base.Top = workArea.Bottom - num2 - 10.0;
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
