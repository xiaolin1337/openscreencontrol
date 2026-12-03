using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class ExportConfigWindow : Window
{










	public bool IncludeViolations { get; private set; } = true;

	public bool IncludeWindowTimeline { get; private set; } = true;

	public bool IncludePerformance { get; private set; } = true;

	public bool IncludeActivityStatus { get; private set; } = true;

	public bool IncludeScore { get; private set; } = true;

	public bool OnlyViolationStudents { get; private set; }

	public string ExportFormat { get; private set; } = "html";

	public ExportConfigWindow()
	{
		InitializeComponent();
	}

	private void Export_Click(object sender, RoutedEventArgs e)
	{
		IncludeViolations = ChkViolations.IsChecked == true;
		IncludeWindowTimeline = ChkWindowTimeline.IsChecked == true;
		IncludePerformance = ChkPerformance.IsChecked == true;
		IncludeActivityStatus = ChkActivityStatus.IsChecked == true;
		IncludeScore = ChkScore.IsChecked == true;
		OnlyViolationStudents = ChkOnlyViolation.IsChecked == true;
		if (RbXlsx.IsChecked == true)
		{
			ExportFormat = "xlsx";
		}
		else if (RbTxt.IsChecked == true)
		{
			ExportFormat = "txt";
		}
		else
		{
			ExportFormat = "html";
		}
		base.DialogResult = true;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}

}
