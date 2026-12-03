using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace TeacherApp.Views;

public partial class ScoreInputDialog : Window
{
	private readonly bool _isAddition;











	public int Score { get; private set; }

	public string Reason { get; private set; } = string.Empty;

	public ScoreInputDialog(string title, string studentName, bool isAddition, string defaultScore = "5")
	{
		InitializeComponent();
		_isAddition = isAddition;
		base.Title = title;
		StudentInfoText.Text = "为 【" + studentName + "】 登记积分变动：";
		List<string> list;
		if (isAddition)
		{
			HeaderBar.Background = GetBrush("#ECFDF5");
			HeaderBar.BorderBrush = GetBrush("#D1FAE5");
			HeaderEmoji.Text = "➕";
			HeaderTitle.Text = "登记加分";
			HeaderTitle.Foreground = GetBrush("#065F46");
			OKButton.Background = GetBrush("#10B981");
			list = new List<string> { "积极回答问题", "课堂表现优秀", "讨论积极主动", "小组合作突出", "认真听讲", "完成任务迅速" };
		}
		else
		{
			HeaderBar.Background = GetBrush("#FEF2F2");
			HeaderBar.BorderBrush = GetBrush("#FEE2E2");
			HeaderEmoji.Text = "➖";
			HeaderTitle.Text = "登记扣分";
			HeaderTitle.Foreground = GetBrush("#991B1B");
			OKButton.Background = GetBrush("#EF4444");
			list = new List<string> { "课上玩游戏", "开小差/发呆", "聊天/说话", "未按要求操作", "睡觉/无响应", "课上做无关事情" };
		}
		foreach (string item in list)
		{
			ReasonInput.Items.Add(item);
		}
		if (ReasonInput.Items.Count > 0)
		{
			ReasonInput.SelectedIndex = 0;
		}
		ScoreInput.Text = defaultScore;
		ScoreInput.SelectAll();
		ScoreInput.Focus();
	}

	private void ScoreInput_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (ScoreInput != null && OKButton != null && ErrorTip != null)
		{
			if (int.TryParse(ScoreInput.Text.Trim(), out var result) && result > 0)
			{
				ErrorTip.Visibility = Visibility.Collapsed;
				OKButton.IsEnabled = true;
			}
			else
			{
				ErrorTip.Visibility = Visibility.Visible;
				OKButton.IsEnabled = false;
			}
		}
	}

	private void OK_Click(object sender, RoutedEventArgs e)
	{
		if (int.TryParse(ScoreInput.Text.Trim(), out var result) && result > 0)
		{
			Score = result;
			string text = ReasonInput.Text.Trim();
			if (string.IsNullOrEmpty(text))
			{
				Reason = (_isAddition ? "教师加分" : "教师扣分");
			}
			else
			{
				Reason = text;
			}
			base.DialogResult = true;
		}
		else
		{
			ErrorTip.Visibility = Visibility.Visible;
			OKButton.IsEnabled = false;
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}

	private SolidColorBrush GetBrush(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
	}

}
