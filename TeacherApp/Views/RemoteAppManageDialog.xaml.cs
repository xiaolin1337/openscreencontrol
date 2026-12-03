using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using Shared.Enums;
using Shared.Models;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class RemoteAppManageDialog : Window
{
	private readonly MainViewModel _vm;

	private readonly List<string> _selectedClientIds;

	private bool _hasPopulatedForeground;

	private readonly ObservableCollection<ExecutionResultItem> _allResults = new ObservableCollection<ExecutionResultItem>();

	private readonly ObservableCollection<ExecutionResultItem> _displayedResults = new ObservableCollection<ExecutionResultItem>();

	private bool _isLastOperationOpen = true;

	private string _lastAppPath = string.Empty;

	private string _lastArgs = string.Empty;

	private int _lastWindowStyle;

	private string _lastProcessName = string.Empty;

	private bool _lastForceKill = true;

	private DispatcherTimer? _copyFeedbackTimer;









































	public RemoteAppManageDialog(MainViewModel vm, List<string>? specificClientIds = null, bool defaultCloseTab = false)
	{
		InitializeComponent();
		_vm = vm ?? throw new ArgumentNullException("vm");
		_selectedClientIds = specificClientIds ?? _vm.GetSelectedClientIds();
		InitScopeOptions();
		DgExecutionResults.ItemsSource = _displayedResults;
		_vm.OnOpenAppAckReceived += HandleOpenAppAck;
		_vm.OnCloseAppAckReceived += HandleCloseAppAck;
		base.Closed += RemoteAppManageDialog_Closed;
		if (defaultCloseTab)
		{
			MainTabControl.SelectedItem = CloseAppTab;
		}
		else
		{
			TryPopulateSingleStudentForegroundProcess();
		}
		UpdateCmdOptionsState();
	}

	private void RemoteAppManageDialog_Closed(object? sender, EventArgs e)
	{
		_vm.OnOpenAppAckReceived -= HandleOpenAppAck;
		_vm.OnCloseAppAckReceived -= HandleCloseAppAck;
	}

	private void InitScopeOptions()
	{
		int count = _selectedClientIds.Count;
		if (count > 0)
		{
			string value = string.Empty;
			if (count == 1)
			{
				DeviceInfo deviceInfo = _vm.Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == _selectedClientIds[0]);
				if (deviceInfo != null)
				{
					value = " - " + deviceInfo.DisplayName;
				}
			}
			RbOpenTargetSelected.Content = $"仅发送给当前选中的学生机 ({count} 台{value})";
			RbOpenTargetSelected.IsChecked = true;
			RbCloseTargetSelected.Content = $"仅发送给当前选中的学生机 ({count} 台{value})";
			RbCloseTargetSelected.IsChecked = true;
		}
		else
		{
			RbOpenTargetSelected.Content = "仅发送给当前选中的学生机 (当前未选中任何设备)";
			RbOpenTargetSelected.IsEnabled = false;
			RbOpenTargetAll.IsChecked = true;
			RbCloseTargetSelected.Content = "仅发送给当前选中的学生机 (当前未选中任何设备)";
			RbCloseTargetSelected.IsEnabled = false;
			RbCloseTargetAll.IsChecked = true;
		}
	}

	private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (BtnExecute == null)
		{
			return;
		}
		if (MainTabControl.SelectedItem == OpenAppTab)
		{
			BtnExecute.Content = "▶ 立即开启程序";
			if (TryFindResource("PrimaryBtn") is Style style)
			{
				BtnExecute.Style = style;
			}
		}
		else if (MainTabControl.SelectedItem == CloseAppTab)
		{
			BtnExecute.Content = "⏹ 立即关闭程序";
			if (TryFindResource("DangerBtn") is Style style2)
			{
				BtnExecute.Style = style2;
			}
			TryPopulateSingleStudentForegroundProcess();
		}
	}

	private void TryPopulateSingleStudentForegroundProcess(bool forceOverwrite = false)
	{
		if (BdForegroundInfo == null || TxtProcessName == null)
		{
			return;
		}
		if (_selectedClientIds.Count != 1)
		{
			BdForegroundInfo.Visibility = Visibility.Collapsed;
			return;
		}
		string targetId = _selectedClientIds[0];
		DeviceInfo deviceInfo = _vm.Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == targetId);
		if (deviceInfo == null)
		{
			BdForegroundInfo.Visibility = Visibility.Collapsed;
			return;
		}
		BdForegroundInfo.Visibility = Visibility.Visible;
		string text = deviceInfo.DisplayName;
		if (!string.IsNullOrEmpty(deviceInfo.MachineName) && deviceInfo.MachineName != deviceInfo.DisplayName)
		{
			text = text + " (" + deviceInfo.MachineName + ")";
		}
		TxtForegroundStudentName.Text = text;
		string text2 = (deviceInfo.ForegroundProcessName ?? string.Empty).Trim();
		string text3 = (deviceInfo.ForegroundWindow ?? string.Empty).Trim();
		TxtForegroundProcessName.Text = (string.IsNullOrEmpty(text2) ? "(未知进程)" : text2);
		TxtForegroundWindowTitle.Text = (string.IsNullOrEmpty(text3) ? "(无前台窗口)" : text3);
		TxtForegroundWindowTitle.ToolTip = (string.IsNullOrEmpty(text3) ? null : text3);
		if (!string.IsNullOrEmpty(text2))
		{
			string text4 = text2;
			if (!text4.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				text4 += ".exe";
			}
			if (forceOverwrite || !_hasPopulatedForeground || TxtProcessName.Text == "notepad.exe" || string.IsNullOrWhiteSpace(TxtProcessName.Text))
			{
				TxtProcessName.Text = text4;
				TxtProcessName.SelectAll();
				TxtProcessName.Focus();
				_hasPopulatedForeground = true;
			}
		}
	}

	private void RefillForegroundProcess_Click(object sender, RoutedEventArgs e)
	{
		TryPopulateSingleStudentForegroundProcess(forceOverwrite: true);
	}

	private void BrowseApp_Click(object sender, RoutedEventArgs e)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "选择要远程执行的程序",
			Filter = "可执行程序 (*.exe;*.bat;*.cmd;*.ps1)|*.exe;*.bat;*.cmd;*.ps1|所有文件 (*.*)|*.*",
			CheckFileExists = true
		};
		if (openFileDialog.ShowDialog(this) == true)
		{
			TxtAppPath.Text = openFileDialog.FileName;
		}
	}

	private void PresetOpenApp_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag })
		{
			TxtAppPath.Text = tag;
			UpdateCmdOptionsState();
		}
	}

	private bool IsCmdMode()
	{
		if (TxtAppPath == null)
		{
			return false;
		}
		string text = TxtAppPath.Text.Trim();
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		try
		{
			string text2 = Path.GetFileName(text).ToLowerInvariant();
			return text2 == "cmd.exe" || text2 == "cmd";
		}
		catch
		{
			return text.EndsWith("cmd.exe", StringComparison.OrdinalIgnoreCase) || text.EndsWith("cmd", StringComparison.OrdinalIgnoreCase);
		}
	}

	private void OnAppOrArgsChanged(object sender, TextChangedEventArgs e)
	{
		UpdateCmdOptionsState();
	}

	private void CmdSwitch_Checked(object sender, RoutedEventArgs e)
	{
		UpdateCmdOptionsState();
	}

	private void UpdateCmdOptionsState()
	{
		if (CmdOptionsPanel != null && TxtCmdPreview != null)
		{
			bool flag = IsCmdMode();
			CmdOptionsPanel.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				TxtCmdPreview.Text = GetEffectiveCmdLine();
			}
		}
	}

	private string GetEffectiveCmdArgs(string rawArgs)
	{
		string text = ((RbCmdK != null && RbCmdK.IsChecked == true) ? "/k" : "/c");
		string text2 = rawArgs.Trim();
		if (string.IsNullOrEmpty(text2))
		{
			return text;
		}
		if (text2.StartsWith("/c ", StringComparison.OrdinalIgnoreCase) || text2.StartsWith("/k ", StringComparison.OrdinalIgnoreCase) || text2.Equals("/c", StringComparison.OrdinalIgnoreCase) || text2.Equals("/k", StringComparison.OrdinalIgnoreCase))
		{
			return text2;
		}
		return text + " " + text2;
	}

	private string GetEffectiveCmdLine()
	{
		string text = (TxtAppPath?.Text ?? string.Empty).Trim();
		if (string.IsNullOrEmpty(text))
		{
			text = "cmd.exe";
		}
		if (IsCmdMode())
		{
			string rawArgs = TxtArguments?.Text ?? string.Empty;
			string effectiveCmdArgs = GetEffectiveCmdArgs(rawArgs);
			return (text + " " + effectiveCmdArgs).Trim();
		}
		string text2 = (TxtArguments?.Text ?? string.Empty).Trim();
		if (!string.IsNullOrEmpty(text2))
		{
			return text + " " + text2;
		}
		return text;
	}

	private void CopyCmd_Click(object sender, RoutedEventArgs e)
	{
		string text = TxtCmdPreview?.Text ?? string.Empty;
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		try
		{
			Clipboard.SetText(text);
			BtnCopyCmd.Content = "✓ 已复制";
			_copyFeedbackTimer?.Stop();
			_copyFeedbackTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.5)
			};
			_copyFeedbackTimer.Tick += delegate
			{
				_copyFeedbackTimer.Stop();
				BtnCopyCmd.Content = "\ud83d\udccb 复制命令";
			};
			_copyFeedbackTimer.Start();
		}
		catch
		{
		}
	}

	private void PresetCloseApp_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: string tag })
		{
			TxtProcessName.Text = tag;
		}
	}

	private async void BtnExecute_Click(object sender, RoutedEventArgs e)
	{
		if (MainTabControl.SelectedItem == OpenAppTab)
		{
			string text = TxtAppPath.Text.Trim();
			if (string.IsNullOrWhiteSpace(text))
			{
				MessageBox.Show("请输入或选择要开启的程序路径！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				TxtAppPath.Focus();
				return;
			}
			string text2 = TxtArguments.Text.Trim();
			if (IsCmdMode())
			{
				text2 = GetEffectiveCmdArgs(text2);
			}
			int num = 0;
			if (RbMinimized.IsChecked == true)
			{
				num = 1;
			}
			else if (RbMaximized.IsChecked == true)
			{
				num = 2;
			}
			List<string> list = ((RbOpenTargetSelected.IsChecked == true) ? _selectedClientIds : null);
			_isLastOperationOpen = true;
			_lastAppPath = text;
			_lastArgs = text2;
			_lastWindowStyle = num;
			PrepareMonitorView("▶ 正在开启程序: " + Path.GetFileName(text), "完整路径: " + text + " | 参数: " + (string.IsNullOrEmpty(text2) ? "(无)" : text2), list);
			BtnExecute.IsEnabled = false;
			try
			{
				await _vm.OpenAppWithParamsAsync(text, text2, num, list);
				return;
			}
			finally
			{
				BtnExecute.IsEnabled = true;
			}
		}
		string text3 = TxtProcessName.Text.Trim();
		if (string.IsNullOrWhiteSpace(text3))
		{
			MessageBox.Show("请输入要关闭的进程名称！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			TxtProcessName.Focus();
			return;
		}
		bool flag = ChkForceKill.IsChecked ?? true;
		List<string> list2 = ((RbCloseTargetSelected.IsChecked == true) ? _selectedClientIds : null);
		if (MessageBox.Show($"确定要关闭学生机上的程序 [{text3}] 吗？\n模式：{(flag ? "强制终止进程树" : "温和关闭主窗口")}\n目标：{((list2 == null || list2.Count == 0) ? "全体在线学生机" : $"{list2.Count} 台已选学生机")}", "确认操作", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		_isLastOperationOpen = false;
		_lastProcessName = text3;
		_lastForceKill = flag;
		PrepareMonitorView("⏹ 正在关闭程序: " + text3, "进程名: " + text3 + " | 模式: " + (flag ? "强制终止进程树" : "温和关闭主窗口"), list2);
		BtnExecute.IsEnabled = false;
		try
		{
			await _vm.CloseAppAsync(text3, flag, list2);
		}
		finally
		{
			BtnExecute.IsEnabled = true;
		}
	}

	private void PrepareMonitorView(string actionTitle, string targetDetail, List<string>? targetIds)
	{
		_allResults.Clear();
		List<DeviceInfo> list = ((targetIds == null || targetIds.Count <= 0) ? _vm.Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).ToList() : _vm.Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList());
		foreach (DeviceInfo item in list)
		{
			_allResults.Add(new ExecutionResultItem
			{
				ClientId = item.ClientId,
				DisplayName = FormatDisplayName(item.StudentName, item.MachineName),
				IpAddress = item.IpAddress,
				StatusText = "⏳ 等待响应...",
				StatusBg = "#FEF3C7",
				StatusFg = "#D97706",
				DetailMessage = "指令已发送，等待学生端反馈...",
				IsSuccess = null
			});
		}
		TxtMonitorActionTitle.Text = actionTitle;
		TxtMonitorTargetDetail.Text = $"{targetDetail} | 目标数: {_allResults.Count} 台";
		MonitorProgressBar.Maximum = Math.Max(1, _allResults.Count);
		MonitorProgressBar.Value = 0.0;
		RefreshStats();
		ApplyFilter();
		ConfigView.Visibility = Visibility.Collapsed;
		MonitorView.Visibility = Visibility.Visible;
	}

	private static string FormatDisplayName(string? studentName, string? machineName)
	{
		studentName = studentName?.Trim();
		machineName = machineName?.Trim();
		bool flag = !string.IsNullOrEmpty(studentName) && studentName != "未设置";
		bool flag2 = !string.IsNullOrEmpty(machineName);
		if (flag2 && flag && !string.Equals(studentName, machineName, StringComparison.OrdinalIgnoreCase))
		{
			return machineName + " (" + studentName + ")";
		}
		if (flag2)
		{
			return machineName;
		}
		if (flag)
		{
			return studentName;
		}
		return "未知设备";
	}

	private void HandleOpenAppAck(OpenAppAckMessage ack)
	{
		base.Dispatcher.Invoke(delegate
		{
			ExecutionResultItem executionResultItem = _allResults.FirstOrDefault((ExecutionResultItem r) => r.ClientId == ack.ClientId || (!string.IsNullOrEmpty(ack.IpAddress) && r.IpAddress == ack.IpAddress));
			if (executionResultItem == null)
			{
				executionResultItem = new ExecutionResultItem
				{
					ClientId = ack.ClientId,
					DisplayName = FormatDisplayName(ack.StudentName, ack.MachineName),
					IpAddress = ack.IpAddress
				};
				_allResults.Add(executionResultItem);
				MonitorProgressBar.Maximum = _allResults.Count;
			}
			else
			{
				executionResultItem.DisplayName = FormatDisplayName(ack.StudentName, ack.MachineName);
			}
			executionResultItem.IsSuccess = ack.Success;
			if (ack.Success)
			{
				executionResultItem.StatusText = "✅ 执行成功";
				executionResultItem.StatusBg = "#DCFCE7";
				executionResultItem.StatusFg = "#15803D";
				executionResultItem.DetailMessage = (string.IsNullOrWhiteSpace(ack.Message) ? "已成功启动" : ack.Message);
			}
			else
			{
				executionResultItem.StatusText = "❌ 执行失败";
				executionResultItem.StatusBg = "#FEE2E2";
				executionResultItem.StatusFg = "#B91C1C";
				executionResultItem.DetailMessage = (string.IsNullOrWhiteSpace(ack.Message) ? "启动失败 (未知原因)" : ack.Message);
			}
			RefreshStats();
			ApplyFilter();
		});
	}

	private void HandleCloseAppAck(CloseAppAckMessage ack)
	{
		base.Dispatcher.Invoke(delegate
		{
			ExecutionResultItem executionResultItem = _allResults.FirstOrDefault((ExecutionResultItem r) => r.ClientId == ack.ClientId || (!string.IsNullOrEmpty(ack.IpAddress) && r.IpAddress == ack.IpAddress));
			if (executionResultItem == null)
			{
				executionResultItem = new ExecutionResultItem
				{
					ClientId = ack.ClientId,
					DisplayName = FormatDisplayName(ack.StudentName, ack.MachineName),
					IpAddress = ack.IpAddress
				};
				_allResults.Add(executionResultItem);
				MonitorProgressBar.Maximum = _allResults.Count;
			}
			else
			{
				executionResultItem.DisplayName = FormatDisplayName(ack.StudentName, ack.MachineName);
			}
			executionResultItem.IsSuccess = ack.Success;
			if (ack.Success)
			{
				executionResultItem.StatusText = "✅ 执行成功";
				executionResultItem.StatusBg = "#DCFCE7";
				executionResultItem.StatusFg = "#15803D";
				executionResultItem.DetailMessage = (string.IsNullOrWhiteSpace(ack.Message) ? $"已成功结束 {ack.TerminatedCount} 个进程" : ack.Message);
			}
			else
			{
				executionResultItem.StatusText = "❌ 执行失败";
				executionResultItem.StatusBg = "#FEE2E2";
				executionResultItem.StatusFg = "#B91C1C";
				executionResultItem.DetailMessage = (string.IsNullOrWhiteSpace(ack.Message) ? "关闭失败" : ack.Message);
			}
			RefreshStats();
			ApplyFilter();
		});
	}

	private void RefreshStats()
	{
		int count = _allResults.Count;
		int value = _allResults.Count((ExecutionResultItem r) => !r.IsSuccess.HasValue);
		int num = _allResults.Count((ExecutionResultItem r) => r.IsSuccess == true);
		int num2 = _allResults.Count((ExecutionResultItem r) => r.IsSuccess == false);
		TxtTotalBadge.Text = $"总数 {count}";
		TxtWaitingBadge.Text = $"⏳ 等待中 {value}";
		TxtSuccessBadge.Text = $"✅ 成功 {num}";
		TxtFailedBadge.Text = $"❌ 失败 {num2}";
		MonitorProgressBar.Value = num + num2;
		BtnRetryFailed.Visibility = ((num2 <= 0) ? Visibility.Collapsed : Visibility.Visible);
		if (num2 > 0)
		{
			BtnRetryFailed.Content = $"\ud83d\udd04 仅重试失败设备 ({num2} 台)";
		}
	}

	private void Filter_Changed(object sender, RoutedEventArgs e)
	{
		ApplyFilter();
	}

	private void ApplyFilter()
	{
		_displayedResults.Clear();
		IEnumerable<ExecutionResultItem> enumerable = _allResults;
		RadioButton rbFilterFailed = RbFilterFailed;
		if (rbFilterFailed != null && rbFilterFailed.IsChecked == true)
		{
			enumerable = _allResults.Where((ExecutionResultItem r) => r.IsSuccess == false);
		}
		else
		{
			RadioButton rbFilterSuccess = RbFilterSuccess;
			if (rbFilterSuccess != null && rbFilterSuccess.IsChecked == true)
			{
				enumerable = _allResults.Where((ExecutionResultItem r) => r.IsSuccess == true);
			}
		}
		foreach (ExecutionResultItem item in enumerable)
		{
			_displayedResults.Add(item);
		}
		if (TxtListSummary != null)
		{
			TxtListSummary.Text = $"当前显示 {_displayedResults.Count} / {_allResults.Count} 条记录";
		}
	}

	private async void BtnRetryFailed_Click(object sender, RoutedEventArgs e)
	{
		List<ExecutionResultItem> list = _allResults.Where((ExecutionResultItem r) => r.IsSuccess == false).ToList();
		if (list.Count == 0)
		{
			return;
		}
		List<string> targetClientIds = list.Select((ExecutionResultItem r) => r.ClientId).ToList();
		foreach (ExecutionResultItem item in list)
		{
			item.IsSuccess = null;
			item.StatusText = "⏳ 正在重试...";
			item.StatusBg = "#FEF3C7";
			item.StatusFg = "#D97706";
			item.DetailMessage = "已重新下发指令，等待学生端反馈...";
		}
		RefreshStats();
		ApplyFilter();
		BtnRetryFailed.IsEnabled = false;
		try
		{
			if (_isLastOperationOpen)
			{
				await _vm.OpenAppWithParamsAsync(_lastAppPath, _lastArgs, _lastWindowStyle, targetClientIds);
			}
			else
			{
				await _vm.CloseAppAsync(_lastProcessName, _lastForceKill, targetClientIds);
			}
		}
		finally
		{
			BtnRetryFailed.IsEnabled = true;
		}
	}

	private void BtnBackToConfig_Click(object sender, RoutedEventArgs e)
	{
		MonitorView.Visibility = Visibility.Collapsed;
		ConfigView.Visibility = Visibility.Visible;
	}

	private void BtnCancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = true;
		Close();
	}

}
