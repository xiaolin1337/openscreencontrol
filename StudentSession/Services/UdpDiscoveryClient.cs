using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Models;

namespace StudentAgent.Services;

public class UdpDiscoveryClient : IDisposable
{
	private UdpClient? _udpClient;

	private CancellationTokenSource? _cts;

	private readonly StudentConfig _config;

	private int _discoveryLogCounter;

	private string? _lastBoundInfo;

	private static readonly IPAddress MulticastAddress = IPAddress.Parse("224.52.52.1");

	private static readonly IPAddress LegacyMulticastAddress = IPAddress.Parse("239.255.52.1");

	private const int SIO_UDP_CONNRESET = -1744830452;

	public event Action<List<DiscoveryResponse>>? OnTeachersDiscovered;

	public UdpDiscoveryClient(StudentConfig config)
	{
		_config = config;
	}

	public void StartDiscovery()
	{
		StopDiscovery();
		_discoveryLogCounter = 0;
		_cts = new CancellationTokenSource();
		Task.Run(() => DiscoveryLoop(_cts.Token));
	}

	public void StopDiscovery()
	{
		_cts?.Cancel();
		_udpClient?.Close();
		_udpClient = null;
	}

	public void RestartDiscovery()
	{
		SimpleLogger.Info("重新启动 UDP 教师端发现...");
		StartDiscovery();
	}

	private UdpClient CreateBoundUdpClient(List<NetworkInterfaceInfo> physicalAddrs)
	{
		UdpClient result;
		if (!string.IsNullOrWhiteSpace(_config.LocalBindAddressForDiscovery))
		{
			if (IPAddress.TryParse(_config.LocalBindAddressForDiscovery, out IPAddress address))
			{
				try
				{
					result = new UdpClient(new IPEndPoint(address, 0));
					SimpleLogger.Info($"UDP发现客户端绑定到指定地址: {address}");
					return result;
				}
				catch (SocketException ex)
				{
					SimpleLogger.Warn($"绑定到 {address} 失败: {ex.Message}，回退到默认");
				}
			}
			else
			{
				string localIPAddress = NetworkHelper.GetLocalIPAddress(_config.LocalBindAddressForDiscovery);
				if (localIPAddress != "127.0.0.1" && IPAddress.TryParse(localIPAddress, out IPAddress address2))
				{
					try
					{
						result = new UdpClient(new IPEndPoint(address2, 0));
						SimpleLogger.Info($"UDP发现客户端绑定到解析地址: {address2} (来源: {_config.LocalBindAddressForDiscovery})");
						return result;
					}
					catch (SocketException ex2)
					{
						SimpleLogger.Warn($"绑定到 {address2} 失败: {ex2.Message}，回退到默认");
					}
				}
			}
		}
		try
		{
			if (physicalAddrs.Count > 0)
			{
				NetworkInterfaceInfo? networkInterfaceInfo = physicalAddrs.FirstOrDefault((NetworkInterfaceInfo a) => a.MatchesTeacherSubnet);
				NetworkInterfaceInfo networkInterfaceInfo2 = ((networkInterfaceInfo == null) ? physicalAddrs.FirstOrDefault((NetworkInterfaceInfo a) => a.HasGateway) : null);
				IPAddress iPAddress = networkInterfaceInfo?.Address ?? networkInterfaceInfo2?.Address ?? physicalAddrs[0].Address;
				string value = ((networkInterfaceInfo != null) ? " (母盘教师网段匹配)" : ((networkInterfaceInfo2 != null) ? " (默认路由匹配)" : " (首选物理网卡)"));
				result = new UdpClient(new IPEndPoint(iPAddress, 0));
				string text = $"UDP发现客户端自动绑定到物理网卡: {iPAddress}{value}";
				if (_lastBoundInfo != text)
				{
					_lastBoundInfo = text;
					SimpleLogger.Info(text);
				}
				else
				{
					SimpleLogger.Debug(text);
				}
				return result;
			}
		}
		catch (Exception ex3)
		{
			SimpleLogger.Warn("自动绑定物理网卡失败: " + ex3.Message + "，回退到不绑定");
		}
		result = new UdpClient();
		try
		{
			result.EnableBroadcast = true;
		}
		catch
		{
		}
		return result;
	}

	private static bool IsInSameSubnetAsNics(string ipStr, List<NetworkInterfaceInfo> localNics)
	{
		if (!IPAddress.TryParse(ipStr, out IPAddress address))
		{
			return false;
		}
		byte[] addressBytes = address.GetAddressBytes();
		if (addressBytes.Length != 4)
		{
			return false;
		}
		foreach (NetworkInterfaceInfo localNic in localNics)
		{
			if (localNic.Netmask != null && NetworkHelper.IsInSameSubnet(localNic.Address, address, localNic.Netmask))
			{
				return true;
			}
			byte[] addressBytes2 = localNic.Address.GetAddressBytes();
			if (addressBytes2.Length == 4 && addressBytes2[0] == addressBytes[0] && addressBytes2[1] == addressBytes[1] && addressBytes2[2] == addressBytes[2])
			{
				return true;
			}
		}
		return false;
	}

	private async Task DiscoveryLoop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				List<NetworkInterfaceInfo> localNics = NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true);
				_udpClient?.Close();
				_udpClient = CreateBoundUdpClient(localNics);
				_udpClient.Client.ReceiveTimeout = 3000;
				try
				{
					_udpClient.EnableBroadcast = true;
				}
				catch
				{
				}
				try
				{
					_udpClient.Client.IOControl((IOControlCode)(-1744830452L), new byte[4], null);
				}
				catch
				{
				}
				DiscoveryRequest message = new DiscoveryRequest
				{
					ClientId = _config.StudentId,
					ClassroomId = "",
					StudentPort = 0
				};
				byte[] data = MessageSerializer.SerializeToBytes(message);
				IPEndPoint endPoint = new IPEndPoint(MulticastAddress, _config.BroadcastPort);
				await _udpClient.SendAsync(data, data.Length, endPoint);
				try
				{
					IPEndPoint endPoint2 = new IPEndPoint(LegacyMulticastAddress, _config.BroadcastPort);
					await _udpClient.SendAsync(data, data.Length, endPoint2);
				}
				catch
				{
				}
				try
				{
					foreach (NetworkInterfaceInfo item in localNics)
					{
						IPAddress broadcastAddress = item.BroadcastAddress;
						if (broadcastAddress != null && !broadcastAddress.Equals(IPAddress.Broadcast))
						{
							try
							{
								IPEndPoint endPoint3 = new IPEndPoint(broadcastAddress, _config.BroadcastPort);
								await _udpClient.SendAsync(data, data.Length, endPoint3);
							}
							catch
							{
							}
						}
					}
				}
				catch
				{
				}
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				if (!string.IsNullOrWhiteSpace(_config.LastConnectedTeacherAddress))
				{
					string text = _config.LastConnectedTeacherAddress.Trim();
					if (localNics.Count == 0 || IsInSameSubnetAsNics(text, localNics))
					{
						hashSet.Add(text);
					}
				}
				foreach (string candidateTeacherIp in ClusterConfigHelper.GetCandidateTeacherIps())
				{
					hashSet.Add(candidateTeacherIp);
				}
				foreach (string item2 in hashSet)
				{
					if (IPAddress.TryParse(item2, out IPAddress address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.Broadcast))
					{
						try
						{
							IPEndPoint endPoint4 = new IPEndPoint(address, _config.BroadcastPort);
							await _udpClient.SendAsync(data, data.Length, endPoint4);
						}
						catch
						{
						}
					}
				}
				if (++_discoveryLogCounter % 10 == 1)
				{
					SimpleLogger.Debug($"已发送UDP发现(组播+子网定向广播+单播候选) 端口:{_config.BroadcastPort} (第{_discoveryLogCounter}次)");
				}
				using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				timeoutCts.CancelAfter(1500);
				List<DiscoveryResponse> discoveredList = new List<DiscoveryResponse>();
				try
				{
					while (!timeoutCts.IsCancellationRequested)
					{
						UdpReceiveResult udpReceiveResult;
						try
						{
							udpReceiveResult = await _udpClient.ReceiveAsync(timeoutCts.Token);
						}
						catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
						{
							SimpleLogger.Debug("UDP发现忽略单播 ICMP 不可达 (10054): " + ex.Message);
							continue;
						}
						BaseMessage baseMessage = MessageSerializer.Deserialize(Encoding.UTF8.GetString(udpReceiveResult.Buffer));
						DiscoveryResponse response = baseMessage as DiscoveryResponse;
						if (response != null && !discoveredList.Any((DiscoveryResponse r) => r.TeacherAddress == response.TeacherAddress && r.TeacherPort == response.TeacherPort))
						{
							discoveredList.Add(response);
							SimpleLogger.Debug($"收到教师端响应: {response.TeacherAddress}:{response.TeacherPort} ({response.TeacherName}) [频道: {response.ClassroomId}, 网段: {response.TeacherSubnet ?? "N/A"}, 来源: {response.AddressSource}]");
						}
					}
				}
				catch (OperationCanceledException)
				{
				}
				if (discoveredList.Count > 0)
				{
					this.OnTeachersDiscovered?.Invoke(discoveredList);
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex4)
			{
				SimpleLogger.Error("UDP发现异常", ex4);
			}
			try
			{
				await Task.Delay(_config.DiscoveryIntervalMs, ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
		}
	}

	public void Dispose()
	{
		_cts?.Cancel();
		_udpClient?.Close();
		_udpClient?.Dispose();
		_cts?.Dispose();
	}
}
