using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using Shared.Utilities;

namespace StudentAgent.Services;

public static class GuardianNotifier
{
	private const string PipeName = "StudentGuardian_IPC";

	private const string LegacyPipeName = "StudentGuardian_GracefulExit";

	private const string ServiceName = "WinSvcAssist";

	private const string GuardianProcessName = "WinSvcAssist";

	private static Timer? _heartbeatTimer;

	private static readonly SemaphoreSlim _ipcLock = new SemaphoreSlim(1, 1);

	public static bool IsConnectedToTeacher { get; set; }

	public static bool IsConnectedToCloud { get; set; }

	public static bool IsTeacherOnline { get; set; }

	public static void NotifyGracefulExit()
	{
		StopHeartbeat();
		try
		{
			string text = SendIpcCommand("GRACEFUL_EXIT");
			SimpleLogger.Info("[Guardian] 优雅退出信号已发送 (回复: " + text + ")");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[Guardian] IPC 通知失败: " + ex.Message);
			try
			{
				SendLegacyPipeMessage("GRACEFUL_EXIT");
			}
			catch
			{
			}
		}
		try
		{
			File.WriteAllText(GetSignalFilePath(), $"GRACEFUL_EXIT|{DateTime.Now:O}");
		}
		catch
		{
		}
	}

	public static void NotifyResumeGuarding()
	{
		try
		{
			string signalFilePath = GetSignalFilePath();
			if (File.Exists(signalFilePath))
			{
				File.Delete(signalFilePath);
			}
			string text = SendIpcCommand("GUARDIAN_RESUME");
			SimpleLogger.Info("[Guardian] 恢复守护信号已发送 (回复: " + text + ")");
		}
		catch
		{
			try
			{
				SendLegacyPipeMessage("GUARDIAN_RESUME");
			}
			catch
			{
			}
		}
		StartHeartbeat();
	}

	public static void SendHeartbeat()
	{
		try
		{
			string text = ((IsConnectedToTeacher || (IsConnectedToCloud && !IsTeacherOnline)) ? "CONNECTED" : "DISCONNECTED");
			SendIpcCommand("HEARTBEAT|" + text);
		}
		catch
		{
		}
	}

	public static string QueryStatus()
	{
		try
		{
			return SendIpcCommand("STATUS");
		}
		catch (Exception ex)
		{
			return "UNREACHABLE|" + ex.Message;
		}
	}

	public static void StartHeartbeat()
	{
		_heartbeatTimer?.Dispose();
		_heartbeatTimer = new Timer(delegate
		{
			SendHeartbeat();
		}, null, 30000, 30000);
	}

	public static void StopHeartbeat()
	{
		_heartbeatTimer?.Dispose();
		_heartbeatTimer = null;
	}

	public static void PauseShutdown()
	{
		try
		{
			SendIpcCommand("PAUSE_SHUTDOWN");
		}
		catch
		{
		}
	}

	public static void ResumeShutdown()
	{
		try
		{
			SendIpcCommand("RESUME_SHUTDOWN");
		}
		catch
		{
		}
	}

	public static void NotifyTeacherEndpoint(string? host, int port, string? channel)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return;
		}
		try
		{
			SendIpcCommand($"TEACHER_ENDPOINT|{host.Trim()}|{port}|{channel ?? string.Empty}");
		}
		catch
		{
		}
	}

	public static (bool active, int remainingSeconds, bool shutdownInitiated) GetCountdownStatus()
	{
		try
		{
			string text = SendIpcCommand("GET_COUNTDOWN");
			if (text == "SHUTDOWN_INITIATED")
			{
				return (active: false, remainingSeconds: 0, shutdownInitiated: true);
			}
			if (text.StartsWith("COUNTDOWN|"))
			{
				string[] array = text.Split('|');
				if (array.Length >= 2 && int.TryParse(array[1], out var result))
				{
					return (active: true, remainingSeconds: result, shutdownInitiated: false);
				}
			}
		}
		catch
		{
		}
		return (active: false, remainingSeconds: 0, shutdownInitiated: false);
	}

	private static string SendIpcCommand(string command)
	{
		_ipcLock.Wait();
		try
		{
			for (int i = 1; i <= 3; i++)
			{
				try
				{
					using NamedPipeClientStream namedPipeClientStream = new NamedPipeClientStream(".", "StudentGuardian_IPC", PipeDirection.InOut);
					namedPipeClientStream.Connect(2000);
					namedPipeClientStream.ReadMode = PipeTransmissionMode.Message;
					using StreamWriter streamWriter = new StreamWriter(namedPipeClientStream)
					{
						AutoFlush = true
					};
					using StreamReader streamReader = new StreamReader(namedPipeClientStream);
					streamWriter.WriteLine(command);
					return streamReader.ReadLine() ?? "NO_REPLY";
				}
				catch (Exception) when (i < 3)
				{
					Thread.Sleep(200);
				}
			}
			throw new System.TimeoutException($"IPC 命令 {command} 在重试 {3} 次后仍未能连通守护服务");
		}
		finally
		{
			_ipcLock.Release();
		}
	}

	public static void SendIpcCommandSafe(string command)
	{
		try
		{
			string value = SendIpcCommand(command);
			SimpleLogger.Info($"[Guardian] IPC 命令已发送: {command} (回复: {value})");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn($"[Guardian] IPC 命令发送失败: {command} ({ex.Message})");
		}
	}

	private static void SendLegacyPipeMessage(string message)
	{
		using NamedPipeClientStream namedPipeClientStream = new NamedPipeClientStream(".", "StudentGuardian_GracefulExit", PipeDirection.InOut);
		namedPipeClientStream.Connect(2000);
		using StreamWriter streamWriter = new StreamWriter(namedPipeClientStream)
		{
			AutoFlush = true
		};
		streamWriter.WriteLine(message);
	}

	public static void EnsureGuardianRunning()
	{
		try
		{
			Process[] processesByName = Process.GetProcessesByName("WinSvcAssist");
			if (processesByName.Length != 0)
			{
				Process[] array = processesByName;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Dispose();
				}
			}
			else
			{
				if (TryStartGuardianService())
				{
					return;
				}
				string text = FindGuardianExecutable();
				if (text == null || !TryAutoRegisterService(text))
				{
					if (text != null)
					{
						TryStartGuardianDetached(text);
					}
					else
					{
						SimpleLogger.Warn("[Guardian] 未找到守护进程可执行文件，守护功能未启用");
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[Guardian] 确保守护进程运行失败: " + ex.Message);
		}
	}

	private static bool TryStartGuardianService()
	{
		try
		{
			using ServiceController serviceController = new ServiceController("WinSvcAssist");
			if (serviceController.Status == ServiceControllerStatus.Running)
			{
				return true;
			}
			if (serviceController.Status == ServiceControllerStatus.Stopped || serviceController.Status == ServiceControllerStatus.Paused)
			{
				serviceController.Start();
				SimpleLogger.Info("[Guardian] 已启动守护 Windows 服务");
				return true;
			}
		}
		catch (InvalidOperationException)
		{
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[Guardian] 启动服务失败: " + ex2.Message);
		}
		return false;
	}

	private static string? FindGuardianExecutable()
	{
		string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
		List<string> list = new List<string>
		{
			Path.Combine(baseDirectory, "WinSvcAssist.exe"),
			Path.Combine(baseDirectory, "Runtime", "WinSvcAssist.exe")
		};
		string text = baseDirectory;
		for (int i = 0; i < 5; i++)
		{
			text = Directory.GetParent(text)?.FullName;
			if (text == null)
			{
				break;
			}
			list.Add(Path.Combine(text, "StudentGuardian", "bin", "Debug", "net8.0-windows", "win-x64", "WinSvcAssist.exe"));
		}
		string? text2 = list.FirstOrDefault(File.Exists);
		if (text2 == null)
		{
			SimpleLogger.Warn("[Guardian] 搜索路径: " + string.Join(", ", list));
		}
		return text2;
	}

	private static bool TryAutoRegisterService(string guardianPath)
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			if (!new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator))
			{
				SimpleLogger.Info("[Guardian] 非管理员权限，跳过自动注册服务");
				return false;
			}
			string value = guardianPath.Replace("/", "\\");
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = "sc.exe",
				Arguments = $"create {"WinSvcAssist"} binPath= \"{value}\" start= auto DisplayName= \"Windows Service Assistant\"",
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			process?.WaitForExit(10000);
			if (process == null || process.ExitCode != 0)
			{
				SimpleLogger.Warn($"[Guardian] sc create 返回 {process?.ExitCode}");
				return false;
			}
			using Process process2 = Process.Start(new ProcessStartInfo
			{
				FileName = "sc.exe",
				Arguments = "failure WinSvcAssist reset= 86400 actions= restart/60000/restart/120000/restart/300000",
				UseShellExecute = false,
				CreateNoWindow = true
			});
			process2?.WaitForExit(5000);
			using Process process3 = Process.Start(new ProcessStartInfo
			{
				FileName = "sc.exe",
				Arguments = "start WinSvcAssist",
				UseShellExecute = false,
				CreateNoWindow = true
			});
			process3?.WaitForExit(10000);
			SimpleLogger.Info("[Guardian] 已自动注册并启动服务: " + guardianPath);
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[Guardian] 自动注册服务失败: " + ex.Message);
			return false;
		}
	}

	private static void TryStartGuardianDetached(string guardianPath)
	{
		try
		{
			string workingDirectory = Path.GetDirectoryName(guardianPath) ?? "";
			Process.Start(new ProcessStartInfo
			{
				FileName = "cmd.exe",
				Arguments = "/c start \"WinSvcAssist\" /MIN \"" + guardianPath + "\"",
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = workingDirectory
			});
			SimpleLogger.Info("[Guardian] 已启动独立守护进程: " + guardianPath);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[Guardian] 启动守护进程失败: " + ex.Message);
		}
	}

	private static string GetSignalFilePath()
	{
		return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".student_graceful_exit");
	}
}
