using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class QuizSubmissionReviewWindow : Window
{
	private readonly MainViewModel _vm;

	private string _currentFilter = "Pending";

	private int _columns = 3;















	public QuizSubmissionReviewWindow(MainViewModel vm)
	{
		InitializeComponent();
		_vm = vm;
		_vm.QuizSubmissions.CollectionChanged += OnSubmissionsChanged;
		_vm.OnQuizSubmissionsStateChanged += OnSubmissionsStateChanged;
		base.Closed += OnWindowClosed;
		base.Loaded += delegate
		{
			ApplyGridColumns();
			RefreshView();
		};
	}

	private void OnWindowClosed(object? sender, EventArgs e)
	{
		_vm.QuizSubmissions.CollectionChanged -= OnSubmissionsChanged;
		_vm.OnQuizSubmissionsStateChanged -= OnSubmissionsStateChanged;
	}

	private void OnSubmissionsStateChanged()
	{
		base.Dispatcher.Invoke(RefreshView);
	}

	private void OnSubmissionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		base.Dispatcher.Invoke(RefreshView);
	}

	private void RefreshView()
	{
		if (ReviewItemsControl != null)
		{
			ObservableCollection<QuizSubmissionItem> quizSubmissions = _vm.QuizSubmissions;
			int num = quizSubmissions.Count((QuizSubmissionItem s) => s.IsPending);
			int value = quizSubmissions.Count((QuizSubmissionItem s) => s.IsApproved);
			int count = quizSubmissions.Count;
			if (RbFilterPending != null)
			{
				RbFilterPending.Content = $"⏳ 待核验 ({num})";
			}
			if (RbFilterApproved != null)
			{
				RbFilterApproved.Content = $"\ud83d\udd13 已放行 ({value})";
			}
			if (RbFilterAll != null)
			{
				RbFilterAll.Content = $"全部 ({count})";
			}
			string currentFilter = _currentFilter;
			IEnumerable<QuizSubmissionItem> source = ((currentFilter == "Pending") ? quizSubmissions.Where((QuizSubmissionItem s) => s.IsPending) : ((!(currentFilter == "Approved")) ? quizSubmissions : quizSubmissions.Where((QuizSubmissionItem s) => s.IsApproved)));
			List<QuizSubmissionItem> list = source.ToList();
			ReviewItemsControl.ItemsSource = list;
			EmptyStateText.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			if (ChkSelectAll != null && num == 0)
			{
				ChkSelectAll.IsChecked = false;
			}
			UpdateSelectedCount();
			base.Dispatcher.BeginInvoke(new Action(ApplyGridColumns), DispatcherPriority.Loaded);
		}
	}

	private void UpdateSelectedCount()
	{
		if (BtnBatchApprove != null)
		{
			int num = _vm.QuizSubmissions.Count((QuizSubmissionItem s) => s.IsPending && s.IsSelected);
			BtnBatchApprove.Content = ((num > 0) ? $"\ud83d\udd13 批量放行所选 ({num}人)" : "\ud83d\udd13 批量放行所选");
		}
	}

	private void CardHeader_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if ((!(e.OriginalSource is DependencyObject child) || FindVisualParent<CheckBox>(child) == null) && sender is FrameworkElement { Tag: QuizSubmissionItem { IsPending: not false } tag })
		{
			tag.IsSelected = !tag.IsSelected;
			UpdateSelectedCount();
			e.Handled = true;
		}
	}

	private void CardCheckBox_Click(object sender, RoutedEventArgs e)
	{
		UpdateSelectedCount();
	}

	private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
	{
		while (child != null)
		{
			if (child is T result)
			{
				return result;
			}
			child = VisualTreeHelper.GetParent(child);
		}
		return null;
	}

	private void ApplyGridColumns()
	{
		UniformGrid uniformGrid = FindVisualChild<UniformGrid>(ReviewItemsControl);
		if (uniformGrid != null)
		{
			uniformGrid.Columns = _columns;
		}
	}

	private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
	{
		if (parent == null)
		{
			return null;
		}
		int childrenCount = VisualTreeHelper.GetChildrenCount(parent);
		for (int i = 0; i < childrenCount; i++)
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

	private void GridCols_Changed(object sender, RoutedEventArgs e)
	{
		RadioButton rbCols = RbCols2;
		if (rbCols != null && rbCols.IsChecked == true)
		{
			_columns = 2;
		}
		else
		{
			RadioButton rbCols2 = RbCols4;
			if (rbCols2 != null && rbCols2.IsChecked == true)
			{
				_columns = 4;
			}
			else
			{
				_columns = 3;
			}
		}
		ApplyGridColumns();
	}

	private void Filter_Changed(object sender, RoutedEventArgs e)
	{
		RadioButton rbFilterPending = RbFilterPending;
		if (rbFilterPending != null && rbFilterPending.IsChecked == true)
		{
			_currentFilter = "Pending";
		}
		else
		{
			RadioButton rbFilterApproved = RbFilterApproved;
			if (rbFilterApproved != null && rbFilterApproved.IsChecked == true)
			{
				_currentFilter = "Approved";
			}
			else
			{
				_currentFilter = "All";
			}
		}
		RefreshView();
	}

	private void SelectAll_Click(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = ChkSelectAll.IsChecked == true;
		foreach (QuizSubmissionItem item in _vm.QuizSubmissions.Where((QuizSubmissionItem s) => s.IsPending))
		{
			item.IsSelected = valueOrDefault;
		}
		UpdateSelectedCount();
	}

	private async void RemindUnsubmitted_Click(object sender, RoutedEventArgs e)
	{
		List<DeviceInfo> unsubmittedQuizStudents = _vm.GetUnsubmittedQuizStudents();
		if (unsubmittedQuizStudents.Count == 0)
		{
			MessageBox.Show(this, "当前没有进行中的练习，或所有在线学生均已提交交卷！", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		string text = string.Join("、", from d in unsubmittedQuizStudents.Take(10)
			select d.DisplayName);
		if (unsubmittedQuizStudents.Count > 10)
		{
			text += $" 等共 {unsubmittedQuizStudents.Count} 人";
		}
		InputDialog inputDialog = new InputDialog($"\ud83d\udce2 一键催交未交卷 ({unsubmittedQuizStudents.Count} 人)", "将向以下尚未交卷的在线学生发送收卷提醒：\n" + text + "\n\n请输入提醒内容：", "距离收卷时间不多了，请抓紧检查并点击提交交卷！")
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() == true)
		{
			int value = await _vm.RemindUnsubmittedQuizStudentsAsync(unsubmittedQuizStudents, inputDialog.InputText);
			MessageBox.Show(this, $"已向 {value} 名未交卷学生发送收卷提醒！", "催交提醒已发送", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private async void BatchApprove_Click(object sender, RoutedEventArgs e)
	{
		List<QuizSubmissionItem> list = _vm.QuizSubmissions.Where((QuizSubmissionItem s) => s.IsPending && s.IsSelected).ToList();
		if (list.Count == 0)
		{
			MessageBox.Show(this, "请先点击学生卡片顶部的标题栏勾选需要放行的学生！\n\n提示：也可以点击左上角【全选待核验】。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		IEnumerable<string> values = from s in list.Take(15)
			select $"• {s.StudentName} ({(s.HasScore ? s.ScoreDisplay : "未评判")})";
		string text = string.Join("\n", values);
		if (list.Count > 15)
		{
			text += $"\n...等共 {list.Count} 名学生";
		}
		if (MessageBox.Show(this, $"确定批量放行以下 {list.Count} 名学生并解除全屏限制吗？\n\n{text}\n\n\ud83d\udca1 提示：若误放，可切至「已放行」标签随时秒级撤回重新锁定。", "确认批量放行", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			int value = await _vm.BatchApproveQuizCheckAsync(list);
			if (ChkSelectAll != null)
			{
				ChkSelectAll.IsChecked = false;
			}
			RefreshView();
			MessageBox.Show(this, $"已成功批量放行 {value} 名学生的交卷申请并解除全屏！", "批量放行成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private void WatchStudentScreen_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag })
		{
			_vm.WatchQuizStudentScreen(tag);
		}
	}

	private async void ApproveQuizCheck_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag })
		{
			await _vm.ApproveQuizCheckAsync(tag);
			RefreshView();
		}
	}

	private async void RelockExamQuiz_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && MessageBox.Show(this, "确定要撤回放行，将学生「" + tag.StudentName + "」重新强制全屏锁定考试吗？", "确认撤回放行", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
		{
			await _vm.RelockExamQuizAsync(tag);
			RefreshView();
		}
	}

	private async void RejectQuizCheck_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag })
		{
			InputDialog inputDialog = new InputDialog("驳回交卷申请", "请输入驳回学生「" + tag.StudentName + "」交卷申请的原因：", "作答尚未完整，请认真检查后再申请交卷。")
			{
				Owner = this
			};
			if (inputDialog.ShowDialog() == true)
			{
				string reason = (string.IsNullOrWhiteSpace(inputDialog.InputText) ? "作答尚未完整，请认真检查后再申请交卷。" : inputDialog.InputText.Trim());
				await _vm.RejectQuizCheckAsync(tag, reason);
				RefreshView();
			}
		}
	}

	private void Thumbnail_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { Tag: QuizSubmissionItem { SnapshotImage: not null } tag })
		{
			TxtOverlayTitle.Text = $"\ud83d\udcf7 {tag.StudentName} 的交卷屏幕快照 ({tag.MachineName}) - 得分: {tag.ScoreDisplay} - 提交时间: {tag.SubmitTimeDisplay}";
			ImgOverlayPreview.Source = tag.SnapshotImage;
			SnapshotOverlay.Visibility = Visibility.Visible;
		}
	}

	private void CloseSnapshotOverlay_Click(object sender, RoutedEventArgs e)
	{
		SnapshotOverlay.Visibility = Visibility.Collapsed;
	}

	private void PreventOverlayClose_MouseDown(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
	}

	private void CloseWindow_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			if (SnapshotOverlay.Visibility == Visibility.Visible)
			{
				SnapshotOverlay.Visibility = Visibility.Collapsed;
			}
			else
			{
				Close();
			}
		}
	}

}
