using System;
using System.Buffers;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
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
using Shared.Interop;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Services;

namespace StudentAgent.Views;

public partial class BroadcastViewWindow : Window
{
	[ComImport]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
	private interface IVirtualDesktopManager
	{
		[PreserveSig]
		int IsWindowOnCurrentVirtualDesktop(nint topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);

		[PreserveSig]
		int GetWindowDesktopId(nint topLevelWindow, out Guid desktopId);

		[PreserveSig]
		int MoveWindowToDesktop(nint topLevelWindow, ref Guid desktopId);
	}

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private static readonly nint HWND_NOTOPMOST = new IntPtr(-2);

	private static readonly nint HWND_BOTTOM = new IntPtr(1);

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOACTIVATE = 16u;

	private const byte VK_ESCAPE = 27;

	private const uint KEYEVENTF_KEYUP = 2u;

	private IVirtualDesktopManager? _vdManager;

	private readonly ScreenRecordingService _recordingService = new ScreenRecordingService();

	private int _lastWidth;

	private int _lastHeight;

	private bool _isWindowMode;

	private DispatcherTimer? _topmostTimer;

	private DispatcherTimer? _toolbarHideTimer;

	private bool _isYielding;

	private const int MaxYieldCount = 3;

	private const int YieldCooldownDurationSeconds = 60;

	private int _yieldRemainingCount = 3;

	private int _yieldRemainingSeconds = 10;

	private int _yieldCooldownSeconds;

	private DispatcherTimer? _yieldTimer;

	private DispatcherTimer? _yieldCooldownTimer;

	private bool _allowStudentRecord = true;

	private bool _allowStudentYield = true;

	private WriteableBitmap? _writeableBitmap;

	private volatile bool _isActive;

	private volatile int _pendingFrames;

	private nint _receiverHandle;

	private ScreenBroadcastSDK.SB_FrameCallback? _frameCallback;

	private bool _useNativePipeline;

	private DispatcherTimer? _receiverStatsTimer;

	private static readonly ScreenBroadcastSDK.SB_LogCallback _sdkLogCallback = OnSdkLog;

	private static bool _sdkLogCallbackSet;

	private BroadcastDisplayMode _currentDisplayMode;

	private BroadcastWindowLayoutMode _currentLayoutMode;

	private bool _isFixedSize = true;

	private bool _isPositionFixed;

	private BroadcastWindowLayoutMode _savedWindowLayoutMode = BroadcastWindowLayoutMode.FreeWindow;

	private bool _savedIsPositionFixed;

	private double _savedCustomX;

	private double _savedCustomY;

	private double _savedCustomWidth;

	private double _savedCustomHeight;

	private bool _hasSavedWindowLayout;

	private bool _allowStudentWindowAdjust;

	private const double MinSafeWindowWidth = 640.0;

	private const double MinSafeWindowHeight = 480.0;

	private long _lastReportedLostPackets;

	private long _lastReportedDecodedFrames;

	private int _statsTickCounter;

	private DateTime _lastKeyframeRequestTime = DateTime.MinValue;

	private DateTime _receiverStartTime = DateTime.MinValue;

	private bool _isTcpFallbackRequested;

	private volatile bool _preferTcpStream;

	private int _zeroRecvCount;

	private int _lossyWindowCount;

	private const int ChronicLossChunksPerWindow = 30;

	private DispatcherTimer? _demoBannerTimer;

	private DispatcherTimer? _attentionCheckTimer;

	private int _attentionTotalSeconds;

	private int _attentionRemainingSeconds;

	private Action<bool, int>? _attentionCallback;

	private bool _isAttentionCompleted;


























	public bool IsNativePipeline => _useNativePipeline;

	public event Action<double, int>? OnQualityChangeRequested;

	public event Action<string>? OnKeyframeRequested;

	public event Action<string>? OnTcpFallbackRequested;

	public event Action<string>? OnStatsReported;

	public event Action<bool>? OnStudentWindowModeToggled;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

	private static void OnSdkLog(ScreenBroadcastSDK.SB_LogLevel level, string message, nint userData)
	{
		if (level >= ScreenBroadcastSDK.SB_LogLevel.Warn)
		{
			SimpleLogger.Warn("[SDK] " + message);
		}
		else
		{
			SimpleLogger.Info("[SDK] " + message);
		}
	}

	[SupportedOSPlatform("windows")]
	private void InitVirtualDesktopManager()
	{
		try
		{
			Type typeFromCLSID = Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"));
			if (typeFromCLSID != null)
			{
				_vdManager = (IVirtualDesktopManager)Activator.CreateInstance(typeFromCLSID);
			}
		}
		catch
		{
		}
	}

	public void ResetTcpFallbackState()
	{
		_preferTcpStream = false;
		_isTcpFallbackRequested = false;
		_zeroRecvCount = 0;
		_lossyWindowCount = 0;
	}

	public BroadcastViewWindow()
	{
		InitializeComponent();
		InitVirtualDesktopManager();
		_recordingService.OnMp4Generated += OnMp4GeneratedHandler;
		base.Closing += delegate(object? s, CancelEventArgs e)
		{
			e.Cancel = true;
		};
		base.StateChanged += BroadcastViewWindow_StateChanged;
		base.LocationChanged += BroadcastViewWindow_LocationChanged;
		base.SizeChanged += BroadcastViewWindow_SizeChanged;
		base.MouseMove += OnWindowMouseMove;
		base.PreviewKeyDown += BroadcastViewWindow_PreviewKeyDown;
		_toolbarHideTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};
		_toolbarHideTimer.Tick += delegate
		{
			_toolbarHideTimer.Stop();
			HideToolbar();
		};
		_yieldTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_yieldTimer.Tick += YieldTimer_Tick;
		_yieldCooldownTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_yieldCooldownTimer.Tick += YieldCooldownTimer_Tick;
		_topmostTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(500.0)
		};
		_topmostTimer.Tick += delegate
		{
			if (base.IsVisible && !_isYielding)
			{
				nint handle = new WindowInteropHelper(this).Handle;
				if (handle != IntPtr.Zero)
				{
					try
					{
						if (_vdManager != null && _vdManager.IsWindowOnCurrentVirtualDesktop(handle, out var onCurrentDesktop) == 0 && !onCurrentDesktop)
						{
							bool flag = false;
							nint foregroundWindow = GetForegroundWindow();
							if (foregroundWindow != IntPtr.Zero && foregroundWindow != handle && _vdManager.GetWindowDesktopId(foregroundWindow, out var desktopId) == 0 && desktopId != Guid.Empty && _vdManager.MoveWindowToDesktop(handle, ref desktopId) == 0)
							{
								flag = true;
								SimpleLogger.Info("[广播] 检测到虚拟桌面切换，已将广播窗口拉回当前桌面");
							}
							if (!flag)
							{
								Hide();
								Show();
								Activate();
								SimpleLogger.Info("[广播] 检测到虚拟桌面切换，已通过 Hide/Show 重建将广播窗口拉回当前桌面");
							}
						}
					}
					catch
					{
					}
					if (_isWindowMode)
					{
						nint foregroundWindow2 = GetForegroundWindow();
						if (foregroundWindow2 != IntPtr.Zero && foregroundWindow2 != handle)
						{
							GetWindowThreadProcessId(foregroundWindow2, out var lpdwProcessId);
							if (lpdwProcessId != 0)
							{
								try
								{
									using Process process = Process.GetProcessById((int)lpdwProcessId);
									string text = process.ProcessName.ToLower();
									if (text == "startmenuexperiencehost" || text == "explorer")
									{
										return;
									}
								}
								catch
								{
								}
							}
						}
						SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, 19u);
					}
					else
					{
						SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, 19u);
						if (base.WindowState != WindowState.Maximized)
						{
							base.WindowState = WindowState.Maximized;
						}
					}
				}
			}
		};
		_topmostTimer.Start();
	}

	private void BroadcastViewWindow_StateChanged(object? sender, EventArgs e)
	{
		if (!_isYielding && _isWindowMode && base.WindowState == WindowState.Minimized)
		{
			base.WindowState = WindowState.Normal;
		}
	}

	private void BroadcastViewWindow_LocationChanged(object? sender, EventArgs e)
	{
		if (_isWindowMode && _isFixedSize)
		{
			Rect workArea = SystemParameters.WorkArea;
			double num = base.Left;
			double num2 = base.Top;
			if (base.ActualWidth >= workArea.Width || base.Left < -20.0)
			{
				num = 0.0;
			}
			if (base.ActualHeight >= workArea.Height || base.Top < -20.0)
			{
				num2 = 0.0;
			}
			if (base.ActualWidth < workArea.Width && base.Left + base.ActualWidth > workArea.Width + 20.0)
			{
				num = workArea.Width - base.ActualWidth;
			}
			if (base.ActualHeight < workArea.Height && base.Top + base.ActualHeight > workArea.Height + 20.0)
			{
				num2 = workArea.Height - base.ActualHeight;
			}
			if (Math.Abs(num - base.Left) > 1.0)
			{
				base.Left = num;
			}
			if (Math.Abs(num2 - base.Top) > 1.0)
			{
				base.Top = num2;
			}
		}
	}

	private void BroadcastViewWindow_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		if (_isWindowMode && _isFixedSize)
		{
			Rect workArea = SystemParameters.WorkArea;
			if (base.ActualWidth >= workArea.Width)
			{
				base.Left = 0.0;
			}
			else if (base.Left + base.ActualWidth > workArea.Width)
			{
				base.Left = workArea.Width - base.ActualWidth;
			}
			if (base.ActualHeight >= workArea.Height)
			{
				base.Top = 0.0;
			}
			else if (base.Top + base.ActualHeight > workArea.Height)
			{
				base.Top = workArea.Height - base.ActualHeight;
			}
		}
	}

	public void SwitchToWindowMode()
	{
		base.Dispatcher.Invoke(delegate
		{
			_isWindowMode = true;
			_currentLayoutMode = BroadcastWindowLayoutMode.FreeWindow;
			base.WindowState = WindowState.Normal;
			base.WindowStyle = WindowStyle.SingleBorderWindow;
			base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
			base.Topmost = true;
			Rect workArea = SystemParameters.WorkArea;
			double width = workArea.Width * 0.7;
			double height = workArea.Height * 0.7;
			base.MaxWidth = double.PositiveInfinity;
			base.MaxHeight = double.PositiveInfinity;
			base.MinWidth = Math.Min(640.0, workArea.Width);
			base.MinHeight = Math.Min(480.0, workArea.Height);
			base.Width = width;
			base.Height = height;
			base.Left = (workArea.Width - base.Width) / 2.0;
			base.Top = (workArea.Height - base.Height) / 2.0;
			WindowModeIndicator.Text = "\ud83d\udcfa 窗口模式";
			UpdateYieldButtonState();
			YieldButton.Visibility = ((!_allowStudentYield) ? Visibility.Collapsed : Visibility.Visible);
			_savedWindowLayoutMode = BroadcastWindowLayoutMode.FreeWindow;
			_savedIsPositionFixed = false;
			_hasSavedWindowLayout = true;
			UpdateFullscreenToggleButtonState();
			_currentDisplayMode = BroadcastDisplayMode.Default;
			ShowToolbar();
			_toolbarHideTimer?.Stop();
			_toolbarHideTimer?.Start();
			this.OnStudentWindowModeToggled?.Invoke(obj: true);
		});
	}

	public void SwitchToFullscreen()
	{
		base.Dispatcher.Invoke(delegate
		{
			_isWindowMode = false;
			_currentLayoutMode = BroadcastWindowLayoutMode.Fullscreen;
			base.MaxWidth = double.PositiveInfinity;
			base.MaxHeight = double.PositiveInfinity;
			base.MinWidth = 640.0;
			base.MinHeight = 480.0;
			base.WindowState = WindowState.Normal;
			base.WindowStyle = WindowStyle.None;
			base.ResizeMode = ResizeMode.NoResize;
			base.Left = 0.0;
			base.Top = 0.0;
			base.Width = SystemParameters.PrimaryScreenWidth;
			base.Height = SystemParameters.PrimaryScreenHeight;
			base.WindowState = WindowState.Maximized;
			base.Topmost = true;
			WindowModeIndicator.Text = "";
			YieldButton.Visibility = Visibility.Collapsed;
			if (_isYielding)
			{
				EndYield(startCooldown: false);
			}
			UpdateFullscreenToggleButtonState();
			_currentDisplayMode = BroadcastDisplayMode.Default;
			HideToolbar();
			this.OnStudentWindowModeToggled?.Invoke(obj: false);
		});
	}

	protected override void OnClosed(EventArgs e)
	{
		_isActive = false;
		_topmostTimer?.Stop();
		_toolbarHideTimer?.Stop();
		_yieldTimer?.Stop();
		_yieldCooldownTimer?.Stop();
		StopNativeReceiver();
		base.OnClosed(e);
	}

	public void SetWindowMode(bool windowed)
	{
		if (windowed)
		{
			ApplyWindowLayout(BroadcastWindowLayoutMode.FreeWindow, isFixedPosition: false);
		}
		else
		{
			ApplyWindowLayout(BroadcastWindowLayoutMode.Fullscreen);
		}
	}

	public void ApplyWindowLayout(BroadcastWindowLayoutMode mode, bool isFixedPosition = true, double customX = 0.0, double customY = 0.0, double customWidth = 0.0, double customHeight = 0.0, bool? allowResize = null)
	{
		base.Dispatcher.Invoke(delegate
		{
			_currentLayoutMode = mode;
			if (allowResize.HasValue)
			{
				_allowStudentWindowAdjust = allowResize.Value;
			}
			bool isActive = _isActive;
			_isActive = false;
			try
			{
				if (mode == BroadcastWindowLayoutMode.Fullscreen)
				{
					_hasSavedWindowLayout = false;
				}
				else
				{
					_savedWindowLayoutMode = mode;
					_savedIsPositionFixed = isFixedPosition;
					_savedCustomX = customX;
					_savedCustomY = customY;
					_savedCustomWidth = customWidth;
					_savedCustomHeight = customHeight;
					_hasSavedWindowLayout = true;
				}
				switch (mode)
				{
				case BroadcastWindowLayoutMode.Fullscreen:
					SwitchToFullscreen();
					break;
				case BroadcastWindowLayoutMode.LeftLarge:
					ApplyLockedDock(0.7, isLeft: true, "◧ 靠左大分屏", isFixedPosition);
					break;
				case BroadcastWindowLayoutMode.CenterLarge:
				case BroadcastWindowLayoutMode.FreeWindow:
					ApplyCenterLargeWindow(0.7, (mode == BroadcastWindowLayoutMode.FreeWindow) ? "\ud83d\udcfa 窗口模式" : "\ud83d\udcfa 居中大窗", isFixedPosition);
					break;
				case BroadcastWindowLayoutMode.CustomRect:
					ApplyCustomRectLayout(customX, customY, customWidth, customHeight, isFixedPosition);
					break;
				}
			}
			finally
			{
				UpdateFullscreenToggleButtonState();
				_isActive = isActive;
			}
		});
	}

	private void ApplyLockedDock(double widthRatio, bool isLeft, string indicatorText, bool isFixedPosition = true)
	{
		_isWindowMode = true;
		_isPositionFixed = isFixedPosition;
		Rect workArea = SystemParameters.WorkArea;
		double num = Math.Round(workArea.Width * widthRatio);
		double num2 = 1.7777777777777777;
		if (_lastWidth > 0 && _lastHeight > 0)
		{
			double num3 = (double)_lastWidth / (double)_lastHeight;
			if (num3 > 0.5 && num3 < 3.5)
			{
				num2 = num3;
			}
		}
		double num4 = Math.Min(workArea.Height, Math.Round(num / num2));
		base.WindowState = WindowState.Normal;
		base.Topmost = true;
		if (isFixedPosition)
		{
			base.WindowStyle = WindowStyle.None;
			base.ResizeMode = ResizeMode.NoResize;
			base.MinWidth = num;
			base.MaxWidth = num;
			base.MinHeight = num4;
			base.MaxHeight = num4;
		}
		else
		{
			base.WindowStyle = WindowStyle.SingleBorderWindow;
			base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
			base.MinWidth = Math.Min(640.0, workArea.Width);
			base.MinHeight = Math.Min(480.0, workArea.Height);
			base.MaxWidth = double.PositiveInfinity;
			base.MaxHeight = double.PositiveInfinity;
		}
		base.Width = num;
		base.Height = num4;
		base.Left = (isLeft ? workArea.Left : (workArea.Left + (workArea.Width - num)));
		base.Top = workArea.Top;
		WindowModeIndicator.Text = (isFixedPosition ? (indicatorText + " (已固定)") : (indicatorText + " (可移动)"));
		UpdateYieldButtonState();
		YieldButton.Visibility = ((!_allowStudentYield) ? Visibility.Collapsed : Visibility.Visible);
		ShowToolbar();
		_toolbarHideTimer?.Stop();
		_toolbarHideTimer?.Start();
		this.OnStudentWindowModeToggled?.Invoke(obj: true);
	}

	private void ApplyCenterLargeWindow(double ratio, string indicatorText, bool isFixedPosition = true)
	{
		_isWindowMode = true;
		_isPositionFixed = isFixedPosition;
		Rect workArea = SystemParameters.WorkArea;
		double num = Math.Round(workArea.Width * ratio);
		double num2 = Math.Round(workArea.Height * ratio);
		base.WindowState = WindowState.Normal;
		base.Topmost = true;
		if (isFixedPosition)
		{
			base.WindowStyle = WindowStyle.None;
			base.ResizeMode = ResizeMode.NoResize;
			base.MinWidth = num;
			base.MaxWidth = num;
			base.MinHeight = num2;
			base.MaxHeight = num2;
		}
		else
		{
			base.WindowStyle = WindowStyle.SingleBorderWindow;
			base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
			base.MinWidth = Math.Min(640.0, workArea.Width);
			base.MinHeight = Math.Min(480.0, workArea.Height);
			base.MaxWidth = double.PositiveInfinity;
			base.MaxHeight = double.PositiveInfinity;
		}
		base.Width = num;
		base.Height = num2;
		base.Left = Math.Round(workArea.Left + (workArea.Width - num) / 2.0);
		base.Top = Math.Round(workArea.Top + (workArea.Height - num2) / 2.0);
		WindowModeIndicator.Text = (isFixedPosition ? (indicatorText + " (已固定)") : (indicatorText + " (可移动)"));
		UpdateYieldButtonState();
		YieldButton.Visibility = ((!_allowStudentYield) ? Visibility.Collapsed : Visibility.Visible);
		ShowToolbar();
		_toolbarHideTimer?.Stop();
		_toolbarHideTimer?.Start();
		this.OnStudentWindowModeToggled?.Invoke(obj: true);
	}

	public void ApplyCustomRectLayout(double customX, double customY, double customWidth, double customHeight, bool isFixedPosition = true)
	{
		base.Dispatcher.Invoke(delegate
		{
			bool isActive = _isActive;
			_isActive = false;
			try
			{
				_isWindowMode = true;
				_isPositionFixed = isFixedPosition;
				Rect workArea = SystemParameters.WorkArea;
				double num = Math.Clamp(customWidth, 200.0, workArea.Width);
				double num2 = Math.Clamp(customHeight, 150.0, workArea.Height);
				double left = Math.Clamp(customX, workArea.Left, Math.Max(workArea.Left, workArea.Right - num));
				double top = Math.Clamp(customY, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - num2));
				base.WindowState = WindowState.Normal;
				base.Topmost = true;
				if (isFixedPosition)
				{
					base.WindowStyle = WindowStyle.None;
					base.ResizeMode = ResizeMode.NoResize;
					base.MinWidth = num;
					base.MaxWidth = num;
					base.MinHeight = num2;
					base.MaxHeight = num2;
				}
				else
				{
					base.WindowStyle = WindowStyle.SingleBorderWindow;
					base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
					base.MinWidth = Math.Min(Math.Min(640.0, workArea.Width), num);
					base.MinHeight = Math.Min(Math.Min(480.0, workArea.Height), num2);
					base.MaxWidth = double.PositiveInfinity;
					base.MaxHeight = double.PositiveInfinity;
				}
				base.Width = num;
				base.Height = num2;
				base.Left = left;
				base.Top = top;
				WindowModeIndicator.Text = (isFixedPosition ? "\ud83d\udcd0 自定义范围 (已固定)" : "\ud83d\udcd0 自定义范围 (可移动)");
				UpdateYieldButtonState();
				YieldButton.Visibility = ((!_allowStudentYield) ? Visibility.Collapsed : Visibility.Visible);
				ShowToolbar();
				_toolbarHideTimer?.Stop();
				_toolbarHideTimer?.Start();
				this.OnStudentWindowModeToggled?.Invoke(obj: true);
			}
			finally
			{
				_isActive = isActive;
			}
		});
	}

	public void SetPositionFixed(bool isFixed, bool? allowResize = null)
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_isWindowMode)
			{
				if (allowResize.HasValue)
				{
					_allowStudentWindowAdjust = allowResize.Value;
				}
				_isPositionFixed = isFixed;
				if (isFixed)
				{
					base.WindowStyle = WindowStyle.None;
					base.ResizeMode = ResizeMode.NoResize;
					base.MinWidth = base.Width;
					base.MaxWidth = base.Width;
					base.MinHeight = base.Height;
					base.MaxHeight = base.Height;
					if (WindowModeIndicator.Text.Contains("(可移动)"))
					{
						WindowModeIndicator.Text = WindowModeIndicator.Text.Replace("(可移动)", "(已固定)");
					}
				}
				else
				{
					Rect workArea = SystemParameters.WorkArea;
					base.WindowStyle = WindowStyle.SingleBorderWindow;
					base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
					base.MinWidth = Math.Min(640.0, workArea.Width);
					base.MinHeight = Math.Min(480.0, workArea.Height);
					base.MaxWidth = double.PositiveInfinity;
					base.MaxHeight = double.PositiveInfinity;
					if (WindowModeIndicator.Text.Contains("(已固定)"))
					{
						WindowModeIndicator.Text = WindowModeIndicator.Text.Replace("(已固定)", "(可移动)");
					}
				}
			}
		});
	}

	private void AdjustLockedDockHeightIfRatioChanged(int frameWidth, int frameHeight)
	{
		if (!_isWindowMode || !_isPositionFixed || base.WindowStyle != WindowStyle.None || _currentLayoutMode != BroadcastWindowLayoutMode.LeftLarge || frameWidth <= 0 || frameHeight <= 0)
		{
			return;
		}
		double num = (double)frameWidth / (double)frameHeight;
		if (!(num <= 0.5) && !(num > 3.5))
		{
			Rect workArea = SystemParameters.WorkArea;
			double width = base.Width;
			double num2 = Math.Min(workArea.Height, Math.Round(width / num));
			if (Math.Abs(base.Height - num2) > 2.0)
			{
				base.MinHeight = num2;
				base.MaxHeight = num2;
				base.Height = num2;
			}
		}
	}

	private void OnWindowMouseMove(object sender, MouseEventArgs e)
	{
		if (e.GetPosition(this).Y < 60.0)
		{
			ShowToolbar();
			_toolbarHideTimer?.Stop();
			_toolbarHideTimer?.Start();
		}
	}

	private void ShowToolbar()
	{
		TopToolbar.Opacity = 1.0;
		TopToolbar.IsHitTestVisible = true;
	}

	private void HideToolbar()
	{
		TopToolbar.Opacity = 0.0;
		TopToolbar.IsHitTestVisible = false;
	}

	public void SetDemoInfo(bool isStudentDemo, string? presenterName, bool isControlBroadcast = false)
	{
		base.Dispatcher.Invoke(delegate
		{
			string text = ((string.IsNullOrWhiteSpace(presenterName) || presenterName.Trim() == "未设置") ? null : presenterName.Trim());
			if (isStudentDemo)
			{
				if (isControlBroadcast)
				{
					base.Title = (string.IsNullOrEmpty(text) ? "控屏转播观看 (教师操控)" : ("控屏转播观看 - " + text + " (教师操控)"));
					HintText.Text = (string.IsNullOrEmpty(text) ? "正在连接控屏转播画面..." : ("正在连接 " + text + " 的控屏转播画面..."));
					DemoViewerBadgeText.Text = (string.IsNullOrEmpty(text) ? "正在观看控屏转播 (教师操控)" : ("正在观看 " + text + " 控屏转播 (教师操控)"));
					DemoCenterBannerText.Text = (string.IsNullOrEmpty(text) ? "正在观看控屏转播\n教师操控中" : ("正在观看 " + text + " 控屏转播\n教师正在操控演示"));
				}
				else
				{
					base.Title = (string.IsNullOrEmpty(text) ? "学生演示观看" : ("学生演示观看 - " + text));
					HintText.Text = (string.IsNullOrEmpty(text) ? "正在连接学生演示画面..." : ("正在连接 " + text + " 的演示画面..."));
					DemoViewerBadgeText.Text = (string.IsNullOrEmpty(text) ? "正在观看学生演示" : ("正在观看 " + text + " 演示"));
					DemoCenterBannerText.Text = (string.IsNullOrEmpty(text) ? "正在观看演示" : ("正在观看 " + text + " 演示"));
				}
				DemoViewerBadge.Visibility = Visibility.Visible;
				DemoCenterBanner.Visibility = Visibility.Visible;
				if (_demoBannerTimer == null)
				{
					_demoBannerTimer = new DispatcherTimer
					{
						Interval = TimeSpan.FromSeconds(3.0)
					};
				}
				_demoBannerTimer.Stop();
				_demoBannerTimer.Tick -= DemoBannerTimer_Tick;
				_demoBannerTimer.Tick += DemoBannerTimer_Tick;
				_demoBannerTimer.Start();
			}
			else
			{
				base.Title = "教师屏幕广播";
				HintText.Text = "教师正在广播屏幕...";
				DemoViewerBadgeText.Text = "正在观看学生演示";
				DemoViewerBadge.Visibility = Visibility.Collapsed;
				_demoBannerTimer?.Stop();
				DemoCenterBanner.Visibility = Visibility.Collapsed;
			}
		});
	}

	private void DemoBannerTimer_Tick(object? sender, EventArgs e)
	{
		_demoBannerTimer?.Stop();
		DemoCenterBanner.Visibility = Visibility.Collapsed;
	}

	public void SetDisplayMode(BroadcastDisplayMode mode)
	{
		base.Dispatcher.Invoke(delegate
		{
			_currentDisplayMode = mode;
			switch (mode)
			{
			case BroadcastDisplayMode.Default:
				if (_isWindowMode)
				{
					WindowModeIndicator.Text = GetLayoutIndicatorText();
				}
				break;
			case BroadcastDisplayMode.MouseFocus:
				if (_isWindowMode)
				{
					WindowModeIndicator.Text = "\ud83c\udfaf 鼠标焦点模式";
				}
				break;
			}
		});
	}

	private string GetLayoutIndicatorText()
	{
		string text = _currentLayoutMode switch
		{
			BroadcastWindowLayoutMode.LeftLarge => "◧ 靠左大分屏", 
			BroadcastWindowLayoutMode.CenterLarge => "\ud83d\udcfa 居中大窗", 
			BroadcastWindowLayoutMode.CustomRect => "\ud83d\udcd0 自定义范围", 
			_ => "\ud83d\udcfa 窗口模式", 
		};
		if (!_isPositionFixed)
		{
			return text + " (可移动)";
		}
		return text + " (已固定)";
	}

	public void SetFixedSize(bool isFixed)
	{
		base.Dispatcher.Invoke(delegate
		{
			_isFixedSize = isFixed;
			if (_isWindowMode && isFixed)
			{
				Rect workArea = SystemParameters.WorkArea;
				if (base.ActualWidth >= workArea.Width)
				{
					base.Left = 0.0;
				}
				else if (base.Left < 0.0)
				{
					base.Left = 0.0;
				}
				else if (base.Left + base.ActualWidth > workArea.Width)
				{
					base.Left = workArea.Width - base.ActualWidth;
				}
				if (base.ActualHeight >= workArea.Height)
				{
					base.Top = 0.0;
				}
				else if (base.Top < 0.0)
				{
					base.Top = 0.0;
				}
				else if (base.Top + base.ActualHeight > workArea.Height)
				{
					base.Top = workArea.Height - base.ActualHeight;
				}
			}
		});
	}

	public void ShowPauseOverlay()
	{
		base.Dispatcher.Invoke(() => PauseOverlay.Visibility = Visibility.Visible);
	}

	public void HidePauseOverlay()
	{
		base.Dispatcher.Invoke(() => PauseOverlay.Visibility = Visibility.Collapsed);
	}

	private void OnMp4GeneratedHandler(bool success, string mp4Path, string? error)
	{
		base.Dispatcher.InvokeAsync(delegate
		{
			RecordButton.Content = "⏺ 开始录制";
			RecordButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
			RecordIndicator.Visibility = Visibility.Collapsed;
			if (success)
			{
				SimpleLogger.Info("[录屏] 课堂录像已保存为MP4: " + mp4Path);
				WindowModeIndicator.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
				WindowModeIndicator.Text = "✔ 课堂录像已保存至桌面";
				ShowToolbar();
				_toolbarHideTimer?.Stop();
				_toolbarHideTimer?.Start();
				try
				{
					new ToastNotificationWindow("课堂录像已保存", "文件已保存为MP4：\n" + Path.GetFileName(mp4Path), "\ud83c\udfa5", isTopRight: false, 0, 4).Show();
					return;
				}
				catch
				{
					return;
				}
			}
			SimpleLogger.Warn("[录屏] MP4生成未完成: " + error);
			WindowModeIndicator.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
			WindowModeIndicator.Text = "⚠\ufe0f 录像未生成 (时长过短或FFmpeg异常)";
			ShowToolbar();
			_toolbarHideTimer?.Stop();
			_toolbarHideTimer?.Start();
			try
			{
				new ToastNotificationWindow("录像提示", "MP4未生成：" + error, "⚠\ufe0f", isTopRight: false, 0, 4).Show();
			}
			catch
			{
			}
		});
	}

	public void UpdateFrame(byte[] imageData)
	{
		if (!_isActive)
		{
			return;
		}
		if (Interlocked.Increment(ref _pendingFrames) > 1)
		{
			Interlocked.Decrement(ref _pendingFrames);
			return;
		}
		base.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate
		{
			Interlocked.Decrement(ref _pendingFrames);
			if (!_isActive)
			{
				return;
			}
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				using MemoryStream streamSource = new MemoryStream(imageData);
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.StreamSource = streamSource;
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				BroadcastImage.Source = bitmapImage;
				HintText.Visibility = Visibility.Collapsed;
				_lastWidth = bitmapImage.PixelWidth;
				_lastHeight = bitmapImage.PixelHeight;
				ResolutionDisplay.Text = $"{_lastWidth}×{_lastHeight}";
				AdjustLockedDockHeightIfRatioChanged(_lastWidth, _lastHeight);
				if (_recordingService.IsRecording)
				{
					_recordingService.SaveFrame(imageData, _lastWidth, _lastHeight);
				}
			}
			catch
			{
			}
		});
	}

	public void UpdateH264Frame(byte[] nalData, int expectedW, int expectedH)
	{
		_ = _useNativePipeline;
	}

	private void CleanupDecoder()
	{
		_writeableBitmap = null;
	}

	private void RecordButton_Click(object sender, RoutedEventArgs e)
	{
		if (_recordingService.IsRecording)
		{
			_recordingService.StopRecording();
			RecordButton.Content = "⏺ 开始录制";
			RecordButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
			RecordIndicator.Visibility = Visibility.Collapsed;
		}
		else if (_recordingService.StartRecording("课堂广播"))
		{
			RecordButton.Content = "⏹ 停止录制";
			RecordButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626"));
			RecordIndicator.Visibility = Visibility.Visible;
		}
	}

	private void FullscreenToggleButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isWindowMode)
		{
			_savedWindowLayoutMode = _currentLayoutMode;
			_savedIsPositionFixed = _isPositionFixed;
			_hasSavedWindowLayout = true;
			SwitchToFullscreen();
			ShowToolbar();
			_toolbarHideTimer?.Stop();
			_toolbarHideTimer?.Start();
		}
		else if (_hasSavedWindowLayout)
		{
			_hasSavedWindowLayout = false;
			ApplyWindowLayout(_savedWindowLayoutMode, _savedIsPositionFixed, _savedCustomX, _savedCustomY, _savedCustomWidth, _savedCustomHeight);
		}
		else
		{
			SwitchToWindowMode();
		}
	}

	private void UpdateFullscreenToggleButtonState()
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_isWindowMode)
			{
				FullscreenToggleButton.Content = "\ud83d\udda5\ufe0f 全屏";
				FullscreenToggleButton.ToolTip = "切换为无边框沉浸全屏";
				FullscreenToggleButton.Visibility = Visibility.Visible;
			}
			else if (_hasSavedWindowLayout)
			{
				FullscreenToggleButton.Content = "\ud83d\uddd7 窗口";
				FullscreenToggleButton.ToolTip = "还原回之前的窗口/分屏模式";
				FullscreenToggleButton.Visibility = Visibility.Visible;
			}
			else
			{
				FullscreenToggleButton.Visibility = Visibility.Collapsed;
			}
		});
	}

	private void YieldButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isYielding)
		{
			EndYield();
		}
		else if (_yieldRemainingCount > 0 && _yieldCooldownSeconds <= 0)
		{
			StartYield();
		}
	}

	private void StartYield()
	{
		if (_yieldRemainingCount > 0 && _yieldCooldownSeconds <= 0)
		{
			_yieldRemainingCount--;
			_isYielding = true;
			_yieldRemainingSeconds = 10;
			UpdateYieldButtonState();
			ShowToolbar();
			_toolbarHideTimer?.Stop();
			base.Topmost = false;
			nint handle = new WindowInteropHelper(this).Handle;
			if (handle != IntPtr.Zero)
			{
				SetWindowPos(handle, HWND_NOTOPMOST, 0, 0, 0, 0, 19u);
				SetWindowPos(handle, HWND_BOTTOM, 0, 0, 0, 0, 19u);
			}
			_yieldTimer?.Start();
		}
	}

	private void YieldTimer_Tick(object? sender, EventArgs e)
	{
		_yieldRemainingSeconds--;
		if (_yieldRemainingSeconds <= 0)
		{
			EndYield();
		}
		else
		{
			UpdateYieldButtonState();
		}
	}

	private void EndYield(bool startCooldown = true)
	{
		_yieldTimer?.Stop();
		_isYielding = false;
		if (base.WindowState == WindowState.Minimized)
		{
			base.WindowState = WindowState.Normal;
		}
		base.Topmost = true;
		nint handle = new WindowInteropHelper(this).Handle;
		if (handle != IntPtr.Zero)
		{
			SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, 3u);
		}
		if (startCooldown && _yieldRemainingCount > 0)
		{
			_yieldCooldownSeconds = 60;
			_yieldCooldownTimer?.Stop();
			_yieldCooldownTimer?.Start();
		}
		else
		{
			_yieldCooldownSeconds = 0;
			_yieldCooldownTimer?.Stop();
		}
		UpdateYieldButtonState();
		_toolbarHideTimer?.Stop();
		_toolbarHideTimer?.Start();
	}

	private void YieldCooldownTimer_Tick(object? sender, EventArgs e)
	{
		_yieldCooldownSeconds--;
		if (_yieldCooldownSeconds <= 0)
		{
			_yieldCooldownTimer?.Stop();
			_yieldCooldownSeconds = 0;
		}
		UpdateYieldButtonState();
	}

	private void UpdateYieldButtonState()
	{
		if (_isYielding)
		{
			YieldButton.Content = $"⏱\ufe0f 恢复广播 ({_yieldRemainingSeconds}s)";
			YieldButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D97706"));
			YieldButton.Foreground = Brushes.White;
			YieldButton.IsEnabled = true;
			YieldButton.Opacity = 1.0;
			YieldButton.ToolTip = "点击可提前恢复窗口全置顶广播";
		}
		else if (_yieldCooldownSeconds > 0)
		{
			YieldButton.Content = $"⏳ 冷却中 ({_yieldCooldownSeconds}s)";
			YieldButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
			YieldButton.Foreground = Brushes.White;
			YieldButton.IsEnabled = false;
			YieldButton.Opacity = 1.0;
			YieldButton.ToolTip = $"临时避让正在冷却，还剩 {_yieldCooldownSeconds} 秒";
		}
		else if (_yieldRemainingCount <= 0)
		{
			YieldButton.Content = "⏱\ufe0f 避让已耗尽";
			YieldButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B"));
			YieldButton.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
			YieldButton.IsEnabled = false;
			YieldButton.Opacity = 0.8;
			YieldButton.ToolTip = "本次广播临时避让次数已用完";
		}
		else
		{
			YieldButton.Content = $"⏱\ufe0f 临时避让 ({_yieldRemainingCount})";
			YieldButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"));
			YieldButton.Foreground = Brushes.White;
			YieldButton.IsEnabled = true;
			YieldButton.Opacity = 1.0;
			YieldButton.ToolTip = $"单次避让10秒以操作底层窗口，还剩 {_yieldRemainingCount} 次机会";
		}
	}

	public void ResetYieldState()
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_isYielding)
			{
				EndYield(startCooldown: false);
			}
			_yieldTimer?.Stop();
			_yieldCooldownTimer?.Stop();
			_yieldCooldownSeconds = 0;
			_yieldRemainingCount = 3;
			UpdateYieldButtonState();
		});
	}

	public void ResetYieldQuota()
	{
		ResetYieldState();
	}

	public void ApplyPermissions(bool allowRecord, bool allowYield, bool allowWindowAdjust = false)
	{
		base.Dispatcher.Invoke(delegate
		{
			bool allowStudentYield = _allowStudentYield;
			_allowStudentRecord = allowRecord;
			_allowStudentYield = allowYield;
			_allowStudentWindowAdjust = allowWindowAdjust;
			if (!_allowStudentRecord)
			{
				if (_recordingService.IsRecording)
				{
					_recordingService.StopRecording();
					RecordButton.Content = "⏺ 开始录制";
					RecordButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
					RecordIndicator.Visibility = Visibility.Collapsed;
				}
				RecordButton.Visibility = Visibility.Collapsed;
			}
			else
			{
				RecordButton.Visibility = Visibility.Visible;
			}
			if (!_allowStudentYield)
			{
				if (_isYielding)
				{
					EndYield(startCooldown: false);
				}
				_yieldCooldownTimer?.Stop();
				YieldButton.Visibility = Visibility.Collapsed;
			}
			else
			{
				if (!allowStudentYield)
				{
					ResetYieldQuota();
				}
				else
				{
					UpdateYieldButtonState();
				}
				YieldButton.Visibility = ((!_isWindowMode) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (_isWindowMode && !_isPositionFixed)
			{
				base.ResizeMode = (_allowStudentWindowAdjust ? ResizeMode.CanResize : ResizeMode.NoResize);
			}
		});
	}

	private void BroadcastViewWindow_PreviewKeyDown(object sender, KeyEventArgs e)
	{
	}

	private void ToolbarTriggerZone_MouseEnter(object sender, MouseEventArgs e)
	{
		ShowToolbar();
		_toolbarHideTimer?.Stop();
	}

	private void TopToolbar_MouseEnter(object sender, MouseEventArgs e)
	{
		ShowToolbar();
		_toolbarHideTimer?.Stop();
	}

	private void TopToolbar_MouseLeave(object sender, MouseEventArgs e)
	{
		_toolbarHideTimer?.Stop();
		_toolbarHideTimer?.Start();
	}

	public new void Activate()
	{
		_isActive = true;
		_pendingFrames = 0;
		base.Activate();
	}

	public void Deactivate()
	{
		_isActive = false;
		_pendingFrames = 0;
		StopNativeReceiver();
	}

	public bool StartNativeReceiver(string? multicastAddr, int port, string? bindAddress = null, ScreenBroadcastSDK.SB_NetworkMode networkMode = ScreenBroadcastSDK.SB_NetworkMode.Multicast)
	{
		if (_preferTcpStream)
		{
			SimpleLogger.Info("[StartNativeReceiver] 当前广播已自适应降级为 TCP 单播推流模式，跳过启动 UDP 原生接收流水线");
			return false;
		}
		if (_useNativePipeline)
		{
			return true;
		}
		if (!ScreenBroadcastSDK.IsAvailable())
		{
			SimpleLogger.Warn("StartNativeReceiver: SDK 不可用, BaseDir=" + AppContext.BaseDirectory);
			return false;
		}
		try
		{
			SimpleLogger.Info("[SDK接收] Step1: 调用 EnsureInitialized");
			ScreenBroadcastSDK.EnsureInitialized();
			SimpleLogger.Info("[SDK接收] Step2: EnsureInitialized 完成");
			if (!_sdkLogCallbackSet)
			{
				SimpleLogger.Info("[SDK接收] Step3: 注册日志回调");
				ScreenBroadcastSDK.SB_SetLogCallback(_sdkLogCallback, IntPtr.Zero);
				SimpleLogger.Info("[SDK接收] Step4: SetLogCallback 完成");
				ScreenBroadcastSDK.SB_SetLogLevel(ScreenBroadcastSDK.SB_LogLevel.Debug);
				SimpleLogger.Info("[SDK接收] Step5: SetLogLevel 完成");
				_sdkLogCallbackSet = true;
			}
			ScreenBroadcastSDK.SB_ReceiverConfig config = ScreenBroadcastSDK.SB_ReceiverConfig.CreateDefault();
			config.network_mode = networkMode;
			if (networkMode == ScreenBroadcastSDK.SB_NetworkMode.Multicast)
			{
				config.source_address = ((!string.IsNullOrWhiteSpace(multicastAddr)) ? multicastAddr : "225.42.42.1");
			}
			else
			{
				config.source_address = string.Empty;
			}
			config.listen_port = (ushort)((port > 0) ? ((uint)port) : 19800u);
			config.render_hwnd = IntPtr.Zero;
			if (!string.IsNullOrEmpty(bindAddress))
			{
				config.bind_address = bindAddress;
			}
			SimpleLogger.Info($"[SDK接收] 配置: addr={config.source_address}, port={config.listen_port}, mode={config.network_mode}, bind={config.bind_address}, sdk_dll={Path.Combine(AppContext.BaseDirectory, "ScreenBroadcastSDK.dll")}");
			SimpleLogger.Info("[SDK接收] Step6: 调用 SB_CreateReceiver");
			_receiverHandle = ScreenBroadcastSDK.SB_CreateReceiver(ref config);
			SimpleLogger.Info($"[SDK接收] Step7: SB_CreateReceiver 返回 handle={_receiverHandle}");
			if (_receiverHandle == IntPtr.Zero)
			{
				SimpleLogger.Warn("SB_CreateReceiver 失败");
				return false;
			}
			_frameCallback = OnSdkFrame;
			ScreenBroadcastSDK.SB_SetFrameCallback(_receiverHandle, _frameCallback, IntPtr.Zero);
			SimpleLogger.Info("SDK 帧回调已注册（BGRA→WriteableBitmap）");
			int num = ScreenBroadcastSDK.SB_StartReceive(_receiverHandle);
			if (num != 0)
			{
				SimpleLogger.Warn($"SB_StartReceive 失败 (ret={num})");
				ScreenBroadcastSDK.SB_DestroyReceiver(_receiverHandle);
				_receiverHandle = IntPtr.Zero;
				_frameCallback = null;
				return false;
			}
			_useNativePipeline = true;
			SimpleLogger.Info($"SDK 广播接收启动: {multicastAddr}:{port} (BGRA帧回调→WPF)");
			_lastReportedLostPackets = 0L;
			_lastReportedDecodedFrames = 0L;
			_lastKeyframeRequestTime = DateTime.MinValue;
			_receiverStartTime = DateTime.UtcNow;
			_isTcpFallbackRequested = false;
			_zeroRecvCount = 0;
			_lossyWindowCount = 0;
			_receiverStatsTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(3.0)
			};
			_receiverStatsTimer.Tick += delegate
			{
				if (_receiverHandle == IntPtr.Zero)
				{
					return;
				}
				try
				{
					ScreenBroadcastSDK.SB_ReceiverStats stats = default(ScreenBroadcastSDK.SB_ReceiverStats);
					ScreenBroadcastSDK.SB_GetReceiverStats(_receiverHandle, ref stats);
					long num2 = stats.lost_packets - _lastReportedLostPackets;
					long num3 = stats.decoded_frames - _lastReportedDecodedFrames;
					_lastReportedLostPackets = stats.lost_packets;
					_lastReportedDecodedFrames = stats.decoded_frames;
					TimeSpan timeSpan = DateTime.UtcNow - _receiverStartTime;
					bool flag = stats.decode_fps >= 10.0 || num3 >= 20;
					if (!_isTcpFallbackRequested && _useNativePipeline && timeSpan.TotalSeconds >= 6.0)
					{
						double num4 = ((timeSpan.TotalSeconds > 0.0) ? ((double)stats.decoded_frames / timeSpan.TotalSeconds) : 0.0);
						bool num5 = !flag && (num4 < 1.0 || (stats.decode_fps > 0.0 && stats.decode_fps < 4.0 && num3 <= 5));
						_lossyWindowCount = ((num2 >= 30) ? (_lossyWindowCount + 1) : 0);
						if (num5)
						{
							_zeroRecvCount++;
						}
						else if (_zeroRecvCount > 0)
						{
							_zeroRecvCount--;
						}
						if (_zeroRecvCount >= 3 || _lossyWindowCount >= 3)
						{
							_isTcpFallbackRequested = true;
							_preferTcpStream = true;
							string text = ((_lossyWindowCount >= 3) ? $"组播持续丢包导致画面卡顿 (fps={stats.decode_fps:F1}, frames={stats.decoded_frames}, deltaLost={num2})，自动切换至单播推流" : $"组播持续严重卡顿/无数据 (fps={stats.decode_fps:F1}, frames={stats.decoded_frames}, deltaLost={num2})，自动切换至单播推流");
							SimpleLogger.Warn("[广播自适应] " + text);
							this.OnTcpFallbackRequested?.Invoke(text);
							StopNativeReceiver();
							return;
						}
					}
					if (!flag && num2 >= 10 && num3 <= 5)
					{
						DateTime utcNow = DateTime.UtcNow;
						if ((utcNow - _lastKeyframeRequestTime).TotalMilliseconds >= 6000.0)
						{
							_lastKeyframeRequestTime = utcNow;
							string text2 = $"画面卡顿自愈: 周期新增丢包={num2}, 周期解码={num3}, 累计丢包={stats.lost_packets}";
							SimpleLogger.Warn("[广播自愈] 检测到画面卡顿，向教师端请求强制下发关键帧: " + text2);
							this.OnKeyframeRequested?.Invoke(text2);
						}
					}
					_statsTickCounter++;
					if (_statsTickCounter % 2 == 0 && _useNativePipeline && !_isTcpFallbackRequested)
					{
						string value = "UDP 组播";
						this.OnStatsReported?.Invoke($"\ud83d\udce1 [广播收流] 链路: {value} | 解码FPS: {stats.decode_fps:F1} | 累计解码帧: {stats.decoded_frames} | 累计丢包: {stats.lost_packets}");
					}
				}
				catch
				{
				}
			};
			_receiverStatsTimer.Start();
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("SDK 接收初始化异常: " + ex.Message);
			StopNativeReceiver();
			return false;
		}
	}

	public void StopNativeReceiver()
	{
		_receiverStatsTimer?.Stop();
		_receiverStatsTimer = null;
		_isTcpFallbackRequested = false;
		_zeroRecvCount = 0;
		if (_receiverHandle != IntPtr.Zero)
		{
			try
			{
				ScreenBroadcastSDK.SB_StopReceive(_receiverHandle);
				ScreenBroadcastSDK.SB_DestroyReceiver(_receiverHandle);
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("SB_DestroyReceiver 异常: " + ex.Message);
			}
			_receiverHandle = IntPtr.Zero;
		}
		_useNativePipeline = false;
		_frameCallback = null;
		_writeableBitmap = null;
		BroadcastImage.Source = null;
		BroadcastImage.Visibility = Visibility.Visible;
		HintText.Visibility = Visibility.Visible;
	}

	private void OnSdkFrame(nint data, int width, int height, int stride, ulong timestamp_us, nint user_data)
	{
		if (!_isActive || data == IntPtr.Zero || width <= 0 || height <= 0)
		{
			return;
		}
		if (Interlocked.Increment(ref _pendingFrames) > 1)
		{
			Interlocked.Decrement(ref _pendingFrames);
			return;
		}
		int num = height * stride;
		byte[] array = null;
		bool flag = false;
		try
		{
			array = ArrayPool<byte>.Shared.Rent(num);
			Marshal.Copy(data, array, 0, num);
			flag = DispatchFrame(array, width, height, stride);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[SDKFrame] 帧投递失败: " + ex.Message);
		}
		finally
		{
			if (!flag)
			{
				if (array != null)
				{
					ArrayPool<byte>.Shared.Return(array);
				}
				Interlocked.Decrement(ref _pendingFrames);
			}
		}
	}

	private bool DispatchFrame(byte[] pixels, int width, int height, int stride)
	{
		bool isRecorded = false;
		base.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate
		{
			Interlocked.Decrement(ref _pendingFrames);
			if (!_isActive)
			{
				ArrayPool<byte>.Shared.Return(pixels);
				return;
			}
			try
			{
				if (_writeableBitmap == null || _writeableBitmap.PixelWidth != width || _writeableBitmap.PixelHeight != height)
				{
					_writeableBitmap = new WriteableBitmap(width, height, 96.0, 96.0, PixelFormats.Bgra32, null);
					BroadcastImage.Source = _writeableBitmap;
					BroadcastImage.Visibility = Visibility.Visible;
					HintText.Visibility = Visibility.Collapsed;
					_lastWidth = width;
					_lastHeight = height;
					ResolutionDisplay.Text = $"{width}×{height}";
					AdjustLockedDockHeightIfRatioChanged(width, height);
					SimpleLogger.Info($"[SDKFrame] 首帧: {width}x{height}, stride={stride}");
				}
				_writeableBitmap.Lock();
				_writeableBitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
				_writeableBitmap.Unlock();
				if (_recordingService.IsRecording)
				{
					try
					{
						BitmapSource bitmapSource = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Bgra32, null, pixels, stride);
						bitmapSource.Freeze();
						isRecorded = _recordingService.TryQueueFrame(bitmapSource, pixels, width, height);
						return;
					}
					catch (Exception ex)
					{
						SimpleLogger.Error("录像帧创建失败", ex);
						isRecorded = false;
						return;
					}
				}
			}
			catch (Exception ex2)
			{
				SimpleLogger.Warn("[SDKFrame] 渲染异常: " + ex2.Message);
			}
			finally
			{
				if (!isRecorded)
				{
					ArrayPool<byte>.Shared.Return(pixels);
				}
			}
		});
		return true;
	}

	public void StopRecordingIfActive()
	{
		if (!base.Dispatcher.CheckAccess())
		{
			base.Dispatcher.Invoke(StopRecordingIfActive);
			return;
		}
		if (_recordingService.IsRecording)
		{
			_recordingService.StopRecording();
			RecordButton.Content = "⏺ 开始录制";
			RecordButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
			RecordIndicator.Visibility = Visibility.Collapsed;
		}
		if (_isYielding)
		{
			EndYield(startCooldown: false);
		}
		_yieldCooldownTimer?.Stop();
		ResetYieldQuota();
		DismissAttentionCheck();
		CleanupDecoder();
	}

	public void ShowAttentionCheck(AttentionCheckMessage msg, Action<bool, int> onResult)
	{
		base.Dispatcher.Invoke(delegate
		{
			DismissAttentionCheck();
			_attentionCallback = onResult;
			_attentionTotalSeconds = Math.Max(5, msg.TimeoutSeconds);
			_attentionRemainingSeconds = _attentionTotalSeconds;
			_isAttentionCompleted = false;
			TxtAttentionTitle.Text = (string.IsNullOrWhiteSpace(msg.Title) ? "听课专注度抽查" : msg.Title);
			TxtAttentionPrompt.Text = (string.IsNullOrWhiteSpace(msg.Prompt) ? "教师发起了听课抽查，请立即点击打卡加分！" : msg.Prompt);
			TxtRewardPointsBadge.Text = $" (+{msg.RewardPoints}分)";
			TxtAttentionBtnIcon.Text = "✨";
			TxtAttentionBtnLabel.Text = "立即打卡";
			BtnAttentionCheckIn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
			BtnAttentionCheckIn.IsEnabled = true;
			TxtAttentionCountdown.Text = $"{_attentionRemainingSeconds} 秒";
			AttentionCheckOverlay.Opacity = 1.0;
			AttentionCheckOverlay.Visibility = Visibility.Visible;
			_attentionCheckTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.0)
			};
			_attentionCheckTimer.Tick += delegate
			{
				_attentionRemainingSeconds--;
				if (_attentionRemainingSeconds <= 0)
				{
					_attentionCheckTimer?.Stop();
					_attentionCheckTimer = null;
					HandleAttentionTimeout();
				}
				else
				{
					TxtAttentionCountdown.Text = $"{_attentionRemainingSeconds} 秒";
				}
			};
			_attentionCheckTimer.Start();
		});
	}

	private void BtnAttentionCheckIn_Click(object sender, RoutedEventArgs e)
	{
		if (!_isAttentionCompleted)
		{
			_isAttentionCompleted = true;
			_attentionCheckTimer?.Stop();
			_attentionCheckTimer = null;
			int arg = Math.Max(1, _attentionTotalSeconds - _attentionRemainingSeconds);
			BtnAttentionCheckIn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
			TxtAttentionBtnIcon.Text = "✅";
			TxtAttentionBtnLabel.Text = "打卡成功！已加分";
			BtnAttentionCheckIn.IsEnabled = false;
			Action<bool, int>? attentionCallback = _attentionCallback;
			_attentionCallback = null;
			attentionCallback?.Invoke(arg1: true, arg);
			HideAttentionOverlayLater();
		}
	}

	private void HideAttentionOverlayLater()
	{
		Task.Delay(800).ContinueWith(delegate
		{
			try
			{
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					if (_attentionCheckTimer == null)
					{
						AttentionCheckOverlay.Visibility = Visibility.Collapsed;
					}
				});
			}
			catch
			{
			}
		});
	}

	private void HandleAttentionTimeout()
	{
		if (!_isAttentionCompleted)
		{
			_isAttentionCompleted = true;
			BtnAttentionCheckIn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"));
			TxtAttentionBtnIcon.Text = "❌";
			TxtAttentionBtnLabel.Text = "已超时未打卡";
			TxtRewardPointsBadge.Text = "";
			BtnAttentionCheckIn.IsEnabled = false;
			TxtAttentionCountdown.Text = "0 秒";
			Action<bool, int>? attentionCallback = _attentionCallback;
			_attentionCallback = null;
			attentionCallback?.Invoke(arg1: false, _attentionTotalSeconds);
			HideAttentionOverlayLater();
		}
	}

	public void DismissAttentionCheck()
	{
		base.Dispatcher.Invoke(delegate
		{
			_attentionCheckTimer?.Stop();
			_attentionCheckTimer = null;
			_isAttentionCompleted = true;
			_attentionCallback = null;
			AttentionCheckOverlay.Visibility = Visibility.Collapsed;
		});
	}

	public static void DismissSystemMenus()
	{
		try
		{
			keybd_event(27, 0, 0u, 0);
			keybd_event(27, 0, 2u, 0);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[广播] 触发收起系统菜单失败: " + ex.Message);
		}
	}

	public static void MinimizeAllOtherWindows()
	{
		DismissSystemMenus();
	}

	public static void RestoreAllWindows()
	{
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Shell.Application");
			if (typeFromProgID != null)
			{
				object target = Activator.CreateInstance(typeFromProgID);
				typeFromProgID.InvokeMember("UndoMinimizeALL", BindingFlags.InvokeMethod, null, target, null);
				SimpleLogger.Info("[广播] 已触发恢复所有窗口(UndoMinimizeALL)");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[广播] 触发恢复所有窗口失败: " + ex.Message);
		}
	}

}
