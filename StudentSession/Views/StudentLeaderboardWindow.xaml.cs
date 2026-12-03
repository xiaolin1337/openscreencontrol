using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Shared.Models;

namespace StudentAgent.Views;

public partial class StudentLeaderboardWindow : Window
{
	public class LeaderboardRowViewModel
	{
		public int Rank { get; set; }

		public string StudentName { get; set; } = string.Empty;

		public string StudentId { get; set; } = string.Empty;

		public int Score { get; set; }

		public string Grade { get; set; } = string.Empty;

		public long ElapsedMs { get; set; }

		public bool IsFinished { get; set; }

		public string ElapsedDisplay
		{
			get
			{
				TimeSpan timeSpan = TimeSpan.FromMilliseconds(Math.Max(0L, ElapsedMs));
				if (!(timeSpan.TotalHours >= 1.0))
				{
					return timeSpan.ToString("mm\\:ss");
				}
				return timeSpan.ToString("h\\:mm\\:ss");
			}
		}
	}

	private static StudentLeaderboardWindow? _currentInstance;

	private readonly string _myStudentId;

	private readonly string _myStudentName;

	private readonly ObservableCollection<LeaderboardRowViewModel> _restEntries = new ObservableCollection<LeaderboardRowViewModel>();



















	public string QuizId { get; }

	public static bool IsActiveInstance
	{
		get
		{
			if (_currentInstance != null && _currentInstance.IsLoaded)
			{
				return _currentInstance.IsVisible;
			}
			return false;
		}
	}

	public StudentLeaderboardWindow(string quizId, string myStudentId, string myStudentName)
	{
		InitializeComponent();
		QuizId = quizId;
		_myStudentId = myStudentId;
		_myStudentName = myStudentName;
		TxtMyNameLabel.Text = ((!string.IsNullOrWhiteSpace(_myStudentName)) ? ("我（" + _myStudentName + "）") : "我（当前学生）");
		RestItemsControl.ItemsSource = _restEntries;
		base.Closed += delegate
		{
			if (_currentInstance == this)
			{
				_currentInstance = null;
			}
			Window owner = base.Owner;
			if (owner != null && owner.IsLoaded)
			{
				owner.Activate();
				owner.Focus();
			}
		};
	}

	public static StudentLeaderboardWindow OpenOrActivate(string quizId, string myStudentId, string myStudentName, Window? owner = null)
	{
		if (_currentInstance != null && _currentInstance.IsLoaded && _currentInstance.QuizId == quizId)
		{
			if (_currentInstance.WindowState == WindowState.Minimized)
			{
				_currentInstance.WindowState = WindowState.Normal;
			}
			_currentInstance.Topmost = true;
			_currentInstance.Activate();
			_currentInstance.Focus();
			return _currentInstance;
		}
		if (_currentInstance != null && _currentInstance.IsLoaded)
		{
			_currentInstance.Close();
		}
		StudentLeaderboardWindow studentLeaderboardWindow = new StudentLeaderboardWindow(quizId, myStudentId, myStudentName);
		if (owner != null && owner.IsLoaded)
		{
			studentLeaderboardWindow.Owner = owner;
		}
		studentLeaderboardWindow.Topmost = true;
		_currentInstance = studentLeaderboardWindow;
		studentLeaderboardWindow.Show();
		studentLeaderboardWindow.Activate();
		studentLeaderboardWindow.Focus();
		return studentLeaderboardWindow;
	}

	public static void SyncIfOpen(QuizLeaderboardSyncMessage msg)
	{
		if (_currentInstance != null && _currentInstance.IsLoaded && _currentInstance.QuizId == msg.QuizId)
		{
			_currentInstance.UpdateData(msg);
		}
	}

	public static void CloseIfOpen(string? quizId = null)
	{
		if (_currentInstance != null && _currentInstance.IsLoaded && (string.IsNullOrEmpty(quizId) || _currentInstance.QuizId == quizId))
		{
			try
			{
				_currentInstance.Close();
			}
			catch
			{
			}
		}
	}

	public void UpdateData(QuizLeaderboardSyncMessage msg)
	{
		if (msg == null)
		{
			return;
		}
		base.Dispatcher.Invoke(delegate
		{
			TxtSummary.Text = $"全班共 {msg.TotalStudents} 人答题 · 已交卷 {msg.FinishedCount} 人 · 实时排位同步";
			List<QuizLeaderboardEntryDto> list = msg.TopEntries ?? new List<QuizLeaderboardEntryDto>();
			QuizLeaderboardEntryDto quizLeaderboardEntryDto = list.FirstOrDefault((QuizLeaderboardEntryDto x) => x.Rank == 1);
			if (quizLeaderboardEntryDto != null)
			{
				TxtRank1Name.Text = quizLeaderboardEntryDto.StudentName;
				TxtRank1Score.Text = $"{quizLeaderboardEntryDto.Score} 分";
				TimeSpan timeSpan = TimeSpan.FromMilliseconds(Math.Max(0L, quizLeaderboardEntryDto.ElapsedMs));
				TxtRank1Time.Text = "用时 " + ((timeSpan.TotalHours >= 1.0) ? timeSpan.ToString("h\\:mm\\:ss") : timeSpan.ToString("mm\\:ss"));
			}
			else
			{
				TxtRank1Name.Text = "虚位以待";
				TxtRank1Score.Text = "-- 分";
				TxtRank1Time.Text = "--:--";
			}
			QuizLeaderboardEntryDto quizLeaderboardEntryDto2 = list.FirstOrDefault((QuizLeaderboardEntryDto x) => x.Rank == 2);
			if (quizLeaderboardEntryDto2 != null)
			{
				TxtRank2Name.Text = quizLeaderboardEntryDto2.StudentName;
				TxtRank2Score.Text = $"{quizLeaderboardEntryDto2.Score} 分";
				TimeSpan timeSpan2 = TimeSpan.FromMilliseconds(Math.Max(0L, quizLeaderboardEntryDto2.ElapsedMs));
				TxtRank2Time.Text = "用时 " + ((timeSpan2.TotalHours >= 1.0) ? timeSpan2.ToString("h\\:mm\\:ss") : timeSpan2.ToString("mm\\:ss"));
			}
			else
			{
				TxtRank2Name.Text = "虚位以待";
				TxtRank2Score.Text = "-- 分";
				TxtRank2Time.Text = "--:--";
			}
			QuizLeaderboardEntryDto quizLeaderboardEntryDto3 = list.FirstOrDefault((QuizLeaderboardEntryDto x) => x.Rank == 3);
			if (quizLeaderboardEntryDto3 != null)
			{
				TxtRank3Name.Text = quizLeaderboardEntryDto3.StudentName;
				TxtRank3Score.Text = $"{quizLeaderboardEntryDto3.Score} 分";
				TimeSpan timeSpan3 = TimeSpan.FromMilliseconds(Math.Max(0L, quizLeaderboardEntryDto3.ElapsedMs));
				TxtRank3Time.Text = "用时 " + ((timeSpan3.TotalHours >= 1.0) ? timeSpan3.ToString("h\\:mm\\:ss") : timeSpan3.ToString("mm\\:ss"));
			}
			else
			{
				TxtRank3Name.Text = "虚位以待";
				TxtRank3Score.Text = "-- 分";
				TxtRank3Time.Text = "--:--";
			}
			_restEntries.Clear();
			foreach (QuizLeaderboardEntryDto item in from x in list
				where x.Rank >= 4
				orderby x.Rank
				select x)
			{
				_restEntries.Add(new LeaderboardRowViewModel
				{
					Rank = item.Rank,
					StudentName = item.StudentName,
					StudentId = item.StudentId,
					Score = item.Score,
					Grade = item.Grade,
					ElapsedMs = item.ElapsedMs,
					IsFinished = item.IsFinished
				});
			}
			TxtEmptyRest.Visibility = ((_restEntries.Count != 0 || list.Count > 3) ? Visibility.Collapsed : Visibility.Visible);
			QuizLeaderboardEntryDto quizLeaderboardEntryDto4 = list.FirstOrDefault((QuizLeaderboardEntryDto x) => (!string.IsNullOrEmpty(_myStudentId) && x.StudentId == _myStudentId) || (!string.IsNullOrEmpty(_myStudentName) && x.StudentName == _myStudentName));
			if (quizLeaderboardEntryDto4 != null)
			{
				string text = quizLeaderboardEntryDto4.Rank switch
				{
					1 => "\ud83e\udd47 冠军！领跑全班", 
					2 => "\ud83e\udd48 亚军！紧追第一", 
					3 => "\ud83e\udd49 季军！表现亮眼", 
					_ => $"第 {quizLeaderboardEntryDto4.Rank} 名", 
				};
				TxtMyRankStatus.Text = "名次：" + text + " " + (quizLeaderboardEntryDto4.IsFinished ? "· ✅ 已交卷" : "· ✏\ufe0f 答题中");
				TxtMyScoreDisplay.Text = $"{quizLeaderboardEntryDto4.Score} 分";
				TimeSpan timeSpan4 = TimeSpan.FromMilliseconds(Math.Max(0L, quizLeaderboardEntryDto4.ElapsedMs));
				TxtMyTimeDisplay.Text = "耗时 " + ((timeSpan4.TotalHours >= 1.0) ? timeSpan4.ToString("h\\:mm\\:ss") : timeSpan4.ToString("mm\\:ss"));
			}
			else
			{
				TxtMyRankStatus.Text = "名次：正在努力答题中 · 尚未结算上榜";
				TxtMyScoreDisplay.Text = "-- 分";
				TxtMyTimeDisplay.Text = "耗时 --:--";
			}
		});
	}

}
