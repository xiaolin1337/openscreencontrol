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
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class ClassConfirmDialog : Window
{











	public ClassConfirmResult Result { get; private set; }

	public List<string> ConfirmedClasses { get; } = new List<string>();

	public ClassConfirmDialog(IEnumerable<string>? detectedClasses, string? currentCourse = null)
	{
		InitializeComponent();
		string text = ((!string.IsNullOrWhiteSpace(currentCourse)) ? currentCourse : "默认课程");
		CurrentCourseText.Text = text;
		UnDetectedCurrentCourseText.Text = text;
		List<string> list = (from c in detectedClasses?.Where((string c) => !string.IsNullOrWhiteSpace(c)).SelectMany(ClassMatchHelper.SplitClassNames)
			where !string.IsNullOrWhiteSpace(c)
			select c.Trim()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
		if (list.Count > 0)
		{
			ConfirmedClasses.AddRange(list);
			DetectedPanel.Visibility = Visibility.Visible;
			DetectedButtons.Visibility = Visibility.Visible;
			ConfirmDetectedButton.Visibility = Visibility.Visible;
			UnDetectedPanel.Visibility = Visibility.Collapsed;
			SelectClassButton.Visibility = Visibility.Collapsed;
			DetectedClassesWrapPanel.Children.Clear();
			foreach (string item in list)
			{
				string text2 = ClassMatchHelper.SimplifyClassName(item);
				Border border = new Border
				{
					Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF")),
					BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BFDBFE")),
					BorderThickness = new Thickness(1.0),
					CornerRadius = new CornerRadius(14.0),
					Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
					Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
					ToolTip = item
				};
				TextBlock child = new TextBlock
				{
					Text = text2,
					FontSize = 12.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8")),
					VerticalAlignment = VerticalAlignment.Center
				};
				border.Child = child;
				DetectedClassesWrapPanel.Children.Add(border);
			}
		}
		else
		{
			DetectedPanel.Visibility = Visibility.Collapsed;
			DetectedButtons.Visibility = Visibility.Collapsed;
			ConfirmDetectedButton.Visibility = Visibility.Collapsed;
			UnDetectedPanel.Visibility = Visibility.Visible;
			SelectClassButton.Visibility = Visibility.Visible;
			TitleIcon.Text = "⚠\ufe0f";
			TitleText.Text = "开始上课 - 未选择班级";
			SelectClassButton.IsDefault = true;
		}
		base.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				DragMove();
			}
		};
	}

	private void ConfirmDetected_Click(object sender, RoutedEventArgs e)
	{
		Result = ClassConfirmResult.ConfirmDetected;
		base.DialogResult = true;
		Close();
	}

	private void ManualSelect_Click(object sender, RoutedEventArgs e)
	{
		Result = ClassConfirmResult.ManualSelect;
		base.DialogResult = true;
		Close();
	}

	private void DirectStart_Click(object sender, RoutedEventArgs e)
	{
		Result = ClassConfirmResult.DirectStart;
		base.DialogResult = true;
		Close();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		Result = ClassConfirmResult.Cancel;
		base.DialogResult = false;
		Close();
	}

}
