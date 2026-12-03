using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class ScoreHistoryWindow : Window
{
	private sealed class ScoreRowViewModel
	{
		private readonly ScoreChangeRecord _r;

		public DateTime Time => _r.Time;

		public int Delta => _r.Delta;

		public int ScoreAfter => _r.ScoreAfter;

		public string Reason => _r.Reason;

		public string DeltaDisplay
		{
			get
			{
				if (_r.Delta >= 0)
				{
					return $"+{_r.Delta} 分";
				}
				return $"{_r.Delta} 分";
			}
		}

		public bool IsPositive => _r.Delta >= 0;

		public ScoreRowViewModel(ScoreChangeRecord r)
		{
			_r = r;
		}
	}






	public ScoreHistoryWindow(DeviceInfo device, List<ScoreChangeRecord> history)
	{
		InitializeComponent();
		string value = ((!string.IsNullOrEmpty(device.StudentName)) ? device.StudentName : device.MachineName);
		TitleText.Text = $"\ud83d\udcdc {value} ({device.MachineName}) 的得分历史";
		CurrentScoreText.Text = $"当前积分：{device.ClassroomScore} 分  |  共 {history.Count} 条记录";
		List<ScoreRowViewModel> itemsSource = (from r in history.AsEnumerable().Reverse().Take(50)
			select new ScoreRowViewModel(r)).ToList();
		ScoreList.ItemsSource = itemsSource;
		if (history.Count > 50)
		{
			FooterText.Text = $"仅显示最近 50 条，共 {history.Count} 条记录";
		}
	}

}
