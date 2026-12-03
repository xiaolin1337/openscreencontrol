using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;

namespace TeacherApp.Views;

public partial class LicenseDialog : Window
{








	public bool IsActivated { get; private set; }

	public LicenseDialog()
	{
		InitializeComponent();
		MachineIdBox.Text = LicenseService.GetMachineId();
		TeacherConfig teacherConfig = TeacherConfig.Load();
		if (!string.IsNullOrWhiteSpace(teacherConfig.LicenseKey))
		{
			LicenseKeyBox.Text = teacherConfig.LicenseKey;
		}
		StatusText.Text = "可从服务器导入多机房教师机母盘白名单，或输入商业授权码激活";
		LoadPhysicalIpDisplay();
		LoadClusterConfigDisplay();
	}

	private void LoadPhysicalIpDisplay()
	{
		try
		{
			TeacherConfig localConfig = TeacherConfig.Load();
			List<NetworkInterfaceInfo> localIPv4Addresses = NetworkHelper.GetLocalIPv4Addresses();
			PhysicalIpComboBox.ItemsSource = localIPv4Addresses;
			if (localIPv4Addresses.Count > 0)
			{
				NetworkInterfaceInfo networkInterfaceInfo = null;
				if (!string.IsNullOrWhiteSpace(localConfig.AdvertiseAddress))
				{
					networkInterfaceInfo = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.Address.ToString() == localConfig.AdvertiseAddress);
				}
				if (networkInterfaceInfo == null)
				{
					networkInterfaceInfo = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual && n.HasGateway) ?? localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual) ?? localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.HasGateway) ?? localIPv4Addresses[0];
				}
				PhysicalIpComboBox.SelectedItem = networkInterfaceInfo;
				UpdateIpLabel(networkInterfaceInfo);
			}
			else
			{
				PhysicalIpLabel.Text = "本机网络地址（未检测到任何活动 IPv4 网卡）：";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[LicenseDialog] 获取本机 IP 异常: " + ex.Message);
		}
	}

	private void PhysicalIpComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (PhysicalIpComboBox.SelectedItem is NetworkInterfaceInfo nicInfo)
		{
			UpdateIpLabel(nicInfo);
		}
	}

	private void UpdateIpLabel(NetworkInterfaceInfo? nicInfo)
	{
		if (nicInfo != null)
		{
			string value = (nicInfo.HasGateway ? $"，网关 {nicInfo.GatewayAddress}" : "，无网关");
			string value2 = (nicInfo.IsVirtual ? " [虚拟机/虚拟网卡]" : " [物理网卡]");
			PhysicalIpLabel.Text = $"本机授权绑定 IPv4 地址 ({nicInfo.InterfaceName} - {nicInfo.InterfaceType}{value}{value2})：";
		}
	}

	private string? GetSelectedIpAddress()
	{
		if (PhysicalIpComboBox.SelectedItem is NetworkInterfaceInfo networkInterfaceInfo)
		{
			return networkInterfaceInfo.Address.ToString();
		}
		return null;
	}

	private void LoadClusterConfigDisplay()
	{
		try
		{
			ClusterConfig clusterConfig = ClusterConfigHelper.Load();
			if (clusterConfig != null && clusterConfig.TeacherNodes.Count > 0)
			{
				IEnumerable<string> values = clusterConfig.TeacherNodes.Select(delegate(TeacherClusterNode n)
				{
					string text = ((!string.IsNullOrWhiteSpace(n.ClassroomId)) ? n.ClassroomId : n.MachineId);
					return string.IsNullOrWhiteSpace(n.IpAddress) ? text : (text + " (" + n.IpAddress + ")");
				});
				ClusterSavedStatusText.Text = $"✔ 当前母盘已固化 {clusterConfig.TeacherNodes.Count} 台教师机: {string.Join("、", values)}";
				ClusterSavedStatusText.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
			}
			else
			{
				ClusterSavedStatusText.Text = "当前母盘暂无固化配置（尚未导入）";
				ClusterSavedStatusText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
			}
		}
		catch
		{
			ClusterSavedStatusText.Text = "母盘配置加载失败";
		}
	}

	private void CopyMachineId_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Clipboard.SetText(MachineIdBox.Text);
			SetStatus("✔ 主板硬件码已复制到剪贴板", "#059669");
		}
		catch (Exception ex)
		{
			SetStatus("复制失败: " + ex.Message, "#EF4444");
		}
	}

	private void CopyPhysicalIp_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string selectedIpAddress = GetSelectedIpAddress();
			if (!string.IsNullOrWhiteSpace(selectedIpAddress))
			{
				Clipboard.SetText(selectedIpAddress);
				SetStatus("✔ 已复制选中的 IP 地址: " + selectedIpAddress, "#059669");
			}
			else
			{
				SetStatus("未选择有效 IP 地址", "#EF4444");
			}
		}
		catch (Exception ex)
		{
			SetStatus("复制失败: " + ex.Message, "#EF4444");
		}
	}

	private void ImportFromLocalServer_Click(object sender, RoutedEventArgs e)
	{
		if (new TeacherNodesManagerWindow
		{
			Owner = this
		}.ShowDialog() == true)
		{
			LoadClusterConfigDisplay();
			SetStatus("✔ 母盘白名单已更新！克隆到各机房电脑后，这些教师机将开机自动放行。", "#059669");
		}
		else
		{
			LoadClusterConfigDisplay();
		}
	}

	private async void Activate_Click(object sender, RoutedEventArgs e)
	{
		string key = LicenseKeyBox.Text.Trim();
		TeacherConfig localConfig = TeacherConfig.Load();
		localConfig.LicenseKey = key;
		if (OfflineLicenseService.IsOfflineLicenseFormat(key))
		{
			string machineId = LicenseService.GetMachineId();
			var (flag, text, offlineLicensePayload) = OfflineLicenseService.VerifyLicense(key, machineId);
			if (flag && offlineLicensePayload != null)
			{
				localConfig.LicenseKey = key;
				localConfig.LicenseMaxStudents = offlineLicensePayload.Stu;
				localConfig.LicenseMaxDevices = ((offlineLicensePayload.Dev <= 0) ? 1 : offlineLicensePayload.Dev);
				localConfig.LicenseExpiresAt = offlineLicensePayload.Exp;
				localConfig.LicenseSchoolName = ((!string.IsNullOrWhiteSpace(offlineLicensePayload.School)) ? offlineLicensePayload.School : "试用客户");
				localConfig.LastOnlineVerify = DateTime.UtcNow.ToString("o");
				localConfig.RefreshMachineSignature();
				string selectedIpAddress = GetSelectedIpAddress();
				if (!string.IsNullOrWhiteSpace(selectedIpAddress))
				{
					localConfig.AdvertiseAddress = selectedIpAddress;
				}
				localConfig.Save();
				MachineRoleHelper.AuthorizeCurrentMachineAsTeacher(selectedIpAddress, localConfig.ChannelId);
				DateTime result;
				string value = (DateTime.TryParse(offlineLicensePayload.Exp, out result) ? result.ToLocalTime().ToString("yyyy-MM-dd") : offlineLicensePayload.Exp);
				SetStatus($"\ud83c\udf89 专属离线授权激活成功！[上限 {offlineLicensePayload.Stu} 台学生端，到期: {value}]", "#059669");
				MessageBox.Show(this, $"\ud83c\udf89 专属离线授权激活成功！\n\n授权类型: {((offlineLicensePayload.Type == "trial") ? "试用体验版" : "商业正式版")}\n授权单位: {localConfig.LicenseSchoolName}\n学生端上限: {offlineLicensePayload.Stu} 台\n有效期限至: {value}\n\n软件已授权本机为合法教师机，点击确定立即进入教学界面！", "激活成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				IsActivated = true;
				base.DialogResult = true;
				Close();
			}
			else
			{
				SetStatus("离线授权验证失败: " + text, "#EF4444");
				MessageBox.Show(this, "离线专属授权码验证未通过：\n\n" + text, "授权失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			return;
		}
		if (!string.IsNullOrWhiteSpace(localConfig.LicenseApiUrl))
		{
			SetStatus("正在向本地 LocalServer 核验本机主板硬件码授权...", "#2563EB");
			base.IsEnabled = false;
			try
			{
				var (flag2, flag3, text2) = await LicenseService.VerifyTeacherNodeAsync(localConfig);
				if (flag2)
				{
					string selectedIpAddress2 = GetSelectedIpAddress();
					if (!string.IsNullOrWhiteSpace(selectedIpAddress2))
					{
						localConfig.AdvertiseAddress = selectedIpAddress2;
					}
					localConfig.Save();
					MachineRoleHelper.AuthorizeCurrentMachineAsTeacher(selectedIpAddress2, localConfig.ChannelId);
					SetStatus("\ud83c\udf89 本地服务器已授权本机主板码！正在启动...", "#059669");
					IsActivated = true;
					base.DialogResult = true;
					Close();
					return;
				}
				if (flag3 && string.IsNullOrEmpty(key))
				{
					SetStatus(text2, "#EF4444");
					return;
				}
			}
			catch (Exception ex)
			{
				SetStatus("核验异常: " + ex.Message, "#EF4444");
			}
			finally
			{
				base.IsEnabled = true;
			}
		}
		if (string.IsNullOrEmpty(key))
		{
			SetStatus("请输入授权码，或点击下方「\ud83d\udce4 登记本机到服务器」等待管理员后台审批", "#EF4444");
			return;
		}
		SetStatus("正在向云端提交商业授权激活...", "#2563EB");
		base.IsEnabled = false;
		try
		{
			string text3 = await LicenseService.ActivateOnlineAsync(localConfig);
			if (text3 == null)
			{
				string selectedIpAddress3 = GetSelectedIpAddress();
				if (!string.IsNullOrWhiteSpace(selectedIpAddress3))
				{
					localConfig.AdvertiseAddress = selectedIpAddress3;
				}
				localConfig.Save();
				MachineRoleHelper.AuthorizeCurrentMachineAsTeacher(selectedIpAddress3, localConfig.ChannelId);
				SetStatus("\ud83c\udf89 商业授权码激活成功！", "#059669");
				IsActivated = true;
				base.DialogResult = true;
				Close();
			}
			else
			{
				SetStatus(text3, "#EF4444");
			}
		}
		catch (Exception ex2)
		{
			SetStatus("激活异常: " + ex2.Message, "#EF4444");
		}
		finally
		{
			base.IsEnabled = true;
		}
	}

	private async void ReportNode_Click(object sender, RoutedEventArgs e)
	{
		TeacherConfig teacherConfig = TeacherConfig.Load();
		if (string.IsNullOrWhiteSpace(teacherConfig.LicenseApiUrl))
		{
			SetStatus("本地未配置 LocalServer 服务器地址，请先在注册表或配置中指定 ServerHost", "#EF4444");
			return;
		}
		string defaultValue = ((!string.IsNullOrWhiteSpace(LicenseService.CurrentRoomName)) ? LicenseService.CurrentRoomName : "南4-201");
		InputDialog inputDialog = new InputDialog("登记本机到 LocalServer", "请输入当前机房名称或编号（例如：南4-201、实训楼A203）：", defaultValue)
		{
			Owner = this
		};
		if (inputDialog.ShowDialog() != true)
		{
			return;
		}
		string input = inputDialog.InputText.Trim();
		if (string.IsNullOrWhiteSpace(input))
		{
			return;
		}
		SetStatus("正在上报主板硬件码至本地服务器...", "#2563EB");
		base.IsEnabled = false;
		try
		{
			var (flag, flag2, text) = await LicenseService.ReportTeacherNodeAsync(teacherConfig, input);
			if (flag)
			{
				if (flag2)
				{
					SetStatus("\ud83c\udf89 本机主板码已在 LocalServer 授权通过！请直接点击「立即激活」放行进入。", "#059669");
					MessageBox.Show(this, "当前机器已获 LocalServer 授权！点击「立即激活」即可放行进入。", "登记成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
					return;
				}
				SetStatus("✔ 登记成功！主板码 (" + LicenseService.GetMachineId() + ") 已提交至服务器，请联系管理员在后台审批。", "#059669");
				MessageBox.Show(this, $"登记成功！\n\n主板硬件码: {LicenseService.GetMachineId()}\n机房名称: {input}\n\n请管理员登录 LocalServer 管理后台勾选该节点并批准授权。", "已上报待审批", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				SetStatus(text, "#EF4444");
			}
		}
		catch (Exception ex)
		{
			SetStatus("上报异常: " + ex.Message, "#EF4444");
		}
		finally
		{
			base.IsEnabled = true;
		}
	}

	private void SetStatus(string text, string color)
	{
		StatusText.Text = text;
		StatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
	}

	private void Exit_Click(object sender, RoutedEventArgs e)
	{
		IsActivated = false;
		base.DialogResult = false;
		Close();
	}

}
