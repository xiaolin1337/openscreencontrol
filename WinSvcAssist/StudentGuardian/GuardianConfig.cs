using System;
using System.IO;

namespace StudentGuardian;

public class GuardianConfig
{
	public string StudentExePath { get; set; } = string.Empty;

	public string StudentProcessName { get; set; } = "StudentSession";

	public int CheckIntervalMs { get; set; } = 3000;

	public int RestartDelayMs { get; set; } = 200;

	public int MaxConsecutiveRestarts { get; set; } = 5;

	public int CooldownPeriodMs { get; set; } = 60000;

	public string GracefulShutdownSignalFile { get; set; } = string.Empty;

	public bool Enabled { get; set; } = true;

	public int DisconnectWarningMinutes { get; set; }

	public int ShutdownOnDisconnectMinutes { get; set; }

	public static string ConfigFilePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

	public static GuardianConfig Load()
	{
		GuardianConfig guardianConfig = new GuardianConfig();
		guardianConfig.AutoDetectStudentPath();
		return guardianConfig;
	}

	public void Save()
	{
	}

	public void AutoDetectStudentPath()
	{
		string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
		if (string.IsNullOrEmpty(GracefulShutdownSignalFile))
		{
			GracefulShutdownSignalFile = Path.Combine(baseDirectory, ".student_graceful_exit");
		}
		if (!string.IsNullOrEmpty(StudentExePath) && File.Exists(StudentExePath))
		{
			return;
		}
		string text = Path.Combine(baseDirectory, "StudentSession.exe");
		if (File.Exists(text))
		{
			StudentExePath = text;
			return;
		}
		DirectoryInfo parent = Directory.GetParent(baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
		string text2 = Path.Combine(parent?.FullName ?? baseDirectory, "Student", "StudentSession.exe");
		if (File.Exists(text2))
		{
			StudentExePath = text2;
			return;
		}
		string text3 = Path.Combine(parent?.FullName ?? baseDirectory, "StudentSession.exe");
		if (File.Exists(text3))
		{
			StudentExePath = text3;
		}
	}
}
