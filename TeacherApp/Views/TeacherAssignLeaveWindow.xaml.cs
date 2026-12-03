using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class TeacherAssignLeaveWindow : Window
{





	public DeviceInfo? SelectedStudent { get; private set; }

	public string LeaveTypeText { get; private set; } = string.Empty;

	public int DurationMinutes { get; private set; }

	public string Reason { get; private set; } = string.Empty;

	public TeacherAssignLeaveWindow(IEnumerable<DeviceInfo> devices, DeviceInfo? selectedDevice = null)
	{
		InitializeComponent();
		base.Owner = Application.Current.MainWindow;
		List<DeviceInfo> list = devices.ToList();
		StudentComboBox.ItemsSource = list;
		if (selectedDevice != null)
		{
			StudentComboBox.SelectedItem = list.FirstOrDefault((DeviceInfo d) => d.ClientId == selectedDevice.ClientId);
			StudentComboBox.IsEnabled = false;
		}
		else if (list.Count > 0)
		{
			StudentComboBox.SelectedIndex = 0;
		}
	}

	private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ChangedButton == MouseButton.Left)
		{
			DragMove();
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

	private void Confirm_Click(object sender, RoutedEventArgs e)
	{
		if (!(StudentComboBox.SelectedItem is DeviceInfo selectedStudent))
		{
			StyledMessageBox.Show("请先选择学生！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (TypeComboBox.SelectedItem is ComboBoxItem comboBoxItem)
		{
			LeaveTypeText = comboBoxItem.Content?.ToString() ?? "请假";
		}
		else
		{
			LeaveTypeText = "请假";
		}
		string text = DurationComboBox.Text.Trim();
		if (string.IsNullOrEmpty(text))
		{
			StyledMessageBox.Show("请输入请假时长！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		text = Regex.Replace(text, "[^0-9]", "");
		if (!int.TryParse(text, out var result) || result <= 0)
		{
			StyledMessageBox.Show("请输入有效的请假时长（正整数）！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (result > 1440)
		{
			StyledMessageBox.Show("请假时长不能超过 24 小时（1440分钟）！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		SelectedStudent = selectedStudent;
		DurationMinutes = result;
		Reason = ReasonTextBox.Text.Trim();
		base.DialogResult = true;
		Close();
	}

}
