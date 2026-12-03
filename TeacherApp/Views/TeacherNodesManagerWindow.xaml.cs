using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Newtonsoft.Json.Linq;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;

namespace TeacherApp.Views;

public partial class TeacherNodesManagerWindow : Window
{
	private readonly ObservableCollection<TeacherNodeViewModel> _allNodes = new ObservableCollection<TeacherNodeViewModel>();

	private readonly ObservableCollection<TeacherNodeViewModel> _displayedNodes = new ObservableCollection<TeacherNodeViewModel>();

	private bool _isUpdatingSelectAll;







	public TeacherNodesManagerWindow()
	{
		InitializeComponent();
		NodesDataGrid.ItemsSource = _displayedNodes;
		base.Loaded += async delegate
		{
			await LoadNodesAsync();
		};
	}

	private async Task LoadNodesAsync()
	{
		TeacherConfig teacherConfig = TeacherConfig.Load();
		if (string.IsNullOrWhiteSpace(teacherConfig.LicenseApiUrl))
		{
			MessageBox.Show("尚未配置 LocalServer 地址，请在注册表或配置中指定 ServerHost。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			var (flag, list, text) = await LicenseService.FetchTeacherNodesAsync(teacherConfig);
			if (!flag)
			{
				MessageBox.Show("拉取教师机列表失败: " + text, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
				return;
			}
			HashSet<string> hashSet = (from x in ClusterConfigHelper.Load()?.TeacherNodes
				select ClusterConfigHelper.NormalizeMachineId(x.MachineId) into x
				where !string.IsNullOrEmpty(x)
				select x).ToHashSet<string>(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			_allNodes.Clear();
			foreach (JObject item2 in list)
			{
				string text2 = item2["machine_id"]?.ToString() ?? "";
				string item = ClusterConfigHelper.NormalizeMachineId(text2);
				bool flag2 = item2["is_authorized"]?.Value<bool>() ?? false;
				TeacherNodeViewModel teacherNodeViewModel = new TeacherNodeViewModel
				{
					MachineId = text2,
					RoomName = (item2["room_name"]?.ToString() ?? ""),
					IpAddress = (item2["ip_address"]?.ToString() ?? ""),
					MacAddress = (item2["mac_address"]?.ToString() ?? ""),
					IsAuthorized = flag2,
					AuthorizedAt = (item2["authorized_at"]?.ToString() ?? ""),
					CreatedAt = (item2["created_at"]?.ToString() ?? ""),
					Notes = CleanNotes(item2["notes"]?.ToString() ?? ""),
					IsSelected = (flag2 && hashSet.Contains(item))
				};
				teacherNodeViewModel.PropertyChanged += delegate(object? s, PropertyChangedEventArgs e)
				{
					if (e.PropertyName == "IsSelected")
					{
						UpdateSelectAllState();
					}
				};
				_allNodes.Add(teacherNodeViewModel);
			}
			FilterNodes();
			UpdateStats();
		}
		catch (Exception ex)
		{
			MessageBox.Show("拉取失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void FilterNodes()
	{
		string value = SearchBox?.Text?.Trim().ToLowerInvariant() ?? "";
		_displayedNodes.Clear();
		foreach (TeacherNodeViewModel allNode in _allNodes)
		{
			if (string.IsNullOrEmpty(value) || allNode.RoomName.ToLowerInvariant().Contains(value) || allNode.MachineId.ToLowerInvariant().Contains(value) || allNode.IpAddress.ToLowerInvariant().Contains(value))
			{
				_displayedNodes.Add(allNode);
			}
		}
		UpdateSelectAllState();
	}

	private void UpdateStats()
	{
		int count = _allNodes.Count;
		int num = _allNodes.Count((TeacherNodeViewModel n) => n.IsAuthorized);
		int value = count - num;
		StatsText.Text = $"共 {count} 台设备 (已授权: {num}, 待审核: {value})";
	}

	private void UpdateSelectAllState()
	{
		if (SelectAllCheckBox == null || _isUpdatingSelectAll)
		{
			return;
		}
		_isUpdatingSelectAll = true;
		try
		{
			List<TeacherNodeViewModel> list = _displayedNodes.Where((TeacherNodeViewModel n) => n.IsAuthorized).ToList();
			if (list.Count == 0)
			{
				SelectAllCheckBox.IsChecked = false;
				SelectedCountText.Text = "已选择 0 台";
				return;
			}
			int value = list.Count((TeacherNodeViewModel n) => n.IsSelected);
			SelectedCountText.Text = $"已选择 {value} 台";
			bool flag = list.All((TeacherNodeViewModel n) => n.IsSelected);
			bool flag2 = list.All((TeacherNodeViewModel n) => !n.IsSelected);
			if (flag)
			{
				SelectAllCheckBox.IsChecked = true;
			}
			else if (flag2)
			{
				SelectAllCheckBox.IsChecked = false;
			}
			else
			{
				SelectAllCheckBox.IsChecked = null;
			}
		}
		finally
		{
			_isUpdatingSelectAll = false;
		}
	}

	private void SelectAll_Checked(object sender, RoutedEventArgs e)
	{
		if (_isUpdatingSelectAll)
		{
			return;
		}
		foreach (TeacherNodeViewModel displayedNode in _displayedNodes)
		{
			if (displayedNode.IsAuthorized)
			{
				displayedNode.IsSelected = true;
			}
		}
	}

	private void SelectAll_Unchecked(object sender, RoutedEventArgs e)
	{
		if (_isUpdatingSelectAll)
		{
			return;
		}
		foreach (TeacherNodeViewModel displayedNode in _displayedNodes)
		{
			displayedNode.IsSelected = false;
		}
	}

	private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		FilterNodes();
	}

	private async void RefreshNodes_Click(object sender, RoutedEventArgs e)
	{
		await LoadNodesAsync();
	}

	private void SaveToCluster_Click(object sender, RoutedEventArgs e)
	{
		List<TeacherNodeViewModel> list = _allNodes.Where((TeacherNodeViewModel n) => n.IsSelected && !string.IsNullOrWhiteSpace(n.MachineId)).ToList();
		if (list.Count == 0)
		{
			MessageBox.Show("请先勾选需要固化到母盘的教师机（支持点击全选）。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		ClusterConfig clusterConfig = ClusterConfigHelper.Load() ?? new ClusterConfig();
		List<string> list2 = new List<string>();
		foreach (TeacherNodeViewModel item in list)
		{
			string normMid = ClusterConfigHelper.NormalizeMachineId(item.MachineId);
			TeacherClusterNode teacherClusterNode = clusterConfig.TeacherNodes.FirstOrDefault((TeacherClusterNode n) => string.Equals(ClusterConfigHelper.NormalizeMachineId(n.MachineId), normMid, StringComparison.OrdinalIgnoreCase));
			if (teacherClusterNode != null)
			{
				teacherClusterNode.ClassroomId = item.RoomName;
				teacherClusterNode.MacAddress = item.MacAddress;
				teacherClusterNode.IpAddress = item.IpAddress;
				teacherClusterNode.Note = item.Notes;
			}
			else
			{
				clusterConfig.TeacherNodes.Add(new TeacherClusterNode
				{
					ClassroomId = item.RoomName,
					MachineId = normMid,
					MacAddress = item.MacAddress,
					IpAddress = item.IpAddress,
					Note = item.Notes
				});
			}
			string text = ((!string.IsNullOrWhiteSpace(item.RoomName)) ? item.RoomName : normMid);
			if (!string.IsNullOrWhiteSpace(item.IpAddress))
			{
				text = text + " (" + item.IpAddress + ")";
			}
			list2.Add(text);
		}
		if (ClusterConfigHelper.Save(clusterConfig))
		{
			try
			{
				string currentMid = ClusterConfigHelper.NormalizeMachineId(MachineRoleHelper.GetFastMachineId());
				if (list.Any((TeacherNodeViewModel n) => string.Equals(ClusterConfigHelper.NormalizeMachineId(n.MachineId), currentMid, StringComparison.OrdinalIgnoreCase)))
				{
					MachineRoleHelper.AuthorizeCurrentMachineAsTeacher();
				}
			}
			catch
			{
			}
			MessageBox.Show($"\ud83c\udf89 母盘固化成功！\n\n已将以下 {list.Count} 台机房教师机主板硬件码加密写入当前母盘系统：\n{string.Join("、", list2)}\n\n" + "当该母盘克隆分发到各个机房电脑后，这些机房的物理教师机开机将自动识别并直接放行，学生机则自动保持管控。", "母盘白名单固化完成", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			base.DialogResult = true;
			Close();
		}
		else
		{
			MessageBox.Show("写入母盘配置失败，请检查是否具备管理员权限。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private static string CleanNotes(string notes)
	{
		if (string.IsNullOrWhiteSpace(notes))
		{
			return "";
		}
		Match match = Regex.Match(notes, "(?:由.+?(?:登记|上报))\\s*[(（](.+?)[)）]");
		if (!match.Success)
		{
			return notes.Trim();
		}
		return match.Groups[1].Value.Trim();
	}

}
