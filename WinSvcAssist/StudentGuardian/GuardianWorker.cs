using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shared.Utilities;

namespace StudentGuardian;

public class GuardianWorker : BackgroundService
{
	private struct WTS_SESSION_INFO
	{
		public uint SessionId;

		[MarshalAs(UnmanagedType.LPStr)]
		public string pWinStationName;

		public int State;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct STARTUPINFO
	{
		public int cb;

		public string? lpReserved;

		public string? lpDesktop;

		public string? lpTitle;

		public int dwX;

		public int dwY;

		public int dwXSize;

		public int dwYSize;

		public int dwXCountChars;

		public int dwYCountChars;

		public int dwFillAttribute;

		public int dwFlags;

		public short wShowWindow;

		public short cbReserved2;

		public nint lpReserved2;

		public nint hStdInput;

		public nint hStdOutput;

		public nint hStdError;
	}

	private struct PROCESS_INFORMATION
	{
		public nint hProcess;

		public nint hThread;

		public int dwProcessId;

		public int dwThreadId;
	}

	private readonly ILogger<GuardianWorker> _logger;

	private readonly GuardianConfig _config;

	private int _consecutiveRestarts;

	private DateTime _lastRestartTime = DateTime.MinValue;

	private volatile bool _gracefulExitReceived;

	private DateTime _lastAgentHeartbeat = DateTime.Now;

	private DateTime? _disconnectedSince;

	private DateTime? _connectedSince;

	private volatile bool _lastKnownConnected = true;

	private volatile bool _shutdownInitiated;

	private volatile bool _shutdownPaused;

	private volatile bool _processWatchTriggered;

	private volatile bool _warningShown;

	private DateTime? _shutdownInitiatedTime;

	private int _shutdownTimeoutSeconds;

	private int _statusLogCounter;

	private readonly GuardianTeacherClient _teacherClient;

	private const int MinSustainedConnectionSeconds = 60;

	private const int GuardianKillBombThreshold = 3;

	private const int GuardianKillWindowMinutes = 10;

	public const string PipeName = "StudentGuardian_IPC";

	private const uint DESKTOP_READOBJECTS = 1u;

	private const uint DESKTOP_WRITEOBJECTS = 128u;

	private const uint KEYEVENTF_KEYUP = 2u;

	private const byte VK_RETURN = 13;

	private const int WTSActive = 0;

	private const uint TOKEN_ALL_ACCESS = 983551u;

	private const int SecurityImpersonation = 2;

	private const int TokenPrimary = 1;

	private const uint CREATE_UNICODE_ENVIRONMENT = 1024u;

	private const uint CREATE_NEW_CONSOLE = 16u;

	private static string DisconnectStateFile => Path.Combine(Path.GetTempPath(), "a7f3d201.tmp");

	private static string GuardianKillCountFile => Path.Combine(Path.GetTempPath(), "a7f3d202.tmp");

	public GuardianWorker(ILogger<GuardianWorker> logger, GuardianConfig config)
	{
		_logger = logger;
		_config = config;
		_teacherClient = new GuardianTeacherClient(logger);
	}

	public override async Task StopAsync(CancellationToken cancellationToken)
	{
		_logger.LogInformation("=== Guardian 服务正在停止（系统关机/服务重启）———清除断连状态文件 ===");
		_teacherClient.Stop();
		ClearDisconnectState();
		await base.StopAsync(cancellationToken);
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
		_logger.LogInformation("=== StudentGuardian 守护服务已启动 ===");
		ProtectCurrentProcess();
		_logger.LogInformation("日志目录: {LogDir}", text);
		_logger.LogInformation("配置文件: {ConfigPath}", GuardianConfig.ConfigFilePath);
		_logger.LogInformation("监控进程名: {ProcessName}", _config.StudentProcessName);
		_logger.LogInformation("学生端路径: {ExePath}", _config.StudentExePath);
		_logger.LogInformation("文件是否存在: {Exists}", File.Exists(_config.StudentExePath));
		_logger.LogInformation("检查间隔: {Interval}ms  重启延迟: {Delay}ms  最大连续重启: {Max}次", _config.CheckIntervalMs, _config.RestartDelayMs, _config.MaxConsecutiveRestarts);
		_logger.LogInformation("断连提醒: {Warning}分钟  断连关机: {Shutdown}分钟  守护启用: {Enabled}", _config.DisconnectWarningMinutes, _config.ShutdownOnDisconnectMinutes, _config.Enabled);
		_logger.LogInformation("服务 Session ID: {Session}  以服务运行: {IsService}", Process.GetCurrentProcess().SessionId, IsRunningAsService());
		TryRestoreDisconnectState();
		CheckGuardianRestartBomb();
		Task.Run(() => ListenForIpcCommands(stoppingToken), stoppingToken);
		Task.Run(() => ListenLegacyPipe(stoppingToken), stoppingToken);
		Task.Run(() => WatchProcessExit(stoppingToken), stoppingToken);
		while (!stoppingToken.IsCancellationRequested)
		{
			try
			{
				if (!_config.Enabled)
				{
					_logger.LogDebug("守护已禁用，跳过检查");
					await Task.Delay(_config.CheckIntervalMs, stoppingToken);
					continue;
				}
				if (IsTeacherProcessRunning())
				{
					_logger.LogDebug("检测到教师端 (TeacherC) 正在运行，守护服务休眠");
					await Task.Delay(_config.CheckIntervalMs, stoppingToken);
					continue;
				}
				if (_processWatchTriggered || !IsStudentProcessRunning())
				{
					_processWatchTriggered = false;
					if (_gracefulExitReceived)
					{
						_logger.LogInformation("主程序已优雅退出，不再重启");
						await Task.Delay(30000, stoppingToken);
						_gracefulExitReceived = false;
						CleanGracefulExitSignalFile();
					}
					else
					{
						if (_lastKnownConnected)
						{
							_lastKnownConnected = false;
							_connectedSince = null;
							_disconnectedSince.GetValueOrDefault();
							if (!_disconnectedSince.HasValue)
							{
								DateTime now = DateTime.Now;
								_disconnectedSince = now;
							}
							PersistDisconnectState();
						}
						if ((IsRunningAsService() ? GetAllActiveUserSessions() : new List<uint> { 1u }).Count == 0)
						{
							_teacherClient.Start();
						}
						else
						{
							_teacherClient.Stop();
							_logger.LogWarning("主程序 [{ProcessName}] 未检测到运行中", _config.StudentProcessName);
							await HandleProcessNotRunning(stoppingToken);
						}
					}
				}
				else
				{
					_teacherClient.Stop();
					if (_consecutiveRestarts > 0)
					{
						_logger.LogInformation("主程序运行正常，重置连续重启计数器");
						_consecutiveRestarts = 0;
					}
					_statusLogCounter++;
					if (_statusLogCounter >= 10)
					{
						_statusLogCounter = 0;
						try
						{
							Process[] processesByName = Process.GetProcessesByName(_config.StudentProcessName);
							int num = ((processesByName.Length != 0) ? processesByName[0].Id : (-1));
							Process[] array = processesByName;
							for (int num2 = 0; num2 < array.Length; num2++)
							{
								array[num2].Dispose();
							}
							_logger.LogInformation("监控中: [{ProcessName}] 运行正常 (PID: {PID}, 心跳: {Heartbeat:HH:mm:ss}, 连接: {Connected})", _config.StudentProcessName, num, _lastAgentHeartbeat, _lastKnownConnected ? "已连接" : "未连接");
						}
						catch
						{
						}
					}
					if ((DateTime.Now - _lastAgentHeartbeat).TotalSeconds > 90.0 && _lastKnownConnected)
					{
						_lastKnownConnected = false;
						_connectedSince = null;
						_disconnectedSince.GetValueOrDefault();
						if (!_disconnectedSince.HasValue)
						{
							DateTime now = DateTime.Now;
							_disconnectedSince = now;
						}
						PersistDisconnectState();
					}
				}
				CheckDisconnectShutdown();
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception exception)
			{
				_logger.LogError(exception, "守护检查循环异常");
			}
			await Task.Delay(_config.CheckIntervalMs, stoppingToken);
		}
		_logger.LogInformation("StudentGuardian 守护服务已停止");
	}

	private static bool IsTeacherProcessRunning()
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName("TeacherApp");
			Process[] processesByName2 = Process.GetProcessesByName("TeacherC");
			bool flag = processesByName.Length != 0 || processesByName2.Length != 0;
			Process[] array = processesByName;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
			array = processesByName2;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
			if (flag)
			{
				return true;
			}
			if (IsCurrentMachineTeacher())
			{
				return true;
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsCurrentMachineTeacher()
	{
		try
		{
			if (ClusterConfigHelper.IsCurrentMachineTeacher())
			{
				return true;
			}
			if (string.Equals(MachineRoleHelper.EnsureMachineRoleInitialized(), "Teacher", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			string.Equals(MachineRoleHelper.GetConfiguredRole(), "Student", StringComparison.OrdinalIgnoreCase);
			return false;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsVirtualAdapter(NetworkInterface nic)
	{
		string text = (nic.Description + " " + nic.Name).ToUpperInvariant();
		if (!text.Contains("VIRTUALBOX") && !text.Contains("VMWARE") && !text.Contains("VMNET") && !text.Contains("HYPER-V") && !text.Contains("TAP-WINDOWS") && !text.Contains("WIREGUARD") && !text.Contains("LOOPBACK"))
		{
			return text.Contains("WSL");
		}
		return true;
	}

	private bool IsStudentProcessRunning()
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName(_config.StudentProcessName);
			Process[] array;
			if (processesByName.Length == 0)
			{
				array = processesByName;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Dispose();
				}
				return false;
			}
			HashSet<uint> runningSessionIds = new HashSet<uint>();
			array = processesByName;
			foreach (Process process in array)
			{
				try
				{
					runningSessionIds.Add((uint)process.SessionId);
				}
				catch
				{
				}
				process.Dispose();
			}
			List<uint> allActiveUserSessions = GetAllActiveUserSessions();
			if (allActiveUserSessions.Count == 0)
			{
				return runningSessionIds.Count > 0;
			}
			List<uint> list = allActiveUserSessions.Where((uint s) => !runningSessionIds.Contains(s)).ToList();
			if (list.Count > 0)
			{
				_logger.LogWarning("以下用户会话缺少学生端进程: {Sessions}", string.Join(", ", list));
				foreach (uint item in list)
				{
					_logger.LogInformation("在会话 {Session} 中启动学生端...", item);
					StartProcessInSpecificSession(_config.StudentExePath, item);
				}
			}
			return true;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "检查进程状态失败");
			return true;
		}
	}

	private List<uint> GetAllActiveUserSessions()
	{
		List<uint> list = new List<uint>();
		nint ppSessionInfo = IntPtr.Zero;
		try
		{
			if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out ppSessionInfo, out var pCount))
			{
				return list;
			}
			int num = Marshal.SizeOf<WTS_SESSION_INFO>();
			for (int i = 0; i < pCount; i++)
			{
				WTS_SESSION_INFO wTS_SESSION_INFO = Marshal.PtrToStructure<WTS_SESSION_INFO>(ppSessionInfo + i * num);
				if (wTS_SESSION_INFO.State == 0 && wTS_SESSION_INFO.SessionId != 0)
				{
					list.Add(wTS_SESSION_INFO.SessionId);
				}
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "枚举用户会话失败");
		}
		finally
		{
			if (ppSessionInfo != IntPtr.Zero)
			{
				WTSFreeMemory(ppSessionInfo);
			}
		}
		return list;
	}

	private async Task WatchProcessExit(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				Process[] processesByName = Process.GetProcessesByName(_config.StudentProcessName);
				if (processesByName.Length == 0)
				{
					await Task.Delay(2000, ct);
					continue;
				}
				Process proc = processesByName[0];
				for (int i = 1; i < processesByName.Length; i++)
				{
					processesByName[i].Dispose();
				}
				_logger.LogInformation("进程监视器已附加到 PID {PID}", proc.Id);
				try
				{
					await proc.WaitForExitAsync(ct);
					if (!ct.IsCancellationRequested && !_gracefulExitReceived)
					{
						_logger.LogWarning("进程监视器检测到进程退出 (PID: {PID})，标记立即重启", proc.Id);
						_processWatchTriggered = true;
					}
				}
				finally
				{
					proc.Dispose();
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception exception)
			{
				_logger.LogDebug(exception, "进程监视器异常");
				await Task.Delay(3000, ct);
			}
		}
	}

	private async Task HandleProcessNotRunning(CancellationToken ct)
	{
		if (_consecutiveRestarts >= _config.MaxConsecutiveRestarts)
		{
			_logger.LogWarning("连续重启次数 ({Count}) 已达上限 ({Max})，进入冷却期 ({Cooldown}ms)", _consecutiveRestarts, _config.MaxConsecutiveRestarts, _config.CooldownPeriodMs);
			await Task.Delay(_config.CooldownPeriodMs, ct);
			_consecutiveRestarts = 0;
			return;
		}
		_logger.LogInformation("等待 {Delay}ms 后尝试重启主程序...", _config.RestartDelayMs);
		await Task.Delay(_config.RestartDelayMs, ct);
		if (IsStudentProcessRunning())
		{
			_logger.LogInformation("延迟后主程序已恢复运行，取消重启");
		}
		else if (TryRestartStudentProcess())
		{
			_consecutiveRestarts++;
			_lastRestartTime = DateTime.Now;
			_logger.LogInformation("主程序已重启（第 {Count} 次连续重启）", _consecutiveRestarts);
		}
		else
		{
			_logger.LogError("重启主程序失败");
		}
	}

	private bool TryRestartStudentProcess()
	{
		try
		{
			string studentExePath = _config.StudentExePath;
			if (string.IsNullOrEmpty(studentExePath) || !File.Exists(studentExePath))
			{
				_logger.LogError("学生端程序路径无效或文件不存在: [{Path}]，请检查 config.json", studentExePath);
				return false;
			}
			bool flag = IsRunningAsService();
			_logger.LogInformation("尝试启动学生端 (isService={IsService}): {ExePath}", flag, studentExePath);
			if (flag)
			{
				return StartProcessInUserSession(studentExePath);
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = studentExePath,
				UseShellExecute = true,
				WorkingDirectory = (Path.GetDirectoryName(studentExePath) ?? "")
			});
			return true;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "启动学生端主程序异常");
			return false;
		}
	}

	private static bool IsRunningAsService()
	{
		if (Environment.ProcessId > 0)
		{
			return Process.GetCurrentProcess().SessionId == 0;
		}
		return false;
	}

	private bool StartProcessInUserSession(string exePath)
	{
		List<uint> allActiveUserSessions = GetAllActiveUserSessions();
		if (allActiveUserSessions.Count == 0)
		{
			uint num = WTSGetActiveConsoleSessionId();
			if (num == uint.MaxValue)
			{
				_logger.LogWarning("未找到活动控制台会话，回退到直接启动");
				return FallbackStartProcess(exePath);
			}
			allActiveUserSessions.Add(num);
		}
		bool flag = false;
		foreach (uint item in allActiveUserSessions)
		{
			if (StartProcessInSpecificSession(exePath, item))
			{
				flag = true;
			}
		}
		if (!flag)
		{
			_logger.LogWarning("所有会话启动失败，回退到直接启动");
			return FallbackStartProcess(exePath);
		}
		return true;
	}

	private bool StartProcessInSpecificSession(string exePath, uint sessionId)
	{
		if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
		{
			_logger.LogError("学生端程序路径无效或文件不存在: [{Path}]", exePath);
			return false;
		}
		nint phToken = IntPtr.Zero;
		nint phNewToken = IntPtr.Zero;
		nint lpEnvironment = IntPtr.Zero;
		try
		{
			if (!WTSQueryUserToken(sessionId, out phToken))
			{
				_logger.LogWarning("会话 {Session}: WTSQueryUserToken 失败 (Win32 错误: {Error})", sessionId, Marshal.GetLastWin32Error());
				return false;
			}
			if (!DuplicateTokenEx(phToken, 983551u, IntPtr.Zero, 2, 1, out phNewToken))
			{
				_logger.LogWarning("会话 {Session}: DuplicateTokenEx 失败", sessionId);
				return false;
			}
			CreateEnvironmentBlock(out lpEnvironment, phNewToken, bInherit: false);
			STARTUPINFO lpStartupInfo = default(STARTUPINFO);
			lpStartupInfo.cb = Marshal.SizeOf(lpStartupInfo);
			lpStartupInfo.lpDesktop = "winsta0\\default";
			string lpCurrentDirectory = Path.GetDirectoryName(exePath) ?? "";
			string lpCommandLine = "\"" + exePath + "\"";
			uint dwCreationFlags = 1040u;
			if (CreateProcessAsUser(phNewToken, null, lpCommandLine, IntPtr.Zero, IntPtr.Zero, bInheritHandles: false, dwCreationFlags, lpEnvironment, lpCurrentDirectory, ref lpStartupInfo, out var lpProcessInformation))
			{
				_logger.LogInformation("已在用户会话 {Session} 中启动 StudentAgent (PID: {PID})", sessionId, lpProcessInformation.dwProcessId);
				CloseHandle(lpProcessInformation.hProcess);
				CloseHandle(lpProcessInformation.hThread);
				return true;
			}
			_logger.LogWarning("会话 {Session}: CreateProcessAsUser 失败 (Win32 错误: {Error})", sessionId, Marshal.GetLastWin32Error());
			return false;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "在用户会话 {Session} 中启动进程异常", sessionId);
			return false;
		}
		finally
		{
			if (lpEnvironment != IntPtr.Zero)
			{
				DestroyEnvironmentBlock(lpEnvironment);
			}
			if (phNewToken != IntPtr.Zero)
			{
				CloseHandle(phNewToken);
			}
			if (phToken != IntPtr.Zero)
			{
				CloseHandle(phToken);
			}
		}
	}

	private bool FallbackStartProcess(string exePath)
	{
		if (IsRunningAsService())
		{
			_logger.LogWarning("当前以 Windows 服务运行在 Session 0，放弃回退到直接启动带 GUI 的进程");
			return false;
		}
		try
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = exePath,
				UseShellExecute = false,
				WorkingDirectory = (Path.GetDirectoryName(exePath) ?? "")
			});
			return true;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "回退启动进程失败");
			return false;
		}
	}

	private void CheckDisconnectShutdown()
	{
		if (_config.ShutdownOnDisconnectMinutes <= 0)
		{
			return;
		}
		if (_shutdownInitiated)
		{
			if (_shutdownInitiatedTime.HasValue && !_shutdownPaused)
			{
				double totalSeconds = (DateTime.Now - _shutdownInitiatedTime.Value).TotalSeconds;
				if (totalSeconds >= (double)_shutdownTimeoutSeconds)
				{
					_logger.LogWarning("检测到下发关机 {Sec} 秒后系统仍在运行，且未被手动暂停，判定关机指令被拦截！立即执行 0 秒强制秒关", (int)totalSeconds);
					RunCommand("shutdown.exe", "/s /t 0 /f");
				}
			}
		}
		else
		{
			if (_gracefulExitReceived || _shutdownPaused || _lastKnownConnected)
			{
				return;
			}
			if (!_disconnectedSince.HasValue)
			{
				_warningShown = false;
				return;
			}
			TimeSpan timeSpan = DateTime.Now - _disconnectedSince.Value;
			if (!_warningShown && _config.DisconnectWarningMinutes > 0 && timeSpan.TotalMinutes >= (double)_config.DisconnectWarningMinutes)
			{
				_warningShown = true;
				int num = _config.ShutdownOnDisconnectMinutes - _config.DisconnectWarningMinutes;
				_logger.LogWarning("学生端已断连 {Minutes} 分钟，弹窗提醒用户", (int)timeSpan.TotalMinutes);
				string message = ((num > 0) ? $"未检测到教师端连接，请检查网络。\n如持续断连，系统将在 {num} 分钟后自动关机。" : "未检测到教师端连接，请检查网络连接。");
				ShowMessageToUser("网络连接提醒", message);
			}
			if (_config.ShutdownOnDisconnectMinutes > 0 && timeSpan.TotalMinutes >= (double)_config.ShutdownOnDisconnectMinutes)
			{
				_logger.LogWarning("学生端已断连 {Minutes} 分钟（阈值 {Threshold} 分钟），即将执行关机", (int)timeSpan.TotalMinutes, _config.ShutdownOnDisconnectMinutes);
				_shutdownInitiated = true;
				_shutdownInitiatedTime = DateTime.Now;
				_shutdownTimeoutSeconds = 75;
				RunCommand("shutdown.exe", "/s /t 60 /c \"未连接教师端管理系统，系统将在60秒后关机\"");
			}
		}
	}

	private void PersistDisconnectState()
	{
		try
		{
			if (_disconnectedSince.HasValue)
			{
				string s = _disconnectedSince.Value.ToString("O");
				File.WriteAllText(DisconnectStateFile, Convert.ToBase64String(Encoding.UTF8.GetBytes(s)));
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "写入断连持久化文件失败（非致命）");
		}
	}

	private void ClearDisconnectState()
	{
		try
		{
			if (File.Exists(DisconnectStateFile))
			{
				File.Delete(DisconnectStateFile);
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "删除断连持久化文件失败（非致命）");
		}
	}

	private void TryRestoreDisconnectState()
	{
		try
		{
			if (!File.Exists(DisconnectStateFile))
			{
				return;
			}
			string text = File.ReadAllText(DisconnectStateFile).Trim();
			string s;
			try
			{
				s = Encoding.UTF8.GetString(Convert.FromBase64String(text));
			}
			catch
			{
				s = text;
			}
			if (DateTime.TryParse(s, null, DateTimeStyles.RoundtripKind, out var result))
			{
				if ((DateTime.Now - result).TotalHours < 24.0)
				{
					_disconnectedSince = result;
					_lastKnownConnected = false;
					_logger.LogWarning("恢复断连时间戳: {Time}（已断连 {Min:F1}min）", result, (DateTime.Now - result).TotalMinutes);
				}
				else
				{
					_logger.LogInformation("断连持久化文件已过期（>24h），忽略");
					File.Delete(DisconnectStateFile);
				}
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "读取断连持久化文件失败（非致命）");
		}
	}

	private void CheckGuardianRestartBomb()
	{
		try
		{
			if (_config.ShutdownOnDisconnectMinutes <= 0)
			{
				if (File.Exists(GuardianKillCountFile))
				{
					try
					{
						File.Delete(GuardianKillCountFile);
						return;
					}
					catch
					{
						return;
					}
				}
				return;
			}
			bool hasValue = _disconnectedSince.HasValue;
			int num = 0;
			DateTime value = DateTime.Now;
			if (File.Exists(GuardianKillCountFile))
			{
				string text = File.ReadAllText(GuardianKillCountFile).Trim();
				string text2;
				try
				{
					text2 = Encoding.UTF8.GetString(Convert.FromBase64String(text));
				}
				catch
				{
					text2 = text;
				}
				string[] array = text2.Split('|');
				if (array.Length == 2 && int.TryParse(array[0], out var result) && DateTime.TryParse(array[1], null, DateTimeStyles.RoundtripKind, out var result2) && (DateTime.Now - result2).TotalMinutes <= 10.0)
				{
					num = result;
					value = result2;
				}
			}
			if (hasValue)
			{
				num++;
				_logger.LogWarning("Guardian 在断连期间第 {N} 次被杀并重启（窗口 {Win}min，阈值 {Thr}次）", num, 10, 3);
				string s = $"{num}|{value:O}";
				File.WriteAllText(GuardianKillCountFile, Convert.ToBase64String(Encoding.UTF8.GetBytes(s)));
				if (num >= 3)
				{
					_logger.LogWarning("Guardian 重启炸弹触发！断连期间被杀 {N} 次，立即执行关机", num);
					_shutdownInitiated = true;
					_shutdownInitiatedTime = DateTime.Now;
					_shutdownTimeoutSeconds = 45;
					try
					{
						File.Delete(GuardianKillCountFile);
					}
					catch
					{
					}
					RunCommand("shutdown.exe", "/s /t 30 /c \"系统保护：检测到异常操作，系统将在30秒后关机\"");
				}
			}
			else if (File.Exists(GuardianKillCountFile))
			{
				File.Delete(GuardianKillCountFile);
				_logger.LogInformation("Guardian 正常重启（非断连状态），清除重启炸弹计数");
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "CheckGuardianRestartBomb 异常（非致命）");
		}
	}

	private void ShowMessageToUser(string title, string message)
	{
		try
		{
			List<uint> allActiveUserSessions = GetAllActiveUserSessions();
			if (allActiveUserSessions.Count == 0)
			{
				uint num = WTSGetActiveConsoleSessionId();
				if (num != uint.MaxValue)
				{
					allActiveUserSessions.Add(num);
				}
			}
			foreach (uint item in allActiveUserSessions)
			{
				WTSSendMessageW(IntPtr.Zero, (int)item, title, title.Length * 2, message, message.Length * 2, 262192u, 0u, out var _, bWait: false);
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "WTSSendMessage 失败");
		}
	}

	private int RunCommand(string fileName, string arguments)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = fileName,
				Arguments = arguments,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			process?.WaitForExit(15000);
			return process?.ExitCode ?? (-1);
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "运行命令失败: {FileName} {Args}", fileName, arguments);
			return -1;
		}
	}

	private bool? QueryTaskEnabledViaCom(string taskPath)
	{
		object obj = null;
		object obj2 = null;
		object obj3 = null;
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				return null;
			}
			obj = Activator.CreateInstance(typeFromProgID);
			if (obj == null)
			{
				return null;
			}
			typeFromProgID.InvokeMember("Connect", BindingFlags.InvokeMethod, null, obj, null);
			int num = taskPath.LastIndexOf('\\');
			string text = ((num > 0) ? taskPath.Substring(0, num) : "\\");
			string text2 = ((num >= 0) ? taskPath.Substring(num + 1) : taskPath);
			obj2 = typeFromProgID.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, obj, new object[1] { text });
			if (obj2 == null)
			{
				return null;
			}
			obj3 = obj2.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, obj2, new object[1] { text2 });
			if (obj3 == null)
			{
				return null;
			}
			if (obj3.GetType().InvokeMember("Enabled", BindingFlags.GetProperty, null, obj3, null) is bool value)
			{
				return value;
			}
			return null;
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "通过 COM 查询计划任务 [{TaskPath}] 状态异常", taskPath);
			return null;
		}
		finally
		{
			if (obj3 != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj3);
				}
				catch
				{
				}
			}
			if (obj2 != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj2);
				}
				catch
				{
				}
			}
			if (obj != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj);
				}
				catch
				{
				}
			}
		}
	}

	private bool EnsureTaskState(string taskName, bool enable, int maxAttempts = 2)
	{
		string text = (enable ? "/ENABLE" : "/DISABLE");
		for (int i = 1; i <= maxAttempts; i++)
		{
			int num = RunCommand("schtasks.exe", "/Change /TN \"" + taskName + "\" " + text);
			bool? flag = QueryTaskEnabledViaCom(taskName);
			if (flag.HasValue)
			{
				if (flag.Value == enable)
				{
					if (enable)
					{
						EnsureTriggersEnabledViaCom(taskName);
					}
					_logger.LogInformation("计划任务 [{Task}] 状态核实成功: {Status} (COM内存直读, 第 {Attempt} 次)", taskName, enable ? "已启用" : "已禁用", i);
					return true;
				}
			}
			else if (num == 0)
			{
				_logger.LogInformation("计划任务 [{Task}] 执行成功 (退出码 0，COM 回读不可用)", taskName);
				return true;
			}
			_logger.LogWarning("计划任务 [{Task}] 状态核实未达预期，准备重试 (第 {Attempt} 次, ChangeExitCode={ExitCode})", taskName, i, num);
			if (i < maxAttempts)
			{
				Thread.Sleep(300);
			}
		}
		return false;
	}

	private void EnsureTriggersEnabledViaCom(string taskPath)
	{
		object obj = null;
		object obj2 = null;
		object obj3 = null;
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				return;
			}
			obj = Activator.CreateInstance(typeFromProgID);
			if (obj == null)
			{
				return;
			}
			typeFromProgID.InvokeMember("Connect", BindingFlags.InvokeMethod, null, obj, null);
			int num = taskPath.LastIndexOf('\\');
			string text = ((num > 0) ? taskPath.Substring(0, num) : "\\");
			string text2 = ((num >= 0) ? taskPath.Substring(num + 1) : taskPath);
			obj2 = typeFromProgID.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, obj, new object[1] { text });
			if (obj2 == null)
			{
				return;
			}
			obj3 = obj2.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, obj2, new object[1] { text2 });
			if (obj3 == null)
			{
				return;
			}
			object obj4 = obj3.GetType().InvokeMember("Definition", BindingFlags.GetProperty, null, obj3, null);
			if (obj4 == null)
			{
				return;
			}
			object obj5 = obj4.GetType().InvokeMember("Triggers", BindingFlags.GetProperty, null, obj4, null);
			if (obj5 == null)
			{
				return;
			}
			int num2 = (int)obj5.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, obj5, null);
			bool flag = false;
			for (int i = 1; i <= num2; i++)
			{
				object obj6 = obj5.GetType().InvokeMember("Item", BindingFlags.GetProperty, null, obj5, new object[1] { i });
				if (obj6 != null)
				{
					object obj7 = obj6.GetType().InvokeMember("Enabled", BindingFlags.GetProperty, null, obj6, null);
					if (obj7 is bool && !(bool)obj7)
					{
						obj6.GetType().InvokeMember("Enabled", BindingFlags.SetProperty, null, obj6, new object[1] { true });
						flag = true;
					}
				}
			}
			if (flag)
			{
				obj2.GetType().InvokeMember("RegisterTaskDefinition", BindingFlags.InvokeMethod, null, obj2, new object[7]
				{
					text2,
					obj4,
					6,
					Type.Missing,
					Type.Missing,
					0,
					Type.Missing
				});
				_logger.LogInformation("计划任务 [{TaskPath}] 内部触发器已成功修复为启用状态", taskPath);
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "尝试通过 COM 修复计划任务 [{TaskPath}] 触发器状态异常", taskPath);
		}
		finally
		{
			if (obj3 != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj3);
				}
				catch
				{
				}
			}
			if (obj2 != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj2);
				}
				catch
				{
				}
			}
			if (obj != null)
			{
				try
				{
					Marshal.ReleaseComObject(obj);
				}
				catch
				{
				}
			}
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetNamedPipeClientProcessId(SafeHandle Pipe, out uint ClientProcessId);

	private bool IsAuthorizedIpcClient(PipeStream pipeServer)
	{
		try
		{
			if (!GetNamedPipeClientProcessId(pipeServer.SafePipeHandle, out var ClientProcessId))
			{
				_logger.LogWarning("IPC: 获取客户端 PID 失败 (err={Err})，拒绝该连接", Marshal.GetLastWin32Error());
				return false;
			}
			string text = null;
			try
			{
				using Process process = Process.GetProcessById((int)ClientProcessId);
				text = process.MainModule?.FileName;
			}
			catch (Exception exception)
			{
				_logger.LogWarning(exception, "IPC: 查询客户端进程 (PID={Pid}) 路径失败，拒绝该连接", ClientProcessId);
				return false;
			}
			string studentExePath = _config.StudentExePath;
			if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(studentExePath))
			{
				_logger.LogWarning("IPC: 客户端路径或配置路径为空，拒绝该连接 (PID={Pid})", ClientProcessId);
				return false;
			}
			bool flag = string.Equals(Path.GetFullPath(text), Path.GetFullPath(studentExePath), StringComparison.OrdinalIgnoreCase);
			if (!flag)
			{
				_logger.LogWarning("IPC: 拒绝非法客户端连接！PID={Pid} 实际路径={Actual}，期望路径={Expected}", ClientProcessId, text, studentExePath);
			}
			return flag;
		}
		catch (Exception exception2)
		{
			_logger.LogWarning(exception2, "IPC: 校验客户端身份时发生异常，拒绝该连接");
			return false;
		}
	}

	private async Task ListenForIpcCommands(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				PipeSecurity pipeSecurity = new PipeSecurity();
				pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
				pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
				using NamedPipeServerStream pipeServer = NamedPipeServerStreamAcl.Create("StudentGuardian_IPC", PipeDirection.InOut, -1, PipeTransmissionMode.Message, PipeOptions.Asynchronous, 0, 0, pipeSecurity);
				_logger.LogDebug("等待 IPC 连接...");
				await pipeServer.WaitForConnectionAsync(ct);
				if (!IsAuthorizedIpcClient(pipeServer))
				{
					try
					{
						pipeServer.Disconnect();
					}
					catch
					{
					}
					continue;
				}
				using StreamReader reader = new StreamReader(pipeServer);
				using StreamWriter writer = new StreamWriter(pipeServer)
				{
					AutoFlush = true
				};
				string text = await reader.ReadLineAsync(ct);
				string text2 = text?.Trim().ToUpperInvariant();
				switch (text2)
				{
				case null:
					if (!(text2 == "STATUS"))
					{
						if (text2 == "GET_COUNTDOWN")
						{
							if (_shutdownInitiated)
							{
								await writer.WriteLineAsync("SHUTDOWN_INITIATED");
								break;
							}
							if (!_disconnectedSince.HasValue || _lastKnownConnected || _config.ShutdownOnDisconnectMinutes <= 0 || _shutdownPaused)
							{
								await writer.WriteLineAsync("NO_COUNTDOWN");
								break;
							}
							int num = (int)(DateTime.Now - _disconnectedSince.Value).TotalSeconds;
							int num2 = _config.ShutdownOnDisconnectMinutes * 60;
							int value = Math.Max(0, num2 - num);
							await writer.WriteLineAsync($"COUNTDOWN|{value}|{num2}");
							break;
						}
						string text3 = text2;
						if (text3 == null || !text3.StartsWith("SET_DISCONNECT_SHUTDOWN|"))
						{
							if (!(text2 == "PAUSE_SHUTDOWN"))
							{
								if (text2 == "RESUME_SHUTDOWN")
								{
									_warningShown = false;
									if (_lastKnownConnected)
									{
										_disconnectedSince = null;
										_connectedSince.GetValueOrDefault();
										if (!_connectedSince.HasValue)
										{
											DateTime now = DateTime.Now;
											_connectedSince = now;
										}
										ClearDisconnectState();
									}
									else if (_disconnectedSince.HasValue)
									{
										_disconnectedSince = DateTime.Now;
										PersistDisconnectState();
									}
									if (_shutdownInitiated)
									{
										try
										{
											RunCommand("shutdown.exe", "/a");
										}
										catch
										{
										}
										_shutdownInitiated = false;
										_shutdownInitiatedTime = null;
										_logger.LogWarning("IPC: 恢复时检测到已发起关机，已尝试 shutdown /a 中止");
									}
									_shutdownPaused = false;
									_logger.LogInformation("IPC: 掉线关机已恢复，断连计时已重置（防止恢复瞬间误触发关机）");
									await writer.WriteLineAsync("OK");
									break;
								}
								string text4 = text2;
								if (text4 == null || !text4.StartsWith("TEACHER_ENDPOINT|"))
								{
									switch (text2)
									{
									case "DISMISS_SAS":
										try
										{
											int num3 = 0;
											Process[] processesByName = Process.GetProcessesByName("LogonUI");
											foreach (Process process in processesByName)
											{
												try
												{
													process.Kill();
													num3++;
												}
												catch
												{
												}
												process.Dispose();
											}
											_logger.LogInformation("IPC: DISMISS_SAS — 已终止 {Count} 个 LogonUI 进程", num3);
											await writer.WriteLineAsync((num3 > 0) ? "OK" : "OK_NOTFOUND");
											Task.Run(delegate
											{
												DismissWinlogonErrorDialog();
											});
										}
										catch (Exception exception3)
										{
											_logger.LogWarning(exception3, "IPC: DISMISS_SAS — 处理失败");
											await writer.WriteLineAsync("ERROR");
										}
										break;
									case "ENABLE_HEALTH_CHECK":
										try
										{
											if (EnsureTaskState("\\Microsoft\\Windows\\Application Experience\\StartupAppTask", enable: true))
											{
												_logger.LogInformation("IPC: ENABLE_HEALTH_CHECK — 已成功启用并核实 StartupAppTask 巡检计划任务");
												await writer.WriteLineAsync("OK");
											}
											else
											{
												_logger.LogWarning("IPC: ENABLE_HEALTH_CHECK — 启用并核实失败");
												await writer.WriteLineAsync("FAIL_VERIFY");
											}
										}
										catch (Exception exception2)
										{
											_logger.LogWarning(exception2, "IPC: ENABLE_HEALTH_CHECK — 启用异常");
											await writer.WriteLineAsync("ERROR");
										}
										break;
									case "DISABLE_HEALTH_CHECK":
										try
										{
											if (EnsureTaskState("\\Microsoft\\Windows\\Application Experience\\StartupAppTask", enable: false))
											{
												_logger.LogInformation("IPC: DISABLE_HEALTH_CHECK — 已成功禁用并核实 StartupAppTask 巡检计划任务");
												await writer.WriteLineAsync("OK");
											}
											else
											{
												_logger.LogWarning("IPC: DISABLE_HEALTH_CHECK — 禁用并核实失败");
												await writer.WriteLineAsync("FAIL_VERIFY");
											}
										}
										catch (Exception exception)
										{
											_logger.LogWarning(exception, "IPC: DISABLE_HEALTH_CHECK — 禁用异常");
											await writer.WriteLineAsync("ERROR");
										}
										break;
									default:
										_logger.LogWarning("IPC: 未知命令 {Cmd}", text);
										await writer.WriteLineAsync("UNKNOWN_COMMAND");
										break;
									}
								}
								else
								{
									string[] array = text4.Split('|');
									if (array.Length >= 3)
									{
										int.TryParse(array[2], out var result);
										string channel = ((array.Length >= 4) ? array[3] : null);
										_teacherClient.UpdateLastKnownTeacher(array[1], result, channel);
									}
									await writer.WriteLineAsync("OK");
								}
								break;
							}
							_shutdownPaused = true;
							if (_shutdownInitiated)
							{
								try
								{
									RunCommand("shutdown.exe", "/a");
								}
								catch
								{
								}
								_shutdownInitiated = false;
								_shutdownInitiatedTime = null;
								_logger.LogWarning("IPC: 暂停时检测到已发起关机，已尝试中止");
							}
							_logger.LogInformation("IPC: 掉线关机已暂停（学生端请求）");
							await writer.WriteLineAsync("OK");
							break;
						}
						try
						{
							string[] array2 = text3.Split('|');
							if (array2.Length >= 3 && int.TryParse(array2[1], out var result2) && int.TryParse(array2[2], out var result3))
							{
								_config.ShutdownOnDisconnectMinutes = result2;
								_config.DisconnectWarningMinutes = result3;
								_shutdownInitiated = false;
								_shutdownInitiatedTime = null;
								_warningShown = false;
								if (result2 > 0)
								{
									_lastKnownConnected = true;
								}
								else
								{
									try
									{
										RunCommand("shutdown.exe", "/a");
									}
									catch
									{
									}
									ClearDisconnectState();
								}
								if (_lastKnownConnected)
								{
									_disconnectedSince = null;
									_connectedSince.GetValueOrDefault();
									if (!_connectedSince.HasValue)
									{
										DateTime now = DateTime.Now;
										_connectedSince = now;
									}
									ClearDisconnectState();
									_logger.LogInformation("IPC: 收到新配置时学生端已连接，断连计时已重置");
								}
								_logger.LogInformation("IPC: 掉线关机配置已更新: 关机={ShutdownMin}分钟, 警告={WarningMin}分钟", result2, result3);
							}
							await writer.WriteLineAsync("OK");
						}
						catch (Exception exception4)
						{
							_logger.LogError(exception4, "IPC: 解析掉线关机配置失败");
							await writer.WriteLineAsync("ERROR");
						}
					}
					else
					{
						string value2 = (IsStudentProcessRunning() ? "AGENT_RUNNING" : "AGENT_STOPPED");
						await writer.WriteLineAsync($"{value2}|RESTARTS={_consecutiveRestarts}|GRACEFUL={_gracefulExitReceived}|GUARDIAN=ACTIVE");
					}
					break;
				case "GRACEFUL_EXIT":
					_logger.LogInformation("IPC: 收到优雅退出信号");
					_gracefulExitReceived = true;
					await writer.WriteLineAsync("OK");
					break;
				case "GUARDIAN_RESUME":
					_logger.LogInformation("IPC: 收到恢复守护信号");
					_gracefulExitReceived = false;
					CleanGracefulExitSignalFile();
					await writer.WriteLineAsync("OK");
					break;
				case "HEARTBEAT":
					_lastAgentHeartbeat = DateTime.Now;
					await writer.WriteLineAsync("OK");
					break;
				default:
					if (text2.StartsWith("HEARTBEAT|"))
					{
						_lastAgentHeartbeat = DateTime.Now;
						if (text2.Contains("|DISCONNECTED"))
						{
							if (_lastKnownConnected)
							{
								_lastKnownConnected = false;
								_connectedSince = null;
								_disconnectedSince.GetValueOrDefault();
								if (!_disconnectedSince.HasValue)
								{
									DateTime now = DateTime.Now;
									_disconnectedSince = now;
								}
								PersistDisconnectState();
								_logger.LogInformation("心跳报告：学生端未连接教师端，断连计时开始");
							}
						}
						else
						{
							if (!_lastKnownConnected)
							{
								_logger.LogInformation("心跳报告：学生端已连接教师端，等待持续连接 {Sec}s 后清除断连计时器", 60);
								_connectedSince.GetValueOrDefault();
								if (!_connectedSince.HasValue)
								{
									DateTime now = DateTime.Now;
									_connectedSince = now;
								}
							}
							_lastKnownConnected = true;
							_connectedSince.GetValueOrDefault();
							if (!_connectedSince.HasValue)
							{
								DateTime now = DateTime.Now;
								_connectedSince = now;
							}
							double totalSeconds = (DateTime.Now - _connectedSince.Value).TotalSeconds;
							if (totalSeconds >= 60.0)
							{
								if (_disconnectedSince.HasValue)
								{
									_logger.LogInformation("已持续连接 {Sec}s（≥{Min}s），重置断连计时器（原断连时长 {DisconnMin:F1}min）", (int)totalSeconds, 60, (DateTime.Now - _disconnectedSince.Value).TotalMinutes);
								}
								_disconnectedSince = null;
								_shutdownInitiated = false;
								_warningShown = false;
								ClearDisconnectState();
							}
						}
						await writer.WriteLineAsync("OK");
						break;
					}
					goto case null;
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (UnauthorizedAccessException exception5)
			{
				_logger.LogError(exception5, "IPC 管道权限被拒绝，可能存在残留管道实例。等待 5 秒后重试...");
				await Task.Delay(5000, ct);
			}
			catch (IOException ex2) when (ex2.HResult == -2147024665)
			{
				_logger.LogWarning("IPC 管道忙，等待 3 秒后重试...");
				await Task.Delay(3000, ct);
			}
			catch (Exception exception6)
			{
				_logger.LogError(exception6, "IPC 管道异常");
				await Task.Delay(1000, ct);
			}
		}
	}

	private async Task ListenLegacyPipe(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			try
			{
				using NamedPipeServerStream pipeServer = new NamedPipeServerStream("StudentGuardian_GracefulExit", PipeDirection.InOut, 1, PipeTransmissionMode.Message, PipeOptions.Asynchronous);
				await pipeServer.WaitForConnectionAsync(ct);
				if (!IsAuthorizedIpcClient(pipeServer))
				{
					try
					{
						pipeServer.Disconnect();
					}
					catch
					{
					}
					continue;
				}
				using StreamReader reader = new StreamReader(pipeServer);
				string text = await reader.ReadLineAsync(ct);
				if (text == "GRACEFUL_EXIT")
				{
					_logger.LogInformation("Legacy IPC: 收到优雅退出信号");
					_gracefulExitReceived = true;
				}
				else if (text == "GUARDIAN_RESUME")
				{
					_gracefulExitReceived = false;
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch
			{
				await Task.Delay(3000, ct);
			}
		}
	}

	private void CheckGracefulExitSignalFile()
	{
		try
		{
			if (!string.IsNullOrEmpty(_config.GracefulShutdownSignalFile) && File.Exists(_config.GracefulShutdownSignalFile))
			{
				_logger.LogInformation("检测到优雅退出信号文件: {File}", _config.GracefulShutdownSignalFile);
				_gracefulExitReceived = true;
			}
		}
		catch
		{
		}
	}

	private void CleanGracefulExitSignalFile()
	{
		try
		{
			if (!string.IsNullOrEmpty(_config.GracefulShutdownSignalFile) && File.Exists(_config.GracefulShutdownSignalFile))
			{
				File.Delete(_config.GracefulShutdownSignalFile);
			}
		}
		catch
		{
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint OpenDesktop(string lpszDesktop, uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetThreadDesktop(nint hDesktop);

	[DllImport("user32.dll")]
	private static extern nint GetThreadDesktop(uint dwThreadId);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseDesktop(nint hDesktop);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

	private void DismissWinlogonErrorDialog()
	{
		Thread.Sleep(350);
		nint num = IntPtr.Zero;
		nint num2 = IntPtr.Zero;
		try
		{
			num2 = OpenDesktop("Winlogon", 0u, fInherit: false, 129u);
			if (num2 == IntPtr.Zero)
			{
				_logger.LogWarning("DismissWinlogon: OpenDesktop('Winlogon') 失败, err={E}", Marshal.GetLastWin32Error());
				return;
			}
			num = GetThreadDesktop(GetCurrentThreadId());
			if (!SetThreadDesktop(num2))
			{
				_logger.LogWarning("DismissWinlogon: SetThreadDesktop 失败, err={E}", Marshal.GetLastWin32Error());
			}
			else
			{
				keybd_event(13, 0, 0u, UIntPtr.Zero);
				keybd_event(13, 0, 2u, UIntPtr.Zero);
				_logger.LogInformation("DismissWinlogon: Enter 键已发送至 Winlogon 桌面");
			}
		}
		catch (Exception exception)
		{
			_logger.LogWarning(exception, "DismissWinlogon: 异常");
		}
		finally
		{
			if (num != IntPtr.Zero)
			{
				SetThreadDesktop(num);
			}
			if (num2 != IntPtr.Zero)
			{
				CloseDesktop(num2);
			}
		}
	}

	[DllImport("kernel32.dll")]
	private static extern uint WTSGetActiveConsoleSessionId();

	[DllImport("wtsapi32.dll", SetLastError = true)]
	private static extern bool WTSQueryUserToken(uint sessionId, out nint phToken);

	[DllImport("wtsapi32.dll", SetLastError = true)]
	private static extern bool WTSEnumerateSessions(nint hServer, int reserved, int version, out nint ppSessionInfo, out int pCount);

	[DllImport("wtsapi32.dll")]
	private static extern void WTSFreeMemory(nint pMemory);

	[DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool WTSSendMessageW(nint hServer, int sessionId, string pTitle, int titleLength, string pMessage, int messageLength, uint style, uint timeout, out uint pResponse, bool bWait);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateProcessAsUser(nint hToken, string? lpApplicationName, string? lpCommandLine, nint lpProcessAttributes, nint lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, nint lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool DuplicateTokenEx(nint hExistingToken, uint dwDesiredAccess, nint lpTokenAttributes, int impersonationLevel, int tokenType, out nint phNewToken);

	[DllImport("userenv.dll", SetLastError = true)]
	private static extern bool CreateEnvironmentBlock(out nint lpEnvironment, nint hToken, bool bInherit);

	[DllImport("userenv.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DestroyEnvironmentBlock(nint lpEnvironment);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint hObject);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string StringSecurityDescriptor, uint StringSDRevision, out nint SecurityDescriptor, out uint SecurityDescriptorSize);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetSecurityDescriptorDacl(nint pSecurityDescriptor, out bool bDaclPresent, out nint pDacl, out bool bDaclDefaulted);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern uint SetSecurityInfo(nint handle, int ObjectType, uint SecurityInfo, nint psidOwner, nint psidGroup, nint pDacl, nint pSacl);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint hMem);

	private void ProtectCurrentProcess()
	{
		try
		{
			if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(D;;0x1;;;WD)(A;;GA;;;SY)(A;;GA;;;BA)", 1u, out var SecurityDescriptor, out var _))
			{
				return;
			}
			try
			{
				if (GetSecurityDescriptorDacl(SecurityDescriptor, out var bDaclPresent, out var pDacl, out var _) && bDaclPresent)
				{
					SetSecurityInfo(GetCurrentProcess(), 6, 4u, IntPtr.Zero, IntPtr.Zero, pDacl, IntPtr.Zero);
					_logger.LogInformation("Guardian 进程 DACL 保护已启用");
				}
			}
			finally
			{
				LocalFree(SecurityDescriptor);
			}
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "设置 Guardian 进程 DACL 保护失败");
		}
	}
}
