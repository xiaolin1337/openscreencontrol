using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TeacherApp.Views;

public partial class InspectionConfirmDialog : Window
{



	public string RoomId { get; private set; } = string.Empty;

	public InspectionConfirmDialog(string detectedRoomId)
	{
		InitializeComponent();
		RoomIdBox.Text = detectedRoomId;
		RoomIdBox.SelectAll();
	}

	private void Send_Click(object sender, RoutedEventArgs e)
	{
		string text = RoomIdBox.Text.Trim();
		if (string.IsNullOrEmpty(text))
		{
			ErrorText.Text = "请填写机房号";
			ErrorText.Visibility = Visibility.Visible;
		}
		else
		{
			RoomId = text;
			base.DialogResult = true;
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}

}
