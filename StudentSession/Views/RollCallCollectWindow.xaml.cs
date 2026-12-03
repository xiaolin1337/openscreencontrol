using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using StudentAgent.ViewModels;

namespace StudentAgent.Views;

public partial class RollCallCollectWindow : Window
{
	private readonly MainViewModel _viewModel;

	private bool _allowClose;





	public RollCallCollectWindow(MainViewModel viewModel, int? previousNumber = null)
	{
		_viewModel = viewModel;
		InitializeComponent();
		base.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
		if (previousNumber.HasValue && previousNumber.Value > 0)
		{
			NumberInput.Text = previousNumber.Value.ToString();
			NumberInput.IsEnabled = false;
			SubmitBtn.IsEnabled = false;
			StatusText.Text = "已提交点名号，等待教师确认...";
			StatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
		}
	}

	private void NumberInput_PreviewTextInput(object sender, TextCompositionEventArgs e)
	{
		e.Handled = !Regex.IsMatch(e.Text, "[0-9]");
	}

	private void SubmitBtn_Click(object sender, RoutedEventArgs e)
	{
		string text = NumberInput.Text.Trim();
		if (string.IsNullOrEmpty(text) || !int.TryParse(text, out var result) || result <= 0)
		{
			MessageBox.Show("请输入一个大于 0 的正整数点名号！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		_viewModel.SendRollCallCollectSubmit(result);
		NumberInput.IsEnabled = false;
		SubmitBtn.IsEnabled = false;
		StatusText.Text = "已提交点名号，等待教师确认...";
		StatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
	}

	public void ShowConflict(string conflictStudentName, string reason)
	{
		NumberInput.IsEnabled = true;
		SubmitBtn.IsEnabled = true;
		StatusText.Text = reason;
		StatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
	}

	public void ForceClose()
	{
		_allowClose = true;
		Close();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!_allowClose)
		{
			e.Cancel = true;
		}
		else
		{
			base.OnClosing(e);
		}
	}

	private void NumberInput_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (sender is TextBox textBox)
		{
			string text = Regex.Replace(textBox.Text, "[^0-9]", "");
			if (textBox.Text != text)
			{
				int selectionStart = textBox.SelectionStart;
				textBox.Text = text;
				textBox.SelectionStart = Math.Max(0, Math.Min(text.Length, selectionStart));
			}
		}
	}

}
