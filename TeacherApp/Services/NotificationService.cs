using System;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class NotificationService
{
	private static NotificationService? _instance;

	public static NotificationService Instance => _instance ?? (_instance = new NotificationService());

	public bool EnableSound { get; set; } = true;

	public bool EnableFlash { get; set; } = true;

	public event Action<NotificationItem>? OnNotification;

	public void Notify(string title, string message, NotificationPriority priority, string senderClientId = "")
	{
		NotificationItem obj = new NotificationItem
		{
			Title = title,
			Message = message,
			Priority = priority,
			SenderClientId = senderClientId,
			Time = DateTime.Now
		};
		this.OnNotification?.Invoke(obj);
		if (EnableSound && priority >= NotificationPriority.Normal)
		{
			try
			{
				SystemSounds.Asterisk.Play();
			}
			catch
			{
			}
		}
		if (!EnableFlash || priority != NotificationPriority.High)
		{
			return;
		}
		Application.Current?.Dispatcher.BeginInvoke((Action)delegate
		{
			Window mainWindow = Application.Current.MainWindow;
			if (mainWindow != null && mainWindow.WindowState == WindowState.Minimized)
			{
				FlashWindow(mainWindow);
			}
		});
	}

	private static void FlashWindow(Window window)
	{
		try
		{
			window.Topmost = true;
			DispatcherTimer timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(500.0)
			};
			int count = 0;
			timer.Tick += delegate
			{
				window.Topmost = !window.Topmost;
				count++;
				if (count >= 6)
				{
					timer.Stop();
					window.Topmost = false;
				}
			};
			timer.Start();
		}
		catch
		{
		}
	}
}
