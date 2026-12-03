using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Shared.Enums;
using Shared.Models;
using Shared.Network;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class TcpTeacherServer : IDisposable
{
	private TcpListener? _listener;

	private CancellationTokenSource? _cts;

	private readonly TeacherConfig _config;

	private readonly ConcurrentDictionary<string, DeviceInfo> _connectedDevices = new ConcurrentDictionary<string, DeviceInfo>();

	public volatile bool IsBroadcasting;

	public int MaxStudents { get; set; }

	public bool IsDebugMode { get; set; }

	public event Action<DeviceInfo>? OnDeviceConnected;

	public event Action<string>? OnDeviceDisconnected;

	public event Action<string, BaseMessage>? OnMessageReceived;

	public event Action<string, ExitRequestMessage>? OnExitRequest;

	public event Action<string, HeartbeatMessage>? OnHeartbeatReceived;

	public TcpTeacherServer(TeacherConfig config)
	{
		_config = config;
	}

	public void Start()
	{
		_cts = new CancellationTokenSource();
		IPAddress iPAddress = IPAddress.Any;
		if (_config.BindTcpToAdvertiseAddress && !string.IsNullOrWhiteSpace(_config.AdvertiseAddress))
		{
			if (IPAddress.TryParse(NetworkHelper.GetLocalIPAddress(_config.AdvertiseAddress), out IPAddress address) && !IPAddress.IsLoopback(address))
			{
				iPAddress = address;
				SimpleLogger.Info($"TCP 服务绑定到指定地址: {iPAddress}");
			}
			else
			{
				SimpleLogger.Warn("无法将 TCP 绑定到 '" + _config.AdvertiseAddress + "'，回退到 IPAddress.Any");
			}
		}
		_listener = new TcpListener(iPAddress, _config.TcpPort);
		_listener.Start();
		SimpleLogger.Info($"TCP服务器启动 | 监听: {iPAddress}:{_config.TcpPort}");
		Task.Run(() => AcceptLoop(_cts.Token));
	}

	private async Task AcceptLoop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				TcpClient tcpClient = await _listener.AcceptTcpClientAsync(ct);
				IPEndPoint value = tcpClient.Client.RemoteEndPoint as IPEndPoint;
				SimpleLogger.Info($"新TCP连接: {value}");
				Task.Run(() => HandleClientAsync(tcpClient, ct), ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("TCP接受连接异常", ex2);
			}
		}
	}

	private async Task HandleClientAsync(TcpClient tcpClient, CancellationToken ct)
	{
		string clientId = string.Empty;
		try
		{
			NetworkStream stream = tcpClient.GetStream();
			using CancellationTokenSource firstMsgCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			firstMsgCts.CancelAfter(TimeSpan.FromSeconds(30.0));
			if (!(await TcpMessageHelper.ReceiveMessageAsync(stream, firstMsgCts.Token) is RegisterMessage regMsg))
			{
				SimpleLogger.Warn("首条消息不是注册消息，断开连接");
				tcpClient.Close();
				return;
			}
			clientId = regMsg.ClientId;
			if (regMsg.ClassroomId != _config.ChannelId)
			{
				SimpleLogger.Warn($"拒绝学生接入，频道不匹配 (学生: {regMsg.ClassroomId}, 本机: {_config.ChannelId}) - {regMsg.StudentName} ({regMsg.MachineName})");
				RegisterAckMessage message = new RegisterAckMessage
				{
					Success = false,
					Reason = "教室频道不匹配 (当前教师频道: " + _config.ChannelId + ")",
					ClientId = "teacher-server"
				};
				await TcpMessageHelper.SendMessageAsync(stream, message, ct);
				tcpClient.Close();
				return;
			}
			if (MaxStudents > 0 && _connectedDevices.Count >= MaxStudents)
			{
				SimpleLogger.Warn($"学生连接数已达上限 ({MaxStudents})，拒绝: {regMsg.StudentName} ({regMsg.MachineName})");
				RegisterAckMessage message2 = new RegisterAckMessage
				{
					Success = false,
					Reason = $"教师端连接数已达上限({MaxStudents}台)，无法接入",
					ClientId = "teacher-server"
				};
				await TcpMessageHelper.SendMessageAsync(stream, message2, ct);
				tcpClient.Close();
				return;
			}
			string sessionToken = Guid.NewGuid().ToString("N");
			DeviceInfo device = new DeviceInfo
			{
				ClientId = clientId,
				StudentId = regMsg.StudentId,
				StudentName = regMsg.StudentName,
				MachineName = regMsg.MachineName,
				IpAddress = regMsg.IpAddress,
				MacAddress = regMsg.MacAddress,
				ProtocolVersion = regMsg.ProtocolVersion,
				Status = ClientStatus.Online,
				SessionToken = sessionToken,
				TcpStream = stream,
				TcpClient = tcpClient,
				LastHeartbeat = DateTime.Now
			};
			_connectedDevices[clientId] = device;
			RegisterAckMessage message3 = new RegisterAckMessage
			{
				Success = true,
				SessionToken = sessionToken,
				ClientId = "teacher-server"
			};
			await TcpMessageHelper.SendMessageAsync(stream, message3, ct);
			SimpleLogger.Info($"学生端注册成功: {regMsg.StudentName} ({regMsg.MachineName}) [{clientId}]");
			this.OnDeviceConnected?.Invoke(device);
			while (!ct.IsCancellationRequested && tcpClient.Connected)
			{
				BaseMessage baseMessage = await TcpMessageHelper.ReceiveMessageAsync(stream, ct);
				if (baseMessage == null)
				{
					SimpleLogger.Info("客户端断开: " + clientId);
					break;
				}
				await ProcessClientMessage(clientId, baseMessage, stream, ct);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			if (TcpMessageHelper.IsNormalDisconnectionException(ex2))
			{
				SimpleLogger.Info($"客户端断开: {clientId} ({ex2.Message})");
			}
			else
			{
				SimpleLogger.Error("处理客户端 " + clientId + " 异常", ex2);
			}
		}
		finally
		{
			if (!string.IsNullOrEmpty(clientId) && _connectedDevices.TryGetValue(clientId, out DeviceInfo value) && value.TcpClient == tcpClient && _connectedDevices.TryRemove(clientId, out DeviceInfo _))
			{
				this.OnDeviceDisconnected?.Invoke(clientId);
			}
			tcpClient.Close();
		}
	}

	private async Task ProcessClientMessage(string clientId, BaseMessage message, NetworkStream stream, CancellationToken ct)
	{
		switch (message.Type)
		{
		case CommandType.Heartbeat:
		{
			if (!(message is HeartbeatMessage heartbeatMessage))
			{
				break;
			}
			if (_connectedDevices.TryGetValue(clientId, out DeviceInfo value))
			{
				value.LastHeartbeat = DateTime.Now;
				value.ForegroundWindow = heartbeatMessage.ForegroundWindowTitle;
				value.IdleSeconds = heartbeatMessage.IdleSeconds;
				if (heartbeatMessage.Status == ClientStatus.LoggedOff || (value.Status != ClientStatus.Locked && value.Status != ClientStatus.BlackScreen && value.Status != ClientStatus.Silenced))
				{
					value.Status = heartbeatMessage.Status;
				}
			}
			this.OnHeartbeatReceived?.Invoke(clientId, heartbeatMessage);
			await SendToClientAsync(clientId, new HeartbeatAckMessage
			{
				ClientId = "teacher-server",
				EnableClickFrequencyDetection = _config.EnableClickFrequencyDetection,
				PeakClicksPerSecondThreshold = _config.PeakClicksPerSecondThreshold,
				ClickFrequency5SecThreshold = _config.ClickFrequency5SecThreshold,
				IsDebugMode = IsDebugMode,
				IsBroadcasting = IsBroadcasting
			}, ct);
			break;
		}
		case CommandType.ExitRequest:
			if (message is ExitRequestMessage exitRequestMessage)
			{
				SimpleLogger.Info("收到退出申请: " + clientId + ", 理由: " + exitRequestMessage.Reason);
				if (_connectedDevices.TryGetValue(clientId, out DeviceInfo value2))
				{
					value2.Status = ClientStatus.ExitRequested;
				}
				this.OnExitRequest?.Invoke(clientId, exitRequestMessage);
			}
			break;
		default:
			this.OnMessageReceived?.Invoke(clientId, message);
			break;
		}
	}

	public async Task SendToClientAsync(string clientId, BaseMessage message, CancellationToken ct = default(CancellationToken))
	{
		if (!_connectedDevices.TryGetValue(clientId, out DeviceInfo device) || device.TcpStream == null)
		{
			SimpleLogger.Debug("客户端 " + clientId + " 不在线，无法发送消息");
			return;
		}
		bool lockTaken = false;
		try
		{
			await device.WriteLock.WaitAsync(ct);
			lockTaken = true;
			await TcpMessageHelper.SendMessageAsync(device.TcpStream, message, ct);
			SimpleLogger.Debug($"已向 {clientId} 发送 {message.Type}");
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			if (TcpMessageHelper.IsNormalDisconnectionException(ex2))
			{
				SimpleLogger.Warn("向 " + clientId + " 发送消息失败，连接已断开: " + ex2.Message);
			}
			else
			{
				SimpleLogger.Error("向 " + clientId + " 发送消息失败，主动关闭连接", ex2);
			}
			try
			{
				device.TcpClient?.Close();
			}
			catch
			{
			}
		}
		finally
		{
			if (lockTaken)
			{
				device.WriteLock.Release();
			}
		}
	}

	public async Task BroadcastAsync(BaseMessage message, CancellationToken ct = default(CancellationToken))
	{
		await Task.WhenAll(from d in _connectedDevices.Values
			where d.TcpStream != null
			select SendToClientAsync(d.ClientId, message, ct));
	}

	public async Task SendToTargetsAsync(List<string> targetIds, BaseMessage message, CancellationToken ct = default(CancellationToken))
	{
		if (targetIds == null || targetIds.Count == 0)
		{
			await BroadcastAsync(message, ct);
			return;
		}
		await Task.WhenAll(targetIds.Select((string id) => SendToClientAsync(id, message, ct)));
	}

	public async Task SendBroadcastFrameBinaryAsync(List<string> targetIds, string codecType, bool isKeyFrame, bool isCompressed, int frameIndex, int screenWidth, int screenHeight, byte[] frameData, int frameOffset, int frameLength, CancellationToken ct = default(CancellationToken))
	{
		await Task.WhenAll(((IEnumerable<DeviceInfo>)((targetIds == null || targetIds.Count == 0) ? _connectedDevices.Values.Where((DeviceInfo d) => d.TcpStream != null).ToList() : (from id in targetIds
			select (!_connectedDevices.TryGetValue(id, out DeviceInfo value)) ? null : value into d
			where d?.TcpStream != null
			select (d)).ToList())).Select((Func<DeviceInfo, Task>)async delegate(DeviceInfo device)
		{
			bool lockTaken = false;
			using CancellationTokenSource perClientCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			perClientCts.CancelAfter(1500);
			try
			{
				await device.WriteLock.WaitAsync(perClientCts.Token);
				lockTaken = true;
				await TcpMessageHelper.SendBinaryFrameAsync(device.TcpStream, codecType, isKeyFrame, isCompressed, frameIndex, screenWidth, screenHeight, frameData, frameOffset, frameLength, perClientCts.Token);
			}
			catch (OperationCanceledException)
			{
				if (!ct.IsCancellationRequested)
				{
					SimpleLogger.Warn("向 " + device.ClientId + " 发送单播帧超时(>1.5s)，自动跳过当前帧");
				}
			}
			catch (Exception ex2)
			{
				if (TcpMessageHelper.IsNormalDisconnectionException(ex2))
				{
					SimpleLogger.Warn("向 " + device.ClientId + " 发送二进制帧失败，连接已断开: " + ex2.Message);
				}
				else
				{
					SimpleLogger.Error("向 " + device.ClientId + " 发送二进制帧失败", ex2);
				}
				try
				{
					device.TcpClient?.Close();
				}
				catch
				{
				}
			}
			finally
			{
				if (lockTaken)
				{
					device.WriteLock.Release();
				}
			}
		}));
	}

	public async Task SendBinaryFileChunkToTargetsAsync(List<string> targetIds, string transferId, string fileName, long fileSize, int chunkIndex, int totalChunks, byte[] fileData, int fileOffset, int fileLength, CancellationToken ct = default(CancellationToken))
	{
		await Task.WhenAll(((IEnumerable<DeviceInfo>)((targetIds == null || targetIds.Count == 0) ? _connectedDevices.Values.Where((DeviceInfo d) => d.TcpStream != null).ToList() : (from id in targetIds
			select (!_connectedDevices.TryGetValue(id, out DeviceInfo value)) ? null : value into d
			where d?.TcpStream != null
			select (d)).ToList())).Select((Func<DeviceInfo, Task>)async delegate(DeviceInfo device)
		{
			bool lockTaken = false;
			using CancellationTokenSource perClientCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			perClientCts.CancelAfter(30000);
			try
			{
				await device.WriteLock.WaitAsync(perClientCts.Token);
				lockTaken = true;
				await TcpMessageHelper.SendBinaryFileChunkAsync(device.TcpStream, transferId, fileName, fileSize, chunkIndex, totalChunks, fileData, fileOffset, fileLength, perClientCts.Token);
			}
			catch (Exception ex)
			{
				if (TcpMessageHelper.IsNormalDisconnectionException(ex))
				{
					SimpleLogger.Warn("向 " + device.ClientId + " 发送文件块失败，连接已断开: " + ex.Message);
				}
				else
				{
					SimpleLogger.Error("向 " + device.ClientId + " 发送文件块异常", ex);
				}
			}
			finally
			{
				if (lockTaken)
				{
					device.WriteLock.Release();
				}
			}
		}));
	}

	public DeviceInfo? GetDevice(string clientId)
	{
		_connectedDevices.TryGetValue(clientId, out DeviceInfo value);
		return value;
	}

	public void ReplaceDevice(string clientId, DeviceInfo device)
	{
		_connectedDevices[clientId] = device;
	}

	public IEnumerable<DeviceInfo> GetAllDevices()
	{
		return _connectedDevices.Values;
	}

	public List<string> GetClientIpAddresses(List<string>? targetClientIds = null)
	{
		if (targetClientIds == null || targetClientIds.Count == 0)
		{
			return (from d in _connectedDevices.Values
				select d.IpAddress into ip
				where !string.IsNullOrWhiteSpace(ip)
				select ip).Distinct().ToList();
		}
		return (from kvp in _connectedDevices
			where targetClientIds.Contains(kvp.Key)
			select kvp.Value.IpAddress into ip
			where !string.IsNullOrWhiteSpace(ip)
			select ip).Distinct().ToList();
	}

	public string? GetClientIpAddress(string clientId)
	{
		if (!_connectedDevices.TryGetValue(clientId, out DeviceInfo value))
		{
			return null;
		}
		return value.IpAddress;
	}

	public void Dispose()
	{
		_cts?.Cancel();
		foreach (DeviceInfo value in _connectedDevices.Values)
		{
			value.TcpClient?.Close();
		}
		_connectedDevices.Clear();
		_listener?.Stop();
		_cts?.Dispose();
		SimpleLogger.Info("TCP服务器已停止");
	}
}
