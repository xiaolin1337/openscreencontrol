using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace StudentAgent.Views;

public partial class InputDialog : Window
{



	public string InputText => InputBox.Password;

	public InputDialog(string title, string prompt)
	{
		InitializeComponent();
		base.Title = title;
		PromptText.Text = prompt;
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
