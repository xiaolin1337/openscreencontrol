using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Shared.Utilities;

namespace Shared.Network;

public class IgmpKeepAliveService : IDisposable
{
	private readonly HashSet<string> _multicastAddresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly object _lock = new object();

	private Timer? _keepAliveTimer;

	private readonly List<Socket> _activeSockets = new List<Socket>();

	private bool _isRunning;

	private int _intervalSeconds;

	public IgmpKeepAliveService(params string[] multicastAddresses)
	{
		if (multicastAddresses == null)
		{
			return;
		}
		foreach (string text in multicastAddresses)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				_multicastAddresses.Add(text.Trim());
			}
		}
	}

	public void AddMulticastAddress(string address)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			return;
		}
		lock (_lock)
		{
			if (_multicastAddresses.Add(address.Trim()) && _isRunning)
			{
				Task.Run((Action)SendKeepAliveReports);
			}
		}
	}

	public void Start(int intervalSeconds = 30)
	{
		lock (_lock)
		{
			if (!_isRunning)
			{
				_isRunning = true;
				_intervalSeconds = Math.Max(10, intervalSeconds);
				SendKeepAliveReports();
				_keepAliveTimer = new Timer(delegate
				{
					SendKeepAliveReports();
				}, null, TimeSpan.FromSeconds(_intervalSeconds), TimeSpan.FromSeconds(_intervalSeconds));
				SimpleLogger.Info($"[IGMP保活] 保活机制已启动，周期: {_intervalSeconds}s，组播组: {string.Join(", ", _multicastAddresses)}");
			}
		}
	}

	public void Stop()
	{
		lock (_lock)
		{
			_isRunning = false;
			_keepAliveTimer?.Dispose();
			_keepAliveTimer = null;
			CleanupSockets();
			SimpleLogger.Info("[IGMP保活] 服务已停止");
		}
	}

	private void SendKeepAliveReports()
	{
		lock (_lock)
		{
			if (!_isRunning)
			{
				return;
			}
			List<string> list;
			lock (_lock)
			{
				list = new List<string>(_multicastAddresses);
			}
			if (list.Count == 0)
			{
				return;
			}
			try
			{
				CleanupSockets();
				foreach (NetworkInterfaceInfo localIPv4Address in NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true))
				{
					if (localIPv4Address.Address.Equals(IPAddress.Any) || localIPv4Address.Address.Equals(IPAddress.Loopback))
					{
						continue;
					}
					try
					{
						Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
						socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, optionValue: true);
						socket.Bind(new IPEndPoint(localIPv4Address.Address, 0));
						foreach (string item in list)
						{
							if (IPAddress.TryParse(item, out IPAddress address))
							{
								try
								{
									MulticastOption optionValue = new MulticastOption(address, localIPv4Address.Address);
									socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, optionValue);
								}
								catch
								{
								}
							}
						}
						_activeSockets.Add(socket);
					}
					catch
					{
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Debug("[IGMP保活] 报告发送异常: " + ex.Message);
			}
		}
	}

	private void CleanupSockets()
	{
		foreach (Socket activeSocket in _activeSockets)
		{
			try
			{
				activeSocket.Close();
				activeSocket.Dispose();
			}
			catch
			{
			}
		}
		_activeSockets.Clear();
	}

	public void Dispose()
	{
		Stop();
	}
}
