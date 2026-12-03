using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shared.Enums;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;

namespace TeacherApp.Views;

public partial class SeatLayoutEditorWindow : Window
{
	private readonly IEnumerable<DeviceInfo> _sourceDevices;

	private readonly List<DeviceInfo> _allDevices;

	private readonly TcpTeacherServer? _tcpServer;

	private readonly TeacherConfig? _config;

	private readonly Action<SeatLayoutConfig>? _onSaved;

	private DispatcherTimer? _deviceRefreshDebounceTimer;

	private INotifyCollectionChanged? _notifyCollection;

	private SeatLayoutConfig _layout;

	private static readonly FontFamily EditorFontFamily = new FontFamily("Segoe UI, Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei UI");

	private SeatSlot? _selectedSlot;

	private bool _isUpdatingDimensions;

	public const int MaxClassroomSeats = 100;

	private readonly HashSet<SeatSlot> _selectedSlots = new HashSet<SeatSlot>();

	private readonly HashSet<SeatSlot> _preRubberbandSelection = new HashSet<SeatSlot>();

	private Point? _dragStartPoint;

	private Point? _rubberbandStart;

	private bool _isRubberbanding;

	private bool _justFinishedRubberband;

	private readonly Stack<string> _undoStack = new Stack<string>();

	private readonly Stack<string> _redoStack = new Stack<string>();

	private const int MaxHistorySteps = 30;

	private Point? _unassignedDragStart;

	private bool _hasUserEdits;

	private bool _isCalibrating;

	private static readonly (SeatNumberingOrder Order, string Name)[] NumberingOrderOptions = new(SeatNumberingOrder, string)[14]
	{
		(SeatNumberingOrder.ByRow, "逐行编号 (左→右)"),
		(SeatNumberingOrder.ByRowReverse, "逐行编号 (右→左)"),
		(SeatNumberingOrder.ByColumn, "逐列编号 (前→后)"),
		(SeatNumberingOrder.ByColumnReverse, "逐列编号 (右→左 / 逆列)"),
		(SeatNumberingOrder.ByGroupDoubleColumns, "双列对排组 (左→右)"),
		(SeatNumberingOrder.ByGroupDoubleColumnsReverse, "双列对排组 (右→左)"),
		(SeatNumberingOrder.ByFacingPairs, "面对面对排长桌组 (左→右)"),
		(SeatNumberingOrder.ByFacingPairsReverse, "面对面对排长桌组 (右→左)"),
		(SeatNumberingOrder.BySnake, "蛇形 S 走向 (左起)"),
		(SeatNumberingOrder.BySnakeReverse, "蛇形 S 走向 (右起)"),
		(SeatNumberingOrder.ByAisleGroupsRow, "按走道左右大组·逐行 (左→右)"),
		(SeatNumberingOrder.ByAisleGroupsRowReverse, "按走道左右大组·逐行 (右→左)"),
		(SeatNumberingOrder.ByAisleGroupsCol, "按走道前后大区·逐列 (前→后)"),
		(SeatNumberingOrder.ByAisleGroupsColReverse, "按走道前后大区·逐列 (后→前)")
	};

	private double _zoomScale = 1.0;


























	private bool CanExpandGrid(int targetRows, int targetCols, out string error)
	{
		int num = targetRows * targetCols;
		if (num > 100)
		{
			error = $"机房规模最多支持 {100} 个机位（当前操作将扩展至 {targetRows}排 × {targetCols}列 = {num} 个机位）。";
			return false;
		}
		error = string.Empty;
		return true;
	}

	public SeatLayoutEditorWindow(string roomName, IEnumerable<DeviceInfo> devices, TcpTeacherServer? tcpServer, TeacherConfig? config, Action<SeatLayoutConfig>? onSaved = null)
	{
		_isUpdatingDimensions = true;
		InitializeComponent();
		_sourceDevices = devices;
		_allDevices = devices.Where((DeviceInfo d) => !d.IsVirtual).ToList();
		_tcpServer = tcpServer;
		_config = config;
		_onSaved = onSaved;
		SubscribeDeviceEvents();
		base.KeyDown += SeatLayoutEditorWindow_KeyDown;
		base.Closing += SeatLayoutEditorWindow_Closing;
		UnassignedListBox.PreviewMouseLeftButtonUp += delegate
		{
			_unassignedDragStart = null;
		};
		CanvasContainer.LostMouseCapture += delegate
		{
			if (_isRubberbanding)
			{
				_isRubberbanding = false;
				_rubberbandStart = null;
				SelectionBox.Visibility = Visibility.Collapsed;
				RenderGrid();
			}
		};
		string liveSubnet = DetectCurrentLiveSubnet();
		SeatLayoutConfig seatLayoutConfig = null;
		if (!string.IsNullOrWhiteSpace(liveSubnet))
		{
			seatLayoutConfig = SeatLayoutConfig.FindLayoutByIp(liveSubnet.Replace(".*", ".1"));
		}
		string roomName2 = ((!string.IsNullOrWhiteSpace(roomName)) ? roomName : "未识别机房");
		if (seatLayoutConfig != null && !string.IsNullOrWhiteSpace(seatLayoutConfig.RoomName))
		{
			roomName2 = seatLayoutConfig.RoomName;
		}
		else if (!string.IsNullOrWhiteSpace(roomName))
		{
			roomName2 = roomName;
		}
		else if (!string.IsNullOrWhiteSpace(LicenseService.CurrentRoomName))
		{
			roomName2 = LicenseService.CurrentRoomName;
		}
		_layout = seatLayoutConfig ?? SeatLayoutConfig.Load(roomName2);
		if (string.IsNullOrWhiteSpace(_layout.RoomName))
		{
			_layout.RoomName = roomName2;
		}
		if (!string.IsNullOrWhiteSpace(liveSubnet))
		{
			_layout.IpSubnet = liveSubnet;
		}
		InitializeNumberingOrders();
		_layout.ReNumberSlots(GetCurrentOrder());
		ApplyLayoutToUi();
		_isUpdatingDimensions = false;
		int value = _allDevices.Count((DeviceInfo d) => d.Status != ClientStatus.Offline);
		StatusTextBlock.Text = $"✅ 现场已自动识别场地【{_layout.RoomName}】（现场网段: {_layout.IpSubnet}），当前局域网在线学生机 {value} 台。";
		base.Loaded += async delegate
		{
			try
			{
				SeatLayoutConfig seatLayoutConfig2 = await SeatLayoutService.LoadLayoutAsync(_layout.RoomName, _config);
				if (seatLayoutConfig2 != null && seatLayoutConfig2.Slots.Count > 0)
				{
					if (_hasUserEdits || _undoStack.Count > 0)
					{
						SimpleLogger.Info("[机位排布] 本地已有用户编辑，忽略后台异步云端排布覆盖");
					}
					else
					{
						_layout = seatLayoutConfig2;
						if (!string.IsNullOrWhiteSpace(liveSubnet))
						{
							_layout.IpSubnet = liveSubnet;
						}
						ApplyLayoutToUi();
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[机位排布] 异步拉取云端布局失败: " + ex.Message);
			}
		};
	}

	private string DetectCurrentLiveSubnet()
	{
		IPAddress address2;
		string text = (from s in (from d in _allDevices
				where d.Status != ClientStatus.Offline
				select d.IpAddress into ip
				where IPAddress.TryParse(ip, out address2)
				select ip).Select(delegate(string ip)
			{
				string[] array3 = ip.Split('.');
				return (array3.Length == 4) ? $"{array3[0]}.{array3[1]}.{array3[2]}.*" : string.Empty;
			})
			where !string.IsNullOrEmpty(s)
			group s by s into g
			orderby g.Count() descending
			select g.Key).FirstOrDefault();
		if (!string.IsNullOrEmpty(text))
		{
			return text;
		}
		string text2 = _config?.AdvertiseAddress;
		if (!string.IsNullOrWhiteSpace(text2) && IPAddress.TryParse(text2, out IPAddress _))
		{
			string[] array = text2.Split('.');
			if (array.Length == 4)
			{
				return $"{array[0]}.{array[1]}.{array[2]}.*";
			}
		}
		try
		{
			IPAddress iPAddress = NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true).FirstOrDefault((NetworkInterfaceInfo n) => n.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(n.Address) && !n.Address.ToString().StartsWith("169.254."))?.Address;
			if (iPAddress == null)
			{
				iPAddress = NetworkHelper.GetLocalIPv4Addresses().FirstOrDefault((NetworkInterfaceInfo n) => n.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(n.Address) && !n.Address.ToString().StartsWith("169.254."))?.Address;
			}
			if (iPAddress != null)
			{
				string[] array2 = iPAddress.ToString().Split('.');
				if (array2.Length == 4)
				{
					return $"{array2[0]}.{array2[1]}.{array2[2]}.*";
				}
			}
		}
		catch
		{
		}
		return "192.168.1.*";
	}

	private void QuickCentralAisle_Click(object sender, RoutedEventArgs e)
	{
		if (_layout != null)
		{
			int num = _layout.Cols / 2 - 1;
			if (num >= 0)
			{
				RecordState("中央走道");
				_layout.AisleCols = new List<int> { num };
				ApplyLayoutToUi();
				StatusTextBlock.Text = "\ud83d\udeaa 已在机房正中央拉开一条宽阔纵向中央走廊";
			}
		}
	}

	private void QuickDoubleColAisle_Click(object sender, RoutedEventArgs e)
	{
		if (_layout != null)
		{
			List<int> list = new List<int>();
			for (int i = 1; i < _layout.Cols - 1; i += 2)
			{
				list.Add(i);
			}
			RecordState("双列走道");
			_layout.AisleCols = list;
			ApplyLayoutToUi();
			StatusTextBlock.Text = "\ud83d\udeaa 已按每两列拉开一条纵向走道（双列对排布局）";
		}
	}

	private void QuickHorizontalAisle_Click(object sender, RoutedEventArgs e)
	{
		if (_layout != null)
		{
			int num = _layout.Rows / 2 - 1;
			if (num >= 0)
			{
				RecordState("横向走道");
				_layout.AisleRows = new List<int> { num };
				ApplyLayoutToUi();
				StatusTextBlock.Text = "\ud83d\udeaa 已在前后大区中间拉开一条宽阔横走道";
			}
		}
	}

	private void ClearAisles_Click(object sender, RoutedEventArgs e)
	{
		if (_layout != null)
		{
			RecordState("并拢走道");
			_layout.AisleCols.Clear();
			_layout.AisleRows.Clear();
			ApplyLayoutToUi();
			StatusTextBlock.Text = "已移除所有走道间隙，所有电脑紧凑平铺";
		}
	}

	private void MoveSelectedLeft_Click(object sender, RoutedEventArgs e)
	{
		MoveSelectedSlots(0, -1);
	}

	private void MoveSelectedRight_Click(object sender, RoutedEventArgs e)
	{
		MoveSelectedSlots(0, 1);
	}

	private void MoveSelectedUp_Click(object sender, RoutedEventArgs e)
	{
		MoveSelectedSlots(1, 0);
	}

	private void MoveSelectedDown_Click(object sender, RoutedEventArgs e)
	{
		MoveSelectedSlots(-1, 0);
	}

	private void MoveSelectedSlots(int deltaRow, int deltaCol)
	{
		if (_selectedSlots.Count == 0)
		{
			MessageBox.Show("请先用鼠标在网格中【按住拖动拉框】多选一批机位，或者按住 Ctrl 点击多选，然后即可整体平移！", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		int num = _selectedSlots.Min((SeatSlot s) => s.Row);
		int num2 = _selectedSlots.Max((SeatSlot s) => s.Row);
		int num3 = _selectedSlots.Min((SeatSlot s) => s.Col);
		int num4 = _selectedSlots.Max((SeatSlot s) => s.Col);
		int num5 = num + deltaRow;
		int num6 = num2 + deltaRow;
		int num7 = num3 + deltaCol;
		int num8 = num4 + deltaCol;
		if (num5 < 0 || num7 < 0)
		{
			StatusTextBlock.Text = "⚠\ufe0f 已到达机房近端/左侧最边缘，无法继续向该方向平移。";
			return;
		}
		int targetCols = Math.Max(_layout.Cols, num8 + 1);
		int targetRows = Math.Max(_layout.Rows, num6 + 1);
		if (!CanExpandGrid(targetRows, targetCols, out string error))
		{
			StatusTextBlock.Text = "⚠\ufe0f 平移将导致" + error;
			return;
		}
		if (_selectedSlots.Count == 1)
		{
			SeatSlot seatSlot = _selectedSlots.First();
			int targetR = seatSlot.Row + deltaRow;
			int targetC = seatSlot.Col + deltaCol;
			SeatSlot seatSlot2 = _layout.Slots.FirstOrDefault((SeatSlot x) => x.Row == targetR && x.Col == targetC);
			if (seatSlot2 != null && (!string.IsNullOrWhiteSpace(seatSlot2.IpAddress) || !string.IsNullOrWhiteSpace(seatSlot2.MachineName)) && seatSlot2 != null)
			{
				RecordState("平移对调机位");
				string ipAddress = seatSlot2.IpAddress;
				string machineName = seatSlot2.MachineName;
				string macAddress = seatSlot2.MacAddress;
				int facing = seatSlot2.Facing;
				bool isDisabled = seatSlot2.IsDisabled;
				seatSlot2.IpAddress = seatSlot.IpAddress;
				seatSlot2.MachineName = seatSlot.MachineName;
				seatSlot2.MacAddress = seatSlot.MacAddress;
				seatSlot2.Facing = seatSlot.Facing;
				seatSlot2.IsDisabled = seatSlot.IsDisabled;
				seatSlot.IpAddress = ipAddress;
				seatSlot.MachineName = machineName;
				seatSlot.MacAddress = macAddress;
				seatSlot.Facing = facing;
				seatSlot.IsDisabled = isDisabled;
				_selectedSlots.Clear();
				_selectedSlots.Add(seatSlot2);
				_selectedSlot = seatSlot2;
				_layout.ReNumberSlots(GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"\ud83d\udd04 已将当前电脑与目标机位 (#{seatSlot2.SeatNumber:D2}) 对调位置！可继续按方向键推移。";
				return;
			}
		}
		else
		{
			List<SeatSlot> list = (from s in _selectedSlots
				select _layout.Slots.FirstOrDefault((SeatSlot x) => x.Row == s.Row + deltaRow && x.Col == s.Col + deltaCol) into target
				where target != null && !_selectedSlots.Contains(target) && (!string.IsNullOrWhiteSpace(target.IpAddress) || !string.IsNullOrWhiteSpace(target.MachineName))
				select target).ToList();
			if (list.Count > 0)
			{
				SeatSlot seatSlot3 = list[0];
				string value = (string.IsNullOrWhiteSpace(seatSlot3.MachineName) ? seatSlot3.IpAddress : seatSlot3.MachineName);
				StatusTextBlock.Text = $"⚠\ufe0f 平移目标位置包含未选中的电脑【{value}】(机位 #{seatSlot3.SeatNumber:D2})，为防止覆盖数据已取消移动。";
				return;
			}
		}
		RecordState("平移选区");
		int num9 = num8 + 1 - _layout.Cols;
		for (int num10 = 0; num10 < num9; num10++)
		{
			_layout.InsertCol(_layout.Cols, GetCurrentOrder());
		}
		int num11 = num6 + 1 - _layout.Rows;
		for (int num12 = 0; num12 < num11; num12++)
		{
			_layout.InsertRow(_layout.Rows, GetCurrentOrder());
		}
		var list2 = _selectedSlots.Select((SeatSlot s) => new
		{
			Source = s,
			TargetRow = s.Row + deltaRow,
			TargetCol = s.Col + deltaCol,
			IpAddress = s.IpAddress,
			MachineName = s.MachineName,
			MacAddress = s.MacAddress,
			Facing = s.Facing,
			IsDisabled = s.IsDisabled
		}).ToList();
		foreach (var item2 in list2)
		{
			item2.Source.IpAddress = string.Empty;
			item2.Source.MachineName = string.Empty;
			item2.Source.MacAddress = string.Empty;
			item2.Source.IsDisabled = false;
			item2.Source.Facing = 0;
		}
		HashSet<SeatSlot> hashSet = new HashSet<SeatSlot>();
		foreach (var item in list2)
		{
			SeatSlot seatSlot4 = _layout.Slots.FirstOrDefault((SeatSlot x) => x.Row == item.TargetRow && x.Col == item.TargetCol);
			if (seatSlot4 != null)
			{
				seatSlot4.IpAddress = item.IpAddress;
				seatSlot4.MachineName = item.MachineName;
				seatSlot4.MacAddress = item.MacAddress;
				seatSlot4.Facing = item.Facing;
				seatSlot4.IsDisabled = item.IsDisabled;
				hashSet.Add(seatSlot4);
			}
		}
		_selectedSlots.Clear();
		foreach (SeatSlot item3 in hashSet)
		{
			_selectedSlots.Add(item3);
		}
		_selectedSlot = ((_selectedSlots.Count == 1) ? _selectedSlots.First() : null);
		_layout.ReNumberSlots(GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"\ud83c\udf89 已将选中的 {list2.Count} 个机位整体平移！可继续点击箭头或按键盘方向键移动。";
	}

	private void AddRow_Click(object sender, RoutedEventArgs e)
	{
		if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
		{
			MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		RecordState("增加排");
		_layout.InsertRow(_layout.Rows, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"已在最上方增加第 {_layout.Rows} 排";
	}

	private void RemoveRow_Click(object sender, RoutedEventArgs e)
	{
		if (_layout.Rows <= 1)
		{
			MessageBox.Show("机房至少需要保留 1 排。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		RecordState("删除排");
		_layout.DeleteRow(_layout.Rows - 1, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"已删除最上方一排，当前共 {_layout.Rows} 排";
	}

	private void AddCol_Click(object sender, RoutedEventArgs e)
	{
		if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
		{
			MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		RecordState("增加列");
		_layout.InsertCol(_layout.Cols, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"已在最右侧增加第 {_layout.Cols} 列";
	}

	private void RemoveCol_Click(object sender, RoutedEventArgs e)
	{
		if (_layout.Cols <= 1)
		{
			MessageBox.Show("机房至少需要保留 1 列。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		RecordState("删除列");
		_layout.DeleteCol(_layout.Cols - 1, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"已删除最右侧一列，当前共 {_layout.Cols} 列";
	}

	private void InitializeNumberingOrders()
	{
		NumberingOrderComboBox.Items.Clear();
		(SeatNumberingOrder, string)[] numberingOrderOptions = NumberingOrderOptions;
		for (int i = 0; i < numberingOrderOptions.Length; i++)
		{
			(SeatNumberingOrder, string) tuple = numberingOrderOptions[i];
			NumberingOrderComboBox.Items.Add(tuple.Item2);
		}
		SyncNumberingComboBoxSelection();
	}

	private void SyncNumberingComboBoxSelection()
	{
		if (_layout == null || NumberingOrderComboBox == null)
		{
			return;
		}
		for (int i = 0; i < NumberingOrderOptions.Length; i++)
		{
			if (NumberingOrderOptions[i].Order == _layout.NumberingOrder)
			{
				NumberingOrderComboBox.SelectedIndex = i;
				return;
			}
		}
		if (!NumberingOrderComboBox.Items.Contains("⚙\ufe0f 自定义参数编号"))
		{
			NumberingOrderComboBox.Items.Add("⚙\ufe0f 自定义参数编号");
		}
		NumberingOrderComboBox.SelectedItem = "⚙\ufe0f 自定义参数编号";
	}

	private SeatNumberingOrder GetCurrentOrder()
	{
		int selectedIndex = NumberingOrderComboBox.SelectedIndex;
		if (selectedIndex >= 0 && selectedIndex < NumberingOrderOptions.Length)
		{
			return NumberingOrderOptions[selectedIndex].Order;
		}
		return _layout?.NumberingOrder ?? SeatNumberingOrder.ByRow;
	}

	private void NumberingOrderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_isUpdatingDimensions || _layout == null)
		{
			return;
		}
		int selectedIndex = NumberingOrderComboBox.SelectedIndex;
		if (selectedIndex >= 0 && selectedIndex < NumberingOrderOptions.Length)
		{
			SeatNumberingOrder item = NumberingOrderOptions[selectedIndex].Order;
			RecordState("编号规则");
			_layout.NumberingOrder = item;
			_layout.ReNumberSlots(item);
			RenderGrid();
			RefreshUnassignedList();
			string text;
			switch (item)
			{
			case SeatNumberingOrder.ByAisleGroupsRow:
			case SeatNumberingOrder.ByAisleGroupsRowReverse:
				text = ((_layout.AisleCols.Count > 0) ? $"已按走道将机房划分为 {_layout.AisleCols.Count + 1} 个纵向大组依次连续编号" : "提示：当前机房未开纵向走道，可点击列缝隙添加走道切分大组");
				break;
			case SeatNumberingOrder.ByAisleGroupsCol:
			case SeatNumberingOrder.ByAisleGroupsColReverse:
				text = ((_layout.AisleRows.Count > 0) ? $"已按横走道将机房划分为 {_layout.AisleRows.Count + 1} 个前后大区逐列编号" : "提示：当前机房未开横向走道；若需按前后大区独立排列，可点击排缝隙添加横走道");
				break;
			default:
				text = "已按【" + NumberingOrderOptions[selectedIndex].Name + "】重新刷新座位编号";
				break;
			}
			string text2 = text;
			StatusTextBlock.Text = text2;
		}
	}

	private void AdvancedNumbering_Click(object sender, RoutedEventArgs e)
	{
		if (_layout == null)
		{
			return;
		}
		Window dialog = new Window
		{
			Title = "⚙\ufe0f 高级机位编号规则配置",
			Width = 460.0,
			Height = 520.0,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Owner = this,
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(20.0)
		};
		TextBlock element = new TextBlock
		{
			Text = "可自由组合正交扫描轴、走道大组划分、双向翻转及起始序号：",
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0),
			TextWrapping = TextWrapping.Wrap
		};
		stackPanel.Children.Add(element);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "1. 基础走向 (扫描主轴):",
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Foreground = Brushes.White
		});
		ComboBox axisCombo = new ComboBox
		{
			Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
			Foreground = Brushes.Black,
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0)
		};
		axisCombo.Items.Add("逐行扫描 (自前向后，横向遍历)");
		axisCombo.Items.Add("逐列扫描 (自左向右，纵向遍历)");
		axisCombo.Items.Add("双列对排组 (每两列合为一个纵向大组)");
		axisCombo.Items.Add("面对面对排长桌组 (每两行合为一个横向大组)");
		ComboBox comboBox = axisCombo;
		int selectedIndex;
		switch (_layout.NumberingOrder)
		{
		case SeatNumberingOrder.ByColumn:
		case SeatNumberingOrder.ByColumnReverse:
		case SeatNumberingOrder.ByAisleGroupsCol:
		case SeatNumberingOrder.ByAisleGroupsColReverse:
			selectedIndex = 1;
			break;
		case SeatNumberingOrder.ByGroupDoubleColumns:
		case SeatNumberingOrder.ByGroupDoubleColumnsReverse:
			selectedIndex = 2;
			break;
		case SeatNumberingOrder.ByFacingPairs:
		case SeatNumberingOrder.ByFacingPairsReverse:
			selectedIndex = 3;
			break;
		default:
			selectedIndex = 0;
			break;
		}
		comboBox.SelectedIndex = selectedIndex;
		stackPanel2.Children.Add(axisCombo);
		stackPanel.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		stackPanel3.Children.Add(new TextBlock
		{
			Text = "2. 走道大组切分 (岛屿连续编号):",
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Foreground = Brushes.White
		});
		CheckBox checkBox = new CheckBox();
		checkBox.Content = "根据走道将机房切分为独立大组/岛屿 (优先排完左组再排右组)";
		checkBox.Foreground = Brushes.White;
		CheckBox checkBox2 = checkBox;
		SeatNumberingOrder numberingOrder = _layout.NumberingOrder;
		bool value = (uint)(numberingOrder - 10) <= 3u;
		checkBox2.IsChecked = value;
		checkBox.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		CheckBox chkGroupByAisle = checkBox;
		checkBox2 = new CheckBox();
		checkBox2.Content = "大组岛屿之间从右往左依次遍历 (先排右侧大组)";
		checkBox2.Foreground = Brushes.White;
		checkBox = checkBox2;
		numberingOrder = _layout.NumberingOrder;
		value = ((numberingOrder == SeatNumberingOrder.ByAisleGroupsRowReverse || numberingOrder == SeatNumberingOrder.ByAisleGroupsColReverse) ? true : false);
		checkBox.IsChecked = value;
		checkBox2.Margin = new Thickness(16.0, 0.0, 0.0, 0.0);
		CheckBox chkGroupsRtl = checkBox2;
		stackPanel3.Children.Add(chkGroupByAisle);
		stackPanel3.Children.Add(chkGroupsRtl);
		stackPanel.Children.Add(stackPanel3);
		StackPanel stackPanel4 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		stackPanel4.Children.Add(new TextBlock
		{
			Text = "3. 方向与走线微调:",
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Foreground = Brushes.White
		});
		checkBox = new CheckBox();
		checkBox.Content = "水平从右向左编号 (Right-to-Left)";
		checkBox.Foreground = Brushes.White;
		checkBox2 = checkBox;
		numberingOrder = _layout.NumberingOrder;
		value = (uint)(numberingOrder - 5) <= 4u;
		checkBox2.IsChecked = value;
		checkBox.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		CheckBox chkRtl = checkBox;
		CheckBox chkBackToFront = new CheckBox
		{
			Content = "垂直从后向前倒序编号 (Back-to-Front)",
			Foreground = Brushes.White,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		checkBox2 = new CheckBox();
		checkBox2.Content = "蛇形往复走线 (S形反转交替)";
		checkBox2.Foreground = Brushes.White;
		checkBox = checkBox2;
		numberingOrder = _layout.NumberingOrder;
		value = ((numberingOrder == SeatNumberingOrder.BySnake || numberingOrder == SeatNumberingOrder.BySnakeReverse) ? true : false);
		checkBox.IsChecked = value;
		CheckBox chkSnake = checkBox2;
		stackPanel4.Children.Add(chkRtl);
		stackPanel4.Children.Add(chkBackToFront);
		stackPanel4.Children.Add(chkSnake);
		stackPanel.Children.Add(stackPanel4);
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		stackPanel5.Children.Add(new TextBlock
		{
			Text = "4. 起始序号:",
			FontWeight = FontWeights.Bold,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			Foreground = Brushes.White
		});
		TextBox startNumberBox = new TextBox
		{
			Text = "1",
			Width = 70.0,
			Padding = new Thickness(4.0),
			Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
			Foreground = Brushes.White,
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105))
		};
		stackPanel5.Children.Add(startNumberBox);
		stackPanel5.Children.Add(new TextBlock
		{
			Text = "号 (通常为 1，多机房连续编号可设为 101/201 等)",
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			FontSize = 11.0
		});
		stackPanel.Children.Add(stackPanel5);
		StackPanel stackPanel6 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 20.0)
		};
		RadioButton element2 = new RadioButton
		{
			Content = "应用于全机房所有可用机位",
			Foreground = Brushes.White,
			IsChecked = true,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		RadioButton rbSelected = new RadioButton
		{
			Content = $"仅应用于当前选区 ({_selectedSlots.Count} 台机位)",
			Foreground = Brushes.White,
			IsEnabled = (_selectedSlots.Count > 1)
		};
		if (_selectedSlots.Count > 1)
		{
			rbSelected.IsChecked = true;
		}
		stackPanel6.Children.Add(element2);
		stackPanel6.Children.Add(rbSelected);
		stackPanel.Children.Add(stackPanel6);
		StackPanel stackPanel7 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button button = new Button
		{
			Content = "取消",
			Width = 75.0,
			Height = 30.0,
			Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			Cursor = Cursors.Hand
		};
		button.Click += delegate
		{
			dialog.Close();
		};
		Button button2 = new Button
		{
			Content = "应用编号规则",
			Width = 110.0,
			Height = 30.0,
			Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)),
			Foreground = Brushes.White,
			FontWeight = FontWeights.SemiBold,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand
		};
		button2.Click += delegate
		{
			if (!int.TryParse(startNumberBox.Text.Trim(), out var result) || result < 1)
			{
				MessageBox.Show("请输入大于 0 的有效起始序号（如 1）。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			else
			{
				SeatScanAxis axis = axisCombo.SelectedIndex switch
				{
					1 => SeatScanAxis.ColumnFirst, 
					2 => SeatScanAxis.DoubleColumnPairs, 
					3 => SeatScanAxis.FacingPairs, 
					_ => SeatScanAxis.RowFirst, 
				};
				SeatNumberingOptions options = new SeatNumberingOptions
				{
					Axis = axis,
					GroupByAisles = (chkGroupByAisle.IsChecked == true),
					GroupsRightToLeft = (chkGroupsRtl.IsChecked == true),
					RightToLeft = (chkRtl.IsChecked == true),
					BackToFront = (chkBackToFront.IsChecked == true),
					IsSnake = (chkSnake.IsChecked == true),
					StartNumber = result,
					TargetSlots = ((rbSelected.IsChecked == true) ? _selectedSlots : null)
				};
				RecordState("高级编号规则配置");
				_layout.ReNumberSlots(options);
				if (rbSelected.IsChecked != true)
				{
					_layout.NumberingOrder = SeatNumberingOrder.Custom;
				}
				SyncNumberingComboBoxSelection();
				RenderGrid();
				RefreshUnassignedList();
				StatusTextBlock.Text = ((rbSelected.IsChecked == true) ? $"已为选中的 {_selectedSlots.Count} 个机位重新从 #{result:D2} 连续编号" : "已按高级自定义编号规则重新为全机房机位分配序号");
				dialog.Close();
			}
		};
		stackPanel7.Children.Add(button);
		stackPanel7.Children.Add(button2);
		stackPanel.Children.Add(stackPanel7);
		dialog.Content = stackPanel;
		dialog.ShowDialog();
	}

	private void RecordState(string? actionName = null)
	{
		if (_layout == null || _isUpdatingDimensions)
		{
			return;
		}
		_hasUserEdits = true;
		try
		{
			string text = JsonSerializer.Serialize(_layout);
			if (_undoStack.Count > 0 && _undoStack.Peek() == text)
			{
				return;
			}
			_undoStack.Push(text);
			if (_undoStack.Count > 30)
			{
				string[] array = _undoStack.ToArray();
				_undoStack.Clear();
				for (int num = 29; num >= 0; num--)
				{
					_undoStack.Push(array[num]);
				}
			}
			_redoStack.Clear();
			UpdateUndoRedoButtonState();
		}
		catch
		{
		}
	}

	private void Undo()
	{
		if (_undoStack.Count == 0)
		{
			return;
		}
		try
		{
			string item = JsonSerializer.Serialize(_layout);
			_redoStack.Push(item);
			if (_redoStack.Count > 30)
			{
				string[] array = _redoStack.ToArray();
				_redoStack.Clear();
				for (int num = 29; num >= 0; num--)
				{
					_redoStack.Push(array[num]);
				}
			}
			SeatLayoutConfig seatLayoutConfig = JsonSerializer.Deserialize<SeatLayoutConfig>(_undoStack.Pop());
			if (seatLayoutConfig != null)
			{
				_layout = seatLayoutConfig;
				_selectedSlot = null;
				_selectedSlots.Clear();
				ApplyLayoutToUi();
				StatusTextBlock.Text = "↩\ufe0f 已撤销上一步操作。按 Ctrl+Y 或 Ctrl+Shift+Z 可重做。";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[机位排布] 撤销失败: " + ex.Message);
		}
		finally
		{
			UpdateUndoRedoButtonState();
		}
	}

	private void Redo()
	{
		if (_redoStack.Count == 0)
		{
			return;
		}
		try
		{
			string item = JsonSerializer.Serialize(_layout);
			_undoStack.Push(item);
			if (_undoStack.Count > 30)
			{
				string[] array = _undoStack.ToArray();
				_undoStack.Clear();
				for (int num = 29; num >= 0; num--)
				{
					_undoStack.Push(array[num]);
				}
			}
			SeatLayoutConfig seatLayoutConfig = JsonSerializer.Deserialize<SeatLayoutConfig>(_redoStack.Pop());
			if (seatLayoutConfig != null)
			{
				_layout = seatLayoutConfig;
				_selectedSlot = null;
				_selectedSlots.Clear();
				ApplyLayoutToUi();
				StatusTextBlock.Text = "↪\ufe0f 已重做操作。";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[机位排布] 重做失败: " + ex.Message);
		}
		finally
		{
			UpdateUndoRedoButtonState();
		}
	}

	private void UpdateUndoRedoButtonState()
	{
		if (UndoButton != null)
		{
			UndoButton.IsEnabled = _undoStack.Count > 0;
		}
		if (RedoButton != null)
		{
			RedoButton.IsEnabled = _redoStack.Count > 0;
		}
	}

	private void Undo_Click(object sender, RoutedEventArgs e)
	{
		Undo();
	}

	private void Redo_Click(object sender, RoutedEventArgs e)
	{
		Redo();
	}

	private void SelectAllSlots()
	{
		if (_layout == null)
		{
			return;
		}
		List<SeatSlot> list = _layout.Slots.Where((SeatSlot s) => !s.IsDisabled).ToList();
		if (list.Count == 0)
		{
			return;
		}
		_selectedSlots.Clear();
		foreach (SeatSlot item in list)
		{
			_selectedSlots.Add(item);
		}
		_selectedSlot = _selectedSlots.FirstOrDefault();
		RenderGrid();
		if (SelectedSlotHintText != null)
		{
			SelectedSlotHintText.Text = $"已全选机房全部 {_selectedSlots.Count} 个可用机位";
		}
		StatusTextBlock.Text = $"已全选机房全部 {_selectedSlots.Count} 个可用机位。可按方向键整体平移、按 Delete 撤下机器或通过右键批量操作。";
	}

	private void SeatLayoutEditorWindow_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.OriginalSource is TextBox || e.OriginalSource is PasswordBox)
		{
			return;
		}
		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
		{
			if (e.Key == Key.Z)
			{
				if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
				{
					Redo();
				}
				else
				{
					Undo();
				}
				e.Handled = true;
				return;
			}
			if (e.Key == Key.Y)
			{
				Redo();
				e.Handled = true;
				return;
			}
			if (e.Key == Key.A)
			{
				SelectAllSlots();
				e.Handled = true;
				return;
			}
		}
		if (_selectedSlots.Count == 0 && _selectedSlot == null)
		{
			return;
		}
		switch (e.Key)
		{
		case Key.Left:
			MoveSelectedSlots(0, -1);
			e.Handled = true;
			break;
		case Key.Right:
			MoveSelectedSlots(0, 1);
			e.Handled = true;
			break;
		case Key.Up:
			MoveSelectedSlots(1, 0);
			e.Handled = true;
			break;
		case Key.Down:
			MoveSelectedSlots(-1, 0);
			e.Handled = true;
			break;
		case Key.Escape:
			_selectedSlots.Clear();
			_selectedSlot = null;
			RenderGrid();
			SelectedSlotHintText.Text = "就绪。可在顶端/左侧边缘增列加排，或按住鼠标左键划区多选。";
			StatusTextBlock.Text = "已取消选中机位。";
			e.Handled = true;
			break;
		case Key.Back:
		case Key.Delete:
		{
			List<SeatSlot> list = _selectedSlots.Where((SeatSlot s) => !string.IsNullOrWhiteSpace(s.IpAddress) || !string.IsNullOrWhiteSpace(s.MachineName)).ToList();
			if (_selectedSlot != null && !list.Contains(_selectedSlot) && (!string.IsNullOrWhiteSpace(_selectedSlot.IpAddress) || !string.IsNullOrWhiteSpace(_selectedSlot.MachineName)))
			{
				list.Add(_selectedSlot);
			}
			if (list.Count <= 0)
			{
				break;
			}
			RecordState("键盘清空机位电脑");
			foreach (SeatSlot item in list)
			{
				item.IpAddress = string.Empty;
				item.MachineName = string.Empty;
				item.MacAddress = string.Empty;
			}
			RenderGrid();
			RefreshUnassignedList();
			StatusTextBlock.Text = $"已撤下 {list.Count} 台机位上的电脑（退回右侧未排座列表）。可按 Ctrl+Z 撤销。";
			e.Handled = true;
			break;
		}
		}
	}

	private void CanvasContainer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
		while (dependencyObject != null && dependencyObject != CanvasContainer)
		{
			if (dependencyObject is Button || dependencyObject is ButtonBase)
			{
				_dragStartPoint = null;
				return;
			}
			if (dependencyObject is Border { Tag: SeatSlot tag })
			{
				if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
				{
					if (_selectedSlots.Contains(tag))
					{
						_selectedSlots.Remove(tag);
					}
					else
					{
						_selectedSlots.Add(tag);
					}
					RenderGrid();
					StatusTextBlock.Text = $"已选中 {_selectedSlots.Count} 个机位";
					e.Handled = true;
					_dragStartPoint = null;
				}
				else
				{
					_dragStartPoint = e.GetPosition(CanvasContainer);
				}
				return;
			}
			dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
		}
		_dragStartPoint = e.GetPosition(CanvasContainer);
	}

	private void CanvasContainer_PreviewMouseMove(object sender, MouseEventArgs e)
	{
		if (!_isRubberbanding && _dragStartPoint.HasValue && e.LeftButton == MouseButtonState.Pressed)
		{
			Vector vector = e.GetPosition(CanvasContainer) - _dragStartPoint.Value;
			if (Math.Abs(vector.X) > 5.0 || Math.Abs(vector.Y) > 5.0)
			{
				_isRubberbanding = true;
				_rubberbandStart = _dragStartPoint;
				CanvasContainer.CaptureMouse();
				_preRubberbandSelection.Clear();
				if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
				{
					foreach (SeatSlot selectedSlot in _selectedSlots)
					{
						_preRubberbandSelection.Add(selectedSlot);
					}
				}
				else
				{
					_selectedSlots.Clear();
				}
				SelectionBox.Visibility = Visibility.Visible;
			}
		}
		if (!_isRubberbanding || !_rubberbandStart.HasValue)
		{
			return;
		}
		Point position = e.GetPosition(CanvasContainer);
		double num = Math.Min(_rubberbandStart.Value.X, position.X);
		double num2 = Math.Min(_rubberbandStart.Value.Y, position.Y);
		double width = Math.Abs(position.X - _rubberbandStart.Value.X);
		double height = Math.Abs(position.Y - _rubberbandStart.Value.Y);
		Canvas.SetLeft(SelectionBox, num);
		Canvas.SetTop(SelectionBox, num2);
		SelectionBox.Width = width;
		SelectionBox.Height = height;
		Rect rect = new Rect(num, num2, width, height);
		_selectedSlots.Clear();
		foreach (SeatSlot item in _preRubberbandSelection)
		{
			_selectedSlots.Add(item);
		}
		foreach (object child in SeatsGrid.Children)
		{
			if (!(child is Border { Tag: SeatSlot tag } border))
			{
				continue;
			}
			try
			{
				Rect rect2 = border.TransformToAncestor(CanvasContainer).TransformBounds(new Rect(0.0, 0.0, border.ActualWidth, border.ActualHeight));
				if (rect.IntersectsWith(rect2))
				{
					_selectedSlots.Add(tag);
				}
				RestoreSlotCardAppearance(border, tag);
			}
			catch
			{
			}
		}
	}

	private void CanvasContainer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		_dragStartPoint = null;
		if (_isRubberbanding)
		{
			_isRubberbanding = false;
			_rubberbandStart = null;
			SelectionBox.Visibility = Visibility.Collapsed;
			CanvasContainer.ReleaseMouseCapture();
			e.Handled = true;
			if (_selectedSlots.Count > 0)
			{
				_justFinishedRubberband = true;
				StatusTextBlock.Text = $"\ud83c\udf89 已划区选中 {_selectedSlots.Count} 个机位！右键可批量操作（批量设为空位/切换面对面/清空）。";
				RenderGrid();
			}
			else
			{
				StatusTextBlock.Text = "就绪。可在顶端/左侧边缘增列加排，或按住鼠标左键划区多选。";
			}
		}
	}

	private void ApplyLayoutToUi()
	{
		if (_layout != null)
		{
			_isUpdatingDimensions = true;
			if (_layout.Rows < 1)
			{
				_layout.Rows = 6;
			}
			if (_layout.Cols < 1)
			{
				_layout.Cols = 6;
			}
			_selectedSlots.RemoveWhere((SeatSlot s) => !_layout.Slots.Contains(s));
			if (_selectedSlot != null && !_layout.Slots.Contains(_selectedSlot))
			{
				_selectedSlot = null;
			}
			if (_selectedSlots.Count == 1 && _selectedSlot == null)
			{
				_selectedSlot = _selectedSlots.First();
			}
			RowsCountText.Text = $"{_layout.Rows}排";
			ColsCountText.Text = $"{_layout.Cols}列";
			int num = _layout.Rows * _layout.Cols;
			int value = _layout.Slots.Count((SeatSlot s) => !s.IsDisabled);
			if (CapacityBadgeText != null)
			{
				CapacityBadgeText.Text = $"\ud83d\udcba {value}机位 (网格{num}/上限{100})";
				CapacityBadgeText.Foreground = ((num >= 100) ? new SolidColorBrush(Color.FromRgb(251, 191, 36)) : new SolidColorBrush(Color.FromRgb(56, 189, 248)));
			}
			CurrentRoomBadgeText.Text = (string.IsNullOrWhiteSpace(_layout.RoomName) ? "南4-201" : _layout.RoomName);
			CurrentSubnetBadgeText.Text = (string.IsNullOrWhiteSpace(_layout.IpSubnet) ? "自动检测中" : _layout.IpSubnet);
			PodiumRoomText.Text = _layout.RoomName + " · 现场网段: " + _layout.IpSubnet;
			UpdateLiveOnlineHeader();
			ColGroupsTextBox.Text = _layout.GetColGroupsString();
			RowGroupsTextBox.Text = _layout.GetRowGroupsString();
			SyncNumberingComboBoxSelection();
			_isUpdatingDimensions = false;
			RenderGrid();
			RefreshUnassignedList();
			UpdateUndoRedoButtonState();
		}
	}

	private void UpdateGroupTextInputs()
	{
		if (_layout != null && !_isUpdatingDimensions)
		{
			_isUpdatingDimensions = true;
			ColGroupsTextBox.Text = _layout.GetColGroupsString();
			RowGroupsTextBox.Text = _layout.GetRowGroupsString();
			RowsCountText.Text = $"{_layout.Rows}排";
			ColsCountText.Text = $"{_layout.Cols}列";
			_isUpdatingDimensions = false;
		}
	}

	private void ColGroupsTextBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			ApplyColGroupsFromInput();
			e.Handled = true;
		}
	}

	private void ColGroupsTextBox_LostFocus(object sender, RoutedEventArgs e)
	{
		ApplyColGroupsFromInput();
	}

	private void ApplyColGroupsFromInput()
	{
		if (_isUpdatingDimensions || _layout == null)
		{
			return;
		}
		string text = ColGroupsTextBox.Text.Trim();
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		string colGroupsString = _layout.GetColGroupsString();
		if (text == colGroupsString)
		{
			return;
		}
		List<int> list = SeatLayoutConfig.ParseGroupNumbers(text);
		if (list.Count == 0 || list.Sum() <= 0)
		{
			StatusTextBlock.Text = "⚠\ufe0f 列分组格式无效。请输入纯数字连写如【223】(代表2+2+3共7列) 或【2 4 2】。";
			ColGroupsTextBox.Text = colGroupsString;
			return;
		}
		int targetCols = list.Sum();
		if (!CanExpandGrid(_layout.Rows, targetCols, out string error))
		{
			MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			ColGroupsTextBox.Text = colGroupsString;
			return;
		}
		RecordState("列分区");
		_layout.ApplyColGroups(text, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"\ud83d\udd22 已按列分区【{text}】更新机房列排布，当前共 {_layout.Cols} 列并自动拉开走道。可按 Ctrl+Z 撤销。";
	}

	private void RowGroupsTextBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			ApplyRowGroupsFromInput();
			e.Handled = true;
		}
	}

	private void RowGroupsTextBox_LostFocus(object sender, RoutedEventArgs e)
	{
		ApplyRowGroupsFromInput();
	}

	private void ApplyRowGroupsFromInput()
	{
		if (_isUpdatingDimensions || _layout == null)
		{
			return;
		}
		string text = RowGroupsTextBox.Text.Trim();
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		string rowGroupsString = _layout.GetRowGroupsString();
		if (text == rowGroupsString)
		{
			return;
		}
		List<int> list = SeatLayoutConfig.ParseGroupNumbers(text);
		if (list.Count == 0 || list.Sum() <= 0)
		{
			StatusTextBlock.Text = "⚠\ufe0f 行分区格式无效。请输入纯数字如【33】(代表前3排后3排共6排)。";
			RowGroupsTextBox.Text = rowGroupsString;
			return;
		}
		int targetRows = list.Sum();
		if (!CanExpandGrid(targetRows, _layout.Cols, out string error))
		{
			MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			RowGroupsTextBox.Text = rowGroupsString;
			return;
		}
		RecordState("行分区");
		_layout.ApplyRowGroups(text, GetCurrentOrder());
		ApplyLayoutToUi();
		StatusTextBlock.Text = $"\ud83d\udd22 已按行分区【{text}】更新机房排数，当前共 {_layout.Rows} 排并自动拉开横走道。可按 Ctrl+Z 撤销。";
	}

	private void RenderGrid()
	{
		UpdateGroupTextInputs();
		SeatsGrid.Children.Clear();
		SeatsGrid.RowDefinitions.Clear();
		SeatsGrid.ColumnDefinitions.Clear();
		if (_selectedSlot != null && !_layout.Slots.Contains(_selectedSlot))
		{
			_selectedSlot = null;
		}
		if (_selectedSlots.Count > 1)
		{
			SelectedSlotHintText.Text = $"已多选 {_selectedSlots.Count} 个机位";
		}
		else if (_selectedSlot != null)
		{
			SelectedSlotHintText.Text = $"已选中 #{_selectedSlot.SeatNumber:D2} 机位";
		}
		else
		{
			SelectedSlotHintText.Text = "未选择机位";
		}
		int rows = _layout.Rows;
		int cols = _layout.Cols;
		for (int i = 0; i < cols; i++)
		{
			SeatsGrid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			SeatsGrid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
		}
		SeatsGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		for (int j = 0; j < rows; j++)
		{
			SeatsGrid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			if (j < rows - 1)
			{
				SeatsGrid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
			}
		}
		Border element = CreateTopEdgeRowAdder();
		Grid.SetRow(element, 0);
		Grid.SetColumn(element, 0);
		Grid.SetColumnSpan(element, 2 * cols);
		Panel.SetZIndex(element, 10);
		SeatsGrid.Children.Add(element);
		Border element2 = CreateRightEdgeColAdder();
		Grid.SetColumn(element2, 2 * cols - 1);
		Grid.SetRow(element2, 1);
		Grid.SetRowSpan(element2, 2 * rows - 1);
		Panel.SetZIndex(element2, 10);
		SeatsGrid.Children.Add(element2);
		foreach (SeatSlot slot in _layout.Slots)
		{
			Border element3 = CreateSeatCard(slot);
			int value = 1 + 2 * (rows - 1 - slot.Row);
			int value2 = 2 * slot.Col;
			Grid.SetRow(element3, value);
			Grid.SetColumn(element3, value2);
			SeatsGrid.Children.Add(element3);
		}
		for (int k = 0; k < cols - 1; k++)
		{
			UIElement element4 = ((!_layout.AisleCols.Contains(k)) ? CreateColGapInserter(k) : CreateColAisleStrip(k));
			Grid.SetColumn(element4, 2 * k + 1);
			Grid.SetRow(element4, 1);
			Grid.SetRowSpan(element4, 2 * rows - 1);
			Panel.SetZIndex(element4, 10);
			SeatsGrid.Children.Add(element4);
		}
		for (int l = 0; l < rows - 1; l++)
		{
			UIElement element5 = ((!_layout.AisleRows.Contains(l)) ? CreateRowGapInserter(l) : CreateRowAisleStrip(l));
			int value3 = 2 * (rows - 1 - l);
			Grid.SetRow(element5, value3);
			Grid.SetColumn(element5, 0);
			Grid.SetColumnSpan(element5, 2 * cols - 1);
			Panel.SetZIndex(element5, 10);
			SeatsGrid.Children.Add(element5);
		}
	}

	private Border CreateColAisleStrip(int colIndex)
	{
		Border strip = new Border
		{
			Width = 20.0,
			Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(68, 100, 116, 139)),
			BorderThickness = new Thickness(1.0, 0.0, 1.0, 0.0),
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(1.0, 2.0, 1.0, 2.0),
			Cursor = Cursors.Hand,
			ClipToBounds = false,
			ToolTip = "纵向走道：鼠标悬停可闭合或替换为电脑"
		};
		Grid grid = new Grid
		{
			ClipToBounds = false
		};
		Rectangle guideLine = new Rectangle
		{
			Width = 1.5,
			Stroke = new SolidColorBrush(Color.FromArgb(204, 239, 68, 68)),
			StrokeThickness = 1.5,
			StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Stretch,
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		grid.Children.Add(guideLine);
		TextBlock defaultText = new TextBlock
		{
			Text = "⇕",
			FontSize = 11.0,
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			IsHitTestVisible = false
		};
		grid.Children.Add(defaultText);
		Border topCue = new Border
		{
			Height = 20.0,
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(-28.0, 2.0, -28.0, 0.0),
			Background = new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(170, 239, 68, 68)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		topCue.Child = new TextBlock
		{
			Text = "▲ 顶端走道选项",
			FontSize = 9.5,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(topCue);
		Border hoverCard = new Border
		{
			Width = 98.0,
			Height = 62.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(-38.0, 0.0, -38.0, 0.0),
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 12.0,
				ShadowDepth = 3.0,
				Opacity = 0.5,
				Color = Colors.Black
			},
			Visibility = Visibility.Collapsed
		};
		Panel.SetZIndex(hoverCard, 99);
		TranslateTransform renderTransform = new TranslateTransform
		{
			Y = -6.0
		};
		hoverCard.RenderTransform = renderTransform;
		Action<MouseEventArgs> updateColAislePos = delegate(MouseEventArgs e)
		{
			Point position = e.GetPosition(strip);
			guideLine.Visibility = Visibility.Visible;
			if (position.Y <= 65.0 || hoverCard.IsMouseOver)
			{
				topCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Visible;
				defaultText.Visibility = Visibility.Collapsed;
				strip.Background = new SolidColorBrush(Color.FromArgb(68, 239, 68, 68));
			}
			else
			{
				hoverCard.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Visible;
				defaultText.Visibility = Visibility.Visible;
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button button = new Button
		{
			Content = "❌ 闭合走道",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Background = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
			ToolTip = "闭合此走道，两侧电脑吸附并拢"
		};
		button.Click += delegate
		{
			RecordState("闭合走道");
			_layout.AisleCols.Remove(colIndex);
			ApplyLayoutToUi();
			StatusTextBlock.Text = "已闭合走道，两侧电脑已吸附并拢。可按 Ctrl+Z 撤销。";
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = "➕ 变电脑",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			ToolTip = "在此走道处插入一列新电脑"
		};
		button2.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("走道变电脑");
				_layout.AisleCols.Remove(colIndex);
				_layout.InsertCol(colIndex + 1, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在原走道处插入新列，当前共 {_layout.Cols} 列。可按 Ctrl+Z 撤销。";
			}
		};
		stackPanel.Children.Add(button2);
		hoverCard.Child = stackPanel;
		grid.Children.Add(hoverCard);
		strip.Child = grid;
		strip.MouseEnter += delegate(object s, MouseEventArgs e)
		{
			Panel.SetZIndex(strip, 100);
			updateColAislePos(e);
		};
		strip.MouseMove += delegate(object s, MouseEventArgs e)
		{
			updateColAislePos(e);
		};
		strip.MouseLeave += delegate
		{
			if (!hoverCard.IsMouseOver)
			{
				Panel.SetZIndex(strip, 10);
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
				defaultText.Visibility = Visibility.Visible;
				hoverCard.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Collapsed;
				guideLine.Visibility = Visibility.Collapsed;
			}
		};
		hoverCard.MouseLeave += delegate
		{
			if (!strip.IsMouseOver)
			{
				Panel.SetZIndex(strip, 10);
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
				defaultText.Visibility = Visibility.Visible;
				hoverCard.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Collapsed;
				guideLine.Visibility = Visibility.Collapsed;
			}
		};
		return strip;
	}

	private Border CreateColGapInserter(int colIndex)
	{
		Border gap = new Border
		{
			Width = 6.0,
			Background = Brushes.Transparent,
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0),
			Cursor = Cursors.Hand,
			ClipToBounds = false,
			ToolTip = "列间隙：移至最顶端可插入新列或开走道"
		};
		Grid grid = new Grid
		{
			ClipToBounds = false
		};
		Rectangle guideLine = new Rectangle
		{
			Width = 1.5,
			Stroke = new SolidColorBrush(Color.FromArgb(204, 59, 130, 246)),
			StrokeThickness = 1.5,
			StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Stretch,
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		grid.Children.Add(guideLine);
		Border topCue = new Border
		{
			Height = 20.0,
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(-30.0, 2.0, -30.0, 0.0),
			Background = new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(170, 59, 130, 246)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		topCue.Child = new TextBlock
		{
			Text = "▲ 顶端插入列/道",
			FontSize = 9.5,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(topCue);
		Border hoverCard = new Border
		{
			Width = 98.0,
			Height = 62.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(-46.0, 0.0, -46.0, 0.0),
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 12.0,
				ShadowDepth = 3.0,
				Opacity = 0.5,
				Color = Colors.Black
			},
			Visibility = Visibility.Collapsed
		};
		Panel.SetZIndex(hoverCard, 99);
		TranslateTransform renderTransform = new TranslateTransform
		{
			Y = -6.0
		};
		hoverCard.RenderTransform = renderTransform;
		Action<MouseEventArgs> updateColGapPos = delegate(MouseEventArgs e)
		{
			Point position = e.GetPosition(gap);
			guideLine.Visibility = Visibility.Visible;
			if (position.Y <= 65.0 || hoverCard.IsMouseOver)
			{
				topCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Visible;
			}
			else
			{
				hoverCard.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Visible;
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button button = new Button
		{
			Content = "➕ 插入列",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
			ToolTip = "在两台电脑之间插入一列新电脑"
		};
		button.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("插入列");
				_layout.InsertCol(colIndex + 1, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在中间插入新列，当前共 {_layout.Cols} 列。可按 Ctrl+Z 撤销。";
			}
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = "\ud83d\udeaa 开走道",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Background = new SolidColorBrush(Color.FromRgb(217, 119, 6)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			ToolTip = "在两台电脑之间拉开一条走道"
		};
		button2.Click += delegate
		{
			RecordState("开走道");
			if (!_layout.AisleCols.Contains(colIndex))
			{
				_layout.AisleCols.Add(colIndex);
			}
			ApplyLayoutToUi();
			StatusTextBlock.Text = "已在两台电脑之间拉开一条走道。可按 Ctrl+Z 撤销。";
		};
		stackPanel.Children.Add(button2);
		hoverCard.Child = stackPanel;
		grid.Children.Add(hoverCard);
		gap.Child = grid;
		gap.MouseEnter += delegate(object s, MouseEventArgs e)
		{
			Panel.SetZIndex(gap, 100);
			updateColGapPos(e);
		};
		gap.MouseMove += delegate(object s, MouseEventArgs e)
		{
			updateColGapPos(e);
		};
		gap.MouseLeave += delegate
		{
			if (!hoverCard.IsMouseOver)
			{
				Panel.SetZIndex(gap, 10);
				guideLine.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Collapsed;
			}
		};
		hoverCard.MouseLeave += delegate
		{
			if (!gap.IsMouseOver)
			{
				Panel.SetZIndex(gap, 10);
				guideLine.Visibility = Visibility.Collapsed;
				topCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Collapsed;
			}
		};
		return gap;
	}

	private Border CreateRowAisleStrip(int rowIndex)
	{
		Border strip = new Border
		{
			Height = 20.0,
			Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(68, 100, 116, 139)),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 1.0),
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(2.0, 1.0, 2.0, 1.0),
			Cursor = Cursors.Hand,
			ClipToBounds = false,
			ToolTip = "横向走道：移至最左端可闭合或替换为一排电脑"
		};
		Grid grid = new Grid
		{
			ClipToBounds = false
		};
		Rectangle guideLine = new Rectangle
		{
			Height = 1.5,
			Stroke = new SolidColorBrush(Color.FromArgb(204, 239, 68, 68)),
			StrokeThickness = 1.5,
			StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Center,
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		grid.Children.Add(guideLine);
		TextBlock defaultText = new TextBlock
		{
			Text = "── 横 向 走 道 ──",
			FontSize = 9.0,
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			IsHitTestVisible = false
		};
		grid.Children.Add(defaultText);
		Border leftCue = new Border
		{
			Height = 20.0,
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(2.0, -10.0, 0.0, -10.0),
			Background = new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(170, 239, 68, 68)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		leftCue.Child = new TextBlock
		{
			Text = "◀ 左端走道选项",
			FontSize = 9.5,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(leftCue);
		Border hoverCard = new Border
		{
			Width = 190.0,
			Height = 36.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, -8.0, 0.0, -8.0),
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(18.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 12.0,
				ShadowDepth = 3.0,
				Opacity = 0.5,
				Color = Colors.Black
			},
			Visibility = Visibility.Collapsed
		};
		Panel.SetZIndex(hoverCard, 99);
		TranslateTransform renderTransform = new TranslateTransform
		{
			X = -6.0
		};
		hoverCard.RenderTransform = renderTransform;
		Action<MouseEventArgs> updateRowAislePos = delegate(MouseEventArgs e)
		{
			Point position = e.GetPosition(strip);
			guideLine.Visibility = Visibility.Visible;
			if (position.X <= 190.0 || hoverCard.IsMouseOver)
			{
				leftCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Visible;
				defaultText.Visibility = Visibility.Collapsed;
				strip.Background = new SolidColorBrush(Color.FromArgb(68, 239, 68, 68));
			}
			else
			{
				hoverCard.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Visible;
				defaultText.Visibility = Visibility.Visible;
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button button = new Button
		{
			Content = "❌ 闭合横道",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Background = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(2.0, 0.0, 6.0, 0.0),
			ToolTip = "闭合横道，前后排电脑并拢"
		};
		button.Click += delegate
		{
			RecordState("闭合横道");
			_layout.AisleRows.Remove(rowIndex);
			ApplyLayoutToUi();
			StatusTextBlock.Text = "已闭合横向走道，前后排电脑已吸附并拢。可按 Ctrl+Z 撤销。";
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = "➕ 替换为排",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(2.0, 0.0, 2.0, 0.0),
			ToolTip = "在此走道处插入一整排新电脑"
		};
		button2.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("走道变排");
				_layout.AisleRows.Remove(rowIndex);
				_layout.InsertRow(rowIndex + 1, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在走道处插入新排，当前共 {_layout.Rows} 排。可按 Ctrl+Z 撤销。";
			}
		};
		stackPanel.Children.Add(button2);
		hoverCard.Child = stackPanel;
		grid.Children.Add(hoverCard);
		strip.Child = grid;
		strip.MouseEnter += delegate(object s, MouseEventArgs e)
		{
			Panel.SetZIndex(strip, 100);
			updateRowAislePos(e);
		};
		strip.MouseMove += delegate(object s, MouseEventArgs e)
		{
			updateRowAislePos(e);
		};
		strip.MouseLeave += delegate
		{
			if (!hoverCard.IsMouseOver)
			{
				Panel.SetZIndex(strip, 10);
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
				defaultText.Visibility = Visibility.Visible;
				hoverCard.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Collapsed;
				guideLine.Visibility = Visibility.Collapsed;
			}
		};
		hoverCard.MouseLeave += delegate
		{
			if (!strip.IsMouseOver)
			{
				Panel.SetZIndex(strip, 10);
				strip.Background = new SolidColorBrush(Color.FromArgb(34, 148, 163, 184));
				defaultText.Visibility = Visibility.Visible;
				hoverCard.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Collapsed;
				guideLine.Visibility = Visibility.Collapsed;
			}
		};
		return strip;
	}

	private Border CreateRowGapInserter(int rowIndex)
	{
		Border gap = new Border
		{
			Height = 6.0,
			Background = Brushes.Transparent,
			Margin = new Thickness(2.0, 0.0, 2.0, 0.0),
			Cursor = Cursors.Hand,
			ClipToBounds = false,
			ToolTip = "排间隙：移至最左端可插入新排或开横向走道"
		};
		Grid grid = new Grid
		{
			ClipToBounds = false
		};
		Rectangle guideLine = new Rectangle
		{
			Height = 1.5,
			Stroke = new SolidColorBrush(Color.FromArgb(204, 59, 130, 246)),
			StrokeThickness = 1.5,
			StrokeDashArray = new DoubleCollection { 4.0, 3.0 },
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Center,
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		grid.Children.Add(guideLine);
		Border leftCue = new Border
		{
			Height = 20.0,
			Padding = new Thickness(6.0, 1.0, 6.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(2.0, -10.0, 0.0, -10.0),
			Background = new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(170, 59, 130, 246)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed
		};
		leftCue.Child = new TextBlock
		{
			Text = "◀ 左端插入排/道",
			FontSize = 9.5,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(leftCue);
		Border hoverCard = new Border
		{
			Width = 190.0,
			Height = 36.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, -15.0, 0.0, -15.0),
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(18.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 12.0,
				ShadowDepth = 3.0,
				Opacity = 0.5,
				Color = Colors.Black
			},
			Visibility = Visibility.Collapsed
		};
		Panel.SetZIndex(hoverCard, 99);
		TranslateTransform renderTransform = new TranslateTransform
		{
			X = -6.0
		};
		hoverCard.RenderTransform = renderTransform;
		Action<MouseEventArgs> updateRowGapPos = delegate(MouseEventArgs e)
		{
			Point position = e.GetPosition(gap);
			guideLine.Visibility = Visibility.Visible;
			if (position.X <= 190.0 || hoverCard.IsMouseOver)
			{
				leftCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Visible;
			}
			else
			{
				hoverCard.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Visible;
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button button = new Button
		{
			Content = "➕ 插入排",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(2.0, 0.0, 6.0, 0.0),
			ToolTip = "在前后两排电脑之间插入一整排新电脑"
		};
		button.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("插入排");
				_layout.InsertRow(rowIndex + 1, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在前后排之间插入新排，当前共 {_layout.Rows} 排。可按 Ctrl+Z 撤销。";
			}
		};
		stackPanel.Children.Add(button);
		Button button2 = new Button
		{
			Content = "\ud83d\udeaa 开横道",
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Background = new SolidColorBrush(Color.FromRgb(217, 119, 6)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(2.0, 0.0, 2.0, 0.0),
			ToolTip = "在前后两排之间拉开横向过道"
		};
		button2.Click += delegate
		{
			RecordState("开横道");
			if (!_layout.AisleRows.Contains(rowIndex))
			{
				_layout.AisleRows.Add(rowIndex);
			}
			ApplyLayoutToUi();
			StatusTextBlock.Text = "已在前后两排之间拉开横向过道。可按 Ctrl+Z 撤销。";
		};
		stackPanel.Children.Add(button2);
		hoverCard.Child = stackPanel;
		grid.Children.Add(hoverCard);
		gap.Child = grid;
		gap.MouseEnter += delegate(object s, MouseEventArgs e)
		{
			Panel.SetZIndex(gap, 100);
			updateRowGapPos(e);
		};
		gap.MouseMove += delegate(object s, MouseEventArgs e)
		{
			updateRowGapPos(e);
		};
		gap.MouseLeave += delegate
		{
			if (!hoverCard.IsMouseOver)
			{
				Panel.SetZIndex(gap, 10);
				guideLine.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Collapsed;
			}
		};
		hoverCard.MouseLeave += delegate
		{
			if (!gap.IsMouseOver)
			{
				Panel.SetZIndex(gap, 10);
				guideLine.Visibility = Visibility.Collapsed;
				leftCue.Visibility = Visibility.Collapsed;
				hoverCard.Visibility = Visibility.Collapsed;
			}
		};
		return gap;
	}

	private Border CreateRightEdgeColAdder()
	{
		Border obj = new Border
		{
			Width = 22.0,
			Background = Brushes.Transparent,
			Margin = new Thickness(2.0, 2.0, 2.0, 2.0),
			Cursor = Cursors.Hand,
			ToolTip = "在最右侧增加一列新电脑"
		};
		Button btn = new Button
		{
			Content = "➕\n列",
			FontSize = 10.0,
			FontWeight = FontWeights.SemiBold,
			Padding = new Thickness(2.0, 6.0, 2.0, 6.0),
			Background = new SolidColorBrush(Color.FromArgb(68, 51, 65, 85)),
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			VerticalAlignment = VerticalAlignment.Center
		};
		btn.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("边缘加列");
				_layout.InsertCol(_layout.Cols, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在最右侧增加第 {_layout.Cols} 列。可按 Ctrl+Z 撤销。";
			}
		};
		obj.MouseEnter += delegate
		{
			btn.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
			btn.Foreground = Brushes.White;
		};
		obj.MouseLeave += delegate
		{
			btn.Background = new SolidColorBrush(Color.FromArgb(68, 51, 65, 85));
			btn.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
		};
		obj.Child = btn;
		return obj;
	}

	private Border CreateTopEdgeRowAdder()
	{
		Border obj = new Border
		{
			Height = 22.0,
			Background = Brushes.Transparent,
			Margin = new Thickness(2.0, 1.0, 2.0, 1.0),
			Cursor = Cursors.Hand,
			ToolTip = "在最上方增加一排新电脑"
		};
		Button btn = new Button
		{
			Content = "➕ 在后方增加一排电脑",
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Padding = new Thickness(12.0, 2.0, 12.0, 2.0),
			Background = new SolidColorBrush(Color.FromArgb(68, 51, 65, 85)),
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		btn.Click += delegate
		{
			if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
			{
				MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				RecordState("边缘加排");
				_layout.InsertRow(_layout.Rows, GetCurrentOrder());
				ApplyLayoutToUi();
				StatusTextBlock.Text = $"已在最上方增加第 {_layout.Rows} 排。可按 Ctrl+Z 撤销。";
			}
		};
		obj.MouseEnter += delegate
		{
			btn.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
			btn.Foreground = Brushes.White;
		};
		obj.MouseLeave += delegate
		{
			btn.Background = new SolidColorBrush(Color.FromArgb(68, 51, 65, 85));
			btn.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
		};
		obj.Child = btn;
		return obj;
	}

	private Border CreateSeatCard(SeatSlot slot)
	{
		Border border = new Border
		{
			Width = 104.0,
			Height = 74.0,
			Margin = new Thickness(2.0),
			CornerRadius = new CornerRadius(6.0),
			BorderThickness = new Thickness(1.5),
			Cursor = Cursors.Hand,
			Tag = slot
		};
		bool flag = _selectedSlots.Contains(slot);
		bool flag2 = _selectedSlot == slot;
		if (slot.IsDisabled)
		{
			if (flag || flag2)
			{
				border.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
				border.BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235));
				border.BorderThickness = new Thickness(2.5);
			}
			else
			{
				border.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
				border.BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
			}
			border.ToolTip = $"第 {slot.Row + 1} 排 第 {slot.Col + 1} 列 (已设为通道/空位，右键可恢复为可用电脑位)";
			StackPanel stackPanel = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				HorizontalAlignment = HorizontalAlignment.Center
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = "⊘",
				FontSize = 18.0,
				FontWeight = FontWeights.Bold,
				Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
				HorizontalAlignment = HorizontalAlignment.Center
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = "通道 / 空位",
				FontSize = 10.0,
				Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			});
			border.Child = stackPanel;
			ContextMenu contextMenu = new ContextMenu
			{
				FontFamily = EditorFontFamily
			};
			if (_selectedSlots.Count > 1 && _selectedSlots.Contains(slot))
			{
				AttachBatchMenuItems(contextMenu, slot);
			}
			else
			{
				MenuItem menuItem = new MenuItem
				{
					Header = "✅ 恢复为可用电脑机位"
				};
				menuItem.Click += delegate
				{
					RecordState("恢复机位");
					slot.IsDisabled = false;
					_layout.ReNumberSlots(GetCurrentOrder());
					RenderGrid();
					RefreshUnassignedList();
					StatusTextBlock.Text = $"已将第 {slot.Row + 1} 排 第 {slot.Col + 1} 列恢复为可用机位，座位号已自动顺延。可按 Ctrl+Z 撤销。";
				};
				contextMenu.Items.Add(menuItem);
				contextMenu.Items.Add(new Separator());
				MenuItem menuItem2 = new MenuItem
				{
					Header = "➕ 在本列右侧插入一列新电脑"
				};
				menuItem2.Click += delegate
				{
					if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
					{
						MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
					}
					else
					{
						RecordState("插入列");
						_layout.InsertCol(slot.Col + 1, GetCurrentOrder());
						ApplyLayoutToUi();
						StatusTextBlock.Text = $"已在第 {slot.Col + 1} 列右侧插入新列，当前共 {_layout.Cols} 列。可按 Ctrl+Z 撤销。";
					}
				};
				contextMenu.Items.Add(menuItem2);
				MenuItem menuItem3 = new MenuItem
				{
					Header = "➕ 在本排后方插入一整排新电脑"
				};
				menuItem3.Click += delegate
				{
					if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
					{
						MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
					}
					else
					{
						RecordState("插入排");
						_layout.InsertRow(slot.Row + 1, GetCurrentOrder());
						ApplyLayoutToUi();
						StatusTextBlock.Text = $"已在第 {slot.Row + 1} 排后方插入新排，当前共 {_layout.Rows} 排。可按 Ctrl+Z 撤销。";
					}
				};
				contextMenu.Items.Add(menuItem3);
			}
			border.ContextMenu = contextMenu;
			border.PreviewMouseRightButtonDown += delegate
			{
				if (_selectedSlots.Count > 1 && !_selectedSlots.Contains(slot))
				{
					_selectedSlots.Clear();
					_selectedSlot = slot;
					RenderGrid();
				}
			};
			border.MouseLeftButtonUp += delegate
			{
				HandleSlotClick(slot, border);
			};
			border.AllowDrop = true;
			border.DragOver += delegate(object s, DragEventArgs e)
			{
				if (e.Data.GetDataPresent(typeof(DeviceInfo)) || e.Data.GetDataPresent(typeof(SeatSlot)))
				{
					e.Effects = DragDropEffects.Move;
					border.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
					border.BorderThickness = new Thickness(2.0);
					e.Handled = true;
				}
			};
			border.DragLeave += delegate
			{
				border.BorderBrush = new SolidColorBrush(Color.FromArgb(64, 148, 163, 184));
				border.BorderThickness = new Thickness(1.5);
			};
			border.Drop += delegate(object s, DragEventArgs e)
			{
				object data2 = e.Data.GetData(typeof(DeviceInfo));
				DeviceInfo dev = data2 as DeviceInfo;
				if (dev != null)
				{
					RecordState("拖入并激活机位");
					slot.IsDisabled = false;
					SeatSlot seatSlot = _layout.Slots.FirstOrDefault((SeatSlot other) => other != slot && (other.IpAddress == dev.IpAddress || (!string.IsNullOrEmpty(dev.MachineName) && other.MachineName == dev.MachineName)));
					if (seatSlot != null)
					{
						seatSlot.IpAddress = string.Empty;
						seatSlot.MachineName = string.Empty;
						seatSlot.MacAddress = string.Empty;
					}
					slot.IpAddress = dev.IpAddress;
					slot.MachineName = dev.MachineName;
					slot.MacAddress = dev.MacAddress;
					_layout.ReNumberSlots(GetCurrentOrder());
					StatusTextBlock.Text = $"\ud83c\udf89 已激活该位置并分配学生机 {dev.MachineName} (#{slot.SeatNumber:D2})！可按 Ctrl+Z 撤销。";
					RenderGrid();
					RefreshUnassignedList();
					e.Handled = true;
				}
				else if (e.Data.GetData(typeof(SeatSlot)) is SeatSlot seatSlot2 && seatSlot2 != slot)
				{
					RecordState("拖入并激活机位");
					slot.IsDisabled = false;
					slot.IpAddress = seatSlot2.IpAddress;
					slot.MachineName = seatSlot2.MachineName;
					slot.MacAddress = seatSlot2.MacAddress;
					seatSlot2.IpAddress = string.Empty;
					seatSlot2.MachineName = string.Empty;
					seatSlot2.MacAddress = string.Empty;
					_layout.ReNumberSlots(GetCurrentOrder());
					StatusTextBlock.Text = $"\ud83c\udf89 已激活该位置并将学生机移动至此 (#{slot.SeatNumber:D2})！可按 Ctrl+Z 撤销。";
					RenderGrid();
					RefreshUnassignedList();
					e.Handled = true;
				}
			};
			return border;
		}
		string facingDescription = SeatSlot.GetFacingDescription(slot.Facing);
		border.ToolTip = $"第 {slot.Row + 1} 排 第 {slot.Col + 1} 列 (机位 #{slot.SeatNumber:D2} · {facingDescription})";
		DeviceInfo deviceInfo = FindMatchingDevice(slot);
		bool flag3 = !string.IsNullOrWhiteSpace(slot.IpAddress) || !string.IsNullOrWhiteSpace(slot.MachineName);
		bool flag4 = deviceInfo != null && deviceInfo.Status != ClientStatus.Offline;
		if (flag)
		{
			border.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
			border.BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235));
			border.BorderThickness = new Thickness(2.5);
		}
		else if (flag2)
		{
			border.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
			border.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
			border.BorderThickness = new Thickness(2.5);
		}
		else if (flag3)
		{
			border.Background = (flag4 ? new SolidColorBrush(Color.FromRgb(236, 253, 245)) : new SolidColorBrush(Color.FromRgb(241, 245, 249)));
			border.BorderBrush = (flag4 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(203, 213, 225)));
		}
		else
		{
			border.Background = new SolidColorBrush(Colors.White);
			border.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(6.0, 4.0, 6.0, 4.0)
		};
		DockPanel dockPanel = new DockPanel();
		TextBlock element = new TextBlock
		{
			Text = $"#{slot.SeatNumber:D2}",
			FontWeight = FontWeights.Bold,
			FontSize = 12.0,
			Foreground = (flag3 ? new SolidColorBrush(Color.FromRgb(15, 23, 42)) : new SolidColorBrush(Color.FromRgb(148, 163, 184)))
		};
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		if (flag3)
		{
			EllipseGeometry data = new EllipseGeometry(new Point(4.0, 4.0), 3.5, 3.5);
			Path element2 = new Path
			{
				Data = data,
				Fill = (flag4 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(148, 163, 184))),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
				ToolTip = (flag4 ? "在线" : "离线")
			};
			DockPanel.SetDock(element2, Dock.Right);
			dockPanel.Children.Add(element2);
		}
		TextBlock textBlock = new TextBlock();
		textBlock.Text = SeatSlot.GetFacingTag(slot.Facing);
		textBlock.FontSize = 9.0;
		textBlock.FontWeight = FontWeight.FromOpenTypeWeight(500);
		TextBlock textBlock2 = textBlock;
		textBlock2.Foreground = slot.Facing switch
		{
			1 => new SolidColorBrush(Color.FromRgb(217, 119, 6)), 
			2 => new SolidColorBrush(Color.FromRgb(2, 132, 199)), 
			3 => new SolidColorBrush(Color.FromRgb(124, 58, 237)), 
			_ => new SolidColorBrush(Color.FromRgb(100, 116, 139)), 
		};
		textBlock.HorizontalAlignment = HorizontalAlignment.Right;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.Margin = new Thickness(0.0, 0.0, 2.0, 0.0);
		TextBlock element3 = textBlock;
		dockPanel.Children.Add(element3);
		stackPanel2.Children.Add(dockPanel);
		TextBlock textBlock3 = new TextBlock
		{
			Text = ((!flag3) ? "[空机位]" : ((!string.IsNullOrWhiteSpace(slot.MachineName)) ? slot.MachineName : (deviceInfo?.MachineName ?? "-"))),
			FontSize = 11.0,
			FontWeight = (flag3 ? FontWeights.SemiBold : FontWeights.Normal),
			Foreground = (flag3 ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : new SolidColorBrush(Color.FromRgb(148, 163, 184))),
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 3.0, 0.0, 1.0)
		};
		stackPanel2.Children.Add(textBlock3);
		TextBlock element4 = new TextBlock
		{
			Text = ((!flag3) ? "-" : ((!string.IsNullOrWhiteSpace(slot.IpAddress)) ? slot.IpAddress : (deviceInfo?.IpAddress ?? "-"))),
			FontSize = 10.0,
			Foreground = (flag3 ? new SolidColorBrush(Color.FromRgb(37, 99, 235)) : new SolidColorBrush(Color.FromRgb(203, 213, 225))),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		stackPanel2.Children.Add(element4);
		border.Child = stackPanel2;
		ContextMenu contextMenu2 = new ContextMenu
		{
			FontFamily = EditorFontFamily
		};
		if (_selectedSlots.Count > 1 && _selectedSlots.Contains(slot))
		{
			AttachBatchMenuItems(contextMenu2, slot);
		}
		else
		{
			MenuItem menuItem4 = new MenuItem
			{
				Header = "\ud83d\udd04 轮转切换朝向 (当前: " + SeatSlot.GetFacingTag(slot.Facing) + ")"
			};
			menuItem4.Click += delegate
			{
				RecordState("切换朝向");
				SeatSlot seatSlot = slot;
				seatSlot.Facing = slot.Facing switch
				{
					0 => 2, 
					2 => 1, 
					1 => 3, 
					_ => 0, 
				};
				RenderGrid();
				StatusTextBlock.Text = "已修改机位屏幕朝向为：" + SeatSlot.GetFacingDescription(slot.Facing) + "。可按 Ctrl+Z 撤销。";
			};
			contextMenu2.Items.Add(menuItem4);
			MenuItem menuItem5 = new MenuItem
			{
				Header = "\ud83e\udded 精准指定屏幕朝向"
			};
			Action<int> setSingleFacing = delegate(int targetFacing)
			{
				if (slot.Facing != targetFacing)
				{
					RecordState("指定朝向");
					slot.Facing = targetFacing;
					RenderGrid();
					StatusTextBlock.Text = "已将机位朝向设置为：" + SeatSlot.GetFacingDescription(targetFacing) + "。可按 Ctrl+Z 撤销。";
				}
			};
			MenuItem menuItem6 = new MenuItem
			{
				Header = "▼ 朝向讲台 (近端)",
				IsChecked = (slot.Facing == 0)
			};
			menuItem6.Click += delegate
			{
				setSingleFacing(0);
			};
			MenuItem menuItem7 = new MenuItem
			{
				Header = "◀ 侧向讲台 · 朝左",
				IsChecked = (slot.Facing == 2)
			};
			menuItem7.Click += delegate
			{
				setSingleFacing(2);
			};
			MenuItem menuItem8 = new MenuItem
			{
				Header = "▲ 面对面对排 (远端)",
				IsChecked = (slot.Facing == 1)
			};
			menuItem8.Click += delegate
			{
				setSingleFacing(1);
			};
			MenuItem menuItem9 = new MenuItem
			{
				Header = "▶ 侧向讲台 · 朝右",
				IsChecked = (slot.Facing == 3)
			};
			menuItem9.Click += delegate
			{
				setSingleFacing(3);
			};
			menuItem5.Items.Add(menuItem6);
			menuItem5.Items.Add(menuItem7);
			menuItem5.Items.Add(menuItem8);
			menuItem5.Items.Add(menuItem9);
			contextMenu2.Items.Add(menuItem5);
			MenuItem menuItem10 = new MenuItem
			{
				Header = "⊘ 设为通道/空位 (不放电脑)"
			};
			menuItem10.Click += delegate
			{
				RecordState("设为空位");
				slot.IsDisabled = true;
				slot.IpAddress = string.Empty;
				slot.MachineName = string.Empty;
				slot.MacAddress = string.Empty;
				_layout.ReNumberSlots(GetCurrentOrder());
				RenderGrid();
				RefreshUnassignedList();
				StatusTextBlock.Text = "已将机位设为通道/空位，其余机位已自动重新顺延编号。可按 Ctrl+Z 撤销。";
			};
			contextMenu2.Items.Add(menuItem10);
			MenuItem menuItem11 = new MenuItem
			{
				Header = $"✏\ufe0f 自定义此机位编号 (当前: #{slot.SeatNumber:D2})..."
			};
			menuItem11.Click += delegate
			{
				PromptSingleSeatNumber(slot);
			};
			contextMenu2.Items.Add(menuItem11);
			contextMenu2.Items.Add(new Separator());
			MenuItem menuItem12 = new MenuItem
			{
				Header = (flag3 ? ("❌ 解除学生机绑定 (" + textBlock3.Text + ")") : "❌ 解除学生机绑定 (当前未绑定)"),
				IsEnabled = flag3
			};
			menuItem12.Click += delegate
			{
				RecordState("解除绑定");
				string machineName = slot.MachineName;
				slot.IpAddress = string.Empty;
				slot.MachineName = string.Empty;
				slot.MacAddress = string.Empty;
				RenderGrid();
				RefreshUnassignedList();
				StatusTextBlock.Text = $"已解除机位 #{slot.SeatNumber:D2} 绑定的学生机 {machineName}。可按 Ctrl+Z 撤销。";
			};
			contextMenu2.Items.Add(menuItem12);
			contextMenu2.Items.Add(new Separator());
			MenuItem menuItem13 = new MenuItem
			{
				Header = "➕ 在本列右侧插入一列新电脑"
			};
			menuItem13.Click += delegate
			{
				if (!CanExpandGrid(_layout.Rows, _layout.Cols + 1, out string error))
				{
					MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
				else
				{
					RecordState("插入列");
					_layout.InsertCol(slot.Col + 1, GetCurrentOrder());
					ApplyLayoutToUi();
					StatusTextBlock.Text = $"已在第 {slot.Col + 1} 列右侧插入新列，当前共 {_layout.Cols} 列。可按 Ctrl+Z 撤销。";
				}
			};
			contextMenu2.Items.Add(menuItem13);
			MenuItem menuItem14 = new MenuItem
			{
				Header = "➕ 在本排后方插入一整排新电脑"
			};
			menuItem14.Click += delegate
			{
				if (!CanExpandGrid(_layout.Rows + 1, _layout.Cols, out string error))
				{
					MessageBox.Show(error, "机房规模限制", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
				else
				{
					RecordState("插入排");
					_layout.InsertRow(slot.Row + 1, GetCurrentOrder());
					ApplyLayoutToUi();
					StatusTextBlock.Text = $"已在第 {slot.Row + 1} 排后方插入新排，当前共 {_layout.Rows} 排。可按 Ctrl+Z 撤销。";
				}
			};
			contextMenu2.Items.Add(menuItem14);
			if (slot.Col < _layout.Cols - 1)
			{
				bool isAisleRight = _layout.AisleCols.Contains(slot.Col);
				MenuItem menuItem15 = new MenuItem
				{
					Header = (isAisleRight ? "❌ 闭合本列右侧走道" : "\ud83d\udeaa 在本列右侧拉开走道")
				};
				menuItem15.Click += delegate
				{
					RecordState("走道变更");
					if (isAisleRight)
					{
						_layout.AisleCols.Remove(slot.Col);
					}
					else if (!_layout.AisleCols.Contains(slot.Col))
					{
						_layout.AisleCols.Add(slot.Col);
					}
					ApplyLayoutToUi();
					StatusTextBlock.Text = (isAisleRight ? "已闭合右侧走道" : "已在右侧拉开走道");
				};
				contextMenu2.Items.Add(menuItem15);
			}
		}
		border.ContextMenu = contextMenu2;
		border.AllowDrop = true;
		border.DragOver += delegate(object s, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(typeof(DeviceInfo)) || e.Data.GetDataPresent(typeof(SeatSlot)))
			{
				e.Effects = DragDropEffects.Move;
				border.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
				border.BorderThickness = new Thickness(2.5);
				e.Handled = true;
			}
		};
		border.DragLeave += delegate
		{
			RestoreSlotCardAppearance(border, slot);
		};
		border.Drop += delegate(object s, DragEventArgs e)
		{
			if (slot.IsDisabled)
			{
				StatusTextBlock.Text = "⚠\ufe0f 此处已设为通道/空位，无法放入电脑。请先右键恢复为可用机位。";
				RenderGrid();
			}
			else
			{
				object data2 = e.Data.GetData(typeof(DeviceInfo));
				DeviceInfo dev = data2 as DeviceInfo;
				if (dev != null)
				{
					RecordState("拖入分配机器");
					SeatSlot seatSlot = _layout.Slots.FirstOrDefault((SeatSlot other) => other != slot && (other.IpAddress == dev.IpAddress || (!string.IsNullOrEmpty(dev.MachineName) && other.MachineName == dev.MachineName)));
					if (seatSlot != null)
					{
						seatSlot.IpAddress = string.Empty;
						seatSlot.MachineName = string.Empty;
						seatSlot.MacAddress = string.Empty;
					}
					slot.IpAddress = dev.IpAddress;
					slot.MachineName = dev.MachineName;
					slot.MacAddress = dev.MacAddress;
					StatusTextBlock.Text = $"\ud83c\udf89 已将学生机 {dev.MachineName} ({dev.IpAddress}) 安排至机位 #{slot.SeatNumber:D2}！可按 Ctrl+Z 撤销。";
					RenderGrid();
					RefreshUnassignedList();
					e.Handled = true;
				}
				else if (e.Data.GetData(typeof(SeatSlot)) is SeatSlot seatSlot2 && seatSlot2 != slot)
				{
					RecordState("拖拽对调机位");
					string ipAddress = slot.IpAddress;
					string machineName = slot.MachineName;
					string macAddress = slot.MacAddress;
					slot.IpAddress = seatSlot2.IpAddress;
					slot.MachineName = seatSlot2.MachineName;
					slot.MacAddress = seatSlot2.MacAddress;
					seatSlot2.IpAddress = ipAddress;
					seatSlot2.MachineName = machineName;
					seatSlot2.MacAddress = macAddress;
					StatusTextBlock.Text = $"\ud83d\udd04 已对调机位 #{seatSlot2.SeatNumber:D2} 与 #{slot.SeatNumber:D2} 的电脑位置！可按 Ctrl+Z 撤销。";
					RenderGrid();
					RefreshUnassignedList();
					e.Handled = true;
				}
			}
		};
		Point? cardDragStart = null;
		border.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			if (!slot.IsDisabled && (!string.IsNullOrWhiteSpace(slot.IpAddress) || !string.IsNullOrWhiteSpace(slot.MachineName)))
			{
				cardDragStart = e.GetPosition(border);
			}
		};
		border.PreviewMouseLeftButtonUp += delegate
		{
			cardDragStart = null;
		};
		border.PreviewMouseMove += delegate(object s, MouseEventArgs e)
		{
			if (cardDragStart.HasValue && e.LeftButton == MouseButtonState.Pressed && !_isRubberbanding && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
			{
				Vector vector = e.GetPosition(border) - cardDragStart.Value;
				if (Math.Abs(vector.X) > 8.0 || Math.Abs(vector.Y) > 8.0)
				{
					cardDragStart = null;
					DragDrop.DoDragDrop(border, slot, DragDropEffects.Move);
				}
			}
		};
		border.PreviewMouseRightButtonDown += delegate
		{
			if (_selectedSlots.Count > 1 && !_selectedSlots.Contains(slot))
			{
				_selectedSlots.Clear();
				_selectedSlot = slot;
				RenderGrid();
			}
		};
		border.MouseLeftButtonUp += delegate
		{
			HandleSlotClick(slot, border);
		};
		return border;
	}

	private void RestoreSlotCardAppearance(Border card, SeatSlot slot)
	{
		if (slot.IsDisabled)
		{
			card.Background = new SolidColorBrush(Color.FromArgb(21, 148, 163, 184));
			card.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
			card.BorderThickness = new Thickness(1.0);
			return;
		}
		if (_selectedSlots.Contains(slot))
		{
			card.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
			card.BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235));
			card.BorderThickness = new Thickness(2.5);
			return;
		}
		if (_selectedSlot == slot)
		{
			card.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
			card.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
			card.BorderThickness = new Thickness(2.5);
			return;
		}
		DeviceInfo deviceInfo = FindMatchingDevice(slot);
		bool num = !string.IsNullOrWhiteSpace(slot.IpAddress) || !string.IsNullOrWhiteSpace(slot.MachineName);
		bool flag = deviceInfo != null && deviceInfo.Status != ClientStatus.Offline;
		if (num)
		{
			card.Background = (flag ? new SolidColorBrush(Color.FromRgb(236, 253, 245)) : new SolidColorBrush(Color.FromRgb(241, 245, 249)));
			card.BorderBrush = (flag ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(203, 213, 225)));
		}
		else
		{
			card.Background = new SolidColorBrush(Colors.White);
			card.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
		}
		card.BorderThickness = new Thickness(1.0);
	}

	private void AttachBatchMenuItems(ContextMenu menu, SeatSlot clickedSlot)
	{
		MenuItem newItem = new MenuItem
		{
			Header = $"\ud83d\udce6 批量操作已选中的 {_selectedSlots.Count} 台主机",
			FontWeight = FontWeights.Bold,
			IsEnabled = false
		};
		menu.Items.Add(newItem);
		MenuItem menuItem = new MenuItem
		{
			Header = "▼ 批量统一设为【朝向讲台 (近端)】"
		};
		menuItem.Click += delegate
		{
			RecordState("批量设为朝向讲台");
			foreach (SeatSlot selectedSlot in _selectedSlots)
			{
				selectedSlot.Facing = 0;
			}
			RenderGrid();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机统一设为【朝向讲台 (▼)】。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = "◀ 批量统一设为【侧向讲台 · 朝左】"
		};
		menuItem2.Click += delegate
		{
			RecordState("批量设为朝左");
			foreach (SeatSlot selectedSlot2 in _selectedSlots)
			{
				selectedSlot2.Facing = 2;
			}
			RenderGrid();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机统一设为【侧向讲台 · 朝左 (◀)】。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem2);
		MenuItem menuItem3 = new MenuItem
		{
			Header = "▲ 批量统一设为【面对面对排 (远端)】"
		};
		menuItem3.Click += delegate
		{
			RecordState("批量设为面对面");
			foreach (SeatSlot selectedSlot3 in _selectedSlots)
			{
				selectedSlot3.Facing = 1;
			}
			RenderGrid();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机统一设为【面对面对排 (▲)】。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem3);
		MenuItem menuItem4 = new MenuItem
		{
			Header = "▶ 批量统一设为【侧向讲台 · 朝右】"
		};
		menuItem4.Click += delegate
		{
			RecordState("批量设为朝右");
			foreach (SeatSlot selectedSlot4 in _selectedSlots)
			{
				selectedSlot4.Facing = 3;
			}
			RenderGrid();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机统一设为【侧向讲台 · 朝右 (▶)】。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem4);
		MenuItem menuItem5 = new MenuItem
		{
			Header = "⊘ 批量设为通道/空位 (不放电脑)"
		};
		menuItem5.Click += delegate
		{
			RecordState("批量设为空位");
			foreach (SeatSlot selectedSlot5 in _selectedSlots)
			{
				selectedSlot5.IsDisabled = true;
				selectedSlot5.IpAddress = string.Empty;
				selectedSlot5.MachineName = string.Empty;
				selectedSlot5.MacAddress = string.Empty;
			}
			_layout.ReNumberSlots(GetCurrentOrder());
			RenderGrid();
			RefreshUnassignedList();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机批量设为通道/空位。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem5);
		MenuItem menuItem6 = new MenuItem
		{
			Header = "✅ 批量恢复为可用电脑机位"
		};
		menuItem6.Click += delegate
		{
			RecordState("批量恢复机位");
			foreach (SeatSlot selectedSlot6 in _selectedSlots)
			{
				selectedSlot6.IsDisabled = false;
			}
			_layout.ReNumberSlots(GetCurrentOrder());
			RenderGrid();
			RefreshUnassignedList();
			StatusTextBlock.Text = $"已将选中的 {_selectedSlots.Count} 台主机批量恢复为机位。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem6);
		MenuItem menuItem7 = new MenuItem
		{
			Header = "❌ 批量解除学生机绑定 (清空)"
		};
		menuItem7.Click += delegate
		{
			RecordState("批量清空绑定");
			foreach (SeatSlot selectedSlot7 in _selectedSlots)
			{
				selectedSlot7.IpAddress = string.Empty;
				selectedSlot7.MachineName = string.Empty;
				selectedSlot7.MacAddress = string.Empty;
			}
			RenderGrid();
			RefreshUnassignedList();
			StatusTextBlock.Text = "已批量清空选中主机的绑定信息。可按 Ctrl+Z 撤销。";
		};
		menu.Items.Add(menuItem7);
		MenuItem menuItem8 = new MenuItem
		{
			Header = "\ud83d\udd22 批量为已选机位连续编号..."
		};
		menuItem8.Click += delegate
		{
			PromptBatchRenumber();
		};
		menu.Items.Add(menuItem8);
		menu.Items.Add(new Separator());
		MenuItem menuItem9 = new MenuItem
		{
			Header = "\ud83e\uddf9 取消多选 (ESC)"
		};
		menuItem9.Click += delegate
		{
			_selectedSlots.Clear();
			RenderGrid();
			StatusTextBlock.Text = "已取消多选。";
		};
		menu.Items.Add(menuItem9);
	}

	private void PromptSingleSeatNumber(SeatSlot slot)
	{
		Window dialog = new Window
		{
			Title = $"修改机位编号 (第 {slot.Row + 1} 排 第 {slot.Col + 1} 列)",
			Width = 360.0,
			Height = 180.0,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Owner = this,
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			Foreground = Brushes.White,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = $"请输入新机位序号 (当前: #{slot.SeatNumber:D2})：",
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			FontSize = 12.0
		});
		TextBox tb = new TextBox
		{
			Text = slot.SeatNumber.ToString(),
			Width = 100.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
			Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
			Foreground = Brushes.White,
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105))
		};
		stackPanel.Children.Add(tb);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Content = "取消",
			Width = 70.0,
			Height = 28.0,
			Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Cursor = Cursors.Hand
		};
		button.Click += delegate
		{
			dialog.Close();
		};
		Button button2 = new Button
		{
			Content = "确定",
			Width = 70.0,
			Height = 28.0,
			Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)),
			Foreground = Brushes.White,
			FontWeight = FontWeights.SemiBold,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand
		};
		button2.Click += delegate
		{
			if (int.TryParse(tb.Text.Trim(), out var result) && result > 0)
			{
				RecordState("修改单机编号");
				slot.SeatNumber = result;
				RenderGrid();
				RefreshUnassignedList();
				StatusTextBlock.Text = $"已将此机位编号修改为 #{result:D2}。可按 Ctrl+Z 撤销。";
				dialog.Close();
			}
			else
			{
				MessageBox.Show("请输入大于 0 的有效整数序号。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		dialog.Content = stackPanel;
		dialog.ShowDialog();
	}

	private void PromptBatchRenumber()
	{
		if (_selectedSlots.Count == 0)
		{
			return;
		}
		Window dialog = new Window
		{
			Title = $"\ud83d\udd22 批量重新编号 (已选 {_selectedSlots.Count} 台机位)",
			Width = 400.0,
			Height = 260.0,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Owner = this,
			Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
			Foreground = Brushes.White,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = $"将对当前框选的 {_selectedSlots.Count} 个机位，按指定起始序号依次连续编号：",
			Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = "起始序号:",
			VerticalAlignment = VerticalAlignment.Center,
			Foreground = Brushes.White,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		});
		int num = (from s in _selectedSlots
			where s.SeatNumber > 0
			select s.SeatNumber).DefaultIfEmpty(1).Min();
		TextBox tbStart = new TextBox
		{
			Text = num.ToString(),
			Width = 70.0,
			Padding = new Thickness(4.0),
			Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
			Foreground = Brushes.White,
			BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105))
		};
		stackPanel2.Children.Add(tbStart);
		stackPanel.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel3.Children.Add(new TextBlock
		{
			Text = "选区走向:",
			VerticalAlignment = VerticalAlignment.Center,
			Foreground = Brushes.White,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		});
		ComboBox cbOrder = new ComboBox
		{
			Width = 180.0,
			Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
			Foreground = Brushes.Black,
			Padding = new Thickness(4.0)
		};
		cbOrder.Items.Add("逐行从左到右 (自前向后)");
		cbOrder.Items.Add("逐行从右到左 (自前向后)");
		cbOrder.Items.Add("逐列从上到下 (从左到右)");
		cbOrder.Items.Add("蛇形 S 走向往复");
		cbOrder.SelectedIndex = 0;
		stackPanel3.Children.Add(cbOrder);
		stackPanel.Children.Add(stackPanel3);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Content = "取消",
			Width = 75.0,
			Height = 30.0,
			Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
			Foreground = Brushes.White,
			BorderThickness = new Thickness(0.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Cursor = Cursors.Hand
		};
		button.Click += delegate
		{
			dialog.Close();
		};
		Button button2 = new Button
		{
			Content = "开始重编号",
			Width = 95.0,
			Height = 30.0,
			Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)),
			Foreground = Brushes.White,
			FontWeight = FontWeights.SemiBold,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand
		};
		button2.Click += delegate
		{
			if (!int.TryParse(tbStart.Text.Trim(), out var result) || result < 1)
			{
				MessageBox.Show("请输入大于 0 的有效起始序号（如 1）。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			else
			{
				RecordState("选区批量重新编号");
				SeatNumberingOptions options = new SeatNumberingOptions
				{
					StartNumber = result,
					TargetSlots = _selectedSlots,
					Axis = ((cbOrder.SelectedIndex == 2) ? SeatScanAxis.ColumnFirst : SeatScanAxis.RowFirst),
					RightToLeft = (cbOrder.SelectedIndex == 1),
					IsSnake = (cbOrder.SelectedIndex == 3)
				};
				_layout.ReNumberSlots(options);
				RenderGrid();
				RefreshUnassignedList();
				StatusTextBlock.Text = $"已对选中的 {_selectedSlots.Count} 个机位完成从 #{result:D2} 开始的连续重编号。可按 Ctrl+Z 撤销。";
				dialog.Close();
			}
		};
		stackPanel4.Children.Add(button);
		stackPanel4.Children.Add(button2);
		stackPanel.Children.Add(stackPanel4);
		dialog.Content = stackPanel;
		dialog.ShowDialog();
	}

	private DeviceInfo? FindMatchingDevice(SeatSlot slot)
	{
		if (!string.IsNullOrWhiteSpace(slot.IpAddress))
		{
			DeviceInfo deviceInfo = _allDevices.FirstOrDefault((DeviceInfo dev) => string.Equals(dev.IpAddress, slot.IpAddress, StringComparison.OrdinalIgnoreCase));
			if (deviceInfo != null)
			{
				return deviceInfo;
			}
		}
		if (!string.IsNullOrWhiteSpace(slot.MachineName))
		{
			DeviceInfo deviceInfo2 = _allDevices.FirstOrDefault((DeviceInfo dev) => string.Equals(dev.MachineName, slot.MachineName, StringComparison.OrdinalIgnoreCase));
			if (deviceInfo2 != null)
			{
				return deviceInfo2;
			}
		}
		return null;
	}

	private void HandleSlotClick(SeatSlot slot, Border border)
	{
		if (_justFinishedRubberband)
		{
			_justFinishedRubberband = false;
			return;
		}
		if (slot.IsDisabled)
		{
			if (_selectedSlots.Count > 1 && !_selectedSlots.Contains(slot))
			{
				_selectedSlots.Clear();
			}
			if (_selectedSlot == slot)
			{
				_selectedSlot = null;
				_selectedSlots.Clear();
				RenderGrid();
				SelectedSlotHintText.Text = "已取消选中机位";
			}
			else
			{
				_selectedSlot = slot;
				_selectedSlots.Clear();
				_selectedSlots.Add(slot);
				RenderGrid();
				SelectedSlotHintText.Text = $"已选中第 {slot.Row + 1} 排 第 {slot.Col + 1} 列（通道/空位），右键可恢复为可用电脑位";
			}
			StatusTextBlock.Text = $"\ud83d\udca1 第 {slot.Row + 1} 排 第 {slot.Col + 1} 列 当前为通道/空位；如需在此放置电脑，请右键选择【✅ 恢复为可用电脑机位】。";
			return;
		}
		if (UnassignedListBox.SelectedItem is DeviceInfo deviceInfo)
		{
			RecordState("安排机位");
			slot.IpAddress = deviceInfo.IpAddress;
			slot.MachineName = deviceInfo.MachineName;
			slot.MacAddress = deviceInfo.MacAddress;
			UnassignedListBox.SelectedItem = null;
			StatusTextBlock.Text = $"已将 {deviceInfo.MachineName} ({deviceInfo.IpAddress}) 安排至 #{slot.SeatNumber:D2} 机位。可按 Ctrl+Z 撤销。";
			RenderGrid();
			RefreshUnassignedList();
			return;
		}
		if (_selectedSlots.Count > 1 && !_selectedSlots.Contains(slot))
		{
			_selectedSlots.Clear();
		}
		if (_selectedSlot == null)
		{
			_selectedSlot = slot;
			_selectedSlots.Clear();
			_selectedSlots.Add(slot);
			RenderGrid();
			SelectedSlotHintText.Text = $"已选中 #{slot.SeatNumber:D2} 机位（可用方向键平移，或点击另一个机位对调位置）";
			return;
		}
		if (_selectedSlot == slot)
		{
			_selectedSlot = null;
			_selectedSlots.Clear();
			RenderGrid();
			SelectedSlotHintText.Text = "已取消选中机位";
			return;
		}
		RecordState("对调机位");
		SeatSlot selectedSlot = _selectedSlot;
		string ipAddress = selectedSlot.IpAddress;
		string machineName = selectedSlot.MachineName;
		string macAddress = selectedSlot.MacAddress;
		selectedSlot.IpAddress = slot.IpAddress;
		selectedSlot.MachineName = slot.MachineName;
		selectedSlot.MacAddress = slot.MacAddress;
		slot.IpAddress = ipAddress;
		slot.MachineName = machineName;
		slot.MacAddress = macAddress;
		StatusTextBlock.Text = $"已对调 #{selectedSlot.SeatNumber:D2} 与 #{slot.SeatNumber:D2} 的机位设定。可按 Ctrl+Z 撤销。";
		_selectedSlot = null;
		_selectedSlots.Clear();
		RenderGrid();
		RefreshUnassignedList();
	}

	private void UnassignedSearchBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		RefreshUnassignedList();
	}

	private void RefreshUnassignedList()
	{
		HashSet<string> assignedIps = new HashSet<string>(from s in _layout.Slots
			where !string.IsNullOrWhiteSpace(s.IpAddress)
			select s.IpAddress, StringComparer.OrdinalIgnoreCase);
		HashSet<string> assignedNames = new HashSet<string>(from s in _layout.Slots
			where !string.IsNullOrWhiteSpace(s.MachineName)
			select s.MachineName, StringComparer.OrdinalIgnoreCase);
		List<DeviceInfo> list = (from d in _allDevices
			where !assignedIps.Contains(d.IpAddress) && !assignedNames.Contains(d.MachineName)
			orderby (d.Status == ClientStatus.Offline) ? 1 : 0, ParseIp(d.IpAddress)
			select d).ToList();
		string filter = UnassignedSearchBox?.Text?.Trim() ?? string.Empty;
		List<DeviceInfo> list2 = list;
		if (!string.IsNullOrWhiteSpace(filter))
		{
			list2 = list.Where((DeviceInfo d) => (!string.IsNullOrEmpty(d.MachineName) && d.MachineName.Contains(filter, StringComparison.OrdinalIgnoreCase)) || (!string.IsNullOrEmpty(d.IpAddress) && d.IpAddress.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();
		}
		DeviceInfo deviceInfo = UnassignedListBox.SelectedItem as DeviceInfo;
		UnassignedListBox.ItemsSource = list2;
		if (deviceInfo != null && list2.Contains(deviceInfo))
		{
			UnassignedListBox.SelectedItem = deviceInfo;
		}
		int num = list2.Count((DeviceInfo d) => d.Status != ClientStatus.Offline);
		if (!string.IsNullOrWhiteSpace(filter))
		{
			UnassignedCountText.Text = $"匹配 {list2.Count} 台 (共 {list.Count} 台未分配)";
		}
		else
		{
			UnassignedCountText.Text = ((num > 0) ? $"{list.Count} 台机器待排座 ({num}台在线)" : $"{list.Count} 台机器待排座");
		}
	}

	private static int NaturalCompare(string? x, string? y)
	{
		if (x == null && y == null)
		{
			return 0;
		}
		if (x == null)
		{
			return -1;
		}
		if (y == null)
		{
			return 1;
		}
		int i = 0;
		int j = 0;
		while (i < x.Length && j < y.Length)
		{
			if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
			{
				int num = i;
				for (; i < x.Length && char.IsDigit(x[i]); i++)
				{
				}
				int num2 = j;
				for (; j < y.Length && char.IsDigit(y[j]); j++)
				{
				}
				string text = x.Substring(num, i - num);
				string text2 = y.Substring(num2, j - num2);
				if (long.TryParse(text, out var result) && long.TryParse(text2, out var result2))
				{
					int num3 = result.CompareTo(result2);
					if (num3 != 0)
					{
						return num3;
					}
				}
				else
				{
					int num4 = string.Compare(text, text2, StringComparison.OrdinalIgnoreCase);
					if (num4 != 0)
					{
						return num4;
					}
				}
			}
			else
			{
				int num5 = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
				if (num5 != 0)
				{
					return num5;
				}
				i++;
				j++;
			}
		}
		return x.Length.CompareTo(y.Length);
	}

	private static int? ExtractSeatNumberFromIp(string? ip)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			return null;
		}
		if (IPAddress.TryParse(ip, out IPAddress address))
		{
			byte[] addressBytes = address.GetAddressBytes();
			if (addressBytes.Length == 4)
			{
				return addressBytes[3];
			}
		}
		return null;
	}

	private static int? ExtractSeatNumberFromName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		Match match = Regex.Match(name, "(\\d+)$");
		if (match.Success && int.TryParse(match.Groups[1].Value, out var result))
		{
			return result;
		}
		MatchCollection matchCollection = Regex.Matches(name, "\\d+");
		if (matchCollection.Count > 0 && int.TryParse(matchCollection[matchCollection.Count - 1].Value, out var result2))
		{
			return result2;
		}
		return null;
	}

	private void AutoAssignByIp_Click(object sender, RoutedEventArgs e)
	{
		ExecuteSmartSeatAssignment(preferIp: true);
	}

	private void AutoAssignByName_Click(object sender, RoutedEventArgs e)
	{
		ExecuteSmartSeatAssignment(preferIp: false);
	}

	private void ExecuteSmartSeatAssignment(bool preferIp)
	{
		List<DeviceInfo> list = _allDevices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).ToList();
		bool flag = false;
		if (list.Count == 0)
		{
			list = _allDevices.ToList();
			flag = true;
		}
		if (list.Count == 0)
		{
			MessageBox.Show("当前没有检测到任何学生端机器（在线或已登记）。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		List<SeatSlot> list2 = (from s in _layout.Slots
			where !s.IsDisabled
			orderby s.SeatNumber
			select s).ToList();
		if (list2.Count == 0)
		{
			MessageBox.Show("当前机房没有可分配的有效机位。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		Dictionary<int, SeatSlot> dictionary = (from s in list2
			group s by s.SeatNumber).ToDictionary((IGrouping<int, SeatSlot> g) => g.Key, (IGrouping<int, SeatSlot> g) => g.First());
		List<DeviceInfo> list3 = (from d in list
			orderby (d.Status == ClientStatus.Offline) ? 1 : 0, preferIp ? ParseIp(d.IpAddress) : 0u
			select d).ThenBy((DeviceInfo d) => d.MachineName, Comparer<string>.Create(NaturalCompare)).ToList();
		Dictionary<SeatSlot, DeviceInfo> dictionary2 = new Dictionary<SeatSlot, DeviceInfo>();
		HashSet<DeviceInfo> hashSet = new HashSet<DeviceInfo>();
		List<(DeviceInfo, int)> list4 = new List<(DeviceInfo, int)>();
		List<(DeviceInfo, int)> list5 = new List<(DeviceInfo, int)>();
		List<DeviceInfo> list6 = new List<DeviceInfo>();
		foreach (DeviceInfo item in list3)
		{
			int? num = ((!preferIp) ? (ExtractSeatNumberFromName(item.MachineName) ?? ExtractSeatNumberFromIp(item.IpAddress)) : (ExtractSeatNumberFromIp(item.IpAddress) ?? ExtractSeatNumberFromName(item.MachineName)));
			if (!num.HasValue || num.Value <= 0)
			{
				list6.Add(item);
				continue;
			}
			int value = num.Value;
			if (!dictionary.TryGetValue(value, out var value2))
			{
				list5.Add((item, value));
				continue;
			}
			if (dictionary2.ContainsKey(value2))
			{
				list4.Add((item, value));
				continue;
			}
			dictionary2[value2] = item;
			hashSet.Add(item);
		}
		int count = dictionary2.Count;
		int value3 = list2.Count - count;
		int num2 = list.Count - hashSet.Count;
		string text = (preferIp ? "按 IP 精准排座" : "按主机名精准排座");
		string text2 = (preferIp ? "IP 末段 (如 .3 对应 #03 机位)" : "主机名末段 (如 N4205-03 对应 #03 机位)");
		string text3 = (flag ? $"检测到 {list.Count} 台已登记学生机（当前均离线，支持课前预排座），可用机位 {list2.Count} 个。" : $"检测到 {list.Count} 台在线学生机，可用机位 {list2.Count} 个。");
		if (count == 0)
		{
			if (MessageBox.Show(text3 + "\n\n未能从检测到的机器中识别出与当前机房相对应的机位编号（" + text2 + "）。\n\n是否使用传统的【按顺序顺次填满】模式？", text, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				ExecuteSequentialAssignment(list, list2, preferIp);
			}
			return;
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine(text3);
		stringBuilder.AppendLine();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
		handler.AppendLiteral("【对号规则】：");
		handler.AppendFormatted(text2);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(32, 1, stringBuilder2);
		handler.AppendLiteral("✅ 成功对号入座：");
		handler.AppendFormatted(count);
		handler.AppendLiteral(" 台 (缺席机器对应机位将保持留空，绝不错位)");
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(12, 1, stringBuilder2);
		handler.AppendLiteral("\ud83e\ude91 保持留空机位：");
		handler.AppendFormatted(value3);
		handler.AppendLiteral(" 个");
		stringBuilder5.AppendLine(ref handler);
		if (num2 > 0)
		{
			stringBuilder.AppendLine();
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(30, 1, stringBuilder2);
			handler.AppendLiteral("⚠\ufe0f 未排座机器：");
			handler.AppendFormatted(num2);
			handler.AppendLiteral(" 台 (将保留在右侧未排座列表供手动分配)");
			stringBuilder6.AppendLine(ref handler);
			if (list5.Count > 0)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(23, 2, stringBuilder2);
				handler.AppendLiteral("   • 超出机房座位范围: ");
				handler.AppendFormatted(list5.Count);
				handler.AppendLiteral(" 台 (如 #");
				handler.AppendFormatted(list5[0].Item2);
				handler.AppendLiteral(")");
				stringBuilder7.AppendLine(ref handler);
			}
			if (list4.Count > 0)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder8 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
				handler.AppendLiteral("   • 编号重复冲突: ");
				handler.AppendFormatted(list4.Count);
				handler.AppendLiteral(" 台");
				stringBuilder8.AppendLine(ref handler);
			}
			if (list6.Count > 0)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder9 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
				handler.AppendLiteral("   • 无法解析编号: ");
				handler.AppendFormatted(list6.Count);
				handler.AppendLiteral(" 台");
				stringBuilder9.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("是否清空当前机位分配，执行精准对号入座？");
		if (MessageBox.Show(stringBuilder.ToString(), text, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		RecordState(text);
		foreach (SeatSlot item2 in list2)
		{
			if (dictionary2.TryGetValue(item2, out var value4))
			{
				item2.IpAddress = value4.IpAddress;
				item2.MachineName = value4.MachineName;
				item2.MacAddress = value4.MacAddress;
			}
			else
			{
				item2.IpAddress = string.Empty;
				item2.MachineName = string.Empty;
				item2.MacAddress = string.Empty;
			}
		}
		StatusTextBlock.Text = $"\ud83c\udf89 已{text}！成功对号编排 {count} 台，{value3} 个机位保持留空。可按 Ctrl+Z 撤销。";
		RenderGrid();
		RefreshUnassignedList();
	}

	private void ExecuteSequentialAssignment(List<DeviceInfo> devs, List<SeatSlot> validSlots, bool preferIp)
	{
		RecordState("顺次填充排座");
		List<DeviceInfo> list = (preferIp ? devs.OrderBy((DeviceInfo d) => ParseIp(d.IpAddress)).ToList() : devs.OrderBy((DeviceInfo d) => string.IsNullOrWhiteSpace(d.MachineName) ? 1 : 0).ThenBy((DeviceInfo d) => d.MachineName, Comparer<string>.Create(NaturalCompare)).ThenBy((DeviceInfo d) => ParseIp(d.IpAddress))
			.ToList());
		for (int num = 0; num < validSlots.Count; num++)
		{
			SeatSlot seatSlot = validSlots[num];
			if (num < list.Count)
			{
				DeviceInfo deviceInfo = list[num];
				seatSlot.IpAddress = deviceInfo.IpAddress;
				seatSlot.MachineName = deviceInfo.MachineName;
				seatSlot.MacAddress = deviceInfo.MacAddress;
			}
			else
			{
				seatSlot.IpAddress = string.Empty;
				seatSlot.MachineName = string.Empty;
				seatSlot.MacAddress = string.Empty;
			}
		}
		StatusTextBlock.Text = $"\ud83c\udf89 已顺次填充 {Math.Min(list.Count, validSlots.Count)} 台机器！可按 Ctrl+Z 撤销。";
		RenderGrid();
		RefreshUnassignedList();
	}

	private void ClearAssignments_Click(object sender, RoutedEventArgs e)
	{
		if (!_layout.Slots.Any((SeatSlot s) => !string.IsNullOrWhiteSpace(s.IpAddress) || !string.IsNullOrWhiteSpace(s.MachineName)))
		{
			StatusTextBlock.Text = "当前所有机位均为未分配状态，无需清空。";
			return;
		}
		RecordState("清空排座");
		foreach (SeatSlot slot in _layout.Slots)
		{
			slot.IpAddress = string.Empty;
			slot.MachineName = string.Empty;
			slot.MacAddress = string.Empty;
		}
		StatusTextBlock.Text = "\ud83e\uddf9 已清空所有机位的学生机分配（物理格局与走道已保留），机器已全部退回右侧未排座列表。";
		RenderGrid();
		RefreshUnassignedList();
	}

	private void UnassignedListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		_unassignedDragStart = e.GetPosition(UnassignedListBox);
	}

	private void UnassignedListBox_PreviewMouseMove(object sender, MouseEventArgs e)
	{
		if (!_unassignedDragStart.HasValue || e.LeftButton != MouseButtonState.Pressed)
		{
			return;
		}
		Vector vector = e.GetPosition(UnassignedListBox) - _unassignedDragStart.Value;
		if (!(Math.Abs(vector.X) > 5.0) && !(Math.Abs(vector.Y) > 5.0))
		{
			return;
		}
		Point value = _unassignedDragStart.Value;
		_unassignedDragStart = null;
		DeviceInfo deviceInfo = null;
		DependencyObject dependencyObject = UnassignedListBox.InputHitTest(value) as DependencyObject;
		while (dependencyObject != null && dependencyObject != UnassignedListBox)
		{
			if (dependencyObject is ListBoxItem { DataContext: DeviceInfo dataContext })
			{
				deviceInfo = dataContext;
				break;
			}
			dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
		}
		if (deviceInfo == null)
		{
			deviceInfo = UnassignedListBox.SelectedItem as DeviceInfo;
		}
		if (deviceInfo != null)
		{
			DragDrop.DoDragDrop(UnassignedListBox, deviceInfo, DragDropEffects.Move);
		}
	}

	private void UnassignedListBox_DragOver(object sender, DragEventArgs e)
	{
		if (e.Data.GetDataPresent(typeof(SeatSlot)))
		{
			e.Effects = DragDropEffects.Move;
			e.Handled = true;
		}
	}

	private void UnassignedListBox_Drop(object sender, DragEventArgs e)
	{
		if (e.Data.GetData(typeof(SeatSlot)) is SeatSlot seatSlot && (!string.IsNullOrWhiteSpace(seatSlot.IpAddress) || !string.IsNullOrWhiteSpace(seatSlot.MachineName)))
		{
			RecordState("撤下机位电脑");
			string value = (string.IsNullOrWhiteSpace(seatSlot.MachineName) ? seatSlot.IpAddress : seatSlot.MachineName);
			seatSlot.IpAddress = string.Empty;
			seatSlot.MachineName = string.Empty;
			seatSlot.MacAddress = string.Empty;
			StatusTextBlock.Text = $"已将学生机【{value}】从机位 #{seatSlot.SeatNumber:D2} 撤下，回到右侧未分配列表。可按 Ctrl+Z 撤销。";
			RenderGrid();
			RefreshUnassignedList();
		}
	}

	private void ZoomIn_Click(object sender, RoutedEventArgs e)
	{
		ApplyZoom(_zoomScale + 0.1);
	}

	private void ZoomOut_Click(object sender, RoutedEventArgs e)
	{
		ApplyZoom(_zoomScale - 0.1);
	}

	private void ZoomReset_Click(object sender, RoutedEventArgs e)
	{
		ApplyZoom(1.0);
	}

	private void SeatsScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
		{
			if (e.Delta > 0)
			{
				ApplyZoom(_zoomScale + 0.1);
			}
			else if (e.Delta < 0)
			{
				ApplyZoom(_zoomScale - 0.1);
			}
			e.Handled = true;
		}
	}

	private void ApplyZoom(double targetScale)
	{
		_zoomScale = Math.Clamp(Math.Round(targetScale, 2), 0.4, 2.5);
		if (GridScaleTransform != null)
		{
			GridScaleTransform.ScaleX = _zoomScale;
			GridScaleTransform.ScaleY = _zoomScale;
		}
		if (ZoomPercentText != null)
		{
			ZoomPercentText.Text = $"{Math.Round(_zoomScale * 100.0)}%";
		}
		StatusTextBlock.Text = $"当前场地缩放比例：{Math.Round(_zoomScale * 100.0)}% (支持 Ctrl+滚轮 缩放)";
	}

	private async void CalibrateScreens_Click(object sender, RoutedEventArgs e)
	{
		if (_tcpServer == null)
		{
			MessageBox.Show("通信服务未就绪，无法发送大屏标号消息。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return;
		}
		_isCalibrating = true;
		StatusTextBlock.Text = "\ud83d\udca1 正在向所有在线学生端发送全屏大号标号指令...";
		await SeatLayoutService.CalibrateScreensAsync(_tcpServer, _allDevices, _layout);
		StatusTextBlock.Text = "\ud83d\udca1 大屏标号广播完毕！各学生机已全屏显示超大序号和本机 IP。";
	}

	private async void DismissCalibration_Click(object sender, RoutedEventArgs e)
	{
		if (_tcpServer != null)
		{
			_isCalibrating = false;
			StatusTextBlock.Text = "正在熄灭大屏标号...";
			await SeatLayoutService.DismissCalibrationAsync(_tcpServer, _allDevices);
			StatusTextBlock.Text = "已熄灭大屏标号，学生端已恢复普通桌面。";
		}
	}

	private void SeatLayoutEditorWindow_Closing(object? sender, CancelEventArgs e)
	{
		if (_hasUserEdits)
		{
			switch (MessageBox.Show("检测到机房排布有未保存的修改，是否在退出前保存？\n\n点击【是】保存并退出\n点击【否】放弃修改并退出\n点击【取消】返回继续编辑", "未保存提示", MessageBoxButton.YesNoCancel, MessageBoxImage.Question))
			{
			case MessageBoxResult.Cancel:
				e.Cancel = true;
				return;
			case MessageBoxResult.Yes:
				if (string.IsNullOrWhiteSpace(_layout.RoomName) || _layout.RoomName == "未识别机房")
				{
					MessageBox.Show("当前未识别到有效的机房场地名称，无法保存！\n请先在管理平台登记机房并绑定网段。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					e.Cancel = true;
					return;
				}
				if (string.IsNullOrWhiteSpace(_layout.IpSubnet))
				{
					_layout.IpSubnet = DetectCurrentLiveSubnet();
				}
				_layout.ColGroupsSetting = ColGroupsTextBox.Text.Trim();
				_layout.RowGroupsSetting = RowGroupsTextBox.Text.Trim();
				_layout.NumberingOrder = GetCurrentOrder();
				_layout.Save();
				SeatLayoutService.SaveLayoutAsync(_layout, _config);
				_onSaved?.Invoke(_layout);
				_hasUserEdits = false;
				break;
			}
		}
		if (_isCalibrating && _tcpServer != null)
		{
			try
			{
				_isCalibrating = false;
				SeatLayoutService.DismissCalibrationAsync(_tcpServer, _allDevices);
			}
			catch
			{
			}
		}
		UnsubscribeDeviceEvents();
	}

	private async void SaveLayout_Click(object sender, RoutedEventArgs e)
	{
		if (string.IsNullOrWhiteSpace(_layout.RoomName) || _layout.RoomName == "未识别机房")
		{
			MessageBox.Show("当前未识别到有效的机房场地名称，无法保存！\n请先在管理平台登记机房并绑定网段。", "无法保存", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (string.IsNullOrWhiteSpace(_layout.IpSubnet))
		{
			_layout.IpSubnet = DetectCurrentLiveSubnet();
		}
		_layout.ColGroupsSetting = ColGroupsTextBox.Text.Trim();
		_layout.RowGroupsSetting = RowGroupsTextBox.Text.Trim();
		_layout.NumberingOrder = GetCurrentOrder();
		StatusTextBlock.Text = "正在保存机房排布配置...";
		_layout.Save();
		string item = (await SeatLayoutService.SaveLayoutAsync(_layout, _config)).Item2;
		_onSaved?.Invoke(_layout);
		_hasUserEdits = false;
		string value = (string.IsNullOrWhiteSpace(_layout.IpSubnet) ? "自动匹配网段" : ("现场识别网段: " + _layout.IpSubnet));
		MessageBox.Show($"机房【{_layout.RoomName}】现场排布已成功保存！\n\n{value}\n云端同步: {item}\n\n教师端后续只要接入该网络，即可全自动识别并加载本场地排布！", "保存成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		StatusTextBlock.Text = $"✅ 已保存【{_layout.RoomName}】({value})";
	}

	private static uint ParseIp(string ip)
	{
		if (IPAddress.TryParse(ip, out IPAddress address))
		{
			byte[] addressBytes = address.GetAddressBytes();
			if (addressBytes.Length == 4)
			{
				return (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
			}
		}
		return uint.MaxValue;
	}

	private void SubscribeDeviceEvents()
	{
		if (_tcpServer != null)
		{
			_tcpServer.OnDeviceConnected += TcpServer_OnDeviceConnected;
			_tcpServer.OnDeviceDisconnected += TcpServer_OnDeviceDisconnected;
		}
		if (_sourceDevices is INotifyCollectionChanged notifyCollection)
		{
			_notifyCollection = notifyCollection;
			_notifyCollection.CollectionChanged += SourceDevices_CollectionChanged;
		}
		foreach (DeviceInfo allDevice in _allDevices)
		{
			allDevice.PropertyChanged += Device_PropertyChanged;
		}
	}

	private void UnsubscribeDeviceEvents()
	{
		if (_tcpServer != null)
		{
			_tcpServer.OnDeviceConnected -= TcpServer_OnDeviceConnected;
			_tcpServer.OnDeviceDisconnected -= TcpServer_OnDeviceDisconnected;
		}
		if (_notifyCollection != null)
		{
			_notifyCollection.CollectionChanged -= SourceDevices_CollectionChanged;
			_notifyCollection = null;
		}
		foreach (DeviceInfo allDevice in _allDevices)
		{
			allDevice.PropertyChanged -= Device_PropertyChanged;
		}
		_deviceRefreshDebounceTimer?.Stop();
	}

	private void TcpServer_OnDeviceConnected(DeviceInfo device)
	{
		if (device == null || device.IsVirtual)
		{
			return;
		}
		base.Dispatcher.InvokeAsync(delegate
		{
			DeviceInfo deviceInfo = _allDevices.FirstOrDefault((DeviceInfo d) => (!string.IsNullOrEmpty(device.ClientId) && d.ClientId == device.ClientId) || (!string.IsNullOrEmpty(device.MacAddress) && !string.IsNullOrEmpty(d.MacAddress) && IsMacMatch(d.MacAddress, device.MacAddress)) || (!string.IsNullOrEmpty(device.MachineName) && d.MachineName == device.MachineName) || (!string.IsNullOrEmpty(device.IpAddress) && d.IpAddress == device.IpAddress));
			if (deviceInfo != null)
			{
				deviceInfo.ClientId = device.ClientId;
				deviceInfo.MachineName = device.MachineName;
				deviceInfo.IpAddress = device.IpAddress;
				deviceInfo.MacAddress = device.MacAddress;
				deviceInfo.Status = device.Status;
				deviceInfo.StudentId = device.StudentId;
				deviceInfo.StudentName = device.StudentName;
			}
			else
			{
				device.PropertyChanged += Device_PropertyChanged;
				_allDevices.Add(device);
			}
			ScheduleDeviceListRefresh();
		});
	}

	private void TcpServer_OnDeviceDisconnected(string clientId)
	{
		if (string.IsNullOrEmpty(clientId))
		{
			return;
		}
		base.Dispatcher.InvokeAsync(delegate
		{
			DeviceInfo deviceInfo = _allDevices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				deviceInfo.Status = ClientStatus.Offline;
				ScheduleDeviceListRefresh();
			}
		});
	}

	private void SourceDevices_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.NewItems != null)
		{
			foreach (DeviceInfo dev in e.NewItems)
			{
				if (!dev.IsVirtual && !_allDevices.Any((DeviceInfo d) => d.ClientId == dev.ClientId || (!string.IsNullOrEmpty(dev.IpAddress) && d.IpAddress == dev.IpAddress)))
				{
					dev.PropertyChanged += Device_PropertyChanged;
					_allDevices.Add(dev);
				}
			}
		}
		if (e.OldItems != null)
		{
			foreach (DeviceInfo oldItem in e.OldItems)
			{
				oldItem.PropertyChanged -= Device_PropertyChanged;
				_allDevices.Remove(oldItem);
			}
		}
		ScheduleDeviceListRefresh();
	}

	private void Device_PropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		bool flag;
		switch (e.PropertyName)
		{
		case "Status":
		case "IpAddress":
		case "MachineName":
		case "StudentName":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			ScheduleDeviceListRefresh();
		}
	}

	private void ScheduleDeviceListRefresh()
	{
		if (!base.Dispatcher.CheckAccess())
		{
			base.Dispatcher.InvokeAsync(ScheduleDeviceListRefresh);
			return;
		}
		if (_isRubberbanding || _unassignedDragStart.HasValue || _dragStartPoint.HasValue)
		{
			_deviceRefreshDebounceTimer?.Start();
			return;
		}
		if (_deviceRefreshDebounceTimer == null)
		{
			_deviceRefreshDebounceTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(150.0)
			};
			_deviceRefreshDebounceTimer.Tick += delegate
			{
				_deviceRefreshDebounceTimer.Stop();
				RefreshLiveDeviceState();
			};
		}
		_deviceRefreshDebounceTimer.Stop();
		_deviceRefreshDebounceTimer.Start();
	}

	private void RefreshLiveDeviceState()
	{
		if (_isRubberbanding || _unassignedDragStart.HasValue || _dragStartPoint.HasValue)
		{
			_deviceRefreshDebounceTimer?.Start();
			return;
		}
		RefreshUnassignedList();
		RenderGrid();
		UpdateLiveOnlineHeader();
	}

	private void UpdateLiveOnlineHeader()
	{
		int value = _allDevices.Count((DeviceInfo d) => d.Status != ClientStatus.Offline);
		if (LiveStatusBadgeText != null)
		{
			LiveStatusBadgeText.Text = $"现场已识别匹配 · 在线 {value} 台";
		}
		base.Title = $"机位可视化编排 - 当前场地：【{_layout.RoomName}】 (现场网段: {_layout.IpSubnet} | 在线: {value}台)";
	}

	private static bool IsMacMatch(string? mac1, string? mac2)
	{
		if (string.IsNullOrWhiteSpace(mac1) || string.IsNullOrWhiteSpace(mac2))
		{
			return false;
		}
		string text = mac1.Replace("-", "").Replace(":", "").Replace(".", "")
			.Trim();
		string text2 = mac2.Replace("-", "").Replace(":", "").Replace(".", "")
			.Trim();
		if (text.Length != 12 || text2.Length != 12)
		{
			return false;
		}
		return text.Equals(text2, StringComparison.OrdinalIgnoreCase);
	}

}
