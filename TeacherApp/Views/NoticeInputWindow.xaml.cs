using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class NoticeInputWindow : Window
{




	public string NoticeTitle { get; private set; } = string.Empty;

	public string ResultContent { get; private set; } = string.Empty;

	public int DismissDelay { get; private set; } = 60;

	public NoticeInputWindow()
	{
		InitializeComponent();
		ContentBox.Focus();
	}

	private void Send_Click(object sender, RoutedEventArgs e)
	{
		if (string.IsNullOrWhiteSpace(ContentBox.Text))
		{
			StyledMessageBox.Show("请输入通知内容", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		NoticeTitle = TitleBox.Text.Trim();
		ResultContent = ContentBox.Text.Trim();
		DismissDelay = ((DismissDelayBox.SelectedItem is ComboBoxItem { Tag: var tag } && int.TryParse(tag?.ToString(), out var result)) ? result : 60);
		base.DialogResult = true;
		Close();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

}
