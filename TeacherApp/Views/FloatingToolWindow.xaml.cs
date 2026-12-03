using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shared.Models;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class FloatingToolWindow : Window
{
	private enum DockEdge
	{
		None,
		Left,
		Right
	}

	private struct PhysicalScreenInfo
	{
		public double Left;

		public double Top;

		public double Width;

		public double Height;

		public bool HasLeftNeighbor;

		public bool HasRightNeighbor;
	}

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);

	private const uint SWP_NOMOVE = 2u;

	private const uint SWP_NOSIZE = 1u;

	private const uint SWP_NOACTIVATE = 16u;

	private const uint SWP_NOREDRAW = 8u;

	private readonly MainViewModel? _viewModel;

	private DockEdge _dockEdge;

	private bool _isAutoHidden;

	private bool _isCollapsed;

	private bool _isDragging;

	private double _expandedHeight = 260.0;

	private double _restoreLeft;

	private DispatcherTimer? _topmostTimer;

	private DispatcherTimer? _hideDebounceTimer;

	private const double SnapThreshold = 25.0;

	private const double TabVisibleWidth = 12.0;

	private bool _isInternalSliderUpdate;

	private DispatcherTimer? _focusApplyDebounceTimer;



























	public event Action? RestoreRequested;

	public event Action? InteractionRequested;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	public FloatingToolWindow()
	{
		InitializeComponent();
		_hideDebounceTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250.0)
		};
		_hideDebounceTimer.Tick += delegate
		{
			_hideDebounceTimer.Stop();
			base.Dispatcher.Invoke(PerformAutoHide);
		};
	}

	public FloatingToolWindow(MainViewModel viewModel)
		: this()
	{
		FloatingToolWindow floatingToolWindow = this;
		_viewModel = viewModel;
		base.DataContext = viewModel;
		base.MouseEnter += FloatingToolWindow_MouseEnter;
		base.MouseLeave += FloatingToolWindow_MouseLeave;
		base.LocationChanged += FloatingToolWindow_LocationChanged;
		viewModel.PropertyChanged += delegate(object? _, PropertyChangedEventArgs args)
		{
			if (args.PropertyName == "IsBroadcasting" && !viewModel.IsBroadcasting)
			{
				floatingToolWindow.Dispatcher.Invoke(floatingToolWindow.UpdateModeButtonHighlights);
			}
			else if (args.PropertyName == "IsBroadcastFixedSize")
			{
				floatingToolWindow.Dispatcher.Invoke(floatingToolWindow.UpdateFixedSizeButtonHighlight);
			}
			else if (args.PropertyName == "BroadcastLayoutMode" || args.PropertyName == "IsBroadcastWindowMode" || args.PropertyName == "IsBroadcastWindowFixedPosition" || args.PropertyName == "AllowStudentWindowAdjust")
			{
				floatingToolWindow.Dispatcher.Invoke(floatingToolWindow.UpdateLayoutButtonHighlights);
			}
		};
	}

	public System.Windows.Size MeasureDesiredSize()
	{
		double num = ((double.IsNaN(base.Width) || base.Width <= 0.0) ? 60.0 : base.Width);
		if (base.IsLoaded && base.ActualHeight > 0.0)
		{
			return new System.Windows.Size((base.ActualWidth > 0.0) ? base.ActualWidth : num, base.ActualHeight);
		}
		if (base.Content is UIElement uIElement)
		{
			uIElement.Measure(new System.Windows.Size(num, double.PositiveInfinity));
			return new System.Windows.Size(num, uIElement.DesiredSize.Height);
		}
		return new System.Windows.Size(num, _expandedHeight);
	}

	public void PrepareForShow()
	{
		_hideDebounceTimer?.Stop();
		PerformRestoreFromAutoHide();
	}

	public Rect GetDockRect()
	{
		double x = (_isAutoHidden ? _restoreLeft : base.Left);
		System.Windows.Size size = MeasureDesiredSize();
		Rect result = new Rect(x, base.Top, size.Width, size.Height);
		result.Inflate(-4.0, -4.0);
		return result;
	}

	public void PlayEntranceAnimation()
	{
		try
		{
			base.Topmost = true;
			TransformGroup transformGroup = MainBorder.RenderTransform as TransformGroup;
			if (transformGroup == null)
			{
				transformGroup = new TransformGroup();
				transformGroup.Children.Add(new ScaleTransform(1.0, 1.0));
				transformGroup.Children.Add(new TranslateTransform(0.0, 0.0));
				MainBorder.RenderTransform = transformGroup;
				MainBorder.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
			}
			ScaleTransform obj = (transformGroup.Children[0] as ScaleTransform) ?? new ScaleTransform(1.0, 1.0);
			TranslateTransform obj2 = (transformGroup.Children[1] as TranslateTransform) ?? new TranslateTransform(0.0, 0.0);
			DoubleAnimation animation = new DoubleAnimation(-25.0, 0.0, TimeSpan.FromMilliseconds(260.0))
			{
				EasingFunction = new BackEase
				{
					Amplitude = 0.35,
					EasingMode = EasingMode.EaseOut
				}
			};
			DoubleAnimation animation2 = new DoubleAnimation(0.75, 1.0, TimeSpan.FromMilliseconds(260.0))
			{
				EasingFunction = new BackEase
				{
					Amplitude = 0.35,
					EasingMode = EasingMode.EaseOut
				}
			};
			DoubleAnimation animation3 = new DoubleAnimation(0.3, 1.0, TimeSpan.FromMilliseconds(200.0));
			obj2.BeginAnimation(TranslateTransform.XProperty, animation);
			obj.BeginAnimation(ScaleTransform.ScaleXProperty, animation2);
			obj.BeginAnimation(ScaleTransform.ScaleYProperty, animation2);
			MainBorder.BeginAnimation(UIElement.OpacityProperty, animation3);
		}
		catch
		{
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_topmostTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};
		_topmostTimer.Tick += delegate
		{
			if (base.IsVisible && base.IsLoaded)
			{
				nint handle = new WindowInteropHelper(this).Handle;
				if (handle != IntPtr.Zero)
				{
					SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, 27u);
				}
			}
		};
		_topmostTimer.Start();
	}

	private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.LeftButton == MouseButtonState.Pressed)
		{
			_hideDebounceTimer?.Stop();
			if (_isAutoHidden)
			{
				PerformRestoreFromAutoHide();
			}
			_isDragging = true;
			try
			{
				DragMove();
			}
			finally
			{
				_isDragging = false;
				SnapToEdge();
			}
		}
	}

	private void DockTab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		DragHandle_MouseLeftButtonDown(sender, e);
	}

	private void FloatingToolWindow_LocationChanged(object? sender, EventArgs e)
	{
		if (!_isDragging && !_isAutoHidden)
		{
			SnapToEdge();
		}
	}

	private PhysicalScreenInfo GetCurrentScreenInfo()
	{
		try
		{
			Screen screen = Screen.FromPoint(new System.Drawing.Point((int)(base.Left + base.ActualWidth / 2.0), (int)(base.Top + base.ActualHeight / 2.0)));
			Screen[] allScreens = Screen.AllScreens;
			bool hasLeftNeighbor = false;
			bool hasRightNeighbor = false;
			Screen[] array = allScreens;
			foreach (Screen screen2 in array)
			{
				if (!(screen2.DeviceName == screen.DeviceName) && Math.Max(screen2.Bounds.Top, screen.Bounds.Top) < Math.Min(screen2.Bounds.Bottom, screen.Bounds.Bottom))
				{
					if (Math.Abs(screen2.Bounds.Right - screen.Bounds.Left) <= 30)
					{
						hasLeftNeighbor = true;
					}
					if (Math.Abs(screen2.Bounds.Left - screen.Bounds.Right) <= 30)
					{
						hasRightNeighbor = true;
					}
				}
			}
			return new PhysicalScreenInfo
			{
				Left = screen.Bounds.Left,
				Top = screen.Bounds.Top,
				Width = screen.Bounds.Width,
				Height = screen.Bounds.Height,
				HasLeftNeighbor = hasLeftNeighbor,
				HasRightNeighbor = hasRightNeighbor
			};
		}
		catch
		{
			return new PhysicalScreenInfo
			{
				Left = 0.0,
				Top = 0.0,
				Width = SystemParameters.PrimaryScreenWidth,
				Height = SystemParameters.PrimaryScreenHeight,
				HasLeftNeighbor = false,
				HasRightNeighbor = false
			};
		}
	}

	private (double scaleX, double scaleY) GetDpiScale()
	{
		try
		{
			DpiScale dpi = VisualTreeHelper.GetDpi(this);
			return (scaleX: (dpi.DpiScaleX > 0.0) ? dpi.DpiScaleX : 1.0, scaleY: (dpi.DpiScaleY > 0.0) ? dpi.DpiScaleY : 1.0);
		}
		catch
		{
			return (scaleX: 1.0, scaleY: 1.0);
		}
	}

	private void SnapToEdge()
	{
		if (!_isAutoHidden)
		{
			PhysicalScreenInfo currentScreenInfo = GetCurrentScreenInfo();
			(double scaleX, double scaleY) dpiScale = GetDpiScale();
			double item = dpiScale.scaleX;
			double item2 = dpiScale.scaleY;
			double num = currentScreenInfo.Left / item;
			double num2 = currentScreenInfo.Top / item2;
			double num3 = (currentScreenInfo.Left + currentScreenInfo.Width) / item;
			double num4 = (currentScreenInfo.Top + currentScreenInfo.Height) / item2;
			if (!currentScreenInfo.HasLeftNeighbor && base.Left <= num + 25.0)
			{
				base.Left = num;
				_dockEdge = DockEdge.Left;
				_restoreLeft = num;
			}
			else if (!currentScreenInfo.HasRightNeighbor && base.Left + base.ActualWidth >= num3 - 25.0)
			{
				base.Left = num3 - base.ActualWidth;
				_dockEdge = DockEdge.Right;
				_restoreLeft = base.Left;
			}
			else
			{
				_dockEdge = DockEdge.None;
			}
			if (base.Top < num2)
			{
				base.Top = num2;
			}
			else if (base.Top + base.ActualHeight > num4)
			{
				base.Top = Math.Max(num2, num4 - base.ActualHeight);
			}
		}
	}

	private void FloatingToolWindow_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
	{
		_hideDebounceTimer?.Stop();
		if (_isAutoHidden)
		{
			PerformRestoreFromAutoHide();
		}
	}

	private void FloatingToolWindow_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (_dockEdge != DockEdge.None && !_isCollapsed && !_isDragging)
		{
			_hideDebounceTimer?.Stop();
			_hideDebounceTimer?.Start();
		}
	}

	private void PerformAutoHide()
	{
		if (_dockEdge != DockEdge.None && !_isCollapsed && !_isAutoHidden && !_isDragging)
		{
			PhysicalScreenInfo currentScreenInfo = GetCurrentScreenInfo();
			double item = GetDpiScale().scaleX;
			double num = currentScreenInfo.Left / item;
			double num2 = (currentScreenInfo.Left + currentScreenInfo.Width) / item;
			_isAutoHidden = true;
			if (_dockEdge == DockEdge.Left)
			{
				_restoreLeft = num;
				base.Left = num - (base.ActualWidth - 12.0);
				RightDockTab.Visibility = Visibility.Visible;
				LeftDockTab.Visibility = Visibility.Collapsed;
			}
			else if (_dockEdge == DockEdge.Right)
			{
				_restoreLeft = num2 - base.ActualWidth;
				base.Left = num2 - 12.0;
				LeftDockTab.Visibility = Visibility.Visible;
				RightDockTab.Visibility = Visibility.Collapsed;
			}
		}
	}

	private void PerformRestoreFromAutoHide()
	{
		if (_isAutoHidden)
		{
			_isAutoHidden = false;
			base.Left = _restoreLeft;
			LeftDockTab.Visibility = Visibility.Collapsed;
			RightDockTab.Visibility = Visibility.Collapsed;
			base.Opacity = 1.0;
		}
	}

	private void CollapseToggle_Click(object sender, RoutedEventArgs e)
	{
		if (!(FindName("ButtonPanel") is StackPanel stackPanel))
		{
			return;
		}
		if (_isCollapsed)
		{
			stackPanel.Visibility = Visibility.Visible;
			base.Height = _expandedHeight;
			CollapseToggleBtn.ToolTip = "收起";
			if (CollapseToggleBtn.Template.FindName("arrow", CollapseToggleBtn) is TextBlock textBlock)
			{
				textBlock.Text = "▲";
			}
		}
		else
		{
			_expandedHeight = base.ActualHeight;
			stackPanel.Visibility = Visibility.Collapsed;
			base.Height = 30.0;
			CollapseToggleBtn.ToolTip = "展开";
			if (CollapseToggleBtn.Template.FindName("arrow", CollapseToggleBtn) is TextBlock textBlock2)
			{
				textBlock2.Text = "▼";
			}
		}
		_isCollapsed = !_isCollapsed;
	}

	private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (MainBorder != null)
		{
			MainBorder.Opacity = e.NewValue;
		}
	}

	private async void QuickBroadcast_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			if (_viewModel.IsBroadcasting)
			{
				await _viewModel.StopBroadcastCommand.ExecuteAsync(null);
				this.RestoreRequested?.Invoke();
			}
			else
			{
				await _viewModel.StartBroadcastCommand.ExecuteAsync(null);
			}
		}
	}

	private async void QuickWindowMode_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			await _viewModel.ToggleBroadcastWindowModeCommand.ExecuteAsync(null);
			UpdateModeButtonHighlights();
			UpdateLayoutButtonHighlights();
			UpdateFixedSizeButtonHighlight();
		}
	}

	private async void QuickModeDefault_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			await _viewModel.SetBroadcastDisplayModeAsync(BroadcastDisplayMode.Default);
			UpdateModeButtonHighlights();
		}
	}

	private async void QuickModeMouseFocus_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			BroadcastDisplayMode mode = ((_viewModel.CurrentBroadcastDisplayMode != BroadcastDisplayMode.MouseFocus) ? BroadcastDisplayMode.MouseFocus : BroadcastDisplayMode.Default);
			await _viewModel.SetBroadcastDisplayModeAsync(mode);
			UpdateModeButtonHighlights();
		}
	}

	private async void QuickToggleFixedSize_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			await _viewModel.ToggleBroadcastFixedSizeAsync();
			UpdateFixedSizeButtonHighlight();
		}
	}

	private void UpdateModeButtonHighlights()
	{
		if (_viewModel != null)
		{
			bool flag = !_viewModel.IsWindowCaptureBroadcast && !_viewModel.IsRegionBroadcast;
			ChkMouseFocus.IsEnabled = flag;
			if (!flag)
			{
				ChkMouseFocus.IsChecked = false;
				ChkMouseFocus.ToolTip = "当前采集模式不支持鼠标焦点跟随模式";
			}
			else
			{
				ChkMouseFocus.IsChecked = _viewModel.CurrentBroadcastDisplayMode == BroadcastDisplayMode.MouseFocus;
				ChkMouseFocus.ToolTip = "鼠标移动至边缘时，学生端画面自动平移跟随教师鼠标焦点";
			}
		}
	}

	private void UpdateFixedSizeButtonHighlight()
	{
		if (_viewModel != null)
		{
			SetBorderBackground(BtnFloatFixedSize, _viewModel.IsBroadcastFixedSize);
		}
	}

	private static void SetBorderBackground(System.Windows.Controls.Button btn, bool active)
	{
		if (btn.Template.FindName("bg", btn) is Border border)
		{
			border.Background = new SolidColorBrush(active ? ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#059669")) : ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#253350")));
		}
	}

	private async void QuickResumeWindowBroadcast_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			await _viewModel.ResumeWindowBroadcastCommand.ExecuteAsync(null);
		}
	}

	private void QuickBroadcastPermissions_Click(object sender, RoutedEventArgs e)
	{
		if (!PermissionsPopup.IsOpen)
		{
			PermissionsPopup.Placement = ((_dockEdge == DockEdge.Right) ? PlacementMode.Left : PlacementMode.Right);
			if (_viewModel != null)
			{
				UpdateModeButtonHighlights();
				ChkAllowRecord.IsChecked = _viewModel.AllowStudentBroadcastRecord;
				ChkAllowYield.IsChecked = _viewModel.AllowStudentBroadcastYield;
				ChkAllowWindowAdjust.IsChecked = _viewModel.AllowStudentWindowAdjust;
				UpdateLayoutButtonHighlights();
				UpdateFocusSnapButtonsHighlight(_viewModel.BroadcastFocusPercent);
			}
		}
		PermissionsPopup.IsOpen = !PermissionsPopup.IsOpen;
	}

	private async void LayoutButton_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null && sender is System.Windows.Controls.Button { Tag: var tag })
		{
			string text = tag?.ToString();
			BroadcastWindowLayoutMode broadcastWindowLayoutMode = ((text == "LeftLarge") ? BroadcastWindowLayoutMode.LeftLarge : ((!(text == "CenterLarge")) ? BroadcastWindowLayoutMode.LeftLarge : BroadcastWindowLayoutMode.CenterLarge));
			BroadcastWindowLayoutMode broadcastWindowLayoutMode2 = broadcastWindowLayoutMode;
			if (!_viewModel.IsBroadcastWindowMode || _viewModel.BroadcastLayoutMode != broadcastWindowLayoutMode2)
			{
				await _viewModel.SetBroadcastWindowLayoutAsync(broadcastWindowLayoutMode2, true);
			}
			else
			{
				await _viewModel.SetBroadcastWindowLayoutAsync(BroadcastWindowLayoutMode.FreeWindow, false);
			}
			UpdateLayoutButtonHighlights();
			UpdateModeButtonHighlights();
			UpdateFixedSizeButtonHighlight();
		}
	}

	private void UpdateLayoutButtonHighlights()
	{
		if (_viewModel != null)
		{
			bool isBroadcastWindowMode = _viewModel.IsBroadcastWindowMode;
			BroadcastWindowLayoutMode broadcastLayoutMode = _viewModel.BroadcastLayoutMode;
			SetLayoutButtonState(BtnLayoutLeftLarge, isBroadcastWindowMode && broadcastLayoutMode == BroadcastWindowLayoutMode.LeftLarge);
			SetLayoutButtonState(BtnLayoutCenterLarge, isBroadcastWindowMode && broadcastLayoutMode == BroadcastWindowLayoutMode.CenterLarge);
			bool flag = isBroadcastWindowMode && broadcastLayoutMode == BroadcastWindowLayoutMode.CustomRect;
			SetLayoutButtonState(BtnLayoutCustomRect, flag);
			if (flag && _viewModel.CustomBroadcastWindowRect.HasValue)
			{
				Rect value = _viewModel.CustomBroadcastWindowRect.Value;
				TxtCustomRectLabel.Text = $"\ud83d\udcd0 自定义: {(int)value.Width}×{(int)value.Height}";
			}
			else
			{
				TxtCustomRectLabel.Text = "\ud83d\udcd0 圈定学生窗口范围...";
			}
			bool flag2 = isBroadcastWindowMode && _viewModel.IsBroadcastWindowFixedPosition;
			ChkFixedPosition.IsChecked = flag2;
			if (flag2)
			{
				ChkAllowWindowAdjust.IsChecked = false;
				ChkAllowWindowAdjust.IsEnabled = false;
				ChkAllowWindowAdjust.ToolTip = "当前已勾选【锁死窗口位置】，学生端窗口已被强制固定。若需允许学生自主调窗，请先取消锁死位置。";
			}
			else
			{
				ChkAllowWindowAdjust.IsEnabled = isBroadcastWindowMode;
				ChkAllowWindowAdjust.IsChecked = _viewModel.AllowStudentWindowAdjust;
				ChkAllowWindowAdjust.ToolTip = "勾选后学生端可以自行拖拽调整广播窗口大小；默认禁止";
			}
		}
	}

	private async void CustomSelectRect_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel == null)
		{
			return;
		}
		PermissionsPopup.IsOpen = false;
		bool wasVisible = base.IsVisible;
		Hide();
		await Task.Delay(150);
		try
		{
			RegionSelectOverlay regionSelectOverlay = new RegionSelectOverlay("请拖动圈定学生端广播窗口范围", "圈定的大小与位置即为学生端显示窗口；按 ESC 取消");
			if (regionSelectOverlay.ShowDialog() == true && regionSelectOverlay.SelectedRegion.HasValue)
			{
				Rect value = regionSelectOverlay.SelectedRegion.Value;
				if (value.Width >= 100.0 && value.Height >= 100.0)
				{
					await _viewModel.SetBroadcastWindowCustomRectAsync(value, isFixedPosition: true);
					UpdateLayoutButtonHighlights();
					UpdateModeButtonHighlights();
				}
			}
		}
		finally
		{
			if (wasVisible)
			{
				Show();
			}
		}
	}

	private async void ChkFixedPosition_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			bool valueOrDefault = ChkFixedPosition.IsChecked == true;
			if (valueOrDefault)
			{
				ChkAllowWindowAdjust.IsChecked = false;
			}
			await _viewModel.SetBroadcastWindowFixedPositionAsync(valueOrDefault);
			UpdateLayoutButtonHighlights();
		}
	}

	private static void SetLayoutButtonState(System.Windows.Controls.Button btn, bool isSelected)
	{
		if (btn != null)
		{
			btn.Background = new SolidColorBrush(isSelected ? ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#059669")) : ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#334155")));
			btn.BorderBrush = new SolidColorBrush(isSelected ? ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#34D399")) : Colors.Transparent);
			btn.BorderThickness = (isSelected ? new Thickness(1.5) : new Thickness(0.0));
		}
	}

	private async void ChkMouseFocus_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			bool valueOrDefault = ChkMouseFocus.IsChecked == true;
			BroadcastDisplayMode mode = (valueOrDefault ? BroadcastDisplayMode.MouseFocus : BroadcastDisplayMode.Default);
			if (valueOrDefault)
			{
				UpdateFocusSnapButtonsHighlight(_viewModel.BroadcastFocusPercent);
			}
			await _viewModel.SetBroadcastDisplayModeAsync(mode);
		}
	}

	private void SliderFocusPercent_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_isInternalSliderUpdate)
		{
			return;
		}
		double num = e.NewValue;
		double num2 = num;
		int[] array = new int[3] { 35, 50, 70 };
		foreach (int num3 in array)
		{
			if (Math.Abs(num - (double)num3) <= 1.8)
			{
				num2 = num3;
				break;
			}
		}
		if (Math.Abs(num2 - num) > 0.01)
		{
			_isInternalSliderUpdate = true;
			SliderFocusPercent.Value = num2;
			_isInternalSliderUpdate = false;
			num = num2;
		}
		int num4 = (int)Math.Round(num);
		if (_viewModel != null)
		{
			_viewModel.BroadcastFocusPercent = num4;
		}
		UpdateFocusSnapButtonsHighlight(num4);
		TriggerFocusAreaDebouncedApply();
	}

	private async void SliderFocusPercent_PreviewMouseUp(object sender, MouseButtonEventArgs e)
	{
		if (_focusApplyDebounceTimer != null && _focusApplyDebounceTimer.IsEnabled)
		{
			_focusApplyDebounceTimer.Stop();
		}
		if (_viewModel != null)
		{
			await _viewModel.ApplyBroadcastFocusAreaLiveAsync();
		}
	}

	private async void BtnSnapPercent_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button button && _viewModel != null && int.TryParse(button.Tag?.ToString(), out var result))
		{
			_isInternalSliderUpdate = true;
			SliderFocusPercent.Value = result;
			_isInternalSliderUpdate = false;
			_viewModel.BroadcastFocusPercent = result;
			UpdateFocusSnapButtonsHighlight(result);
			await _viewModel.ApplyBroadcastFocusAreaLiveAsync();
		}
	}

	private void TriggerFocusAreaDebouncedApply()
	{
		if (_viewModel != null && _viewModel.IsBroadcasting && _viewModel.CurrentBroadcastDisplayMode == BroadcastDisplayMode.MouseFocus)
		{
			if (_focusApplyDebounceTimer == null)
			{
				_focusApplyDebounceTimer = new DispatcherTimer
				{
					Interval = TimeSpan.FromMilliseconds(300.0)
				};
			}
			_focusApplyDebounceTimer.Stop();
			_focusApplyDebounceTimer.Tick -= OnFocusApplyDebounceTick;
			_focusApplyDebounceTimer.Tick += OnFocusApplyDebounceTick;
			_focusApplyDebounceTimer.Start();
		}
	}

	private async void OnFocusApplyDebounceTick(object? sender, EventArgs e)
	{
		if (_focusApplyDebounceTimer != null)
		{
			_focusApplyDebounceTimer.Tick -= OnFocusApplyDebounceTick;
			_focusApplyDebounceTimer.Stop();
		}
		if (_viewModel != null)
		{
			await _viewModel.ApplyBroadcastFocusAreaLiveAsync();
		}
	}

	private void UpdateFocusSnapButtonsHighlight(int pct)
	{
		SetSnapBtnState(BtnSnap35, pct == 35);
		SetSnapBtnState(BtnSnap50, pct == 50);
		SetSnapBtnState(BtnSnap70, pct == 70);
	}

	private static void SetSnapBtnState(System.Windows.Controls.Button? btn, bool active)
	{
		if (btn != null)
		{
			btn.Background = new SolidColorBrush(active ? ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2563EB")) : ((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#334155")));
			btn.Foreground = (active ? System.Windows.Media.Brushes.White : new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E2E8F0")));
			btn.FontWeight = (active ? FontWeights.Bold : FontWeights.Normal);
		}
	}

	private async void PermissionCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null)
		{
			bool allowRecord = ChkAllowRecord.IsChecked ?? true;
			bool allowYield = ChkAllowYield.IsChecked ?? true;
			bool valueOrDefault = ChkAllowWindowAdjust.IsChecked == true;
			if (valueOrDefault)
			{
				ChkFixedPosition.IsChecked = false;
			}
			await _viewModel.UpdateStudentBroadcastPermissionsAsync(allowRecord, allowYield, valueOrDefault);
			UpdateLayoutButtonHighlights();
			UpdateModeButtonHighlights();
		}
	}

	private void QuickScreenPen_Click(object sender, RoutedEventArgs e)
	{
		ScreenPenWindow.Launch(_viewModel);
	}

	private void QuickInteraction_Click(object sender, RoutedEventArgs e)
	{
		this.InteractionRequested?.Invoke();
	}

	private void QuickRestore_Click(object sender, RoutedEventArgs e)
	{
		this.RestoreRequested?.Invoke();
	}

	private void QuickSwitchWindow_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel != null && _viewModel.IsBroadcasting)
		{
			_viewModel.RefreshBroadcastWindowsCommand.Execute(null);
			ContextMenu contextMenu = new ContextMenu
			{
				FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei")
			};
			BroadcastWindowMenuBuilder.PopulateWindowSelectionItems(_viewModel, contextMenu.Items, delegate(WindowItem? w)
			{
				_viewModel.ChangeBroadcastWindowCommand.Execute(w);
			});
			contextMenu.PlacementTarget = (System.Windows.Controls.Button)sender;
			contextMenu.Placement = PlacementMode.Right;
			contextMenu.IsOpen = true;
		}
	}

}
