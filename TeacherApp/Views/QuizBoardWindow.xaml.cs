using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class QuizBoardWindow : Window
{
	private readonly MainViewModel _vm;

	private readonly QuizBoard _board;

	private readonly DispatcherTimer _refreshTimer;









	public QuizBoardWindow(MainViewModel vm, string quizId, string title)
	{
		InitializeComponent();
		_vm = vm;
		_board = _vm.GetOrCreateQuizBoard(quizId, title);
		BoardTitleText.Text = "\ud83d\udcca " + _board.Title + " · 进度看板";
		EntriesControl.ItemsSource = _board.Entries;
		StatsControl.ItemsSource = _board.QuestionStats;
		_board.Entries.CollectionChanged += OnBoardChanged;
		_board.QuestionStats.CollectionChanged += OnBoardChanged;
		_refreshTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_refreshTimer.Tick += delegate
		{
			RefreshSummary();
		};
		_refreshTimer.Start();
		base.Closed += delegate
		{
			_refreshTimer.Stop();
			_board.Entries.CollectionChanged -= OnBoardChanged;
			_board.QuestionStats.CollectionChanged -= OnBoardChanged;
		};
		RefreshSummary();
	}

	private void OnBoardChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		RefreshSummary();
	}

	private void RefreshSummary()
	{
		int count = _board.Entries.Count;
		int num = _board.Entries.Count((QuizBoardEntry x) => x.IsFinished);
		int num2 = _board.Entries.Count((QuizBoardEntry x) => x.IsSuspicious);
		BoardSummaryText.Text = $"共 {count} 人上报 · 已完成 {num} 人 · 作答中 {count - num} 人" + ((num2 > 0) ? $" · ⚠\ufe0f {num2} 人需复核" : "");
		EmptyEntriesText.Visibility = ((count != 0) ? Visibility.Collapsed : Visibility.Visible);
		EmptyStatsText.Visibility = ((_board.QuestionStats.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		List<QuizBoardEntry> done = _board.Entries.Where((QuizBoardEntry x) => x.IsFinished).ToList();
		if (done.Count == 0)
		{
			GradeDistText.Text = "暂无已完成的学生";
			return;
		}
		GradeDistText.Text = $"A：{Cnt("A")} 人    B：{Cnt("B")} 人    C：{Cnt("C")} 人    D：{Cnt("D")} 人    平均分：{done.Average((QuizBoardEntry x) => x.Score):0.0}";
		string Cnt(string g)
		{
			return done.Count((QuizBoardEntry x) => x.Grade == g).ToString();
		}
	}

	private void CopyPrompt_Click(object sender, RoutedEventArgs e)
	{
		OpenUrlWindow.CopyQuizPromptWithRetry(this);
	}

	private void Export_Click(object sender, RoutedEventArgs e)
	{
		if (_board.Entries.Count == 0)
		{
			MessageBox.Show("暂无数据可导出。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		string text = _vm.ExportQuizBoard(_board);
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		try
		{
			Process.Start("explorer.exe", "/select,\"" + text + "\"");
		}
		catch
		{
		}
	}

}
