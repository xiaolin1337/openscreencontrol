using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;

namespace TeacherApp.Views;

public partial class StartupWizardWindow : Window
{
	private readonly TeacherConfig _config;

	private static readonly HttpClient _http = LicenseService.CreateSafeHttpClient(TimeSpan.FromSeconds(8.0));

	private const string SearchFailedText = "搜索失败，请检查网络连接";

	private readonly bool _isClassSelectionOnly;

	private List<string> _recommendedClasses = new List<string>();

	private bool _userInteractedClass;

	private bool _userInteractedCourse;

	private bool _isProgrammaticCourseChange;

	private bool _isSelecting;






























	public List<string> SelectedClassNames { get; } = new List<string>();

	public string? SelectedClassName
	{
		get
		{
			if (SelectedClassNames.Count <= 0)
			{
				return null;
			}
			return string.Join(", ", SelectedClassNames);
		}
	}

	public string CourseName { get; private set; } = string.Empty;

	public string? SelectedScoreFilePath { get; private set; }

	public bool ShouldSyncCloudSnapshot { get; private set; } = true;

	public string? ResolvedRoomName { get; private set; }

	public StartupWizardWindow(string? initialCourseName = null, string? roomName = null, bool isClassSelectionOnly = false)
	{
		InitializeComponent();
		_isClassSelectionOnly = isClassSelectionOnly;
		_config = TeacherConfig.Load();
		if (!string.IsNullOrWhiteSpace(initialCourseName))
		{
			CourseNameBox.Text = initialCourseName;
		}
		else if (!string.IsNullOrWhiteSpace(_config.CourseName) && _config.CourseName != "默认课程")
		{
			CourseNameBox.Text = _config.CourseName;
		}
		else
		{
			CourseNameBox.Text = "默认课程";
		}
		CourseNameBox.TextChanged += delegate
		{
			if (!_isProgrammaticCourseChange)
			{
				_userInteractedCourse = true;
			}
		};
		LoadScheduleAsync(roomName);
		if (_isClassSelectionOnly)
		{
			base.Title = "选择课程与班级";
			WizardTitleText.Text = "\ud83d\udcd8 选择课程与班级";
			WizardSubtitleText.Text = "选择当前授课的课程名称和班级，确认后将自动加载对应花名册";
			ConfirmButton.Content = "✅ 确认选择";
			NetworkHeaderGrid.Visibility = Visibility.Collapsed;
			NetworkControlGrid.Visibility = Visibility.Collapsed;
			ScorePanel.Visibility = Visibility.Collapsed;
			SyncSnapshotPanel.Visibility = Visibility.Collapsed;
			ModePanel.Visibility = Visibility.Collapsed;
			base.Height = 520.0;
			base.MinHeight = 460.0;
			base.MaxHeight = 650.0;
		}
		else
		{
			if (LicenseService.ShouldAutoSyncSnapshot)
			{
				SyncSnapshotCheckBox.IsChecked = true;
				SyncSnapshotCheckBox.IsEnabled = true;
				SyncSnapshotCheckBox.Content = "☁\ufe0f 同步云端机房设备拓扑（进入教室自动拉取，支持离线远程开机）";
			}
			else
			{
				SyncSnapshotCheckBox.IsChecked = false;
				SyncSnapshotCheckBox.IsEnabled = false;
				SyncSnapshotCheckBox.Content = "☁\ufe0f 同步云端机房设备拓扑（LocalServer 后台未开启自动同步）";
				SyncSnapshotCheckBox.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6B7280"));
				SyncSnapshotPanel.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3F4F6"));
				SyncSnapshotPanel.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5E7EB"));
			}
			for (int num = 1; num <= 30; num++)
			{
				ChannelComboBox.Items.Add(num.ToString("D2"));
			}
			string channelId = _config.ChannelId;
			int num2 = -1;
			for (int num3 = 0; num3 < ChannelComboBox.Items.Count; num3++)
			{
				if (ChannelComboBox.Items[num3]?.ToString() == channelId)
				{
					num2 = num3;
					break;
				}
			}
			if (num2 >= 0)
			{
				ChannelComboBox.SelectedIndex = num2;
			}
			else
			{
				ChannelComboBox.Text = channelId;
			}
			List<NetworkInterfaceInfo> localIPv4Addresses = NetworkHelper.GetLocalIPv4Addresses();
			NetworkComboBox.ItemsSource = localIPv4Addresses;
			if (!string.IsNullOrWhiteSpace(_config.AdvertiseAddress))
			{
				NetworkComboBox.SelectedItem = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.Address.ToString() == _config.AdvertiseAddress);
			}
			else if (!string.IsNullOrWhiteSpace(_config.AdvertiseInterfaceId))
			{
				NetworkComboBox.SelectedItem = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.InterfaceId == _config.AdvertiseInterfaceId);
			}
			if (NetworkComboBox.SelectedIndex < 0 && localIPv4Addresses.Count > 0)
			{
				NetworkInterfaceInfo selectedItem = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual) ?? localIPv4Addresses[0];
				NetworkComboBox.SelectedItem = selectedItem;
			}
			List<string> list = ScoreRegistry.FindCurrentMonthFiles();
			if (list.Count > 0)
			{
				string text = list[0];
				if (Path.GetFileName(text) == $"{DateTime.Now:yyyy-MM-dd}.json")
				{
					ScoreCheckBox.Content = "载入今日积分数据（" + Path.GetFileName(text) + "）";
					ScoreCheckBox.Tag = text;
					ScorePanel.Visibility = Visibility.Visible;
				}
			}
			int num4 = -1;
			for (int num5 = 0; num5 < ModeComboBox.Items.Count; num5++)
			{
				if (ModeComboBox.Items[num5] is ComboBoxItem { Tag: var tag } && tag?.ToString() == _config.ClassroomMode)
				{
					num4 = num5;
					break;
				}
			}
			ModeComboBox.SelectedIndex = ((num4 < 0) ? 1 : num4);
		}
		foreach (string loadedClassName in _config.LoadedClassNames)
		{
			if (!string.Equals(loadedClassName, _config.CourseName, StringComparison.OrdinalIgnoreCase) && loadedClassName != "默认课程")
			{
				AddSelectedClass(loadedClassName);
			}
		}
		if (SelectedClassNames.Count > 1)
		{
			MergeClassCheckBox.IsChecked = true;
		}
		SetRecommendations(from d in _config.CachedDevices
			select d.ClassName into c
			where !string.IsNullOrWhiteSpace(c)
			select c);
	}

	public void SetRecommendations(IEnumerable<string> detectedClasses)
	{
		_recommendedClasses = (from c in detectedClasses
			where !string.IsNullOrWhiteSpace(c)
			select c.Trim()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
		List<string> list = _recommendedClasses.Where((string c) => !SelectedClassNames.Contains<string>(c, StringComparer.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			RecommendationPanel.Visibility = Visibility.Collapsed;
			return;
		}
		RecommendationText.Text = ((list.Count > 1) ? ("\ud83d\udca1 检测到机房可能是合班：" + string.Join(" + ", list)) : ("\ud83d\udca1 检测到机房当前主要班级：" + list[0]));
		RecommendationPanel.Visibility = Visibility.Visible;
	}

	private void AdoptRecommendationButton_Click(object sender, RoutedEventArgs e)
	{
		_userInteractedClass = true;
		MergeClassCheckBox.IsChecked = true;
		foreach (string recommendedClass in _recommendedClasses)
		{
			AddSelectedClass(recommendedClass);
		}
		RecommendationPanel.Visibility = Visibility.Collapsed;
	}

	private void ClearClassesButton_Click(object sender, RoutedEventArgs e)
	{
		_userInteractedClass = true;
		SelectedClassNames.Clear();
		RefreshSelectedClassUI();
	}

	private void MergeClassCheckBox_CheckedChanged(object sender, RoutedEventArgs e)
	{
		RefreshSelectedClassUI();
	}

	private void SelectClass(string className)
	{
		if (string.IsNullOrWhiteSpace(className))
		{
			return;
		}
		className = className.Trim();
		if (className == "搜索失败，请检查网络连接")
		{
			return;
		}
		_userInteractedClass = true;
		if (MergeClassCheckBox.IsChecked != true)
		{
			SelectedClassNames.Clear();
			SelectedClassNames.Add(className);
		}
		else
		{
			if (SelectedClassNames.Contains<string>(className, StringComparer.OrdinalIgnoreCase))
			{
				return;
			}
			if (SelectedClassNames.Count >= 4)
			{
				MessageBox.Show("一次最多支持 4 个班级合班。如确有需要请联系管理员调整。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			SelectedClassNames.Add(className);
		}
		RefreshSelectedClassUI();
	}

	private void AddSelectedClass(string className)
	{
		if (string.IsNullOrWhiteSpace(className))
		{
			return;
		}
		className = className.Trim();
		if (className == "搜索失败，请检查网络连接")
		{
			return;
		}
		List<string> list = ClassMatchHelper.SplitClassNames(className);
		if (list.Count > 1)
		{
			MergeClassCheckBox.IsChecked = true;
			{
				foreach (string item in list)
				{
					AddSelectedClass(item);
				}
				return;
			}
		}
		if (!SelectedClassNames.Contains<string>(className, StringComparer.OrdinalIgnoreCase) && SelectedClassNames.Count < 4)
		{
			SelectedClassNames.Add(className);
			if (SelectedClassNames.Count > 1)
			{
				MergeClassCheckBox.IsChecked = true;
			}
			RefreshSelectedClassUI();
		}
	}

	private void RemoveSelectedClass(string className)
	{
		_userInteractedClass = true;
		SelectedClassNames.RemoveAll((string c) => string.Equals(c, className, StringComparison.OrdinalIgnoreCase));
		if (SelectedClassNames.Count <= 1 && MergeClassCheckBox.IsChecked == true)
		{
			MergeClassCheckBox.IsChecked = false;
		}
		RefreshSelectedClassUI();
	}

	private void RefreshSelectedClassUI()
	{
		SelectedClassesPanel.Children.Clear();
		if (SelectedClassNames.Count == 0)
		{
			SelectedClassesPanel.Visibility = Visibility.Collapsed;
			SelectedClassHint.Visibility = Visibility.Collapsed;
			ClearClassesButton.Visibility = Visibility.Collapsed;
			SelectedCountText.Text = "未选择班级（仅监控）";
			return;
		}
		ClearClassesButton.Visibility = Visibility.Visible;
		SelectedClassesPanel.Visibility = Visibility.Visible;
		SelectedCountText.Text = ((SelectedClassNames.Count == 1) ? "已选 1 个班级" : $"已选 {SelectedClassNames.Count} 个班级（合班模式）");
		foreach (string selectedClassName in SelectedClassNames)
		{
			Border border = new Border
			{
				Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF")),
				BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BFDBFE")),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(14.0),
				Padding = new Thickness(10.0, 4.0, 6.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = selectedClassName,
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8")),
				VerticalAlignment = VerticalAlignment.Center
			});
			Button button = new Button
			{
				Content = "✕",
				FontSize = 10.0,
				Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")),
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
				Padding = new Thickness(2.0, 0.0, 2.0, 0.0),
				Cursor = Cursors.Hand,
				ToolTip = "移除此班级"
			};
			string targetClass = selectedClassName;
			button.Click += delegate
			{
				RemoveSelectedClass(targetClass);
			};
			stackPanel.Children.Add(button);
			border.Child = stackPanel;
			SelectedClassesPanel.Children.Add(border);
		}
		SelectedClassHint.Text = ((SelectedClassNames.Count == 1) ? ("✅ 当前选定：" + SelectedClassNames[0]) : ("✅ 合班模式：" + string.Join(" + ", SelectedClassNames)));
		SelectedClassHint.Visibility = Visibility.Visible;
		SetRecommendations(_recommendedClasses);
	}

	private async void SearchButton_Click(object sender, RoutedEventArgs e)
	{
		await SearchClassesAsync();
	}

	private async void ClassSearchBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			e.Handled = true;
			await SearchClassesAsync();
		}
	}

	private async Task SearchClassesAsync()
	{
		string text = ClassSearchBox.Text.Trim();
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		SearchButton.IsEnabled = false;
		try
		{
			if (string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
			{
				ClassResultList.Items.Clear();
				ClassResultList.Items.Add("未配置本地业务服务器");
				return;
			}
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/studentInfo/classes?prefix=" + Uri.EscapeDataString(text);
			JArray jArray = JObject.Parse(await _http.GetStringAsync(requestUri))["classes"] as JArray;
			ClassResultList.Items.Clear();
			if (jArray == null)
			{
				return;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (JToken item in jArray)
			{
				string text2 = item?.ToString();
				if (string.IsNullOrWhiteSpace(text2))
				{
					continue;
				}
				string[] array = text2.Split(new char[4] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
				for (int i = 0; i < array.Length; i++)
				{
					string text3 = array[i].Trim();
					if (!string.IsNullOrEmpty(text3))
					{
						hashSet.Add(text3);
					}
				}
			}
			foreach (string item2 in hashSet.OrderBy((string c) => c))
			{
				ClassResultList.Items.Add(item2);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[向导] 搜索班级失败: " + ex.Message);
			ClassResultList.Items.Clear();
			ClassResultList.Items.Add("搜索失败，请检查网络连接");
		}
		finally
		{
			SearchButton.IsEnabled = true;
		}
	}

	private void ClassResultList_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_isSelecting)
		{
			return;
		}
		string text = ClassResultList.SelectedItem?.ToString();
		if (string.IsNullOrEmpty(text) || !(text != "搜索失败，请检查网络连接"))
		{
			return;
		}
		try
		{
			_isSelecting = true;
			SelectClass(text);
			ClassResultList.SelectedItem = null;
		}
		finally
		{
			_isSelecting = false;
		}
	}

	private void ConfirmButton_Click(object sender, RoutedEventArgs e)
	{
		if (!_isClassSelectionOnly)
		{
			if (NetworkComboBox.SelectedItem is NetworkInterfaceInfo networkInterfaceInfo)
			{
				_config.AdvertiseAddress = networkInterfaceInfo.Address.ToString();
				_config.AdvertiseInterfaceId = networkInterfaceInfo.InterfaceId;
			}
			string text = ChannelComboBox.Text.Trim();
			if (!string.IsNullOrEmpty(text))
			{
				_config.ChannelId = text;
			}
			if (ModeComboBox.SelectedItem is ComboBoxItem comboBoxItem)
			{
				_config.ClassroomMode = comboBoxItem.Tag?.ToString() ?? "lenient";
			}
			if (ScoreCheckBox.IsChecked == true && ScoreCheckBox.Tag is string selectedScoreFilePath)
			{
				SelectedScoreFilePath = selectedScoreFilePath;
			}
			ShouldSyncCloudSnapshot = LicenseService.ShouldAutoSyncSnapshot && SyncSnapshotCheckBox.IsChecked == true;
		}
		CourseName = CourseNameBox.Text.Trim();
		if (string.IsNullOrWhiteSpace(CourseName))
		{
			CourseName = "默认课程";
		}
		_config.CourseName = CourseName;
		_config.LoadedClassNames = SelectedClassNames.ToList();
		_config.Save();
		base.DialogResult = true;
	}

	private async Task LoadScheduleAsync(string? roomName)
	{
		try
		{
			SimpleLogger.Info("[课前向导] 启动智能排课推导任务 (入参 roomName: '" + (roomName ?? "(空)") + "')");
			string cleanRoom = roomName?.Trim();
			if (string.IsNullOrWhiteSpace(cleanRoom))
			{
				cleanRoom = LicenseService.CurrentRoomName;
				if (!string.IsNullOrWhiteSpace(cleanRoom))
				{
					SimpleLogger.Info("[课前向导] 从授权服务 LicenseService.CurrentRoomName 获取到机房: 【" + cleanRoom + "】");
				}
			}
			if (string.IsNullOrWhiteSpace(cleanRoom))
			{
				foreach (NetworkInterfaceInfo localIPv4Address in NetworkHelper.GetLocalIPv4Addresses())
				{
					string text = SeatLayoutConfig.FindRoomNameByIp(localIPv4Address.Address.ToString());
					if (!string.IsNullOrWhiteSpace(text))
					{
						cleanRoom = text;
						SimpleLogger.Info($"[课前向导] 根据本地IP【{localIPv4Address.Address}】在座次表中匹配到机房: 【{cleanRoom}】");
						break;
					}
				}
			}
			if (string.IsNullOrWhiteSpace(cleanRoom))
			{
				SimpleLogger.Warn("[课前向导] 未能识别到当前机房场地（未绑定授权机房且无匹配IP），无法向服务器推导排课，保持当前默认课程");
				return;
			}
			ResolvedRoomName = cleanRoom;
			SimpleLogger.Info("[课前向导] 确定当前机房场地为【" + cleanRoom + "】，开始向 LocalServer 查询当前课表...");
			ScheduleCurrentResult result = await ScheduleService.QueryCurrentScheduleAsync(cleanRoom, _config);
			if (result == null)
			{
				SimpleLogger.Warn($"[课前向导] 机房【{cleanRoom}】未获取到课表推导数据，课程名称保持为 '{CourseNameBox.Text}'");
				return;
			}
			await base.Dispatcher.InvokeAsync(delegate
			{
				if (result.CurrentMatch != null)
				{
					ScheduleMatchItem currentMatch = result.CurrentMatch;
					ScheduleHintText.Text = "\ud83d\udca1 课表推荐：" + currentMatch.Period + " - " + currentMatch.CourseName;
					ScheduleHintText.Visibility = Visibility.Visible;
					if (!_userInteractedCourse && !string.IsNullOrWhiteSpace(currentMatch.CourseName))
					{
						SimpleLogger.Info($"[课前向导] 自动带入课表当前课程: 【{currentMatch.CourseName}】(替换原值: '{CourseNameBox.Text}')");
						_isProgrammaticCourseChange = true;
						try
						{
							CourseNameBox.Text = currentMatch.CourseName;
						}
						finally
						{
							_isProgrammaticCourseChange = false;
						}
					}
					else if (_userInteractedCourse)
					{
						SimpleLogger.Info($"[课前向导] 课表检测到当前课程为【{currentMatch.CourseName}】，但用户已在向导内手动修改为【{CourseNameBox.Text}】，保持现有值不覆盖");
					}
					if (!_userInteractedClass && !string.IsNullOrWhiteSpace(currentMatch.ClassName) && (SelectedClassNames.Count == 0 || !_userInteractedCourse || string.Equals(CourseNameBox.Text.Trim(), currentMatch.CourseName, StringComparison.OrdinalIgnoreCase)))
					{
						SelectedClassNames.Clear();
						AddSelectedClass(currentMatch.ClassName);
						SimpleLogger.Info("[课前向导] 自动带入课表授课班级: 【" + currentMatch.ClassName + "】");
					}
				}
				else
				{
					ScheduleHintText.Visibility = Visibility.Collapsed;
					SimpleLogger.Info($"[课前向导] 机房【{cleanRoom}】当前时段未匹配到正在上课的排课，课程名称保持为: '{CourseNameBox.Text}'");
				}
				if (result.TodaySchedules != null && result.TodaySchedules.Count > 0)
				{
					TodayCoursesComboBox.Items.Clear();
					ComboBoxItem newItem = new ComboBoxItem
					{
						Content = "\ud83d\udccb 切换今日排课...",
						IsEnabled = false,
						Tag = null
					};
					TodayCoursesComboBox.Items.Add(newItem);
					foreach (ScheduleMatchItem todaySchedule in result.TodaySchedules)
					{
						string value = (todaySchedule.IsActiveWeek ? "" : " (非本周)");
						ComboBoxItem newItem2 = new ComboBoxItem
						{
							Content = $"[{todaySchedule.Period}] {todaySchedule.CourseName}{value}",
							Tag = todaySchedule
						};
						TodayCoursesComboBox.Items.Add(newItem2);
					}
					TodayCoursesComboBox.SelectedIndex = 0;
					TodayCoursesComboBox.Visibility = Visibility.Visible;
					SimpleLogger.Info($"[课前向导] 今日排课下拉列表已填充 {result.TodaySchedules.Count} 门课程供切换");
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[课前向导] 异步加载排课信息异常: " + ex.Message);
		}
	}

	private void TodayCoursesComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!(TodayCoursesComboBox.SelectedItem is ComboBoxItem { Tag: ScheduleMatchItem tag }))
		{
			return;
		}
		if (!string.IsNullOrWhiteSpace(tag.CourseName))
		{
			_userInteractedCourse = true;
			_isProgrammaticCourseChange = true;
			try
			{
				CourseNameBox.Text = tag.CourseName;
			}
			finally
			{
				_isProgrammaticCourseChange = false;
			}
			ScheduleHintText.Text = "\ud83d\udca1 已选：" + tag.Period + " - " + tag.CourseName;
			ScheduleHintText.Visibility = Visibility.Visible;
		}
		if (!string.IsNullOrWhiteSpace(tag.ClassName))
		{
			if (MergeClassCheckBox.IsChecked != true || SelectedClassNames.Count <= 1)
			{
				SelectedClassNames.Clear();
				AddSelectedClass(tag.ClassName);
			}
			else if (!SelectedClassNames.Contains<string>(tag.ClassName, StringComparer.OrdinalIgnoreCase))
			{
				AddSelectedClass(tag.ClassName);
			}
		}
	}

	private void ModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (ModeDescriptionText != null && ModeComboBox.SelectedItem is ComboBoxItem { Tag: var tag })
		{
			if (tag?.ToString() == "lenient")
			{
				ModeDescriptionText.Text = "\ud83d\udca1 宽松考试模式：完全不管控学生端，避免网络波动引起误关机中断考试。违禁词检测仅报警提示、不强退程序。";
				ModeDescriptionText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284C7"));
			}
			else
			{
				ModeDescriptionText.Text = "\ud83d\udca1 严格授课模式：完全管控学生端（防止学生强退学生端）以及拔网线/掉线自动关机保护，严格管控违禁进程和词汇。";
				ModeDescriptionText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"));
			}
		}
	}

}
