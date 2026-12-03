using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using TeacherApp.Models;

namespace TeacherApp.Views;

public partial class AdjustRollCallOrderWindow : Window
{
	private readonly ObservableCollection<StudentOrderItem> _items = new ObservableCollection<StudentOrderItem>();



	public AdjustRollCallOrderWindow(IEnumerable<AttendanceStudentInfo> students, Dictionary<string, int> defaultOrders)
	{
		InitializeComponent();
		foreach (AttendanceStudentInfo item in (students ?? Enumerable.Empty<AttendanceStudentInfo>()).Where((AttendanceStudentInfo s) => s.Status == AttendanceStatus.Normal).ToList())
		{
			int value;
			int defaultOrder = (defaultOrders.TryGetValue(item.StudentNumber, out value) ? value : 999);
			int order = RollCallOrderRegistry.Instance.GetOrder(item.StudentNumber, defaultOrder);
			_items.Add(new StudentOrderItem
			{
				StudentNumber = item.StudentNumber,
				StudentName = item.StudentName,
				Order = order
			});
		}
		List<StudentOrderItem> list = _items.OrderBy((StudentOrderItem i) => i.Order).ToList();
		_items.Clear();
		foreach (StudentOrderItem item2 in list)
		{
			_items.Add(item2);
		}
		OrdersDataGrid.ItemsSource = _items;
	}

	private void TextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
	{
		e.Handled = !int.TryParse(e.Text, out var result) || result < 0;
	}

	private void TextBox_GotFocus(object sender, RoutedEventArgs e)
	{
		if (sender is TextBox textBox)
		{
			textBox.SelectAll();
		}
	}

	private void AutoReorder_Click(object sender, RoutedEventArgs e)
	{
		for (int i = 0; i < _items.Count; i++)
		{
			_items[i].Order = i + 1;
		}
	}

	private void Save_Click(object sender, RoutedEventArgs e)
	{
		OrdersDataGrid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
		foreach (StudentOrderItem item in _items)
		{
			if (item.Order <= 0)
			{
				MessageBox.Show("学生 " + item.StudentName + " 的点名号数必须是大于 0 的有效正整数！", "保存失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
		}
		foreach (StudentOrderItem item2 in _items)
		{
			RollCallOrderRegistry.Instance.SetOrder(item2.StudentNumber, item2.Order);
		}
		RollCallOrderRegistry.Instance.Save();
		base.DialogResult = true;
		Close();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

}
