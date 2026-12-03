using System;
using System.CodeDom.Compiler;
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
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared.Utilities;
using StudentAgent.ViewModels;

namespace StudentAgent.Views;

public partial class StudentSettingsWindow : Window
{
	private readonly MainViewModel _vm;















	public StudentSettingsWindow(MainViewModel vm)
	{
		InitializeComponent();
		_vm = vm;
		NetworkInterfaceCombo.ItemsSource = _vm.NetworkInterfaces;
		NetworkInterfaceCombo.SelectedItem = _vm.SelectedNetworkInterface;
		NetworkInterfaceCombo.DisplayMemberPath = "ShortDisplayText";
		BindAddressText.Text = "当前: " + _vm.BindAddressDisplay;
		ChannelTextBox.Text = _vm.Config.ClassroomId;
		EnableDebugLogCheckBox.IsChecked = _vm.Config.EnableDebugLog;
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl", "Logs");
		LogPathText.Text = text;
		PopulateDiagnostics();
	}

	private void PopulateDiagnostics()
	{
		try
		{
			if (_vm.IsConnected)
			{
				CurrentConnStatusText.Text = "● 已连接教师端";
				CurrentConnStatusText.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
				string value = (string.IsNullOrWhiteSpace(_vm.TeacherName) ? "默认教师端" : _vm.TeacherName);
				string value2 = ((!string.IsNullOrWhiteSpace(_vm.Config.LastConnectedTeacherAddress)) ? _vm.Config.LastConnectedTeacherAddress : "局域网");
				CurrentTargetText.Text = $"{value2}:{_vm.Config.TeacherServerPort} (频道: {_vm.ConnectedChannel} | 名称: {value})";
				ClusterConfig clusterConfig = ClusterConfigHelper.Load();
				bool flag = false;
				if (clusterConfig?.TeacherNodes != null && !string.IsNullOrWhiteSpace(_vm.Config.LastConnectedTeacherAddress))
				{
					flag = clusterConfig.TeacherNodes.Any((TeacherClusterNode n) => string.Equals(n.IpAddress?.Trim(), _vm.Config.LastConnectedTeacherAddress.Trim(), StringComparison.OrdinalIgnoreCase));
				}
				if (flag)
				{
					CurrentTrustText.Text = "\ud83d\udee1\ufe0f 命中注册表受信任白名单 (权威节点)";
					CurrentTrustText.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
				}
				else
				{
					CurrentTrustText.Text = "⚠\ufe0f 局域网动态接入 (未在注册表硬件白名单中，平级连接)";
					CurrentTrustText.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 6));
				}
			}
			else
			{
				CurrentConnStatusText.Text = "○ 未连接 (正在广播搜索教师端...)";
				CurrentConnStatusText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
				CurrentTargetText.Text = "无活跃连接";
				CurrentTrustText.Text = "--";
			}
			string text = _vm.Config.InstallChannel;
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
				string text2 = registryKey?.GetValue("InstallChannel")?.ToString();
				if (!string.IsNullOrWhiteSpace(text2))
				{
					text = text2.Trim();
				}
			}
			catch
			{
			}
			RegInstallChannelText.Text = (string.IsNullOrWhiteSpace(text) ? "未指定 (默认01)" : text);
			string effectiveServerHost = ServerHostConfigHelper.GetEffectiveServerHost();
			RegServerHostText.Text = (string.IsNullOrWhiteSpace(effectiveServerHost) ? "未配置" : effectiveServerHost);
			ClusterConfig clusterConfig2 = ClusterConfigHelper.Load();
			if (clusterConfig2 != null && clusterConfig2.TeacherNodes != null && clusterConfig2.TeacherNodes.Count > 0)
			{
				ClusterNodesEmptyTip.Visibility = Visibility.Collapsed;
				ClusterNodesContainer.Children.Clear();
				int num = 1;
				{
					foreach (TeacherClusterNode teacherNode in clusterConfig2.TeacherNodes)
					{
						Border border = new Border
						{
							Background = Brushes.White,
							CornerRadius = new CornerRadius(6.0),
							BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
							BorderThickness = new Thickness(1.0),
							Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
							Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
						};
						StackPanel stackPanel = new StackPanel();
						StackPanel stackPanel2 = new StackPanel
						{
							Orientation = Orientation.Horizontal,
							Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
						};
						TextBlock element = new TextBlock
						{
							Text = $"节点 #{num++} 【机房: {teacherNode.ClassroomId}】",
							FontWeight = FontWeights.Bold,
							FontSize = 12.0,
							Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
						};
						stackPanel2.Children.Add(element);
						if (!string.IsNullOrWhiteSpace(teacherNode.Note))
						{
							TextBlock element2 = new TextBlock
							{
								Text = " (" + teacherNode.Note + ")",
								FontSize = 11.0,
								Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
								VerticalAlignment = VerticalAlignment.Center
							};
							stackPanel2.Children.Add(element2);
						}
						stackPanel.Children.Add(stackPanel2);
						TextBlock element3 = new TextBlock
						{
							Text = "IP: " + ((!string.IsNullOrWhiteSpace(teacherNode.IpAddress)) ? teacherNode.IpAddress : "未指定") + "  |  MAC: " + ((!string.IsNullOrWhiteSpace(teacherNode.MacAddress)) ? teacherNode.MacAddress : "未绑定"),
							FontSize = 11.0,
							Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105))
						};
						stackPanel.Children.Add(element3);
						if (!string.IsNullOrWhiteSpace(teacherNode.MachineId))
						{
							TextBlock element4 = new TextBlock
							{
								Text = "机器码: " + teacherNode.MachineId,
								FontSize = 10.0,
								Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
								Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
							};
							stackPanel.Children.Add(element4);
						}
						border.Child = stackPanel;
						ClusterNodesContainer.Children.Add(border);
					}
					return;
				}
			}
			ClusterNodesEmptyTip.Visibility = Visibility.Visible;
		}
		catch (Exception ex)
		{
			ClusterNodesEmptyTip.Text = "读取注册表预备教师机异常: " + ex.Message;
			ClusterNodesEmptyTip.Visibility = Visibility.Visible;
		}
	}

	private void SaveConfig_Click(object sender, RoutedEventArgs e)
	{
		if (NetworkInterfaceCombo.SelectedItem != null)
		{
			_vm.SelectedNetworkInterface = (NetworkInterfaceInfo)NetworkInterfaceCombo.SelectedItem;
		}
		string text = ChannelTextBox.Text.Trim();
		if (!string.IsNullOrEmpty(text))
		{
			_vm.Config.ClassroomId = text;
		}
		_vm.Config.EnableDebugLog = EnableDebugLogCheckBox.IsChecked == true;
		SimpleLogger.Enabled = _vm.Config.EnableDebugLog;
		SimpleLogger.IsDebugEnabled = _vm.Config.EnableDebugLog;
		_vm.SaveConfigCommand.Execute(null);
		MessageBox.Show("配置已保存", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
	}

	private void EnableDebugLogCheckBox_Click(object sender, RoutedEventArgs e)
	{
		bool valueOrDefault = EnableDebugLogCheckBox.IsChecked == true;
		_vm.Config.EnableDebugLog = valueOrDefault;
		_vm.Config.Save();
		SimpleLogger.Enabled = valueOrDefault;
		SimpleLogger.IsDebugEnabled = valueOrDefault;
		if (valueOrDefault)
		{
			SimpleLogger.Info("[运维诊断] 已手动开启调试日志输出 (Debug Log)");
		}
	}

	private void LogPathText_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl", "Logs");
			if (!Directory.Exists(text))
			{
				Directory.CreateDirectory(text);
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = text,
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			MessageBox.Show("打开日志目录失败: " + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private async void SwitchToTeacher_Click(object sender, RoutedEventArgs e)
	{
		string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
		string teacherPath = Path.Combine(baseDirectory, "..", "Teacher", "TeacherApp.exe");
		if (!File.Exists(teacherPath))
		{
			teacherPath = Path.Combine(baseDirectory, "TeacherApp.exe");
		}
		if (!File.Exists(teacherPath))
		{
			MessageBox.Show("未找到教师端程序文件，请检查安装目录是否完整。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return;
		}
		string machineId = MachineFingerprintHelper.GetMachineId();
		string serverHost = ServerHostConfigHelper.GetEffectiveServerHost();
		bool num = ClusterConfigHelper.IsCurrentMachineTeacher();
		bool flag = false;
		bool isServerAuthorized = false;
		if (!num)
		{
			if (string.IsNullOrWhiteSpace(serverHost))
			{
				MessageBox.Show("【智慧课堂 — 安全权限拦截】\n\n未配置 LocalServer 管理服务器地址，且本机不属于预设教师机白名单，禁止切换为教师端。\n\n本机主板硬件码: " + machineId, "无法校验权限", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			string serverMessage = "";
			string connectError = "";
			if (sender is Button button)
			{
				button.IsEnabled = false;
			}
			try
			{
				(bool, string, string) obj = await CheckTeacherNodeAuthAsync(serverHost, machineId);
				bool item = obj.Item1;
				string item2 = obj.Item2;
				flag = true;
				isServerAuthorized = item;
				serverMessage = item2;
			}
			catch (Exception ex)
			{
				flag = false;
				connectError = ex.Message;
			}
			finally
			{
				if (sender is Button button2)
				{
					button2.IsEnabled = true;
				}
			}
			if (!flag)
			{
				MessageBox.Show("【智慧课堂 — 安全权限拦截】\n\n无法连接 LocalServer 管理服务器，无法验证本机是否已获教师端审批授权，禁止切换为教师端！\n\n服务器地址: " + serverHost + "\n失败原因: " + connectError + "\n本机主板硬件码: " + machineId + "\n\n请检查网络连接并确认 LocalServer 服务正常运行后重试。", "服务器连接失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			if (!isServerAuthorized)
			{
				if (MessageBox.Show("【智慧课堂 — 安全权限拦截】\n\nLocalServer 服务器明确拒绝本机切换为教师端（尚未在后台审批授权）！\n\n本机主板硬件码: " + machineId + "\n服务器当前状态: " + serverMessage + "\n\n为防止管理员密码泄露导致学生彻底摆脱教师机脱管，学生机切换教师端必须由管理员在 LocalServer 管理后台审批授权该节点。\n\n是否立即向服务器上报本机硬件码并等待管理员审批？", "服务器明确拒绝", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
				{
					var (flag2, text) = await ReportTeacherNodeAsync(serverHost, machineId, _vm?.Config?.ClassroomId);
					MessageBox.Show(flag2 ? ("✔ 资产上报成功！\n\n" + text + "\n\n请管理员登录 LocalServer 管理后台（教师节点管理）勾选并批准该节点后，即可在此再次点击切换。") : ("上报失败: " + text), "节点登记状态", MessageBoxButton.OK, flag2 ? MessageBoxImage.Asterisk : MessageBoxImage.Hand);
				}
				return;
			}
		}
		string mode = "authorized";
		if (MessageBox.Show("确定要退出当前学生端，并切换启动教师端吗？", "切换确认", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			string text2 = SwitchTokenHelper.GenerateSwitchToken(mode);
			string args = "--switch-token \"" + text2 + "\"";
			StartTeacherApp(teacherPath, args);
		}
	}

	private void StartTeacherApp(string teacherPath, string args)
	{
		try
		{
			Process.Start(new ProcessStartInfo(teacherPath, args)
			{
				UseShellExecute = true,
				WorkingDirectory = Path.GetDirectoryName(teacherPath)
			});
			Close();
			Application.Current?.Dispatcher.Invoke(delegate
			{
				if (Application.Current.MainWindow is MainWindow mainWindow)
				{
					mainWindow.RealExit();
				}
				else
				{
					Application.Current.Shutdown();
				}
			});
		}
		catch (Exception ex)
		{
			MessageBox.Show("启动教师端失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private static async Task<(bool authorized, string message, string roomName)> CheckTeacherNodeAuthAsync(string serverHost, string machineId)
	{
		string text = serverHost.TrimEnd('/');
		if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			text = "http://" + text;
		}
		string requestUri = text + "/api/node/verify";
		using HttpClient http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(5.0)
		};
		string content = JsonConvert.SerializeObject(new
		{
			machine_id = machineId
		});
		using StringContent content2 = new StringContent(content, Encoding.UTF8, "application/json");
		JObject jObject = JObject.Parse(await (await http.PostAsync(requestUri, content2)).Content.ReadAsStringAsync());
		bool valueOrDefault = (bool?)jObject["authorized"] == true;
		string item = jObject["message"]?.ToString() ?? jObject["detail"]?.ToString() ?? "未授权";
		string item2 = jObject["room_name"]?.ToString() ?? "";
		return (authorized: valueOrDefault, message: item, roomName: item2);
	}

	private static async Task<(bool success, string message)> ReportTeacherNodeAsync(string serverHost, string machineId, string? classroomId)
	{
		string text = serverHost.TrimEnd('/');
		if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			text = "http://" + text;
		}
		string requestUri = text + "/api/node/report";
		using HttpClient http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(5.0)
		};
		string ip_address = NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true).FirstOrDefault()?.Address.ToString() ?? "";
		string primaryPhysicalMac = NetworkHelper.GetPrimaryPhysicalMac();
		string room_name = ((!string.IsNullOrWhiteSpace(classroomId)) ? classroomId : Environment.MachineName);
		string content = JsonConvert.SerializeObject(new
		{
			machine_id = machineId,
			room_name = room_name,
			ip_address = ip_address,
			mac_address = primaryPhysicalMac,
			notes = $"学生端申请切换教师端 ({DateTime.Now:yyyy-MM-dd HH:mm})"
		});
		using StringContent content2 = new StringContent(content, Encoding.UTF8, "application/json");
		HttpResponseMessage resp = await http.PostAsync(requestUri, content2);
		JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync());
		bool flag = resp.IsSuccessStatusCode && jObject["status"]?.ToString() == "ok";
		string item = jObject["message"]?.ToString() ?? jObject["detail"]?.ToString() ?? (flag ? "已成功登记到服务器，请联系管理员审批" : "上报失败");
		return (success: flag, message: item);
	}

	private void ExitApp_Click(object sender, RoutedEventArgs e)
	{
		UninstallAuthWindow uninstallAuthWindow = new UninstallAuthWindow(null, isExitMode: true);
		uninstallAuthWindow.Owner = this;
		if (uninstallAuthWindow.ShowDialog() != true || !uninstallAuthWindow.IsAuthorized)
		{
			return;
		}
		Close();
		Application.Current?.Dispatcher.Invoke(delegate
		{
			if (Application.Current.MainWindow is MainWindow mainWindow)
			{
				mainWindow.RealExit();
			}
			else
			{
				Application.Current.Shutdown();
			}
		});
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

}
