using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Win32;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Models;
using StudentAgent.Services;
using StudentAgent.ViewModels;
using VMProtect;

namespace StudentAgent.Views;

public partial class MainWindow : Window
{
	private LockScreenWindow? _lockScreenWindow;

	private LockScreenWindow? _pauseShutdownLockWindow;

	private TopDropdownBar? _topBar;

	private TaskbarIcon? _trayIcon;

	private MainViewModel? _vm;

	private static readonly string _exitPwdHash = ComputeSha256("Sha256HashOf");

	private DateTime _suppressDeactivateUntil = DateTime.MinValue;

	private bool _isRealExiting;

	private bool _isStudentChatAtBottom = true;

	private int _pendingStudentNewMessages;

	private ScrollViewer? _studentChatScrollViewer;

	private MenuItem? _groupMenuItem;

	private MenuItem? _toggleTopBarMenuItem;

	private MenuItem? _channelMenuItem;








	public MainWindow()
	{
		InitializeComponent();
		_vm = base.DataContext as MainViewModel;
		base.Loaded += MainWindow_Loaded;
		InitTrayIcon();
		PositionToRightEdge();
		base.Visibility = Visibility.Hidden;
		SystemEvents.SessionSwitch += OnSessionSwitch;
		base.PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
			if (Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F10)
			{
				e.Handled = true;
				TryOpenSettings();
			}
		};
		_topBar = new TopDropdownBar();
		_topBar.OnSuspendedChanged += delegate
		{
			base.Dispatcher.Invoke(UpdateToggleTopBarMenuItem);
		};
		if (_vm != null)
		{
			_topBar.OnHandRaise += delegate
			{
				_vm.HandRaiseCommand.Execute(null);
			};
			_topBar.OnChatOpen += delegate
			{
				base.Dispatcher.Invoke(delegate
				{
					ShowOnRightEdge(2);
				});
			};
			_topBar.OnFileOpen += delegate
			{
				base.Dispatcher.Invoke(delegate
				{
					ShowOnRightEdge(3);
				});
			};
			_vm.IsChatTabActive = () => base.IsVisible && MainTabControl.SelectedIndex == 2;
			_vm.LockScreenRequested += OnLockScreenRequested;
			_vm.UnlockScreenRequested += OnUnlockScreenRequested;
			_vm.ExitApprovedEvent += OnExitApproved;
			_vm.BlackScreenRequested += OnBlackScreenRequested;
			_vm.BlackScreenCancelled += OnBlackScreenCancelled;
			_vm.PauseShutdownLockRequested += OnPauseShutdownLockRequested;
			_vm.PauseShutdownLockReleased += OnPauseShutdownLockReleased;
			_vm.BroadcastModeChanged += delegate(bool isBroadcasting)
			{
				_topBar?.SetBroadcastMode(isBroadcasting);
				ToastNotificationWindow.SetBroadcastMode(isBroadcasting);
			};
			_vm.ToastClickedTabIndex += delegate(int tabIndex)
			{
				base.Dispatcher.Invoke(delegate
				{
					ShowOnRightEdge(tabIndex);
				});
			};
			_vm.NewIncomingMessage += delegate
			{
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					bool flag = base.IsVisible && MainTabControl.SelectedIndex == 2;
					if (flag && _isStudentChatAtBottom)
					{
						GetStudentChatScrollViewer()?.ScrollToEnd();
					}
					else if (!flag || !_isStudentChatAtBottom)
					{
						_pendingStudentNewMessages++;
						StudentNewMsgText.Text = $"有 {_pendingStudentNewMessages} 条新消息，点击查看";
						StudentNewMsgBanner.Visibility = Visibility.Visible;
					}
				}, DispatcherPriority.Background);
			};
			_vm.RequestScrollToBottom += delegate
			{
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					try
					{
						GetStudentChatScrollViewer()?.ScrollToEnd();
					}
					catch (Exception ex)
					{
						SimpleLogger.Warn("滚动聊天列表异常: " + ex.Message);
					}
				}, DispatcherPriority.Background);
			};
			_vm.PropertyChanged += delegate(object? s, PropertyChangedEventArgs args)
			{
				if (args.PropertyName == "IsConnected")
				{
					_topBar.UpdateStatus(_vm.IsConnected);
					base.Dispatcher.Invoke(UpdateChannelMenu);
				}
				if (args.PropertyName == "ConnectionStatus")
				{
					_topBar.UpdateStatusText(_vm.ConnectionStatus, _vm.IsConnected);
				}
				if (args.PropertyName == "AvailableGroups")
				{
					base.Dispatcher.Invoke(UpdateGroupMenu);
				}
				if (args.PropertyName == "ConnectedChannel")
				{
					base.Dispatcher.Invoke(UpdateChannelMenu);
				}
			};
			_vm.AvailableGroups.CollectionChanged += delegate
			{
				base.Dispatcher.Invoke(UpdateGroupMenu);
			};
			_vm.DiscoveredChannelsChanged += delegate
			{
				base.Dispatcher.Invoke(UpdateChannelMenu);
			};
			System.Windows.DataObject.AddPastingHandler(StudentChatInputBox, delegate(object s, DataObjectPastingEventArgs e)
			{
				if (TryHandleChatImagePaste())
				{
					e.CancelCommand();
					e.Handled = true;
				}
			});
		}
		_topBar.Show();
	}

	private void StudentChatInputBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && TryHandleChatImagePaste())
		{
			e.Handled = true;
		}
		else if (e.Key == Key.Return && !IsImeComposing(e) && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0 && _vm != null)
		{
			e.Handled = true;
			_vm.SendChatCommand.ExecuteAsync(null);
		}
	}

	private static bool IsImeComposing(System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.ImeProcessed)
		{
			return true;
		}
		return e.ImeProcessedKey == Key.Return;
	}

	private bool TryHandleChatImagePaste()
	{
		var (bitmapSource, text) = ClipboardImageHelper.TryGetImageFromClipboard();
		if (bitmapSource != null && !string.IsNullOrEmpty(text) && _vm != null)
		{
			_vm.SetPendingChatImage(bitmapSource, text);
			return true;
		}
		return false;
	}

	private void PositionToRightEdge()
	{
		Rect workArea = SystemParameters.WorkArea;
		base.Left = workArea.Right - base.Width;
		base.Top = workArea.Top;
		base.Height = workArea.Height;
	}

	public void ShowOnRightEdge(int? tabIndex = null)
	{
		_suppressDeactivateUntil = DateTime.Now.AddMilliseconds(1500.0);
		PositionToRightEdge();
		Show();
		if (base.WindowState == WindowState.Minimized)
		{
			base.WindowState = WindowState.Normal;
		}
		base.Topmost = true;
		base.Topmost = false;
		Activate();
		Focus();
		if (!tabIndex.HasValue || tabIndex.Value < 0 || tabIndex.Value >= MainTabControl.Items.Count)
		{
			return;
		}
		MainTabControl.SelectedIndex = tabIndex.Value;
		if (tabIndex.Value == 2)
		{
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				GetStudentChatScrollViewer()?.ScrollToEnd();
			}, DispatcherPriority.Loaded);
		}
	}

	private void NotificationCard_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: StudentNotification dataContext })
		{
			_vm?.ClickNotificationCommand.Execute(dataContext);
		}
	}

	private void InitTrayIcon()
	{
		ContextMenu contextMenu = new ContextMenu();
		MenuItem menuItem = new MenuItem
		{
			Header = "✋ 举手"
		};
		menuItem.Click += delegate
		{
			_vm?.HandRaiseCommand.Execute(null);
		};
		MenuItem menuItem2 = new MenuItem
		{
			Header = "\ud83d\udcac 消息"
		};
		menuItem2.Click += delegate
		{
			ShowOnRightEdge(2);
		};
		MenuItem menuItem3 = new MenuItem
		{
			Header = "\ud83d\udcc1 文件"
		};
		menuItem3.Click += delegate
		{
			ShowOnRightEdge(3);
		};
		MenuItem menuItem4 = new MenuItem
		{
			Header = "\ud83d\udd14 通知"
		};
		menuItem4.Click += delegate
		{
			ShowOnRightEdge(4);
		};
		_groupMenuItem = new MenuItem
		{
			Header = "\ud83d\udc65 加入分组"
		};
		_channelMenuItem = new MenuItem
		{
			Header = "\ud83d\udce1 通讯频道"
		};
		_channelMenuItem.Items.Add(new MenuItem
		{
			Header = "正在搜索频道...",
			IsEnabled = false
		});
		_toggleTopBarMenuItem = new MenuItem
		{
			Header = "隐藏悬浮栏"
		};
		_toggleTopBarMenuItem.Click += delegate
		{
			ToggleTopBarSuspended();
		};
		contextMenu.Items.Add(menuItem);
		contextMenu.Items.Add(menuItem2);
		contextMenu.Items.Add(menuItem3);
		contextMenu.Items.Add(menuItem4);
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(_groupMenuItem);
		contextMenu.Items.Add(_channelMenuItem);
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(_toggleTopBarMenuItem);
		_trayIcon = new TaskbarIcon
		{
			ToolTipText = "智慧课堂 - 学生端",
			ContextMenu = contextMenu
		};
		try
		{
			_trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location) ?? SystemIcons.Application;
		}
		catch
		{
			_trayIcon.Icon = SystemIcons.Application;
		}
		_trayIcon.TrayMouseDoubleClick += delegate
		{
			ShowOnRightEdge(0);
		};
	}

	private void ToggleTopBarSuspended()
	{
		if (_topBar != null && _toggleTopBarMenuItem != null)
		{
			_topBar.IsSuspended = !_topBar.IsSuspended;
			UpdateToggleTopBarMenuItem();
		}
	}

	private void UpdateToggleTopBarMenuItem()
	{
		if (_topBar != null && _toggleTopBarMenuItem != null)
		{
			_toggleTopBarMenuItem.Header = (_topBar.IsSuspended ? "显示悬浮栏" : "隐藏悬浮栏");
		}
	}

	private void UpdateGroupMenu()
	{
		if (_groupMenuItem == null || _vm == null)
		{
			return;
		}
		_groupMenuItem.Items.Clear();
		if (_vm.AvailableGroups.Count == 0)
		{
			MenuItem newItem = new MenuItem
			{
				Header = "暂无可用分组",
				IsEnabled = false
			};
			_groupMenuItem.Items.Add(newItem);
			return;
		}
		foreach (string availableGroup in _vm.AvailableGroups)
		{
			MenuItem menuItem = new MenuItem
			{
				Header = ((availableGroup == _vm.CurrentGroupName) ? ("✅ " + availableGroup) : availableGroup)
			};
			string gn = availableGroup;
			menuItem.Click += delegate
			{
				_vm.JoinGroupCommand.Execute(gn);
			};
			_groupMenuItem.Items.Add(menuItem);
		}
	}

	private void UpdateChannelMenu()
	{
		if (_channelMenuItem == null || _vm == null)
		{
			return;
		}
		_channelMenuItem.Items.Clear();
		string installChannel = _vm.Config.InstallChannel;
		if (!string.IsNullOrEmpty(installChannel))
		{
			MenuItem newItem = new MenuItem
			{
				Header = "默认频道: " + installChannel,
				IsEnabled = false,
				FontStyle = FontStyles.Italic
			};
			_channelMenuItem.Items.Add(newItem);
			_channelMenuItem.Items.Add(new Separator());
		}
		if (_vm.DiscoveredChannels.Count == 0)
		{
			MenuItem newItem2 = new MenuItem
			{
				Header = (_vm.IsConnected ? "已连接" : "正在搜索频道..."),
				IsEnabled = false
			};
			_channelMenuItem.Items.Add(newItem2);
			return;
		}
		string shortIp = MainViewModel.GetShortIp(_vm.ActiveTeacherAddress);
		foreach (string discoveredChannel in _vm.DiscoveredChannels)
		{
			string text = discoveredChannel.Split(' ')[0];
			bool flag = false;
			if (_vm.IsConnected)
			{
				flag = ((!discoveredChannel.Contains(" - ")) ? (text == _vm.ConnectedChannel) : (text == _vm.ConnectedChannel && !string.IsNullOrEmpty(shortIp) && discoveredChannel.EndsWith(" - " + shortIp + ")")));
			}
			MenuItem newItem3 = new MenuItem
			{
				Header = (flag ? ("✔ " + discoveredChannel) : ("   " + discoveredChannel)),
				IsEnabled = false
			};
			_channelMenuItem.Items.Add(newItem3);
		}
	}

	private void MainWindow_Loaded(object sender, RoutedEventArgs e)
	{
		string text = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
		int num = text.IndexOf('+');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		VersionText.Text = "v" + text;
		base.Dispatcher.BeginInvoke((Func<ScrollViewer>)(() => GetStudentChatScrollViewer()), DispatcherPriority.Loaded);
		if (!(DateTime.Now < _suppressDeactivateUntil))
		{
			Hide();
		}
	}

	private void OnLockScreenRequested(LockScreenMessage msg)
	{
		base.Dispatcher.Invoke(delegate
		{
			if (msg.TeacherName == "__SEAT_CALIBRATION__")
			{
				if (_lockScreenWindow != null && _lockScreenWindow.IsVisible)
				{
					_lockScreenWindow.ForceClose();
					_lockScreenWindow = null;
				}
				_lockScreenWindow = new LockScreenWindow(msg.TeacherName, msg.CourseName, msg.DisplayText);
				_lockScreenWindow.SetSeatCalibrationMode(msg.DisplayText, msg.CourseName);
				_lockScreenWindow.Show();
			}
			else if (_lockScreenWindow == null || !_lockScreenWindow.IsVisible)
			{
				_lockScreenWindow = new LockScreenWindow(msg.TeacherName, msg.CourseName, msg.DisplayText);
				_lockScreenWindow.Show();
			}
		});
	}

	private void OnBlackScreenRequested(string displayText)
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_lockScreenWindow == null || !_lockScreenWindow.IsVisible)
			{
				_lockScreenWindow = new LockScreenWindow("", "", displayText);
				_lockScreenWindow.SetBlackScreenMode(displayText);
				_lockScreenWindow.Show();
			}
			else
			{
				_lockScreenWindow.SetBlackScreenMode(displayText);
			}
		});
	}

	private void OnBlackScreenCancelled()
	{
		base.Dispatcher.Invoke(delegate
		{
			_lockScreenWindow?.ForceClose();
			_lockScreenWindow = null;
		});
	}

	private void OnUnlockScreenRequested()
	{
		base.Dispatcher.Invoke(delegate
		{
			_lockScreenWindow?.ForceClose();
			_lockScreenWindow = null;
		});
	}

	private void OnPauseShutdownLockRequested()
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_pauseShutdownLockWindow == null || !_pauseShutdownLockWindow.IsVisible)
			{
				_pauseShutdownLockWindow = new LockScreenWindow("", "", "⏸ 已暂停关机");
				_pauseShutdownLockWindow.SetPauseShutdownMode();
				_pauseShutdownLockWindow.Show();
			}
		});
	}

	private void OnPauseShutdownLockReleased()
	{
		base.Dispatcher.Invoke(delegate
		{
			_pauseShutdownLockWindow?.ForceClose();
			_pauseShutdownLockWindow = null;
		});
	}

	private void OnExitApproved()
	{
		base.Dispatcher.Invoke(delegate
		{
			SystemEvents.SessionSwitch -= OnSessionSwitch;
			_lockScreenWindow?.ForceClose();
			_vm?.Dispose();
			System.Windows.Application.Current.Shutdown();
		});
	}

	private void BrowseHomework_Click(object sender, RoutedEventArgs e)
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Title = "选择要提交的作业文件",
			Filter = "所有文件|*.*"
		};
		if (openFileDialog.ShowDialog() == true && _vm != null)
		{
			_vm.HomeworkFilePath = openFileDialog.FileName;
		}
	}

	private void BrowseHomeworkFolder_Click(object sender, RoutedEventArgs e)
	{
		FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
		{
			Description = "选择要提交的作业文件夹",
			UseDescriptionForTitle = true
		};
		if (folderBrowserDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && _vm != null)
		{
			_vm.HomeworkFilePath = folderBrowserDialog.SelectedPath;
		}
	}

	private void CopyChatMessage_Click(object sender, RoutedEventArgs e)
	{
		if (sender is MenuItem { DataContext: ChatDisplayItem dataContext } && !string.IsNullOrEmpty(dataContext.Content))
		{
			try
			{
				System.Windows.Clipboard.SetText(dataContext.Content);
			}
			catch
			{
			}
		}
	}

	private void ChatImageThumbnail_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: ChatDisplayItem dataContext } && !string.IsNullOrEmpty(dataContext.ImageData))
		{
			ImageViewerWindow imageViewerWindow = new ImageViewerWindow(dataContext.ImageData);
			imageViewerWindow.Owner = this;
			imageViewerWindow.Show();
		}
	}

	private void ChatList_SuppressBringIntoView(object sender, RequestBringIntoViewEventArgs e)
	{
		e.Handled = true;
	}

	private void StudentNewMsgBanner_Click(object sender, MouseButtonEventArgs e)
	{
		_pendingStudentNewMessages = 0;
		StudentNewMsgBanner.Visibility = Visibility.Collapsed;
		GetStudentChatScrollViewer()?.ScrollToEnd();
	}

	private void StudentChatScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (sender is ScrollViewer scrollViewer)
		{
			_isStudentChatAtBottom = scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 8.0;
			if (_isStudentChatAtBottom && _pendingStudentNewMessages > 0)
			{
				_pendingStudentNewMessages = 0;
				StudentNewMsgBanner.Visibility = Visibility.Collapsed;
			}
		}
	}

	private ScrollViewer? GetStudentChatScrollViewer()
	{
		if (_studentChatScrollViewer != null)
		{
			return _studentChatScrollViewer;
		}
		if (StudentChatListBox == null)
		{
			return null;
		}
		StudentChatListBox.ApplyTemplate();
		_studentChatScrollViewer = (StudentChatListBox.Template.FindName("ScrollViewer", StudentChatListBox) as ScrollViewer) ?? FindVisualChild<ScrollViewer>(StudentChatListBox);
		if (_studentChatScrollViewer != null)
		{
			_studentChatScrollViewer.ScrollChanged += StudentChatScrollViewer_ScrollChanged;
		}
		return _studentChatScrollViewer;
	}

	private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
	{
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(parent, i);
			if (child is T result)
			{
				return result;
			}
			T val = FindVisualChild<T>(child);
			if (val != null)
			{
				return val;
			}
		}
		return null;
	}

	private void ReceivedFileList_DoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (!(sender is System.Windows.Controls.ListBox { SelectedItem: ReceivedFileItem selectedItem }) || string.IsNullOrEmpty(selectedItem.FolderPath) || !Directory.Exists(selectedItem.FolderPath))
		{
			return;
		}
		try
		{
			if (File.Exists(selectedItem.SavePath))
			{
				Process.Start("explorer.exe", "/select,\"" + selectedItem.SavePath + "\"");
			}
			else
			{
				Process.Start("explorer.exe", selectedItem.FolderPath);
			}
		}
		catch
		{
		}
	}

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		if (!_isRealExiting)
		{
			e.Cancel = true;
			Hide();
		}
	}

	private void Window_StateChanged(object sender, EventArgs e)
	{
		if (base.WindowState == WindowState.Minimized)
		{
			Hide();
		}
	}

	[BeginMutation]
	public void TryOpenSettings()
	{
		InputDialog inputDialog = new InputDialog("设置验证", "请输入设置密码：");
		if (inputDialog.ShowDialog() != true)
		{
			return;
		}
		if (ComputeSha256(inputDialog.InputText) == _exitPwdHash)
		{
			if (_vm != null)
			{
				new StudentSettingsWindow(_vm).ShowDialog();
			}
		}
		else
		{
			System.Windows.MessageBox.Show("密码错误，无法进入设置。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	[BeginMutation]
	private void TryPasswordExit()
	{
		UninstallAuthWindow uninstallAuthWindow = new UninstallAuthWindow(null, isExitMode: true);
		if (uninstallAuthWindow.ShowDialog() == true && uninstallAuthWindow.IsAuthorized)
		{
			RealExit();
		}
	}

	public void RealExit()
	{
		_isRealExiting = true;
		try
		{
			SystemEvents.SessionSwitch -= OnSessionSwitch;
			GuardianNotifier.NotifyGracefulExit();
			_vm?.Dispose();
			_topBar?.Close();
			_trayIcon?.Dispose();
		}
		catch
		{
		}
		System.Windows.Application.Current.Shutdown();
	}

	private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
	{
		switch (e.Reason)
		{
		case SessionSwitchReason.ConsoleDisconnect:
		case SessionSwitchReason.RemoteDisconnect:
			_vm?.PauseForInactiveSession();
			break;
		case SessionSwitchReason.ConsoleConnect:
		case SessionSwitchReason.RemoteConnect:
			_vm?.ResumeForActiveSession();
			break;
		}
	}

	[BeginMutation]
	private static string ComputeSha256(string input)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
	}

}
