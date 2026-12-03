using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shared.Models;
using Shared.Network;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class UdpDiscoveryService : IDisposable
{
	private UdpClient? _udpClient;

	private CancellationTokenSource? _cts;

	private readonly TeacherConfig _config;

	private IgmpKeepAliveService? _igmpKeepAlive;

	private static readonly IPAddress MulticastAddress = IPAddress.Parse("224.52.52.1");

	private static readonly IPAddress LegacyMulticastAddress = IPAddress.Parse("239.255.52.1");

	private const int SIO_UDP_CONNRESET = -1744830452;

	private string _resolvedAdvertiseAddress = string.Empty;

	private string _addressSource = "auto";

	private int _prefixLength;

	private string? _interfaceName;

	private string _cachedTeacherMac = string.Empty;

	private string _cachedSubnetStr = string.Empty;

	private readonly Dictionary<string, long> _recentReplyTicks = new Dictionary<string, long>();

	private long _lastReplyCleanupTick;

	public string ResolvedAdvertiseAddress => _resolvedAdvertiseAddress;

	public event Action<DiscoveryRequest, IPEndPoint>? OnDiscoveryRequest;

	public UdpDiscoveryService(TeacherConfig config)
	{
		_config = config;
	}

	public void Start()
	{
		_cts = new CancellationTokenSource();
		ResolveAdvertiseAddress();
		IPAddress iPAddress = IPAddress.Any;
		if (!string.IsNullOrWhiteSpace(_config.AdvertiseAddress))
		{
			if (IPAddress.TryParse(_resolvedAdvertiseAddress, out IPAddress address) && !IPAddress.IsLoopback(address))
			{
				iPAddress = address;
				SimpleLogger.Info($"UDP 发现服务绑定到指定地址: {iPAddress}");
			}
			else
			{
				SimpleLogger.Warn("无法绑定到 '" + _resolvedAdvertiseAddress + "'，回退到 IPAddress.Any");
			}
		}
		_udpClient = new UdpClient();
		_udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, optionValue: true);
		try
		{
			_udpClient.Client.IOControl((IOControlCode)(-1744830452L), new byte[4], null);
		}
		catch
		{
		}
		try
		{
			_udpClient.Client.Bind(new IPEndPoint(IPAddress.Any, _config.BroadcastPort));
		}
		catch (SocketException ex)
		{
			SimpleLogger.Error($"绑定到端口 {_config.BroadcastPort} 失败: {ex.Message}");
			throw;
		}
		try
		{
			if (iPAddress.Equals(IPAddress.Any))
			{
				_udpClient.JoinMulticastGroup(MulticastAddress);
			}
			else
			{
				_udpClient.JoinMulticastGroup(MulticastAddress, iPAddress);
			}
			SimpleLogger.Info("已加入主组播组 224.52.52.1");
		}
		catch (SocketException ex2)
		{
			SimpleLogger.Warn("加入主组播组失败: " + ex2.Message + "，将依赖定向广播/单播响应");
		}
		try
		{
			if (iPAddress.Equals(IPAddress.Any))
			{
				_udpClient.JoinMulticastGroup(LegacyMulticastAddress);
			}
			else
			{
				_udpClient.JoinMulticastGroup(LegacyMulticastAddress, iPAddress);
			}
		}
		catch
		{
		}
		SimpleLogger.Info($"UDP发现服务启动 | 监听端口: {_config.BroadcastPort} | 组播: {"224.52.52.1"} (兼听 {"239.255.52.1"}) | 公告地址: {_resolvedAdvertiseAddress} ({_addressSource})");
		_igmpKeepAlive = new IgmpKeepAliveService("224.52.52.1", "239.255.52.1", "225.42.42.1");
		_igmpKeepAlive.Start();
		Task.Run(() => ListenLoop(_cts.Token));
	}

	private void ResolveAdvertiseAddress()
	{
		if (!string.IsNullOrWhiteSpace(_config.AdvertiseAddress))
		{
			_resolvedAdvertiseAddress = NetworkHelper.GetLocalIPAddress(_config.AdvertiseAddress);
			_addressSource = "manual";
			SimpleLogger.Info($"使用手动配置的广播地址: {_resolvedAdvertiseAddress} (配置值: {_config.AdvertiseAddress})");
		}
		else if (!string.IsNullOrWhiteSpace(_config.AdvertiseInterfaceId))
		{
			_resolvedAdvertiseAddress = NetworkHelper.GetLocalIPAddress(_config.AdvertiseInterfaceId);
			_addressSource = "manual";
			SimpleLogger.Info($"使用手动配置的接口: {_resolvedAdvertiseAddress} (接口ID: {_config.AdvertiseInterfaceId})");
		}
		else
		{
			_resolvedAdvertiseAddress = NetworkHelper.GetLocalIPAddress();
			_addressSource = "auto";
			SimpleLogger.Info("使用自动探测的广播地址: " + _resolvedAdvertiseAddress);
		}
		if (IPAddress.TryParse(_resolvedAdvertiseAddress, out IPAddress ip))
		{
			_prefixLength = NetworkHelper.GetAddressPrefix(ip)?.PrefixLength ?? 24;
			_interfaceName = NetworkHelper.GetLocalIPv4Addresses().FirstOrDefault((NetworkInterfaceInfo a) => a.Address.Equals(ip))?.InterfaceName;
		}
		_cachedTeacherMac = NetworkHelper.GetPrimaryPhysicalMac();
		_cachedSubnetStr = $"{GetNetworkAddress(_resolvedAdvertiseAddress, _prefixLength)}/{_prefixLength}";
	}

	private async Task ListenLoop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				UdpReceiveResult udpReceiveResult = await _udpClient.ReceiveAsync(ct);
				if (!(MessageSerializer.Deserialize(Encoding.UTF8.GetString(udpReceiveResult.Buffer)) is DiscoveryRequest discoveryRequest))
				{
					continue;
				}
				if (!string.IsNullOrEmpty(discoveryRequest.ClassroomId) && discoveryRequest.ClassroomId != _config.ChannelId)
				{
					SimpleLogger.Debug($"忽略来自 {udpReceiveResult.RemoteEndPoint} 的发现请求，频道不匹配 (请求:{discoveryRequest.ClassroomId}, 本机:{_config.ChannelId})");
					continue;
				}
				long nowTick = Environment.TickCount64;
				string key = udpReceiveResult.RemoteEndPoint.ToString();
				if (_recentReplyTicks.TryGetValue(key, out var value) && nowTick - value < 500)
				{
					continue;
				}
				_recentReplyTicks[key] = nowTick;
				if (nowTick - _lastReplyCleanupTick > 10000)
				{
					_lastReplyCleanupTick = nowTick;
					foreach (string item in (from kv in _recentReplyTicks
						where nowTick - kv.Value > 5000
						select kv.Key).ToList())
					{
						_recentReplyTicks.Remove(item);
					}
				}
				SimpleLogger.Debug($"收到发现请求: {udpReceiveResult.RemoteEndPoint} (频道: {discoveryRequest.ClassroomId})");
				this.OnDiscoveryRequest?.Invoke(discoveryRequest, udpReceiveResult.RemoteEndPoint);
				byte[] array = MessageSerializer.SerializeToBytes(new DiscoveryResponse
				{
					TeacherAddress = _resolvedAdvertiseAddress,
					TeacherPort = _config.TcpPort,
					TeacherName = _config.TeacherName,
					ClassroomToken = _config.ClassroomToken,
					ClassroomId = _config.ChannelId,
					TeacherSubnet = _cachedSubnetStr,
					PrefixLength = _prefixLength,
					AddressSource = _addressSource,
					AdvertiseInterfaceName = _interfaceName,
					ServerHost = _config.LicenseApiUrl,
					TeacherMac = _cachedTeacherMac,
					ClientId = "teacher-server"
				});
				await _udpClient.SendAsync(array, array.Length, udpReceiveResult.RemoteEndPoint);
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (SocketException ex2) when (ex2.SocketErrorCode == SocketError.ConnectionReset)
			{
			}
			catch (Exception ex3)
			{
				SimpleLogger.Error("UDP发现服务异常", ex3);
			}
		}
	}

	private static string GetNetworkAddress(string ipStr, int prefixLength)
	{
		try
		{
			if (!IPAddress.TryParse(ipStr, out IPAddress address))
			{
				return ipStr;
			}
			byte[] addressBytes = address.GetAddressBytes();
			byte[] array = new byte[4];
			for (int i = 0; i < 32; i++)
			{
				if (i < prefixLength)
				{
					array[i / 8] |= (byte)(1 << 7 - i % 8);
				}
			}
			byte[] array2 = new byte[4];
			for (int j = 0; j < 4; j++)
			{
				array2[j] = (byte)(addressBytes[j] & array[j]);
			}
			return new IPAddress(array2).ToString();
		}
		catch
		{
			return ipStr;
		}
	}

	public void Dispose()
	{
		_cts?.Cancel();
		_igmpKeepAlive?.Dispose();
		_igmpKeepAlive = null;
		try
		{
			_udpClient?.DropMulticastGroup(MulticastAddress);
		}
		catch
		{
		}
		try
		{
			_udpClient?.DropMulticastGroup(LegacyMulticastAddress);
		}
		catch
		{
		}
		_udpClient?.Close();
		_udpClient?.Dispose();
		_cts?.Dispose();
		SimpleLogger.Info("UDP发现服务已停止");
	}
}
