using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class ViolationHistoryWindow : Window
{
	private readonly DeviceInfo _device;





	public ViolationHistoryWindow(DeviceInfo device)
	{
		InitializeComponent();
		_device = device;
		TitleText.Text = $"\ud83d\udcdc {device.StudentName} ({device.MachineName}) 的违规历史";
		ViolationList.ItemsSource = device.ViolationHistory;
		TimelineList.ItemsSource = device.WindowTimeline;
	}

	private void ClearViolationHistory_Click(object sender, RoutedEventArgs e)
	{
		if (_device != null)
		{
			_device.ViolationHistory.Clear();
			_device.HasViolation = false;
			_device.ViolationText = string.Empty;
			_device.LastViolationKey = string.Empty;
			ViolationList.ItemsSource = null;
			ViolationList.ItemsSource = _device.ViolationHistory;
			MessageBox.Show("已清空该学生的违规记录！", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
	}

}
