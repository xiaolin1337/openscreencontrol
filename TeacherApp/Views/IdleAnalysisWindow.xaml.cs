using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class IdleAnalysisWindow : Window
{
	private readonly DeviceInfo _device;

	private readonly MainViewModel _vm;

	private readonly List<(Func<string> getCountdown, TextBlock tb)> _countdownUpdates = new List<(Func<string>, TextBlock)>();

	private DispatcherTimer? _countdownTimer;

	private DateTime? _idleStarted;








	public IdleAnalysisWindow(DeviceInfo device, MainViewModel vm)
	{
		IdleAnalysisWindow idleAnalysisWindow = this;
		InitializeComponent();
		_device = device;
		_vm = vm;
		string value = ((!string.IsNullOrEmpty(device.StudentName)) ? device.StudentName : device.MachineName);
		string value2 = ((vm.IdleDetectMode == "strict") ? "\ud83c\udfaf严格实训" : ((vm.IdleDetectMode == "custom") ? "\ud83d\udee0自定义" : "\ud83c\udf43宽松日常"));
		TitleText.Text = $"\ud83d\udd0d {value}（{device.MachineName}）实时空闲指标分析  [{value2}]";
		Refresh();
		StartCountdownTimer();
		device.PropertyChanged += OnDeviceChanged;
		base.Closed += delegate
		{
			device.PropertyChanged -= idleAnalysisWindow.OnDeviceChanged;
		};
	}

	private void OnDeviceChanged(object? sender, PropertyChangedEventArgs e)
	{
		base.Dispatcher.Invoke(Refresh);
	}

	private void StartCountdownTimer()
	{
		_countdownTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_countdownTimer.Tick += delegate
		{
			UpdateCountdowns();
		};
		_countdownTimer.Start();
		base.Closed += delegate
		{
			_countdownTimer.Stop();
		};
	}

	private void UpdateCountdowns()
	{
		foreach (var countdownUpdate in _countdownUpdates)
		{
			var (func, _) = countdownUpdate;
			countdownUpdate.tb.Text = func();
		}
		UpdateCountdownSummary();
	}

	private void UpdateCountdownSummary()
	{
		if (_device.IsIdle)
		{
			var (dateTime, dateTime2, _) = _vm.GetDeviceScoreTimers(_device);
			if (dateTime != DateTime.MinValue)
			{
				int num = (int)(DateTime.Now - dateTime).TotalSeconds;
				int num2 = _vm.IdlePenaltyDelayMinutes * 60;
				if (num < num2)
				{
					int value = num2 - num;
					CountdownSummaryText.Text = $"▶ 已持续空闲 {num}s — 延迟保护中，{value}s 后开始扣分";
					return;
				}
				if (dateTime2 != DateTime.MinValue)
				{
					int num3 = (int)(DateTime.Now - dateTime2).TotalSeconds;
					int num4 = Math.Max(0, 60 - num3);
					CountdownSummaryText.Text = ((num4 > 0) ? $"▶ 已持续空闲 {num}s — 下次扣分约 {num4}s 后" : $"▶ 已持续空闲 {num}s — 等待扣分...");
					return;
				}
			}
			int value2 = (_idleStarted.HasValue ? ((int)(DateTime.Now - _idleStarted.Value).TotalSeconds) : _device.IdleSeconds);
			CountdownSummaryText.Text = $"▶ 已持续空闲 {value2}s — 等待教师端扣分操作";
			return;
		}
		List<int> list = new List<int>();
		int estimatedIdleSeconds = GetEstimatedIdleSeconds();
		int num5 = 300 - estimatedIdleSeconds;
		if (num5 > 0)
		{
			list.Add(num5);
		}
		if (_device.MouseClickCount5Min < 5 && _device.KeyPressCount5Min < 10)
		{
			int num6 = 60 - estimatedIdleSeconds;
			if (num6 > 0)
			{
				list.Add(num6);
			}
		}
		if (_vm.EnableScheme8)
		{
			int num7 = _vm.ScreenFreezeThresholdSeconds - _device.ScreenFrozenSeconds;
			if (num7 > 0)
			{
				list.Add(num7);
			}
		}
		if (_vm.EnableScheme6)
		{
			int num8 = _vm.WindowStaleThresholdSeconds - _device.WindowStaleSeconds;
			if (num8 > 0)
			{
				list.Add(num8);
			}
		}
		CountdownSummaryText.Text = ((list.Count == 0) ? "各指标已满足，判定结果见上方状态栏" : $"最快 {list.Min()}s 后可能触发空闲判定（计时仅供参考）");
	}

	private int GetEstimatedIdleSeconds()
	{
		double totalSeconds = (DateTime.Now - _device.LastHeartbeat).TotalSeconds;
		return (int)((double)_device.IdleSeconds + Math.Min(totalSeconds, 30.0));
	}

	private string FmtIdleCountdown()
	{
		int estimatedIdleSeconds = GetEstimatedIdleSeconds();
		int num = Math.Max(0, 300 - estimatedIdleSeconds);
		int? num2 = null;
		if (_device.MouseClickCount5Min < 5 && _device.KeyPressCount5Min < 10)
		{
			num2 = Math.Max(0, 60 - estimatedIdleSeconds);
		}
		if (num == 0 && (!num2.HasValue || num2 == 0))
		{
			return "✓ 已触发";
		}
		List<int> list = new List<int>();
		if (num > 0)
		{
			list.Add(num);
		}
		if (num2.HasValue && num2.Value > 0)
		{
			list.Add(num2.Value);
		}
		if (list.Count <= 0)
		{
			return "✓ 已触发";
		}
		return $"{list.Min()}s";
	}

	private string FmtFreezeCountdown()
	{
		if (!_vm.EnableScheme8)
		{
			return "—";
		}
		int num = _vm.ScreenFreezeThresholdSeconds - _device.ScreenFrozenSeconds;
		if (num > 0)
		{
			return $"{num}s";
		}
		return "✓ 已触发";
	}

	private string FmtWindowStaleCountdown()
	{
		if (!_vm.EnableScheme6)
		{
			return "—";
		}
		if (_device.IsWindowStaleIdle)
		{
			return "✓ 已触发";
		}
		int num = _vm.WindowStaleThresholdSeconds - _device.WindowStaleSeconds;
		if (num > 0)
		{
			return $"{num}s";
		}
		return "✓ 已触发";
	}

	private string FmtIdlePenaltyCountdown()
	{
		if (!_device.IsIdle)
		{
			return "—";
		}
		var (dateTime, dateTime2, _) = _vm.GetDeviceScoreTimers(_device);
		if (dateTime == DateTime.MinValue)
		{
			return "等待数据...";
		}
		double totalSeconds = (DateTime.Now - dateTime).TotalSeconds;
		double num = (double)_vm.IdlePenaltyDelayMinutes * 60.0;
		if (totalSeconds < num)
		{
			return $"{(int)(num - totalSeconds)}s 后开始";
		}
		if (dateTime2 == DateTime.MinValue)
		{
			return "即将扣分";
		}
		double totalSeconds2 = (DateTime.Now - dateTime2).TotalSeconds;
		double num2 = Math.Max(0.0, 60.0 - totalSeconds2);
		if (!(num2 <= 0.0))
		{
			return $"{(int)num2}s 后 -{_vm.IdlePenaltyPoints}分";
		}
		return "即将扣分";
	}

	private string FmtForbiddenWordCountdown()
	{
		DateTime lastForbiddenWordDeductTime = _vm.GetLastForbiddenWordDeductTime(_device);
		if (lastForbiddenWordDeductTime == DateTime.MinValue)
		{
			return "冷却就绪";
		}
		double totalSeconds = (DateTime.Now - lastForbiddenWordDeductTime).TotalSeconds;
		double num = Math.Max(0.0, 300.0 - totalSeconds);
		if (!(num <= 0.0))
		{
			return $"{(int)num}s";
		}
		return "冷却就绪";
	}

	private void Refresh()
	{
		TimestampText.Text = $"上次心跳: {_device.LastHeartbeat:HH:mm:ss}  |  点击: {_device.MouseClickCount5Min}次  |  按键: {_device.KeyPressCount5Min}次";
		if (_device.IsIdle)
		{
			if (!_idleStarted.HasValue)
			{
				_idleStarted = DateTime.Now;
			}
			StatusBorder.Background = MakeBrush(254, 226, 226);
			StatusText.Text = "⛔ 当前判定：空闲  ——  " + _device.IdleDisplayText;
			StatusText.Foreground = MakeBrush(185, 28, 28);
		}
		else
		{
			_idleStarted = null;
			StatusBorder.Background = MakeBrush(220, 252, 231);
			StatusText.Text = "✅ 当前判定：活跃  ——  " + _device.IdleDisplayText;
			StatusText.Foreground = MakeBrush(21, 128, 61);
		}
		_countdownUpdates.Clear();
		MetricRows.Children.Clear();
		AddSection("① 基础键鼠指标（任一异常 → 疑似挂机）");
		AddRow("系统空闲时长", $"{_device.IdleSeconds} s", "≥ 300s → Away；≥ 60s + 操作少 → HangSuspected", _device.IdleSeconds >= 300, _device.IdleSeconds >= 60 && _device.IdleSeconds < 300, FmtIdleCountdown);
		AddRow("5分钟鼠标点击", $"{_device.MouseClickCount5Min} 次", "< 5次 + 空闲≥60s → HangSuspected", _device.MouseClickCount5Min < 5 && _device.IdleSeconds >= 60, _device.MouseClickCount5Min < 5);
		bool triggered = _device.IdleSeconds >= 60 && _device.MouseClickCount5Min < 5 && _device.KeyPressCount5Min < 10;
		AddRow("5分钟键盘按键", $"{_device.KeyPressCount5Min} 次", "< 10次 + 点击<5次 + 空闲≥60s → HangSuspected", triggered, _device.KeyPressCount5Min < 10);
		int num = _device.MouseClickCount5Min + _device.KeyPressCount5Min + _device.WindowSwitchCount5Min;
		AddRow("实质操作总量（点击+按键+切换）", $"{num} 次", "综合参考指标", num < 5 && _device.IsIdle, num < 5);
		bool schA = _vm.EnableScheme1 && _device.IsSchemeATriggered(_vm.SchemeAMouseRangeThreshold);
		bool schB = _vm.EnableScheme2 && _device.IsSchemeBTriggered(_vm.SchemeBFewKeysThreshold, _vm.SchemeBSameKeyRatio, _vm.SchemeBLongHoldMs, _vm.SchemeBFewKeysCombineMouse, _vm.SchemeBFewKeysMouseThreshold);
		bool schC = _vm.EnableScheme3 && _device.IsSchemeCTriggered(_vm.SchemeCSwitchMinThreshold);
		string value = (_vm.SchemeBFewKeysCombineMouse ? $"且点击<{_vm.SchemeBFewKeysMouseThreshold}" : "独立考核");
		AddRow("① 鼠标移动范围（宽×高）", $"{_device.MouseRangeWidth} × {_device.MouseRangeHeight} px", (!_vm.EnableScheme1) ? "已在方案中关闭" : $"< {_vm.SchemeAMouseRangeThreshold}px → 触发空闲", schA, warning: false, () => _vm.EnableScheme1 ? ((!schA) ? "✅ 正常" : "⛔ 已触发") : "⚪ 已关闭");
		AddRow("② 按键行为", (!_vm.EnableScheme2) ? "⚪ 已关闭" : (schB ? "⛔ 异常" : "✅ 正常"), (!_vm.EnableScheme2) ? "已在方案中关闭" : $"少键<{_vm.SchemeBFewKeysThreshold}({value}) / 同键>{_vm.SchemeBSameKeyRatio:P0} / 长按>{_vm.SchemeBLongHoldMs}ms", schB, warning: false, () => _vm.EnableScheme2 ? ((!schB) ? "✅ 正常" : "⛔ 已触发") : "⚪ 已关闭");
		AddRow("③ 窗口切换次数", $"{_device.WindowSwitchCount5Min} 次", (!_vm.EnableScheme3) ? "已在方案中关闭" : $"< {_vm.SchemeCSwitchMinThreshold}次 → 触发空闲", schC, warning: false, () => _vm.EnableScheme3 ? ((!schC) ? "✅ 正常" : "⛔ 已触发") : "⚪ 已关闭");
		AddRow("连续空闲扣分倒计时", "—", $"空闲 {_vm.IdlePenaltyDelayMinutes}min 后每 {_vm.IdlePenaltyIntervalMinutes}min 扣 {_vm.IdlePenaltyPoints} 分", _device.IsIdle && FmtIdlePenaltyCountdown().StartsWith("即将"), _device.IsIdle, FmtIdlePenaltyCountdown);
		AddSection("② 综合活跃度评分");
		AddRow("活跃度综合评分", $"{_device.ActivityScore} / 100", "< 15 → HangSuspected；≥ 30 + IdleSeconds<60 → 候选Active", _device.ActivityScore < 15, _device.ActivityScore < 30);
		AddRow("鼠标覆盖率", $"{_device.MouseCoveragePercent} %", $"评分阈值 {_vm.SchemeACoverageThreshold}%（占活跃度评分20%）", _device.MouseCoveragePercent == 0 && _device.IdleSeconds >= 60);
		AddSection("③ 按键行为详细分析");
		AddRowFloat("主导按键占比", _device.DominantKeyRatio, $"{_device.DominantKeyRatio:P0}", $"> {_vm.SchemeBSameKeyRatio:P0} → 触发", _device.DominantKeyRatio >= 0f && _device.DominantKeyRatio > _vm.SchemeBSameKeyRatio, warning: false, () => (!(_device.DominantKeyRatio >= 0f) || !(_device.DominantKeyRatio > _vm.SchemeBSameKeyRatio)) ? "—" : "实时判定");
		AddRowDouble("平均按键时长", _device.AvgKeyHoldMs, $"{_device.AvgKeyHoldMs:F0} ms", $"> {_vm.SchemeBLongHoldMs:F0}ms → 触发", _device.AvgKeyHoldMs >= 0.0 && _device.AvgKeyHoldMs > _vm.SchemeBLongHoldMs, warning: false, () => (!(_device.AvgKeyHoldMs >= 0.0) || !(_device.AvgKeyHoldMs > _vm.SchemeBLongHoldMs)) ? "—" : "实时判定");
		AddRow("活跃按键种数", $"{_device.ActiveKeyCount} 种", "< 3种 且总按键 > 20次 → 触发", _device.ActiveKeyCount > 0 && _device.ActiveKeyCount < 3 && _device.KeyPressCount5Min > 20, warning: false, () => (_device.ActiveKeyCount <= 0 || _device.ActiveKeyCount >= 3 || _device.KeyPressCount5Min <= 20) ? "—" : "实时判定");
		bool fewKeysTriggered = ((!_vm.SchemeBFewKeysCombineMouse) ? (_device.KeyPressCount5Min < _vm.SchemeBFewKeysThreshold) : (_device.KeyPressCount5Min < _vm.SchemeBFewKeysThreshold && _device.MouseClickCount5Min < _vm.SchemeBFewKeysMouseThreshold));
		string threshold = (_vm.SchemeBFewKeysCombineMouse ? $"< {_vm.SchemeBFewKeysThreshold}次 (且点击<{_vm.SchemeBFewKeysMouseThreshold}次) → 触发" : $"< {_vm.SchemeBFewKeysThreshold}次 → 独立触发");
		AddRow("5分钟总按键次数", $"{_device.KeyPressCount5Min} 次", threshold, fewKeysTriggered, warning: false, () => (!fewKeysTriggered) ? "—" : "实时判定");
		AddSection("④ 输入节奏分析");
		AddRowDouble("事件间隔标准差", _device.EventIntervalStdDev, $"{_device.EventIntervalStdDev:F0} ms", "< 50ms 且操作≥20次 → ScriptOperationSuspected", _device.EventIntervalStdDev >= 0.0 && _device.EventIntervalStdDev < 50.0 && _device.MouseClickCount5Min + _device.KeyPressCount5Min >= 20, warning: false, () => (!(_device.EventIntervalStdDev >= 0.0) || !(_device.EventIntervalStdDev < 50.0) || _device.MouseClickCount5Min + _device.KeyPressCount5Min < 20) ? "—" : "实时判定");
		AddRowDouble("事件间隔变异系数(CV)", _device.EventIntervalCV, $"{_device.EventIntervalCV:F3}", $"< {_vm.EventIntervalCVThreshold:F2} → 机械规律触发", _device.EventIntervalCV >= 0.0 && _device.EventIntervalCV < _vm.EventIntervalCVThreshold, warning: false, () => (!(_device.EventIntervalCV >= 0.0) || !(_device.EventIntervalCV < _vm.EventIntervalCVThreshold)) ? "—" : "实时判定");
		AddRowDouble("点击位置标准差", _device.ClickPositionStdDev, $"{_device.ClickPositionStdDev:F0} px", "< 20px 且点击≥10次 → AutoClickSuspected", _device.ClickPositionStdDev >= 0.0 && _device.ClickPositionStdDev < 20.0 && _device.MouseClickCount5Min >= 10, warning: false, () => (!(_device.ClickPositionStdDev >= 0.0) || !(_device.ClickPositionStdDev < 20.0) || _device.MouseClickCount5Min < 10) ? "—" : "实时判定");
		AddSection("⑤ 脚本注入检测");
		AddRowFloat("注入输入占比", _device.InjectedInputRatio, $"{_device.InjectedInputRatio:P0}", $"> {_vm.InjectedInputRatioThreshold:P0} 且样本≥5 → 触发", _device.InjectedInputRatio >= 0f && _device.InjectedInputRatio > _vm.InjectedInputRatioThreshold && _device.InjectedKeyCount5Min + _device.InjectedMouseCount5Min >= 5, warning: false, () => (!(_device.InjectedInputRatio >= 0f) || !(_device.InjectedInputRatio > _vm.InjectedInputRatioThreshold)) ? "—" : "实时判定");
		AddRowFloat("功能切换键占比", _device.ToggleKeyRatio, $"{_device.ToggleKeyRatio:P0}", $"> {_vm.ToggleKeyRatioThreshold:P0} 且按键≥5次 → 触发", _device.ToggleKeyRatio >= 0f && _device.ToggleKeyRatio > _vm.ToggleKeyRatioThreshold && _device.KeyPressCount5Min >= 5, warning: false, () => (!(_device.ToggleKeyRatio >= 0f) || !(_device.ToggleKeyRatio > _vm.ToggleKeyRatioThreshold)) ? "—" : "实时判定");
		AddRow("注入键盘事件数", $"{_device.InjectedKeyCount5Min} 次", "原始计数", triggered: false);
		AddRow("注入鼠标事件数", $"{_device.InjectedMouseCount5Min} 次", "原始计数", triggered: false);
		AddRow("可疑脚本进程", _device.HasSuspiciousProcess ? _device.SuspiciousProcessName : "未检测到", "wscript / cscript / ahk / autoit3", _device.HasSuspiciousProcess, warning: false, () => (!_device.HasSuspiciousProcess) ? "—" : "实时判定");
		AddRow("脚本检测综合结论", _device.IsScriptSuspected ? "⛔ 已确认脚本挂机" : "✅ 未触发", "任一规则触发 → ScriptHangSuspected", _device.IsScriptSuspected, warning: false, () => (!_device.IsScriptSuspected) ? "—" : "✓ 已触发");
		AddSection("⑥ 窗口行为分析");
		string text = _device.ForegroundWindow;
		if (text.Length > 48)
		{
			text = text.Substring(0, 48) + "…";
		}
		AddRow("当前前台窗口", text, "—", triggered: false);
		AddRow("前台进程名", string.IsNullOrEmpty(_device.ForegroundProcessName) ? "—" : _device.ForegroundProcessName, "—", triggered: false);
		bool isForceIdle = false;
		bool isForceActive = false;
		string value2;
		if (!_vm.EnableScheme9)
		{
			value2 = "— 未开启（⑨ 未勾选，名单无效）";
		}
		else
		{
			string fgName = Path.GetFileNameWithoutExtension(_device.ForegroundProcessName ?? "");
			if (string.IsNullOrEmpty(fgName))
			{
				value2 = "— 无前台进程信息";
			}
			else
			{
				if (!string.IsNullOrEmpty(_vm.IdleOnlyApps))
				{
					if ((from a in _vm.IdleOnlyApps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
						select Path.GetFileNameWithoutExtension(a)).ToArray().Any((string a) => fgName.Equals(a, StringComparison.OrdinalIgnoreCase)))
					{
						isForceIdle = true;
						value2 = "⛔ 黑名单命中 → 强制空闲（IdleSeconds=310）";
					}
					else
					{
						isForceActive = true;
						value2 = "✅ 黑名单未命中：前台应用不在监控列表 → 强制活跃";
					}
				}
				else
				{
					value2 = "— 名单已开启，黑名单为空（仅白名单有效）";
				}
				if (!string.IsNullOrEmpty(_vm.IdleExcludeApps) && (from e in _vm.IdleExcludeApps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
					select Path.GetFileNameWithoutExtension(e)).ToArray().Any((string e) => fgName.Equals(e, StringComparison.OrdinalIgnoreCase)))
				{
					isForceIdle = false;
					isForceActive = true;
					value2 = "✅ 白名单命中 → 强制活跃（优先级最高）";
				}
			}
		}
		AddRow("应用名单覆盖", value2, "⑨ 前台应用黑白名单对当前学生的覆盖效果", isForceIdle, isForceActive, () => (!isForceIdle) ? ((!isForceActive) ? "—" : "强制活跃") : "强制空闲");
		AddRow("窗口静止时长", $"{_device.WindowStaleSeconds} s", $"≥ {_vm.WindowStaleThresholdSeconds}s 且覆盖<{_vm.WindowStaleCoverageMaxPct}% → ReadingWithoutMouse", _device.IsWindowStaleIdle, _device.WindowStaleSeconds > 60 && !_device.IsWindowStaleIdle, FmtWindowStaleCountdown);
		AddRow("窗口切换循环", _device.IsWindowCycling ? "⚠ 检测到规律循环" : "正常", $"≤2个唯一窗口 且 CV < {_vm.WindowCyclingCVThreshold:F2} → WindowCycling", triggered: false, _device.IsWindowCycling, () => (!_device.IsWindowCycling) ? "—" : "实时判定");
		AddSection("⑦ 截图内容分析");
		AddRow("画面冻结时长", $"{_device.ScreenFrozenSeconds} s", $"> {_vm.ScreenFreezeThresholdSeconds}s → ScreenFrozen 触发", _device.IsScreenFreezeIdle, _device.ScreenFrozenSeconds > 60 && !_device.IsScreenFreezeIdle, FmtFreezeCountdown);
		AddRow("连续相同帧数", $"{_device.ConsecutiveSameFrames} 帧", $"≥{_vm.ScreenFreezeThresholdSeconds / 30}帧（约{_vm.ScreenFreezeThresholdSeconds}s）触发", _device.ConsecutiveSameFrames >= _vm.ScreenFreezeThresholdSeconds / 30, _device.ConsecutiveSameFrames >= 3 && _device.ConsecutiveSameFrames < _vm.ScreenFreezeThresholdSeconds / 30);
		AddSection("⑧ 违禁词限制与扣分监控");
		AddRow("5分钟内累计违规数", $"{_device.ViolationCountInWindow} / 5 次", "5分钟内累计达 5 次触发扣 5 分", _device.ViolationCountInWindow >= 5, _device.ViolationCountInWindow > 0 && _device.ViolationCountInWindow < 5);
		AddRow("违禁词扣分冷却状态", "—", "每次扣分后，进入 5 分钟冷静期，期间不重复扣分", triggered: false, FmtForbiddenWordCountdown() != "冷却就绪", FmtForbiddenWordCountdown);
		UpdateCountdownSummary();
	}

	private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
	{
		return new SolidColorBrush(Color.FromArgb(byte.MaxValue, r, g, b));
	}

	private void AddSection(string title)
	{
		Border border = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(byte.MaxValue, 239, 246, byte.MaxValue)),
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		border.Child = new TextBlock
		{
			Text = title,
			FontSize = 12.0,
			FontWeight = FontWeights.Bold,
			Foreground = MakeBrush(37, 99, 235)
		};
		MetricRows.Children.Add(border);
	}

	private void AddRow(string name, string value, string threshold, bool triggered, bool warning = false, Func<string>? countdownFn = null)
	{
		string text;
		Brush brush;
		Brush background;
		if (triggered)
		{
			text = "\ud83d\udd34 已触发";
			brush = MakeBrush(185, 28, 28);
			background = new SolidColorBrush(Color.FromArgb(60, 254, 202, 202));
		}
		else if (warning)
		{
			text = "⚠ 注意";
			brush = MakeBrush(161, 98, 7);
			background = new SolidColorBrush(Color.FromArgb(40, 253, 230, 138));
		}
		else
		{
			text = "✅ 正常";
			brush = MakeBrush(21, 128, 61);
			background = Brushes.Transparent;
		}
		Grid grid = new Grid
		{
			Background = background
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(120.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(150.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(65.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(80.0)
		});
		TextBlock element = new TextBlock
		{
			Text = name,
			FontSize = 12.0,
			Foreground = MakeBrush(55, 65, 81),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		TextBlock element2 = new TextBlock
		{
			Text = value,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = (triggered ? brush : MakeBrush(30, 41, 59)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element3 = new TextBlock
		{
			Text = threshold,
			FontSize = 10.0,
			Foreground = MakeBrush(156, 163, 175),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		TextBlock element4 = new TextBlock
		{
			Text = text,
			FontSize = 11.0,
			Foreground = brush,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = new TextBlock
		{
			Text = ((countdownFn != null) ? countdownFn() : "—"),
			FontSize = 11.0,
			Foreground = (triggered ? MakeBrush(185, 28, 28) : MakeBrush(100, 116, 139)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(element, 0);
		grid.Children.Add(element);
		Grid.SetColumn(element2, 1);
		grid.Children.Add(element2);
		Grid.SetColumn(element3, 2);
		grid.Children.Add(element3);
		Grid.SetColumn(element4, 3);
		grid.Children.Add(element4);
		Grid.SetColumn(textBlock, 4);
		grid.Children.Add(textBlock);
		if (countdownFn != null)
		{
			_countdownUpdates.Add((countdownFn, textBlock));
		}
		Border border = new Border
		{
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			BorderBrush = MakeBrush(241, 245, 249),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
		border.Child = grid;
		MetricRows.Children.Add(border);
	}

	private void AddRowFloat(string name, float rawValue, string value, string threshold, bool triggered, bool warning = false, Func<string>? countdownFn = null)
	{
		if (rawValue < 0f)
		{
			AddNoDataRow(name, threshold);
		}
		else
		{
			AddRow(name, value, threshold, triggered, warning, countdownFn);
		}
	}

	private void AddRowDouble(string name, double rawValue, string value, string threshold, bool triggered, bool warning = false, Func<string>? countdownFn = null)
	{
		if (rawValue < 0.0)
		{
			AddNoDataRow(name, threshold);
		}
		else
		{
			AddRow(name, value, threshold, triggered, warning, countdownFn);
		}
	}

	private void AddNoDataRow(string name, string threshold)
	{
		SolidColorBrush foreground = MakeBrush(156, 163, 175);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(120.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(150.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(65.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(80.0)
		});
		TextBlock element = new TextBlock
		{
			Text = name,
			FontSize = 12.0,
			Foreground = foreground,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element2 = new TextBlock
		{
			Text = "数据不足",
			FontSize = 12.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element3 = new TextBlock
		{
			Text = threshold,
			FontSize = 10.0,
			Foreground = foreground,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		TextBlock element4 = new TextBlock
		{
			Text = "— 暂无",
			FontSize = 11.0,
			Foreground = foreground,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element5 = new TextBlock
		{
			Text = "—",
			FontSize = 11.0,
			Foreground = foreground,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(element, 0);
		grid.Children.Add(element);
		Grid.SetColumn(element2, 1);
		grid.Children.Add(element2);
		Grid.SetColumn(element3, 2);
		grid.Children.Add(element3);
		Grid.SetColumn(element4, 3);
		grid.Children.Add(element4);
		Grid.SetColumn(element5, 4);
		grid.Children.Add(element5);
		Border border = new Border
		{
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			BorderBrush = MakeBrush(241, 245, 249),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0)
		};
		border.Child = grid;
		MetricRows.Children.Add(border);
	}

	private void CloseButton_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

}
