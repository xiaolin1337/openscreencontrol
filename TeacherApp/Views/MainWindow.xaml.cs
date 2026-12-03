using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Shared.Enums;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class MainWindow : Window
{
	private NotifyIcon? _trayIcon;

	private bool _isReallyClosing;

	private bool _lastWasMaximized;

	private FloatingToolWindow? _floatingWindow;

	private BroadcastOverlayWindow? _broadcastOverlay;

	private Rectangle? _currentRegionCropRect;

	private Rect _preSeatMapRect;

	private WindowState _preSeatMapWindowState;

	private bool _hasPreSeatMapState;

	private bool _pendingSeatMapAutoFit;

	private const int WM_SYSCOMMAND = 274;

	private const int SC_MINIMIZE = 61472;

	private const int SW_RESTORE = 9;

	private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;

	private const int WM_HOTKEY = 786;

	private const int HOTKEY_ID_SCREEN_PEN = 9002;

	private const int HOTKEY_ID_MOUSE_FOCUS_LOCK = 9005;

	private const uint VK_Q = 81u;

	private bool _isScreenPenHotkeyRegistered;

	private bool _isMouseFocusLockHotkeyRegistered;

	private nint _mainWindowHwnd = IntPtr.Zero;

	private DispatcherTimer? _rightPanelAutoReturnTimer;

	private int _rightPanelIdleSeconds;

	private const int RightPanelAutoReturnDelaySeconds = 30;

	private static readonly System.Windows.Media.FontFamily EmojiMenuFont = new System.Windows.Media.FontFamily("Segoe UI, Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei UI");

	private DeviceInfo? _lastClickedDevice;

	private bool _isDragging;

	private System.Windows.Point? _dragStart;

	private const double DragThreshold = 5.0;

	private double _savedRightPanelWidth = 380.0;

	private double? _widthBeforeExtPanelOpen;





























	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int nCmdShow);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnregisterHotKey(nint hWnd, int id);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

	private static void DisableDwmTransitions(nint hwnd)
	{
		if (hwnd == IntPtr.Zero)
		{
			return;
		}
		try
		{
			int attrValue = 1;
			DwmSetWindowAttribute(hwnd, 3, ref attrValue, 4);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("禁用 DWM 窗口动画失败: " + ex.Message);
		}
	}

	public MainWindow()
	{
		InitializeComponent();
		InitializeRightPanelAutoReturn();
		InitializeTrayIcon();
		base.StateChanged += MainWindow_StateChanged;
		base.Loaded += MainWindow_Loaded;
		base.SourceInitialized += delegate
		{
			_mainWindowHwnd = new WindowInteropHelper(this).Handle;
			HwndSource.FromHwnd(_mainWindowHwnd)?.AddHook(WndProc);
			RegisterGlobalHotkeys(_mainWindowHwnd);
			DisableDwmTransitions(_mainWindowHwnd);
		};
		base.Closed += delegate
		{
			UnregisterGlobalHotkeys(_mainWindowHwnd);
		};
	}

	private void MainWindow_Loaded(object sender, RoutedEventArgs e)
	{
		string text = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
		int num = text.IndexOf('+');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		TeacherVersionText.Text = "v" + text;
		object dataContext = base.DataContext;
		MainViewModel vm = dataContext as MainViewModel;
		if (vm == null)
		{
			return;
		}
		vm.PropertyChanged += delegate(object? s, PropertyChangedEventArgs args)
		{
			try
			{
				if (args.PropertyName == "ViewMode")
				{
					base.Dispatcher.InvokeAsync(delegate
					{
						HandleViewModeWindowResize(vm.ViewMode);
					});
				}
				else if (args.PropertyName == "IsBroadcasting")
				{
					if (vm.IsBroadcasting)
					{
						ShowBroadcastModeNotification(vm.IsBroadcastWindowMode ? "\ud83d\udcfa 窗口模式" : "\ud83d\udda5\ufe0f 全屏模式");
						AnimateMinimizeToFloatingWindow();
					}
					UpdateOverlayState(vm);
				}
				else if (args.PropertyName == "IsWindowCaptureBroadcast" || args.PropertyName == "IsRegionBroadcast" || args.PropertyName == "RegionCropRect" || args.PropertyName == "SelectedBroadcastWindow" || args.PropertyName == "CurrentBroadcastDisplayMode" || args.PropertyName == "IsMouseFocusBroadcast" || args.PropertyName == "ShowMouseFocusOverlay")
				{
					UpdateOverlayState(vm);
				}
				else if (args.PropertyName == "IsBroadcastWindowMode" && vm.IsBroadcasting)
				{
					ShowBroadcastModeNotification(vm.IsBroadcastWindowMode ? "\ud83d\udcfa 窗口模式" : "\ud83d\udda5\ufe0f 全屏模式");
				}
				else if (args.PropertyName == "IsBroadcastWindowPaused" && vm.IsBroadcasting)
				{
					ShowBroadcastModeNotification(vm.IsBroadcastWindowPaused ? "⏸ 窗口广播已暂停" : "▶ 窗口广播已恢复");
				}
				else if (args.PropertyName == "IsMessagePanelExpanded")
				{
					if (vm.IsMessagePanelExpanded && RightPanelColumn.ActualWidth < 450.0)
					{
						SetRightPanelWidth(Math.Min(650.0, Math.Max(420.0, base.ActualWidth * 0.55)));
					}
					else if (!vm.IsMessagePanelExpanded && RightPanelColumn.ActualWidth >= 450.0)
					{
						SetRightPanelWidth(380.0);
					}
				}
				else if (args.PropertyName == "IsExtPanelOpen")
				{
					if (vm.IsExtPanelOpen)
					{
						if (RightPanelColumn.ActualWidth < 600.0 && RightPanelColumn.ActualWidth > 0.0)
						{
							_widthBeforeExtPanelOpen = RightPanelColumn.ActualWidth;
							SetRightPanelWidth(Math.Min(680.0, Math.Max(580.0, base.ActualWidth * 0.55)));
						}
					}
					else if (_widthBeforeExtPanelOpen.HasValue)
					{
						double value = _widthBeforeExtPanelOpen.Value;
						_widthBeforeExtPanelOpen = null;
						SetRightPanelWidth(value);
					}
					else if (RightPanelColumn.ActualWidth >= 550.0)
					{
						SetRightPanelWidth(380.0);
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("广播状态变更 UI 处理异常（已忽略）: " + ex.Message);
			}
		};
		vm.WindowBroadcastFocusLost += delegate(bool focusLost)
		{
			if (focusLost)
			{
				ShowBroadcastModeNotification("⚠ 已离开广播窗口");
			}
		};
		vm.RequestActivateWindow += BringWindowToFront;
		vm.RequestScrollToDevice += ScrollToDevice;
		vm.RequestOpenFullscreenMonitor += delegate(DeviceInfo device)
		{
			base.Dispatcher.Invoke(delegate
			{
				OpenFullscreenMonitor(device);
			});
		};
		vm.RequestScrollToBottom += delegate
		{
			base.Dispatcher.InvokeAsync(delegate
			{
				try
				{
					if (ChatItemsListBox != null && ChatItemsListBox.Items.Count > 0)
					{
						ChatItemsListBox.ScrollIntoView(ChatItemsListBox.Items[ChatItemsListBox.Items.Count - 1]);
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("滚动聊天列表异常: " + ex.Message);
				}
			});
		};
		if (ThumbnailScrollViewer != null)
		{
			vm.UpdateAvailableWidth(ThumbnailScrollViewer.ViewportWidth);
		}
		if (vm.ViewMode == "seat_map")
		{
			base.Dispatcher.InvokeAsync(delegate
			{
				HandleViewModeWindowResize(vm.ViewMode);
			});
		}
		System.Windows.DataObject.AddPastingHandler(TeacherChatInputBox, delegate(object s, DataObjectPastingEventArgs e2)
		{
			if (TryHandleChatImagePaste())
			{
				e2.CancelCommand();
				e2.Handled = true;
			}
		});
	}

	private void TeacherChatInputBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && TryHandleChatImagePaste())
		{
			e.Handled = true;
		}
		else if (e.Key == Key.Return && !IsImeComposing(e) && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0 && base.DataContext is MainViewModel mainViewModel)
		{
			e.Handled = true;
			mainViewModel.SendChatCommand.ExecuteAsync(null);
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
		if (bitmapSource != null && !string.IsNullOrEmpty(text) && base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.SetPendingChatImage(bitmapSource, text);
			return true;
		}
		return false;
	}

	public static void ShowBroadcastModeNotification(string modeText)
	{
		Window overlay = new Window
		{
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = System.Windows.Media.Brushes.Transparent,
			Topmost = true,
			ShowInTaskbar = false,
			ResizeMode = ResizeMode.NoResize,
			Width = 380.0,
			Height = 120.0,
			WindowStartupLocation = WindowStartupLocation.CenterScreen
		};
		Border content = new Border
		{
			CornerRadius = new CornerRadius(16.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 15, 23, 42)),
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 56, 189, 248)),
			BorderThickness = new Thickness(1.5),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Child = new TextBlock
			{
				Text = modeText,
				FontSize = 24.0,
				FontWeight = FontWeights.Bold,
				Foreground = System.Windows.Media.Brushes.White,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		overlay.Content = content;
		overlay.Show();
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2.0)
		};
		timer.Tick += delegate
		{
			timer.Stop();
			try
			{
				overlay.Close();
			}
			catch
			{
			}
		};
		timer.Start();
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == NativeMethods.WM_SHOWAPP)
		{
			RestoreFromTray();
			handled = true;
		}
		else if (msg == 274 && (((IntPtr)wParam).ToInt32() & 0xFFF0) == 61472)
		{
			handled = true;
			AnimateMinimizeToFloatingWindow();
		}
		else if (msg == 274 && (((IntPtr)wParam).ToInt32() & 0xFFF0) == 61728)
		{
			HideFloatingWindow();
		}
		else if (msg == 786)
		{
			switch (((IntPtr)wParam).ToInt32())
			{
			case 9002:
				handled = true;
				ScreenPenWindow.Launch(base.DataContext as MainViewModel);
				break;
			case 9005:
				if (base.DataContext is MainViewModel { IsBroadcasting: not false, IsMouseFocusBroadcast: not false } mainViewModel)
				{
					handled = true;
					mainViewModel.ToggleMouseFocusLock();
				}
				break;
			}
		}
		return IntPtr.Zero;
	}

	private void RegisterGlobalHotkeys(nint hwnd)
	{
		bool flag = RegisterHotKey(hwnd, 9002, 16387u, 65u);
		if (!flag)
		{
			flag = RegisterHotKey(hwnd, 9002, 3u, 65u);
		}
		if (flag)
		{
			_isScreenPenHotkeyRegistered = true;
			SimpleLogger.Info("全局屏幕画笔/截图热键 [Ctrl+Alt+A] 注册成功");
		}
		else
		{
			int lastWin32Error = Marshal.GetLastWin32Error();
			SimpleLogger.Warn($"全局屏幕画笔/截图热键 [Ctrl+Alt+A] 注册失败，可能已被占用，错误码: {lastWin32Error}");
		}
		bool flag2 = RegisterHotKey(hwnd, 9005, 16385u, 81u);
		if (!flag2)
		{
			flag2 = RegisterHotKey(hwnd, 9005, 1u, 81u);
		}
		if (flag2)
		{
			_isMouseFocusLockHotkeyRegistered = true;
			SimpleLogger.Info("全局鼠标焦点锁定热键 [Alt+Q] 注册成功");
			return;
		}
		int lastWin32Error2 = Marshal.GetLastWin32Error();
		SimpleLogger.Warn($"全局鼠标焦点锁定热键 [Alt+Q] 注册失败，可能已被占用，错误码: {lastWin32Error2}");
	}

	private void UnregisterGlobalHotkeys(nint hwnd)
	{
		if (_isScreenPenHotkeyRegistered && hwnd != IntPtr.Zero)
		{
			UnregisterHotKey(hwnd, 9002);
			_isScreenPenHotkeyRegistered = false;
		}
		if (_isMouseFocusLockHotkeyRegistered && hwnd != IntPtr.Zero)
		{
			UnregisterHotKey(hwnd, 9005);
			_isMouseFocusLockHotkeyRegistered = false;
		}
	}

	private void InitializeTrayIcon()
	{
		_trayIcon = new NotifyIcon
		{
			Text = "智慧课堂 - 教师端",
			Visible = true
		};
		try
		{
			_trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
		}
		catch
		{
			_trayIcon.Icon = SystemIcons.Application;
		}
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
		contextMenuStrip.Items.Add("显示主窗口", null, delegate
		{
			RestoreFromTray();
		});
		contextMenuStrip.Items.Add(new ToolStripSeparator());
		contextMenuStrip.Items.Add("退出教师端", null, delegate
		{
			RealClose();
		});
		_trayIcon.ContextMenuStrip = contextMenuStrip;
		_trayIcon.DoubleClick += delegate
		{
			RestoreFromTray();
		};
	}

	private void MainWindow_StateChanged(object? sender, EventArgs e)
	{
		if (base.WindowState == WindowState.Minimized)
		{
			ShowFloatingWindow();
		}
		else if (base.WindowState == WindowState.Normal || base.WindowState == WindowState.Maximized)
		{
			HideFloatingWindow();
			Activate();
		}
	}

	private void EnsureFloatingWindowCreated()
	{
		if (_floatingWindow == null && base.DataContext is MainViewModel viewModel)
		{
			_floatingWindow = new FloatingToolWindow(viewModel);
			_floatingWindow.RestoreRequested += RestoreFromTray;
			_floatingWindow.InteractionRequested += OnFloatingInteractionRequested;
			Rect mainWorkAreaDip = GetMainWorkAreaDip();
			System.Windows.Size size = _floatingWindow.MeasureDesiredSize();
			_floatingWindow.Left = mainWorkAreaDip.Right - size.Width;
			_floatingWindow.Top = Math.Max(mainWorkAreaDip.Top, Math.Min(mainWorkAreaDip.Top + 200.0, mainWorkAreaDip.Bottom - size.Height));
		}
	}

	private void ShowFloatingWindow(bool playEntrance = true)
	{
		EnsureFloatingWindowCreated();
		if (_floatingWindow != null)
		{
			_floatingWindow.PrepareForShow();
			_floatingWindow.Show();
			_floatingWindow.Topmost = true;
			if (playEntrance)
			{
				_floatingWindow.PlayEntranceAnimation();
			}
		}
	}

	private void HideFloatingWindow()
	{
		_floatingWindow?.Hide();
	}

	private void AnimateMinimizeToFloatingWindow()
	{
		if (base.WindowState == WindowState.Minimized || !base.IsVisible)
		{
			return;
		}
		try
		{
			_lastWasMaximized = base.WindowState == WindowState.Maximized;
			EnsureFloatingWindowCreated();
			base.WindowState = WindowState.Minimized;
			ShowFloatingWindow();
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("最小化为悬浮窗异常: " + ex.Message);
			base.WindowState = WindowState.Minimized;
			ShowFloatingWindow();
		}
	}

	private Rect GetMainWorkAreaDip()
	{
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			Rectangle workingArea = ((handle != IntPtr.Zero) ? Screen.FromHandle(handle) : Screen.PrimaryScreen).WorkingArea;
			DpiScale dpi = VisualTreeHelper.GetDpi(this);
			return new Rect((double)workingArea.Left / dpi.DpiScaleX, (double)workingArea.Top / dpi.DpiScaleY, (double)workingArea.Width / dpi.DpiScaleX, (double)workingArea.Height / dpi.DpiScaleY);
		}
		catch
		{
			return SystemParameters.WorkArea;
		}
	}

	private void AnimateRestoreFromFloatingWindow()
	{
		try
		{
			HideFloatingWindow();
			base.WindowState = (_lastWasMaximized ? WindowState.Maximized : WindowState.Normal);
			Show();
			Activate();
			nint handle = new WindowInteropHelper(this).Handle;
			if (handle != IntPtr.Zero)
			{
				SetForegroundWindow(handle);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("从悬浮窗还原主窗口异常: " + ex.Message);
			HideFloatingWindow();
			Show();
			base.WindowState = WindowState.Normal;
			Activate();
			BringWindowToFront();
		}
	}

	private void RestoreFromTray()
	{
		AnimateRestoreFromFloatingWindow();
	}

	private void BringWindowToFront()
	{
		base.Dispatcher.Invoke(delegate
		{
			if (base.WindowState == WindowState.Minimized)
			{
				base.WindowState = WindowState.Normal;
			}
			Show();
			bool topmost = base.Topmost;
			base.Topmost = true;
			base.Topmost = topmost;
			Activate();
			nint handle = new WindowInteropHelper(this).Handle;
			if (handle != IntPtr.Zero)
			{
				ShowWindow(handle, 9);
				SetForegroundWindow(handle);
			}
		});
	}

	private void ScrollToDevice(DeviceInfo device)
	{
		base.Dispatcher.Invoke(delegate
		{
			try
			{
				if (base.DataContext is MainViewModel mainViewModel)
				{
					if (mainViewModel.IsListView)
					{
						DeviceListView?.ScrollIntoView(device);
					}
					else
					{
						FrameworkElement frameworkElement = null;
						if (mainViewModel.EnableLoginGrouping)
						{
							if (LoggedInThumbnailItemsControl != null)
							{
								int num = LoggedInThumbnailItemsControl.Items.IndexOf(device);
								if (num >= 0)
								{
									LoggedInThumbnailItemsControl.UpdateLayout();
									frameworkElement = LoggedInThumbnailItemsControl.ItemContainerGenerator.ContainerFromIndex(num) as FrameworkElement;
								}
							}
							if (frameworkElement == null && UnloggedThumbnailItemsControl != null)
							{
								int num2 = UnloggedThumbnailItemsControl.Items.IndexOf(device);
								if (num2 >= 0)
								{
									UnloggedThumbnailItemsControl.UpdateLayout();
									frameworkElement = UnloggedThumbnailItemsControl.ItemContainerGenerator.ContainerFromIndex(num2) as FrameworkElement;
								}
							}
						}
						else if (FlatThumbnailItemsControl != null)
						{
							int num3 = FlatThumbnailItemsControl.Items.IndexOf(device);
							if (num3 >= 0)
							{
								FlatThumbnailItemsControl.UpdateLayout();
								frameworkElement = FlatThumbnailItemsControl.ItemContainerGenerator.ContainerFromIndex(num3) as FrameworkElement;
							}
						}
						if (frameworkElement != null)
						{
							System.Windows.Point point = frameworkElement.TransformToAncestor(ThumbnailScrollViewer).Transform(new System.Windows.Point(0.0, 0.0));
							ThumbnailScrollViewer.ScrollToVerticalOffset(ThumbnailScrollViewer.VerticalOffset + point.Y - 60.0);
						}
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("滚动定位学生卡片失败（已忽略）: " + ex.Message);
			}
		});
	}

	private void OnFloatingInteractionRequested()
	{
		RestoreFromTray();
	}

	private void RealClose()
	{
		if (_isReallyClosing)
		{
			return;
		}
		_isReallyClosing = true;
		if (StyledMessageBox.Show("确定要退出教师端吗？", "确认退出", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			_isReallyClosing = false;
			return;
		}
		try
		{
			Hide();
		}
		catch (InvalidOperationException)
		{
		}
		try
		{
			_floatingWindow?.Hide();
		}
		catch (InvalidOperationException)
		{
		}
		_trayIcon?.Dispose();
		Thread thread = new Thread((ThreadStart)delegate
		{
			Thread.Sleep(5000);
			try
			{
				Process.GetCurrentProcess().Kill();
			}
			catch
			{
			}
		});
		thread.IsBackground = true;
		thread.Name = "ExitWatchdog";
		thread.Start();
		Task.Run(async delegate
		{
			try
			{
				object dataContext = base.DataContext;
				MainViewModel vm = dataContext as MainViewModel;
				if (vm != null)
				{
					await Task.WhenAny(Task.Run(delegate
					{
						vm.Dispose();
					}), Task.Delay(3000));
				}
			}
			catch (Exception ex3)
			{
				SimpleLogger.Warn("退出清理异常，执行强制退出: " + ex3.Message);
			}
			finally
			{
				try
				{
					Process.GetCurrentProcess().Kill();
				}
				catch
				{
					Environment.Exit(0);
				}
			}
		});
	}

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		if (!_isReallyClosing)
		{
			e.Cancel = true;
			AnimateMinimizeToFloatingWindow();
		}
	}

	private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		IInputElement focusedElement = Keyboard.FocusedElement;
		if (focusedElement is System.Windows.Controls.TextBox || focusedElement is System.Windows.Controls.RichTextBox || focusedElement is PasswordBox)
		{
			return;
		}
		if (e.Key == Key.System && (e.SystemKey == Key.LeftAlt || e.SystemKey == Key.RightAlt))
		{
			e.Handled = true;
			return;
		}
		if (((e.Key == Key.System) ? e.SystemKey : e.Key) == Key.F10)
		{
			ModifierKeys modifiers = Keyboard.Modifiers;
			bool flag = (modifiers & ModifierKeys.Control) != 0;
			bool flag2 = (modifiers & ModifierKeys.Alt) != 0;
			bool flag3 = (modifiers & ModifierKeys.Shift) != 0;
			if (flag && flag2 && flag3 && base.DataContext is MainViewModel mainViewModel)
			{
				mainViewModel.ToggleMaintenanceModeCommand.Execute(null);
				e.Handled = true;
				return;
			}
		}
		if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			if (!(base.DataContext is MainViewModel mainViewModel2))
			{
				return;
			}
			foreach (DeviceInfo device in mainViewModel2.Devices)
			{
				device.IsSelected = true;
			}
			mainViewModel2.RefreshHasSelectedStudents();
			e.Handled = true;
		}
		else if (e.Key == Key.Escape)
		{
			DeselectAllDevices();
			e.Handled = true;
		}
	}

	private void BrowseFile_Click(object sender, RoutedEventArgs e)
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Title = "选择要分发的文件",
			Filter = "所有文件|*.*"
		};
		if (openFileDialog.ShowDialog() == true && base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.FileDistributePath = openFileDialog.FileName;
		}
	}

	private void OpenFileDistribute_Click(object sender, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		MainViewModel vm = dataContext as MainViewModel;
		if (vm == null)
		{
			return;
		}
		FileDistributeWindow fileDistributeWindow = new FileDistributeWindow();
		fileDistributeWindow.Owner = this;
		fileDistributeWindow.ViewModel = vm;
		fileDistributeWindow.Closed += delegate
		{
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				if (!vm.IsBroadcasting && base.WindowState == WindowState.Minimized)
				{
					base.WindowState = WindowState.Normal;
				}
				Activate();
			}, DispatcherPriority.ApplicationIdle);
		};
		fileDistributeWindow.Show();
	}

	private void BroadcastWindowCombo_DropDownOpened(object sender, EventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.RefreshBroadcastWindowsCommand.Execute(null);
		}
	}

	private void BroadcastSplitArrow_Click(object sender, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		MainViewModel vm = dataContext as MainViewModel;
		if (vm != null)
		{
			vm.RefreshBroadcastWindowsCommand.Execute(null);
			ContextMenu contextMenu = new ContextMenu
			{
				FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei")
			};
			BroadcastWindowMenuBuilder.PopulateWindowSelectionItems(vm, contextMenu.Items, delegate(WindowItem? w)
			{
				vm.SelectBroadcastWindowCommand.Execute(w);
			});
			contextMenu.Items.Add(new Separator());
			MenuItem menuItem = new MenuItem
			{
				Header = "✂  区域广播（手动划区域）",
				FontWeight = FontWeights.SemiBold
			};
			menuItem.Click += StartRegionBroadcast_Click;
			contextMenu.Items.Add(menuItem);
			contextMenu.PlacementTarget = BroadcastSplitArrowBtn;
			contextMenu.Placement = PlacementMode.Bottom;
			contextMenu.IsOpen = true;
		}
	}

	private void BroadcastWindowMenuBtn_Click(object sender, RoutedEventArgs e)
	{
		BroadcastSplitArrow_Click(sender, e);
	}

	private async void StartRegionBroadcast_Click(object sender, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		if (dataContext is MainViewModel vm)
		{
			bool floatingWasVisible = _floatingWindow?.IsVisible ?? false;
			_floatingWindow?.Hide();
			await Task.Delay(150);
			RegionSelectOverlay regionSelectOverlay = new RegionSelectOverlay();
			bool num = regionSelectOverlay.ShowDialog() == true && regionSelectOverlay.SelectedRegion.HasValue;
			if (floatingWasVisible)
			{
				_floatingWindow?.Show();
			}
			if (num)
			{
				Rect value = regionSelectOverlay.SelectedRegion.Value;
				DpiScale dpi = VisualTreeHelper.GetDpi(this);
				Rectangle rectangle = new Rectangle((int)(value.X * dpi.DpiScaleX), (int)(value.Y * dpi.DpiScaleY), (int)(value.Width * dpi.DpiScaleX), (int)(value.Height * dpi.DpiScaleY));
				_currentRegionCropRect = rectangle;
				await vm.StartRegionBroadcastAsync(rectangle);
			}
		}
	}

	private async void OpenCollectHomework_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			HomeworkCollectDialog homeworkCollectDialog = new HomeworkCollectDialog
			{
				Owner = this
			};
			if (homeworkCollectDialog.ShowDialog() == true)
			{
				mainViewModel.HomeworkTitle = homeworkCollectDialog.HomeworkTitle;
				mainViewModel.HomeworkCollectMode = homeworkCollectDialog.CollectMode;
				mainViewModel.HomeworkNamingMode = homeworkCollectDialog.NamingMode;
				mainViewModel.HomeworkMaxFileSizeMB = homeworkCollectDialog.MaxFileSizeMB;
				await mainViewModel.CollectHomeworkCommand.ExecuteAsync(null);
			}
		}
	}

	private async void OpenSendNotice_Click(object sender, RoutedEventArgs e)
	{
		NoticeInputWindow noticeInputWindow = new NoticeInputWindow
		{
			Owner = this
		};
		if (noticeInputWindow.ShowDialog() == true && base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.NoticeTitle = noticeInputWindow.NoticeTitle;
			mainViewModel.NoticeContent = noticeInputWindow.ResultContent;
			mainViewModel.NoticeDismissDelay = noticeInputWindow.DismissDelay;
			await mainViewModel.SendNoticeCommand.ExecuteAsync(null);
		}
	}

	private void OpenUrlDialog_Click(object sender, RoutedEventArgs e)
	{
		OpenUrlWindow openUrlWindow = new OpenUrlWindow(base.DataContext as MainViewModel);
		openUrlWindow.Owner = this;
		openUrlWindow.ShowDialog();
	}

	public static void OpenOrActivateRemoteAppManage(MainViewModel vm, List<string>? targetIds = null, Window? preferredOwner = null)
	{
		RemoteAppManageDialog remoteAppManageDialog = System.Windows.Application.Current?.Windows.OfType<RemoteAppManageDialog>().FirstOrDefault();
		if (remoteAppManageDialog != null)
		{
			if (targetIds == null || targetIds.Count == 0)
			{
				if (remoteAppManageDialog.WindowState == WindowState.Minimized)
				{
					remoteAppManageDialog.WindowState = WindowState.Normal;
				}
				remoteAppManageDialog.Activate();
				remoteAppManageDialog.Focus();
				return;
			}
			remoteAppManageDialog.Close();
		}
		RemoteAppManageDialog remoteAppManageDialog2 = new RemoteAppManageDialog(vm, targetIds);
		FullscreenMonitorWindow fullscreenMonitorWindow = System.Windows.Application.Current?.Windows.OfType<FullscreenMonitorWindow>().FirstOrDefault((FullscreenMonitorWindow w) => w.IsVisible);
		if (preferredOwner != null && preferredOwner.IsVisible)
		{
			remoteAppManageDialog2.Owner = preferredOwner;
			if (preferredOwner.Topmost)
			{
				remoteAppManageDialog2.Topmost = true;
			}
		}
		else if (fullscreenMonitorWindow != null)
		{
			remoteAppManageDialog2.Owner = fullscreenMonitorWindow;
			remoteAppManageDialog2.Topmost = true;
		}
		else if (System.Windows.Application.Current?.MainWindow != null && System.Windows.Application.Current.MainWindow.IsVisible)
		{
			remoteAppManageDialog2.Owner = System.Windows.Application.Current.MainWindow;
		}
		remoteAppManageDialog2.Show();
	}

	private void OpenRemoteAppManage_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel vm)
		{
			OpenOrActivateRemoteAppManage(vm, null, this);
		}
	}

	private void CmbClassroomMode_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Return)
		{
			e.Handled = true;
		}
	}

	private void ClassroomModeItem_Click(object sender, MouseButtonEventArgs e)
	{
		if (!(sender is ComboBoxItem comboBoxItem))
		{
			return;
		}
		object dataContext = base.DataContext;
		MainViewModel vm = dataContext as MainViewModel;
		if (vm == null)
		{
			return;
		}
		e.Handled = true;
		CmbClassroomMode.IsDropDownOpen = false;
		string targetMode = comboBoxItem.Tag?.ToString() ?? "";
		if (!(vm.ClassroomMode == targetMode))
		{
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				vm.RequestClassroomModeChange(targetMode);
			}, DispatcherPriority.Background);
		}
	}

	private void DeselectAllDevices()
	{
		if (!(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		foreach (DeviceInfo device in mainViewModel.Devices)
		{
			device.IsSelected = false;
		}
		mainViewModel.RefreshHasSelectedStudents();
	}

	private void OverviewSendNotice_Click(object sender, RoutedEventArgs e)
	{
		DeselectAllDevices();
		OpenSendNotice_Click(sender, e);
	}

	private void OverviewOpenUrl_Click(object sender, RoutedEventArgs e)
	{
		DeselectAllDevices();
		OpenUrlDialog_Click(sender, e);
	}

	private void OverviewCollectHomework_Click(object sender, RoutedEventArgs e)
	{
		DeselectAllDevices();
		OpenCollectHomework_Click(sender, e);
	}

	private void OpenHomeworkFolder_Click(object sender, RoutedEventArgs e)
	{
		if (!(base.DataContext is MainViewModel mainViewModel) || string.IsNullOrEmpty(mainViewModel.HomeworkSavePath))
		{
			return;
		}
		try
		{
			if (Directory.Exists(mainViewModel.HomeworkSavePath))
			{
				Process.Start("explorer.exe", mainViewModel.HomeworkSavePath);
			}
		}
		catch
		{
		}
	}

	private void ThumbnailCard_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext })
		{
			HandleDeviceCardClick(dataContext, e);
		}
	}

	private void SeatMapCell_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: SeatMapCell dataContext })
		{
			DeviceInfo device = dataContext.Device;
			if (device != null)
			{
				HandleDeviceCardClick(device, e, GetSeatMapDeviceOrder());
			}
		}
	}

	private void SeatViolationBtn_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (!(sender is FrameworkElement { Tag: var tag } frameworkElement))
		{
			return;
		}
		SeatMapCell cell = tag as SeatMapCell;
		if (cell == null)
		{
			return;
		}
		DeviceInfo device = cell.Device;
		if (device == null)
		{
			return;
		}
		object dataContext = base.DataContext;
		MainViewModel vm = dataContext as MainViewModel;
		if (vm == null)
		{
			return;
		}
		ContextMenu cm = new ContextMenu
		{
			FontFamily = EmojiMenuFont
		};
		MenuItem newItem = new MenuItem
		{
			Header = $"机位 #{cell.SeatNumber:D2} - {device.DisplayName}",
			IsEnabled = false,
			FontWeight = FontWeights.Bold,
			FontFamily = EmojiMenuFont,
			Padding = new Thickness(8.0, 4.0, 8.0, 4.0)
		};
		cm.Items.Add(newItem);
		cm.Items.Add(new Separator());
		AddViolationItem("\ud83d\udcf1\ufe0f", "玩手机");
		AddViolationItem("\ud83d\udca4\ufe0f", "睡觉");
		AddViolationItem("\ud83d\udde3\ufe0f", "大声讲话");
		AddViolationItem("\ud83c\udfae\ufe0f", "玩游戏");
		AddViolationItem("\ud83c\udf10\ufe0f", "浏览无关网页");
		cm.Items.Add(new Separator());
		MenuItem menuItem = new MenuItem
		{
			Header = "\ud83e\uddf9\ufe0f 清除违纪记录",
			FontFamily = EmojiMenuFont,
			IsEnabled = device.HasViolation,
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0)
		};
		menuItem.Click += delegate
		{
			if (StyledMessageBox.Show($"确定要清除【机位 #{cell.SeatNumber:D2} - {device.DisplayName}】的违纪记录吗？", "确认清除违纪", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
			{
				vm.ClearViolation(device);
				vm.StatusText = "已清除 " + device.DisplayName + " 的违纪记录";
			}
		};
		cm.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = "\ud83d\udccb 查看违纪历史...",
			FontFamily = EmojiMenuFont,
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0)
		};
		menuItem2.Click += delegate
		{
			ViolationHistoryWindow violationHistoryWindow = new ViolationHistoryWindow(device);
			violationHistoryWindow.Owner = this;
			violationHistoryWindow.ShowDialog();
		};
		cm.Items.Add(menuItem2);
		cm.PlacementTarget = frameworkElement;
		cm.Placement = PlacementMode.Bottom;
		cm.IsOpen = true;
		void AddViolationItem(string icon, string name)
		{
			MenuItem menuItem3 = new MenuItem
			{
				Header = icon + "  " + name,
				FontFamily = EmojiMenuFont,
				Padding = new Thickness(8.0, 5.0, 8.0, 5.0)
			};
			menuItem3.Click += delegate
			{
				if (StyledMessageBox.Show($"确定要将【机位 #{cell.SeatNumber:D2} - {device.DisplayName}】设为【{name}】吗？", "确认标记违纪", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
				{
					vm.MarkDeviceViolation(device, name, $"机位 #{cell.SeatNumber:D2}");
				}
			};
			cm.Items.Add(menuItem3);
		}
	}

	private void SeatMapUnassignedDevice_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext })
		{
			HandleDeviceCardClick(dataContext, e, GetSeatMapDeviceOrder());
		}
	}

	private void SeatMapScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		UpdateSeatMapUnassignedMaxWidth();
		if (_pendingSeatMapAutoFit && e.NewSize.Width > 100.0 && TryFitSeatMapToWindow(showStatusText: false))
		{
			_pendingSeatMapAutoFit = false;
		}
	}

	private void SeatMapContentPanel_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		if (_pendingSeatMapAutoFit && e.NewSize.Width > 100.0 && TryFitSeatMapToWindow(showStatusText: false))
		{
			_pendingSeatMapAutoFit = false;
		}
	}

	private void SeatMapScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (e.ViewportWidthChange != 0.0)
		{
			UpdateSeatMapUnassignedMaxWidth();
		}
	}

	private void UpdateSeatMapUnassignedMaxWidth()
	{
		if (SeatMapScrollViewer != null && UnassignedDevicesBorder != null)
		{
			double val = ((SeatMapScrollViewer.ViewportWidth > 50.0) ? (SeatMapScrollViewer.ViewportWidth - 32.0) : ((SeatMapScrollViewer.ActualWidth > 50.0) ? (SeatMapScrollViewer.ActualWidth - 32.0) : 800.0));
			UnassignedDevicesBorder.MaxWidth = Math.Max(300.0, val);
		}
	}

	private void SeatMapScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && base.DataContext is MainViewModel mainViewModel)
		{
			e.Handled = true;
			double num = ((e.Delta > 0) ? 0.05 : (-0.05));
			double seatMapZoomRatio = Math.Clamp(Math.Round(mainViewModel.SeatMapZoomRatio + num, 2), 0.4, 1.5);
			mainViewModel.SeatMapZoomRatio = seatMapZoomRatio;
		}
	}

	private void SeatMapFitWindow_Click(object sender, RoutedEventArgs e)
	{
		TryFitSeatMapToWindow();
	}

	private bool TryFitSeatMapToWindow(bool showStatusText = true)
	{
		if (!(base.DataContext is MainViewModel mainViewModel) || SeatMapScrollViewer == null || SeatMapContentPanel == null)
		{
			return false;
		}
		double num = SeatMapScrollViewer.ViewportWidth;
		if (num <= 100.0)
		{
			num = SeatMapScrollViewer.ActualWidth;
		}
		if (num > 100.0)
		{
			double num2 = ((mainViewModel.SeatMapZoomRatio > 0.0) ? mainViewModel.SeatMapZoomRatio : 1.0);
			double num3 = SeatMapContentPanel.ActualWidth / num2;
			if (num3 <= 100.0)
			{
				if (!showStatusText)
				{
					return false;
				}
				num3 = 1200.0;
			}
			double value = (num - 48.0) / num3;
			mainViewModel.SeatMapZoomRatio = Math.Clamp(Math.Round(value, 2), 0.4, 1.0);
			if (showStatusText)
			{
				mainViewModel.StatusText = "已为您自适应机位图缩放：" + mainViewModel.SeatMapZoomPercentText + "（全局一览）";
			}
			return true;
		}
		return false;
	}

	private void ScheduleSeatMapAutoFit()
	{
		_pendingSeatMapAutoFit = true;
		base.Dispatcher.InvokeAsync((Func<Task>)async delegate
		{
			await Task.Delay(60);
			if (_pendingSeatMapAutoFit && base.DataContext is MainViewModel { ViewMode: "seat_map" } && TryFitSeatMapToWindow(showStatusText: false))
			{
				_pendingSeatMapAutoFit = false;
			}
		}, DispatcherPriority.Loaded);
	}

	private void HandleViewModeWindowResize(string newViewMode)
	{
		try
		{
			switch (newViewMode)
			{
			case "seat_map":
				ScheduleSeatMapAutoFit();
				if (!_hasPreSeatMapState)
				{
					_preSeatMapWindowState = base.WindowState;
					if (base.WindowState == WindowState.Normal)
					{
						double width = ((base.ActualWidth > 0.0) ? base.ActualWidth : base.Width);
						double height = ((base.ActualHeight > 0.0) ? base.ActualHeight : base.Height);
						_preSeatMapRect = new Rect(base.Left, base.Top, width, height);
					}
					else
					{
						Rect restoreBounds = base.RestoreBounds;
						_preSeatMapRect = ((!restoreBounds.IsEmpty && restoreBounds.Width > 0.0 && restoreBounds.Height > 0.0) ? restoreBounds : new Rect(double.IsNaN(base.Left) ? 100.0 : base.Left, double.IsNaN(base.Top) ? 100.0 : base.Top, 1300.0, 750.0));
					}
					_hasPreSeatMapState = true;
				}
				if (base.WindowState != WindowState.Maximized)
				{
					base.WindowState = WindowState.Maximized;
				}
				break;
			case "thumbnail":
			case "list":
				_pendingSeatMapAutoFit = false;
				if (!_hasPreSeatMapState)
				{
					break;
				}
				if (_preSeatMapWindowState == WindowState.Normal)
				{
					base.WindowState = WindowState.Normal;
					if (_preSeatMapRect.Width > 0.0 && _preSeatMapRect.Height > 0.0)
					{
						base.Width = _preSeatMapRect.Width;
						base.Height = _preSeatMapRect.Height;
						if (!double.IsNaN(_preSeatMapRect.Left) && !double.IsNaN(_preSeatMapRect.Top))
						{
							base.Left = _preSeatMapRect.Left;
							base.Top = _preSeatMapRect.Top;
						}
					}
				}
				_hasPreSeatMapState = false;
				break;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("切换视图窗口尺寸调整异常: " + ex.Message);
		}
	}

	private List<DeviceInfo> GetSeatMapDeviceOrder()
	{
		if (!(base.DataContext is MainViewModel mainViewModel))
		{
			return new List<DeviceInfo>();
		}
		return (from cell in mainViewModel.SeatMapRows.SelectMany((SeatMapRow row) => row.Cells)
			where cell.Device != null
			select cell.Device).Concat<DeviceInfo>(mainViewModel.UnassignedSeatDevices).ToList();
	}

	private void HandleDeviceCardClick(DeviceInfo device, MouseButtonEventArgs e, IList<DeviceInfo>? rangeOrder = null)
	{
		if (e.ClickCount == 2)
		{
			OpenFullscreenMonitor(device);
		}
		else
		{
			if (!(base.DataContext is MainViewModel mainViewModel))
			{
				return;
			}
			bool flag = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
			bool num = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
			IList<DeviceInfo> list = rangeOrder ?? mainViewModel.Devices;
			if (num && _lastClickedDevice != null)
			{
				int num2 = list.IndexOf(_lastClickedDevice);
				int num3 = list.IndexOf(device);
				if (num2 >= 0 && num3 >= 0)
				{
					if (!flag)
					{
						foreach (DeviceInfo device2 in mainViewModel.Devices)
						{
							device2.IsSelected = false;
						}
					}
					int num4 = Math.Min(num2, num3);
					int num5 = Math.Max(num2, num3);
					for (int i = num4; i <= num5; i++)
					{
						list[i].IsSelected = true;
					}
				}
			}
			else if (flag)
			{
				device.IsSelected = !device.IsSelected;
			}
			else if (device.IsSelected && !mainViewModel.Devices.Any((DeviceInfo d) => d != device && d.IsSelected))
			{
				device.IsSelected = false;
			}
			else
			{
				foreach (DeviceInfo device3 in mainViewModel.Devices)
				{
					device3.IsSelected = false;
				}
				device.IsSelected = true;
			}
			_lastClickedDevice = device;
			mainViewModel.RefreshHasSelectedStudents();
		}
	}

	private void ListItem_DoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (e.ClickCount == 2 && sender is FrameworkElement { DataContext: DeviceInfo dataContext })
		{
			OpenFullscreenMonitor(dataContext);
		}
	}

	private void ThumbnailArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (!(e.OriginalSource is FrameworkElement element) || !IsInsideThumbnailCard(element))
		{
			System.Windows.Point position = e.GetPosition(ThumbnailScrollViewer);
			_dragStart = new System.Windows.Point(position.X + ThumbnailScrollViewer.HorizontalOffset, position.Y + ThumbnailScrollViewer.VerticalOffset);
			_isDragging = false;
			ThumbnailScrollViewer.CaptureMouse();
		}
	}

	private void ThumbnailArea_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (e.LeftButton != MouseButtonState.Pressed || !_dragStart.HasValue)
		{
			return;
		}
		System.Windows.Point position = e.GetPosition(ThumbnailScrollViewer);
		System.Windows.Point point = new System.Windows.Point(position.X + ThumbnailScrollViewer.HorizontalOffset, position.Y + ThumbnailScrollViewer.VerticalOffset);
		Vector vector = point - _dragStart.Value;
		if (!_isDragging && (Math.Abs(vector.X) > 5.0 || Math.Abs(vector.Y) > 5.0))
		{
			_isDragging = true;
			SelectionRect.Visibility = Visibility.Visible;
		}
		if (_isDragging)
		{
			double num = Math.Min(_dragStart.Value.X, point.X);
			double num2 = Math.Min(_dragStart.Value.Y, point.Y);
			double width = Math.Abs(vector.X);
			double height = Math.Abs(vector.Y);
			Canvas.SetLeft(SelectionRect, num);
			Canvas.SetTop(SelectionRect, num2);
			SelectionRect.Width = width;
			SelectionRect.Height = height;
			UpdateRubberBandSelection(new Rect(num, num2, width, height));
			if (position.Y > ThumbnailScrollViewer.ViewportHeight - 30.0)
			{
				ThumbnailScrollViewer.ScrollToVerticalOffset(ThumbnailScrollViewer.VerticalOffset + 15.0);
			}
			else if (position.Y < 30.0 && ThumbnailScrollViewer.VerticalOffset > 0.0)
			{
				ThumbnailScrollViewer.ScrollToVerticalOffset(Math.Max(0.0, ThumbnailScrollViewer.VerticalOffset - 15.0));
			}
		}
	}

	private void ThumbnailArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		ThumbnailScrollViewer.ReleaseMouseCapture();
		if (_isDragging)
		{
			_isDragging = false;
			SelectionRect.Visibility = Visibility.Collapsed;
		}
		else if (_dragStart.HasValue && e.OriginalSource is FrameworkElement element && !IsInsideThumbnailCard(element) && (Keyboard.Modifiers & ModifierKeys.Control) == 0)
		{
			DeselectAllDevices();
		}
		_dragStart = null;
	}

	private bool IsInsideThumbnailCard(DependencyObject element)
	{
		for (DependencyObject dependencyObject = element; dependencyObject != null; dependencyObject = VisualTreeHelper.GetParent(dependencyObject))
		{
			if (dependencyObject is Border border && border.Cursor == System.Windows.Input.Cursors.Hand)
			{
				return true;
			}
			if (dependencyObject == ThumbnailScrollViewer)
			{
				break;
			}
		}
		return false;
	}

	private void UpdateRubberBandSelection(Rect selectionRect)
	{
		if (!(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
		{
			foreach (DeviceInfo device in mainViewModel.Devices)
			{
				device.IsSelected = false;
			}
		}
		if (mainViewModel.EnableLoginGrouping)
		{
			CheckRubberBandForItemsControl(LoggedInThumbnailItemsControl, selectionRect);
			CheckRubberBandForItemsControl(UnloggedThumbnailItemsControl, selectionRect);
		}
		else
		{
			CheckRubberBandForItemsControl(FlatThumbnailItemsControl, selectionRect);
		}
		mainViewModel.RefreshHasSelectedStudents();
	}

	private void CheckRubberBandForItemsControl(ItemsControl? itemsControl, Rect selectionRect)
	{
		if (itemsControl == null)
		{
			return;
		}
		for (int i = 0; i < itemsControl.Items.Count; i++)
		{
			if (!(itemsControl.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement { IsLoaded: not false } frameworkElement))
			{
				continue;
			}
			try
			{
				System.Windows.Point point = frameworkElement.TransformToAncestor(ThumbnailScrollViewer).Transform(new System.Windows.Point(0.0, 0.0));
				System.Windows.Point location = new System.Windows.Point(point.X + ThumbnailScrollViewer.HorizontalOffset, point.Y + ThumbnailScrollViewer.VerticalOffset);
				Rect rect = new Rect(location, new System.Windows.Size(frameworkElement.ActualWidth, frameworkElement.ActualHeight));
				if (selectionRect.IntersectsWith(rect) && itemsControl.Items[i] is DeviceInfo deviceInfo)
				{
					deviceInfo.IsSelected = true;
				}
			}
			catch
			{
			}
		}
	}

	private void ThumbnailScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		UpdateViewModelWidth();
	}

	private void ThumbnailScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		UpdateViewModelWidth();
	}

	private void UpdateViewModelWidth()
	{
		if (base.DataContext is MainViewModel mainViewModel && ThumbnailScrollViewer != null)
		{
			mainViewModel.UpdateAvailableWidth(ThumbnailScrollViewer.ViewportWidth);
		}
	}

	private void OpenFullscreenMonitor(DeviceInfo device)
	{
		if (!(base.DataContext is MainViewModel viewModel))
		{
			return;
		}
		FullscreenMonitorWindow fullscreenMonitorWindow = System.Windows.Application.Current?.Windows.OfType<FullscreenMonitorWindow>().FirstOrDefault((FullscreenMonitorWindow w) => w.Device?.ClientId == device.ClientId);
		if (fullscreenMonitorWindow != null)
		{
			if (fullscreenMonitorWindow.WindowState == WindowState.Minimized)
			{
				fullscreenMonitorWindow.WindowState = WindowState.Maximized;
			}
			fullscreenMonitorWindow.Activate();
			fullscreenMonitorWindow.Focus();
		}
		else
		{
			new FullscreenMonitorWindow(device, viewModel).Show();
		}
	}

	private async void RecordForbiddenWord_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: DeviceInfo dataContext }))
		{
			return;
		}
		string foregroundWindow = dataContext.ForegroundWindow;
		if (string.IsNullOrWhiteSpace(foregroundWindow))
		{
			StyledMessageBox.Show("该学生当前没有检测到窗口信息");
			return;
		}
		InputDialog inputDialog = new InputDialog("记录违禁词", $"学生: {dataContext.StudentName}\n当前窗口: {foregroundWindow}\n\n请编辑要添加的违禁词：", foregroundWindow)
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() != true || string.IsNullOrWhiteSpace(inputDialog.InputText) || !(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		string word = inputDialog.InputText.Trim();
		if (mainViewModel.ForbiddenWordsTags.Any((string w) => string.Equals(w, word, StringComparison.OrdinalIgnoreCase)))
		{
			StyledMessageBox.Show("违禁词 \"" + word + "\" 已存在，无需重复添加");
			return;
		}
		mainViewModel.AddForbiddenWordCommand.Execute(word);
		if (mainViewModel.IsClassInSession)
		{
			StyledMessageBox.Show("已将 \"" + word + "\" 添加并立即下发给全体学生端（已同步提交审核）", "成功");
		}
		else
		{
			StyledMessageBox.Show("已将 \"" + word + "\" 添加到违禁词列表（已提交审核，将在开课时自动生效）", "成功");
		}
	}

	private async void RequestDevicePerformance_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			await mainViewModel.RequestPerformanceCommand.ExecuteAsync(null);
		}
	}

	private void SelectSameClass_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: DeviceInfo dataContext }) || !(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		string className = dataContext.ClassName;
		if (string.IsNullOrEmpty(className))
		{
			return;
		}
		foreach (DeviceInfo device in mainViewModel.Devices)
		{
			device.IsSelected = device.ClassName == className;
		}
	}

	private void SelectAllIdle_Click(object sender, RoutedEventArgs e)
	{
		if (!(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		foreach (DeviceInfo device in mainViewModel.Devices)
		{
			device.IsSelected = device.IsIdle;
		}
	}

	private void SelectAllHandRaise_Click(object sender, RoutedEventArgs e)
	{
		if (!(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		foreach (DeviceInfo device in mainViewModel.Devices)
		{
			device.IsSelected = device.IsHandRaised;
		}
	}

	private void ViewScoreHistory_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel mainViewModel)
		{
			string text = ((!string.IsNullOrEmpty(dataContext.StudentName)) ? dataContext.StudentName : dataContext.MachineName);
			List<ScoreChangeRecord> scoreHistory = mainViewModel.GetScoreHistory(dataContext);
			if (scoreHistory.Count == 0)
			{
				StyledMessageBox.Show(text + " 暂无得分记录。", "得分历史");
				return;
			}
			ScoreHistoryWindow scoreHistoryWindow = new ScoreHistoryWindow(dataContext, scoreHistory);
			scoreHistoryWindow.Owner = this;
			scoreHistoryWindow.Show();
		}
	}

	private void ChatItem_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!(sender is System.Windows.Controls.ListBox { SelectedItem: var selectedItem } listBox))
		{
			return;
		}
		ChatItem chatItem = selectedItem as ChatItem;
		if (chatItem != null && !chatItem.IsTeacher && !string.IsNullOrEmpty(chatItem.SenderClientId) && base.DataContext is MainViewModel mainViewModel)
		{
			DeviceInfo deviceInfo = mainViewModel.Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == chatItem.SenderClientId);
			if (deviceInfo != null)
			{
				mainViewModel.IsPrivateChatMode = true;
				mainViewModel.ChatTargetDevice = deviceInfo;
			}
			listBox.SelectedItem = null;
		}
	}

	private async void ClearHandRaise_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: DeviceInfo dataContext }))
		{
			return;
		}
		object dataContext2 = base.DataContext;
		if (!(dataContext2 is MainViewModel vm))
		{
			return;
		}
		List<DeviceInfo> list = vm.Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
		if (list.Count <= 1 || !list.Contains(dataContext))
		{
			await vm.ClearHandRaiseAsync(dataContext);
			return;
		}
		foreach (DeviceInfo item in list.Where((DeviceInfo d) => d.IsHandRaised))
		{
			await vm.ClearHandRaiseAsync(item);
		}
	}

	private void ClearViolation_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: DeviceInfo dataContext }) || !(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		List<DeviceInfo> list = mainViewModel.Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
		if (list.Count > 1 && list.Contains(dataContext))
		{
			foreach (DeviceInfo item in list.Where((DeviceInfo d) => d.HasViolation))
			{
				mainViewModel.ClearViolation(item);
			}
			return;
		}
		mainViewModel.ClearViolation(dataContext);
	}

	private void ViewViolationHistory_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext })
		{
			ViolationHistoryWindow violationHistoryWindow = new ViolationHistoryWindow(dataContext);
			violationHistoryWindow.Owner = this;
			violationHistoryWindow.Show();
		}
	}

	private async void TerminateForegroundWindow_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel mainViewModel)
		{
			string text = (string.IsNullOrWhiteSpace(dataContext.ForegroundProcessName) ? "未知程序" : dataContext.ForegroundProcessName);
			string text2 = (string.IsNullOrWhiteSpace(dataContext.ForegroundWindow) ? "未知窗口" : dataContext.ForegroundWindow);
			if (text == "未知程序" || text2 == "未知窗口")
			{
				StyledMessageBox.Show("当前未获取到完整的前台程序和窗口信息，未执行终止操作。", "无法确认终止对象", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			else if (StyledMessageBox.Show($"即将终止学生端当前最顶层窗口所属程序：\n\n程序：{text}\n窗口：{text2}\n\n确认继续吗？", "确认终止最顶层窗口", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
			{
				await mainViewModel.TerminateForegroundWindowAsync(dataContext);
			}
		}
	}

	private void DnsPreset_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button && base.DataContext is MainViewModel mainViewModel)
		{
			string[] array = ((button.Tag as string) ?? string.Empty).Split('|');
			mainViewModel.DnsPrimary = ((array.Length != 0) ? array[0] : string.Empty);
			mainViewModel.DnsSecondary = ((array.Length > 1) ? array[1] : string.Empty);
		}
	}

	private void SessionItem_Click(object sender, MouseButtonEventArgs e)
	{
		if (sender is ListBoxItem listBoxItem && base.DataContext is MainViewModel mainViewModel && listBoxItem.DataContext is ChatSession parameter)
		{
			mainViewModel.OpenSessionCommand.Execute(parameter);
		}
	}

	private void ChatList_SuppressBringIntoView(object sender, RequestBringIntoViewEventArgs e)
	{
		e.Handled = true;
	}

	private void CopySelectedChatItem_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is MenuItem { DataContext: ChatItem dataContext }) || string.IsNullOrEmpty(dataContext.Content))
		{
			return;
		}
		string text = dataContext.Content;
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			try
			{
				System.Windows.Clipboard.SetText(text);
			}
			catch
			{
			}
		});
	}

	private void ChatImageThumbnail_Click(object sender, MouseButtonEventArgs e)
	{
		if (!(sender is Border { DataContext: ChatItem dataContext }) || string.IsNullOrEmpty(dataContext.ImageData))
		{
			return;
		}
		try
		{
			byte[] buffer = Convert.FromBase64String(dataContext.ImageData);
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.StreamSource = new MemoryStream(buffer);
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			System.Windows.Controls.Image content = new System.Windows.Controls.Image
			{
				Source = bitmapImage,
				Stretch = Stretch.Uniform
			};
			Window window = new Window();
			window.Title = "图片查看";
			window.Width = 900.0;
			window.Height = 700.0;
			window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
			window.Owner = this;
			window.Content = content;
			window.Background = System.Windows.Media.Brushes.Black;
			window.ShowDialog();
		}
		catch
		{
		}
	}

	private void TeacherNewMsgBanner_Click(object sender, MouseButtonEventArgs e)
	{
		TeacherNewMsgBanner.Visibility = Visibility.Collapsed;
		if (ChatItemsListBox.Items.Count > 0)
		{
			ChatItemsListBox.ScrollIntoView(ChatItemsListBox.Items[ChatItemsListBox.Items.Count - 1]);
		}
	}

	private void ShowIdleAnalysis_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel vm)
		{
			IdleAnalysisWindow idleAnalysisWindow = new IdleAnalysisWindow(dataContext, vm);
			idleAnalysisWindow.Owner = this;
			idleAnalysisWindow.Show();
		}
	}

	private async void ShowStudentDiagnostic_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: var dataContext }) || !(dataContext is DeviceInfo device) || !(base.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		if (device.Status == ClientStatus.Offline)
		{
			StyledMessageBox.Show("该学生当前离线，无法获取诊断信息。", "学生端分析", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		DiagnosticResponseMessage diagnosticResponseMessage = await mainViewModel.RequestStudentDiagnosticAsync(device.ClientId);
		if (diagnosticResponseMessage == null)
		{
			StyledMessageBox.Show("请求超时，学生端未响应。", "学生端分析", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
		handler.AppendLiteral("═══ ");
		handler.AppendFormatted(device.StudentName ?? device.MachineName);
		handler.AppendLiteral(" 诊断信息 ═══");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder.AppendLine();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
		handler.AppendLiteral("【广播状态】 ");
		handler.AppendFormatted(diagnosticResponseMessage.IsBroadcastActive ? "正在接收广播" : "未广播");
		stringBuilder4.AppendLine(ref handler);
		if (diagnosticResponseMessage.IsBroadcastActive)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
			handler.AppendLiteral("  窗口模式: ");
			handler.AppendFormatted(diagnosticResponseMessage.IsBroadcastWindowMode ? "是" : "否");
			stringBuilder5.AppendLine(ref handler);
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("【断线关机】");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
		handler.AppendLiteral("  启用: ");
		handler.AppendFormatted(diagnosticResponseMessage.DisconnectShutdownEnabled ? "是" : "否");
		stringBuilder6.AppendLine(ref handler);
		if (diagnosticResponseMessage.DisconnectShutdownEnabled)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
			handler.AppendLiteral("  当前阶段: Tier ");
			handler.AppendFormatted(diagnosticResponseMessage.DisconnectShutdownTier);
			stringBuilder7.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
			handler.AppendLiteral("  剩余时间: ");
			handler.AppendFormatted(diagnosticResponseMessage.DisconnectShutdownCountdownSeconds);
			handler.AppendLiteral(" 秒");
			stringBuilder8.AppendLine(ref handler);
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("【输入控制】");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder9 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
		handler.AppendLiteral("  键盘钩子拦截: ");
		handler.AppendFormatted(BoolToYN(diagnosticResponseMessage.IsKeyboardBlocked));
		stringBuilder9.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder10 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
		handler.AppendLiteral("  BlockInput: ");
		handler.AppendFormatted(BoolToYN(diagnosticResponseMessage.IsInputBlocked));
		stringBuilder10.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder11 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
		handler.AppendLiteral("  任务管理器禁用: ");
		handler.AppendFormatted(BoolToYN(diagnosticResponseMessage.IsTaskMgrDisabled));
		stringBuilder11.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder12 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
		handler.AppendLiteral("  辅助功能禁用: ");
		handler.AppendFormatted(BoolToYN(diagnosticResponseMessage.IsAccessibilityDisabled));
		stringBuilder12.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder13 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
		handler.AppendLiteral("  低级键盘钩子: ");
		handler.AppendFormatted(BoolToYN(diagnosticResponseMessage.IsKeyboardHookEnabled));
		stringBuilder13.AppendLine(ref handler);
		stringBuilder.AppendLine();
		StyledMessageBox.Show(stringBuilder.ToString(), "\ud83d\udd0d 学生端分析");
	}

	private static string BoolToYN(bool v)
	{
		if (!v)
		{
			return "✗ 否";
		}
		return "✔ 是";
	}

	private async void AddScore_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel mainViewModel)
		{
			ScoreInputDialog scoreInputDialog = new ScoreInputDialog("加分", dataContext.StudentName ?? dataContext.MachineName, isAddition: true)
			{
				Owner = this
			};
			if (scoreInputDialog.ShowDialog() == true)
			{
				await mainViewModel.AdjustScoreForDeviceAsync(dataContext, scoreInputDialog.Score, scoreInputDialog.Reason);
			}
		}
	}

	private async void DeductScore_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel mainViewModel)
		{
			ScoreInputDialog scoreInputDialog = new ScoreInputDialog("扣分", dataContext.StudentName ?? dataContext.MachineName, isAddition: false)
			{
				Owner = this
			};
			if (scoreInputDialog.ShowDialog() == true)
			{
				await mainViewModel.AdjustScoreForDeviceAsync(dataContext, -scoreInputDialog.Score, scoreInputDialog.Reason);
			}
		}
	}

	private void ShowStudentDetail_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: DeviceInfo dataContext }))
		{
			return;
		}
		string text = ((!string.IsNullOrEmpty(dataContext.RegistryStudentNumber)) ? dataContext.RegistryStudentNumber : dataContext.StudentId);
		if (string.IsNullOrEmpty(text))
		{
			StyledMessageBox.Show("该学生没有有效学号，无法查看详情。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			string text2 = (base.DataContext as MainViewModel)?.Config?.LicenseApiUrl;
			if (string.IsNullOrWhiteSpace(text2))
			{
				StyledMessageBox.Show("未配置本地业务服务器，无法查看详情网页。");
				return;
			}
			string text3 = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
			string value = GenerateDetailToken(text, text3);
			string fileName = $"{text2.TrimEnd('/')}/portal/#/student-detail?student_id={Uri.EscapeDataString(text)}&ts={text3}&token={value}";
			Process.Start(new ProcessStartInfo
			{
				FileName = fileName,
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			StyledMessageBox.Show("打开详情网页失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private string GenerateDetailToken(string studentId, string timestamp)
	{
		string s = "ClassRecords-Admin-2026!";
		string s2 = studentId + "|" + timestamp;
		using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes(s));
		return Convert.ToHexString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(s2))).ToLower();
	}

	private void StudentContextMenu_Opened(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = sender as ContextMenu;
		if (cm == null)
		{
			return;
		}
		object dataContext = base.DataContext;
		MainViewModel vmForMenu = dataContext as MainViewModel;
		if (vmForMenu != null)
		{
			vmForMenu.SetDeviceContextMenuOpen(isOpen: true);
			RoutedEventHandler onClosed = null;
			onClosed = delegate
			{
				cm.Closed -= onClosed;
				vmForMenu.SetDeviceContextMenuOpen(isOpen: false);
			};
			cm.Closed += onClosed;
		}
		if (cm.PlacementTarget is FrameworkElement { DataContext: SeatMapCell dataContext2 })
		{
			cm.DataContext = dataContext2.Device;
		}
		if (!(cm.DataContext is DeviceInfo deviceInfo))
		{
			return;
		}
		cm.ApplyTemplate();
		string text = ((!string.IsNullOrEmpty(deviceInfo.StudentName)) ? deviceInfo.StudentName : deviceInfo.MachineName);
		if (cm.Template.FindName("AvatarText", cm) is TextBlock textBlock)
		{
			textBlock.Text = ((text.Length > 0) ? text[0].ToString() : "？");
		}
		if (cm.Template.FindName("StudentNameText", cm) is TextBlock textBlock2)
		{
			textBlock2.Text = text;
		}
		if (cm.Template.FindName("StudentClassText", cm) is TextBlock textBlock3)
		{
			textBlock3.Text = ((!string.IsNullOrEmpty(deviceInfo.ClassName)) ? deviceInfo.ClassName : "学生");
		}
		bool flag = deviceInfo.HasViolation;
		bool flag2 = deviceInfo.IsHandRaised;
		if (base.DataContext is MainViewModel mainViewModel)
		{
			List<DeviceInfo> list = mainViewModel.Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
			if (list.Count > 1 && list.Contains(deviceInfo))
			{
				flag = list.Any((DeviceInfo d) => d.HasViolation);
				flag2 = list.Any((DeviceInfo d) => d.IsHandRaised);
			}
		}
		bool flag3 = flag || flag2;
		if (cm.Template.FindName("ClearViolationButton", cm) is FrameworkElement frameworkElement2)
		{
			frameworkElement2.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (cm.Template.FindName("ClearHandRaiseButton", cm) is FrameworkElement frameworkElement3)
		{
			frameworkElement3.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (cm.Template.FindName("ClearSectionHeader", cm) is FrameworkElement frameworkElement4)
		{
			frameworkElement4.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (cm.Template.FindName("ClearSectionDivider", cm) is FrameworkElement frameworkElement5)
		{
			frameworkElement5.Visibility = ((!flag3) ? Visibility.Collapsed : Visibility.Visible);
		}
		bool flag4 = base.DataContext is MainViewModel mainViewModel2 && mainViewModel2.IsMaintenanceModeEnabled;
		if (cm.Template.FindName("AdvancedSection", cm) is FrameworkElement frameworkElement6)
		{
			frameworkElement6.Visibility = ((!flag4) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void ContextMenuButton_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement frameworkElement))
		{
			return;
		}
		if (frameworkElement.TemplatedParent is ContextMenu contextMenu)
		{
			contextMenu.IsOpen = false;
		}
		string text = frameworkElement.Tag?.ToString() ?? "";
		if (text == null)
		{
			return;
		}
		switch (text.Length)
		{
		case 15:
			switch (text[0])
			{
			case 'S':
				if (text == "SelectSameClass")
				{
					SelectSameClass_Click(frameworkElement, e);
				}
				break;
			case 'R':
				if (text == "RemoteAppManage")
				{
					ShowRemoteAppManageDialog(frameworkElement);
				}
				break;
			}
			break;
		case 14:
			switch (text[5])
			{
			case 's':
				if (text == "RefreshMonitor")
				{
					RequestDevicePerformance_Click(frameworkElement, e);
				}
				break;
			case 'V':
				if (text == "ClearViolation")
				{
					ClearViolation_Click(frameworkElement, e);
				}
				break;
			case 'H':
				if (text == "ClearHandRaise")
				{
					ClearHandRaise_Click(frameworkElement, e);
				}
				break;
			}
			break;
		case 8:
			switch (text[0])
			{
			case 'A':
				if (text == "AddScore")
				{
					AddScore_Click(frameworkElement, e);
				}
				break;
			case 'S':
				if (text == "Shutdown")
				{
					Shutdown_Click(frameworkElement, e);
				}
				break;
			}
			break;
		case 11:
			switch (text[0])
			{
			case 'D':
				if (text == "DeductScore")
				{
					DeductScore_Click(frameworkElement, e);
				}
				break;
			case 'S':
				if (text == "StudentDemo")
				{
					StartStudentDemo_Click(frameworkElement, e);
				}
				break;
			case 'A':
				if (text == "AssignLeave")
				{
					ShowAssignLeaveDialog(frameworkElement);
				}
				break;
			}
			break;
		case 16:
			switch (text[1])
			{
			case 'i':
				if (text == "ViewScoreHistory")
				{
					ViewScoreHistory_Click(frameworkElement, e);
				}
				break;
			case 'h':
				if (text == "ShowIdleAnalysis")
				{
					ShowIdleAnalysis_Click(frameworkElement, e);
				}
				break;
			case 't':
				if (text == "StartPrivateChat")
				{
					StartPrivateChat_Click(frameworkElement, e);
				}
				break;
			case 'o':
				if (text == "ControlBroadcast")
				{
					StartControlBroadcast_Click(frameworkElement, e);
				}
				break;
			}
			break;
		case 18:
			if (text == "SelectAllHandRaise")
			{
				SelectAllHandRaise_Click(frameworkElement, e);
			}
			break;
		case 13:
			if (text == "SelectAllIdle")
			{
				SelectAllIdle_Click(frameworkElement, e);
			}
			break;
		case 19:
			if (text == "RecordForbiddenWord")
			{
				RecordForbiddenWord_Click(frameworkElement, e);
			}
			break;
		case 20:
			if (text == "ViewViolationHistory")
			{
				ViewViolationHistory_Click(frameworkElement, e);
			}
			break;
		case 25:
			if (text == "TerminateForegroundWindow")
			{
				TerminateForegroundWindow_Click(frameworkElement, e);
			}
			break;
		case 21:
			if (text == "ShowStudentDiagnostic")
			{
				ShowStudentDiagnostic_Click(frameworkElement, e);
			}
			break;
		case 17:
			if (text == "ShowStudentDetail")
			{
				ShowStudentDetail_Click(frameworkElement, e);
			}
			break;
		case 9:
			if (text == "WakeOnLan")
			{
				WakeOnLan_Click(frameworkElement, e);
			}
			break;
		case 6:
			if (text == "Reboot")
			{
				Reboot_Click(frameworkElement, e);
			}
			break;
		case 7:
		case 10:
		case 12:
		case 22:
		case 23:
		case 24:
			break;
		}
	}

	private async void WakeOnLan_Click(FrameworkElement? fe, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		if (!(dataContext is MainViewModel vm) || !(fe?.DataContext is DeviceInfo deviceInfo))
		{
			return;
		}
		List<DeviceInfo> list = vm.Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status == ClientStatus.Offline).ToList();
		List<DeviceInfo> list2 = ((list.Count > 1 && list.Contains(deviceInfo)) ? list : new List<DeviceInfo> { deviceInfo }).Where((DeviceInfo t) => !string.IsNullOrWhiteSpace(t.MacAddress)).ToList();
		if (list2.Count == 0)
		{
			System.Windows.MessageBox.Show("该机位【" + deviceInfo.DisplayName + "】暂无 MAC 地址记录，无法发送开机唤醒包。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		int count = list2.Count;
		string description = ((count == 1) ? $"即将向离线机位【{deviceInfo.DisplayName}】({deviceInfo.MachineName}) 发送网络唤醒（WOL）开机数据包。" : $"即将向选中的 {count} 台离线机位发送网络唤醒（WOL）开机数据包。");
		if (new ConfirmShutdownDialog("远程开机", description, showCountdown: false, count, isShutdown: false).ShowDialog() != true)
		{
			return;
		}
		foreach (DeviceInfo item in list2)
		{
			await vm.SendWakeOnLanToDeviceAsync(item);
		}
	}

	private async void Shutdown_Click(FrameworkElement? fe, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		if (!(dataContext is MainViewModel vm) || !(fe?.DataContext is DeviceInfo deviceInfo))
		{
			return;
		}
		List<DeviceInfo> list = vm.Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		List<DeviceInfo> list2 = ((list.Count > 1 && list.Contains(deviceInfo)) ? list : new List<DeviceInfo> { deviceInfo });
		int count = list2.Count;
		string description = ((count == 1) ? $"即将向学生【{deviceInfo.DisplayName}】({deviceInfo.MachineName}) 发送关机指令，请确保已保存作业。" : $"即将向选中的 {count} 台学生机发送关机指令，请确保学生已保存作业。");
		ConfirmShutdownDialog dlg = new ConfirmShutdownDialog("远程关机", description, showCountdown: true, count);
		if (dlg.ShowDialog() != true)
		{
			return;
		}
		foreach (DeviceInfo item in list2)
		{
			await vm.SendShutdownToDeviceAsync(item.ClientId, dlg.CountdownSeconds);
		}
	}

	private async void Reboot_Click(FrameworkElement? fe, RoutedEventArgs e)
	{
		object dataContext = base.DataContext;
		if (!(dataContext is MainViewModel vm) || !(fe?.DataContext is DeviceInfo deviceInfo))
		{
			return;
		}
		List<DeviceInfo> list = vm.Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		List<DeviceInfo> list2 = ((list.Count > 1 && list.Contains(deviceInfo)) ? list : new List<DeviceInfo> { deviceInfo });
		int count = list2.Count;
		string description = ((count == 1) ? $"即将向学生【{deviceInfo.DisplayName}】({deviceInfo.MachineName}) 发送重启指令，请确保已保存作业。" : $"即将向选中的 {count} 台学生机发送重启指令，请确保学生已保存作业。");
		ConfirmShutdownDialog dlg = new ConfirmShutdownDialog("远程重启", description, showCountdown: true, count);
		if (dlg.ShowDialog() != true)
		{
			return;
		}
		foreach (DeviceInfo item in list2)
		{
			await vm.SendRebootToDeviceAsync(item.ClientId, dlg.CountdownSeconds);
		}
	}

	private void StartStudentDemo_Click(FrameworkElement? fe, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel && fe?.DataContext is DeviceInfo targetStudent)
		{
			mainViewModel.StartStudentDemoAsync(targetStudent);
		}
	}

	private void StartControlBroadcast_Click(FrameworkElement? fe, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel && fe?.DataContext is DeviceInfo targetStudent)
		{
			mainViewModel.StartControlBroadcastAsync(targetStudent);
		}
	}

	private void ShowRemoteAppManageDialog(FrameworkElement? fe)
	{
		if (base.DataContext is MainViewModel vm)
		{
			List<string> targetIds = null;
			if (fe?.DataContext is DeviceInfo deviceInfo)
			{
				targetIds = new List<string> { deviceInfo.ClientId };
			}
			OpenOrActivateRemoteAppManage(vm, targetIds, this);
		}
	}

	private void ShowAssignLeaveDialog(FrameworkElement? fe)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			DeviceInfo selectedDevice = null;
			if (fe != null && fe.DataContext is DeviceInfo deviceInfo)
			{
				selectedDevice = deviceInfo;
			}
			TeacherAssignLeaveWindow teacherAssignLeaveWindow = new TeacherAssignLeaveWindow(mainViewModel.Devices, selectedDevice);
			if (teacherAssignLeaveWindow.ShowDialog() == true && teacherAssignLeaveWindow.SelectedStudent != null)
			{
				mainViewModel.AssignLeaveForStudent(teacherAssignLeaveWindow.SelectedStudent.ClientId, teacherAssignLeaveWindow.SelectedStudent.DisplayName, teacherAssignLeaveWindow.LeaveTypeText, teacherAssignLeaveWindow.DurationMinutes, teacherAssignLeaveWindow.Reason);
			}
		}
	}

	private void AssignLeave_Global_Click(object sender, RoutedEventArgs e)
	{
		ShowAssignLeaveDialog(null);
	}

	private void OnListViewScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		if (e.HorizontalChange != 0.0)
		{
			ListHeaderScrollViewer.ScrollToHorizontalOffset(e.HorizontalOffset);
		}
	}

	private async void ClearAllHandRaises_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			await mainViewModel.ClearAllHandRaisesAsync();
		}
	}

	private void ClearAllViolations_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.ClearAllViolations();
		}
	}

	private void SyncRoomSnapshotFromCloud_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.SyncRoomSnapshotFromCloudCommand.Execute(null);
		}
	}

	private void StartPrivateChat_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: DeviceInfo dataContext } && base.DataContext is MainViewModel mainViewModel)
		{
			if (mainViewModel.ActiveRightPanel != "chat")
			{
				mainViewModel.ActiveRightPanel = "chat";
			}
			mainViewModel.IsPrivateChatMode = true;
			mainViewModel.ChatTargetDevice = dataContext;
		}
	}

	private void NewForbiddenWordInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.Return && sender is System.Windows.Controls.TextBox textBox && !string.IsNullOrWhiteSpace(textBox.Text) && base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.AddForbiddenWord(textBox.Text.Trim());
			textBox.Text = string.Empty;
			e.Handled = true;
		}
	}

	private void NewTerminateForbiddenWordInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.Return && sender is System.Windows.Controls.TextBox textBox && !string.IsNullOrWhiteSpace(textBox.Text) && base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.AddTerminateWord(textBox.Text.Trim());
			textBox.Text = string.Empty;
			e.Handled = true;
		}
	}

	private void AddForbiddenWord_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel && NewForbiddenWordInput != null && !string.IsNullOrWhiteSpace(NewForbiddenWordInput.Text))
		{
			mainViewModel.AddForbiddenWord(NewForbiddenWordInput.Text.Trim());
			NewForbiddenWordInput.Text = string.Empty;
		}
	}

	private void AddTerminateWord_Click(object sender, RoutedEventArgs e)
	{
		if (base.DataContext is MainViewModel mainViewModel && NewTerminateForbiddenWordInput != null && !string.IsNullOrWhiteSpace(NewTerminateForbiddenWordInput.Text))
		{
			mainViewModel.AddTerminateWord(NewTerminateForbiddenWordInput.Text.Trim());
			NewTerminateForbiddenWordInput.Text = string.Empty;
		}
	}

	private void UpdateOverlayState(MainViewModel vm)
	{
		base.Dispatcher.InvokeAsync(delegate
		{
			try
			{
				if (vm.IsBroadcasting)
				{
					if (vm.IsWindowCaptureBroadcast && vm.SelectedBroadcastWindow != null && vm.SelectedBroadcastWindow.Handle != IntPtr.Zero)
					{
						_broadcastOverlay?.CloseOverlay();
						_broadcastOverlay = new BroadcastOverlayWindow(vm.SelectedBroadcastWindow.Handle);
						_broadcastOverlay.Show();
					}
					else if (vm.IsRegionBroadcast && (vm.RegionCropRect.HasValue || _currentRegionCropRect.HasValue))
					{
						Rectangle rectangle = vm.RegionCropRect ?? _currentRegionCropRect.Value;
						_currentRegionCropRect = rectangle;
						if (_broadcastOverlay == null || _broadcastOverlay.CurrentMode != BroadcastOverlayWindow.OverlayMode.Region)
						{
							_broadcastOverlay?.CloseOverlay();
							_broadcastOverlay = new BroadcastOverlayWindow(rectangle);
							_broadcastOverlay.Show();
						}
					}
					else if (vm.CurrentBroadcastDisplayMode == BroadcastDisplayMode.MouseFocus)
					{
						if (vm.ShowMouseFocusOverlay)
						{
							if (_broadcastOverlay == null || _broadcastOverlay.CurrentMode != BroadcastOverlayWindow.OverlayMode.MouseFocus)
							{
								_broadcastOverlay?.CloseOverlay();
								_broadcastOverlay = new BroadcastOverlayWindow(vm);
								_broadcastOverlay.Show();
							}
						}
						else
						{
							_broadcastOverlay?.CloseOverlay();
							_broadcastOverlay = null;
						}
					}
					else
					{
						_broadcastOverlay?.CloseOverlay();
						_broadcastOverlay = null;
					}
				}
				else
				{
					_broadcastOverlay?.CloseOverlay();
					_broadcastOverlay = null;
					_currentRegionCropRect = null;
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("更新广播边框指示器状态异常", ex);
			}
		});
	}

	protected override void OnClosed(EventArgs e)
	{
		_rightPanelAutoReturnTimer?.Stop();
		try
		{
			_broadcastOverlay?.CloseOverlay();
		}
		catch
		{
		}
		base.OnClosed(e);
	}

	private void InitializeRightPanelAutoReturn()
	{
		if (RightInfoPanelGrid == null)
		{
			return;
		}
		RightInfoPanelGrid.PreviewMouseDown += ResetIdle;
		RightInfoPanelGrid.PreviewMouseWheel += ResetIdle;
		RightInfoPanelGrid.PreviewKeyDown += ResetIdle;
		RightInfoPanelGrid.MouseEnter += ResetIdle;
		RightInfoPanelGrid.GotKeyboardFocus += ResetIdle;
		_rightPanelAutoReturnTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_rightPanelAutoReturnTimer.Tick += delegate
		{
			if (base.DataContext is MainViewModel mainViewModel)
			{
				if (mainViewModel.ActiveRightPanel == "overview")
				{
					_rightPanelIdleSeconds = 0;
					if (mainViewModel.OverviewAutoReturnSeconds != 0)
					{
						mainViewModel.OverviewAutoReturnSeconds = 0;
					}
				}
				else
				{
					bool flag = base.IsActive && RightInfoPanelGrid.IsKeyboardFocusWithin && Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase;
					bool num = base.IsActive && RightInfoPanelGrid.IsMouseOver;
					bool flag2 = mainViewModel.ActiveRightPanel == "chat" && !string.IsNullOrWhiteSpace(mainViewModel.ChatInput);
					if (num || flag || flag2)
					{
						_rightPanelIdleSeconds = 0;
						if (mainViewModel.OverviewAutoReturnSeconds != 0)
						{
							mainViewModel.OverviewAutoReturnSeconds = 0;
						}
					}
					else
					{
						_rightPanelIdleSeconds++;
						int num2 = 30 - _rightPanelIdleSeconds;
						if (num2 <= 0)
						{
							_rightPanelIdleSeconds = 0;
							mainViewModel.OverviewAutoReturnSeconds = 0;
							mainViewModel.ActiveRightPanel = "overview";
						}
						else
						{
							mainViewModel.OverviewAutoReturnSeconds = num2;
						}
					}
				}
			}
		};
		_rightPanelAutoReturnTimer.Start();
		void ResetIdle(object? sender, EventArgs e)
		{
			_rightPanelIdleSeconds = 0;
			if (base.DataContext is MainViewModel { OverviewAutoReturnSeconds: not 0 } mainViewModel)
			{
				mainViewModel.OverviewAutoReturnSeconds = 0;
			}
		}
	}

	private void CollapseRightPanel_Click(object sender, RoutedEventArgs e)
	{
		if (RightPanelColumn.ActualWidth > 50.0)
		{
			_savedRightPanelWidth = RightPanelColumn.ActualWidth;
		}
		RightPanelColumn.Width = new GridLength(0.0);
		MainGridSplitter.Visibility = Visibility.Collapsed;
		ExpandRightPanelBtn.Visibility = Visibility.Visible;
		if (base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.IsMessagePanelExpanded = false;
		}
	}

	private void ExpandRightPanel_Click(object sender, RoutedEventArgs e)
	{
		double num = ((_savedRightPanelWidth > 100.0) ? _savedRightPanelWidth : 380.0);
		double num2 = Math.Max(300.0, base.ActualWidth * 0.65);
		if (num > num2)
		{
			num = num2;
		}
		SetRightPanelWidth(num);
	}

	private void GridSplitter_MouseDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (RightPanelColumn.ActualWidth < 450.0)
		{
			SetRightPanelWidth(Math.Min(650.0, Math.Max(420.0, base.ActualWidth * 0.55)));
		}
		else
		{
			SetRightPanelWidth(380.0);
		}
	}

	private void SetRightPanelWidth(double width)
	{
		RightPanelColumn.Width = new GridLength(width);
		_savedRightPanelWidth = width;
		MainGridSplitter.Visibility = Visibility.Visible;
		ExpandRightPanelBtn.Visibility = Visibility.Collapsed;
		if (base.DataContext is MainViewModel mainViewModel)
		{
			mainViewModel.IsMessagePanelExpanded = RightPanelColumn.ActualWidth >= 450.0;
		}
	}

}
