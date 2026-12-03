using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Shared.Interop;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class ScreenBroadcastService : IDisposable
{
	private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;

		public int Width => Right - Left;

		public int Height => Bottom - Top;
	}

	private struct POINT
	{
		public int x;

		public int y;
	}

	private struct CURSORINFO
	{
		public int cbSize;

		public int flags;

		public nint hCursor;

		public POINT ptScreenPos;
	}

	private struct ICONINFO
	{
		public bool fIcon;

		public int xHotspot;

		public int yHotspot;

		public nint hbmMask;

		public nint hbmColor;
	}

	private const int DWMWA_CLOAKED = 14;

	private const int CURSOR_SHOWING = 1;

	private const int DI_NORMAL = 3;

	private const int SW_RESTORE = 9;

	private readonly TcpTeacherServer _tcpServer;

	private nint _senderHandle;

	private bool _isBroadcasting;

	private ScreenBroadcastSDK.SB_LogCallback? _logCallback;

	private DateTime _lastKeyframeTime = DateTime.MinValue;

	private readonly object _keyframeLock = new object();

	private readonly ConcurrentDictionary<string, byte> _tcpFallbackClients = new ConcurrentDictionary<string, byte>();

	private CancellationTokenSource? _tcpStreamCts;

	private Task? _tcpStreamTask;

	private int _tcpFrameIndex;

	private int _focusCenterX = -1;

	private int _focusCenterY = -1;

	private static ImageCodecInfo? _jpegCodec;

	private static EncoderParameters? _jpegEncoderParams;

	public ScreenBroadcastSDK.SB_CaptureMode CaptureMode { get; set; }

	public int MonitorIndex { get; set; }

	public nint WindowHandle { get; set; } = IntPtr.Zero;

	public int FocusWidth { get; set; } = 800;

	public int FocusHeight { get; set; } = 600;

	public int FocusEdgeThreshold { get; set; }

	public bool IsFocusLocked { get; set; }

	public int FrameRate { get; set; } = 30;

	public ScreenBroadcastSDK.SB_EncoderType EncoderType { get; set; }

	public ScreenBroadcastSDK.SB_EncoderPreset EncoderPreset { get; set; }

	public int BitrateKbps { get; set; } = 6000;

	public int Crf { get; set; } = -1;

	public int KeyframeInterval { get; set; } = 60;

	public ScreenBroadcastSDK.SB_NetworkMode NetworkMode { get; set; } = ScreenBroadcastSDK.SB_NetworkMode.Multicast;

	public string TargetAddress { get; set; } = "225.42.42.1";

	public ushort TargetPort { get; set; } = 19800;

	public string MulticastInterface { get; set; } = "";

	public Rectangle? CropRect { get; set; }

	public bool AllowStudentRecord { get; set; } = true;

	public bool AllowStudentYield { get; set; } = true;

	public bool AllowStudentWindowAdjust { get; set; }

	public int TcpFallbackJpegQuality { get; set; } = 65;

	public bool IsBroadcasting => _isBroadcasting;

	public event Action<bool>? BroadcastStateChanged;

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int nCmdShow);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern int GetWindowTextLength(nint hWnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern bool GetCursorInfo(out CURSORINFO pci);

	[DllImport("user32.dll")]
	private static extern bool GetIconInfo(nint hIcon, out ICONINFO piconinfo);

	[DllImport("user32.dll")]
	private static extern bool DrawIconEx(nint hdc, int xLeft, int yTop, nint hIcon, int cxWidth, int cyHeight, int istepIfAniCur, nint hbrFlickerFreeDraw, int diFlags);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);

	public ScreenBroadcastService(TcpTeacherServer tcpServer)
	{
		_tcpServer = tcpServer;
	}

	private bool EnsureSdkSetup()
	{
		if (_logCallback != null)
		{
			return true;
		}
		try
		{
			ScreenBroadcastSDK.EnsureInitialized();
			_logCallback = delegate(ScreenBroadcastSDK.SB_LogLevel level, string message, nint _)
			{
				switch (level)
				{
				case ScreenBroadcastSDK.SB_LogLevel.Error:
					SimpleLogger.Error("[SDK] " + message);
					break;
				case ScreenBroadcastSDK.SB_LogLevel.Warn:
					SimpleLogger.Warn("[SDK] " + message);
					break;
				case ScreenBroadcastSDK.SB_LogLevel.Info:
					SimpleLogger.Info("[SDK] " + message);
					break;
				default:
					SimpleLogger.Debug("[SDK] " + message);
					break;
				}
			};
			ScreenBroadcastSDK.SB_SetLogCallback(_logCallback, IntPtr.Zero);
			ScreenBroadcastSDK.SB_SetLogLevel(ScreenBroadcastSDK.SB_LogLevel.Info);
			return true;
		}
		catch (DllNotFoundException ex)
		{
			SimpleLogger.Warn("ScreenBroadcastSDK.dll 未找到，广播功能不可用: " + ex.Message);
			return false;
		}
		catch (BadImageFormatException ex2)
		{
			SimpleLogger.Warn("ScreenBroadcastSDK.dll 格式错误（架构不匹配？）: " + ex2.Message);
			return false;
		}
		catch (Exception ex3)
		{
			SimpleLogger.Warn("ScreenBroadcastSDK 初始化失败，广播功能不可用: " + ex3.GetType().Name + ": " + ex3.Message);
			return false;
		}
	}

	public async Task StartBroadcastAsync(List<string> targetClientIds)
	{
		if (_isBroadcasting)
		{
			return;
		}
		if (!EnsureSdkSetup())
		{
			throw new InvalidOperationException("ScreenBroadcastSDK.dll 不可用，无法启动广播（虚拟机或缺少依赖？）");
		}
		(nint, ScreenBroadcastSDK.SB_CaptureMode, int, int, ScreenBroadcastSDK.SB_EncoderType, ScreenBroadcastSDK.SB_EncoderPreset, int, int, ScreenBroadcastSDK.SB_NetworkMode, string, ushort, bool) tuple = await Task.Run(delegate
		{
			ScreenBroadcastSDK.SB_SenderConfig config = ScreenBroadcastSDK.SB_SenderConfig.CreateDefault();
			config.capture_mode = CaptureMode;
			config.capture_params.monitor_index = MonitorIndex;
			config.capture_params.target_hwnd = WindowHandle;
			config.capture_params.focus_width = FocusWidth;
			config.capture_params.focus_height = FocusHeight;
			config.capture_params.focus_edge_threshold = FocusEdgeThreshold;
			config.capture_fps = FrameRate;
			config.encoder_type = EncoderType;
			config.encoder_preset = EncoderPreset;
			config.bitrate_kbps = BitrateKbps;
			config.crf = Crf;
			config.keyframe_interval = KeyframeInterval;
			config.network_mode = NetworkMode;
			config.target_address = TargetAddress;
			config.target_port = TargetPort;
			config.multicast_iface = MulticastInterface;
			if (CropRect.HasValue)
			{
				config.crop_x = CropRect.Value.X;
				config.crop_y = CropRect.Value.Y;
				config.crop_w = CropRect.Value.Width;
				config.crop_h = CropRect.Value.Height;
			}
			SimpleLogger.Info($"[Broadcast] 启动广播: mode={config.network_mode}, target={config.target_address}:{config.target_port}, iface={config.multicast_iface}");
			nint num2 = ScreenBroadcastSDK.SB_CreateSender(ref config);
			if (num2 == IntPtr.Zero)
			{
				throw new InvalidOperationException("创建广播发送端失败，请检查参数和系统权限。");
			}
			bool item2 = config.network_mode == ScreenBroadcastSDK.SB_NetworkMode.Multicast;
			return (handle: num2, CaptureMode: CaptureMode, FrameRate: FrameRate, BitrateKbps: BitrateKbps, EncoderType: EncoderType, EncoderPreset: EncoderPreset, Crf: Crf, KeyframeInterval: KeyframeInterval, NetworkMode: NetworkMode, TargetAddress: TargetAddress, TargetPort: TargetPort, isMulticast: item2);
		});
		nint item = tuple.Item1;
		bool isMulticast = tuple.Rest.Item5;
		_senderHandle = item;
		_isBroadcasting = true;
		_tcpServer.IsBroadcasting = true;
		if (NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Unicast && _senderHandle != IntPtr.Zero)
		{
			List<string> clientIpAddresses = _tcpServer.GetClientIpAddresses(targetClientIds);
			if (clientIpAddresses.Count > 0)
			{
				string text = string.Join(",", clientIpAddresses);
				ScreenBroadcastSDK.SB_SetUnicastTargets(_senderHandle, text, TargetPort);
				SimpleLogger.Info($"[C++原生单播] 已向底层引擎配置 {clientIpAddresses.Count} 个目标学生 IP 地址: {text}");
			}
		}
		ScreenBroadcastStartMessage message = new ScreenBroadcastStartMessage
		{
			ClientId = "teacher-server",
			FrameRate = FrameRate,
			Quality = 80,
			TargetClientIds = targetClientIds,
			CodecType = "h264",
			BitrateKbps = BitrateKbps,
			MulticastAddress = ((NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Multicast) ? TargetAddress : null),
			MulticastPort = TargetPort,
			CaptureMode = (int)CaptureMode,
			EncoderType = (int)EncoderType,
			EncoderPreset = (int)EncoderPreset,
			Crf = Crf,
			KeyframeInterval = KeyframeInterval,
			NetworkMode = (int)NetworkMode,
			AllowStudentRecord = AllowStudentRecord,
			AllowStudentYield = AllowStudentYield,
			AllowStudentWindowAdjust = AllowStudentWindowAdjust
		};
		await _tcpServer.SendToTargetsAsync(targetClientIds, message);
		SimpleLogger.Info("[Broadcast] StartMessage 已下发，等待学生完成 IGMP 组播加入...");
		if (isMulticast)
		{
			SimpleLogger.Info("[Broadcast] 组播模式：等待 1.5s 让学生完成 IGMP Join...");
			await Task.Delay(1500);
		}
		int num = ScreenBroadcastSDK.SB_StartBroadcast(_senderHandle);
		if (num != 0)
		{
			ScreenBroadcastSDK.SB_DestroySender(_senderHandle);
			_senderHandle = IntPtr.Zero;
			_isBroadcasting = false;
			_tcpServer.IsBroadcasting = false;
			throw new InvalidOperationException($"启动广播失败, 错误码: {num}");
		}
		SimpleLogger.Info("[Broadcast] UDP 发包已启动（IGMP Join 等待完成）");
		this.BroadcastStateChanged?.Invoke(obj: true);
		SimpleLogger.Info($"屏幕广播启动: 模式={CaptureMode}, 帧率={FrameRate}, 码率={BitrateKbps}kbps, 编码器={EncoderType}");
	}

	public bool UpdateFocusArea(int focusWidth, int focusHeight, int? edgeThreshold = null)
	{
		FocusWidth = Math.Max(100, focusWidth);
		FocusHeight = Math.Max(100, focusHeight);
		if (edgeThreshold.HasValue)
		{
			FocusEdgeThreshold = edgeThreshold.Value;
		}
		_focusCenterX = -1;
		_focusCenterY = -1;
		if (_senderHandle != IntPtr.Zero && CaptureMode == ScreenBroadcastSDK.SB_CaptureMode.MouseFocus)
		{
			ScreenBroadcastSDK.SB_CaptureModeParams modeParams = new ScreenBroadcastSDK.SB_CaptureModeParams
			{
				monitor_index = MonitorIndex,
				target_hwnd = WindowHandle,
				focus_width = FocusWidth,
				focus_height = FocusHeight,
				focus_edge_threshold = FocusEdgeThreshold,
				is_locked = (IsFocusLocked ? 1 : 0)
			};
			int num = ScreenBroadcastSDK.SB_SetCaptureMode(_senderHandle, ScreenBroadcastSDK.SB_CaptureMode.MouseFocus, ref modeParams);
			ScreenBroadcastSDK.SB_ForceKeyframe(_senderHandle);
			SimpleLogger.Info($"[Broadcast] 动态更新鼠标焦点视野: {FocusWidth}x{FocusHeight}, locked={IsFocusLocked}, ret={num}");
			return num == 0;
		}
		return true;
	}

	public bool SetFocusLocked(bool isLocked)
	{
		IsFocusLocked = isLocked;
		if (_senderHandle != IntPtr.Zero && CaptureMode == ScreenBroadcastSDK.SB_CaptureMode.MouseFocus)
		{
			ScreenBroadcastSDK.SB_CaptureModeParams modeParams = new ScreenBroadcastSDK.SB_CaptureModeParams
			{
				monitor_index = MonitorIndex,
				target_hwnd = WindowHandle,
				focus_width = FocusWidth,
				focus_height = FocusHeight,
				focus_edge_threshold = FocusEdgeThreshold,
				is_locked = (isLocked ? 1 : 0)
			};
			int num = ScreenBroadcastSDK.SB_SetCaptureMode(_senderHandle, ScreenBroadcastSDK.SB_CaptureMode.MouseFocus, ref modeParams);
			SimpleLogger.Info($"[Broadcast] 动态切换鼠标焦点视野锁定状态: locked={isLocked}, ret={num}");
			return num == 0;
		}
		return true;
	}

	public async Task StopBroadcastAsync(List<string> targetClientIds)
	{
		if (!_isBroadcasting)
		{
			return;
		}
		_isBroadcasting = false;
		_tcpServer.IsBroadcasting = false;
		WindowHandle = IntPtr.Zero;
		ScreenBroadcastStopMessage stopMsg = new ScreenBroadcastStopMessage
		{
			ClientId = "teacher-server",
			TargetClientIds = targetClientIds
		};
		List<string> targets = ((targetClientIds == null || targetClientIds.Count == 0) ? (from d in _tcpServer.GetAllDevices()
			where d.TcpStream != null
			select d.ClientId).ToList() : targetClientIds.ToList());
		try
		{
			await Task.WhenAll(targets.Select((string cid) => SendStopToOneClientAsync(cid)));
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("第一轮停止广播消息下发异常: " + ex.Message);
		}
		Task.Run(async delegate
		{
			_ = 1;
			try
			{
				await Task.Delay(120);
				await Task.WhenAll(targets.Select((string cid) => SendStopToOneClientAsync(cid)));
			}
			catch
			{
			}
		});
		StopTcpStreaming();
		if (_senderHandle != IntPtr.Zero)
		{
			nint handle = _senderHandle;
			_senderHandle = IntPtr.Zero;
			try
			{
				await Task.Run(delegate
				{
					ScreenBroadcastSDK.SB_StopBroadcast(handle);
					ScreenBroadcastSDK.SB_DestroySender(handle);
				});
			}
			catch (Exception ex2)
			{
				SimpleLogger.Warn("停止广播异常: " + ex2.Message);
			}
		}
		this.BroadcastStateChanged?.Invoke(obj: false);
		SimpleLogger.Info("屏幕广播已停止");
		async Task SendStopToOneClientAsync(string cid)
		{
			using CancellationTokenSource perClientCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500.0));
			try
			{
				await _tcpServer.SendToClientAsync(cid, stopMsg, perClientCts.Token);
			}
			catch
			{
			}
		}
	}

	public void AddTcpFallbackClient(string clientId)
	{
		_tcpFallbackClients.TryAdd(clientId, 0);
		string clientIpAddress = _tcpServer.GetClientIpAddress(clientId);
		if (!string.IsNullOrEmpty(clientIpAddress) && _senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_AddUnicastTarget(_senderHandle, clientIpAddress, TargetPort);
			SimpleLogger.Debug($"[C++原生单播] 动态将学生 {clientId} (IP: {clientIpAddress}) 加入 C++ 原生单播推流");
		}
		SimpleLogger.Debug($"[广播TCP兜底] 学生 {clientId} 已加入推流名单 (当前 TCP 客户端数: {_tcpFallbackClients.Count})");
		EnsureTcpStreamingStarted();
	}

	public void RemoveTcpFallbackClient(string clientId)
	{
		_tcpFallbackClients.TryRemove(clientId, out var _);
		string clientIpAddress = _tcpServer.GetClientIpAddress(clientId);
		if (!string.IsNullOrEmpty(clientIpAddress) && _senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_RemoveUnicastTarget(_senderHandle, clientIpAddress);
		}
		SimpleLogger.Debug($"[广播TCP兜底] 学生 {clientId} 已移出推流名单 (当前 TCP 客户端数: {_tcpFallbackClients.Count})");
	}

	public void AddUnicastTargetDirect(string clientIp)
	{
		if (NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Unicast && _senderHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(clientIp))
		{
			ScreenBroadcastSDK.SB_AddUnicastTarget(_senderHandle, clientIp, TargetPort);
			SimpleLogger.Debug($"[C++原生单播] 动态将单播目标 IP {clientIp}:{TargetPort} 添加到底层发送引擎");
		}
	}

	private void EnsureTcpStreamingStarted()
	{
		if (!_isBroadcasting || (_tcpStreamTask != null && !_tcpStreamTask.IsCompleted))
		{
			return;
		}
		_tcpStreamCts = new CancellationTokenSource();
		CancellationToken token = _tcpStreamCts.Token;
		_tcpStreamTask = Task.Run(async delegate
		{
			SimpleLogger.Info("[广播TCP兜底] TCP 单播屏幕推流循环已启动");
			int num = Math.Clamp(FrameRate, 10, 30);
			int frameIntervalMs = 1000 / num;
			int inFlight = 0;
			while (!token.IsCancellationRequested && _isBroadcasting)
			{
				List<string> targetList = _tcpFallbackClients.Keys.ToList();
				if (targetList.Count == 0)
				{
					try
					{
						await Task.Delay(200, token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch
					{
						break;
					}
				}
				else
				{
					int tickCount = Environment.TickCount;
					try
					{
						if (Interlocked.CompareExchange(ref inFlight, 1, 0) == 0)
						{
							CaptureScreenAsJpeg(out byte[] jpegData, out int w, out int h, Math.Clamp(TcpFallbackJpegQuality, 30, 85));
							if (jpegData != null && jpegData.Length != 0)
							{
								int fIndex = Interlocked.Increment(ref _tcpFrameIndex);
								Task.Run(async delegate
								{
									try
									{
										using CancellationTokenSource timeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400.0));
										await _tcpServer.SendBroadcastFrameBinaryAsync(targetList, "jpeg", isKeyFrame: false, isCompressed: false, fIndex, w, h, jpegData, 0, jpegData.Length, timeoutCts.Token);
									}
									catch
									{
									}
									finally
									{
										Interlocked.Exchange(ref inFlight, 0);
									}
								}, token);
							}
							else
							{
								Interlocked.Exchange(ref inFlight, 0);
							}
						}
					}
					catch (Exception ex)
					{
						Interlocked.Exchange(ref inFlight, 0);
						SimpleLogger.Debug("[广播TCP兜底] 屏幕捕获推流异常: " + ex.Message);
					}
					int num2 = Environment.TickCount - tickCount;
					int millisecondsDelay = Math.Max(1, frameIntervalMs - num2);
					try
					{
						await Task.Delay(millisecondsDelay, token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						break;
					}
				}
			}
			SimpleLogger.Info("[广播TCP兜底] TCP 单播屏幕推流循环已停止");
		}, token);
	}

	private void StopTcpStreaming()
	{
		try
		{
			_tcpStreamCts?.Cancel();
			_tcpStreamCts?.Dispose();
			_tcpStreamCts = null;
			_tcpStreamTask = null;
			_tcpFallbackClients.Clear();
			_focusCenterX = -1;
			_focusCenterY = -1;
		}
		catch
		{
		}
	}

	private static void DrawCursorOnGraphics(Graphics g, int captureOriginX, int captureOriginY)
	{
		try
		{
			CURSORINFO pci = new CURSORINFO
			{
				cbSize = Marshal.SizeOf<CURSORINFO>()
			};
			if (!GetCursorInfo(out pci) || (pci.flags & 1) == 0 || pci.hCursor == IntPtr.Zero)
			{
				return;
			}
			int num = pci.ptScreenPos.x - captureOriginX;
			int num2 = pci.ptScreenPos.y - captureOriginY;
			if (GetIconInfo(pci.hCursor, out var piconinfo))
			{
				num -= piconinfo.xHotspot;
				num2 -= piconinfo.yHotspot;
				if (piconinfo.hbmMask != IntPtr.Zero)
				{
					DeleteObject(piconinfo.hbmMask);
				}
				if (piconinfo.hbmColor != IntPtr.Zero)
				{
					DeleteObject(piconinfo.hbmColor);
				}
			}
			nint hdc = g.GetHdc();
			try
			{
				DrawIconEx(hdc, num, num2, pci.hCursor, 0, 0, 0, IntPtr.Zero, 3);
			}
			finally
			{
				g.ReleaseHdc(hdc);
			}
		}
		catch
		{
		}
	}

	private void CaptureScreenAsJpeg(out byte[]? jpegBytes, out int width, out int height, long quality = 65L)
	{
		jpegBytes = null;
		width = 0;
		height = 0;
		try
		{
			int num = (int)SystemParameters.PrimaryScreenWidth;
			int num2 = (int)SystemParameters.PrimaryScreenHeight;
			if (num <= 0 || num2 <= 0)
			{
				num = 1920;
				num2 = 1080;
			}
			int num3 = 0;
			int num4 = 0;
			int num5 = num;
			int num6 = num2;
			if (CaptureMode == ScreenBroadcastSDK.SB_CaptureMode.Window && WindowHandle != IntPtr.Zero && IsWindow(WindowHandle))
			{
				if (GetWindowRect(WindowHandle, out var lpRect) && lpRect.Width > 0 && lpRect.Height > 0)
				{
					num3 = Math.Max(0, lpRect.Left);
					num4 = Math.Max(0, lpRect.Top);
					num5 = Math.Min(num - num3, lpRect.Width);
					num6 = Math.Min(num2 - num4, lpRect.Height);
				}
			}
			else if (CaptureMode == ScreenBroadcastSDK.SB_CaptureMode.MouseFocus)
			{
				CURSORINFO pci = new CURSORINFO
				{
					cbSize = Marshal.SizeOf<CURSORINFO>()
				};
				int num7 = num / 2;
				int num8 = num2 / 2;
				if (GetCursorInfo(out pci))
				{
					num7 = pci.ptScreenPos.x;
					num8 = pci.ptScreenPos.y;
				}
				int num9 = ((FocusWidth > 0) ? FocusWidth : 800);
				int num10 = ((FocusHeight > 0) ? FocusHeight : 600);
				int num11 = ((FocusEdgeThreshold > 0) ? FocusEdgeThreshold : 100);
				int num12;
				int num13;
				if (_focusCenterX < 0 || _focusCenterY < 0 || num11 <= 0)
				{
					num12 = num7;
					num13 = num8;
				}
				else
				{
					int num14 = _focusCenterX - num9 / 2;
					int num15 = _focusCenterY - num10 / 2;
					int num16 = num14 + num9;
					int num17 = num15 + num10;
					float num18 = 0f;
					float num19 = 0f;
					float num20 = (float)(num7 - num14) / (float)num11;
					float num21 = (float)(num16 - num7) / (float)num11;
					float num22 = (float)(num8 - num15) / (float)num11;
					float num23 = (float)(num17 - num8) / (float)num11;
					if (num20 < 1f)
					{
						num18 -= 1f - num20;
					}
					if (num21 < 1f)
					{
						num18 += 1f - num21;
					}
					if (num22 < 1f)
					{
						num19 -= 1f - num22;
					}
					if (num23 < 1f)
					{
						num19 += 1f - num23;
					}
					num18 = Math.Clamp(num18, -1f, 1f);
					num19 = Math.Clamp(num19, -1f, 1f);
					num12 = _focusCenterX + (int)(num18 * 80f);
					num13 = _focusCenterY + (int)(num19 * 80f);
				}
				_focusCenterX = num12;
				_focusCenterY = num13;
				int num24 = num12 - num9 / 2;
				int num25 = num13 - num10 / 2;
				if (num24 + num9 > num)
				{
					num24 = num - num9;
				}
				if (num25 + num10 > num2)
				{
					num25 = num2 - num10;
				}
				if (num24 < 0)
				{
					num24 = 0;
				}
				if (num25 < 0)
				{
					num25 = 0;
				}
				num3 = num24;
				num4 = num25;
				num5 = Math.Min(num9, num - num3);
				num6 = Math.Min(num10, num2 - num4);
			}
			else if (CropRect.HasValue)
			{
				Rectangle value = CropRect.Value;
				num3 = Math.Clamp(value.X, 0, num);
				num4 = Math.Clamp(value.Y, 0, num2);
				num5 = Math.Clamp(value.Width, 1, num - num3);
				num6 = Math.Clamp(value.Height, 1, num2 - num4);
			}
			if (num5 <= 0 || num6 <= 0)
			{
				num3 = 0;
				num4 = 0;
				num5 = num;
				num6 = num2;
			}
			width = num5;
			height = num6;
			using Bitmap bitmap = new Bitmap(num5, num6, PixelFormat.Format32bppArgb);
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.CopyFromScreen(num3, num4, 0, 0, new System.Drawing.Size(num5, num6), CopyPixelOperation.SourceCopy);
				DrawCursorOnGraphics(graphics, num3, num4);
			}
			jpegBytes = CompressToJpeg(bitmap, quality);
		}
		catch (Exception ex)
		{
			SimpleLogger.Debug("CaptureScreenAsJpeg 异常: " + ex.Message);
		}
	}

	private static byte[] CompressToJpeg(Bitmap bitmap, long quality = 65L)
	{
		if (_jpegCodec == null)
		{
			_jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault((ImageCodecInfo c) => c.FormatID == ImageFormat.Jpeg.Guid);
			System.Drawing.Imaging.Encoder quality2 = System.Drawing.Imaging.Encoder.Quality;
			_jpegEncoderParams = new EncoderParameters(1);
			_jpegEncoderParams.Param[0] = new EncoderParameter(quality2, quality);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap.Save(memoryStream, _jpegCodec, _jpegEncoderParams);
		return memoryStream.ToArray();
	}

	public void UpdateFrameRate(int newFrameRate)
	{
		FrameRate = newFrameRate;
		if (_isBroadcasting && _senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_UpdateEncoderParams(_senderHandle, BitrateKbps, Crf, newFrameRate);
			SimpleLogger.Info($"广播帧率已动态更新: {newFrameRate} fps");
		}
	}

	public void UpdateEncoderParams(int bitrateKbps = -1, int crf = -1, int fps = -1)
	{
		if (bitrateKbps > 0)
		{
			BitrateKbps = bitrateKbps;
		}
		if (crf >= 0)
		{
			Crf = crf;
		}
		if (fps > 0)
		{
			FrameRate = fps;
		}
		if (_isBroadcasting && _senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_UpdateEncoderParams(_senderHandle, BitrateKbps, Crf, FrameRate);
		}
	}

	public void ForceKeyframe()
	{
		if (!_isBroadcasting || _senderHandle == IntPtr.Zero)
		{
			return;
		}
		lock (_keyframeLock)
		{
			DateTime utcNow = DateTime.UtcNow;
			if ((utcNow - _lastKeyframeTime).TotalMilliseconds >= 2000.0)
			{
				ScreenBroadcastSDK.SB_ForceKeyframe(_senderHandle);
				_lastKeyframeTime = utcNow;
				SimpleLogger.Debug("[广播] 已触发发送关键帧 (I-Frame)");
			}
			else
			{
				SimpleLogger.Debug("[广播] 触发关键帧过于频繁，已被防抖忽略");
			}
		}
	}

	public void SetCaptureMode(ScreenBroadcastSDK.SB_CaptureMode mode, ScreenBroadcastSDK.SB_CaptureModeParams modeParams)
	{
		CaptureMode = mode;
		if (mode == ScreenBroadcastSDK.SB_CaptureMode.Window)
		{
			WindowHandle = modeParams.target_hwnd;
		}
		if (_isBroadcasting && _senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_SetCaptureMode(_senderHandle, mode, ref modeParams);
		}
	}

	public ScreenBroadcastSDK.SB_SenderStats GetStats()
	{
		ScreenBroadcastSDK.SB_SenderStats stats = default(ScreenBroadcastSDK.SB_SenderStats);
		if (_senderHandle != IntPtr.Zero)
		{
			ScreenBroadcastSDK.SB_GetSenderStats(_senderHandle, ref stats);
		}
		return stats;
	}

	public bool BringBroadcastWindowToFront()
	{
		if (WindowHandle == IntPtr.Zero || !IsWindow(WindowHandle))
		{
			return false;
		}
		if (IsIconic(WindowHandle))
		{
			ShowWindow(WindowHandle, 9);
		}
		SetForegroundWindow(WindowHandle);
		return true;
	}

	public static List<(nint Handle, string Title, string ProcessName)> GetOpenWindows()
	{
		List<(nint, string, string)> result = new List<(nint, string, string)>();
		uint currentPid = (uint)Environment.ProcessId;
		EnumWindows(delegate(nint hWnd, nint _)
		{
			if (!IsWindowVisible(hWnd))
			{
				return true;
			}
			if (DwmGetWindowAttribute(hWnd, 14, out var pvAttribute, 4) == 0 && pvAttribute != 0)
			{
				return true;
			}
			if (GetWindowRect(hWnd, out var lpRect) && (lpRect.Width <= 0 || lpRect.Height <= 0))
			{
				return true;
			}
			int windowTextLength = GetWindowTextLength(hWnd);
			if (windowTextLength == 0)
			{
				return true;
			}
			StringBuilder stringBuilder = new StringBuilder(windowTextLength + 1);
			GetWindowText(hWnd, stringBuilder, stringBuilder.Capacity);
			string text = stringBuilder.ToString();
			GetWindowThreadProcessId(hWnd, out var lpdwProcessId);
			if (lpdwProcessId == currentPid)
			{
				return true;
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return true;
			}
			if (text == "Program Manager" || text == "Windows 输入体验")
			{
				return true;
			}
			string item = string.Empty;
			try
			{
				using Process process = Process.GetProcessById((int)lpdwProcessId);
				item = process.ProcessName;
			}
			catch
			{
			}
			result.Add((hWnd, text, item));
			return true;
		}, IntPtr.Zero);
		return result;
	}

	public void Dispose()
	{
		StopTcpStreaming();
		if (_senderHandle != IntPtr.Zero)
		{
			try
			{
				ScreenBroadcastSDK.SB_StopBroadcast(_senderHandle);
				ScreenBroadcastSDK.SB_DestroySender(_senderHandle);
			}
			catch
			{
			}
			_senderHandle = IntPtr.Zero;
		}
		_isBroadcasting = false;
	}
}
