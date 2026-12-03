using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;
using Shared.Models;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class NetworkManageService : IDisposable
{
	private record DnsRecord(string IfaceName, string IfaceId, bool IsDhcp, string[] Servers);

	private record GwRecord(string IfaceName, bool WasDhcp, string Ip, string Mask, string Gateway);

	private readonly List<DnsRecord> _savedDns = new List<DnsRecord>();

	private readonly object _dnsLock = new object();

	private readonly List<GwRecord> _savedGw = new List<GwRecord>();

	private readonly object _gwLock = new object();

	private static readonly string LegacyBackupFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gateway_backup.json");

	private static readonly string AppDataBackupFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl", "gateway_backup.json");

	public bool IsGatewayDisabled
	{
		get
		{
			lock (_gwLock)
			{
				return _savedGw.Count > 0;
			}
		}
	}

	public void SetDns(string primary, string? secondary)
	{
		lock (_dnsLock)
		{
			_savedDns.Clear();
			foreach (NetworkInterface activeInterface in GetActiveInterfaces())
			{
				bool flag = IsInterfaceDnsDhcp(activeInterface.Id);
				string[] servers = (flag ? Array.Empty<string>() : GetStaticDnsServers(activeInterface.Id));
				_savedDns.Add(new DnsRecord(activeInterface.Name, activeInterface.Id, flag, servers));
				RunNetsh($"interface ip set dnsservers \"{activeInterface.Name}\" static {primary} primary");
				if (!string.IsNullOrWhiteSpace(secondary))
				{
					RunNetsh($"interface ip add dnsservers \"{activeInterface.Name}\" {secondary} index=2");
				}
				SimpleLogger.Info("[NetworkManage] DNS 已设置 (" + activeInterface.Name + "): " + primary + (string.IsNullOrWhiteSpace(secondary) ? "" : (" / " + secondary)));
			}
		}
	}

	public void RestoreDns()
	{
		lock (_dnsLock)
		{
			if (_savedDns.Count == 0)
			{
				foreach (NetworkInterface activeInterface in GetActiveInterfaces())
				{
					RunNetsh("interface ip set dnsservers \"" + activeInterface.Name + "\" dhcp");
				}
				SimpleLogger.Warn("[NetworkManage] DNS 无保存状态，已降级还原为 DHCP");
				return;
			}
			foreach (DnsRecord savedDn in _savedDns)
			{
				if (savedDn.IsDhcp)
				{
					RunNetsh("interface ip set dnsservers \"" + savedDn.IfaceName + "\" dhcp");
					SimpleLogger.Info("[NetworkManage] DNS 已还原 DHCP (" + savedDn.IfaceName + ")");
				}
				else if (savedDn.Servers.Length != 0)
				{
					RunNetsh($"interface ip set dnsservers \"{savedDn.IfaceName}\" static {savedDn.Servers[0]} primary");
					for (int i = 1; i < savedDn.Servers.Length; i++)
					{
						RunNetsh($"interface ip add dnsservers \"{savedDn.IfaceName}\" {savedDn.Servers[i]} index={i + 1}");
					}
					SimpleLogger.Info("[NetworkManage] DNS 已还原静态 (" + savedDn.IfaceName + "): " + string.Join(", ", savedDn.Servers));
				}
				else
				{
					RunNetsh("interface ip set dnsservers \"" + savedDn.IfaceName + "\" static none");
				}
			}
			_savedDns.Clear();
		}
	}

	public NetworkManageService()
	{
		LoadBackup();
	}

	private void SaveBackup()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(AppDataBackupFilePath);
			if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string contents = JsonSerializer.Serialize(_savedGw);
			File.WriteAllText(AppDataBackupFilePath, contents);
			SimpleLogger.Info("[NetworkManage] 网关备份已写入本地文件: " + AppDataBackupFilePath);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[NetworkManage] 保存本地网关备份文件失败", ex);
		}
	}

	private void LoadBackup()
	{
		string text = null;
		if (File.Exists(AppDataBackupFilePath))
		{
			text = AppDataBackupFilePath;
		}
		else if (File.Exists(LegacyBackupFilePath))
		{
			text = LegacyBackupFilePath;
		}
		if (text == null)
		{
			return;
		}
		try
		{
			string text2 = File.ReadAllText(text);
			if (string.IsNullOrWhiteSpace(text2))
			{
				return;
			}
			List<GwRecord> list = JsonSerializer.Deserialize<List<GwRecord>>(text2);
			if (list == null || list.Count <= 0)
			{
				return;
			}
			if (HasActiveDefaultGateway())
			{
				SimpleLogger.Warn("[NetworkManage] 启动自动纠偏：虽存在历史网关备份，但物理网卡已具有有效默认网关，自动清除历史残留脏备份！");
				ClearBackupFile();
				return;
			}
			lock (_gwLock)
			{
				_savedGw.Clear();
				_savedGw.AddRange(list);
			}
			SimpleLogger.Info($"[NetworkManage] 从本地文件恢复了 {list.Count} 条网关备份 ({text})");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[NetworkManage] 加载本地网关备份文件失败", ex);
		}
	}

	private void ClearBackupFile()
	{
		TryDelete(AppDataBackupFilePath);
		TryDelete(LegacyBackupFilePath);
		static void TryDelete(string path)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
					SimpleLogger.Info("[NetworkManage] 本地网关备份文件已清除: " + path);
				}
			}
			catch
			{
				try
				{
					File.WriteAllText(path, "");
				}
				catch
				{
				}
			}
		}
	}

	public bool DisableGateway()
	{
		lock (_gwLock)
		{
			if (_savedGw.Count > 0)
			{
				SimpleLogger.Info("[NetworkManage] 网关已处于禁用状态，跳过重复禁用以保护备份数据");
				return true;
			}
			List<GwRecord> list = new List<GwRecord>();
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
				{
					continue;
				}
				IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
				GatewayIPAddressInformation gatewayIPAddressInformation = iPProperties.GatewayAddresses.FirstOrDefault((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.None) && g.Address.ToString() != "0.0.0.0");
				if (gatewayIPAddressInformation == null)
				{
					continue;
				}
				UnicastIPAddressInformation unicastIPAddressInformation = iPProperties.UnicastAddresses.FirstOrDefault((UnicastIPAddressInformation u) => u.Address.AddressFamily == AddressFamily.InterNetwork);
				if (unicastIPAddressInformation == null)
				{
					continue;
				}
				bool flag = iPProperties.GetIPv4Properties()?.IsDhcpEnabled ?? false;
				string text = unicastIPAddressInformation.Address.ToString();
				string subnetMask = GetSubnetMask(unicastIPAddressInformation);
				string text2 = gatewayIPAddressInformation.Address.ToString();
				list.Add(new GwRecord(networkInterface.Name, flag, text, subnetMask, text2));
				if (flag)
				{
					RunNetsh($"interface ip set address \"{networkInterface.Name}\" static {text} {subnetMask}");
					string[] array = (from d in iPProperties.DnsAddresses
						where d.AddressFamily == AddressFamily.InterNetwork
						select d.ToString()).ToArray();
					if (array.Length != 0)
					{
						RunNetsh($"interface ip set dnsservers \"{networkInterface.Name}\" static {array[0]} primary");
						for (int num = 1; num < array.Length; num++)
						{
							RunNetsh($"interface ip add dnsservers \"{networkInterface.Name}\" {array[num]} index={num + 1}");
						}
						SimpleLogger.Info("[NetworkManage] 已固化 DNS (" + networkInterface.Name + "): " + string.Join(", ", array));
					}
				}
				else
				{
					RunProcess("route", "delete 0.0.0.0 mask 0.0.0.0 " + text2);
				}
			}
			if (list.Count == 0)
			{
				SimpleLogger.Info("[NetworkManage] 未检测到任何带有默认网关的活跃网络接口");
				return false;
			}
			_savedGw.Clear();
			foreach (GwRecord c in list)
			{
				GatewayIPAddressInformation gatewayIPAddressInformation2 = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault((NetworkInterface n) => n.Name == c.IfaceName)?.GetIPProperties()?.GatewayAddresses.FirstOrDefault((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.None) && g.Address.ToString() != "0.0.0.0");
				if (gatewayIPAddressInformation2 == null)
				{
					_savedGw.Add(c);
					SimpleLogger.Info($"[NetworkManage] 已成功切断网关 ({c.IfaceName}): gw={c.Gateway}, wasDhcp={c.WasDhcp}");
				}
				else
				{
					SimpleLogger.Warn($"[NetworkManage] 网卡 [{c.IfaceName}] 网关未能移除（当前网关仍为 {gatewayIPAddressInformation2.Address}），通常是因为缺少管理员权限！");
				}
			}
			if (_savedGw.Count > 0)
			{
				SaveBackup();
				return true;
			}
			SimpleLogger.Error("[NetworkManage] 断网失败：所有网关均未成功移除！请检查是否已使用管理员身份运行学生端。");
			ClearBackupFile();
			return false;
		}
	}

	public List<GatewayBackupRecord> GetBackupRecords()
	{
		lock (_gwLock)
		{
			return _savedGw.Select((GwRecord r) => new GatewayBackupRecord
			{
				IfaceName = r.IfaceName,
				WasDhcp = r.WasDhcp,
				Ip = r.Ip,
				Mask = r.Mask,
				Gateway = r.Gateway
			}).ToList();
		}
	}

	public void RestoreGateway(List<GatewayBackupRecord>? externalBackup = null)
	{
		lock (_gwLock)
		{
			try
			{
				if (_savedGw.Count == 0 && externalBackup != null && externalBackup.Count > 0)
				{
					_savedGw.Clear();
					foreach (GatewayBackupRecord item in externalBackup)
					{
						_savedGw.Add(new GwRecord(item.IfaceName, item.WasDhcp, item.Ip, item.Mask, item.Gateway));
					}
					SimpleLogger.Info($"[NetworkManage] 从教师端发送的备份中加载了 {_savedGw.Count} 条记录进行恢复");
				}
				if (_savedGw.Count == 0)
				{
					if (HasActiveDefaultGateway())
					{
						return;
					}
					SimpleLogger.Warn("[NetworkManage] 恢复网关无保存状态且当前物理网卡无默认网关，正在执行安全自愈...");
					bool flag = false;
					foreach (NetworkInterface activeInterface in GetActiveInterfaces())
					{
						if (!IsInterfaceDhcp(activeInterface.Id))
						{
							IPv4InterfaceProperties iPv4Properties = activeInterface.GetIPProperties().GetIPv4Properties();
							if (iPv4Properties == null || !iPv4Properties.IsDhcpEnabled)
							{
								SimpleLogger.Warn("[NetworkManage] 网卡 [" + activeInterface.Name + "] 原配置为静态 IP，为保护机房网络拓扑不盲目更改为 DHCP");
								continue;
							}
						}
						RunNetsh("interface ip set address \"" + activeInterface.Name + "\" dhcp");
						RunNetsh("interface ip set dnsservers \"" + activeInterface.Name + "\" dhcp");
						flag = true;
						SimpleLogger.Info("[NetworkManage] 安全自愈还原 DHCP 接口: " + activeInterface.Name);
					}
					if (flag)
					{
						RunProcess("ipconfig", "/renew");
					}
					return;
				}
				bool flag2 = false;
				foreach (GwRecord item2 in _savedGw)
				{
					try
					{
						if (item2.WasDhcp)
						{
							RunNetsh("interface ip set address \"" + item2.IfaceName + "\" dhcp");
							RunNetsh("interface ip set dnsservers \"" + item2.IfaceName + "\" dhcp");
							SimpleLogger.Info("[NetworkManage] 已将网卡还原为 DHCP (" + item2.IfaceName + ")");
							flag2 = true;
							continue;
						}
						RunNetsh($"interface ip set address \"{item2.IfaceName}\" static {item2.Ip} {item2.Mask} {item2.Gateway}");
						SimpleLogger.Info("[NetworkManage] 已恢复静态网关 (" + item2.IfaceName + "): gw=" + item2.Gateway);
					}
					catch (Exception ex)
					{
						SimpleLogger.Warn("[NetworkManage] 还原网卡异常 (" + item2.IfaceName + "): " + ex.Message);
					}
				}
				if (flag2)
				{
					RunProcess("ipconfig", "/renew");
					SimpleLogger.Info("[NetworkManage] 已运行 ipconfig /renew 强制触发 DHCP 续租");
				}
			}
			finally
			{
				_savedGw.Clear();
				ClearBackupFile();
				SimpleLogger.Info("[NetworkManage] 恢复网络已执行完毕，断网状态与本地备份已彻底无条件清空");
			}
		}
	}

	public static bool HasActiveDefaultGateway()
	{
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
				{
					continue;
				}
				GatewayIPAddressInformationCollection gatewayIPAddressInformationCollection = networkInterface.GetIPProperties()?.GatewayAddresses;
				if (gatewayIPAddressInformationCollection == null)
				{
					continue;
				}
				foreach (GatewayIPAddressInformation item in gatewayIPAddressInformationCollection)
				{
					if (item.Address.AddressFamily == AddressFamily.InterNetwork && !item.Address.Equals(IPAddress.Any) && !item.Address.Equals(IPAddress.None) && item.Address.ToString() != "0.0.0.0")
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public void EnforceNoGateway()
	{
		if (!IsGatewayDisabled)
		{
			return;
		}
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
				{
					continue;
				}
				IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
				GatewayIPAddressInformation gatewayIPAddressInformation = iPProperties.GatewayAddresses.FirstOrDefault((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.None) && g.Address.ToString() != "0.0.0.0");
				if (gatewayIPAddressInformation == null)
				{
					continue;
				}
				UnicastIPAddressInformation unicastIPAddressInformation = iPProperties.UnicastAddresses.FirstOrDefault((UnicastIPAddressInformation u) => u.Address.AddressFamily == AddressFamily.InterNetwork);
				if (unicastIPAddressInformation == null)
				{
					continue;
				}
				string value = unicastIPAddressInformation.Address.ToString();
				string subnetMask = GetSubnetMask(unicastIPAddressInformation);
				bool flag = iPProperties.GetIPv4Properties()?.IsDhcpEnabled ?? false;
				SimpleLogger.Warn($"[NetworkManage] 巡检查出私自添加网关或切换为DHCP: {gatewayIPAddressInformation.Address} ({networkInterface.Name}, isDhcp={flag})，正在执行强力压制...");
				RunNetsh($"interface ip set address \"{networkInterface.Name}\" static {value} {subnetMask}");
				if (flag)
				{
					string[] array = (from d in iPProperties.DnsAddresses
						where d.AddressFamily == AddressFamily.InterNetwork
						select d.ToString()).ToArray();
					if (array.Length != 0)
					{
						RunNetsh($"interface ip set dnsservers \"{networkInterface.Name}\" static {array[0]} primary");
						for (int num = 1; num < array.Length; num++)
						{
							RunNetsh($"interface ip add dnsservers \"{networkInterface.Name}\" {array[num]} index={num + 1}");
						}
					}
				}
				RunProcess("route", $"delete 0.0.0.0 mask 0.0.0.0 {gatewayIPAddressInformation.Address}");
				SimpleLogger.Info("[NetworkManage] 已成功压制违规网关并固化静态IP (" + networkInterface.Name + ")");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[NetworkManage] EnforceNoGateway 异常", ex);
		}
	}

	private static IEnumerable<NetworkInterface> GetActiveInterfaces()
	{
		return from ni in NetworkInterface.GetAllNetworkInterfaces()
			where ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback && ni.GetIPProperties().UnicastAddresses.Any((UnicastIPAddressInformation u) => u.Address.AddressFamily == AddressFamily.InterNetwork)
			select ni;
	}

	private static bool IsInterfaceDnsDhcp(string interfaceId)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\" + interfaceId);
			return string.IsNullOrWhiteSpace(registryKey?.GetValue("NameServer") as string);
		}
		catch
		{
			return true;
		}
	}

	private static bool IsInterfaceDhcp(string interfaceId)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\" + interfaceId);
			if (registryKey?.GetValue("EnableDHCP") is int num)
			{
				return num == 1;
			}
		}
		catch
		{
		}
		return false;
	}

	private static string[] GetStaticDnsServers(string interfaceId)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\" + interfaceId);
			string text = registryKey?.GetValue("NameServer") as string;
			if (string.IsNullOrWhiteSpace(text))
			{
				return Array.Empty<string>();
			}
			return text.Split(new char[3] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static void RunNetsh(string args)
	{
		RunProcess("netsh", args);
	}

	private static void RunProcess(string exe, string args, int timeoutMs = 8000)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(exe, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			if (process != null && !process.WaitForExit(timeoutMs))
			{
				SimpleLogger.Warn($"[NetworkManage] {exe} {args} 超时");
			}
			else if (process == null || process.ExitCode != 0)
			{
				SimpleLogger.Warn($"[NetworkManage] {exe} {args} → exit={process?.ExitCode}");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn($"[NetworkManage] {exe} {args} 异常: {ex.Message}");
		}
	}

	private static string GetSubnetMask(UnicastIPAddressInformation uip)
	{
		if (uip.IPv4Mask != null && !uip.IPv4Mask.Equals(IPAddress.Any) && !uip.IPv4Mask.Equals(IPAddress.None) && uip.IPv4Mask.ToString() != "0.0.0.0")
		{
			return uip.IPv4Mask.ToString();
		}
		return PrefixToMask(uip.PrefixLength);
	}

	private static string PrefixToMask(int prefixLength)
	{
		if (prefixLength <= 0)
		{
			return "255.255.255.0";
		}
		if (prefixLength >= 32)
		{
			return "255.255.255.255";
		}
		byte[] bytes = BitConverter.GetBytes((uint)(~(-1 >>> prefixLength)));
		if (BitConverter.IsLittleEndian)
		{
			Array.Reverse(bytes);
		}
		return string.Join(".", bytes);
	}

	public void Dispose()
	{
	}
}
