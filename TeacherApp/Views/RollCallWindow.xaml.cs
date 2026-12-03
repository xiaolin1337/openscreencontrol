using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Newtonsoft.Json;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class RollCallWindow : Window
{
	public class RollCallItem
	{
		public string IndexText { get; set; } = string.Empty;

		public int OrderKey { get; set; }

		public string StudentNumber { get; set; } = string.Empty;

		public string StudentName { get; set; } = string.Empty;

		public string ClassName { get; set; } = string.Empty;

		public int StatusTag { get; set; }

		public string StatusLabel { get; set; } = string.Empty;

		public AttendanceStudentInfo? SourceStudent { get; set; }

		public string ClassColor { get; set; } = "#94A3B8";

		public string ClassStripVisibility { get; set; } = "Collapsed";

		public string PinyinInitials { get; set; } = string.Empty;

		public string FirstLetter { get; set; } = "#";
	}

	public class CloudVersionItem
	{
		[JsonProperty("version_id")]
		public string VersionId { get; set; } = string.Empty;

		[JsonProperty("version_name")]
		public string VersionName { get; set; } = string.Empty;

		[JsonProperty("orders")]
		public Dictionary<string, int> Orders { get; set; } = new Dictionary<string, int>();

		[JsonProperty("updated_at")]
		public string UpdatedAt { get; set; } = string.Empty;
	}

	public class CloudVersionsResponse
	{
		[JsonProperty("class_name")]
		public string ClassName { get; set; } = string.Empty;

		[JsonProperty("versions")]
		public List<CloudVersionItem>? Versions { get; set; }
	}

	private static readonly string[] ClassColors = new string[6] { "#3B82F6", "#F59E0B", "#8B5CF6", "#EC4899", "#14B8A6", "#EF4444" };

	private readonly List<string> _classNames;

	private string _searchKeyword = string.Empty;

	private string? _selectedLetter;

	private readonly List<Button> _letterButtons = new List<Button>();

	private int _savedAllColumns = 5;

	private bool _isAutoSwitchingColumns;

	private int _savedDisplayRows;

	private bool _isAutoSwitchingRows;

	private int _displayRows;

	private const string AdminToken = "ClassRecords-Admin-2026!";

	private const string AllClassesOption = "全部班级";

	private readonly List<AttendanceStudentInfo> _sourceStudents;

	private readonly Dictionary<string, int> _studentDefaultOrders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly MainViewModel _viewModel;

	private bool _uiReady;

	private bool _isCollecting;

	private DispatcherTimer? _autoSyncTimer;

	public static readonly DependencyProperty ColumnsCountProperty = DependencyProperty.Register("ColumnsCount", typeof(int), typeof(RollCallWindow), new PropertyMetadata(5));

	public static readonly DependencyProperty ItemCardHeightProperty = DependencyProperty.Register("ItemCardHeight", typeof(double), typeof(RollCallWindow), new PropertyMetadata(double.NaN));











































	public bool HasMultipleClasses => _classNames.Count > 1;

	private string StudentApiBase
	{
		get
		{
			if (string.IsNullOrWhiteSpace(_viewModel?.Config?.LicenseApiUrl))
			{
				return string.Empty;
			}
			return _viewModel.Config.LicenseApiUrl.TrimEnd('/') + "/studentInfo";
		}
	}

	public bool IsCollecting => _isCollecting;

	public int ColumnsCount
	{
		get
		{
			return (int)GetValue(ColumnsCountProperty);
		}
		set
		{
			SetValue(ColumnsCountProperty, value);
		}
	}

	public double ItemCardHeight
	{
		get
		{
			return (double)GetValue(ItemCardHeightProperty);
		}
		set
		{
			SetValue(ItemCardHeightProperty, value);
		}
	}

	private string? CurrentClassFilter
	{
		get
		{
			if (!HasMultipleClasses)
			{
				return null;
			}
			string text = ClassFilterCb?.SelectedItem?.ToString();
			if (!string.IsNullOrEmpty(text) && !(text == "全部班级"))
			{
				return text;
			}
			return null;
		}
	}

	public RollCallWindow(IEnumerable<string> classNames, IEnumerable<AttendanceStudentInfo> allStudents, MainViewModel viewModel)
	{
		_classNames = (from c in classNames?.Where((string c) => !string.IsNullOrWhiteSpace(c))
			select c.Trim()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
		if (_classNames.Count == 0)
		{
			_classNames.Add("班级");
		}
		_viewModel = viewModel;
		_viewModel.ActiveRollCallWindow = this;
		_sourceStudents = (allStudents ?? Enumerable.Empty<AttendanceStudentInfo>()).OrderBy((AttendanceStudentInfo s) => GetClassIndex(s.ClassName)).ThenBy<AttendanceStudentInfo, string>((AttendanceStudentInfo s) => s.StudentNumber, StringComparer.Ordinal).ToList();
		BuildDefaultOrders();
		InitializeComponent();
		TitleText.Text = (HasMultipleClasses ? ("\ud83d\udccb 合班点名（" + string.Join(" + ", _classNames.Select(ClassMatchHelper.SimplifyClassName)) + "）") : ("\ud83d\udccb " + ClassMatchHelper.SimplifyClassName(_classNames[0])));
		if (HasMultipleClasses)
		{
			ClassFilterLabel.Visibility = Visibility.Visible;
			ClassFilterCb.Visibility = Visibility.Visible;
			ClassFilterCb.Items.Add("全部班级");
			foreach (string className in _classNames)
			{
				ClassFilterCb.Items.Add(className);
			}
			ClassFilterCb.SelectedIndex = 0;
			ClassStatsBorder.Visibility = Visibility.Visible;
			MergedOrderHint.Visibility = Visibility.Visible;
			MergedOrderHint.Text = "合班模式：默认按「" + string.Join(" → ", _classNames.Select(ClassMatchHelper.SimplifyClassName)) + "」的顺序统一编号，各班学生的点名号不会重复。";
		}
		_uiReady = true;
		if (ColumnsCb.SelectedItem is ComboBoxItem { Tag: var tag } && int.TryParse(tag?.ToString(), out var result))
		{
			ColumnsCount = result;
			_savedAllColumns = result;
		}
		if (RowsCb?.SelectedItem is ComboBoxItem { Tag: var tag2 } && int.TryParse(tag2?.ToString(), out var result2))
		{
			_displayRows = result2;
		}
		InitLetterBar();
		LoadVersionList();
		Refresh();
		base.Dispatcher.BeginInvoke(new Action(UpdateRowsHeight), DispatcherPriority.Loaded);
		SyncCloudVersionsAsync();
	}

	public RollCallWindow(string className, IEnumerable<AttendanceStudentInfo> allStudents, MainViewModel viewModel)
		: this(ClassMatchHelper.SplitClassNames(className ?? "班级"), allStudents, viewModel)
	{
	}

	private int GetClassIndex(string? className)
	{
		for (int i = 0; i < _classNames.Count; i++)
		{
			if (ClassMatchHelper.SameClass(_classNames[i], className))
			{
				return i;
			}
		}
		return int.MaxValue;
	}

	private string GetClassColor(string? className)
	{
		if (!HasMultipleClasses)
		{
			return "#94A3B8";
		}
		int classIndex = GetClassIndex(className);
		if (classIndex != int.MaxValue)
		{
			return ClassColors[classIndex % ClassColors.Length];
		}
		return "#94A3B8";
	}

	private static string KeyOf(AttendanceStudentInfo s)
	{
		return ClassMatchHelper.StudentKey(s.ClassName, s.StudentNumber, s.StudentName);
	}

	private void BuildDefaultOrders()
	{
		_studentDefaultOrders.Clear();
		if (!HasMultipleClasses)
		{
			for (int i = 0; i < _sourceStudents.Count; i++)
			{
				_studentDefaultOrders[KeyOf(_sourceStudents[i])] = i + 1;
			}
			return;
		}
		foreach (IGrouping<int, AttendanceStudentInfo> item in from s in _sourceStudents
			group s by GetClassIndex(s.ClassName))
		{
			int num = ((item.Key == int.MaxValue) ? (_classNames.Count * 100) : (item.Key * 100));
			int num2 = 1;
			foreach (AttendanceStudentInfo item2 in item.OrderBy<AttendanceStudentInfo, string>((AttendanceStudentInfo s) => s.StudentNumber, StringComparer.Ordinal))
			{
				_studentDefaultOrders[KeyOf(item2)] = num + num2++;
			}
		}
	}

	private void RefreshClassStats()
	{
		if (!HasMultipleClasses)
		{
			return;
		}
		List<ClassStatItem> itemsSource = _classNames.Select(delegate(string c)
		{
			List<AttendanceStudentInfo> list = _sourceStudents.Where((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, c) && s.Status == AttendanceStatus.Normal).ToList();
			return new ClassStatItem
			{
				ClassName = c,
				ClassColor = GetClassColor(c),
				Online = list.Count((AttendanceStudentInfo s) => s.IsPresent),
				Total = list.Count
			};
		}).ToList();
		ClassStatsItems.ItemsSource = itemsSource;
	}

	protected override void OnClosed(EventArgs e)
	{
		base.OnClosed(e);
		StopSyncTimer();
		if (_isCollecting)
		{
			_isCollecting = false;
			_viewModel.BroadcastMessageAsync(new RollCallCollectEndMessage
			{
				IsCancelled = true
			});
		}
		if (_viewModel.ActiveRollCallWindow == this)
		{
			_viewModel.ActiveRollCallWindow = null;
		}
	}

	private void FilterChanged(object sender, RoutedEventArgs e)
	{
		if (_uiReady)
		{
			Refresh();
		}
	}

	private void ClassFilterChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_uiReady)
		{
			Refresh();
		}
	}

	private void ColumnsChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_uiReady)
		{
			return;
		}
		if (ColumnsCb.SelectedItem is ComboBoxItem { Tag: var tag } && int.TryParse(tag?.ToString(), out var result))
		{
			ColumnsCount = result;
			if (!_isAutoSwitchingColumns && string.IsNullOrEmpty(_selectedLetter))
			{
				_savedAllColumns = result;
			}
		}
		Refresh();
		UpdateRowsHeight();
	}

	private void RowsChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_uiReady && RowsCb?.SelectedItem is ComboBoxItem { Tag: var tag } && int.TryParse(tag?.ToString(), out var result))
		{
			_displayRows = result;
			if (!_isAutoSwitchingRows && string.IsNullOrEmpty(_selectedLetter))
			{
				_savedDisplayRows = result;
			}
			UpdateRowsHeight();
		}
	}

	private void NormalScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		UpdateRowsHeight();
	}

	private void UpdateRowsHeight()
	{
		if (NormalScrollViewer == null)
		{
			return;
		}
		int valueOrDefault = (StudentItemsControl?.Items?.Count).GetValueOrDefault();
		int num = ((ColumnsCount > 0) ? ColumnsCount : 5);
		int num2 = (int)Math.Ceiling((double)valueOrDefault / (double)num);
		if (num2 <= 0)
		{
			num2 = 1;
		}
		double num3 = NormalScrollViewer.ActualHeight;
		if (num3 <= 0.0 && NormalListBorder != null && NormalListBorder.ActualHeight > 0.0)
		{
			num3 = NormalListBorder.ActualHeight - 16.0;
		}
		if (num3 <= 0.0)
		{
			num3 = 420.0;
		}
		if (_displayRows <= 0)
		{
			if (num2 < 6)
			{
				double num4 = Math.Floor((num3 - 4.0) / 6.0) - 6.0;
				if (num4 < 36.0)
				{
					num4 = 36.0;
				}
				if (num4 > 80.0)
				{
					num4 = 80.0;
				}
				ItemCardHeight = num4;
			}
			else
			{
				ItemCardHeight = double.NaN;
			}
		}
		else
		{
			int num5 = ((num2 < 6) ? Math.Max(6, _displayRows) : _displayRows);
			double num6 = Math.Floor((num3 - 4.0) / (double)num5) - 6.0;
			if (num6 < 36.0)
			{
				num6 = 36.0;
			}
			if (num6 > 80.0 && num5 <= 6)
			{
				num6 = 80.0;
			}
			ItemCardHeight = num6;
		}
		NormalScrollViewer.ClearValue(FrameworkElement.MaxHeightProperty);
		NormalScrollViewer.VerticalAlignment = VerticalAlignment.Stretch;
	}

	private void SetDisplayRows(int rows)
	{
		if (RowsCb == null)
		{
			return;
		}
		_isAutoSwitchingRows = true;
		try
		{
			_displayRows = rows;
			foreach (ComboBoxItem item in (IEnumerable)RowsCb.Items)
			{
				if (int.TryParse(item.Tag?.ToString(), out var result) && result == rows)
				{
					RowsCb.SelectedItem = item;
					break;
				}
			}
		}
		finally
		{
			_isAutoSwitchingRows = false;
		}
	}

	private void SetDisplayColumns(int cols)
	{
		if (ColumnsCb == null)
		{
			return;
		}
		_isAutoSwitchingColumns = true;
		try
		{
			ColumnsCount = cols;
			foreach (ComboBoxItem item in (IEnumerable)ColumnsCb.Items)
			{
				if (int.TryParse(item.Tag?.ToString(), out var result) && result == cols)
				{
					ColumnsCb.SelectedItem = item;
					break;
				}
			}
		}
		finally
		{
			_isAutoSwitchingColumns = false;
		}
	}

	private void LetterScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (sender is ScrollViewer scrollViewer)
		{
			if (e.Delta > 0)
			{
				scrollViewer.LineLeft();
			}
			else
			{
				scrollViewer.LineRight();
			}
			e.Handled = true;
		}
	}

	private void InitLetterBar()
	{
		if (LetterBarPanel == null)
		{
			return;
		}
		LetterBarPanel.Children.Clear();
		_letterButtons.Clear();
		List<string> list = new List<string> { "全部" };
		for (char c = 'A'; c <= 'Z'; c = (char)(c + 1))
		{
			list.Add(c.ToString());
		}
		list.Add("#");
		foreach (string item in list)
		{
			Button button = new Button
			{
				Content = item,
				Tag = item,
				MinWidth = ((item == "全部") ? 34 : 18),
				MinHeight = 22.0,
				Padding = ((item == "全部") ? new Thickness(6.0, 1.0, 6.0, 1.0) : new Thickness(1.0, 1.0, 1.0, 1.0)),
				Margin = new Thickness(2.0, 0.0, 2.0, 0.0),
				FontSize = 11.0,
				FontWeight = FontWeights.Medium,
				Cursor = Cursors.Hand,
				BorderThickness = new Thickness(0.0),
				Background = Brushes.Transparent,
				Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"))
			};
			FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
			frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(3.0));
			frameworkElementFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
			FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
			frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
			frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
			frameworkElementFactory.AppendChild(frameworkElementFactory2);
			button.Template = new ControlTemplate(typeof(Button))
			{
				VisualTree = frameworkElementFactory
			};
			button.Click += LetterButton_Click;
			_letterButtons.Add(button);
			LetterBarPanel.Children.Add(button);
		}
	}

	private void LetterButton_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is Button { Tag: string tag }))
		{
			return;
		}
		string selectedLetter = _selectedLetter;
		if (tag == "全部" || _selectedLetter == tag)
		{
			_selectedLetter = null;
		}
		else
		{
			_selectedLetter = tag;
		}
		if (string.IsNullOrEmpty(_selectedLetter))
		{
			if (!string.IsNullOrEmpty(selectedLetter))
			{
				SetDisplayRows(_savedDisplayRows);
			}
		}
		else if (string.IsNullOrEmpty(selectedLetter))
		{
			_savedDisplayRows = _displayRows;
			SetDisplayRows(0);
		}
		Refresh();
	}

	private void UpdateLetterBar(IEnumerable<RollCallItem> allItems)
	{
		HashSet<string> hashSet = new HashSet<string>(allItems.Select((RollCallItem i) => i.FirstLetter), StringComparer.OrdinalIgnoreCase);
		foreach (Button letterButton in _letterButtons)
		{
			string text = letterButton.Tag?.ToString();
			if (text == "全部")
			{
				bool flag = string.IsNullOrEmpty(_selectedLetter);
				letterButton.Background = (flag ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB")) : Brushes.Transparent);
				letterButton.Foreground = (flag ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")));
				letterButton.IsEnabled = true;
				letterButton.Opacity = 1.0;
			}
			else if (text != null)
			{
				bool num = string.Equals(_selectedLetter, text, StringComparison.OrdinalIgnoreCase);
				bool flag2 = (letterButton.IsEnabled = hashSet.Contains(text));
				letterButton.Opacity = (flag2 ? 1.0 : 0.3);
				if (num)
				{
					letterButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
					letterButton.Foreground = Brushes.White;
				}
				else
				{
					letterButton.Background = Brushes.Transparent;
					letterButton.Foreground = (flag2 ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")));
				}
			}
		}
	}

	private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (_uiReady)
		{
			_searchKeyword = SearchBox?.Text?.Trim() ?? string.Empty;
			if (SearchPlaceholder != null)
			{
				SearchPlaceholder.Visibility = ((!string.IsNullOrEmpty(_searchKeyword)) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (ClearSearchBtn != null)
			{
				ClearSearchBtn.Visibility = (string.IsNullOrEmpty(_searchKeyword) ? Visibility.Collapsed : Visibility.Visible);
			}
			Refresh();
		}
	}

	private void ClearSearchBtn_Click(object sender, RoutedEventArgs e)
	{
		if (SearchBox != null)
		{
			SearchBox.Text = string.Empty;
		}
		_searchKeyword = string.Empty;
		bool num = !string.IsNullOrEmpty(_selectedLetter);
		_selectedLetter = null;
		if (SearchPlaceholder != null)
		{
			SearchPlaceholder.Visibility = Visibility.Visible;
		}
		if (ClearSearchBtn != null)
		{
			ClearSearchBtn.Visibility = Visibility.Collapsed;
		}
		if (num)
		{
			SetDisplayColumns(_savedAllColumns);
		}
		Refresh();
	}

	private void SearchBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			ClearSearchBtn_Click(sender, e);
		}
	}

	private RollCallItem MakeItem(AttendanceStudentInfo s, string indexText, int orderKey, int tag, string label)
	{
		return new RollCallItem
		{
			SourceStudent = s,
			IndexText = indexText,
			OrderKey = orderKey,
			StudentNumber = s.StudentNumber,
			StudentName = s.StudentName,
			ClassName = s.ClassName,
			StatusTag = tag,
			StatusLabel = label,
			ClassColor = GetClassColor(s.ClassName),
			ClassStripVisibility = (HasMultipleClasses ? "Visible" : "Collapsed"),
			PinyinInitials = PinyinHelper.GetInitials(s.StudentName),
			FirstLetter = PinyinHelper.GetFirstLetter(s.StudentName).ToString().ToUpperInvariant()
		};
	}

	private void Refresh()
	{
		if (!_uiReady)
		{
			return;
		}
		RefreshClassStats();
		string classFilter = CurrentClassFilter;
		if (!_isCollecting)
		{
			NormalListBorder.Visibility = Visibility.Visible;
			CollectListBorder.Visibility = Visibility.Collapsed;
			CollectRollCallBtn.IsEnabled = true;
			VersionListBox.IsEnabled = true;
			RefreshCloudBtn.IsEnabled = true;
			bool hideWithdrawn = HideWithdrawnCb.IsChecked == true;
			bool hideOnLeave = HideOnLeaveCb.IsChecked == true;
			bool hideLongTerm = HideLongTermCb?.IsChecked == true;
			List<AttendanceStudentInfo> list = (from s in _sourceStudents
				where !hideWithdrawn || s.Status != AttendanceStatus.Withdrawn
				where !hideOnLeave || s.Status != AttendanceStatus.OnLeave
				where !hideLongTerm || (s.Status != AttendanceStatus.EliteClass && s.Status != AttendanceStatus.ProjectClass && s.Status != AttendanceStatus.LongTermOfficialLeave)
				where classFilter == null || ClassMatchHelper.SameClass(s.ClassName, classFilter)
				select s).ToList();
			int num = 0;
			int num2 = 0;
			List<RollCallItem> list2 = new List<RollCallItem>();
			foreach (AttendanceStudentInfo item in list)
			{
				int tag;
				string label;
				if (item.Status == AttendanceStatus.Withdrawn)
				{
					tag = 3;
					label = "退学";
				}
				else if (item.Status == AttendanceStatus.OnLeave)
				{
					tag = 2;
					label = "休学";
				}
				else if (item.Status == AttendanceStatus.EliteClass)
				{
					tag = 5;
					label = "精英班";
				}
				else if (item.Status == AttendanceStatus.ProjectClass)
				{
					tag = 5;
					label = "项目班";
				}
				else if (item.Status == AttendanceStatus.LongTermOfficialLeave)
				{
					tag = 5;
					label = "长期公假";
				}
				else if (item.Status == AttendanceStatus.SickLeave)
				{
					tag = 4;
					label = "病假";
				}
				else if (item.Status == AttendanceStatus.PersonalLeave)
				{
					tag = 4;
					label = "事假";
				}
				else if (item.Status == AttendanceStatus.OfficialLeave)
				{
					tag = 4;
					label = "公假";
				}
				else if (item.Status == AttendanceStatus.Excused)
				{
					tag = 4;
					label = "请假";
				}
				else if (item.IsPresent)
				{
					tag = 0;
					label = "在线";
					num++;
				}
				else
				{
					tag = 1;
					label = ((item.Device != null && !item.Device.IsVirtual) ? "离线" : "未知");
					num2++;
				}
				int value;
				int defaultOrder = (_studentDefaultOrders.TryGetValue(KeyOf(item), out value) ? value : 9999);
				int order = RollCallOrderRegistry.Instance.GetOrder(item.StudentNumber, defaultOrder);
				list2.Add(MakeItem(item, order.ToString(), order, tag, label));
			}
			UpdateLetterBar(list2);
			List<RollCallItem> list3 = (from i in list2.Where(delegate(RollCallItem item)
				{
					if (!string.IsNullOrEmpty(_selectedLetter) && !string.Equals(item.FirstLetter, _selectedLetter, StringComparison.OrdinalIgnoreCase))
					{
						return false;
					}
					return string.IsNullOrEmpty(_searchKeyword) || PinyinHelper.Matches(item.StudentName, item.PinyinInitials, item.StudentNumber, item.IndexText, _searchKeyword);
				})
				orderby i.OrderKey
				select i).ToList();
			StudentItemsControl.ItemsSource = list3;
			if (EmptySearchResultBorder != null)
			{
				bool flag = !string.IsNullOrEmpty(_searchKeyword) || !string.IsNullOrEmpty(_selectedLetter);
				EmptySearchResultBorder.Visibility = ((!(list3.Count == 0 && flag)) ? Visibility.Collapsed : Visibility.Visible);
			}
			OnlineCountText.Text = num.ToString();
			OfflineCountText.Text = num2.ToString();
			if (!string.IsNullOrEmpty(_searchKeyword) || !string.IsNullOrEmpty(_selectedLetter))
			{
				CountText.Text = $"找到 {list3.Count} 人 (全班共 {list2.Count} 人)";
			}
			else
			{
				CountText.Text = ((classFilter == null) ? $"共 {list2.Count} 人" : $"{classFilter}：{list2.Count} 人");
			}
			UpdateRowsHeight();
			return;
		}
		NormalListBorder.Visibility = Visibility.Collapsed;
		CollectListBorder.Visibility = Visibility.Visible;
		CollectRollCallBtn.IsEnabled = false;
		VersionListBox.IsEnabled = false;
		RefreshCloudBtn.IsEnabled = false;
		List<AttendanceStudentInfo> list4 = _sourceStudents.Where((AttendanceStudentInfo s) => s.Status == AttendanceStatus.Normal).ToList();
		List<AttendanceStudentInfo> list5 = list4.Where((AttendanceStudentInfo s) => classFilter == null || ClassMatchHelper.SameClass(s.ClassName, classFilter)).ToList();
		List<RollCallItem> list6 = new List<RollCallItem>();
		List<RollCallItem> list7 = new List<RollCallItem>();
		int num3 = 0;
		foreach (AttendanceStudentInfo item2 in list5)
		{
			int num4 = ((!item2.IsPresent) ? 1 : 0);
			string text = (item2.IsPresent ? "在线" : ((item2.Device != null && !item2.Device.IsVirtual) ? "离线" : "未知"));
			if (item2.IsRollCallConflict)
			{
				num3++;
			}
			if (item2.TempRollCallNumber.HasValue)
			{
				list6.Add(MakeItem(item2, item2.TempRollCallNumber.Value.ToString(), item2.TempRollCallNumber.Value, num4, text));
				continue;
			}
			string label2 = (item2.IsRollCallConflict ? (text + " (⚠\ufe0f与 " + item2.ConflictStudentName + " 冲突)") : text);
			list7.Add(MakeItem(item2, "—", 0, item2.IsRollCallConflict ? 3 : num4, label2));
		}
		SubmittedItemsControl.ItemsSource = list6.OrderBy((RollCallItem x) => x.OrderKey).ToList();
		PendingItemsControl.ItemsSource = list7.OrderBy<RollCallItem, string>((RollCallItem x) => x.StudentNumber, StringComparer.Ordinal).ToList();
		int count = list4.Count;
		int num5 = list4.Count((AttendanceStudentInfo s) => s.TempRollCallNumber.HasValue);
		SubmittedCountText.Text = num5.ToString();
		TotalCountText.Text = $" / {count}";
		PendingCountText.Text = (count - num5).ToString();
		ConflictCountText.Text = list4.Count((AttendanceStudentInfo s) => s.IsRollCallConflict).ToString();
		OnlineCountText.Text = list4.Count((AttendanceStudentInfo s) => s.IsPresent).ToString();
		OfflineCountText.Text = list4.Count((AttendanceStudentInfo s) => !s.IsPresent).ToString();
		CountText.Text = $"共 {_sourceStudents.Count} 人";
	}

	private void CollectRollCallOrders_Click(object sender, RoutedEventArgs e)
	{
		if (VerifyEmployeeId("请输入您的上网工号以确认身份："))
		{
			StartCollection();
		}
	}

	private bool VerifyEmployeeId(string prompt)
	{
		string text = null;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Huawei\\Secospace Agent\\Config", writable: false);
			text = registryKey?.GetValue("CurrentIBMUser") as string;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("读取教师工号异常", ex);
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			MessageBox.Show("未检测到当前登录的教师工号（注册表项不存在或为空），操作已被拒绝。", "校验失败", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
		InputDialog inputDialog = new InputDialog("身份验证", prompt)
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() != true)
		{
			return false;
		}
		if (string.Equals(inputDialog.InputText?.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		MessageBox.Show("工号校验不匹配，操作已被拒绝！", "验证失败", MessageBoxButton.OK, MessageBoxImage.Hand);
		return false;
	}

	private void StartCollection()
	{
		_isCollecting = true;
		foreach (AttendanceStudentInfo sourceStudent in _sourceStudents)
		{
			sourceStudent.TempRollCallNumber = null;
			sourceStudent.IsRollCallConflict = false;
			sourceStudent.ConflictStudentName = string.Empty;
		}
		_viewModel.BroadcastMessageAsync(new RollCallCollectStartMessage());
		StartSyncTimer();
		Refresh();
	}

	public void ResendStartMessageIfNeeded(string clientId)
	{
		if (!_isCollecting)
		{
			return;
		}
		DeviceInfo deviceInfo = _viewModel.Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
		if (deviceInfo != null)
		{
			bool ambiguous;
			AttendanceStudentInfo attendanceStudentInfo = ResolveStudent(deviceInfo.RegistryStudentNumber, deviceInfo.StudentName, clientId, out ambiguous);
			if (attendanceStudentInfo != null && attendanceStudentInfo.Status == AttendanceStatus.Normal)
			{
				_viewModel.SendToClientAsync(clientId, new RollCallCollectStartMessage
				{
					PreviouslySubmittedNumber = attendanceStudentInfo.TempRollCallNumber
				});
				SimpleLogger.Info($"[点名收集] 向重连上线的 {attendanceStudentInfo.ClassName}·{attendanceStudentInfo.StudentName} ({clientId}) 补发收集消息，已填点名号: {attendanceStudentInfo.TempRollCallNumber?.ToString() ?? "无"}");
			}
		}
	}

	private AttendanceStudentInfo? ResolveStudent(string? studentNumber, string? studentName, string? clientId, out bool ambiguous)
	{
		ambiguous = false;
		if (!string.IsNullOrWhiteSpace(clientId))
		{
			AttendanceStudentInfo attendanceStudentInfo = _sourceStudents.FirstOrDefault((AttendanceStudentInfo s) => s.Device != null && s.Device.ClientId == clientId);
			if (attendanceStudentInfo != null)
			{
				return attendanceStudentInfo;
			}
		}
		if (!string.IsNullOrWhiteSpace(studentNumber))
		{
			AttendanceStudentInfo attendanceStudentInfo2 = _sourceStudents.FirstOrDefault((AttendanceStudentInfo s) => ClassMatchHelper.SafeEquals(s.StudentNumber, studentNumber));
			if (attendanceStudentInfo2 != null)
			{
				return attendanceStudentInfo2;
			}
		}
		if (string.IsNullOrWhiteSpace(studentName))
		{
			return null;
		}
		string devClass = _viewModel.Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.ClassName;
		if (!string.IsNullOrWhiteSpace(devClass))
		{
			AttendanceStudentInfo attendanceStudentInfo3 = _sourceStudents.FirstOrDefault((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, devClass) && ClassMatchHelper.SafeEquals(s.StudentName, studentName));
			if (attendanceStudentInfo3 != null)
			{
				return attendanceStudentInfo3;
			}
		}
		List<AttendanceStudentInfo> list = _sourceStudents.Where((AttendanceStudentInfo s) => ClassMatchHelper.SafeEquals(s.StudentName, studentName)).ToList();
		if (list.Count == 1)
		{
			return list[0];
		}
		if (list.Count > 1)
		{
			ambiguous = true;
		}
		return null;
	}

	public void HandleStudentSubmit(string registryStudentNumber, string studentName, string clientId, int rollCallNumber)
	{
		if (!_isCollecting)
		{
			return;
		}
		bool ambiguous;
		AttendanceStudentInfo student = ResolveStudent(registryStudentNumber, studentName, clientId, out ambiguous);
		if (student == null)
		{
			string reason = (ambiguous ? "系统检测到合班中存在同名同学且无法确认您的身份，请先完成学号认证后再提交点名号" : "您尚未登录认证，请先登录认证后再提交点名号");
			SimpleLogger.Info($"[点名收集] 来自 {studentName} (ClientId={clientId}) 的上报未能匹配学生{(ambiguous ? "（合班重名歧义）" : "")}，已退回。");
			_viewModel.SendToClientAsync(clientId, new RollCallCollectRejectMessage
			{
				ConflictStudentName = string.Empty,
				Reason = reason
			});
			return;
		}
		if (student.Status != AttendanceStatus.Normal)
		{
			SimpleLogger.Info($"[点名收集] {student.StudentName} 考勤状态为 {student.Status}，已退回。");
			_viewModel.SendToClientAsync(clientId, new RollCallCollectRejectMessage
			{
				ConflictStudentName = string.Empty,
				Reason = "您的考勤状态非正常在读（" + student.StatusLabel + "），无法提交点名号"
			});
			return;
		}
		int newNum = rollCallNumber;
		List<AttendanceStudentInfo> list = _sourceStudents.Where((AttendanceStudentInfo s) => s.Status == AttendanceStatus.Normal && s != student && s.TempRollCallNumber == newNum).ToList();
		if (list.Count > 0)
		{
			foreach (AttendanceStudentInfo item in list)
			{
				item.TempRollCallNumber = null;
				item.IsRollCallConflict = true;
				item.ConflictStudentName = DescribeStudent(student);
				if (item.IsPresent && item.Device != null && !item.Device.IsVirtual)
				{
					_viewModel.SendToClientAsync(item.Device.ClientId, new RollCallCollectRejectMessage
					{
						ConflictStudentName = DescribeStudent(student),
						Reason = "与 " + DescribeStudent(student) + " 冲突"
					});
				}
			}
			student.TempRollCallNumber = null;
			student.IsRollCallConflict = true;
			string text = string.Join("、", list.Select(DescribeStudent));
			student.ConflictStudentName = text;
			if (student.IsPresent && student.Device != null && !student.Device.IsVirtual)
			{
				_viewModel.SendToClientAsync(student.Device.ClientId, new RollCallCollectRejectMessage
				{
					ConflictStudentName = text,
					Reason = "与 " + text + " 冲突"
				});
			}
		}
		else
		{
			student.TempRollCallNumber = newNum;
			student.IsRollCallConflict = false;
			student.ConflictStudentName = string.Empty;
		}
		Refresh();
	}

	private string DescribeStudent(AttendanceStudentInfo s)
	{
		if (!HasMultipleClasses || string.IsNullOrWhiteSpace(s.ClassName))
		{
			return s.StudentName;
		}
		return s.ClassName + "·" + s.StudentName;
	}

	private async void FinishCollect_Click(object sender, RoutedEventArgs e)
	{
		StopSyncTimer();
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		foreach (AttendanceStudentInfo sourceStudent in _sourceStudents)
		{
			if (sourceStudent.Status == AttendanceStatus.Normal && sourceStudent.TempRollCallNumber.HasValue && !string.IsNullOrWhiteSpace(sourceStudent.StudentNumber))
			{
				dictionary[sourceStudent.StudentNumber] = sourceStudent.TempRollCallNumber.Value;
			}
		}
		string text = (HasMultipleClasses ? $"合班收集_{string.Join("+", _classNames)}_{DateTime.Now:yyyyMMdd_HHmmss}" : $"收集名单_{DateTime.Now:yyyyMMdd_HHmmss}");
		InputDialog inputDialog = new InputDialog("收集完成", "请为本次收集的名册命名（将创建新版本）：", text)
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() == true)
		{
			string text2 = (string.IsNullOrWhiteSpace(inputDialog.InputText) ? text : inputDialog.InputText.Trim());
			RollCallVersion rollCallVersion = RollCallOrderRegistry.Instance.CreateVersion(text2, dictionary);
			_viewModel.BroadcastMessageAsync(new RollCallCollectEndMessage
			{
				IsCancelled = false
			});
			_isCollecting = false;
			LoadVersionList();
			Refresh();
			if (MessageBox.Show("名册「" + text2 + "」已在本地保存！\n\n是否同时同步上传至云端（DynamoDB），以便在其他教师电脑上直接加载？", "云端备份", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				await UploadVersionToCloudAsync(rollCallVersion.Id, rollCallVersion.Name, rollCallVersion.Orders);
			}
			else
			{
				MessageBox.Show("保存成功（仅保留在本地）！", "操作成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
		}
		else if (MessageBox.Show("确定要放弃本次收集的临时点名号吗？", "确认放弃", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
		{
			_viewModel.BroadcastMessageAsync(new RollCallCollectEndMessage
			{
				IsCancelled = true
			});
			_isCollecting = false;
			LoadVersionList();
			Refresh();
		}
		else
		{
			StartSyncTimer();
		}
	}

	private void CancelCollect_Click(object sender, RoutedEventArgs e)
	{
		if (MessageBox.Show("确定要取消本次点名号填写吗？所有已提交的临时点名号将不会保存。", "确认取消", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
		{
			StopSyncTimer();
			_viewModel.BroadcastMessageAsync(new RollCallCollectEndMessage
			{
				IsCancelled = true
			});
			_isCollecting = false;
			Refresh();
		}
	}

	private void StartSyncTimer()
	{
		if (_autoSyncTimer == null)
		{
			_autoSyncTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(10.0)
			};
			_autoSyncTimer.Tick += AutoSyncTimer_Tick;
		}
		_autoSyncTimer.Start();
		SimpleLogger.Info("[点名收集] 自动同步检测定时器已启动 (10s 间隔)");
	}

	private void StopSyncTimer()
	{
		if (_autoSyncTimer != null)
		{
			_autoSyncTimer.Stop();
			SimpleLogger.Info("[点名收集] 自动同步检测定时器已停止");
		}
	}

	private void AutoSyncTimer_Tick(object? sender, EventArgs e)
	{
		PerformSyncAndResend(isManual: false);
	}

	private void ResendToUnsubmitted_Click(object sender, RoutedEventArgs e)
	{
		PerformSyncAndResend(isManual: true);
	}

	private void PerformSyncAndResend(bool isManual)
	{
		if (!_isCollecting)
		{
			return;
		}
		_viewModel.RefreshAttendancePresence();
		int num = 0;
		foreach (AttendanceStudentInfo sourceStudent in _sourceStudents)
		{
			if (sourceStudent.Status == AttendanceStatus.Normal && sourceStudent.IsPresent && sourceStudent.Device != null && !sourceStudent.Device.IsVirtual && !sourceStudent.TempRollCallNumber.HasValue)
			{
				_viewModel.SendToClientAsync(sourceStudent.Device.ClientId, new RollCallCollectStartMessage
				{
					PreviouslySubmittedNumber = null
				});
				num++;
			}
		}
		Refresh();
		if (isManual)
		{
			SyncStatusText.Text = $"已向 {num} 人补发";
			DispatcherTimer clearTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(3.0)
			};
			clearTimer.Tick += delegate
			{
				SyncStatusText.Text = "";
				clearTimer.Stop();
			};
			clearTimer.Start();
		}
		if (num > 0 || isManual)
		{
			SimpleLogger.Info($"[点名收集] 同步检测已执行，补发={num}, 手动={isManual}");
		}
		else
		{
			SimpleLogger.Debug("[点名收集] 定时同步检测已执行 (无待补发)");
		}
	}

	private void ExportAttendance_Click(object sender, RoutedEventArgs e)
	{
		bool flag = false;
		if (HasMultipleClasses)
		{
			MessageBoxResult messageBoxResult = MessageBox.Show("当前为合班点名。\n\n「是」= 每个班级各导出一个文件（推荐，方便分别交给班主任）\n「否」= 合并导出为一个文件\n「取消」= 不导出", "导出方式", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
			if (messageBoxResult == MessageBoxResult.Cancel)
			{
				return;
			}
			flag = messageBoxResult == MessageBoxResult.Yes;
		}
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Filter = "CSV 文件 (*.csv)|*.csv",
			FileName = (flag ? $"考勤_{DateTime.Now:yyyyMMdd_HHmm}.csv" : $"考勤_{ClassMatchHelper.ToSafeFileName(string.Join("+", _classNames))}_{DateTime.Now:yyyyMMdd_HHmm}.csv")
		};
		if (saveFileDialog.ShowDialog() != true)
		{
			return;
		}
		try
		{
			List<string> list = new List<string>();
			if (flag)
			{
				string path = Path.GetDirectoryName(saveFileDialog.FileName) ?? ".";
				string value = DateTime.Now.ToString("yyyyMMdd_HHmm");
				foreach (string cls in _classNames)
				{
					List<AttendanceStudentInfo> list2 = _sourceStudents.Where((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, cls)).ToList();
					if (list2.Count != 0)
					{
						string text = Path.Combine(path, $"考勤_{ClassMatchHelper.ToSafeFileName(cls)}_{value}.csv");
						File.WriteAllText(text, BuildCsv(list2), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
						list.Add(text);
					}
				}
			}
			else
			{
				File.WriteAllText(saveFileDialog.FileName, BuildCsv(_sourceStudents), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
				list.Add(saveFileDialog.FileName);
			}
			if (list.Count == 0)
			{
				MessageBox.Show("没有可导出的数据。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				return;
			}
			SimpleLogger.Info($"[点名] 考勤已导出 {list.Count} 个文件");
			if (MessageBox.Show($"已导出 {list.Count} 个文件：\n\n" + string.Join("\n", list.Select(Path.GetFileName)) + "\n\n是否打开所在文件夹？", "导出成功", MessageBoxButton.YesNo, MessageBoxImage.Asterisk) == MessageBoxResult.Yes)
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "explorer.exe",
					Arguments = "/select,\"" + list[0] + "\"",
					UseShellExecute = true
				});
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("导出考勤失败", ex);
			MessageBox.Show("导出失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private string BuildCsv(IEnumerable<AttendanceStudentInfo> students)
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
		handler.AppendLiteral("# 导出时间,");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
		handler.AppendLiteral("# 班级,");
		handler.AppendFormatted(string.Join(" + ", _classNames));
		stringBuilder4.AppendLine(ref handler);
		stringBuilder.AppendLine("点名号,班级,学号,姓名,到课状态,考勤状态");
		List<AttendanceStudentInfo> list = students.OrderBy((AttendanceStudentInfo s) => GetClassIndex(s.ClassName)).ThenBy(delegate(AttendanceStudentInfo s)
		{
			int value2;
			int defaultOrder2 = (_studentDefaultOrders.TryGetValue(KeyOf(s), out value2) ? value2 : 9999);
			return RollCallOrderRegistry.Instance.GetOrder(s.StudentNumber, defaultOrder2);
		}).ToList();
		int num = 0;
		int num2 = 0;
		foreach (AttendanceStudentInfo item in list)
		{
			int value;
			int defaultOrder = (_studentDefaultOrders.TryGetValue(KeyOf(item), out value) ? value : 9999);
			int order = RollCallOrderRegistry.Instance.GetOrder(item.StudentNumber, defaultOrder);
			string text = ((item.Status != AttendanceStatus.Normal) ? "—" : (item.IsPresent ? "在线" : ((item.Device != null && !item.Device.IsVirtual) ? "离线" : "未知")));
			string text2 = item.Status switch
			{
				AttendanceStatus.Withdrawn => "退学", 
				AttendanceStatus.OnLeave => "休学", 
				AttendanceStatus.EliteClass => "精英班", 
				AttendanceStatus.ProjectClass => "项目班", 
				AttendanceStatus.LongTermOfficialLeave => "长期公假", 
				AttendanceStatus.SickLeave => "病假", 
				AttendanceStatus.PersonalLeave => "事假", 
				AttendanceStatus.OfficialLeave => "公假", 
				AttendanceStatus.Excused => "请假", 
				_ => "在读", 
			};
			if (item.Status == AttendanceStatus.Normal)
			{
				num2++;
				if (item.IsPresent)
				{
					num++;
				}
			}
			stringBuilder.AppendLine(string.Join(",", order, Csv(item.ClassName), Csv(item.StudentNumber), Csv(item.StudentName), text, text2));
		}
		stringBuilder.AppendLine();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
		handler.AppendLiteral("# 在读人数,");
		handler.AppendFormatted(num2);
		stringBuilder5.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
		handler.AppendLiteral("# 到课人数,");
		handler.AppendFormatted(num);
		stringBuilder6.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
		handler.AppendLiteral("# 到课率,");
		handler.AppendFormatted((num2 > 0) ? $"{(double)num * 100.0 / (double)num2:F1}%" : "—");
		stringBuilder7.AppendLine(ref handler);
		return stringBuilder.ToString();
	}

	private static string Csv(string? value)
	{
		string text = value ?? string.Empty;
		if (text.Length > 0 && text[0] == '0' && text.All(char.IsDigit))
		{
			text = "\t" + text;
		}
		if (text.Contains(',') || text.Contains('"') || text.Contains('\n'))
		{
			return "\"" + text.Replace("\"", "\"\"") + "\"";
		}
		return text;
	}

	private void LoadVersionList()
	{
		string currentActiveId = RollCallOrderRegistry.Instance.ActiveVersionId;
		List<VersionItemViewModel> list = (from v in RollCallOrderRegistry.Instance.GetVersions()
			select new VersionItemViewModel
			{
				Id = v.Id,
				Name = v.Name,
				IsSystem = v.IsSystem,
				IsSynced = v.IsSynced,
				InfoText = ((!v.IsSystem) ? $"包含 {v.Orders.Count} 个自定义点名号" : (HasMultipleClasses ? "系统默认名单（按班级分段编号）" : "系统默认名单"))
			}).ToList();
		VersionListBox.SelectionChanged -= VersionListBox_SelectionChanged;
		VersionListBox.ItemsSource = list;
		VersionItemViewModel versionItemViewModel = list.FirstOrDefault((VersionItemViewModel x) => x.Id == currentActiveId);
		VersionListBox.SelectedItem = versionItemViewModel;
		if (versionItemViewModel == null && list.Count > 0)
		{
			VersionListBox.SelectedIndex = 0;
		}
		VersionListBox.SelectionChanged += VersionListBox_SelectionChanged;
		CheckOrderConflicts();
	}

	private void CheckOrderConflicts()
	{
		if (!HasMultipleClasses)
		{
			OrderConflictBorder.Visibility = Visibility.Collapsed;
			return;
		}
		string activeId = RollCallOrderRegistry.Instance.ActiveVersionId;
		if (activeId == "default")
		{
			OrderConflictBorder.Visibility = Visibility.Collapsed;
			return;
		}
		RollCallVersion rollCallVersion = RollCallOrderRegistry.Instance.GetVersions().FirstOrDefault((RollCallVersion v) => v.Id == activeId);
		if (rollCallVersion == null || rollCallVersion.Orders.Count == 0)
		{
			OrderConflictBorder.Visibility = Visibility.Collapsed;
			return;
		}
		HashSet<string> validSn = new HashSet<string>(from s in _sourceStudents
			select s.StudentNumber into s
			where !string.IsNullOrWhiteSpace(s)
			select s, StringComparer.OrdinalIgnoreCase);
		List<int> list = (from kv in rollCallVersion.Orders
			where validSn.Contains(kv.Key)
			group kv by kv.Value into g
			where g.Count() > 1
			select g.Key into n
			orderby n
			select n).ToList();
		if (list.Count == 0)
		{
			OrderConflictBorder.Visibility = Visibility.Collapsed;
			return;
		}
		OrderConflictText.Text = $"⚠\ufe0f 名单「{rollCallVersion.Name}」存在 {list.Count} 个重复点名号：" + string.Join("、", list.Take(10)) + ((list.Count > 10) ? " …" : "");
		OrderConflictBorder.Visibility = Visibility.Visible;
	}

	private void FixOrderConflict_Click(object sender, RoutedEventArgs e)
	{
		string activeId = RollCallOrderRegistry.Instance.ActiveVersionId;
		RollCallVersion active = RollCallOrderRegistry.Instance.GetVersions().FirstOrDefault((RollCallVersion v) => v.Id == activeId);
		if (active == null || active.IsSystem || MessageBox.Show("将把「" + active.Name + "」按班级重新分段编号：\n\n" + string.Join("\n", _classNames.Select((string c, int i) => $"  {c} → {i * 100 + 1} 起")) + "\n\n班内的相对顺序保持不变。确定继续吗？", "按班级分段重排", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
		{
			return;
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<int, AttendanceStudentInfo> item in from s in _sourceStudents
			where !string.IsNullOrWhiteSpace(s.StudentNumber)
			group s by GetClassIndex(s.ClassName))
		{
			int num = ((item.Key == int.MaxValue) ? (_classNames.Count * 100) : (item.Key * 100));
			List<AttendanceStudentInfo> list = item.OrderBy(delegate(AttendanceStudentInfo s)
			{
				int value;
				int num3 = (_studentDefaultOrders.TryGetValue(KeyOf(s), out value) ? value : 9999);
				int value2;
				return (!active.Orders.TryGetValue(s.StudentNumber, out value2)) ? num3 : value2;
			}).ToList();
			int num2 = 1;
			foreach (AttendanceStudentInfo item2 in list)
			{
				dictionary[item2.StudentNumber] = num + num2++;
			}
		}
		RollCallOrderRegistry.Instance.ReplaceOrders(activeId, dictionary);
		LoadVersionList();
		Refresh();
		MessageBox.Show("已按班级分段重排完成。如需在其他电脑使用，请点 ☁\ufe0f 重新同步到云端。", "重排完成", MessageBoxButton.OK, MessageBoxImage.Asterisk);
	}

	private void VersionListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (VersionListBox.SelectedItem is VersionItemViewModel versionItemViewModel)
		{
			RollCallOrderRegistry.Instance.SelectVersion(versionItemViewModel.Id);
			CheckOrderConflicts();
			Refresh();
		}
	}

	private async void RenameVersion_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is Button { Tag: var tag }))
		{
			return;
		}
		VersionItemViewModel item = tag as VersionItemViewModel;
		if (item == null)
		{
			return;
		}
		InputDialog inputDialog = new InputDialog("重命名版本", "请输入新的版本名称：", item.Name)
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() != true || string.IsNullOrWhiteSpace(inputDialog.InputText))
		{
			return;
		}
		RollCallOrderRegistry.Instance.RenameVersion(item.Id, inputDialog.InputText.Trim());
		if (item.IsSynced)
		{
			RollCallVersion rollCallVersion = RollCallOrderRegistry.Instance.GetVersions().FirstOrDefault((RollCallVersion v) => v.Id == item.Id);
			if (rollCallVersion != null)
			{
				await UploadVersionToCloudAsync(rollCallVersion.Id, rollCallVersion.Name, rollCallVersion.Orders);
			}
		}
		LoadVersionList();
	}

	private async void DeleteVersion_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is Button { Tag: VersionItemViewModel tag }))
		{
			return;
		}
		if (tag.IsSystem)
		{
			MessageBox.Show("系统默认版本无法删除！", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else if (MessageBox.Show("确定要删除版本「" + tag.Name + "」吗？", "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
		{
			RollCallOrderRegistry.Instance.DeleteVersion(tag.Id);
			if (tag.IsSynced)
			{
				await DeleteVersionCloudAsync(tag.Id);
			}
			LoadVersionList();
			Refresh();
		}
	}

	private async void SyncToCloud_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is Button { Tag: var tag }))
		{
			return;
		}
		VersionItemViewModel item = tag as VersionItemViewModel;
		if (item == null)
		{
			return;
		}
		if (item.IsSystem)
		{
			MessageBox.Show("系统默认版本无需同步！", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		RollCallVersion rollCallVersion = RollCallOrderRegistry.Instance.GetVersions().FirstOrDefault((RollCallVersion v) => v.Id == item.Id);
		if (rollCallVersion != null)
		{
			await UploadVersionToCloudAsync(rollCallVersion.Id, rollCallVersion.Name, rollCallVersion.Orders);
		}
	}

	private async void RefreshCloud_Click(object sender, RoutedEventArgs e)
	{
		RefreshCloudBtn.IsEnabled = false;
		int num = await SyncCloudVersionsAsync();
		RefreshCloudBtn.IsEnabled = true;
		MessageBox.Show((num > 0) ? $"已从云端加载 {num} 个名单版本。" : "云端暂无可加载的名单版本。", "同步完成", MessageBoxButton.OK, MessageBoxImage.Asterisk);
	}

	private async Task<int> SyncCloudVersionsAsync()
	{
		int imported = 0;
		try
		{
			foreach (string cls in _classNames)
			{
				string requestUri = StudentApiBase + "/roll_call_versions?class_name=" + Uri.EscapeDataString(cls);
				HttpResponseMessage httpResponseMessage = await _viewModel.HttpClient.GetAsync(requestUri);
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					continue;
				}
				CloudVersionsResponse cloudVersionsResponse = JsonConvert.DeserializeObject<CloudVersionsResponse>(await httpResponseMessage.Content.ReadAsStringAsync());
				if (cloudVersionsResponse?.Versions == null)
				{
					continue;
				}
				foreach (CloudVersionItem version in cloudVersionsResponse.Versions)
				{
					string name = (HasMultipleClasses ? ("[" + cls + "] " + version.VersionName) : version.VersionName);
					RollCallOrderRegistry.Instance.ImportCloudVersion(version.VersionId, name, version.Orders, HasMultipleClasses);
					imported++;
				}
			}
			LoadVersionList();
			Refresh();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("从云端同步点名版本失败", ex);
		}
		return imported;
	}

	private async Task UploadVersionToCloudAsync(string id, string name, Dictionary<string, int> orders)
	{
		_ = 1;
		try
		{
			string url = StudentApiBase + "/roll_call_versions";
			List<string> errors = new List<string>();
			int uploaded = 0;
			foreach (string cls in _classNames)
			{
				HashSet<string> classStudentNumbers = (from s in _sourceStudents
					where ClassMatchHelper.SameClass(s.ClassName, cls)
					select s.StudentNumber into s
					where !string.IsNullOrWhiteSpace(s)
					select s).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
				Dictionary<string, int> dictionary = orders;
				if (HasMultipleClasses)
				{
					dictionary = orders.Where<KeyValuePair<string, int>>((KeyValuePair<string, int> kv) => classStudentNumbers.Contains(kv.Key)).ToDictionary((KeyValuePair<string, int> kv) => kv.Key, (KeyValuePair<string, int> kv) => kv.Value);
					if (dictionary.Count == 0)
					{
						SimpleLogger.Info($"[点名] 版本「{name}」不含 {cls} 的学生，跳过上传");
						continue;
					}
				}
				var value = new
				{
					class_name = cls,
					version_id = id,
					version_name = name,
					orders = dictionary
				};
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url)
				{
					Content = new StringContent(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json")
				};
				request.Headers.TryAddWithoutValidation("x-admin-token", "ClassRecords-Admin-2026!");
				HttpResponseMessage httpResponseMessage = await _viewModel.HttpClient.SendAsync(request);
				if (httpResponseMessage.IsSuccessStatusCode)
				{
					uploaded++;
					continue;
				}
				List<string> list = errors;
				string text = cls;
				list.Add(text + ": " + await httpResponseMessage.Content.ReadAsStringAsync());
			}
			if (errors.Count == 0)
			{
				RollCallOrderRegistry.Instance.MarkAsSynced(id, synced: true);
				LoadVersionList();
				MessageBox.Show($"名册「{name}」已成功同步上传至云端（{uploaded} 个班级）！", "同步成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				MessageBox.Show("部分班级上传云端失败：\n" + string.Join("\n", errors), "同步失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("上传名册至云端异常", ex);
			MessageBox.Show("上传遭遇异常：" + ex.Message, "同步异常", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private async Task DeleteVersionCloudAsync(string id)
	{
		try
		{
			foreach (string className in _classNames)
			{
				string requestUri = $"{StudentApiBase}/roll_call_versions?class_name={Uri.EscapeDataString(className)}&version_id={Uri.EscapeDataString(id)}";
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Delete, requestUri);
				request.Headers.TryAddWithoutValidation("x-admin-token", "ClassRecords-Admin-2026!");
				await _viewModel.HttpClient.SendAsync(request);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("从云端删除名册版本异常", ex);
		}
	}

	private void MenuCopyStudentName_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: RollCallItem dataContext }))
		{
			return;
		}
		string text = dataContext.StudentName?.Trim() ?? string.Empty;
		if (!string.IsNullOrEmpty(text))
		{
			try
			{
				Clipboard.SetDataObject(text, copy: true);
				_viewModel.StatusText = "已复制学生姓名：" + text;
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("复制姓名失败: " + ex.Message);
			}
		}
	}

	private void MenuCopyStudentNumber_Click(object sender, RoutedEventArgs e)
	{
		if (!(sender is FrameworkElement { DataContext: RollCallItem dataContext }))
		{
			return;
		}
		string text = dataContext.StudentNumber?.Trim() ?? string.Empty;
		if (!string.IsNullOrEmpty(text))
		{
			try
			{
				Clipboard.SetDataObject(text, copy: true);
				_viewModel.StatusText = "已复制学号：" + text;
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("复制学号失败: " + ex.Message);
			}
		}
	}

	private void SetItemStatus(object sender, AttendanceStatus newStatus)
	{
		if (sender is FrameworkElement { DataContext: RollCallItem { SourceStudent: not null } dataContext })
		{
			_viewModel.SetStudentAttendanceStatus(dataContext.SourceStudent, newStatus);
			Refresh();
		}
	}

	private void MenuMarkSickLeave_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.SickLeave);
	}

	private void MenuMarkPersonalLeave_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.PersonalLeave);
	}

	private void MenuMarkOfficialLeave_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.OfficialLeave);
	}

	private void MenuMarkExcused_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.Excused);
	}

	private void MenuMarkEliteClass_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.EliteClass);
	}

	private void MenuMarkProjectClass_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.ProjectClass);
	}

	private void MenuMarkLongTermOfficialLeave_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.LongTermOfficialLeave);
	}

	private void MenuMarkOnLeave_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.OnLeave);
	}

	private void MenuMarkWithdrawn_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.Withdrawn);
	}

	private void MenuRestoreNormal_Click(object sender, RoutedEventArgs e)
	{
		SetItemStatus(sender, AttendanceStatus.Normal);
	}

	public void NotifyStudentStatusChanged(AttendanceStudentInfo student)
	{
		Refresh();
	}

}
