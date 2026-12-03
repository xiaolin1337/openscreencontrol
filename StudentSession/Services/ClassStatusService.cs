using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class ClassStatusService : IDisposable
{
	private const string DefaultWsEndpoint = "";

	private string _wsEndpoint;

	private static readonly TimeSpan PingInterval = TimeSpan.FromMinutes(4.0);

	private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(15.0);

	private ClientWebSocket? _ws;

	private CancellationTokenSource? _cts;

	private readonly string _localIp;

	private readonly string _roomId;

	private bool _disposed;

	public bool IsConnectedToCloud
	{
		get
		{
			ClientWebSocket? ws = _ws;
			if (ws == null)
			{
				return false;
			}
			return ws.State == WebSocketState.Open;
		}
	}

	public bool IsTeacherOnline { get; private set; }

	public string RoomId => _roomId;

	public string CurrentEndpoint => _wsEndpoint;

	public event Action? ClassStarted;

	public event Action? ClassEnded;

	public event Action<bool>? ConnectionChanged;

	public ClassStatusService(string localIp, string? customWsEndpoint = null)
	{
		_localIp = localIp;
		_wsEndpoint = ((!string.IsNullOrWhiteSpace(customWsEndpoint)) ? customWsEndpoint : "");
		_roomId = GetSubnet24(localIp);
		SimpleLogger.Info("[ClassStatus] 机房标识（/24）: " + _roomId + ", 目标端点: " + _wsEndpoint);
	}

	public void UpdateEndpoint(string newEndpoint)
	{
		if (string.IsNullOrWhiteSpace(newEndpoint))
		{
			newEndpoint = "";
		}
		if (_wsEndpoint != newEndpoint)
		{
			SimpleLogger.Info("[ClassStatus] 切换服务器目标端点: " + _wsEndpoint + " -> " + newEndpoint);
			_wsEndpoint = newEndpoint;
			try
			{
				_ws?.Abort();
			}
			catch
			{
			}
		}
	}

	public void Start()
	{
		_cts = new CancellationTokenSource();
		Task.Run(() => MaintainConnectionAsync(_cts.Token));
	}

	public void Stop()
	{
		_cts?.Cancel();
	}

	private static string GetSubnet24(string ip)
	{
		if (string.IsNullOrEmpty(ip))
		{
			return ip;
		}
		string[] array = ip.Split('.');
		if (array.Length < 3)
		{
			return ip;
		}
		return $"{array[0]}.{array[1]}.{array[2]}";
	}

	private async Task MaintainConnectionAsync(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			if (string.IsNullOrWhiteSpace(_wsEndpoint))
			{
				await Task.Delay(TimeSpan.FromSeconds(30.0), ct).ConfigureAwait(continueOnCapturedContext: false);
				continue;
			}
			bool hadError = false;
			try
			{
				await ConnectAndReceiveAsync(ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex2)
			{
				hadError = true;
				SimpleLogger.Warn($"[ClassStatus] 云端断开: {ex2.Message}，{ReconnectDelay.TotalSeconds}s 后重连…");
			}
			finally
			{
				this.ConnectionChanged?.Invoke(obj: false);
				IsTeacherOnline = false;
			}
			if (!ct.IsCancellationRequested && hadError)
			{
				await Task.Delay(ReconnectDelay, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
	}

	private async Task ConnectAndReceiveAsync(CancellationToken ct)
	{
		_ws?.Dispose();
		_ws = new ClientWebSocket();
		await _ws.ConnectAsync(new Uri(_wsEndpoint), ct);
		this.ConnectionChanged?.Invoke(obj: true);
		SimpleLogger.Info("[ClassStatus] 云端 WebSocket 已连接");
		string s = JsonSerializer.Serialize(new
		{
			action = "student_register",
			room_id = _roomId
		});
		await _ws.SendAsync(Encoding.UTF8.GetBytes(s), WebSocketMessageType.Text, endOfMessage: true, ct);
		SimpleLogger.Info("[ClassStatus] 已发送 student_register, room_id=" + _roomId);
		CancellationTokenSource pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			Task pingTask = Task.Run(() => SendPingLoopAsync(pingCts.Token), pingCts.Token);
			try
			{
				byte[] buf = new byte[4096];
				StringBuilder messageBuilder = new StringBuilder();
				while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
				{
					WebSocketReceiveResult webSocketReceiveResult = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
					if (webSocketReceiveResult.MessageType == WebSocketMessageType.Close)
					{
						await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, ct);
						break;
					}
					if (webSocketReceiveResult.MessageType == WebSocketMessageType.Text)
					{
						messageBuilder.Append(Encoding.UTF8.GetString(buf, 0, webSocketReceiveResult.Count));
						if (webSocketReceiveResult.EndOfMessage)
						{
							HandleMessage(messageBuilder.ToString());
							messageBuilder.Clear();
						}
					}
				}
			}
			finally
			{
				pingCts.Cancel();
				try
				{
					await pingTask;
				}
				catch
				{
				}
			}
		}
		finally
		{
			if (pingCts != null)
			{
				((IDisposable)pingCts).Dispose();
			}
		}
	}

	private async Task SendPingLoopAsync(CancellationToken ct)
	{
		_ = 2;
		try
		{
			while (!ct.IsCancellationRequested)
			{
				await Task.Delay(PingInterval, ct);
				ClientWebSocket? ws = _ws;
				if (ws == null || ws.State != WebSocketState.Open)
				{
					break;
				}
				await _ws.SendAsync(Encoding.UTF8.GetBytes("{\"action\":\"ping\"}"), WebSocketMessageType.Text, endOfMessage: true, ct);
				SimpleLogger.Debug("[ClassStatus] 心跳 ping 已发送");
				if (!IsTeacherOnline)
				{
					string s = JsonSerializer.Serialize(new
					{
						action = "student_register",
						room_id = _roomId
					});
					await _ws.SendAsync(Encoding.UTF8.GetBytes(s), WebSocketMessageType.Text, endOfMessage: true, ct);
					SimpleLogger.Info("[ClassStatus] 重发 student_register（教师仍未在线），room_id=" + _roomId);
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[ClassStatus] 心跳失败: " + ex2.Message);
		}
	}

	private void HandleMessage(string json)
	{
		SimpleLogger.Debug("[ClassStatus] 收到云端消息: " + json);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			string text = null;
			JsonElement value2;
			if (rootElement.TryGetProperty("type", out var value) && value.ValueKind == JsonValueKind.String)
			{
				text = value.GetString();
			}
			else if (rootElement.TryGetProperty("action", out value2) && value2.ValueKind == JsonValueKind.String)
			{
				text = value2.GetString();
			}
			if (string.IsNullOrEmpty(text))
			{
				SimpleLogger.Debug("[ClassStatus] 收到无 type/action 字段的消息，已忽略");
				return;
			}
			switch (text)
			{
			case "class_started":
				IsTeacherOnline = true;
				SimpleLogger.Info("[ClassStatus] 收到 class_started：教师端已通过云端上线");
				this.ClassStarted?.Invoke();
				break;
			case "class_ended":
				IsTeacherOnline = false;
				SimpleLogger.Info("[ClassStatus] 收到 class_ended：教师端已离线");
				this.ClassEnded?.Invoke();
				break;
			default:
				SimpleLogger.Debug("[ClassStatus] 收到未知消息类型: " + text);
				break;
			case "pong":
				break;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[ClassStatus] 消息解析失败: " + ex.Message + " | 原文: " + json);
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_cts?.Cancel();
			_ws?.Dispose();
		}
	}
}
