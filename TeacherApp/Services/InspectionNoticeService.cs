using System;
using System.Net.Http;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Shared.Utilities;

namespace TeacherApp.Services;

public class InspectionNoticeService : IDisposable
{
	private readonly string _apiBase;

	private readonly string _wsEndpoint;

	private static readonly TimeSpan SendCooldown = TimeSpan.FromSeconds(60.0);

	private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(60.0);

	private ClientWebSocket? _ws;

	private CancellationTokenSource? _cts;

	private Task? _receiveTask;

	private DateTime _lastSentAt = DateTime.MinValue;

	private bool _disposed;

	private readonly string _teacherId;

	private readonly string _localIp;

	private static readonly HttpClient _http = LicenseService.CreateSafeHttpClient(TimeSpan.FromSeconds(8.0));

	public Func<int>? GetOnlineStudentCount { get; set; }

	public Func<string>? GetCurrentClassName { get; set; }

	public string MachineId { get; set; } = string.Empty;

	public string DetectedRoomId { get; private set; } = string.Empty;

	public bool IsConnected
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

	public event Action<InspectionNoticeMessage>? NoticeReceived;

	public event Action<InspectionNoticeCancelMessage>? NoticeCancelled;

	public event Action<bool>? ConnectionChanged;

	public event Action<string>? RoomIdDetected;

	public InspectionNoticeService(string teacherId, string localIp, string? apiBase = null)
	{
		_teacherId = teacherId;
		_localIp = localIp;
		_apiBase = apiBase?.TrimEnd('/') ?? string.Empty;
		if (!string.IsNullOrWhiteSpace(_apiBase))
		{
			string text = _apiBase.Replace("http://", "", StringComparison.OrdinalIgnoreCase).Replace("https://", "", StringComparison.OrdinalIgnoreCase);
			_wsEndpoint = "ws://" + text + "/ws";
		}
		else
		{
			_wsEndpoint = string.Empty;
		}
	}

	public async Task StartAsync()
	{
		if (string.IsNullOrWhiteSpace(_apiBase) || string.IsNullOrWhiteSpace(_wsEndpoint))
		{
			SimpleLogger.Info("[InspectionNotice] 未配置业务服务器地址，跳过巡课提醒服务。");
			return;
		}
		await TryLookupRoomAsync();
		_cts = new CancellationTokenSource();
		Task.Run(() => MaintainConnectionAsync(_cts.Token));
	}

	public async Task TryLookupRoomAsync()
	{
		if (string.IsNullOrWhiteSpace(_apiBase))
		{
			return;
		}
		try
		{
			StringContent content = new StringContent(JsonSerializer.Serialize(new
			{
				ip = _localIp
			}), Encoding.UTF8, "application/json");
			HttpResponseMessage httpResponseMessage = await _http.PostAsync(_apiBase + "/lookup_room", content);
			if (httpResponseMessage.IsSuccessStatusCode)
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
				DetectedRoomId = (jsonDocument.RootElement.TryGetProperty("room_id", out var value) ? (value.GetString() ?? string.Empty) : string.Empty);
			}
			else
			{
				SimpleLogger.Warn($"[InspectionNotice] 机房号查询返回 {httpResponseMessage.StatusCode}");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[InspectionNotice] 机房号查询失败: " + ex.Message);
		}
		if (string.IsNullOrEmpty(DetectedRoomId))
		{
			SimpleLogger.Info("[InspectionNotice] 未匹配到机房号（IP=" + _localIp + "），场地名保持为空，WS 仍按 /24 网段隔离");
		}
		else
		{
			SimpleLogger.Info("[InspectionNotice] 机房识别: IP=" + _localIp + " -> 机房号=" + DetectedRoomId);
		}
		this.RoomIdDetected?.Invoke(DetectedRoomId);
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

	public async Task<bool> CancelNoticeAsync(string roomId)
	{
		ClientWebSocket? ws = _ws;
		if (ws == null || ws.State != WebSocketState.Open)
		{
			return false;
		}
		string s = JsonSerializer.Serialize(new
		{
			action = "cancel_notice",
			room_id = roomId
		});
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
			SimpleLogger.Info("[InspectionNotice] 已发送撤销提醒指令 机房=" + roomId);
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InspectionNotice] 发送撤销指令失败", ex);
			return false;
		}
	}

	public async Task<(bool ok, string message)> SendNoticeAsync(string roomId)
	{
		ClientWebSocket? ws = _ws;
		if (ws == null || ws.State != WebSocketState.Open)
		{
			return (ok: false, message: "未连接到巡课提醒服务");
		}
		if (DateTime.UtcNow - _lastSentAt < SendCooldown)
		{
			int value = (int)(SendCooldown - (DateTime.UtcNow - _lastSentAt)).TotalSeconds;
			return (ok: false, message: $"操作太频繁，请 {value} 秒后再试");
		}
		string s = JsonSerializer.Serialize(new
		{
			action = "notice",
			room_id = roomId,
			notice_type = "inspection"
		});
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
			_lastSentAt = DateTime.UtcNow;
			InspectionNoticeMessage obj = new InspectionNoticeMessage
			{
				RoomId = roomId,
				SenderId = _teacherId,
				SenderIp = _localIp + "（本机）",
				SentAt = DateTime.UtcNow.ToString("O"),
				DismissAfter = 300
			};
			this.NoticeReceived?.Invoke(obj);
			return (ok: true, message: "提醒已发送");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InspectionNotice] 发送失败", ex);
			return (ok: false, message: "发送失败：" + ex.Message);
		}
	}

	public async Task<bool> SendStrictFallbackStatusAsync(bool active)
	{
		string wsRoomId = GetSubnet24(_localIp);
		bool wsOk = false;
		ClientWebSocket? ws = _ws;
		if (ws != null && ws.State == WebSocketState.Open)
		{
			try
			{
				string s = JsonSerializer.Serialize(new
				{
					action = "strict_fallback",
					room_id = wsRoomId,
					active = active,
					teacher_id = _teacherId
				});
				byte[] bytes = Encoding.UTF8.GetBytes(s);
				await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
				wsOk = true;
				SimpleLogger.Info($"[InspectionNotice] WS 兜底状态同步成功: active={active}, room={wsRoomId}");
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[InspectionNotice] WS 兜底状态同步失败: " + ex.Message);
			}
		}
		Task.Run(async delegate
		{
			try
			{
				StringContent content = new StringContent(JsonSerializer.Serialize(new
				{
					room_id = wsRoomId,
					fallback_active = active,
					teacher_id = _teacherId,
					timestamp = DateTime.UtcNow.ToString("O")
				}), Encoding.UTF8, "application/json");
				if (!string.IsNullOrWhiteSpace(_apiBase))
				{
					await _http.PostAsync(_apiBase + "/studentInfo/fallback_status", content);
				}
			}
			catch
			{
			}
		});
		return wsOk;
	}

	private async Task MaintainConnectionAsync(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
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
				SimpleLogger.Warn("[InspectionNotice] 连接断开: " + ex2.Message + "，5s 后重连…");
			}
			finally
			{
				this.ConnectionChanged?.Invoke(obj: false);
			}
			if (!ct.IsCancellationRequested)
			{
				int num = (hadError ? 5000 : 0);
				if (num > 0)
				{
					await Task.Delay(num, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
		}
	}

	private async Task ConnectAndReceiveAsync(CancellationToken ct)
	{
		_ws?.Dispose();
		_ws = new ClientWebSocket();
		try
		{
			_ws.Options.RemoteCertificateValidationCallback = (object sender, X509Certificate? cert, X509Chain? chain, SslPolicyErrors sslErrors) => true;
		}
		catch
		{
		}
		if (string.IsNullOrWhiteSpace(_wsEndpoint))
		{
			return;
		}
		await _ws.ConnectAsync(new Uri(_wsEndpoint), ct);
		SimpleLogger.Info("[InspectionNotice] WebSocket 已连接");
		this.ConnectionChanged?.Invoke(obj: true);
		string wsRoomId = GetSubnet24(_localIp);
		int studentsCnt = GetOnlineStudentCount?.Invoke() ?? 0;
		string class_name = GetCurrentClassName?.Invoke() ?? string.Empty;
		string s = JsonSerializer.Serialize(new
		{
			action = "register",
			teacher_id = _teacherId,
			room_id = wsRoomId,
			room_name = (DetectedRoomId ?? string.Empty),
			ip = _localIp,
			machine_id = MachineId,
			online_students = studentsCnt,
			class_name = class_name
		});
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, ct);
		SimpleLogger.Info($"[InspectionNotice] 已发送 register, teacher_id={_teacherId}, room_id={wsRoomId}(场地名={DetectedRoomId}), ip={_localIp}, students={studentsCnt}");
		CancellationTokenSource pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			Task pingTask = Task.Run(() => SendPingLoopAsync(pingCts.Token), pingCts.Token);
			try
			{
				byte[] buf = new byte[4096];
				while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
				{
					WebSocketReceiveResult webSocketReceiveResult = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
					if (webSocketReceiveResult.MessageType == WebSocketMessageType.Close)
					{
						await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", ct);
						break;
					}
					if (webSocketReceiveResult.MessageType == WebSocketMessageType.Text)
					{
						string json = Encoding.UTF8.GetString(buf, 0, webSocketReceiveResult.Count);
						HandleMessage(json);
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
		_ = 1;
		try
		{
			while (!ct.IsCancellationRequested)
			{
				await Task.Delay(PingInterval, ct);
				ClientWebSocket? ws = _ws;
				if (ws != null && ws.State == WebSocketState.Open)
				{
					int currentStudents = GetOnlineStudentCount?.Invoke() ?? 0;
					string currentCls = GetCurrentClassName?.Invoke() ?? string.Empty;
					var value = new
					{
						action = "ping",
						machine_id = MachineId,
						online_students = currentStudents,
						class_name = currentCls
					};
					byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value));
					await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, ct);
					SimpleLogger.Debug($"[InspectionNotice] 心跳 ping 已发送: students={currentStudents}, class={currentCls}");
					continue;
				}
				break;
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[InspectionNotice] 心跳发送失败: " + ex2.Message);
		}
	}

	private void HandleMessage(string json)
	{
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
				return;
			}
			switch (text)
			{
			case "inspection_notice":
			case "notice_broadcast":
			{
				JsonElement value5;
				string text2 = (rootElement.TryGetProperty("sender_id", out value5) ? (value5.GetString() ?? "") : "");
				if (string.IsNullOrEmpty(text2) && rootElement.TryGetProperty("sender_name", out var value6))
				{
					text2 = value6.GetString() ?? "";
				}
				JsonElement value7;
				string text3 = (rootElement.TryGetProperty("sent_at", out value7) ? (value7.GetString() ?? "") : "");
				if (string.IsNullOrEmpty(text3) && rootElement.TryGetProperty("timestamp", out var value8) && value8.ValueKind == JsonValueKind.Number)
				{
					text3 = DateTimeOffset.FromUnixTimeSeconds(value8.GetInt64()).UtcDateTime.ToString("O");
				}
				JsonElement value9;
				JsonElement value10;
				JsonElement value11;
				InspectionNoticeMessage inspectionNoticeMessage = new InspectionNoticeMessage
				{
					RoomId = (rootElement.TryGetProperty("room_id", out value9) ? (value9.GetString() ?? "") : ""),
					SenderId = text2,
					SenderIp = (rootElement.TryGetProperty("sender_ip", out value10) ? (value10.GetString() ?? "") : ""),
					SentAt = text3,
					DismissAfter = ((rootElement.TryGetProperty("dismiss_after", out value11) && value11.ValueKind == JsonValueKind.Number) ? value11.GetInt32() : 600)
				};
				SimpleLogger.Info($"[InspectionNotice] 收到巡课提醒: 机房={inspectionNoticeMessage.RoomId}, 来源={inspectionNoticeMessage.SenderIp}, 时间={inspectionNoticeMessage.SentAt}");
				this.NoticeReceived?.Invoke(inspectionNoticeMessage);
				break;
			}
			case "inspection_notice_cancel":
			case "cancel_notice":
			{
				JsonElement value3;
				JsonElement value4;
				InspectionNoticeCancelMessage inspectionNoticeCancelMessage = new InspectionNoticeCancelMessage
				{
					RoomId = (rootElement.TryGetProperty("room_id", out value3) ? (value3.GetString() ?? "") : ""),
					SenderId = (rootElement.TryGetProperty("sender_id", out value4) ? (value4.GetString() ?? "") : "")
				};
				SimpleLogger.Info("[InspectionNotice] 收到撤销提醒: 机房=" + inspectionNoticeCancelMessage.RoomId + ", 教师ID=" + inspectionNoticeCancelMessage.SenderId);
				this.NoticeCancelled?.Invoke(inspectionNoticeCancelMessage);
				break;
			}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[InspectionNotice] 解析消息失败: " + ex.Message);
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_cts?.Cancel();
			_cts?.Dispose();
			_ws?.Dispose();
		}
	}
}
