using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class PasswordDialog : Window
{



	public string Password => PwdBox.Password;

	public PasswordDialog(string title = "管理员身份验证", string prompt = "请输入管理员密码：")
	{
		InitializeComponent();
		base.Title = title;
		PromptText.Text = prompt;
		PwdBox.Focus();
	}

	private void OK_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = true;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}

	private void PwdBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			base.DialogResult = true;
		}
	}

}
