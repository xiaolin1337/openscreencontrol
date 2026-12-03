using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using StudentAgent.Services;
using StudentAgent.ViewModels;

namespace StudentAgent.Views;

public partial class DebugMonitorWindow : Window
{
	private readonly MainViewModel _vm;

	private readonly DispatcherTimer _timer;
























	public DebugMonitorWindow(MainViewModel vm)
	{
		InitializeComponent();
		_vm = vm;
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_timer.Tick += Timer_Tick;
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_timer.Start();
		UpdateMetrics();
	}

	private void Timer_Tick(object? sender, EventArgs e)
	{
		UpdateMetrics();
	}

	private void UpdateMetrics()
	{
		try
		{
			int idleSeconds = HeartbeatService.GetIdleSeconds();
			IdleTimeText.Text = $"{idleSeconds} 秒";
			InputActivityMonitor inputActivityMonitor = _vm.Heartbeat?.ActivityMonitor;
			if (inputActivityMonitor != null)
			{
				MouseClick5MinText.Text = inputActivityMonitor.GetMouseClickCount().ToString();
				KeyPress5MinText.Text = inputActivityMonitor.GetKeyPressCount().ToString();
				MouseClick20SecText.Text = inputActivityMonitor.GetMouseClickCountWithin(20).ToString();
				MouseClick5SecText.Text = inputActivityMonitor.GetMouseClickCountWithin(5).ToString();
				PeakClicksPerSecText.Text = inputActivityMonitor.GetPeakClicksPerSecond().ToString();
				WindowSwitchText.Text = _vm.Heartbeat?.WindowSwitchCount.ToString() ?? "0";
				ActiveKeyCountText.Text = inputActivityMonitor.GetActiveKeyCount().ToString();
				TotalKeyPressText.Text = inputActivityMonitor.GetTotalKeyPresses().ToString();
				MouseCoverageText.Text = $"{inputActivityMonitor.GetMouseCoveragePercent()}%";
				double eventIntervalStdDev = inputActivityMonitor.GetEventIntervalStdDev();
				EventIntervalStdDevText.Text = ((eventIntervalStdDev >= 0.0) ? $"{eventIntervalStdDev:F1} ms" : "数据不足");
				double clickPositionStdDev = inputActivityMonitor.GetClickPositionStdDev();
				ClickPosStdDevText.Text = ((clickPositionStdDev >= 0.0) ? $"{clickPositionStdDev:F1} px" : "数据不足");
				double eventIntervalCV = inputActivityMonitor.GetEventIntervalCV();
				EventIntervalCVText.Text = ((eventIntervalCV >= 0.0) ? $"{eventIntervalCV:F3}" : "数据不足");
				MouseRangeWText.Text = $"{inputActivityMonitor.GetMouseRangeWidth()} px";
				MouseRangeHText.Text = $"{inputActivityMonitor.GetMouseRangeHeight()} px";
				float dominantKeyRatio = inputActivityMonitor.GetDominantKeyRatio();
				DominantKeyRatioText.Text = ((dominantKeyRatio >= 0f) ? $"{dominantKeyRatio * 100f:F1}%" : "数据不足");
				double avgKeyHoldMs = inputActivityMonitor.GetAvgKeyHoldMs();
				AvgKeyHoldText.Text = ((avgKeyHoldMs >= 0.0) ? $"{avgKeyHoldMs:F1} ms" : "数据不足");
				InjectedKeyText.Text = inputActivityMonitor.GetInjectedKeyCount().ToString();
				InjectedMouseText.Text = inputActivityMonitor.GetInjectedMouseCount().ToString();
				float injectedInputRatio = inputActivityMonitor.GetInjectedInputRatio();
				InjectedRatioText.Text = ((injectedInputRatio >= 0f) ? $"{injectedInputRatio * 100f:F1}%" : "数据不足");
				float toggleKeyRatio = inputActivityMonitor.GetToggleKeyRatio();
				ToggleKeyRatioText.Text = ((toggleKeyRatio >= 0f) ? $"{toggleKeyRatio * 100f:F1}%" : "数据不足");
			}
			else
			{
				ResetMonitorMetrics();
			}
			var (flag, text) = _vm.Heartbeat?.GetLastSuspiciousStatus() ?? (false, string.Empty);
			if (flag)
			{
				SuspiciousProcessText.Text = "检测到: " + text;
				SuspiciousProcessText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
			}
			else
			{
				SuspiciousProcessText.Text = "无异常进程";
				SuspiciousProcessText.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
			}
		}
		catch (Exception)
		{
		}
	}

	private void ResetMonitorMetrics()
	{
		MouseClick5MinText.Text = "—";
		KeyPress5MinText.Text = "—";
		MouseClick20SecText.Text = "—";
		MouseClick5SecText.Text = "—";
		PeakClicksPerSecText.Text = "—";
		WindowSwitchText.Text = "—";
		ActiveKeyCountText.Text = "—";
		TotalKeyPressText.Text = "—";
		MouseCoverageText.Text = "—";
		EventIntervalStdDevText.Text = "—";
		ClickPosStdDevText.Text = "—";
		EventIntervalCVText.Text = "—";
		MouseRangeWText.Text = "—";
		MouseRangeHText.Text = "—";
		DominantKeyRatioText.Text = "—";
		AvgKeyHoldText.Text = "—";
		InjectedKeyText.Text = "—";
		InjectedMouseText.Text = "—";
		InjectedRatioText.Text = "—";
		ToggleKeyRatioText.Text = "—";
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ButtonState == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Hide();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		_timer.Stop();
		base.OnClosing(e);
	}

}
