using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace StudentGuardian;

internal static class HealthCheckRunner
{
	private const string ServiceName = "WinSvcAssist";

	private const string StudentProcessName = "StudentSession";

	private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ScreenControl", "Logs", "healthcheck.log");

	public static int Run()
	{
		try
		{
			if (IsGuardianRunning())
			{
				return 0;
			}
			TryStartGuardian();
			Thread.Sleep(TimeSpan.FromSeconds(15.0));
			if (IsGuardianRunning() || IsStudentRunning())
			{
				return 0;
			}
			WriteLog("Guardian and StudentSession are both unavailable; waiting 60 seconds before confirmation.");
			Thread.Sleep(TimeSpan.FromSeconds(60.0));
			if (IsGuardianRunning() || IsStudentRunning())
			{
				return 0;
			}
			WriteLog("Guardian and StudentSession remained unavailable after confirmation; restarting Windows.");
			Process.Start(new ProcessStartInfo
			{
				FileName = "shutdown.exe",
				Arguments = "/r /f /t 0 /d p:4:1 /c \"ScreenControl guardian and student process recovery failed\"",
				UseShellExecute = false,
				CreateNoWindow = true
			});
			return 0;
		}
		catch (Exception ex)
		{
			WriteLog("Health check failed safely: " + ex.Message);
			return 1;
		}
	}

	private static bool IsGuardianRunning()
	{
		using Process process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = "sc.exe",
				Arguments = "query \"WinSvcAssist\"",
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			}
		};
		process.Start();
		string text = process.StandardOutput.ReadToEnd();
		if (!process.WaitForExit(5000))
		{
			throw new TimeoutException("Timed out while querying WinSvcAssist.");
		}
		return process.ExitCode == 0 && text.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsStudentRunning()
	{
		return Process.GetProcessesByName("StudentSession").Any();
	}

	private static void TryStartGuardian()
	{
		using Process process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = "sc.exe",
				Arguments = "start \"WinSvcAssist\"",
				UseShellExecute = false,
				CreateNoWindow = true
			}
		};
		process.Start();
		process.WaitForExit(5000);
	}

	private static void WriteLog(string message)
	{
	}
}
