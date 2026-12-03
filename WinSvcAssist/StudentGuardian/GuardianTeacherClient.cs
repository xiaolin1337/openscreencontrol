using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Shared.Enums;
using Shared.Models;
using Shared.Network;
using Shared.Utilities;

namespace StudentGuardian;

public sealed class GuardianTeacherClient : IDisposable
{
	private const int DefaultBroadcastPort = 52000;

	private const int DefaultTcpPort = 52001;

	private const int HeartbeatIntervalMs = 3000;

	private readonly ILogger _logger;

	private readonly object _sync = new object();

	private CancellationTokenSource? _cts;

	private Task? _runTask;

	private string? _lastTeacherHost;

	private int _lastTeacherPort = 52001;

	private string? _lastChannel;

	public bool IsConnected { get; private set; }

	public bool IsRunning
	{
		get
		{
			lock (_sync)
			{
				return _cts != null && !_cts.IsCancellationRequested;
			}
		}
	}

	public GuardianTeacherClient(ILogger logger)
	{
		_logger = logger;
	}

	public void UpdateLastKnownTeacher(string host, int port, string? channel = null)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return;
		}
		lock (_sync)
		{
			_lastTeacherHost = host.Trim();
			_lastTeacherPort = ((port > 0) ? port : 52001);
			if (!string.IsNullOrWhiteSpace(channel))
			{
				_lastChannel = channel.Trim();
			}
		}
	}

	public void Start()
	{
		lock (_sync)
		{
			if (_cts == null || _cts.IsCancellationRequested)
			{
				_cts = new CancellationTokenSource();
				CancellationToken token = _cts.Token;
				_logger.LogInformation("[替补连接] 未检测到活跃用户会话，Guardian 开始接管教师端心跳与远程关机");
				_runTask = Task.Run(() => RunLoopAsync(token), token);
			}
		}
	}

	public void Stop()
	{
		CancellationTokenSource cts;
		lock (_sync)
		{
			if (_cts == null)
			{
				return;
			}
			cts = _cts;
			_cts = null;
		}
		try
		{
			IsConnected = false;
			cts.Cancel();
			cts.Dispose();
			_logger.LogInformation("[替补连接] 已停止 Guardian 替补连接，交还控制权给 StudentAgent");
		}
		catch
		{
		}
	}

	private async Task RunLoopAsync(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				(string, int)? tuple = await ResolveTeacherEndpointAsync(ct);
				if (!tuple.HasValue)
				{
					await Task.Delay(5000, ct);
					continue;
				}
				await ConnectAndRunSessionAsync(tuple.Value.Item1, tuple.Value.Item2, ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception exception)
			{
				_logger.LogDebug(exception, "[替补连接] 会话异常，5 秒后重试");
			}
			try
			{
				await Task.Delay(5000, ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
		}
	}

	private async Task<(string host, int port)?> ResolveTeacherEndpointAsync(CancellationToken ct)
	{
		(string, int)? result = await DiscoverTeacherAsync(ct);
		if (result.HasValue)
		{
			UpdateLastKnownTeacher(result.Value.Item1, result.Value.Item2);
			return result;
		}
		lock (_sync)
		{
			if (!string.IsNullOrWhiteSpace(_lastTeacherHost))
			{
				return (_lastTeacherHost, _lastTeacherPort);
			}
		}
		return null;
	}

	private async Task<(string host, int port)?> DiscoverTeacherAsync(CancellationToken ct)
	{
		string studentId = GetStudentId();
		string preferredChannel = GetInstallChannel();
		List<DiscoveryResponse> responses = new List<DiscoveryResponse>();
		using UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
		udp.EnableBroadcast = true;
		DiscoveryRequest message = new DiscoveryRequest
		{
			ClientId = studentId,
			ClassroomId = preferredChannel,
			StudentPort = 0
		};
		byte[] data = MessageSerializer.SerializeToBytes(message);
		await TrySendUdpAsync(udp, data, IPAddress.Parse("224.52.52.1"), 52000);
		await TrySendUdpAsync(udp, data, IPAddress.Parse("239.255.52.1"), 52000);
		try
		{
			foreach (NetworkInterfaceInfo localIPv4Address in NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true))
			{
				if (localIPv4Address.BroadcastAddress != null && !localIPv4Address.BroadcastAddress.Equals(IPAddress.Broadcast))
				{
					await TrySendUdpAsync(udp, data, localIPv4Address.BroadcastAddress, 52000);
				}
			}
		}
		catch
		{
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		lock (_sync)
		{
			if (!string.IsNullOrWhiteSpace(_lastTeacherHost))
			{
				hashSet.Add(_lastTeacherHost);
			}
		}
		try
		{
			foreach (string candidateTeacherIp in ClusterConfigHelper.GetCandidateTeacherIps())
			{
				hashSet.Add(candidateTeacherIp);
			}
		}
		catch
		{
		}
		foreach (string item2 in hashSet)
		{
			if (IPAddress.TryParse(item2, out IPAddress address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.Broadcast))
			{
				await TrySendUdpAsync(udp, data, address, 52000);
			}
		}
		DateTime deadline = DateTime.UtcNow.AddMilliseconds(2500.0);
		while (!ct.IsCancellationRequested && DateTime.UtcNow < deadline)
		{
			TimeSpan timeSpan = deadline - DateTime.UtcNow;
			if (timeSpan <= TimeSpan.Zero)
			{
				break;
			}
			try
			{
				using CancellationTokenSource recvCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				recvCts.CancelAfter(timeSpan);
				UdpReceiveResult udpReceiveResult = await udp.ReceiveAsync(recvCts.Token);
				if (MessageSerializer.Deserialize(Encoding.UTF8.GetString(udpReceiveResult.Buffer)) is DiscoveryResponse discoveryResponse && !string.IsNullOrWhiteSpace(discoveryResponse.TeacherAddress))
				{
					responses.Add(discoveryResponse);
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch
			{
				break;
			}
		}
		if (responses.Count == 0)
		{
			return null;
		}
		List<DiscoveryResponse> list = responses.Where((DiscoveryResponse r) => string.Equals(r.ClassroomId, preferredChannel, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			_logger.LogDebug("[替补连接] 收到 {Count} 个教师端响应，但无一与本机频道 {Channel} 匹配，已忽略", responses.Count, preferredChannel);
			return null;
		}
		string lastHost;
		lock (_sync)
		{
			lastHost = _lastTeacherHost;
		}
		DiscoveryResponse discoveryResponse2 = ((lastHost != null) ? list.FirstOrDefault((DiscoveryResponse r) => string.Equals(r.TeacherAddress, lastHost, StringComparison.OrdinalIgnoreCase)) : null) ?? list.FirstOrDefault((DiscoveryResponse r) => NetworkHelper.IsInSameSubnetAsLocal(r.TeacherAddress)) ?? list[0];
		int item = ((discoveryResponse2.TeacherPort > 0) ? discoveryResponse2.TeacherPort : 52001);
		return (discoveryResponse2.TeacherAddress, item);
	}

	private static async Task TrySendUdpAsync(UdpClient udp, byte[] data, IPAddress ip, int port)
	{
		try
		{
			await udp.SendAsync(data, data.Length, new IPEndPoint(ip, port));
		}
		catch
		{
		}
	}

	private async Task ConnectAndRunSessionAsync(string host, int port, CancellationToken ct)
	{
		TcpClient tcpClient = new TcpClient();
		try
		{
			using (CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
			{
				connectCts.CancelAfter(TimeSpan.FromSeconds(5.0));
				await tcpClient.ConnectAsync(host, port, connectCts.Token);
			}
			NetworkStream stream = tcpClient.GetStream();
			try
			{
				SemaphoreSlim writeLock = new SemaphoreSlim(1, 1);
				try
				{
					IPAddress iPAddress = (tcpClient.Client.LocalEndPoint as IPEndPoint)?.Address;
					if (iPAddress != null && iPAddress.IsIPv4MappedToIPv6)
					{
						iPAddress = iPAddress.MapToIPv4();
					}
					string ipAddress = iPAddress?.ToString() ?? NetworkHelper.GetLocalIPAddress();
					string studentId = GetStudentId();
					string installChannel = GetInstallChannel();
					RegisterMessage message = new RegisterMessage
					{
						ClientId = studentId,
						StudentId = studentId,
						StudentName = "已注销(待机)",
						MachineName = NetworkHelper.GetMachineName(),
						ClassroomId = installChannel,
						IpAddress = ipAddress,
						MacAddress = NetworkHelper.GetMacAddress()
					};
					await TcpMessageHelper.SendMessageAsync(stream, message, ct);
					if (!(await TcpMessageHelper.ReceiveMessageAsync(stream, ct) is RegisterAckMessage { Success: not false }))
					{
						_logger.LogWarning("[替补连接] 教师端注册被拒绝: {Host}:{Port}", host, port);
						return;
					}
					_logger.LogInformation("[替补连接] 已以已注销状态接入教师端: {Host}:{Port} (ClientId: {ClientId})", host, port, studentId);
					IsConnected = true;
					CancellationTokenSource sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
					try
					{
						Task heartbeatTask = Task.Run(async delegate
						{
							while (!sessionCts.Token.IsCancellationRequested && tcpClient.Connected)
							{
								try
								{
									HeartbeatMessage hb = new HeartbeatMessage
									{
										ClientId = studentId,
										Status = ClientStatus.LoggedOff,
										ForegroundWindowTitle = "Windows 登录界面",
										IdleSeconds = 0
									};
									await writeLock.WaitAsync(sessionCts.Token);
									try
									{
										await TcpMessageHelper.SendMessageAsync(stream, hb, sessionCts.Token);
									}
									finally
									{
										writeLock.Release();
									}
								}
								catch (OperationCanceledException)
								{
									break;
								}
								catch (Exception exception)
								{
									_logger.LogDebug(exception, "[替补连接] 发送心跳失败，准备断开重连");
									sessionCts.Cancel();
									break;
								}
								try
								{
									await Task.Delay(3000, sessionCts.Token);
								}
								catch (OperationCanceledException)
								{
									break;
								}
							}
						}, sessionCts.Token);
						try
						{
							_ = 3;
							try
							{
								while (!sessionCts.Token.IsCancellationRequested && tcpClient.Connected)
								{
									BaseMessage baseMessage = await TcpMessageHelper.ReceiveMessageAsync(stream, sessionCts.Token);
									if (baseMessage == null)
									{
										break;
									}
									switch (baseMessage.Type)
									{
									case CommandType.Shutdown:
										if (baseMessage is ShutdownMessage shutdownMessage)
										{
											_logger.LogWarning("[替补连接] 收到教师端远程关机指令，延迟 {Delay} 秒", shutdownMessage.DelaySeconds);
											ExecutePowerAction(isReboot: false, shutdownMessage.DelaySeconds);
										}
										break;
									case CommandType.Reboot:
										if (baseMessage is RebootMessage rebootMessage)
										{
											_logger.LogWarning("[替补连接] 收到教师端远程重启指令，延迟 {Delay} 秒", rebootMessage.DelaySeconds);
											ExecutePowerAction(isReboot: true, rebootMessage.DelaySeconds);
										}
										break;
									}
								}
							}
							catch (OperationCanceledException)
							{
							}
						}
						finally
						{
							IsConnected = false;
							sessionCts.Cancel();
							try
							{
								await heartbeatTask;
							}
							catch
							{
							}
						}
					}
					finally
					{
						if (sessionCts != null)
						{
							((IDisposable)sessionCts).Dispose();
						}
					}
				}
				finally
				{
					if (writeLock != null)
					{
						((IDisposable)writeLock).Dispose();
					}
				}
			}
			finally
			{
				if (stream != null)
				{
					((IDisposable)stream).Dispose();
				}
			}
		}
		finally
		{
			if (tcpClient != null)
			{
				((IDisposable)tcpClient).Dispose();
			}
		}
	}

	private void ExecutePowerAction(bool isReboot, int delaySeconds)
	{
		int delaySec = Math.Max(0, delaySeconds);
		string flag = (isReboot ? "/r" : "/s");
		string actionName = (isReboot ? "重启" : "关机");
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = "shutdown.exe",
				Arguments = $"{flag} /f /t {delaySec} /c \"教师已发送远程{actionName}指令\"",
				UseShellExecute = false,
				CreateNoWindow = true
			});
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "[替补连接] 执行远程{Action}失败", actionName);
		}
		Task.Run(async delegate
		{
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(delaySec + 3));
				_logger.LogWarning("[替补连接] 远程{Action}看门狗触发，执行 0 秒强制{Action}", actionName, actionName);
				Process.Start(new ProcessStartInfo
				{
					FileName = "shutdown.exe",
					Arguments = flag + " /f /t 0",
					UseShellExecute = false,
					CreateNoWindow = true
				});
			}
			catch
			{
			}
		});
	}

	private static string GetStudentId()
	{
		try
		{
			string macAddress = NetworkHelper.GetMacAddress();
			if (!string.IsNullOrEmpty(macAddress) && macAddress.Length >= 6)
			{
				int length = macAddress.Length;
				int num = length - 6;
				string text = macAddress.Substring(num, length - num);
				return "student-" + text;
			}
		}
		catch
		{
		}
		try
		{
			IPAddress iPAddress = Dns.GetHostEntry(Dns.GetHostName()).AddressList.FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
			if (iPAddress != null)
			{
				string[] array = iPAddress.ToString().Split('.');
				return "student-" + array[2] + "-" + array[3];
			}
		}
		catch
		{
		}
		return "student-" + Environment.MachineName;
	}

	private string GetInstallChannel()
	{
		lock (_sync)
		{
			if (!string.IsNullOrWhiteSpace(_lastChannel))
			{
				return _lastChannel;
			}
		}
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
			string text = registryKey?.GetValue("InstallChannel")?.ToString();
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text.Trim();
			}
		}
		catch
		{
		}
		return "01";
	}

	public void Dispose()
	{
		Stop();
	}
}
