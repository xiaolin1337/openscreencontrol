using System;
using System.CodeDom.Compiler;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class OpenUrlWindow : Window
{
	private readonly MainViewModel? _vm;

	private string _selectedHtmlPath = string.Empty;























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
		}
	}

	private void OpenUrlWindow_Closed(object? sender, EventArgs e)
	{
		if (_vm != null)
		{
			_vm.ActiveQuizzes.CollectionChanged -= OnActiveQuizzesChanged;
			_vm.QuizSubmissions.CollectionChanged -= OnQuizSubmissionsChanged;
		}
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
			if (_vm != null)
			{
				EmptySubmissionsText.Visibility = ((_vm.QuizSubmissions.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			}
		});
	}

	private void RefreshQuizList()
	{
		if (_vm != null)
		{
			QuizItemsControl.ItemsSource = _vm.ActiveQuizzes;
			EmptyHistoryText.Visibility = ((_vm.ActiveQuizzes.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			QuizSubmissionsControl.ItemsSource = _vm.QuizSubmissions;
			EmptySubmissionsText.Visibility = ((_vm.QuizSubmissions.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		}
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
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null && MessageBox.Show("确定同意学生「" + tag.StudentName + "」的交卷申请并解除强制全屏吗？\n放行后学生端将降级为普通自由窗口，可自由操作电脑。\n\n\ud83d\udca1 提示：若误点放行，您可随时在列表点击【撤回放行】秒级重新全屏锁定！", "确认交卷放行", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			await _vm.ApproveQuizCheckAsync(tag);
		}
	}

	private async void RelockExamQuiz_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: QuizSubmissionItem tag } && _vm != null && MessageBox.Show("确定要撤回放行，将学生「" + tag.StudentName + "」重新强制全屏锁定考试吗？\n学生端将秒级重新恢复强制全屏与防作弊沙盒！", "确认撤回放行", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
		{
			await _vm.RelockExamQuizAsync(tag);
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
			if (!string.IsNullOrWhiteSpace(HtmlContent))
			{
				string windowTitle = (string.IsNullOrWhiteSpace(WindowTitleTextBox.Text) ? "随堂练习" : WindowTitleTextBox.Text.Trim());
				bool antiCheat = AntiCheatCheckBox.IsChecked ?? true;
				bool valueOrDefault = HtmlExamModeCheckBox.IsChecked == true;
				SubmitButton.IsEnabled = false;
				try
				{
					await _vm.SendHtmlQuizAsync(HtmlContent, windowTitle, antiCheat, valueOrDefault);
					MainTabControl.SelectedItem = ManageTab;
					RefreshQuizList();
					return;
				}
				finally
				{
					SubmitButton.IsEnabled = true;
				}
			}
			MessageBox.Show("请先选择一个有效的 HTML 文件！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else
		{
			if (MainTabControl.SelectedItem != UrlTab)
			{
				return;
			}
			string text = UrlTextBox.Text.Trim();
			if (!string.IsNullOrWhiteSpace(text) && !(text == "https://") && !(text == "http://"))
			{
				string windowTitle2 = (string.IsNullOrWhiteSpace(UrlWindowTitleTextBox.Text) ? "在线考试" : UrlWindowTitleTextBox.Text.Trim());
				bool valueOrDefault2 = UrlExamModeCheckBox.IsChecked == true;
				SubmitButton.IsEnabled = false;
				try
				{
					if (valueOrDefault2)
					{
						await _vm.SendExamUrlAsync(text, windowTitle2, antiCheat: true, isExamMode: true);
					}
					else
					{
						_vm.OpenUrlText = text;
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
