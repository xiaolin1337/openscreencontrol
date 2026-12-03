using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using Microsoft.Win32;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class OpenUrlWindow : Window
{
	private readonly MainViewModel? _vm;

	private string _selectedHtmlPath = string.Empty;

	private string _currentSubmissionFilter = "Pending";

	private QuizSubmissionReviewWindow? _fullscreenReviewWindow;

	private const uint CF_UNICODETEXT = 13u;

	private const uint GMEM_MOVEABLE = 2u;

	private bool _isPromptingRetroactiveApprove;































	public bool IsHtmlMode { get; private set; }

	public string Url { get; private set; } = string.Empty;

	public string? HtmlContent { get; private set; }

	public string? CustomWindowTitle { get; private set; }

	public bool AntiCheat { get; private set; } = true;

	public bool IsExamMode { get; private set; }

	public OpenUrlWindow(MainViewModel? vm = null)
	{
		InitializeComponent();
		_vm = vm;
		base.DataContext = _vm;
		base.Loaded += OpenUrlWindow_Loaded;
		base.Closed += OpenUrlWindow_Closed;
	}

	private void OpenUrlWindow_Loaded(object sender, RoutedEventArgs e)
	{
		RefreshQuizList();
		if (_vm != null)
		{
			_vm.ActiveQuizzes.CollectionChanged += OnActiveQuizzesChanged;
			_vm.QuizSubmissions.CollectionChanged += OnQuizSubmissionsChanged;
			_vm.OnQuizSubmissionsStateChanged += OnQuizSubmissionsStateChanged;
		}
		Task.Run(async delegate
		{
			try
			{
				await MainViewModel.FetchQuizPromptSpecAsync(forceRefresh: true);
			}
			catch
			{
			}
		});
	}

	private void OpenUrlWindow_Closed(object? sender, EventArgs e)
	{
		if (_vm != null)
		{
			_vm.ActiveQuizzes.CollectionChanged -= OnActiveQuizzesChanged;
			_vm.QuizSubmissions.CollectionChanged -= OnQuizSubmissionsChanged;
			_vm.OnQuizSubmissionsStateChanged -= OnQuizSubmissionsStateChanged;
		}
	}

	private void OnQuizSubmissionsStateChanged()
	{
		base.Dispatcher.Invoke(RefreshSubmissionView);
	}

	private void OnActiveQuizzesChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_vm != null)
			{
				EmptyHistoryText.Visibility = ((_vm.ActiveQuizzes.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			}
		});
	}

	private void OnQuizSubmissionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		base.Dispatcher.Invoke(delegate
		{
			RefreshSubmissionView();
		});
	}

	private void RefreshQuizList()
	{
		if (_vm != null)
		{
			QuizItemsControl.ItemsSource = _vm.ActiveQuizzes;
			EmptyHistoryText.Visibility = ((_vm.ActiveQuizzes.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			RefreshSubmissionView();
		}
	}

	private void RefreshSubmissionView()
	{
		if (_vm != null && QuizSubmissionsControl != null)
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
			string currentSubmissionFilter = _currentSubmissionFilter;
			IEnumerable<QuizSubmissionItem> source = ((currentSubmissionFilter == "Pending") ? quizSubmissions.Where((QuizSubmissionItem s) => s.IsPending) : ((!(currentSubmissionFilter == "Approved")) ? quizSubmissions : quizSubmissions.Where((QuizSubmissionItem s) => s.IsApproved)));
			List<QuizSubmissionItem> list = source.ToList();
			QuizSubmissionsControl.ItemsSource = list;
			EmptySubmissionsText.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			if (ChkSelectAllSubmissions != null && num == 0)
			{
				ChkSelectAllSubmissions.IsChecked = false;
			}
		}
	}

	private void SubmissionFilter_Changed(object sender, RoutedEventArgs e)
	{
		RadioButton rbFilterPending = RbFilterPending;
		if (rbFilterPending != null && rbFilterPending.IsChecked == true)
		{
			_currentSubmissionFilter = "Pending";
		}
		else
		{
			RadioButton rbFilterApproved = RbFilterApproved;
			if (rbFilterApproved != null && rbFilterApproved.IsChecked == true)
			{
				_currentSubmissionFilter = "Approved";
			}
			else
			{
				_currentSubmissionFilter = "All";
			}
		}
		RefreshSubmissionView();
	}

	private void SelectAllSubmissions_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
		bool valueOrDefault = ChkSelectAllSubmissions.IsChecked == true;
		foreach (QuizSubmissionItem item in _vm.QuizSubmissions.Where((QuizSubmissionItem s) => s.IsPending))
		{
			item.IsSelected = valueOrDefault;
		}
	}

	private async void RemindUnsubmitted_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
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

	private void OpenFullscreenReview_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
		if (_fullscreenReviewWindow != null && _fullscreenReviewWindow.IsLoaded)
		{
			if (_fullscreenReviewWindow.WindowState == WindowState.Minimized)
			{
				_fullscreenReviewWindow.WindowState = WindowState.Maximized;
			}
			_fullscreenReviewWindow.Activate();
			return;
		}
		_fullscreenReviewWindow = new QuizSubmissionReviewWindow(_vm)
		{
			Owner = this
		};
		_fullscreenReviewWindow.Closed += delegate
		{
			_fullscreenReviewWindow = null;
			RefreshSubmissionView();
		};
		_fullscreenReviewWindow.Show();
	}

	private async void BatchApprove_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
		List<QuizSubmissionItem> list = _vm.QuizSubmissions.Where((QuizSubmissionItem s) => s.IsPending && s.IsSelected).ToList();
		if (list.Count == 0)
		{
			MessageBox.Show("请先勾选需要放行的学生！\n\n提示：您可以直接点击左侧【全选】框一键勾选当前待核验的学生。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		IEnumerable<string> values = from s in list.Take(15)
			select $"• {s.StudentName} ({(s.HasScore ? s.ScoreDisplay : "未评判")})";
		string text = string.Join("\n", values);
		if (list.Count > 15)
		{
			text += $"\n...等共 {list.Count} 名学生";
		}
		if (MessageBox.Show($"确定批量放行以下 {list.Count} 名学生并解除全屏限制吗？\n\n{text}\n\n\ud83d\udca1 提示：若误放，可切至「已放行」标签随时秒级撤回重新锁定。", "确认批量放行", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			int value = await _vm.BatchApproveQuizCheckAsync(list);
			if (ChkSelectAllSubmissions != null)
			{
				ChkSelectAllSubmissions.IsChecked = false;
			}
			RefreshSubmissionView();
			MessageBox.Show($"已成功批量放行 {value} 名学生的交卷申请并解除全屏！", "批量放行成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

	private void Thumbnail_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { Tag: QuizSubmissionItem { SnapshotImage: not null } tag })
		{
			TxtSnapshotPreviewTitle.Text = $"\ud83d\udcf7 {tag.StudentName} 的交卷屏幕快照 ({tag.MachineName}) - 得分: {tag.ScoreDisplay} - 提交时间: {tag.SubmitTimeDisplay}";
			ImgSnapshotPreview.Source = tag.SnapshotImage;
			SnapshotPreviewOverlay.Visibility = Visibility.Visible;
		}
	}

	private void CloseSnapshotPreview_Click(object sender, RoutedEventArgs e)
	{
		SnapshotPreviewOverlay.Visibility = Visibility.Collapsed;
	}

	private void PreventOverlayClose_MouseDown(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
	}

	private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (MainTabControl.SelectedItem == ManageTab)
		{
			SubmitButton.Visibility = Visibility.Collapsed;
			RefreshQuizList();
		}
		else if (MainTabControl.SelectedItem == SettingsTab)
		{
			SubmitButton.Visibility = Visibility.Collapsed;
		}
		else
		{
			SubmitButton.Visibility = Visibility.Visible;
			SubmitButton.Content = "\ud83d\ude80 立即下发";
		}
	}

	private void BrowseHtmlFile_Click(object sender, RoutedEventArgs e)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "选择要下发的 HTML 随堂练习文件",
			Filter = "HTML 文件 (*.html;*.htm)|*.html;*.htm|所有文件 (*.*)|*.*",
			CheckFileExists = true
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return;
		}
		try
		{
			_selectedHtmlPath = openFileDialog.FileName;
			HtmlFilePathTextBox.Text = _selectedHtmlPath;
			FileInfo fileInfo = new FileInfo(_selectedHtmlPath);
			if (fileInfo.Length > 10485760)
			{
				MessageBox.Show("HTML 文件大小不能超过 10 MB", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			HtmlContent = File.ReadAllText(_selectedHtmlPath, Encoding.UTF8);
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(_selectedHtmlPath);
			if (string.IsNullOrWhiteSpace(WindowTitleTextBox.Text) || WindowTitleTextBox.Text == "随堂练习")
			{
				WindowTitleTextBox.Text = fileNameWithoutExtension;
			}
			double value = Math.Round((double)fileInfo.Length / 1024.0, 1);
			HtmlFileSummaryText.Text = $"✅ 已就绪: {fileInfo.Name} ({value} KB)";
			string text = HtmlContent.Trim();
			if (text.Length > 80)
			{
				text = text.Substring(0, 80) + "...";
			}
			HtmlPreviewSnippetText.Text = "预览: " + text.Replace("\r", " ").Replace("\n", " ");
			HtmlInfoCard.Visibility = Visibility.Visible;
		}
		catch (Exception ex)
		{
			MessageBox.Show("读取 HTML 文件失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void CopyQuizPrompt_Click(object sender, RoutedEventArgs e)
	{
		CopyQuizPromptWithRetry(this);
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool OpenClipboard(nint hWndNewOwner);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool CloseClipboard();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool EmptyClipboard();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetClipboardData(uint uFormat, nint hMem);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint GlobalAlloc(uint uFlags, nuint dwBytes);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint GlobalLock(nint hMem);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalUnlock(nint hMem);

	private static bool TrySetClipboardTextNative(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		for (int i = 0; i < 5; i++)
		{
			if (OpenClipboard(IntPtr.Zero))
			{
				try
				{
					EmptyClipboard();
					nuint dwBytes = (nuint)((text.Length + 1) * 2);
					nint num = GlobalAlloc(2u, dwBytes);
					if (num != IntPtr.Zero)
					{
						nint num2 = GlobalLock(num);
						if (num2 != IntPtr.Zero)
						{
							try
							{
								Marshal.Copy(text.ToCharArray(), 0, num2, text.Length);
								Marshal.WriteInt16(num2, text.Length * 2, 0);
							}
							finally
							{
								GlobalUnlock(num);
							}
							if (SetClipboardData(13u, num) != IntPtr.Zero)
							{
								return true;
							}
						}
					}
				}
				catch
				{
				}
				finally
				{
					CloseClipboard();
				}
			}
			Thread.Sleep(40);
		}
		return false;
	}

	public static void CopyQuizPromptWithRetry(Window owner)
	{
		if (!MainViewModel.HasLoadedQuizPromptSpec)
		{
			try
			{
				Task<string> task = MainViewModel.FetchQuizPromptSpecAsync();
				if (!task.IsCompleted)
				{
					task.Wait(400);
				}
			}
			catch
			{
			}
		}
		string classQuizPromptSpec = MainViewModel.ClassQuizPromptSpec;
		bool flag = TrySetClipboardTextNative(classQuizPromptSpec);
		if (!flag)
		{
			for (int i = 0; i < 3; i++)
			{
				try
				{
					Clipboard.SetDataObject(classQuizPromptSpec, copy: true);
					flag = true;
				}
				catch
				{
					Thread.Sleep(60);
					continue;
				}
				break;
			}
		}
		if (!flag)
		{
			try
			{
				if (Clipboard.ContainsText())
				{
					string text = Clipboard.GetText();
					if (text != null && text.Contains("ClassQuiz"))
					{
						flag = true;
					}
				}
			}
			catch
			{
			}
		}
		if (flag)
		{
			string messageBoxText = (MainViewModel.IsCustomPromptSpec ? "已成功复制本校专属随堂练习出题提示词！\n（已从局域网中心服务器实时同步）\n\n请把它粘贴到出题提示词中发送给 AI 生成题目页面。" : "已成功复制对接提示词！\n\n请把它粘贴到出题提示词中发送给 AI 生成题目页面。");
			MessageBox.Show(owner, messageBoxText, "已复制到剪贴板", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		else
		{
			ShowPromptManualCopyDialog(owner, classQuizPromptSpec, "剪贴板被系统其他程序占用");
		}
	}

	private static void ShowPromptManualCopyDialog(Window owner, string text, string? reason)
	{
		TextBox box = new TextBox
		{
			Text = text,
			IsReadOnly = true,
			TextWrapping = TextWrapping.Wrap,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			FontSize = 12.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		};
		TextBlock element = new TextBlock
		{
			Text = "自动复制失败（" + reason + "）。请在下面的文本框中按 Ctrl+A 全选，再按 Ctrl+C 手动复制：",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0
		};
		Button button = new Button
		{
			Content = "关闭",
			Width = 80.0,
			Padding = new Thickness(0.0, 5.0, 0.0, 5.0),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(14.0)
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid.SetRow(element, 0);
		Grid.SetRow(box, 1);
		Grid.SetRow(button, 2);
		grid.Children.Add(element);
		grid.Children.Add(box);
		grid.Children.Add(button);
		Window win = new Window
		{
			Title = "复制出题提示词",
			Width = 640.0,
			Height = 460.0,
			Owner = owner,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Content = grid
		};
		button.Click += delegate
		{
			win.Close();
		};
		win.Loaded += delegate
		{
			box.Focus();
			box.SelectAll();
		};
		win.ShowDialog();
	}

	private void OpenQuizBoard_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ActiveQuizItem tag } && _vm != null)
		{
			QuizBoardWindow quizBoardWindow = new QuizBoardWindow(_vm, tag.QuizId, tag.Title);
			quizBoardWindow.Show();
			quizBoardWindow.Activate();
		}
	}

	private async void CloseQuizItem_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ActiveQuizItem tag } && _vm != null)
		{
			string value = (tag.IsExamMode ? "在线考试" : "随堂练习");
			if (MessageBox.Show($"确定要收回并关闭学生端的「{tag.Title}」吗？\n收回后学生端的{value}窗口将自动关闭。", "确认收回", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				await _vm.CloseQuizAsync(tag);
			}
		}
	}

	private async void CloseAllQuizzes_Click(object sender, RoutedEventArgs e)
	{
		if (_vm != null && MessageBox.Show("确定要强制收回并关闭全班所有学生机上的做题与全屏考试窗口吗？\n\n该操作会立即向全班广播强行关闭命令，解除所有学生机的全屏锁定并恢复桌面。", "一键收回全班试卷", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
		{
			await _vm.CloseAllActiveQuizzesAsync();
		}
	}

	private async void ResumeQuizItem_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ActiveQuizItem tag } && _vm != null)
		{
			string value = (tag.IsExamMode ? "在线考试" : "随堂练习");
			if (MessageBox.Show($"确定要恢复并重新向学生端下发「{tag.Title}」吗？\n恢复后学生端将重新打开该{value}做题窗口。", "确认恢复下发", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				await _vm.ResumeQuizAsync(tag);
			}
		}
	}

	private async void ExamModeCheckBox_Click(object sender, RoutedEventArgs e)
	{
		if (sender is CheckBox { Tag: ActiveQuizItem tag } checkBox && _vm != null)
		{
			tag.IsExamMode = checkBox.IsChecked == true;
			if (tag.IsActive)
			{
				await _vm.UpdateQuizExamModeAsync(tag);
			}
			else
			{
				_vm.SaveActiveQuizzesToFile();
			}
		}
	}

	private async void LeaderboardCheckBox_Click(object sender, RoutedEventArgs e)
	{
		if (sender is CheckBox { Tag: ActiveQuizItem tag } checkBox && _vm != null)
		{
			tag.EnableLeaderboard = checkBox.IsChecked == true;
			if (tag.IsActive)
			{
				await _vm.UpdateQuizLeaderboardAsync(tag);
			}
			else
			{
				_vm.SaveActiveQuizzesToFile();
			}
		}
	}

	private async void AutoApproveCheckBox_Click(object sender, RoutedEventArgs e)
	{
		if (sender is CheckBox { Tag: ActiveQuizItem tag } checkBox && _vm != null)
		{
			tag.AutoApproveEnabled = checkBox.IsChecked == true;
			_vm.SaveActiveQuizzesToFile();
			if (tag.AutoApproveEnabled)
			{
				await PromptRetroactiveAutoApproveAsync(tag);
			}
		}
	}

	private async void AutoApproveThreshold_LostFocus(object sender, RoutedEventArgs e)
	{
		await CommitAutoApproveThresholdAsync(sender as TextBox);
	}

	private async void AutoApproveThreshold_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			await CommitAutoApproveThresholdAsync(sender as TextBox);
			Keyboard.ClearFocus();
		}
	}

	private async Task CommitAutoApproveThresholdAsync(TextBox? tb)
	{
		if (tb == null || !(tb.Tag is ActiveQuizItem activeQuizItem) || _vm == null)
		{
			return;
		}
		int autoApproveScoreThreshold = activeQuizItem.AutoApproveScoreThreshold;
		bool flag = false;
		if (int.TryParse(tb.Text.Trim(), out var result))
		{
			result = Math.Clamp(result, 1, 10000);
			if (result != autoApproveScoreThreshold)
			{
				activeQuizItem.AutoApproveScoreThreshold = result;
				flag = true;
			}
			tb.Text = result.ToString();
		}
		else
		{
			tb.Text = activeQuizItem.AutoApproveScoreThreshold.ToString();
		}
		_vm.SaveActiveQuizzesToFile();
		if (flag && activeQuizItem.AutoApproveEnabled)
		{
			await PromptRetroactiveAutoApproveAsync(activeQuizItem);
		}
	}

	private async Task PromptRetroactiveAutoApproveAsync(ActiveQuizItem quiz)
	{
		if (_vm == null || _isPromptingRetroactiveApprove)
		{
			return;
		}
		List<QuizSubmissionItem> eligiblePendingSubmissionsForAutoApprove = _vm.GetEligiblePendingSubmissionsForAutoApprove(quiz);
		if (eligiblePendingSubmissionsForAutoApprove.Count == 0)
		{
			return;
		}
		_isPromptingRetroactiveApprove = true;
		try
		{
			IEnumerable<string> values = from s in eligiblePendingSubmissionsForAutoApprove.Take(15)
				select $"• {s.StudentName} ({s.ScoreDisplay})";
			string text = string.Join("\n", values);
			if (eligiblePendingSubmissionsForAutoApprove.Count > 15)
			{
				text += $"\n...等共 {eligiblePendingSubmissionsForAutoApprove.Count} 名学生";
			}
			if (MessageBox.Show(this, $"当前「待核验」列表中已有 {eligiblePendingSubmissionsForAutoApprove.Count} 名学生经看板核验达到 ≥{quiz.AutoApproveScoreThreshold} 分：\n\n{text}\n\n是否立即一并自动放行解除全屏？", "发现已达标待核验学生", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				await _vm.BatchApproveQuizCheckAsync(eligiblePendingSubmissionsForAutoApprove, "approve_normal", isAuto: true);
				RefreshSubmissionView();
			}
		}
		finally
		{
			_isPromptingRetroactiveApprove = false;
		}
	}

	private void DeleteQuizItem_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: ActiveQuizItem tag } && _vm != null && MessageBox.Show("确定要从历史记录中移除「" + tag.Title + "」吗？", "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			_vm.ActiveQuizzes.Remove(tag);
			_vm.SaveActiveQuizzesToFile();
		}
	}

	private void ClearResolvedSubmissions_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
		List<QuizSubmissionItem> list = _vm.QuizSubmissions.Where((QuizSubmissionItem s) => !s.IsPending).ToList();
		if (list.Count == 0)
		{
			MessageBox.Show("当前没有已放行或已驳回的记录需要清理。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		else
		{
			if (MessageBox.Show($"确定要清理 {list.Count} 条已放行/已驳回的交卷记录吗？", "清理核验记录", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
			{
				return;
			}
			foreach (QuizSubmissionItem item in list)
			{
				_vm.QuizSubmissions.Remove(item);
			}
			_vm.SaveQuizSubmissionsToFile();
			RefreshSubmissionView();
		}
	}

	private void WatchStudentScreen_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null)
		{
			_vm.WatchQuizStudentScreen(tag);
		}
	}

	private async void ApproveQuizCheck_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null)
		{
			await _vm.ApproveQuizCheckAsync(tag);
			RefreshSubmissionView();
		}
	}

	private async void RelockExamQuiz_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null && MessageBox.Show("确定要撤回放行，将学生「" + tag.StudentName + "」重新强制全屏锁定考试吗？\n学生端将秒级重新恢复强制全屏与防作弊沙盒！", "确认撤回放行", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
		{
			await _vm.RelockExamQuizAsync(tag);
			RefreshSubmissionView();
		}
	}

	private async void RejectQuizCheck_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null)
		{
			InputDialog inputDialog = new InputDialog("驳回交卷申请", "请输入驳回学生「" + tag.StudentName + "」交卷申请的原因：", "作答尚未完整，请认真检查后再申请交卷。")
			{
				Owner = this
			};
			if (inputDialog.ShowDialog() == true)
			{
				string reason = (string.IsNullOrWhiteSpace(inputDialog.InputText) ? "作答尚未完整，请认真检查后再申请交卷。" : inputDialog.InputText.Trim());
				await _vm.RejectQuizCheckAsync(tag, reason);
				RefreshSubmissionView();
			}
		}
	}

	private async void Submit_Click(object sender, RoutedEventArgs e)
	{
		if (_vm == null)
		{
			return;
		}
		if (MainTabControl.SelectedItem == HtmlTab)
		{
			if (string.IsNullOrWhiteSpace(HtmlContent))
			{
				MessageBox.Show("请先选择一个有效的 HTML 文件！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			string title = (string.IsNullOrWhiteSpace(WindowTitleTextBox.Text) ? "随堂练习" : WindowTitleTextBox.Text.Trim());
			bool antiCheat = true;
			bool valueOrDefault = HtmlExamModeCheckBox.IsChecked == true;
			bool enableLeaderboard = EnableLeaderboardCheckBox.IsChecked ?? true;
			SubmitButton.IsEnabled = false;
			try
			{
				string text = await _vm.SendHtmlQuizAsync(HtmlContent, title, antiCheat, valueOrDefault, enableLeaderboard);
				MainTabControl.SelectedItem = ManageTab;
				RefreshQuizList();
				if (!string.IsNullOrEmpty(text) && enableLeaderboard)
				{
					QuizBoardWindow quizBoardWindow = new QuizBoardWindow(_vm, text, title);
					quizBoardWindow.Show();
					quizBoardWindow.Activate();
				}
			}
			finally
			{
				SubmitButton.IsEnabled = true;
			}
		}
		else
		{
			if (MainTabControl.SelectedItem != UrlTab)
			{
				return;
			}
			string text2 = UrlTextBox.Text.Trim();
			if (!string.IsNullOrWhiteSpace(text2) && !(text2 == "https://") && !(text2 == "http://"))
			{
				string windowTitle = (string.IsNullOrWhiteSpace(UrlWindowTitleTextBox.Text) ? "在线考试" : UrlWindowTitleTextBox.Text.Trim());
				bool valueOrDefault2 = UrlExamModeCheckBox.IsChecked == true;
				SubmitButton.IsEnabled = false;
				try
				{
					if (valueOrDefault2)
					{
						await _vm.SendExamUrlAsync(text2, windowTitle, antiCheat: true, isExamMode: true);
					}
					else
					{
						_vm.OpenUrlText = text2;
						await _vm.OpenUrlCommand.ExecuteAsync(null);
					}
					MainTabControl.SelectedItem = ManageTab;
					RefreshQuizList();
					return;
				}
				finally
				{
					SubmitButton.IsEnabled = true;
				}
			}
			MessageBox.Show("请输入有效的网页地址！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

}
