using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Shared.Models;

namespace StudentAgent.Views;

public partial class StudentScoreHistoryWindow : Window
{
	public partial class HistoryRecordDisplayItem : INotifyPropertyChanged
	{
		private bool _isExpanded;

		private static readonly Brush ScoreGreen = CreateFrozenBrush("#16A34A");

		private static readonly Brush ScoreBlue = CreateFrozenBrush("#2563EB");

		private static readonly Brush ScoreRed = CreateFrozenBrush("#DC2626");

		public string CourseName { get; set; } = string.Empty;

		public string Week { get; set; } = string.Empty;

		public string RecordDate { get; set; } = string.Empty;

		public string Period { get; set; } = string.Empty;

		public string ClassName { get; set; } = string.Empty;

		public int Score { get; set; } = 100;

		public string AttendanceStatusText { get; set; } = "出勤: 正常";

		public string HomeworkStatusText { get; set; } = "作业: 已结束";

		public List<string> Details { get; set; } = new List<string>();

		public bool HasDetails
		{
			get
			{
				if (Details != null)
				{
					return Details.Count > 0;
				}
				return false;
			}
		}

		public bool HasNoDetails => !HasDetails;

		public bool ShowCourseBadge { get; set; }

		public Brush ScoreForeground
		{
			get
			{
				if (Score < 90)
				{
					if (Score < 75)
					{
						return ScoreRed;
					}
					return ScoreBlue;
				}
				return ScoreGreen;
			}
		}

		public Brush WeekBadgeBackground { get; set; } = CreateFrozenBrush("#DBEAFE");

		public Brush WeekBadgeForeground { get; set; } = CreateFrozenBrush("#1D4ED8");

		public Brush AttendanceBadgeBackground { get; set; } = CreateFrozenBrush("#F1F5F9");

		public Brush AttendanceBadgeForeground { get; set; } = CreateFrozenBrush("#334155");

		public bool IsExpanded
		{
			get
			{
				return _isExpanded;
			}
			set
			{
				if (_isExpanded != value)
				{
					_isExpanded = value;
					this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsExpanded"));
					this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("ExpandIcon"));
				}
			}
		}

		public string ExpandIcon
		{
			get
			{
				if (!_isExpanded)
				{
					return "▼";
				}
				return "▲";
			}
		}

		public event PropertyChangedEventHandler? PropertyChanged;

		private static Brush CreateFrozenBrush(string hex)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
			if (solidColorBrush.CanFreeze)
			{
				solidColorBrush.Freeze();
			}
			return solidColorBrush;
		}
	}

	private class CourseOptionItem
	{
		public string DisplayText { get; set; } = string.Empty;

		public string ActualCourseName { get; set; } = string.Empty;

		public bool IsAllCourses { get; set; }

		public override string ToString()
		{
			return DisplayText;
		}
	}

	private List<StudentScoreHistoryRecordItem> _allRawRecords = new List<StudentScoreHistoryRecordItem>();

	private List<HistoryRecordDisplayItem> _currentDisplayItems = new List<HistoryRecordDisplayItem>();

	private string _currentTeacherCourse = string.Empty;

	private bool _isUpdatingCombo;

















	public StudentScoreHistoryWindow(string studentNumber, string studentName = "")
	{
		InitializeComponent();
		TxtStudentNumber.Text = (string.IsNullOrWhiteSpace(studentNumber) ? "未知" : studentNumber);
		TxtStudentName.Text = (string.IsNullOrWhiteSpace(studentName) ? "同学" : studentName);
	}

	public void UpdateData(StudentHistoryScoreResponseMessage response)
	{
		base.Dispatcher.Invoke(delegate
		{
			LoadingPanel.Visibility = Visibility.Collapsed;
			if (!string.IsNullOrWhiteSpace(response.StudentNumber))
			{
				TxtStudentNumber.Text = response.StudentNumber;
			}
			if (!string.IsNullOrWhiteSpace(response.StudentName))
			{
				TxtStudentName.Text = response.StudentName;
			}
			_currentTeacherCourse = (string.IsNullOrWhiteSpace(response.CurrentCourseName) ? "当前课程" : response.CurrentCourseName);
			_allRawRecords = response.Records ?? new List<StudentScoreHistoryRecordItem>();
			foreach (StudentScoreHistoryRecordItem allRawRecord in _allRawRecords)
			{
				if (string.IsNullOrWhiteSpace(allRawRecord.CourseName))
				{
					allRawRecord.CourseName = _currentTeacherCourse;
				}
			}
			PopulateCourseSelector();
			RenderCourseView();
		});
	}

	private void PopulateCourseSelector()
	{
		_isUpdatingCombo = true;
		try
		{
			ComboCourses.Items.Clear();
			List<string> list = (from r in _allRawRecords
				select r.CourseName into c
				where !string.IsNullOrWhiteSpace(c)
				select c).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
			if (!string.IsNullOrWhiteSpace(_currentTeacherCourse) && !list.Any((string c) => string.Equals(c, _currentTeacherCourse, StringComparison.OrdinalIgnoreCase)))
			{
				list.Insert(0, _currentTeacherCourse);
			}
			CourseOptionItem courseOptionItem = null;
			if (!string.IsNullOrWhiteSpace(_currentTeacherCourse))
			{
				courseOptionItem = new CourseOptionItem
				{
					DisplayText = "\ud83d\udcd8 " + _currentTeacherCourse + " (当前课堂)",
					ActualCourseName = _currentTeacherCourse,
					IsAllCourses = false
				};
				ComboCourses.Items.Add(courseOptionItem);
			}
			foreach (string item in list)
			{
				if (!string.Equals(item, _currentTeacherCourse, StringComparison.OrdinalIgnoreCase))
				{
					CourseOptionItem courseOptionItem2 = new CourseOptionItem
					{
						DisplayText = "\ud83d\udcd9 " + item,
						ActualCourseName = item,
						IsAllCourses = false
					};
					ComboCourses.Items.Add(courseOptionItem2);
					if (courseOptionItem == null)
					{
						courseOptionItem = courseOptionItem2;
					}
				}
			}
			CourseOptionItem courseOptionItem3 = new CourseOptionItem
			{
				DisplayText = "\ud83c\udf10 全部课程汇总",
				ActualCourseName = string.Empty,
				IsAllCourses = true
			};
			ComboCourses.Items.Add(courseOptionItem3);
			if (courseOptionItem != null)
			{
				ComboCourses.SelectedItem = courseOptionItem;
			}
			else
			{
				ComboCourses.SelectedItem = courseOptionItem3;
			}
		}
		finally
		{
			_isUpdatingCombo = false;
		}
	}

	private void RenderCourseView()
	{
		CourseOptionItem courseOptionItem = ComboCourses.SelectedItem as CourseOptionItem;
		bool isAll = courseOptionItem?.IsAllCourses ?? true;
		string targetCourse = courseOptionItem?.ActualCourseName ?? string.Empty;
		List<StudentScoreHistoryRecordItem> list = _allRawRecords.Where((StudentScoreHistoryRecordItem r) => isAll || string.Equals(r.CourseName, targetCourse, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			EmptyPanel.Visibility = Visibility.Visible;
			RecordsScrollViewer.Visibility = Visibility.Collapsed;
			_currentDisplayItems.Clear();
			ItemsRecords.ItemsSource = null;
			TxtAverageScore.Text = "--";
			TxtRating.Text = "暂无数据";
			TxtAttendanceRate.Text = "--";
			TxtAttendanceSummary.Text = "0/0 次记录";
			TxtCourseWeekCount.Text = "0";
			TxtDetailStats.Text = "0次得分变动";
			TxtListHeaderHint.Text = (isAll ? "全部课程记录 (0)" : (targetCourse + " 记录 (0)"));
			return;
		}
		EmptyPanel.Visibility = Visibility.Collapsed;
		RecordsScrollViewer.Visibility = Visibility.Visible;
		double num = list.Average((StudentScoreHistoryRecordItem r) => r.Score);
		TxtAverageScore.Text = num.ToString("F1");
		if (num >= 95.0)
		{
			TxtRating.Text = "\ud83c\udf1f 卓越表现";
		}
		else if (num >= 90.0)
		{
			TxtRating.Text = "✨ 优秀达人";
		}
		else if (num >= 80.0)
		{
			TxtRating.Text = "\ud83d\udc4d 表现良好";
		}
		else if (num >= 60.0)
		{
			TxtRating.Text = "合格达标";
		}
		else
		{
			TxtRating.Text = "⚠\ufe0f 需加把劲";
		}
		int num2 = list.Count(delegate(StudentScoreHistoryRecordItem r)
		{
			string attendanceStatus = r.AttendanceStatus;
			return (attendanceStatus != null && attendanceStatus.Contains("正常")) || string.Equals(r.AttendanceStatus, "normal", StringComparison.OrdinalIgnoreCase);
		});
		int count = list.Count;
		double value = ((count > 0) ? ((double)num2 * 100.0 / (double)count) : 100.0);
		TxtAttendanceRate.Text = $"{value:F0}%";
		TxtAttendanceSummary.Text = $"{num2}/{count} 次出勤正常";
		TxtCourseWeekCount.Text = $"{count}";
		int value2 = list.Sum((StudentScoreHistoryRecordItem r) => r.Details?.Count ?? 0);
		TxtDetailStats.Text = $"{value2} 次变动明细";
		TxtListHeaderHint.Text = (isAll ? $"全部课程记录 ({count}周)" : $"{targetCourse} ({count}周)");
		_currentDisplayItems = list.Select(delegate(StudentScoreHistoryRecordItem r, int index)
		{
			string week = r.Week;
			bool num3 = (week != null && week.Contains("实时")) || (r.Week?.Contains("今日") ?? false);
			HistoryRecordDisplayItem historyRecordDisplayItem = new HistoryRecordDisplayItem
			{
				CourseName = r.CourseName,
				Week = FormatWeekDisplay(r.Week ?? string.Empty, r.RecordDate ?? string.Empty),
				RecordDate = (r.RecordDate ?? string.Empty),
				Period = r.Period,
				ClassName = r.ClassName,
				Score = r.Score,
				AttendanceStatusText = FormatAttendanceStatus(r.AttendanceStatus),
				HomeworkStatusText = FormatHomeworkStatus(r.HomeworkStatus),
				Details = (r.Details ?? new List<string>()),
				ShowCourseBadge = isAll,
				IsExpanded = (index == 0)
			};
			if (num3)
			{
				historyRecordDisplayItem.WeekBadgeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF3C7"));
				historyRecordDisplayItem.WeekBadgeForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B45309"));
			}
			else
			{
				historyRecordDisplayItem.WeekBadgeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DBEAFE"));
				historyRecordDisplayItem.WeekBadgeForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8"));
			}
			string attendanceStatus = r.AttendanceStatus;
			if (attendanceStatus == null || !attendanceStatus.Contains("迟到"))
			{
				string attendanceStatus2 = r.AttendanceStatus;
				if (attendanceStatus2 == null || !attendanceStatus2.Contains("late"))
				{
					string attendanceStatus3 = r.AttendanceStatus;
					if (attendanceStatus3 == null || !attendanceStatus3.Contains("缺席"))
					{
						string attendanceStatus4 = r.AttendanceStatus;
						if (attendanceStatus4 == null || !attendanceStatus4.Contains("absent"))
						{
							historyRecordDisplayItem.AttendanceBadgeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
							historyRecordDisplayItem.AttendanceBadgeForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#047857"));
							goto IL_0267;
						}
					}
					historyRecordDisplayItem.AttendanceBadgeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2"));
					historyRecordDisplayItem.AttendanceBadgeForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B91C1C"));
					goto IL_0267;
				}
			}
			historyRecordDisplayItem.AttendanceBadgeBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFEDD5"));
			historyRecordDisplayItem.AttendanceBadgeForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C2410C"));
			goto IL_0267;
			IL_0267:
			return historyRecordDisplayItem;
		}).ToList();
		ItemsRecords.ItemsSource = _currentDisplayItems;
	}

	private static string FormatWeekDisplay(string week, string recordDate)
	{
		if (string.IsNullOrWhiteSpace(week))
		{
			return "历史课堂";
		}
		if (week.Contains("实时") || week.Contains("当前") || week.Contains("今日"))
		{
			return "今日实时";
		}
		if (week.Contains("第") && week.Contains("周"))
		{
			return week;
		}
		if (week.Contains("-W"))
		{
			string[] array = week.Split("-W");
			if (array.Length == 2 && int.TryParse(array[1], out var result))
			{
				return $"第{result}周";
			}
		}
		return week;
	}

	private static string FormatAttendanceStatus(string status)
	{
		switch (status?.ToLowerInvariant())
		{
		case "normal":
		case "正常":
			return "出勤: 正常";
		case "迟到":
		case "late":
			return "出勤: 迟到";
		case "请假":
		case "leave":
			return "出勤: 请假";
		case "absent":
		case "缺席":
			return "出勤: 缺席";
		default:
			return string.IsNullOrWhiteSpace(status) ? "出勤: 正常" : ("出勤: " + status);
		}
	}

	private static string FormatHomeworkStatus(string status)
	{
		switch (status?.ToLowerInvariant())
		{
		case "submitted":
		case "已提交":
			return "作业: 已提交";
		case "pending":
		case "未提交":
			return "作业: 未提交";
		default:
			return string.IsNullOrWhiteSpace(status) ? "作业: 已结束" : ("作业: " + status);
		}
	}

	private void ComboCourses_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_isUpdatingCombo)
		{
			RenderCourseView();
		}
	}

	private void RecordHeader_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: HistoryRecordDisplayItem dataContext })
		{
			dataContext.IsExpanded = !dataContext.IsExpanded;
		}
	}

	private void ExpandAll_Click(object sender, RoutedEventArgs e)
	{
		foreach (HistoryRecordDisplayItem currentDisplayItem in _currentDisplayItems)
		{
			currentDisplayItem.IsExpanded = true;
		}
	}

	private void CollapseAll_Click(object sender, RoutedEventArgs e)
	{
		foreach (HistoryRecordDisplayItem currentDisplayItem in _currentDisplayItems)
		{
			currentDisplayItem.IsExpanded = false;
		}
	}

	private void CloseBtn_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.LeftButton == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

}
