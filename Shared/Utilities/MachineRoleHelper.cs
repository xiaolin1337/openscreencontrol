using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace Shared.Utilities;

public static class MachineRoleHelper
{
	public const string RoleTeacher = "Teacher";

	public const string RoleStudent = "Student";

	private const string RegSubKey = "Software\\SmartClassroom";

	public const int BootAdaptationWindowSeconds = 90;

	public static string? GetConfiguredRole()
	{
		string text = null;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\SmartClassroom");
			text = registryKey?.GetValue("MachineRole")?.ToString()?.Trim();
		}
		catch
		{
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				using RegistryKey registryKey2 = Registry.Users;
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text2 in subKeyNames)
				{
					if (!text2.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || text2.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text2 + "\\Software\\SmartClassroom");
					string text3 = registryKey3?.GetValue("MachineRole")?.ToString()?.Trim();
					if (!string.IsNullOrWhiteSpace(text3))
					{
						text = text3;
						break;
					}
				}
			}
			catch
			{
			}
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				string classroomConfigPath = GetClassroomConfigPath();
				if (File.Exists(classroomConfigPath))
				{
					text = JObject.Parse(File.ReadAllText(classroomConfigPath))["MachineRole"]?.ToString()?.Trim();
				}
			}
			catch
			{
			}
		}
		if (string.Equals(text, "Teacher", StringComparison.OrdinalIgnoreCase))
		{
			return "Teacher";
		}
		if (string.Equals(text, "Student", StringComparison.OrdinalIgnoreCase))
		{
			return "Student";
		}
		return null;
	}

	public static string? GetConfiguredTeacherIP()
	{
		string text = null;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\SmartClassroom");
			text = registryKey?.GetValue("TeacherIP")?.ToString()?.Trim();
		}
		catch
		{
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				using RegistryKey registryKey2 = Registry.Users;
				string[] subKeyNames = registryKey2.GetSubKeyNames();
				foreach (string text2 in subKeyNames)
				{
					if (!text2.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || text2.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					using RegistryKey registryKey3 = registryKey2.OpenSubKey(text2 + "\\Software\\SmartClassroom");
					string text3 = registryKey3?.GetValue("TeacherIP")?.ToString()?.Trim();
					if (!string.IsNullOrWhiteSpace(text3))
					{
						text = text3;
						break;
					}
				}
			}
			catch
			{
			}
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				using RegistryKey registryKey4 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("Software\\SmartClassroom");
				text = registryKey4?.GetValue("TeacherIP")?.ToString()?.Trim();
				if (string.IsNullOrWhiteSpace(text))
				{
					using RegistryKey registryKey5 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey("Software\\SmartClassroom");
					text = registryKey5?.GetValue("TeacherIP")?.ToString()?.Trim();
				}
			}
			catch
			{
			}
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				string classroomConfigPath = GetClassroomConfigPath();
				if (File.Exists(classroomConfigPath))
				{
					text = JObject.Parse(File.ReadAllText(classroomConfigPath))["TeacherIP"]?.ToString()?.Trim();
				}
			}
			catch
			{
			}
		}
		return text;
	}

	public static void SetRole(string role, string? teacherIp = null, string? studentIp = null)
	{
		role = (string.Equals(role, "Teacher", StringComparison.OrdinalIgnoreCase) ? "Teacher" : "Student");
		bool value = false;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\SmartClassroom", writable: true);
			if (registryKey != null)
			{
				registryKey.SetValue("MachineRole", role, RegistryValueKind.String);
				if (!string.IsNullOrWhiteSpace(teacherIp))
				{
					registryKey.SetValue("TeacherIP", teacherIp.Trim(), RegistryValueKind.String);
				}
				if (!string.IsNullOrWhiteSpace(studentIp))
				{
					registryKey.SetValue("StudentIP", studentIp.Trim(), RegistryValueKind.String);
				}
				value = true;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[MachineRole] 写入 HKCU 异常 (" + ex.GetType().Name + "): " + ex.Message);
		}
		try
		{
			string classroomConfigPath = GetClassroomConfigPath();
			string directoryName = Path.GetDirectoryName(classroomConfigPath);
			if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			JObject jObject = new JObject();
			if (File.Exists(classroomConfigPath))
			{
				try
				{
					jObject = JObject.Parse(File.ReadAllText(classroomConfigPath));
				}
				catch
				{
				}
			}
			jObject["MachineRole"] = role;
			if (!string.IsNullOrWhiteSpace(teacherIp))
			{
				jObject["TeacherIP"] = teacherIp.Trim();
			}
			if (!string.IsNullOrWhiteSpace(studentIp))
			{
				jObject["StudentIP"] = studentIp.Trim();
			}
			File.WriteAllText(classroomConfigPath, jObject.ToString());
		}
		catch
		{
		}
		SimpleLogger.Info($"[MachineRole] 角色已持久化: {role}, TeacherIP: {teacherIp ?? "unchanged"}, StudentIP: {studentIp ?? "unchanged"} (HKCU: {value})");
	}

	public static void AuthorizeCurrentMachineAsTeacher(string? teacherIp = null, string? classroomId = null)
	{
		SetRole("Teacher", teacherIp);
	}

	public static string? GetHkcuRole()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\SmartClassroom");
			string a = registryKey?.GetValue("MachineRole")?.ToString()?.Trim();
			if (string.Equals(a, "Teacher", StringComparison.OrdinalIgnoreCase))
			{
				return "Teacher";
			}
			if (string.Equals(a, "Student", StringComparison.OrdinalIgnoreCase))
			{
				return "Student";
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey2 = Registry.Users;
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string text in subKeyNames)
			{
				if (!text.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || text.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(text + "\\Software\\SmartClassroom");
				string a2 = registryKey3?.GetValue("MachineRole")?.ToString()?.Trim();
				if (string.Equals(a2, "Teacher", StringComparison.OrdinalIgnoreCase))
				{
					return "Teacher";
				}
				if (string.Equals(a2, "Student", StringComparison.OrdinalIgnoreCase))
				{
					return "Student";
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static bool IsWithinBootWindow()
	{
		try
		{
			return Environment.TickCount64 < 90000;
		}
		catch
		{
			return false;
		}
	}

	public static string EnsureMachineRoleInitialized()
	{
		try
		{
			if (ClusterConfigHelper.IsCurrentMachineTeacher() || IsCurrentMachineAuthorizedHardware())
			{
				string text = NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true).FirstOrDefault()?.Address.ToString() ?? NetworkHelper.GetLocalIPAddress();
				if (!string.Equals(GetHkcuRole(), "Teacher", StringComparison.OrdinalIgnoreCase))
				{
					SimpleLogger.Info("[MachineRole] 硬件级自愈：本机物理硬件特征匹配教师机授权，自动修复固化为: Teacher (当前IP: " + text + ")");
					SetRole("Teacher", text);
				}
				return "Teacher";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[MachineRole] 检查硬件特征异常: " + ex.Message);
		}
		if (!IsWithinBootWindow() && string.Equals(GetConfiguredRole(), "Student", StringComparison.OrdinalIgnoreCase))
		{
			return "Student";
		}
		try
		{
			if (!string.Equals(GetHkcuRole(), "Student", StringComparison.OrdinalIgnoreCase))
			{
				SimpleLogger.Info("[MachineRole] 未命中教师机主板硬件码授权，角色固化为: Student");
				SetRole("Student");
			}
			return "Student";
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[MachineRole] 初始化机器角色异常: " + ex2.Message);
			return "Student";
		}
	}

	private static string GetClassroomConfigPath()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SmartClassroom", "classroom_config.json");
		if (!File.Exists(text))
		{
			DirectoryInfo parent = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
			if (parent != null)
			{
				string text2 = Path.Combine(parent.FullName, "classroom_config.json");
				if (File.Exists(text2))
				{
					return text2;
				}
			}
		}
		return text;
	}

	public static bool IsCurrentMachineAuthorizedHardware()
	{
		try
		{
			return ClusterConfigHelper.IsCurrentMachineTeacher();
		}
		catch
		{
		}
		return false;
	}

	public static string GetFastMachineId()
	{
		return MachineFingerprintHelper.GetMachineId();
	}
}
