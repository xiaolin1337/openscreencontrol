using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shared.Utilities;
using StudentAgent.Models;

namespace StudentAgent.Views;

public partial class ToastNotificationWindow : Window
{
	private const int MaxVisible = 3;

	private static readonly List<ToastNotificationWindow> _bottomVisible = new List<ToastNotificationWindow>();

	private static readonly Queue<ToastNotificationWindow> _bottomQueue = new Queue<ToastNotificationWindow>();

	private static readonly List<ToastNotificationWindow> _topVisible = new List<ToastNotificationWindow>();

	private static readonly Queue<ToastNotificationWindow> _topQueue = new Queue<ToastNotificationWindow>();

	private static bool _broadcastActive;

	private readonly bool _isTopRight;

	private int _dismissSecondsLeft;

	private DispatcherTimer? _countdownTimer;

	private DispatcherTimer? _autoCloseTimer;












	public Action? OnPauseClicked { get; set; }

	public Action? OnClicked { get; set; }

	public bool IsUndismissable { get; set; }

	public static void SetBroadcastMode(bool active)
	{
		_broadcastActive = active;
		foreach (ToastNotificationWindow w in _topVisible)
		{
			w.Dispatcher.Invoke(() => w.Topmost = !active);
		}
		foreach (ToastNotificationWindow w2 in _bottomVisible)
		{
			w2.Dispatcher.Invoke(() => w2.Topmost = !active);
		}
	}

	public ToastNotificationWindow(string title, string message, string icon = "\ud83d\udce2", bool isTopRight = false, int dismissDelay = 0, int autoCloseSeconds = 0)
	{
		InitializeComponent();
		TitleText.Text = title.Replace("\ud83d\udcac", "").Replace("\ud83d\udd12", "").Trim();
		MessageText.Text = message;
		if (icon == "\ud83d\udcac" || icon == "\ud83d\udd12" || title.Contains("私聊") || title.Contains("教师"))
		{
			TypeIcon.Visibility = Visibility.Collapsed;
			TypeImg.Visibility = Visibility.Visible;
			TypeImg.Source = AvatarManager.TeacherAvatar;
		}
		else
		{
			TypeIcon.Visibility = Visibility.Visible;
			TypeImg.Visibility = Visibility.Collapsed;
			TypeIcon.Text = icon;
		}
		TimeText.Text = DateTime.Now.ToString("HH:mm:ss");
		_isTopRight = isTopRight;
		_dismissSecondsLeft = dismissDelay;
		if (_isTopRight && base.Content is Border border)
		{
			border.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
		}
		if (dismissDelay > 0)
		{
			CountdownBadge.Visibility = Visibility.Visible;
			CloseButton.Visibility = Visibility.Collapsed;
			CountdownText.Text = dismissDelay.ToString();
		}
		if (autoCloseSeconds <= 0)
		{
			return;
		}
		_autoCloseTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(autoCloseSeconds)
		};
		_autoCloseTimer.Tick += delegate
		{
			_autoCloseTimer.Stop();
			if (!IsUndismissable)
			{
				base.Dispatcher.Invoke(delegate
				{
					CloseToast();
				});
			}
		};
	}

	public void ShowManaged()
	{
		List<ToastNotificationWindow> list = (_isTopRight ? _topVisible : _bottomVisible);
		Queue<ToastNotificationWindow> queue = (_isTopRight ? _topQueue : _bottomQueue);
		foreach (ToastNotificationWindow item in list)
		{
			item.ActivateAutoClose(10);
		}
		if (list.Count < 3)
		{
			list.Add(this);
			Show();
			if (_broadcastActive)
			{
				base.Topmost = false;
			}
		}
		else
		{
			queue.Enqueue(this);
		}
	}

	private void ActivateAutoClose(int seconds)
	{
		if (_autoCloseTimer != null || IsUndismissable)
		{
			return;
		}
		_autoCloseTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(seconds)
		};
		_autoCloseTimer.Tick += delegate
		{
			_autoCloseTimer.Stop();
			if (!IsUndismissable)
			{
				base.Dispatcher.Invoke(delegate
				{
					CloseToast();
				});
			}
		};
		if (base.IsLoaded)
		{
			_autoCloseTimer.Start();
		}
	}

	private void StartCountdown()
	{
		if (_dismissSecondsLeft <= 0)
		{
			return;
		}
		_countdownTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_countdownTimer.Tick += delegate
		{
			_dismissSecondsLeft--;
			if (_dismissSecondsLeft <= 0)
			{
				_countdownTimer.Stop();
				CountdownBadge.Visibility = Visibility.Collapsed;
				CloseButton.Visibility = Visibility.Visible;
			}
			else
			{
				CountdownText.Text = _dismissSecondsLeft.ToString();
			}
		};
		_countdownTimer.Start();
	}

	private void Window_Loaded(object sender, RoutedEventArgs e)
	{
		RepositionAll();
		base.Opacity = 0.0;
		DoubleAnimation animation = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250.0));
		BeginAnimation(UIElement.OpacityProperty, animation);
		if (_dismissSecondsLeft > 0)
		{
			StartCountdown();
		}
		_autoCloseTimer?.Start();
	}

	private void Window_Click(object sender, MouseButtonEventArgs e)
	{
		if (IsUndismissable)
		{
			return;
		}
		if (e.OriginalSource is DependencyObject dependencyObject)
		{
			DependencyObject dependencyObject2 = dependencyObject;
			while (dependencyObject2 != null && dependencyObject2 != this)
			{
				if (dependencyObject2 == CloseButton || dependencyObject2 == PauseButton)
				{
					return;
				}
				dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
			}
		}
		_countdownTimer?.Stop();
		_autoCloseTimer?.Stop();
		try
		{
			OnClicked?.Invoke();
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("Toast OnClicked 回调异常: " + ex.Message);
		}
		(_isTopRight ? _topVisible : _bottomVisible).Remove(this);
		Close();
		RepositionAll();
		ShowNextFromQueue();
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (_dismissSecondsLeft <= 0 && !IsUndismissable)
		{
			CloseToast();
		}
	}

	private void PauseButton_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		PauseButton.IsEnabled = false;
		PauseButton.Content = "⏸ 已暂停，等待教师端重连...";
		PauseButton.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
		OnPauseClicked?.Invoke();
	}

	public void UpdateMessage(string message)
	{
		base.Dispatcher.Invoke(() => MessageText.Text = message);
	}

	public void ForceClose()
	{
		IsUndismissable = false;
		_dismissSecondsLeft = 0;
		base.Dispatcher.Invoke(delegate
		{
			CloseToast();
		});
	}

	private void CloseToast()
	{
		_countdownTimer?.Stop();
		_autoCloseTimer?.Stop();
		(_isTopRight ? _topVisible : _bottomVisible).Remove(this);
		DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(200.0));
		doubleAnimation.Completed += delegate
		{
			Close();
			RepositionAll();
			ShowNextFromQueue();
		};
		BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
	}

	private void RepositionAll()
	{
		List<ToastNotificationWindow> list = (_isTopRight ? _topVisible : _bottomVisible);
		Rect workArea = SystemParameters.WorkArea;
		for (int i = 0; i < list.Count; i++)
		{
			ToastNotificationWindow toastNotificationWindow = list[i];
			double left = workArea.Right - toastNotificationWindow.ActualWidth - 12.0;
			double num = ((!_isTopRight) ? (workArea.Bottom - (toastNotificationWindow.ActualHeight + 4.0) * (double)(i + 1) - 8.0) : (workArea.Top + (toastNotificationWindow.ActualHeight + 4.0) * (double)i + 8.0));
			if (toastNotificationWindow.IsLoaded && Math.Abs(toastNotificationWindow.Top - num) > 1.0)
			{
				DoubleAnimation animation = new DoubleAnimation(toastNotificationWindow.Top, num, TimeSpan.FromMilliseconds(200.0))
				{
					EasingFunction = new QuadraticEase
					{
						EasingMode = EasingMode.EaseOut
					}
				};
				toastNotificationWindow.BeginAnimation(Window.TopProperty, animation);
			}
			else
			{
				toastNotificationWindow.Top = num;
			}
			toastNotificationWindow.Left = left;
		}
	}

	private void ShowNextFromQueue()
	{
		List<ToastNotificationWindow> list = (_isTopRight ? _topVisible : _bottomVisible);
		Queue<ToastNotificationWindow> queue = (_isTopRight ? _topQueue : _bottomQueue);
		while (list.Count < 3 && queue.Count > 0)
		{
			ToastNotificationWindow toastNotificationWindow = queue.Dequeue();
			list.Add(toastNotificationWindow);
			toastNotificationWindow.Show();
		}
	}

	public static void CloseAllTopToasts()
	{
		_topQueue.Clear();
		foreach (ToastNotificationWindow item in _topVisible.ToList())
		{
			item._countdownTimer?.Stop();
			_topVisible.Remove(item);
			item.Close();
		}
	}

}
