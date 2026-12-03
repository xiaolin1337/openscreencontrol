using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class BroadcastOverlayWindow : Window
{
	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	public enum OverlayMode
	{
		Window,
		Region,
		MouseFocus
	}

	private const int GWL_EXSTYLE = -20;

	private const int WS_EX_TRANSPARENT = 32;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WS_EX_NOACTIVATE = 134217728;

	private const int SM_CXSCREEN = 0;

	private const int SM_CYSCREEN = 1;

	private const int SM_XVIRTUALSCREEN = 76;

	private const int SM_YVIRTUALSCREEN = 77;

	private const int SM_CXVIRTUALSCREEN = 78;

	private const int SM_CYVIRTUALSCREEN = 79;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint SWP_NOACTIVATE = 16u;

	private const uint WDA_EXCLUDEFROMCAPTURE = 17u;

	private readonly OverlayMode _mode;

	private readonly nint _targetHwnd;

	private readonly System.Drawing.Rectangle _regionRect;

	private readonly MainViewModel? _viewModel;

	private readonly DispatcherTimer? _timer;

	private nint _hwnd = IntPtr.Zero;

	private double _lastLeft = double.NaN;

	private double _lastTop = double.NaN;

	private double _lastWidth = double.NaN;

	private double _lastHeight = double.NaN;

	private int _currentLeft = -1;

	private int _currentTop = -1;

	private bool _isInitialized;

	private int _centerX = -1;

	private int _centerY = -1;

	private long _lastStepTicks;

	private int _appliedLeft;

	private int _appliedTop;

	private int _appliedW = -1;

	private int _appliedH;

	private bool _hitLeft;

	private bool _hitTop;

	private bool _hitRight;

	private bool _hitBottom;

	private bool _lastVisualLockedState;

	private bool _isLockedVisualInitialized;

	private const double BorderOffsetDip = 3.0;
















	public OverlayMode CurrentMode => _mode;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out RECT rect);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT lpPoint);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

	public BroadcastOverlayWindow(nint targetHwnd)
	{
		InitializeComponent();
		_mode = OverlayMode.Window;
		_targetHwnd = targetHwnd;
		SolidBorder.Visibility = Visibility.Collapsed;
		DashBorderBack.Visibility = Visibility.Visible;
		DashBorder.Visibility = Visibility.Visible;
		FocusBadge.Visibility = Visibility.Collapsed;
		FocusTopEdge.Visibility = Visibility.Collapsed;
		FocusBottomEdge.Visibility = Visibility.Collapsed;
		FocusLeftEdge.Visibility = Visibility.Collapsed;
		FocusRightEdge.Visibility = Visibility.Collapsed;
		base.Loaded += BroadcastOverlayWindow_Loaded;
		_timer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(50.0)
		};
		_timer.Tick += Timer_Tick;
		_timer.Start();
		UpdateWindowPosition();
	}

	public BroadcastOverlayWindow(System.Drawing.Rectangle regionRect)
	{
		InitializeComponent();
		_mode = OverlayMode.Region;
		_regionRect = regionRect;
		SolidBorder.Visibility = Visibility.Collapsed;
		DashBorderBack.Visibility = Visibility.Visible;
		DashBorder.Visibility = Visibility.Visible;
		FocusBadge.Visibility = Visibility.Collapsed;
		FocusTopEdge.Visibility = Visibility.Collapsed;
		FocusBottomEdge.Visibility = Visibility.Collapsed;
		FocusLeftEdge.Visibility = Visibility.Collapsed;
		FocusRightEdge.Visibility = Visibility.Collapsed;
		base.Loaded += BroadcastOverlayWindow_Loaded;
		UpdateRegionPosition();
	}

	public BroadcastOverlayWindow(MainViewModel viewModel)
	{
		InitializeComponent();
		_mode = OverlayMode.MouseFocus;
		_viewModel = viewModel;
		SolidBorder.Visibility = Visibility.Collapsed;
		DashBorderBack.Visibility = Visibility.Collapsed;
		DashBorder.Visibility = Visibility.Collapsed;
		FocusBadge.Visibility = Visibility.Collapsed;
		FocusTopEdge.Visibility = Visibility.Visible;
		FocusBottomEdge.Visibility = Visibility.Visible;
		FocusLeftEdge.Visibility = Visibility.Visible;
		FocusRightEdge.Visibility = Visibility.Visible;
		base.Loaded += BroadcastOverlayWindow_Loaded;
		_timer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(20.0)
		};
		_timer.Tick += Timer_Tick;
		_timer.Start();
		UpdateMouseFocusPosition();
	}

	private void BroadcastOverlayWindow_Loaded(object sender, RoutedEventArgs e)
	{
		if (_mode == OverlayMode.Window)
		{
			UpdateWindowPosition();
		}
		else if (_mode == OverlayMode.Region)
		{
			UpdateRegionPosition();
		}
		else if (_mode == OverlayMode.MouseFocus)
		{
			UpdateMouseFocusPosition();
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		try
		{
			WindowInteropHelper windowInteropHelper = new WindowInteropHelper(this);
			_hwnd = windowInteropHelper.Handle;
			int windowLong = GetWindowLong(_hwnd, -20);
			SetWindowLong(_hwnd, -20, windowLong | 0x20 | 0x80 | 0x8000000);
			if (!SetWindowDisplayAffinity(_hwnd, 17u))
			{
				int lastWin32Error = Marshal.GetLastWin32Error();
				SimpleLogger.Warn($"SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) 失败 (ErrorCode={lastWin32Error})，在低版本系统或特殊环境下属于正常回退");
			}
			if (_mode == OverlayMode.Region)
			{
				UpdateRegionPosition();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("设置 Overlay 窗口样式异常: " + ex.Message);
		}
	}

	private void Timer_Tick(object? sender, EventArgs e)
	{
		if (_mode == OverlayMode.Window)
		{
			UpdateWindowPosition();
		}
		else if (_mode == OverlayMode.MouseFocus)
		{
			UpdateMouseFocusPosition();
		}
	}

	private void UpdateWindowPosition()
	{
		if (_targetHwnd == IntPtr.Zero || !IsWindow(_targetHwnd))
		{
			Hide();
			return;
		}
		if (IsIconic(_targetHwnd))
		{
			Hide();
			return;
		}
		if (!GetWindowRect(_targetHwnd, out var rect))
		{
			Hide();
			return;
		}
		int num = rect.Right - rect.Left;
		int num2 = rect.Bottom - rect.Top;
		if (num <= 0 || num2 <= 0)
		{
			Hide();
			return;
		}
		double num3 = 1.0;
		double num4 = 1.0;
		try
		{
			DpiScale dpi = VisualTreeHelper.GetDpi(this);
			num3 = dpi.DpiScaleX;
			num4 = dpi.DpiScaleY;
		}
		catch
		{
		}
		double num5 = (double)rect.Left / num3 - 3.0;
		double num6 = (double)rect.Top / num4 - 3.0;
		double num7 = (double)num / num3 + 6.0;
		double num8 = (double)num2 / num4 + 6.0;
		if (double.IsNaN(_lastLeft) || double.IsNaN(_lastTop) || double.IsNaN(_lastWidth) || double.IsNaN(_lastHeight) || Math.Abs(num5 - _lastLeft) > 0.5 || Math.Abs(num6 - _lastTop) > 0.5 || Math.Abs(num7 - _lastWidth) > 0.5 || Math.Abs(num8 - _lastHeight) > 0.5)
		{
			_lastLeft = num5;
			_lastTop = num6;
			_lastWidth = num7;
			_lastHeight = num8;
			base.Left = num5;
			base.Top = num6;
			base.Width = num7;
			base.Height = num8;
		}
		if (base.Visibility != Visibility.Visible)
		{
			Show();
		}
	}

	private void UpdateRegionPosition()
	{
		try
		{
			double num = 1.0;
			double num2 = 1.0;
			try
			{
				DpiScale dpi = VisualTreeHelper.GetDpi(this);
				num = dpi.DpiScaleX;
				num2 = dpi.DpiScaleY;
			}
			catch
			{
			}
			double left = (double)_regionRect.X / num - 3.0;
			double top = (double)_regionRect.Y / num2 - 3.0;
			double width = (double)_regionRect.Width / num + 6.0;
			double height = (double)_regionRect.Height / num2 + 6.0;
			base.Left = left;
			base.Top = top;
			base.Width = width;
			base.Height = height;
			if (_hwnd != IntPtr.Zero)
			{
				int x = (int)Math.Round((double)_regionRect.X - 3.0 * num);
				int y = (int)Math.Round((double)_regionRect.Y - 3.0 * num2);
				int cx = (int)Math.Round((double)_regionRect.Width + 6.0 * num);
				int cy = (int)Math.Round((double)_regionRect.Height + 6.0 * num2);
				SetWindowPos(_hwnd, HWND_TOPMOST, x, y, cx, cy, 16u);
			}
			if (base.Visibility != Visibility.Visible)
			{
				Show();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("更新区域广播指示框位置异常: " + ex.Message);
		}
	}

	private void UpdateMouseFocusPosition()
	{
		try
		{
			if (_viewModel == null || !_viewModel.IsBroadcasting || _viewModel.CurrentBroadcastDisplayMode != BroadcastDisplayMode.MouseFocus || !_viewModel.ShowMouseFocusOverlay)
			{
				Hide();
				_isInitialized = false;
				_hitLeft = false;
				_hitTop = false;
				_hitRight = false;
				_hitBottom = false;
				_centerX = -1;
				_centerY = -1;
				_lastStepTicks = 0L;
				_appliedW = -1;
				_isLockedVisualInitialized = false;
			}
			else
			{
				if (!GetCursorPos(out var lpPoint))
				{
					return;
				}
				int num = GetSystemMetrics(76);
				int num2 = GetSystemMetrics(77);
				int num3 = GetSystemMetrics(78);
				int num4 = GetSystemMetrics(79);
				if (num3 <= 0 || num4 <= 0)
				{
					num = 0;
					num2 = 0;
					num3 = GetSystemMetrics(0);
					num4 = GetSystemMetrics(1);
					if (num3 <= 0)
					{
						num3 = 1920;
					}
					if (num4 <= 0)
					{
						num4 = 1080;
					}
				}
				int num5 = ((_viewModel.BroadcastFocusWidth > 0) ? _viewModel.BroadcastFocusWidth : 800);
				int num6 = ((_viewModel.BroadcastFocusHeight > 0) ? _viewModel.BroadcastFocusHeight : 600);
				num5 = (num5 + 1) & -2;
				num6 = (num6 + 1) & -2;
				if (num5 > num3)
				{
					num5 = num3 & -2;
				}
				if (num6 > num4)
				{
					num6 = num4 & -2;
				}
				int num7 = Math.Max(0, _viewModel.BroadcastFocusEdgeThreshold);
				int num8 = Math.Clamp(_viewModel.BroadcastFrameRate, 1, 60);
				double num9 = 1000.0 / (double)num8;
				long timestamp = Stopwatch.GetTimestamp();
				int num10 = 1;
				if (_centerX >= 0 && _lastStepTicks != 0L)
				{
					num10 = Math.Clamp((int)((double)(timestamp - _lastStepTicks) * 1000.0 / (double)Stopwatch.Frequency / num9), 0, 10);
				}
				if (num10 > 0)
				{
					_lastStepTicks = timestamp;
				}
				for (int i = 0; i < num10; i++)
				{
					if (_centerX >= 0 && _viewModel.IsMouseFocusLocked)
					{
						continue;
					}
					if (_centerX < 0 || num7 <= 0)
					{
						_centerX = lpPoint.X;
						_centerY = lpPoint.Y;
						continue;
					}
					int num11 = _centerX - num5 / 2;
					int num12 = _centerY - num6 / 2;
					int num13 = num11 + num5;
					int num14 = num12 + num6;
					float num15 = 0f;
					float num16 = 0f;
					float num17 = (float)(lpPoint.X - num11) / (float)num7;
					float num18 = (float)(num13 - lpPoint.X) / (float)num7;
					float num19 = (float)(lpPoint.Y - num12) / (float)num7;
					float num20 = (float)(num14 - lpPoint.Y) / (float)num7;
					if (num17 < 1f)
					{
						num15 -= 1f - num17;
					}
					if (num18 < 1f)
					{
						num15 += 1f - num18;
					}
					if (num19 < 1f)
					{
						num16 -= 1f - num19;
					}
					if (num20 < 1f)
					{
						num16 += 1f - num20;
					}
					num15 = Math.Clamp(num15, -1f, 1f);
					num16 = Math.Clamp(num16, -1f, 1f);
					_centerX += (int)(num15 * 80f);
					_centerY += (int)(num16 * 80f);
				}
				int num21 = _centerX - num5 / 2;
				int num22 = _centerY - num6 / 2;
				if (num21 + num5 > num + num3)
				{
					num21 = num + num3 - num5;
				}
				if (num22 + num6 > num2 + num4)
				{
					num22 = num2 + num4 - num6;
				}
				if (num21 < num)
				{
					num21 = num;
				}
				if (num22 < num2)
				{
					num22 = num2;
				}
				_currentLeft = num21;
				_currentTop = num22;
				_isInitialized = true;
				if (_hwnd == IntPtr.Zero)
				{
					_hwnd = new WindowInteropHelper(this).EnsureHandle();
				}
				double num23 = 1.0;
				double num24 = 1.0;
				PresentationSource presentationSource = PresentationSource.FromVisual(this);
				if (presentationSource?.CompositionTarget != null)
				{
					num23 = presentationSource.CompositionTarget.TransformToDevice.M11;
					num24 = presentationSource.CompositionTarget.TransformToDevice.M22;
				}
				if (num23 <= 0.0)
				{
					num23 = 1.0;
				}
				if (num24 <= 0.0)
				{
					num24 = 1.0;
				}
				int num25 = Math.Max(3, (int)Math.Ceiling(4.0 * num23));
				int num26 = Math.Max(3, (int)Math.Ceiling(4.0 * num24));
				int num27 = num25;
				int num28 = num26;
				int num29 = num25 + 4;
				int num30 = num26 + 4;
				if (_hitLeft)
				{
					_hitLeft = num21 - num29 < num;
				}
				else
				{
					_hitLeft = num21 - num27 <= num;
				}
				if (_hitTop)
				{
					_hitTop = num22 - num30 < num2;
				}
				else
				{
					_hitTop = num22 - num28 <= num2;
				}
				if (_hitRight)
				{
					_hitRight = num21 + num5 + num29 > num + num3;
				}
				else
				{
					_hitRight = num21 + num5 + num27 >= num + num3;
				}
				if (_hitBottom)
				{
					_hitBottom = num22 + num6 + num30 > num2 + num4;
				}
				else
				{
					_hitBottom = num22 + num6 + num28 >= num2 + num4;
				}
				FocusLeftEdge.Visibility = (_hitLeft ? Visibility.Collapsed : Visibility.Visible);
				FocusTopEdge.Visibility = (_hitTop ? Visibility.Collapsed : Visibility.Visible);
				FocusRightEdge.Visibility = (_hitRight ? Visibility.Collapsed : Visibility.Visible);
				FocusBottomEdge.Visibility = (_hitBottom ? Visibility.Collapsed : Visibility.Visible);
				bool isMouseFocusLocked = _viewModel.IsMouseFocusLocked;
				if (isMouseFocusLocked != _lastVisualLockedState || !_isLockedVisualInitialized)
				{
					_lastVisualLockedState = isMouseFocusLocked;
					_isLockedVisualInitialized = true;
					SolidColorBrush solidColorBrush = new SolidColorBrush(isMouseFocusLocked ? ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFF59E0B")) : ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF0EA5E9")));
					solidColorBrush.Freeze();
					FocusTopLine.Stroke = solidColorBrush;
					FocusBottomLine.Stroke = solidColorBrush;
					FocusLeftLine.Stroke = solidColorBrush;
					FocusRightLine.Stroke = solidColorBrush;
				}
				if (_hitLeft && _hitTop && _hitRight && _hitBottom)
				{
					if (base.Visibility != Visibility.Hidden && base.Visibility != Visibility.Collapsed)
					{
						Hide();
					}
					return;
				}
				int num31 = num21 - num25;
				int num32 = num22 - num26;
				int num33 = num5 + num25 * 2;
				int num34 = num6 + num26 * 2;
				if (num31 != _appliedLeft || num32 != _appliedTop || num33 != _appliedW || num34 != _appliedH)
				{
					_appliedLeft = num31;
					_appliedTop = num32;
					_appliedW = num33;
					_appliedH = num34;
					SetWindowPos(_hwnd, HWND_TOPMOST, num31, num32, num33, num34, 16u);
				}
				if (base.Visibility != Visibility.Visible)
				{
					Show();
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("更新鼠标焦点跟随框异常: " + ex.Message);
		}
	}

	public void CloseOverlay()
	{
		try
		{
			if (_timer != null)
			{
				_timer.Stop();
				_timer.Tick -= Timer_Tick;
			}
			Close();
		}
		catch
		{
		}
	}

}
