using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shared.Enums;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Models;
using StudentAgent.Views;

namespace StudentAgent.Services;

public class HeartbeatService : IDisposable
{
	private Timer? _timer;

	private readonly TcpStudentClient _tcpClient;

	private readonly StudentConfig _config;

	private ClientStatus _currentStatus = ClientStatus.Online;

	private InputActivityMonitor? _activityMonitor;

	private string _lastForegroundTitle = string.Empty;

	private readonly Queue<DateTime> _windowSwitchTimes = new Queue<DateTime>();

	private readonly object _switchLock = new object();

	private int _sending;

	private int _suspiciousScanCounter;

	private (bool HasSuspicious, string ProcessName) _cachedSuspiciousStatus = (HasSuspicious: false, ProcessName: string.Empty);

	private bool _isExamMode;

	private static readonly string[] s_suspiciousProcessNames = new string[5] { "wscript", "cscript", "autohotkey", "ahk", "autoit3" };

	public InputActivityMonitor? ActivityMonitor => _activityMonitor;

	public int WindowSwitchCount
	{
		get
		{
			lock (_switchLock)
			{
				return _windowSwitchTimes.Count;
			}
		}
	}

	public ClientStatus CurrentStatus
	{
		get
		{
			return _currentStatus;
		}
		set
		{
			_currentStatus = value;
		}
	}

	public DateTime? ClassStartTime { get; set; }

	public bool IsBroadcasting { get; set; }

	public DateTime? BroadcastEndTime { get; set; }

	public bool IsRemoteControlling { get; set; }

	public bool IsExamMode
	{
		get
		{
			if (!_isExamMode)
			{
				return HtmlQuizWindow.CurrentActiveExamWindow != null;
			}
			return true;
		}
		set
		{
			_isExamMode = value;
		}
	}

	public bool IsGatewayDisabled { get; set; }

	public Func<bool>? GatewayDisabledProvider { get; set; }

	public (bool HasSuspicious, string ProcessName) GetLastSuspiciousStatus()
	{
		return CheckSuspiciousProcesses();
	}

	public HeartbeatService(TcpStudentClient tcpClient, StudentConfig config)
	{
		_tcpClient = tcpClient;
		_config = config;
		_activityMonitor = new InputActivityMonitor();
	}

	public void ClearInjectedCounters()
	{
		_activityMonitor?.ClearInjectedCounters();
	}

	public void Start()
	{
		_activityMonitor?.Start();
		if (_timer == null)
		{
			_timer = new Timer(async delegate
			{
				await SendHeartbeatAsync();
			}, null, 0, _config.HeartbeatIntervalMs);
		}
		else
		{
			_timer.Change(0, _config.HeartbeatIntervalMs);
		}
		SimpleLogger.Info($"心跳服务启动，间隔: {_config.HeartbeatIntervalMs}ms");
	}

	private async Task SendHeartbeatAsync()
	{
		if (Interlocked.Exchange(ref _sending, 1) == 1)
		{
			return;
		}
		try
		{
			if (!_tcpClient.IsConnected)
			{
				return;
			}
			string foregroundWindowTitle = GetForegroundWindowTitle();
			string foregroundProcessName = GetForegroundProcessName();
			int num = GetIdleSeconds();
			if (IsBroadcasting)
			{
				num = 0;
			}
			else if (IsRemoteControlling)
			{
				num = 0;
			}
			else if (IsExamMode)
			{
				num = 0;
			}
			else
			{
				if (ClassStartTime.HasValue)
				{
					int val = (int)(DateTime.Now - ClassStartTime.Value).TotalSeconds;
					num = Math.Min(num, val);
				}
				if (BroadcastEndTime.HasValue)
				{
					int val2 = (int)(DateTime.Now - BroadcastEndTime.Value).TotalSeconds;
					num = Math.Min(num, val2);
				}
			}
			int count;
			lock (_switchLock)
			{
				if (!string.IsNullOrEmpty(foregroundWindowTitle) && foregroundWindowTitle != _lastForegroundTitle)
				{
					if (!string.IsNullOrEmpty(_lastForegroundTitle))
					{
						_windowSwitchTimes.Enqueue(DateTime.UtcNow);
					}
					_lastForegroundTitle = foregroundWindowTitle;
				}
				DateTime dateTime = DateTime.UtcNow.AddSeconds(-300.0);
				while (_windowSwitchTimes.Count > 0 && _windowSwitchTimes.Peek() < dateTime)
				{
					_windowSwitchTimes.Dequeue();
				}
				count = _windowSwitchTimes.Count;
			}
			HeartbeatMessage heartbeatMessage = new HeartbeatMessage
			{
				ClientId = _config.StudentId,
				Status = _currentStatus,
				ForegroundWindowTitle = foregroundWindowTitle,
				IdleSeconds = num,
				MouseClickCount5Min = (_activityMonitor?.GetMouseClickCount() ?? 0),
				MouseClickCount20Sec = (_activityMonitor?.GetMouseClickCountWithin(20) ?? 0),
				MouseClickCount5Sec = (_activityMonitor?.GetMouseClickCountWithin(5) ?? 0),
				PeakClicksPerSecond = (_activityMonitor?.GetPeakClicksPerSecond() ?? 0),
				KeyPressCount5Min = (_activityMonitor?.GetKeyPressCount() ?? 0),
				MouseCoveragePercent = (_activityMonitor?.GetMouseCoveragePercent() ?? 0),
				EventIntervalStdDev = (_activityMonitor?.GetEventIntervalStdDev() ?? (-1.0)),
				ForegroundProcessName = foregroundProcessName,
				ClickPositionStdDev = (_activityMonitor?.GetClickPositionStdDev() ?? (-1.0)),
				ActiveKeyCount = (_activityMonitor?.GetActiveKeyCount() ?? 0),
				WindowSwitchCount5Min = count,
				MouseRangeWidth = (_activityMonitor?.GetMouseRangeWidth() ?? 0),
				MouseRangeHeight = (_activityMonitor?.GetMouseRangeHeight() ?? 0),
				DominantKeyRatio = (_activityMonitor?.GetDominantKeyRatio() ?? (-1f)),
				AvgKeyHoldMs = (_activityMonitor?.GetAvgKeyHoldMs() ?? (-1.0)),
				InjectedKeyCount5Min = (_activityMonitor?.GetInjectedKeyCount() ?? 0),
				InjectedMouseCount5Min = (_activityMonitor?.GetInjectedMouseCount() ?? 0),
				InjectedInputRatio = (_activityMonitor?.GetInjectedInputRatio() ?? (-1f)),
				ToggleKeyRatio = (_activityMonitor?.GetToggleKeyRatio() ?? (-1f)),
				EventIntervalCV = (_activityMonitor?.GetEventIntervalCV() ?? (-1.0)),
				IsGatewayDisabled = (GatewayDisabledProvider?.Invoke() ?? IsGatewayDisabled),
				IsBroadcasting = IsBroadcasting
			};
			if (IsRemoteControlling)
			{
				heartbeatMessage.InjectedKeyCount5Min = 0;
				heartbeatMessage.InjectedMouseCount5Min = 0;
				heartbeatMessage.InjectedInputRatio = -1f;
				heartbeatMessage.ToggleKeyRatio = -1f;
				heartbeatMessage.EventIntervalCV = -1.0;
				heartbeatMessage.MouseClickCount20Sec = 0;
				heartbeatMessage.MouseClickCount5Sec = 0;
				heartbeatMessage.PeakClicksPerSecond = 0;
			}
			if (++_suspiciousScanCounter % 5 == 1)
			{
				_cachedSuspiciousStatus = CheckSuspiciousProcesses();
			}
			heartbeatMessage.HasSuspiciousProcess = _cachedSuspiciousStatus.HasSuspicious;
			heartbeatMessage.SuspiciousProcessName = _cachedSuspiciousStatus.ProcessName;
			await _tcpClient.SendMessageAsync(heartbeatMessage);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送心跳失败", ex);
		}
		finally
		{
			Interlocked.Exchange(ref _sending, 0);
		}
	}

	private static string GetForegroundWindowTitle()
	{
		try
		{
			nint foregroundWindow = NativeMethods.GetForegroundWindow();
			StringBuilder stringBuilder = new StringBuilder(256);
			NativeMethods.GetWindowText(foregroundWindow, stringBuilder, stringBuilder.Capacity);
			return stringBuilder.ToString();
		}
		catch
		{
			return string.Empty;
		}
	}

	private static string GetForegroundProcessName()
	{
		try
		{
			NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out var lpdwProcessId);
			if (lpdwProcessId == 0)
			{
				return string.Empty;
			}
			using Process process = Process.GetProcessById((int)lpdwProcessId);
			return process.ProcessName;
		}
		catch
		{
			return string.Empty;
		}
	}

	private static (bool HasSuspicious, string ProcessName) CheckSuspiciousProcesses()
	{
		try
		{
			Process[] processes = Process.GetProcesses();
			foreach (Process process in processes)
			{
				try
				{
					string processName = process.ProcessName;
					string[] array = s_suspiciousProcessNames;
					foreach (string value in array)
					{
						if (processName.Equals(value, StringComparison.OrdinalIgnoreCase))
						{
							return (HasSuspicious: true, ProcessName: processName);
						}
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch
		{
		}
		return (HasSuspicious: false, ProcessName: string.Empty);
	}

	public static int GetIdleSeconds()
	{
		try
		{
			NativeMethods.LASTINPUTINFO plii = new NativeMethods.LASTINPUTINFO
			{
				cbSize = (uint)Marshal.SizeOf<NativeMethods.LASTINPUTINFO>()
			};
			if (NativeMethods.GetLastInputInfo(ref plii) && plii.dwTime != 0)
			{
				uint tickCount = (uint)Environment.TickCount;
				return (int)((uint)((tickCount >= plii.dwTime) ? ((int)(tickCount - plii.dwTime)) : (-1 - (int)plii.dwTime + (int)tickCount)) / 1000u);
			}
		}
		catch
		{
		}
		return 0;
	}

	public void Stop()
	{
		_timer?.Change(-1, -1);
	}

	public void Dispose()
	{
		_timer?.Dispose();
		_activityMonitor?.Dispose();
	}
}
