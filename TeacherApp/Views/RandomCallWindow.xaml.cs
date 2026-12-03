using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class RandomCallWindow : Window
{
	private readonly MainViewModel _vm;

	private readonly Random _random = new Random();

	private int _currentScope;

	private bool _isRolling;

	private bool _isInitializing = true;

	private RandomCallCandidate? _currentCandidate;

	private bool _hasActionTaken;





























	public RandomCallWindow(MainViewModel vm)
	{
		InitializeComponent();
		_vm = vm;
		_currentScope = vm.RandomCallScope;
		if (_currentScope == 1)
		{
			RbScopeAll.IsChecked = true;
		}
		else if (_currentScope == 2)
		{
			RbScopeNoLeave.IsChecked = true;
		}
		else
		{
			RbScopeOnline.IsChecked = true;
		}
		RefreshScopeCounts();
		_isInitializing = false;
		base.KeyDown += delegate(object s, KeyEventArgs e)
		{
			if (e.Key == Key.Escape && !_isRolling)
			{
				Close();
			}
		};
	}

	private void RefreshScopeCounts()
	{
		List<RandomCallCandidate> list = _vm.BuildRandomCallCandidates(0);
		List<RandomCallCandidate> list2 = _vm.BuildRandomCallCandidates(1);
		List<RandomCallCandidate> list3 = _vm.BuildRandomCallCandidates(2);
		TxtCountOnline.Text = $"{list.Count} 人在线";
		TxtCountAll.Text = $"全班 {list2.Count} 人";
		TxtCountNoLeave.Text = $"应到 {list3.Count} 人";
		UpdateIdleTip();
	}

	private void UpdateIdleTip()
	{
		string value = _currentScope switch
		{
			1 => "在读全班 (查旷课缺勤)", 
			2 => "在读未请假 (排除病假/事假)", 
			_ => "仅在线学生 (课堂互动)", 
		};
		List<RandomCallCandidate> list = _vm.BuildRandomCallCandidates(_currentScope);
		TxtIdleTip.Text = $"当前范围: {value}，共 {list.Count} 名候选学生";
	}

	private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ClickCount == 1 && !_isRolling)
		{
			DragMove();
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRolling)
		{
			Close();
		}
	}

	private void RbScope_Checked(object sender, RoutedEventArgs e)
	{
		if (!_isInitializing)
		{
			if (RbScopeOnline.IsChecked == true)
			{
				_currentScope = 0;
			}
			else if (RbScopeAll.IsChecked == true)
			{
				_currentScope = 1;
			}
			else if (RbScopeNoLeave.IsChecked == true)
			{
				_currentScope = 2;
			}
			_vm.RandomCallScope = _currentScope;
			UpdateIdleTip();
			if (!_isRolling)
			{
				ResetToIdleState();
			}
		}
	}

	private void ResetToIdleState()
	{
		PanelActive.Visibility = Visibility.Collapsed;
		PanelIdle.Visibility = Visibility.Visible;
		GridResultActions.Visibility = Visibility.Collapsed;
		BtnStartRoll.Visibility = Visibility.Visible;
		BtnStartRoll.IsEnabled = true;
		BdFeedbackToast.Visibility = Visibility.Collapsed;
		_hasActionTaken = false;
		_currentCandidate = null;
	}

	private async void BtnStartRoll_Click(object sender, RoutedEventArgs e)
	{
		await StartRollAsync();
	}

	private async void BtnReroll_Click(object sender, RoutedEventArgs e)
	{
		await StartRollAsync();
	}

	private async Task StartRollAsync()
	{
		if (_isRolling)
		{
			return;
		}
		List<RandomCallCandidate> candidates = _vm.BuildRandomCallCandidates(_currentScope);
		if (candidates.Count == 0)
		{
			MessageBox.Show(_currentScope switch
			{
				1 => "当前花名册或设备列表中没有任何在读学生！", 
				2 => "当前范围（在读未请假）没有符合条件的学生！", 
				_ => "当前没有开机在线的学生！\n您可以切换为【在读全班】来抽查旷课与到课情况。", 
			}, "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		_isRolling = true;
		_hasActionTaken = false;
		BdFeedbackToast.Visibility = Visibility.Collapsed;
		PanelIdle.Visibility = Visibility.Collapsed;
		PanelActive.Visibility = Visibility.Visible;
		GridResultActions.Visibility = Visibility.Collapsed;
		BtnStartRoll.Visibility = Visibility.Visible;
		BtnStartRoll.IsEnabled = false;
		BdStatusBadge.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
		BdStatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(252, 211, 77));
		TxtStatusBadge.Text = "正在抽取中...";
		TxtStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
		ImgAvatar.Source = AvatarManager.StudentOtherAvatar;
		int totalFlashes = 22;
		DeviceInfo prevHighlight = null;
		for (int i = 0; i < totalFlashes; i++)
		{
			RandomCallCandidate randomCallCandidate = candidates[_random.Next(candidates.Count)];
			ImgAvatar.Source = randomCallCandidate.Device?.AvatarImage ?? AvatarManager.StudentOtherAvatar;
			TxtRollingName.Text = (string.IsNullOrWhiteSpace(randomCallCandidate.StudentName) ? randomCallCandidate.MachineName : randomCallCandidate.StudentName);
			TxtRollingSub.Text = ((string.IsNullOrWhiteSpace(randomCallCandidate.MachineName) || randomCallCandidate.MachineName == "未分配机器") ? ("学号: " + randomCallCandidate.StudentNumber) : $"机位: {randomCallCandidate.MachineName} ({randomCallCandidate.StudentNumber})");
			TxtStudentId.Text = "学号: " + (string.IsNullOrWhiteSpace(randomCallCandidate.StudentNumber) ? "未分配" : randomCallCandidate.StudentNumber);
			TxtClassName.Text = "班级: " + (string.IsNullOrWhiteSpace(randomCallCandidate.ClassName) ? "未设置" : randomCallCandidate.ClassName);
			TxtMachineName.Text = "机位: " + (string.IsNullOrWhiteSpace(randomCallCandidate.MachineName) ? "未分配" : randomCallCandidate.MachineName);
			if (prevHighlight != null)
			{
				prevHighlight.IsRandomCallHighlighted = false;
			}
			if (randomCallCandidate.Device != null)
			{
				randomCallCandidate.Device.IsRandomCallHighlighted = true;
				prevHighlight = randomCallCandidate.Device;
			}
			await Task.Delay(45 + (int)(240.0 * (double)i / (double)totalFlashes));
		}
		RandomCallCandidate randomCallCandidate2 = (_currentCandidate = candidates[_random.Next(candidates.Count)]);
		if (prevHighlight != null)
		{
			prevHighlight.IsRandomCallHighlighted = false;
		}
		if (randomCallCandidate2.Device != null)
		{
			randomCallCandidate2.Device.IsRandomCallHighlighted = true;
		}
		RenderFinalCandidate(randomCallCandidate2);
		_isRolling = false;
		_vm.OnRandomCallCandidateSelected(randomCallCandidate2, _currentScope);
	}

	private void RenderFinalCandidate(RandomCallCandidate candidate)
	{
		TxtRollingName.Text = (string.IsNullOrWhiteSpace(candidate.StudentName) ? candidate.MachineName : candidate.StudentName);
		TxtStudentId.Text = "学号: " + (string.IsNullOrWhiteSpace(candidate.StudentNumber) ? "未知" : candidate.StudentNumber);
		TxtClassName.Text = "班级: " + (string.IsNullOrWhiteSpace(candidate.ClassName) ? "未设置" : candidate.ClassName);
		TxtMachineName.Text = "机位: " + candidate.MachineName;
		BdStudentId.Visibility = (string.IsNullOrWhiteSpace(candidate.StudentNumber) ? Visibility.Collapsed : Visibility.Visible);
		BdClassName.Visibility = (string.IsNullOrWhiteSpace(candidate.ClassName) ? Visibility.Collapsed : Visibility.Visible);
		BdMachineName.Visibility = ((string.IsNullOrWhiteSpace(candidate.MachineName) || candidate.MachineName == "未分配机器") ? Visibility.Collapsed : Visibility.Visible);
		if (candidate.IsOnline)
		{
			BdStatusBadge.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
			BdStatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
			TxtStatusBadge.Text = "● 开机在线 · 到课正常";
			TxtStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
			ImgAvatar.Source = candidate.Device?.AvatarImage ?? AvatarManager.StudentOtherAvatar;
			BdAvatar.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
			BdAvatar.BorderBrush = new SolidColorBrush(Color.FromRgb(110, 231, 183));
			TxtRollingSub.Text = "在线机位: " + candidate.MachineName;
			TxtRollingSub.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
			BtnMarkAbsent.Visibility = Visibility.Collapsed;
			BtnAward.Visibility = Visibility.Visible;
			BtnAward.Content = "回答加分 (+2)";
			BtnAward.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
		}
		else if (candidate.IsExcused)
		{
			string text = (string.IsNullOrWhiteSpace(candidate.StatusLabel) ? "临时请假" : candidate.StatusLabel);
			BdStatusBadge.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
			BdStatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(252, 211, 77));
			TxtStatusBadge.Text = "● 已请假 (" + text + ")";
			TxtStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14));
			ImgAvatar.Source = AvatarManager.LeaveAvatar;
			BdAvatar.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
			BdAvatar.BorderBrush = new SolidColorBrush(Color.FromRgb(252, 211, 77));
			TxtRollingSub.Text = "学生当前状态: " + text + " (无需到课)";
			TxtRollingSub.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
			BtnMarkAbsent.Visibility = Visibility.Collapsed;
			BtnAward.Visibility = Visibility.Visible;
			BtnAward.Content = "补记加分 (+2)";
			BtnAward.Background = new SolidColorBrush(Color.FromRgb(100, 116, 139));
		}
		else
		{
			BdStatusBadge.Background = new SolidColorBrush(Color.FromRgb(254, 226, 226));
			BdStatusBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(252, 165, 165));
			TxtStatusBadge.Text = "● 未开机 · 疑似缺勤旷课";
			TxtStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
			ImgAvatar.Source = candidate.Device?.AvatarImage ?? AvatarManager.StudentOtherAvatar;
			BdAvatar.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
			BdAvatar.BorderBrush = new SolidColorBrush(Color.FromRgb(252, 165, 165));
			TxtRollingSub.Text = "该同学未发现开机终端，疑似未到课！";
			TxtRollingSub.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
			BtnMarkAbsent.Visibility = Visibility.Visible;
			BtnMarkAbsent.Content = "记旷课 (-10分)";
			BtnMarkAbsent.Background = new SolidColorBrush(Color.FromRgb(239, 68, 68));
			BtnAward.Visibility = Visibility.Visible;
			BtnAward.Content = "到课加分 (+2)";
			BtnAward.Background = new SolidColorBrush(Color.FromRgb(100, 116, 139));
		}
		BtnStartRoll.Visibility = Visibility.Collapsed;
		GridResultActions.Visibility = Visibility.Visible;
	}

	private async void BtnAward_Click(object sender, RoutedEventArgs e)
	{
		if (!_hasActionTaken && _currentCandidate != null)
		{
			_hasActionTaken = true;
			await _vm.ApplyRandomCallScoreDeltaAsync(_currentCandidate, 2, "随机点名积极回答表现");
			BtnAward.Content = "加分成功";
			BtnAward.Background = new SolidColorBrush(Color.FromRgb(5, 150, 105));
			BtnMarkAbsent.Visibility = Visibility.Collapsed;
			BdFeedbackToast.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
			BdFeedbackToast.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
			TxtFeedbackToast.Text = "已成功为 " + _currentCandidate.StudentName + " 增加表现分 +2 分！";
			TxtFeedbackToast.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
			BdFeedbackToast.Visibility = Visibility.Visible;
		}
	}

	private async void BtnMarkAbsent_Click(object sender, RoutedEventArgs e)
	{
		if (!_hasActionTaken && _currentCandidate != null)
		{
			_hasActionTaken = true;
			await _vm.ApplyRandomCallScoreDeltaAsync(_currentCandidate, -10, "随机点名抽查未到课（旷课缺席）");
			BtnMarkAbsent.Content = "已记旷课扣分";
			BtnMarkAbsent.Background = new SolidColorBrush(Color.FromRgb(220, 38, 38));
			BtnAward.Visibility = Visibility.Collapsed;
			BdFeedbackToast.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
			BdFeedbackToast.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 205, 205));
			TxtFeedbackToast.Text = "已将 " + _currentCandidate.StudentName + " 记为缺席旷课并扣除 10 分！";
			TxtFeedbackToast.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
			BdFeedbackToast.Visibility = Visibility.Visible;
		}
	}

}
