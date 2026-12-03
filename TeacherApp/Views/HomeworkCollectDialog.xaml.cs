using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class HomeworkCollectDialog : Window
{









	public string HomeworkTitle { get; private set; } = string.Empty;

	public string CollectMode { get; private set; } = "SingleFile";

	public string NamingMode { get; private set; } = "HostNameStudentName";

	public int MaxFileSizeMB { get; private set; } = 50;

	public HomeworkCollectDialog()
	{
		InitializeComponent();
	}

	private void Confirm_Click(object sender, RoutedEventArgs e)
	{
		string text = TitleBox.Text.Trim();
		if (string.IsNullOrEmpty(text))
		{
			StyledMessageBox.Show("请输入作业名称", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		HomeworkTitle = text;
		CollectMode = ((RbFolder.IsChecked == true) ? "Folder" : "SingleFile");
		NamingMode = ((RbHostNameStudentName.IsChecked == true) ? "HostNameStudentName" : ((RbHostName.IsChecked == true) ? "HostName" : ((RbIpAddress.IsChecked == true) ? "IpAddress" : "StudentName")));
		if (!int.TryParse(MaxSizeBox.Text.Trim(), out var result) || result < 0)
		{
			StyledMessageBox.Show("文件大小上限请输入 0 或正整数（单位 MB）", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		MaxFileSizeMB = result;
		base.DialogResult = true;
		Close();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

}
