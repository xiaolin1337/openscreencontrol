using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class SettingsWindow : Window
{

	public SettingsWindow()
	{
		InitializeComponent();
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

}
