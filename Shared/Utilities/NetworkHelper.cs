using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace Shared.Utilities;

public static class NetworkHelper
{
	public static List<NetworkInterfaceInfo> GetLocalIPv4Addresses(bool excludeVirtual = false)
	{
		List<NetworkInterfaceInfo> list = new List<NetworkInterfaceInfo>();
		try
		{
			HashSet<string> knownTeacherIps = GetKnownTeacherIps();
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
				{
					continue;
				}
				bool flag = IsVirtualAdapter(networkInterface);
				if (excludeVirtual && flag)
				{
					continue;
				}
				IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
				IPAddress gatewayAddress = null;
				try
				{
					gatewayAddress = iPProperties.GatewayAddresses.Select((GatewayIPAddressInformation g) => g.Address).FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.None));
				}
				catch
				{
				}
				foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
				{
					if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicastAddress.Address))
					{
						byte[] addressBytes = unicastAddress.Address.GetAddressBytes();
						if (addressBytes.Length != 4 || addressBytes[0] != 169 || addressBytes[1] != 254)
						{
							int prefixLength = CalculatePrefixLength(unicastAddress.IPv4Mask);
							bool matchesTeacherSubnet = !flag && IsInKnownTeacherSubnet(unicastAddress.Address, unicastAddress.IPv4Mask, knownTeacherIps);
							list.Add(new NetworkInterfaceInfo
							{
								InterfaceId = networkInterface.Id,
								InterfaceName = networkInterface.Name,
								InterfaceType = GetInterfaceTypeDisplayName(networkInterface.NetworkInterfaceType),
								Address = unicastAddress.Address,
								Netmask = unicastAddress.IPv4Mask,
								PrefixLength = prefixLength,
								IsVirtual = flag,
								GatewayAddress = gatewayAddress,
								MatchesTeacherSubnet = matchesTeacherSubnet
							});
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("枚举本机网络接口失败", ex);
		}
		return list.OrderByDescending(CalculateInterfacePriorityScore).ToList();
	}

	public static HashSet<string> GetKnownTeacherIps()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			ClusterConfig clusterConfig = ClusterConfigHelper.Load();
			if (clusterConfig?.TeacherNodes != null)
			{
				foreach (TeacherClusterNode teacherNode in clusterConfig.TeacherNodes)
				{
					if (!string.IsNullOrWhiteSpace(teacherNode.IpAddress) && IPAddress.TryParse(teacherNode.IpAddress.Trim(), out IPAddress address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.Broadcast) && !address.ToString().StartsWith("127."))
					{
						hashSet.Add(address.ToString());
					}
				}
			}
		}
		catch
		{
		}
		try
		{
			string text = Registry.GetValue("HKEY_LOCAL_MACHINE\\Software\\SmartClassroom", "TeacherIP", null)?.ToString();
			if (!string.IsNullOrWhiteSpace(text) && IPAddress.TryParse(text.Trim(), out IPAddress address2))
			{
				hashSet.Add(text.Trim());
			}
			string text2 = Registry.GetValue("HKEY_CURRENT_USER\\Software\\SmartClassroom", "TeacherIP", null)?.ToString();
			if (!string.IsNullOrWhiteSpace(text2) && IPAddress.TryParse(text2.Trim(), out address2))
			{
				hashSet.Add(text2.Trim());
			}
		}
		catch
		{
		}
		return hashSet;
	}

	public static bool IsInKnownTeacherSubnet(IPAddress localIp, IPAddress? netmask)
	{
		return IsInKnownTeacherSubnet(localIp, netmask, GetKnownTeacherIps());
	}

	private static bool IsInKnownTeacherSubnet(IPAddress localIp, IPAddress? netmask, HashSet<string> knownIps)
	{
		try
		{
			if (knownIps.Count == 0)
			{
				return false;
			}
			foreach (string knownIp in knownIps)
			{
				if (IPAddress.TryParse(knownIp, out IPAddress address))
				{
					if (netmask != null && IsInSameSubnet(localIp, address, netmask))
					{
						return true;
					}
					byte[] addressBytes = localIp.GetAddressBytes();
					byte[] addressBytes2 = address.GetAddressBytes();
					if (addressBytes.Length == 4 && addressBytes2.Length == 4 && addressBytes[0] == addressBytes2[0] && addressBytes[1] == addressBytes2[1] && addressBytes[2] == addressBytes2[2])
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

	private static int CalculateInterfacePriorityScore(NetworkInterfaceInfo info)
	{
		int num = 0;
		if (!info.IsVirtual)
		{
			num += 1000;
		}
		if (!info.IsVirtual && info.MatchesTeacherSubnet)
		{
			num += 800;
		}
		if (info.HasGateway)
		{
			num += 500;
		}
		if (info.InterfaceType.Contains("以太网", StringComparison.OrdinalIgnoreCase) || info.InterfaceType.Contains("Ethernet", StringComparison.OrdinalIgnoreCase) || info.InterfaceName.Contains("以太网", StringComparison.OrdinalIgnoreCase) || info.InterfaceName.Contains("Ethernet", StringComparison.OrdinalIgnoreCase))
		{
			num += 200;
		}
		else if (info.InterfaceType.Contains("无线", StringComparison.OrdinalIgnoreCase) || info.InterfaceType.Contains("Wireless", StringComparison.OrdinalIgnoreCase) || info.InterfaceName.Contains("WLAN", StringComparison.OrdinalIgnoreCase) || info.InterfaceName.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase))
		{
			num += 100;
		}
		return num;
	}

	public static string GetLocalIPAddress(string? preferredAddressOrInterface = null)
	{
		if (!string.IsNullOrWhiteSpace(preferredAddressOrInterface))
		{
			string text = ResolvePreferredAddress(preferredAddressOrInterface);
			if (text != null)
			{
				SimpleLogger.Info($"使用指定网络地址: {text} (来源: {preferredAddressOrInterface})");
				return text;
			}
			SimpleLogger.Warn("无法解析指定的网络地址/接口 '" + preferredAddressOrInterface + "'，回退到自动探测");
		}
		try
		{
			List<NetworkInterfaceInfo> localIPv4Addresses = GetLocalIPv4Addresses(excludeVirtual: true);
			if (localIPv4Addresses.Count > 0)
			{
				NetworkInterfaceInfo networkInterfaceInfo = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.MatchesTeacherSubnet);
				if (networkInterfaceInfo != null)
				{
					return networkInterfaceInfo.Address.ToString();
				}
				NetworkInterfaceInfo networkInterfaceInfo2 = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.HasGateway);
				if (networkInterfaceInfo2 != null)
				{
					return networkInterfaceInfo2.Address.ToString();
				}
				NetworkInterfaceInfo networkInterfaceInfo3 = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo n) => n.InterfaceType.Contains("以太网", StringComparison.OrdinalIgnoreCase) || n.InterfaceType.Contains("Ethernet", StringComparison.OrdinalIgnoreCase) || n.InterfaceName.Contains("以太网", StringComparison.OrdinalIgnoreCase) || n.InterfaceName.Contains("Ethernet", StringComparison.OrdinalIgnoreCase)) ?? localIPv4Addresses[0];
				SimpleLogger.Info($"自动选用物理网卡: {networkInterfaceInfo3.Address} ({networkInterfaceInfo3.InterfaceName}, 网关: {((!networkInterfaceInfo3.HasGateway) ? "无" : networkInterfaceInfo3.GatewayAddress?.ToString())})");
				return networkInterfaceInfo3.Address.ToString();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("枚举物理网卡 IP 异常: " + ex.Message);
		}
		try
		{
			using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.IP);
			socket.Connect("8.8.8.8", 65530);
			if (socket.LocalEndPoint is IPEndPoint iPEndPoint)
			{
				string routeIp = iPEndPoint.Address.ToString();
				NetworkInterfaceInfo networkInterfaceInfo4 = GetLocalIPv4Addresses().FirstOrDefault((NetworkInterfaceInfo n) => n.Address.ToString() == routeIp);
				if (networkInterfaceInfo4 == null || !networkInterfaceInfo4.IsVirtual)
				{
					return routeIp;
				}
				SimpleLogger.Warn("默认路由探测命中了虚拟网卡 IP " + routeIp + "，已放弃并转入备用");
			}
		}
		catch
		{
		}
		try
		{
			List<NetworkInterfaceInfo> localIPv4Addresses2 = GetLocalIPv4Addresses();
			if (localIPv4Addresses2.Count > 0)
			{
				return localIPv4Addresses2[0].Address.ToString();
			}
		}
		catch
		{
		}
		return "127.0.0.1";
	}

	public static (IPAddress Address, int PrefixLength)? GetAddressPrefix(IPAddress ip)
	{
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses)
				{
					if (unicastAddress.Address.Equals(ip))
					{
						return (ip, CalculatePrefixLength(unicastAddress.IPv4Mask));
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error($"获取地址前缀失败: {ip}", ex);
		}
		return null;
	}

	public static bool IsInSameSubnet(IPAddress ip1, IPAddress ip2, IPAddress subnetMask)
	{
		byte[] addressBytes = ip1.GetAddressBytes();
		byte[] addressBytes2 = ip2.GetAddressBytes();
		byte[] addressBytes3 = subnetMask.GetAddressBytes();
		for (int i = 0; i < addressBytes.Length && i < addressBytes3.Length; i++)
		{
			if ((addressBytes[i] & addressBytes3[i]) != (addressBytes2[i] & addressBytes3[i]))
			{
				return false;
			}
		}
		return true;
	}

	public static IPAddress? GetSubnetBroadcastAddress(IPAddress address, IPAddress? mask)
	{
		if (mask == null || address.AddressFamily != AddressFamily.InterNetwork || mask.AddressFamily != AddressFamily.InterNetwork)
		{
			return null;
		}
		byte[] addressBytes = address.GetAddressBytes();
		byte[] addressBytes2 = mask.GetAddressBytes();
		if (addressBytes.Length != 4 || addressBytes2.Length != 4)
		{
			return null;
		}
		byte[] array = new byte[4];
		for (int i = 0; i < 4; i++)
		{
			array[i] = (byte)(addressBytes[i] | ~addressBytes2[i]);
		}
		IPAddress iPAddress = new IPAddress(array);
		if (iPAddress.Equals(IPAddress.Broadcast) || iPAddress.Equals(IPAddress.Any))
		{
			return null;
		}
		return iPAddress;
	}

	public static string GetMachineName()
	{
		return Environment.MachineName;
	}

	public static string GetMacAddress()
	{
		try
		{
			NetworkInterface networkInterface = (from n in NetworkInterface.GetAllNetworkInterfaces()
				where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
				orderby !IsVirtualAdapter(n) descending, n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet descending
				select n).FirstOrDefault();
			if (networkInterface != null)
			{
				return networkInterface.GetPhysicalAddress().ToString();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("获取MAC地址失败", ex);
		}
		return string.Empty;
	}

	private static string? ResolvePreferredAddress(string preferredAddressOrInterface)
	{
		List<NetworkInterfaceInfo> localIPv4Addresses = GetLocalIPv4Addresses();
		if (localIPv4Addresses.Count == 0)
		{
			SimpleLogger.Warn("本机无可用 IPv4 网络接口");
			return null;
		}
		if (IPAddress.TryParse(preferredAddressOrInterface, out IPAddress parsedIp))
		{
			NetworkInterfaceInfo networkInterfaceInfo = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo a) => a.Address.Equals(parsedIp));
			if (networkInterfaceInfo != null)
			{
				return networkInterfaceInfo.Address.ToString();
			}
			SimpleLogger.Warn($"指定的 IP {parsedIp} 不存在于任何活跃网络接口上");
			return null;
		}
		NetworkInterfaceInfo networkInterfaceInfo2 = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo a) => string.Equals(a.InterfaceName, preferredAddressOrInterface, StringComparison.OrdinalIgnoreCase));
		if (networkInterfaceInfo2 != null)
		{
			return networkInterfaceInfo2.Address.ToString();
		}
		NetworkInterfaceInfo networkInterfaceInfo3 = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo a) => string.Equals(a.InterfaceId, preferredAddressOrInterface, StringComparison.OrdinalIgnoreCase));
		if (networkInterfaceInfo3 != null)
		{
			return networkInterfaceInfo3.Address.ToString();
		}
		NetworkInterfaceInfo networkInterfaceInfo4 = localIPv4Addresses.FirstOrDefault((NetworkInterfaceInfo a) => a.InterfaceName.Contains(preferredAddressOrInterface, StringComparison.OrdinalIgnoreCase));
		if (networkInterfaceInfo4 != null)
		{
			SimpleLogger.Info($"部分匹配接口名: '{preferredAddressOrInterface}' -> {networkInterfaceInfo4.InterfaceName} ({networkInterfaceInfo4.Address})");
			return networkInterfaceInfo4.Address.ToString();
		}
		return null;
	}

	private static int CalculatePrefixLength(IPAddress? subnetMask)
	{
		if (subnetMask == null)
		{
			return 24;
		}
		byte[] addressBytes = subnetMask.GetAddressBytes();
		int num = 0;
		byte[] array = addressBytes;
		foreach (byte b in array)
		{
			int num2 = 7;
			while (num2 >= 0)
			{
				if ((b & (1 << num2)) != 0)
				{
					num++;
					num2--;
					continue;
				}
				return num;
			}
		}
		return num;
	}

	private static string GetInterfaceTypeDisplayName(NetworkInterfaceType type)
	{
		switch (type)
		{
		case NetworkInterfaceType.Ethernet:
			return "以太网";
		case NetworkInterfaceType.Wireless80211:
			return "无线";
		case NetworkInterfaceType.GigabitEthernet:
			return "千兆以太网";
		case NetworkInterfaceType.FastEthernetT:
		case NetworkInterfaceType.FastEthernetFx:
			return "快速以太网";
		case NetworkInterfaceType.Ppp:
			return "PPP";
		default:
			return type.ToString();
		}
	}

	private static bool IsVirtualAdapter(NetworkInterface nic)
	{
		string text = (nic.Description ?? string.Empty).ToUpperInvariant();
		string text2 = (nic.Name ?? string.Empty).ToUpperInvariant();
		string text3 = text + " " + text2;
		if (text3.Contains("VIRTUALBOX") || text3.Contains("VBOX") || text3.Contains("HOST-ONLY"))
		{
			return true;
		}
		if (text3.Contains("VMWARE") || text3.Contains("VMNET"))
		{
			return true;
		}
		if (text3.Contains("HYPER-V") || text3.Contains("VETHERNET") || text3.Contains("WSL"))
		{
			return true;
		}
		if (text3.Contains("PARALLELS") || text3.Contains("QEMU") || text3.Contains("RED HAT VIRTIO"))
		{
			return true;
		}
		if (text3.Contains("TAP-WINDOWS") || text3.Contains("TAP ADAPTER") || text3.Contains("WINTUN") || text3.Contains("WIREGUARD") || text3.Contains("TAILSCALE") || text3.Contains("ZEROTIER") || text3.Contains("META TUNNEL") || text3.Contains("SANGFOR") || text3.Contains("NPF_"))
		{
			return true;
		}
		if (text3.Contains("LOOPBACK ADAPTER") || text3.Contains("WI-FI DIRECT VIRTUAL"))
		{
			return true;
		}
		try
		{
			byte[] addressBytes = nic.GetPhysicalAddress().GetAddressBytes();
			if (addressBytes.Length >= 3)
			{
				switch ($"{addressBytes[0]:X2}-{addressBytes[1]:X2}-{addressBytes[2]:X2}")
				{
				case "08-00-27":
				case "0A-00-27":
				case "00-05-69":
				case "00-0C-29":
				case "00-50-56":
				case "00-15-5D":
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public static List<string> GetAllPhysicalMacs()
	{
		List<string> list = new List<string>();
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel || IsVirtualAdapter(networkInterface))
				{
					continue;
				}
				byte[] addressBytes = networkInterface.GetPhysicalAddress().GetAddressBytes();
				if (addressBytes.Length == 6)
				{
					string text = BitConverter.ToString(addressBytes).ToUpperInvariant();
					if (!list.Contains(text) && text != "00-00-00-00-00-00")
					{
						list.Add(text);
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("获取本机物理网卡 MAC 列表异常: " + ex.Message);
		}
		return list;
	}

	public static string GetPrimaryPhysicalMac()
	{
		try
		{
			NetworkInterface networkInterface = (from nic in NetworkInterface.GetAllNetworkInterfaces()
				where nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback && nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel && !IsVirtualAdapter(nic)
				orderby (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet) ? 1 : 0 descending, nic.Speed descending
				select nic).FirstOrDefault();
			if (networkInterface != null)
			{
				byte[] addressBytes = networkInterface.GetPhysicalAddress().GetAddressBytes();
				if (addressBytes.Length == 6)
				{
					string text = BitConverter.ToString(addressBytes).ToUpperInvariant();
					if (text != "00-00-00-00-00-00")
					{
						return text;
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("获取本机主要物理 MAC 异常: " + ex.Message);
		}
		List<string> allPhysicalMacs = GetAllPhysicalMacs();
		if (allPhysicalMacs.Count > 0)
		{
			return allPhysicalMacs[0];
		}
		try
		{
			NetworkInterface networkInterface2 = (from nic in NetworkInterface.GetAllNetworkInterfaces()
				where nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback && nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel
				orderby nic.Speed descending
				select nic).FirstOrDefault();
			if (networkInterface2 != null)
			{
				byte[] addressBytes2 = networkInterface2.GetPhysicalAddress().GetAddressBytes();
				if (addressBytes2.Length == 6)
				{
					string text2 = BitConverter.ToString(addressBytes2).ToUpperInvariant();
					if (text2 != "00-00-00-00-00-00")
					{
						return text2;
					}
				}
			}
		}
		catch
		{
		}
		return string.Empty;
	}

	public static bool IsInSameSubnetAsLocal(string? targetIp)
	{
		if (string.IsNullOrWhiteSpace(targetIp))
		{
			return false;
		}
		try
		{
			if (!IPAddress.TryParse(targetIp.Trim(), out IPAddress address))
			{
				return false;
			}
			byte[] addressBytes = address.GetAddressBytes();
			if (addressBytes.Length != 4)
			{
				return false;
			}
			foreach (NetworkInterfaceInfo localIPv4Address in GetLocalIPv4Addresses(excludeVirtual: true))
			{
				if (localIPv4Address.Netmask != null && IsInSameSubnet(localIPv4Address.Address, address, localIPv4Address.Netmask))
				{
					return true;
				}
				byte[] addressBytes2 = localIPv4Address.Address.GetAddressBytes();
				if (addressBytes2.Length == 4 && addressBytes2[0] == addressBytes[0] && addressBytes2[1] == addressBytes[1] && addressBytes2[2] == addressBytes[2])
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}
}
