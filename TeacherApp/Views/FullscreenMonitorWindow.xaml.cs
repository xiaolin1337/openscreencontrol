using System;
using System.Buffers;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Emoji.Wpf;
using Shared.Enums;
using Shared.Interop;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class FullscreenMonitorWindow : Window
{
	private struct KBDLLHOOKSTRUCT
	{
		public uint vkCode;

		public uint scanCode;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

	private readonly DeviceInfo _device;

	private readonly MainViewModel _viewModel;

	private readonly bool _openedForDemo;

	private readonly DispatcherTimer _highQualityTimer;

	private bool _isRemoteControlActive;

	private DateTime _lastMouseSendTime = DateTime.MinValue;

	private static readonly TimeSpan MouseSendInterval = TimeSpan.FromMilliseconds(30.0);

	private nint _receiverHandle = IntPtr.Zero;

	private ScreenBroadcastSDK.SB_FrameCallback? _frameCallback;

	private WriteableBitmap? _writeableBitmap;

	private int _pendingFrames;

	private bool _isSdkReceiverActive;

	private bool _isCapturing;

	private int _remoteRefreshMs = 80;

	private int _slowTickCount;

	private int _fastTickCount;

	private const int WH_KEYBOARD_LL = 13;

	private const int WM_KEYDOWN = 256;

	private const int WM_KEYUP = 257;

	private const int WM_SYSKEYDOWN = 260;

	private const int WM_SYSKEYUP = 261;

	private const int VK_TAB = 9;

	private const int VK_MENU = 18;

	private const int VK_CONTROL = 17;

	private const int VK_ESCAPE = 27;

	private nint _keyboardHookHandle = IntPtr.Zero;

	private LowLevelKeyboardProc? _keyboardHookProc;

	private nint _windowHandle = IntPtr.Zero;
















	public DeviceInfo Device => _device;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern nint GetModuleHandle(string? lpModuleName);

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_windowHandle = new WindowInteropHelper(this).Handle;
	}

	private void StartKeyboardHook()
	{
		if (_keyboardHookHandle == IntPtr.Zero)
		{
			if (_windowHandle == IntPtr.Zero)
			{
				_windowHandle = new WindowInteropHelper(this).EnsureHandle();
			}
			_keyboardHookProc = LowLevelKeyboardCallback;
			_keyboardHookHandle = SetWindowsHookEx(13, _keyboardHookProc, GetModuleHandle(null), 0u);
			if (_keyboardHookHandle == IntPtr.Zero)
			{
				SimpleLogger.Warn($"[FullscreenMonitor] 安装低级键盘钩子失败: {Marshal.GetLastWin32Error()}");
			}
			else
			{
				SimpleLogger.Info("[FullscreenMonitor] 低级键盘钩子已安装，焦点在窗口内自动拦截并转发所有系统键 (如 Win+R, Win+D)；紧急退出：Ctrl+Alt+Esc");
			}
		}
	}

	private void StopKeyboardHook()
	{
		if (_keyboardHookHandle != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_keyboardHookHandle);
			_keyboardHookHandle = IntPtr.Zero;
			_keyboardHookProc = null;
			SimpleLogger.Info("[FullscreenMonitor] 低级键盘钩子已卸载");
		}
	}

	private nint LowLevelKeyboardCallback(int nCode, nint wParam, nint lParam)
	{
		try
		{
			if (nCode >= 0 && _isRemoteControlActive && _device != null && _viewModel != null)
			{
				nint foregroundWindow = GetForegroundWindow();
				if (_windowHandle != IntPtr.Zero && foregroundWindow == _windowHandle)
				{
					int vkCode = (int)Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam).vkCode;
					int num = ((IntPtr)wParam).ToInt32();
					bool flag = num == 256 || num == 260;
					bool flag2 = num == 257 || num == 261;
					if (flag || flag2)
					{
						if (vkCode == 27 && (GetAsyncKeyState(17) & 0x8000) != 0 && (GetAsyncKeyState(18) & 0x8000) != 0)
						{
							if (flag)
							{
								base.Dispatcher.BeginInvoke(new Action(ExitRemoteControlMode));
							}
							return 1;
						}
						if (vkCode == 9 && (GetAsyncKeyState(18) & 0x8000) != 0)
						{
							return CallNextHookEx(_keyboardHookHandle, nCode, wParam, lParam);
						}
						SafeSendRemoteKeyAsync(vkCode, flag);
						return 1;
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[FullscreenMonitor] 键盘钩子回调异常: " + ex.Message);
		}
		return CallNextHookEx(_keyboardHookHandle, nCode, wParam, lParam);
	}

	private async Task SafeSendRemoteKeyAsync(int vk, bool isDown)
	{
		try
		{
			await _viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
			{
				InputType = (isDown ? RemoteInputType.KeyDown : RemoteInputType.KeyUp),
				VirtualKeyCode = vk
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[FullscreenMonitor] 转发远程按键失败: " + ex.Message);
		}
	}

	private void ExitRemoteControlMode()
	{
		if (_isRemoteControlActive)
		{
			RemoteControl_Click(this, new RoutedEventArgs());
		}
	}

	protected override void OnDeactivated(EventArgs e)
	{
		base.OnDeactivated(e);
		StopKeyboardHook();
	}

	protected override void OnActivated(EventArgs e)
	{
		base.OnActivated(e);
		if (_isRemoteControlActive)
		{
			StartKeyboardHook();
		}
	}

	public FullscreenMonitorWindow(DeviceInfo device, MainViewModel viewModel)
	{
		InitializeComponent();
		_device = device;
		_viewModel = viewModel;
		base.DataContext = device;
		StudentNameText.Text = device.StudentName;
		StudentInfoText.Text = device.MachineName + " - " + device.IpAddress;
		base.Title = "监看 - " + device.StudentName;
		_highQualityTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2.0)
		};
		_highQualityTimer.Tick += HighQualityTick;
		UpdateScreenImage();
		_device.PropertyChanged += Device_PropertyChanged;
		_openedForDemo = _viewModel.IsStudentDemoActive && _device.ClientId == _viewModel.CurrentDemoStudentId;
		_viewModel.PropertyChanged += ViewModel_PropertyChanged;
		if (_openedForDemo)
		{
			BtnStopStudentDemo.Visibility = Visibility.Visible;
			BtnControlBroadcast.Visibility = Visibility.Collapsed;
			base.Title = (_viewModel.IsControlBroadcasting ? ("\ud83c\udfae 控屏转播中 (实时流+遥控) - " + device.StudentName) : ("学生演示中 (实时流) - " + device.StudentName));
			StartSdkDemoReceiver();
			if (_viewModel.IsControlBroadcasting && !_isRemoteControlActive)
			{
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					RemoteControl_Click(this, new RoutedEventArgs());
				}, DispatcherPriority.Loaded);
			}
		}
		else
		{
			_viewModel.FullscreenMonitorClientId = _device.ClientId;
			_viewModel.RequestHighQualityCaptureAsync(_device.ClientId);
			_highQualityTimer.Start();
			BtnControlBroadcast.Visibility = Visibility.Visible;
		}
		UpdateRemoteControlButtonState();
	}

	private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (!(e.PropertyName == "IsStudentDemoActive") && !(e.PropertyName == "IsControlBroadcasting"))
		{
			return;
		}
		base.Dispatcher.Invoke(delegate
		{
			if (!_viewModel.IsStudentDemoActive && _isSdkReceiverActive)
			{
				if (_openedForDemo)
				{
					Close();
					return;
				}
				StopSdkDemoReceiver();
				UpdateScreenImage();
				FallbackToTimerCapture();
				if (_isRemoteControlActive)
				{
					RemoteControl_Click(this, new RoutedEventArgs());
				}
			}
			UpdateRemoteControlButtonState();
		});
	}

	private async void StopStudentDemo_Click(object sender, RoutedEventArgs e)
	{
		await _viewModel.StopStudentDemoAsync();
	}

	private async void ControlBroadcast_Click(object sender, RoutedEventArgs e)
	{
		if (_device == null || _viewModel == null)
		{
			return;
		}
		if (_viewModel.IsBroadcasting)
		{
			StyledMessageBox.Show("当前正在教师屏幕广播，请先停止教师广播后再发起控屏转播。");
		}
		else if (StyledMessageBox.Show($"确认要将学生【{_device.StudentName}】({_device.MachineName}) 的屏幕转播给全班吗？\n\n\ud83d\udca1 转播后您将直接接管控制该电脑，操作过程将实时同步呈现给全班所有同学。", "确认控屏转播", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			await _viewModel.StartControlBroadcastAsync(_device);
			if (!_isSdkReceiverActive)
			{
				StartSdkDemoReceiver();
				_highQualityTimer.Stop();
			}
			if (!_isRemoteControlActive)
			{
				RemoteControl_Click(sender, e);
			}
			UpdateRemoteControlButtonState();
		}
	}

	private void SetRemoteControlButton(string icon, string text, string? tag, string tooltip)
	{
		BtnRemoteControl.Tag = tag;
		BtnRemoteControl.ToolTip = tooltip;
		if (BtnRemoteControl.Template?.FindName("RemoteControlIcon", BtnRemoteControl) is Emoji.Wpf.TextBlock textBlock)
		{
			textBlock.Text = icon;
		}
		if (BtnRemoteControl.Template?.FindName("RemoteControlText", BtnRemoteControl) is System.Windows.Controls.TextBlock textBlock2)
		{
			textBlock2.Text = text;
		}
	}

	private void SetStopDemoButtonText(string text)
	{
		if (BtnStopStudentDemo.Template?.FindName("StopDemoText", BtnStopStudentDemo) is System.Windows.Controls.TextBlock textBlock)
		{
			textBlock.Text = text;
		}
	}

	private void UpdateRemoteControlButtonState()
	{
		if (_viewModel.IsStudentDemoActive && _device.ClientId == _viewModel.CurrentDemoStudentId)
		{
			BtnControlBroadcast.Visibility = Visibility.Collapsed;
			BtnStopStudentDemo.Visibility = Visibility.Visible;
			SetStopDemoButtonText(_viewModel.IsControlBroadcasting ? "结束转播" : "结束演示");
			if (_isRemoteControlActive)
			{
				SetRemoteControlButton("\ud83c\udfae", "退出接管", "active", "当前正在控屏转播（老师操作中），点击可交还控制权给学生自主操作");
				ControlBroadcastBanner.Visibility = Visibility.Visible;
				base.Title = "\ud83c\udfae 控屏转播中 (实时流+遥控) - " + _device.StudentName;
			}
			else
			{
				SetRemoteControlButton("\ud83c\udfae", "接管操控", null, "接管该学生电脑的鼠标键盘，您的操作画面将实时转播给全班");
				ControlBroadcastBanner.Visibility = Visibility.Collapsed;
				base.Title = "学生演示中 (实时流) - " + _device.StudentName;
			}
		}
		else
		{
			BtnControlBroadcast.Visibility = Visibility.Visible;
			BtnStopStudentDemo.Visibility = Visibility.Collapsed;
			ControlBroadcastBanner.Visibility = Visibility.Collapsed;
			if (_isRemoteControlActive)
			{
				SetRemoteControlButton("\ud83d\uddb1\ufe0f", "退出控制", "active", "点击退出远程控制");
				base.Title = "远程控制中 - " + _device.StudentName;
			}
			else
			{
				SetRemoteControlButton("\ud83d\uddb1\ufe0f", "远程控制", null, "远程控制该学生机桌面（仅教师与该学生可见）");
				base.Title = "监看 - " + _device.StudentName;
			}
		}
	}

	private void Device_PropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == "ScreenThumbnail")
		{
			base.Dispatcher.Invoke(UpdateScreenImage);
		}
	}

	private void UpdateScreenImage()
	{
		if (!_isSdkReceiverActive)
		{
			BitmapSource screenThumbnail = _device.ScreenThumbnail;
			if (screenThumbnail != null)
			{
				ScreenImage.Source = screenThumbnail;
				PlaceholderText.Visibility = Visibility.Collapsed;
			}
		}
	}

	private async void BlackScreen_Click(object sender, RoutedEventArgs e)
	{
		if (_device.Status == ClientStatus.BlackScreen)
		{
			await _viewModel.SendUnlockToDeviceAsync(_device.ClientId);
		}
		else
		{
			await _viewModel.SendBlackScreenToDeviceAsync(_device.ClientId);
		}
	}

	private async void SendNotice_Click(object sender, RoutedEventArgs e)
	{
		NoticeInputWindow noticeInputWindow = new NoticeInputWindow
		{
			Owner = this
		};
		if (noticeInputWindow.ShowDialog() == true)
		{
			await _viewModel.SendNoticeToDeviceAsync(_device.ClientId, noticeInputWindow.NoticeTitle, noticeInputWindow.ResultContent);
		}
	}

	private async void Shutdown_Click(object sender, RoutedEventArgs e)
	{
		ConfirmShutdownDialog confirmShutdownDialog = new ConfirmShutdownDialog("远程关机", $"即将关闭学生【{_device.StudentName}】({_device.MachineName}) 的电脑，请确保已保存作业。", showCountdown: true, 1);
		if (confirmShutdownDialog.ShowDialog() == true)
		{
			await _viewModel.SendShutdownToDeviceAsync(_device.ClientId, confirmShutdownDialog.CountdownSeconds);
		}
	}

	private async void Reboot_Click(object sender, RoutedEventArgs e)
	{
		ConfirmShutdownDialog confirmShutdownDialog = new ConfirmShutdownDialog("远程重启", $"即将重启学生【{_device.StudentName}】({_device.MachineName}) 的电脑，请确保已保存作业。", showCountdown: true, 1);
		if (confirmShutdownDialog.ShowDialog() == true)
		{
			await _viewModel.SendRebootToDeviceAsync(_device.ClientId, confirmShutdownDialog.CountdownSeconds);
		}
	}

	private async void TerminateTopWindow_Click(object sender, RoutedEventArgs e)
	{
		if (_device != null && _viewModel != null)
		{
			string text = (string.IsNullOrWhiteSpace(_device.ForegroundProcessName) ? "未知程序" : _device.ForegroundProcessName);
			string text2 = (string.IsNullOrWhiteSpace(_device.ForegroundWindow) ? "未知窗口" : _device.ForegroundWindow);
			if (text == "未知程序" || text2 == "未知窗口")
			{
				StyledMessageBox.Show("当前未获取到完整的前台程序和窗口信息，未执行终止操作。", "无法确认终止对象", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			else if (StyledMessageBox.Show($"即将终止学生【{_device.StudentName}】({_device.MachineName}) 当前最顶层窗口所属程序：\n\n程序：{text}\n窗口：{text2}\n\n确认继续吗？", "确认终止最顶层窗口", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
			{
				await _viewModel.TerminateForegroundWindowAsync(_device);
			}
		}
	}

	private void RemoteAppManage_Click(object sender, RoutedEventArgs e)
	{
		if (_device != null && _viewModel != null)
		{
			MainWindow.OpenOrActivateRemoteAppManage(_viewModel, new List<string> { _device.ClientId }, this);
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void RemoteControl_Click(object sender, RoutedEventArgs e)
	{
		_isRemoteControlActive = !_isRemoteControlActive;
		if (_isRemoteControlActive)
		{
			_viewModel.SendRemoteControlStartAsync(_device.ClientId);
			ScreenImage.Cursor = Cursors.Arrow;
			base.Focusable = true;
			Focus();
			Keyboard.Focus(this);
			StartKeyboardHook();
			base.PreviewKeyDown += Window_PreviewKeyDown;
			base.PreviewKeyUp += Window_PreviewKeyUp;
			if (!_isSdkReceiverActive)
			{
				_highQualityTimer.Tick -= HighQualityTick;
				_highQualityTimer.Tick += RemoteControlTick;
				_remoteRefreshMs = _viewModel.RemoteControlRefreshMs;
				_highQualityTimer.Interval = TimeSpan.FromMilliseconds(_remoteRefreshMs);
			}
		}
		else
		{
			_viewModel.SendRemoteControlStopAsync(_device.ClientId);
			ScreenImage.Cursor = Cursors.Arrow;
			StopKeyboardHook();
			base.PreviewKeyDown -= Window_PreviewKeyDown;
			base.PreviewKeyUp -= Window_PreviewKeyUp;
			if (!_isSdkReceiverActive)
			{
				_highQualityTimer.Tick -= RemoteControlTick;
				_highQualityTimer.Tick += HighQualityTick;
				_highQualityTimer.Interval = TimeSpan.FromSeconds(2.0);
			}
		}
		UpdateRemoteControlButtonState();
	}

	private async void HighQualityTick(object? sender, EventArgs e)
	{
		await _viewModel.RequestHighQualityCaptureAsync(_device.ClientId);
	}

	private async void RemoteControlTick(object? sender, EventArgs e)
	{
		if (_isCapturing)
		{
			return;
		}
		_isCapturing = true;
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			await _viewModel.RequestRemoteControlCaptureAsync(_device.ClientId);
		}
		finally
		{
			sw.Stop();
			_isCapturing = false;
			AdaptRefreshInterval(sw.ElapsedMilliseconds);
		}
	}

	private void AdaptRefreshInterval(long elapsedMs)
	{
		int remoteControlRefreshMs = _viewModel.RemoteControlRefreshMs;
		if (elapsedMs > _remoteRefreshMs)
		{
			_fastTickCount = 0;
			if (++_slowTickCount >= 3)
			{
				_slowTickCount = 0;
				_remoteRefreshMs = Math.Min(500, (int)((double)_remoteRefreshMs * 1.5));
				_highQualityTimer.Interval = TimeSpan.FromMilliseconds(_remoteRefreshMs);
			}
		}
		else if (_remoteRefreshMs > remoteControlRefreshMs && elapsedMs < _remoteRefreshMs / 2)
		{
			_slowTickCount = 0;
			if (++_fastTickCount >= 10)
			{
				_fastTickCount = 0;
				_remoteRefreshMs = Math.Max(remoteControlRefreshMs, (int)((double)_remoteRefreshMs / 1.5));
				_highQualityTimer.Interval = TimeSpan.FromMilliseconds(_remoteRefreshMs);
			}
		}
		else
		{
			_slowTickCount = 0;
			_fastTickCount = 0;
		}
	}

	private (double rx, double ry, bool valid) GetRelativePosition(MouseEventArgs e)
	{
		if (!(ScreenImage.Source is BitmapSource bitmapSource))
		{
			return (rx: 0.0, ry: 0.0, valid: false);
		}
		Point position = e.GetPosition(ScreenImage);
		double actualWidth = ScreenImage.ActualWidth;
		double actualHeight = ScreenImage.ActualHeight;
		double val = actualWidth / (double)bitmapSource.PixelWidth;
		double val2 = actualHeight / (double)bitmapSource.PixelHeight;
		double num = Math.Min(val, val2);
		double num2 = (double)bitmapSource.PixelWidth * num;
		double num3 = (double)bitmapSource.PixelHeight * num;
		double num4 = (actualWidth - num2) / 2.0;
		double num5 = (actualHeight - num3) / 2.0;
		double num6 = (position.X - num4) / num2;
		double num7 = (position.Y - num5) / num3;
		if (num6 < 0.0 || num6 > 1.0 || num7 < 0.0 || num7 > 1.0)
		{
			return (rx: 0.0, ry: 0.0, valid: false);
		}
		return (rx: num6, ry: num7, valid: true);
	}

	private void ScreenImage_MouseMove(object sender, MouseEventArgs e)
	{
		if (_isRemoteControlActive && !(DateTime.Now - _lastMouseSendTime < MouseSendInterval))
		{
			_lastMouseSendTime = DateTime.Now;
			(double rx, double ry, bool valid) relativePosition = GetRelativePosition(e);
			var (relativeX, relativeY, _) = relativePosition;
			if (relativePosition.valid)
			{
				_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
				{
					InputType = RemoteInputType.MouseMove,
					RelativeX = relativeX,
					RelativeY = relativeY
				});
			}
		}
	}

	private void ScreenImage_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (_isRemoteControlActive)
		{
			if (!base.IsActive)
			{
				Activate();
			}
			Focus();
			Keyboard.Focus(this);
			(double rx, double ry, bool valid) relativePosition = GetRelativePosition(e);
			var (relativeX, relativeY, _) = relativePosition;
			if (relativePosition.valid)
			{
				int mouseButton = ((e.ChangedButton == MouseButton.Right) ? 1 : ((e.ChangedButton == MouseButton.Middle) ? 2 : 0));
				_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
				{
					InputType = RemoteInputType.MouseDown,
					RelativeX = relativeX,
					RelativeY = relativeY,
					MouseButton = mouseButton
				});
			}
		}
	}

	private void ScreenImage_MouseUp(object sender, MouseButtonEventArgs e)
	{
		if (_isRemoteControlActive)
		{
			(double rx, double ry, bool valid) relativePosition = GetRelativePosition(e);
			var (relativeX, relativeY, _) = relativePosition;
			if (relativePosition.valid)
			{
				int mouseButton = ((e.ChangedButton == MouseButton.Right) ? 1 : ((e.ChangedButton == MouseButton.Middle) ? 2 : 0));
				_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
				{
					InputType = RemoteInputType.MouseUp,
					RelativeX = relativeX,
					RelativeY = relativeY,
					MouseButton = mouseButton
				});
			}
		}
	}

	private void ScreenImage_MouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (_isRemoteControlActive)
		{
			(double rx, double ry, bool valid) relativePosition = GetRelativePosition(e);
			var (relativeX, relativeY, _) = relativePosition;
			if (relativePosition.valid)
			{
				_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
				{
					InputType = RemoteInputType.MouseWheel,
					RelativeX = relativeX,
					RelativeY = relativeY,
					WheelDelta = e.Delta
				});
			}
		}
	}

	private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (_isRemoteControlActive && _keyboardHookHandle == IntPtr.Zero)
		{
			int num = KeyInterop.VirtualKeyFromKey((e.Key == Key.System) ? e.SystemKey : e.Key);
			if (num == 0)
			{
				e.Handled = true;
				return;
			}
			_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
			{
				InputType = RemoteInputType.KeyDown,
				VirtualKeyCode = num
			});
			e.Handled = true;
		}
	}

	private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
	{
		if (_isRemoteControlActive && _keyboardHookHandle == IntPtr.Zero)
		{
			int num = KeyInterop.VirtualKeyFromKey((e.Key == Key.System) ? e.SystemKey : e.Key);
			if (num == 0)
			{
				e.Handled = true;
				return;
			}
			_viewModel.SendRemoteInputAsync(_device.ClientId, new RemoteControlInputMessage
			{
				InputType = RemoteInputType.KeyUp,
				VirtualKeyCode = num
			});
			e.Handled = true;
		}
	}

	private void StartSdkDemoReceiver()
	{
		try
		{
			ScreenBroadcastSDK.EnsureInitialized();
			ScreenBroadcastSDK.SB_ReceiverConfig config = ScreenBroadcastSDK.SB_ReceiverConfig.CreateDefault();
			config.network_mode = ScreenBroadcastSDK.SB_NetworkMode.Multicast;
			config.source_address = ((!string.IsNullOrWhiteSpace(_viewModel.StudentDemoMulticastAddress)) ? _viewModel.StudentDemoMulticastAddress : "225.42.42.1");
			config.listen_port = (ushort)((_viewModel.StudentDemoMulticastPort > 0) ? ((uint)_viewModel.StudentDemoMulticastPort) : 19800u);
			config.render_hwnd = IntPtr.Zero;
			string text = _viewModel.SelectedNetworkInterface?.Address?.ToString();
			if (!string.IsNullOrEmpty(text))
			{
				config.bind_address = text;
			}
			_receiverHandle = ScreenBroadcastSDK.SB_CreateReceiver(ref config);
			if (_receiverHandle == IntPtr.Zero)
			{
				SimpleLogger.Warn("[FullscreenMonitor] SB_CreateReceiver 失败，降级使用常规监看截图");
				FallbackToTimerCapture();
				return;
			}
			_frameCallback = OnDemoSdkFrame;
			ScreenBroadcastSDK.SB_SetFrameCallback(_receiverHandle, _frameCallback, IntPtr.Zero);
			int num = ScreenBroadcastSDK.SB_StartReceive(_receiverHandle);
			if (num != 0)
			{
				SimpleLogger.Warn($"[FullscreenMonitor] SB_StartReceive 失败 (ret={num})");
				ScreenBroadcastSDK.SB_DestroyReceiver(_receiverHandle);
				_receiverHandle = IntPtr.Zero;
				_frameCallback = null;
				FallbackToTimerCapture();
			}
			else
			{
				_isSdkReceiverActive = true;
				SimpleLogger.Info($"[FullscreenMonitor] 成功启动学生演示组播接收: {config.source_address}:{config.listen_port}");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[FullscreenMonitor] 启动学生演示组播接收异常", ex);
			FallbackToTimerCapture();
		}
	}

	private void FallbackToTimerCapture()
	{
		_viewModel.FullscreenMonitorClientId = _device.ClientId;
		_viewModel.RequestHighQualityCaptureAsync(_device.ClientId);
		_highQualityTimer?.Start();
	}

	private void OnDemoSdkFrame(nint data, int width, int height, int stride, ulong timestamp_us, nint user_data)
	{
		if (!_isSdkReceiverActive || data == IntPtr.Zero || width <= 0 || height <= 0)
		{
			return;
		}
		if (Interlocked.Increment(ref _pendingFrames) > 1)
		{
			Interlocked.Decrement(ref _pendingFrames);
			return;
		}
		int num = height * stride;
		byte[] pixels = null;
		bool flag = false;
		try
		{
			pixels = ArrayPool<byte>.Shared.Rent(num);
			Marshal.Copy(data, pixels, 0, num);
			base.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate
			{
				Interlocked.Decrement(ref _pendingFrames);
				if (!_isSdkReceiverActive)
				{
					ArrayPool<byte>.Shared.Return(pixels);
					return;
				}
				try
				{
					if (_writeableBitmap == null || _writeableBitmap.PixelWidth != width || _writeableBitmap.PixelHeight != height)
					{
						_writeableBitmap = new WriteableBitmap(width, height, 96.0, 96.0, PixelFormats.Bgra32, null);
						ScreenImage.Source = _writeableBitmap;
						PlaceholderText.Visibility = Visibility.Collapsed;
					}
					_writeableBitmap.Lock();
					_writeableBitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
					_writeableBitmap.Unlock();
				}
				catch (Exception ex2)
				{
					SimpleLogger.Warn("[FullscreenMonitor] 渲染视频帧异常: " + ex2.Message);
				}
				finally
				{
					ArrayPool<byte>.Shared.Return(pixels);
				}
			});
			flag = true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[FullscreenMonitor] 拷贝视频帧异常: " + ex.Message);
		}
		finally
		{
			if (!flag)
			{
				if (pixels != null)
				{
					ArrayPool<byte>.Shared.Return(pixels);
				}
				Interlocked.Decrement(ref _pendingFrames);
			}
		}
	}

	private void StopSdkDemoReceiver()
	{
		if (_receiverHandle != IntPtr.Zero)
		{
			_isSdkReceiverActive = false;
			try
			{
				ScreenBroadcastSDK.SB_StopReceive(_receiverHandle);
				ScreenBroadcastSDK.SB_DestroyReceiver(_receiverHandle);
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[FullscreenMonitor] 停止 SDK 接收异常: " + ex.Message);
			}
			_receiverHandle = IntPtr.Zero;
			_frameCallback = null;
		}
	}

	protected override void OnClosed(EventArgs e)
	{
		StopKeyboardHook();
		_viewModel.PropertyChanged -= ViewModel_PropertyChanged;
		StopSdkDemoReceiver();
		_highQualityTimer.Stop();
		if (_isRemoteControlActive)
		{
			_viewModel.SendRemoteControlStopAsync(_device.ClientId);
		}
		_viewModel.FullscreenMonitorClientId = null;
		_device.PropertyChanged -= Device_PropertyChanged;
		base.OnClosed(e);
	}

}
