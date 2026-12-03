using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class InputDialog : Window
{



	public string InputText => InputBox.Text;

	public InputDialog(string title, string prompt, string defaultValue = "")
	{
		InitializeComponent();
		base.Title = title;
		PromptText.Text = prompt;
		InputBox.Text = defaultValue;
		InputBox.SelectAll();
		InputBox.Focus();
	}

	private void OK_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = true;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}

}
