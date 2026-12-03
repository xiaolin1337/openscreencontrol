using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared.Utilities;
using TeacherApp.Services;
using VMProtect;

namespace TeacherApp.Models;

public class TeacherConfig
{
	private static readonly byte[] AesKey = SHA256.HashData(Encoding.UTF8.GetBytes("SmartClassroom-License-Key-2026-Secret!"));

	private static readonly byte[] AesIv = SHA256.HashData(Encoding.UTF8.GetBytes("SmartClassroom-License-IV-2026-Init!"))[..16];

	private const string _machineSignaturePlain = "ScreenControl_Machine_Bound_v2";

	public string TeacherId { get; set; } = string.Empty;

	[JsonIgnore]
	public string TeacherName { get; set; } = "教师";

	public string CourseName { get; set; } = "默认课程";

	public List<string> LoadedClassNames { get; set; } = new List<string>();

	public string ChannelId { get; set; } = "01";

	[JsonProperty("ClassroomId")]
	private string? LegacyClassroomId
	{
		set
		{
			string text = value?.Trim();
			if (!string.IsNullOrEmpty(text) && text.Length <= 2 && int.TryParse(text, out var result) && result >= 1 && result <= 30)
			{
				ChannelId = result.ToString("D2");
			}
		}
	}

	public string ClassroomToken { get; set; } = "default-token";

	public int TcpPort { get; set; } = 52001;

	public int BroadcastPort { get; set; } = 52000;

	public int HeartbeatTimeoutSeconds { get; set; } = 15;

	public bool IsLoggingEnabled { get; set; }

	public string? AdvertiseAddress { get; set; }

	public string? AdvertiseInterfaceId { get; set; }

	public bool BindTcpToAdvertiseAddress { get; set; }

	public int TcpFallbackJpegQuality { get; set; } = 65;

	public int ThemeIndex { get; set; }

	public string ClassroomMode { get; set; } = "lenient";

	public bool WasClassInSession { get; set; }

	public bool EnableLoginGrouping { get; set; } = true;

	public bool DisableStudentWifi { get; set; } = true;

	public bool KeepStudentEthernetEnabled { get; set; } = true;

	public bool ShowAbsentStudents { get; set; }

	public bool RequireMinOnlineForReport { get; set; } = true;

	[JsonIgnore]
	public string LicenseKey { get; set; } = string.Empty;

	public string AuthorizedTeacherMac { get; set; } = string.Empty;

	public string LicenseKeyEncrypted { get; set; } = string.Empty;

	public string LicenseApiUrl { get; set; } = string.Empty;

	public string LicenseApiKey { get; set; } = "0QqoCVpGRo4Dc5Qhzd0lD7v55EkSOLWi6QeMoth8";

	public string LastOnlineVerify { get; set; } = string.Empty;

	public string LocalMachineSignature { get; set; } = string.Empty;

	public string LicenseExpiresAt { get; set; } = string.Empty;

	public string LicenseSchoolName { get; set; } = string.Empty;

	public int LicenseMaxDevices { get; set; }

	public int LicenseActivatedCount { get; set; }

	public int LicenseMaxStudents { get; set; }

	public bool MonitorStudentIdle { get; set; } = true;

	public string IdleDetectMode { get; set; } = "lenient";

	public bool SchemeBFewKeysCombineMouse { get; set; } = true;

	public int SchemeBFewKeysMouseThreshold { get; set; } = 5;

	public int IdlePenaltyDelayMinutes { get; set; } = 8;

	public int IdlePenaltyPoints { get; set; } = 5;

	public int IdlePenaltyIntervalMinutes { get; set; } = 5;

	public bool EnableIdleActiveTimeWindow { get; set; } = true;

	public string IdleActiveTimeRanges { get; set; } = "08:10-12:00, 13:00-16:30";

	public bool EnableIdleBreakTimeSkip { get; set; } = true;

	public string IdleBreakTimeRanges { get; set; } = "10:10-10:40, 15:00-15:10";

	public bool NotifyStudentScore { get; set; } = true;

	public int MouseFocusEdgeThreshold { get; set; } = 100;

	public int MouseFocusPercent { get; set; } = 70;

	public bool ShowMouseFocusOverlay { get; set; } = true;

	public bool EnableBroadcastAttentionCheck { get; set; }

	public int RemoteControlRefreshMs { get; set; } = 80;

	public int RemoteControlQuality { get; set; } = 60;

	public int BroadcastAttentionCheckMinMinutes { get; set; } = 8;

	public int BroadcastAttentionCheckMaxMinutes { get; set; } = 14;

	public int BroadcastAttentionCheckTimeoutSeconds { get; set; } = 15;

	public int BroadcastAttentionCheckRewardPoints { get; set; } = 2;

	public int BroadcastAttentionCheckPenaltyPoints { get; set; } = 3;

	public bool EnableExamAttentionCheck { get; set; } = true;

	public int ExamAttentionCheckIdleMinutes { get; set; } = 5;

	public int ExamAttentionCheckHighTrustMinutes { get; set; } = 15;

	public int ExamAttentionCheckTimeoutSeconds { get; set; } = 30;

	public int ExamAttentionCheckPenaltyPoints { get; set; } = 3;

	public int ExamAttentionCheckRewardPoints { get; set; } = 2;

	public int RandomCallScope { get; set; }

	public bool EnableClickFrequencyDetection { get; set; } = true;

	public int ClickFrequency20SecThreshold { get; set; } = 60;

	public int PeakClicksPerSecondThreshold { get; set; } = 6;

	public int ClickFrequency5SecThreshold { get; set; } = 15;

	public int ClickFrequencyWarningBufferSeconds { get; set; } = 10;

	public string IdleExcludeApps { get; set; } = string.Empty;

	public string IdleOnlyApps { get; set; } = string.Empty;

	public List<CachedDevice> CachedDevices { get; set; } = new List<CachedDevice>();

	public static string ConfigFilePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "teacher_config.json");

	public static TeacherConfig Load()
	{
		try
		{
			if (File.Exists(ConfigFilePath))
			{
				string text = File.ReadAllText(ConfigFilePath);
				TeacherConfig cfg = JsonConvert.DeserializeObject<TeacherConfig>(text) ?? new TeacherConfig();
				try
				{
					using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
					if (registryKey != null)
					{
						string text2 = registryKey.GetValue("InstallChannel")?.ToString();
						if (!string.IsNullOrWhiteSpace(text2))
						{
							cfg.ChannelId = text2.Trim();
						}
						string registryServerHost = GetRegistryServerHost();
						if (!string.IsNullOrWhiteSpace(registryServerHost))
						{
							string text3 = registryServerHost.Trim();
							if (!text3.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text3.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
							{
								cfg.LicenseApiUrl = ("http://" + text3).TrimEnd('/');
							}
							else
							{
								cfg.LicenseApiUrl = text3.TrimEnd('/');
							}
						}
					}
				}
				catch
				{
				}
				cfg.LicenseKey = DecryptLicenseKey(cfg.LicenseKeyEncrypted);
				string text4 = JObject.Parse(text)["LicenseKey"]?.ToString();
				if (!string.IsNullOrWhiteSpace(text4) && string.IsNullOrEmpty(cfg.LicenseKeyEncrypted))
				{
					cfg.LicenseKey = text4;
					cfg.LicenseKeyEncrypted = EncryptLicenseKey(text4);
					cfg.Save();
				}
				TeacherConfig teacherConfig = new TeacherConfig();
				if (cfg.LicenseApiUrl != null && cfg.LicenseApiUrl.Contains("aijsxy.com", StringComparison.OrdinalIgnoreCase))
				{
					cfg.LicenseApiUrl = string.Empty;
				}
				if (string.IsNullOrWhiteSpace(cfg.LicenseApiUrl))
				{
					cfg.LicenseApiUrl = teacherConfig.LicenseApiUrl;
				}
				if (string.IsNullOrWhiteSpace(cfg.LicenseApiKey))
				{
					cfg.LicenseApiKey = teacherConfig.LicenseApiKey;
				}
				if (cfg.LoadedClassNames.Count > 0 && !string.IsNullOrWhiteSpace(cfg.CourseName))
				{
					cfg.LoadedClassNames.RemoveAll((string c) => string.Equals(c, cfg.CourseName, StringComparison.OrdinalIgnoreCase) || c == "默认课程");
				}
				return cfg;
			}
		}
		catch
		{
		}
		TeacherConfig teacherConfig2 = new TeacherConfig();
		try
		{
			using RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
			if (registryKey2 != null)
			{
				string text5 = registryKey2.GetValue("InstallChannel")?.ToString();
				if (!string.IsNullOrWhiteSpace(text5))
				{
					teacherConfig2.ChannelId = text5.Trim();
				}
			}
			string registryServerHost2 = GetRegistryServerHost();
			if (!string.IsNullOrWhiteSpace(registryServerHost2))
			{
				string text6 = registryServerHost2.Trim();
				if (!text6.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text6.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				{
					teacherConfig2.LicenseApiUrl = ("http://" + text6).TrimEnd('/');
				}
				else
				{
					teacherConfig2.LicenseApiUrl = text6.TrimEnd('/');
				}
			}
		}
		catch
		{
		}
		return teacherConfig2;
	}

	private static string? GetRegistryServerHost()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
			string text = registryKey?.GetValue("ServerHost")?.ToString();
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text.Trim();
			}
			using RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("Software\\SmartClassroom");
			text = registryKey2?.GetValue("ServerHost")?.ToString();
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text.Trim();
			}
		}
		catch
		{
		}
		return null;
	}

	public void Save()
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(LicenseKey))
			{
				LicenseKeyEncrypted = EncryptLicenseKey(LicenseKey);
			}
			string contents = JsonConvert.SerializeObject(this, Formatting.Indented);
			File.WriteAllText(ConfigFilePath, contents);
		}
		catch
		{
		}
	}

	[BeginUltra]
	private static string EncryptLicenseKey(string plainText)
	{
		if (string.IsNullOrEmpty(plainText))
		{
			return string.Empty;
		}
		try
		{
			using Aes aes = Aes.Create();
			aes.Key = AesKey;
			aes.IV = AesIv;
			using ICryptoTransform cryptoTransform = aes.CreateEncryptor(aes.Key, aes.IV);
			byte[] bytes = Encoding.UTF8.GetBytes(plainText);
			return Convert.ToBase64String(cryptoTransform.TransformFinalBlock(bytes, 0, bytes.Length));
		}
		catch
		{
			return string.Empty;
		}
	}

	[BeginUltra]
	private static string DecryptLicenseKey(string encryptedBase64)
	{
		if (string.IsNullOrEmpty(encryptedBase64))
		{
			return string.Empty;
		}
		try
		{
			using Aes aes = Aes.Create();
			aes.Key = AesKey;
			aes.IV = AesIv;
			using ICryptoTransform cryptoTransform = aes.CreateDecryptor(aes.Key, aes.IV);
			byte[] array = Convert.FromBase64String(encryptedBase64);
			byte[] bytes = cryptoTransform.TransformFinalBlock(array, 0, array.Length);
			return Encoding.UTF8.GetString(bytes);
		}
		catch
		{
		}
		try
		{
			byte[] bytes2 = ProtectedData.Unprotect(Convert.FromBase64String(encryptedBase64), null, DataProtectionScope.LocalMachine);
			return Encoding.UTF8.GetString(bytes2);
		}
		catch
		{
		}
		return string.Empty;
	}

	[BeginVirtualization]
	public void RefreshMachineSignature()
	{
		try
		{
			string plainText = (string.IsNullOrWhiteSpace(AuthorizedTeacherMac) ? $"{"ScreenControl_Machine_Bound_v2"}|ID|{LicenseService.GetMachineId()}|{LicenseExpiresAt}" : $"{"ScreenControl_Machine_Bound_v2"}|MAC|{AuthorizedTeacherMac.Trim().ToUpperInvariant()}|{LicenseExpiresAt}");
			LocalMachineSignature = EncryptLicenseKey(plainText);
		}
		catch
		{
			LocalMachineSignature = string.Empty;
		}
	}

	[BeginVirtualization]
	public bool VerifyMachineSignature()
	{
		if (string.IsNullOrEmpty(LocalMachineSignature))
		{
			return false;
		}
		try
		{
			string text = DecryptLicenseKey(LocalMachineSignature);
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			string[] array = text.Split('|');
			if (array.Length >= 3 && array[1] == "MAC")
			{
				string text2 = ArpHelper.NormalizeMac(array[2])?.Replace("-", "");
				if (!string.IsNullOrEmpty(text2))
				{
					foreach (string allPhysicalMac in NetworkHelper.GetAllPhysicalMacs())
					{
						if (allPhysicalMac.Replace("-", "").ToUpperInvariant() == text2)
						{
							return true;
						}
					}
				}
				return false;
			}
			if (array.Length >= 3 && array[1] == "ID")
			{
				return string.Equals(array[2], LicenseService.GetMachineId(), StringComparison.OrdinalIgnoreCase);
			}
			if (text.Contains("ScreenControl_Machine_Bound"))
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
}
