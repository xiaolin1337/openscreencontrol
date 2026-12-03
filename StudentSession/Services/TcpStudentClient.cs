using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Shared.Enums;
using Shared.Models;
using Shared.Network;
using Shared.Utilities;
using StudentAgent.Models;

namespace StudentAgent.Services;

public class TcpStudentClient : IDisposable
{
	private TcpClient? _tcpClient;

	private NetworkStream? _stream;

	private CancellationTokenSource? _cts;

	private readonly StudentConfig _config;

	private string _sessionToken = string.Empty;

	private readonly Queue<BaseMessage> _pendingMessages = new Queue<BaseMessage>();

	private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);

	private readonly SemaphoreSlim _connectLock = new SemaphoreSlim(1, 1);

	private readonly object _stateLock = new object();

	private CancellationTokenSource? _reconnectDelayCts;

	private const int MaxPendingMessages = 50;

	private string? _lastHost;

	private int _lastPort;

	private int _reconnectAttempts;

	private bool _autoReconnect = true;

	private volatile bool _isReconnecting;

	public int MaxReconnectBeforeRediscovery { get; set; } = 5;

	public bool IsConnected
	{
		get
		{
			lock (_stateLock)
			{
				TcpClient? tcpClient = _tcpClient;
				return tcpClient != null && tcpClient.Connected && _stream != null;
			}
		}
	}

	public bool IsReconnecting => _isReconnecting;

	public string? LastHost => _lastHost;

	public int LastPort => _lastPort;

	public string SessionToken => _sessionToken;

	public string? LocalConnectedAddress
	{
		get
		{
			try
			{
				lock (_stateLock)
				{
					IPAddress iPAddress = (_tcpClient?.Client?.LocalEndPoint as IPEndPoint)?.Address;
					if (iPAddress != null && iPAddress.IsIPv4MappedToIPv6)
					{
						iPAddress = iPAddress.MapToIPv4();
					}
					return iPAddress?.ToString();
				}
			}
			catch
			{
				return null;
			}
		}
	}

	public event Action? OnConnected;

	public event Action? OnDisconnected;

	public event Action<BaseMessage>? OnMessageReceived;

	public event Action? OnReconnectExhausted;

	public event Action<int, int>? OnReconnectProgress;

	public TcpStudentClient(StudentConfig config)
	{
		_config = config;
	}

	public void CancelReconnect()
	{
		try
		{
			_reconnectDelayCts?.Cancel();
		}
		catch
		{
		}
	}

	public async Task ConnectAsync(string host, int port)
	{
		if (string.IsNullOrEmpty(host) || port <= 0)
		{
			throw new ArgumentException("主机地址或端口无效");
		}
		CancelReconnect();
		await _connectLock.WaitAsync();
		try
		{
			if (IsConnected && string.Equals(_lastHost, host, StringComparison.OrdinalIgnoreCase) && _lastPort == port)
			{
				SimpleLogger.Debug($"[TcpStudentClient] 已经与教师端 {host}:{port} 保持有效连接，跳过重复连接请求");
				return;
			}
			_lastHost = host;
			_lastPort = port;
			InternalDisconnectLocked();
			CancellationTokenSource newCts = new CancellationTokenSource();
			_cts = newCts;
			TcpClient newClient = new TcpClient();
			using (CancellationTokenSource connectTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(newCts.Token))
			{
				connectTimeoutCts.CancelAfter(TimeSpan.FromSeconds(4.0));
				await newClient.ConnectAsync(host, port, connectTimeoutCts.Token);
			}
			newClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, optionValue: true);
			byte[] array = new byte[12];
			BitConverter.GetBytes(1u).CopyTo(array, 0);
			BitConverter.GetBytes(10000u).CopyTo(array, 4);
			BitConverter.GetBytes(2000u).CopyTo(array, 8);
			newClient.Client.IOControl(IOControlCode.KeepAliveValues, array, null);
			NetworkStream newStream = newClient.GetStream();
			lock (_stateLock)
			{
				_tcpClient = newClient;
				_stream = newStream;
			}
			SimpleLogger.Info($"已连接到教师端: {host}:{port}");
			IPAddress iPAddress = (newClient.Client.LocalEndPoint as IPEndPoint)?.Address;
			if (iPAddress != null && iPAddress.IsIPv4MappedToIPv6)
			{
				iPAddress = iPAddress.MapToIPv4();
			}
			string ipAddress = iPAddress?.ToString() ?? NetworkHelper.GetLocalIPAddress();
			bool flag = string.IsNullOrEmpty(_config.StudentId) || _config.StudentId.StartsWith("student-");
			RegisterMessage message = new RegisterMessage
			{
				ClientId = _config.StudentId,
				StudentId = _config.StudentId,
				StudentName = (flag ? "未设置" : _config.StudentName),
				MachineName = NetworkHelper.GetMachineName(),
				ClassroomId = _config.ClassroomId,
				IpAddress = ipAddress,
				MacAddress = NetworkHelper.GetMacAddress(),
				ProtocolVersion = 2
			};
			await TcpMessageHelper.SendMessageAsync(newStream, message, newCts.Token);
			if (await TcpMessageHelper.ReceiveMessageAsync(newStream, newCts.Token) is RegisterAckMessage { Success: not false } registerAckMessage)
			{
				_sessionToken = registerAckMessage.SessionToken;
				_reconnectAttempts = 0;
				SimpleLogger.Info("注册成功，SessionToken: " + _sessionToken);
				this.OnConnected?.Invoke();
				await FlushPendingMessagesAsync();
				Task.Run(() => ReceiveLoop(newClient, newStream, newCts.Token));
			}
			else
			{
				SimpleLogger.Error("注册失败");
				InternalDisconnectLocked();
			}
		}
		catch (Exception ex)
		{
			if (TcpMessageHelper.IsNormalDisconnectionException(ex))
			{
				SimpleLogger.Warn("连接教师端断开或被拒: " + ex.Message);
			}
			else
			{
				SimpleLogger.Error("连接教师端失败", ex);
			}
			InternalDisconnectLocked();
			throw;
		}
		finally
		{
			_connectLock.Release();
		}
	}

	private async Task ReceiveLoop(TcpClient client, NetworkStream stream, CancellationToken ct)
	{
		try
		{
			while (!ct.IsCancellationRequested && client.Connected)
			{
				BaseMessage baseMessage = await TcpMessageHelper.ReceiveMessageAsync(stream, ct);
				if (baseMessage == null)
				{
					SimpleLogger.Info("与教师端的连接已断开");
					break;
				}
				if (baseMessage.Type != CommandType.ScreenBroadcastFrame && baseMessage.Type != CommandType.HeartbeatAck && baseMessage.Type != CommandType.FileChunk && baseMessage.Type != CommandType.ScreenCaptureRequest && baseMessage.Type != CommandType.RemoteControlInput)
				{
					SimpleLogger.Debug($"收到消息: {baseMessage.Type}");
				}
				this.OnMessageReceived?.Invoke(baseMessage);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			if (TcpMessageHelper.IsNormalDisconnectionException(ex2))
			{
				SimpleLogger.Info("与教师端的连接已断开 (" + ex2.Message + ")");
			}
			else
			{
				SimpleLogger.Error("接收消息异常", ex2);
			}
		}
		finally
		{
			bool flag;
			lock (_stateLock)
			{
				flag = _tcpClient == client;
				if (flag)
				{
					_stream = null;
					_tcpClient = null;
				}
			}
			if (flag)
			{
				this.OnDisconnected?.Invoke();
			}
			else
			{
				SimpleLogger.Debug("[TcpStudentClient] 旧连接清理退出，新连接保持活跃，跳过 OnDisconnected");
			}
		}
	}

	public async Task SendMessageAsync(BaseMessage message)
	{
		message.ClientId = _config.StudentId;
		message.Token = _sessionToken;
		if (_stream != null && (_tcpClient?.Connected ?? false))
		{
			bool lockTaken = false;
			try
			{
				await _writeLock.WaitAsync(_cts?.Token ?? CancellationToken.None);
				lockTaken = true;
				if (_stream != null && (_tcpClient?.Connected ?? false))
				{
					await TcpMessageHelper.SendMessageAsync(_stream, message, _cts?.Token ?? CancellationToken.None);
				}
				return;
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception ex2)
			{
				if (TcpMessageHelper.IsNormalDisconnectionException(ex2))
				{
					SimpleLogger.Warn("向教师端发送消息失败，连接已断开: " + ex2.Message);
					return;
				}
				SimpleLogger.Error($"向教师端发送消息异常 ({message.Type})", ex2);
				return;
			}
			finally
			{
				if (lockTaken)
				{
					_writeLock.Release();
				}
			}
		}
		lock (_pendingMessages)
		{
			if (_pendingMessages.Count >= 50)
			{
				_pendingMessages.Dequeue();
			}
			_pendingMessages.Enqueue(message);
		}
		SimpleLogger.Warn($"未连接，消息已缓存 (队列: {_pendingMessages.Count})");
	}

	private async Task ExecuteWithWriteLockOrThrowAsync(Func<NetworkStream, CancellationToken, Task> writeAction, string disconnectedMsg, CancellationToken ct)
	{
		if (_stream != null)
		{
			TcpClient? tcpClient = _tcpClient;
			if (tcpClient != null && tcpClient.Connected)
			{
				using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts?.Token ?? CancellationToken.None);
				bool lockTaken = false;
				try
				{
					await _writeLock.WaitAsync(linkedCts.Token);
					lockTaken = true;
					NetworkStream stream = _stream;
					if (stream != null)
					{
						TcpClient? tcpClient2 = _tcpClient;
						if (tcpClient2 != null && tcpClient2.Connected)
						{
							await writeAction(stream, linkedCts.Token);
							return;
						}
					}
					throw new InvalidOperationException("与教师端的连接已断开");
				}
				finally
				{
					if (lockTaken)
					{
						_writeLock.Release();
					}
				}
			}
		}
		throw new InvalidOperationException(disconnectedMsg);
	}

	public Task SendMessageOrThrowAsync(BaseMessage message, CancellationToken ct = default(CancellationToken))
	{
		message.ClientId = _config.StudentId;
		message.Token = _sessionToken;
		return ExecuteWithWriteLockOrThrowAsync((NetworkStream stream, CancellationToken token) => TcpMessageHelper.SendMessageAsync(stream, message, token), "当前未连接到教师端，无法发送", ct);
	}

	public Task SendBinaryHomeworkChunkAsync(string transferId, int chunkIndex, int totalChunks, byte[] chunkData, int offset, int length, CancellationToken ct = default(CancellationToken))
	{
		return ExecuteWithWriteLockOrThrowAsync((NetworkStream stream, CancellationToken token) => TcpMessageHelper.SendBinaryHomeworkChunkAsync(stream, transferId, chunkIndex, totalChunks, chunkData, offset, length, token), "当前未连接到教师端，无法发送文件分块", ct);
	}

	private async Task FlushPendingMessagesAsync()
	{
		List<BaseMessage> toSend;
		lock (_pendingMessages)
		{
			toSend = new List<BaseMessage>(_pendingMessages);
			_pendingMessages.Clear();
		}
		bool lockTaken = false;
		try
		{
			await _writeLock.WaitAsync(_cts?.Token ?? CancellationToken.None);
			lockTaken = true;
			foreach (BaseMessage item in toSend)
			{
				try
				{
					if (_stream != null && (_tcpClient?.Connected ?? false))
					{
						await TcpMessageHelper.SendMessageAsync(_stream, item, _cts?.Token ?? CancellationToken.None);
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("发送缓存消息失败", ex);
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			if (lockTaken)
			{
				_writeLock.Release();
			}
		}
		if (toSend.Count > 0)
		{
			SimpleLogger.Info($"已发送 {toSend.Count} 条缓存消息");
		}
	}

	public async Task ReconnectAsync()
	{
		if (!_autoReconnect || string.IsNullOrEmpty(_lastHost) || IsConnected || _isReconnecting)
		{
			return;
		}
		_isReconnecting = true;
		try
		{
			while (_autoReconnect)
			{
				if (IsConnected)
				{
					_reconnectAttempts = 0;
					break;
				}
				_reconnectAttempts++;
				if (_reconnectAttempts > MaxReconnectBeforeRediscovery)
				{
					SimpleLogger.Info($"重连 {_reconnectAttempts - 1} 次均失败，触发重新发现教师端，稍后继续尝试重连");
					_reconnectAttempts = 0;
					this.OnReconnectExhausted?.Invoke();
					_reconnectDelayCts?.Dispose();
					_reconnectDelayCts = new CancellationTokenSource();
					try
					{
						await Task.Delay(15000, _reconnectDelayCts.Token);
					}
					catch (OperationCanceledException)
					{
						break;
					}
					if (!_autoReconnect || IsConnected)
					{
						break;
					}
					continue;
				}
				int num = Math.Min(1000 * (int)Math.Pow(2.0, Math.Min(_reconnectAttempts, 6)), 60000);
				SimpleLogger.Info($"将在 {num}ms 后尝试第 {_reconnectAttempts} 次重连...");
				this.OnReconnectProgress?.Invoke(_reconnectAttempts, num / 1000);
				_reconnectDelayCts?.Dispose();
				_reconnectDelayCts = new CancellationTokenSource();
				try
				{
					await Task.Delay(num, _reconnectDelayCts.Token);
				}
				catch (OperationCanceledException)
				{
					SimpleLogger.Debug("[TcpStudentClient] 重连等待已取消，退出重连循环");
					break;
				}
				if (!_autoReconnect || IsConnected)
				{
					break;
				}
				try
				{
					await ConnectAsync(_lastHost, _lastPort);
					break;
				}
				catch (Exception ex3)
				{
					if (TcpMessageHelper.IsNormalDisconnectionException(ex3))
					{
						SimpleLogger.Warn($"重连失败 (第 {_reconnectAttempts} 次): {ex3.Message}");
					}
					else
					{
						SimpleLogger.Error($"重连失败 (第 {_reconnectAttempts} 次)", ex3);
					}
				}
			}
		}
		finally
		{
			_isReconnecting = false;
		}
	}

	public void Disconnect()
	{
		CancelReconnect();
		try
		{
			_cts?.Cancel();
		}
		catch
		{
		}
		_connectLock.Wait();
		try
		{
			InternalDisconnectLocked();
		}
		finally
		{
			_connectLock.Release();
		}
	}

	private void InternalDisconnectLocked()
	{
		lock (_stateLock)
		{
			_cts?.Cancel();
			_stream?.Close();
			_tcpClient?.Close();
			_stream = null;
			_tcpClient = null;
		}
	}

	public void PauseAutoReconnect()
	{
		_autoReconnect = false;
	}

	public void ResumeAutoReconnect()
	{
		_autoReconnect = true;
	}

	public void Dispose()
	{
		_autoReconnect = false;
		CancelReconnect();
		Disconnect();
		_reconnectDelayCts?.Dispose();
		_connectLock.Dispose();
		_writeLock.Dispose();
	}
}
