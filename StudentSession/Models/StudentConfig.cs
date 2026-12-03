using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Newtonsoft.Json;
using Shared.Utilities;

namespace StudentAgent.Models;

public class StudentConfig
{
	private static readonly byte[] _aesKey;

	private static readonly byte[] _aesIv;

	private static readonly object _saveLock;

	[JsonIgnore]
	public string StudentId { get; set; } = GenerateDefaultStudentId();

	public string StudentName { get; set; } = "未设置";

	public string ClassroomId { get; set; } = "classroom-001";

	public string TeacherServerAddress { get; set; } = string.Empty;

	public string LastConnectedTeacherAddress { get; set; } = string.Empty;

	[JsonIgnore]
	public int TeacherServerPort { get; set; } = 52001;

	[JsonIgnore]
	public int BroadcastPort { get; set; } = 52000;

	[JsonIgnore]
	public int HeartbeatIntervalMs { get; set; } = 3000;

	[JsonIgnore]
	public int DiscoveryIntervalMs { get; set; } = 5000;

	[JsonIgnore]
	public bool AllowManualExit { get; set; }

	[JsonIgnore]
	public bool RequireTeacherApprovalForExit { get; set; } = true;

	public string? LocalBindAddressForDiscovery { get; set; }

	public bool EnableDebugLog { get; set; }

	public bool DisableWifi { get; set; } = true;

	public bool KeepEthernetEnabled { get; set; } = true;

	public bool HasSyncedAdapterPolicy { get; set; }

	[JsonIgnore]
	public string InstallChannel { get; set; } = "01";

	[JsonIgnore]
	public string ServerHost { get; set; } = "10.104.4.252";

	static StudentConfig()
	{
		_saveLock = new object();
		byte[] bytes = Encoding.UTF8.GetBytes("D4E2F1A8C3B57910");
		using Rfc2898DeriveBytes rfc2898DeriveBytes = new Rfc2898DeriveBytes("SmartClassroom@StudentConfig#AES256_2026!Protected", bytes, 10000, HashAlgorithmName.SHA256);
		_aesKey = rfc2898DeriveBytes.GetBytes(32);
		_aesIv = rfc2898DeriveBytes.GetBytes(16);
	}

	private static string Encrypt(string plainText)
	{
		if (string.IsNullOrWhiteSpace(plainText))
		{
			return string.Empty;
		}
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(plainText);
			using Aes aes = Aes.Create();
			aes.Key = _aesKey;
			aes.IV = _aesIv;
			aes.Mode = CipherMode.CBC;
			aes.Padding = PaddingMode.PKCS7;
			using ICryptoTransform cryptoTransform = aes.CreateEncryptor();
			return Convert.ToBase64String(cryptoTransform.TransformFinalBlock(bytes, 0, bytes.Length));
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[StudentConfig] 加密异常: " + ex.Message);
			return string.Empty;
		}
	}

	private static string? Decrypt(string cipherBase64)
	{
		if (string.IsNullOrWhiteSpace(cipherBase64))
		{
			return null;
		}
		try
		{
			byte[] array = Convert.FromBase64String(cipherBase64.Trim());
			using Aes aes = Aes.Create();
			aes.Key = _aesKey;
			aes.IV = _aesIv;
			aes.Mode = CipherMode.CBC;
			aes.Padding = PaddingMode.PKCS7;
			using ICryptoTransform cryptoTransform = aes.CreateDecryptor();
			byte[] bytes = cryptoTransform.TransformFinalBlock(array, 0, array.Length);
			return Encoding.UTF8.GetString(bytes);
		}
		catch
		{
			return null;
		}
	}

	private static string GenerateDefaultStudentId()
	{
		try
		{
			string macAddress = NetworkHelper.GetMacAddress();
			if (!string.IsNullOrEmpty(macAddress) && macAddress.Length >= 6)
			{
				int length = macAddress.Length;
				int num = length - 6;
				string text = macAddress.Substring(num, length - num);
				return "student-" + text;
			}
		}
		catch
		{
		}
		try
		{
			IPAddress iPAddress = Dns.GetHostEntry(Dns.GetHostName()).AddressList.FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
			if (iPAddress != null)
			{
				string[] array = iPAddress.ToString().Split('.');
				return "student-" + array[2] + "-" + array[3];
			}
		}
		catch
		{
		}
		return "student-" + Environment.MachineName;
	}

	public string GetEffectiveApiBaseUrl()
	{
		string text = ((!string.IsNullOrWhiteSpace(ServerHost)) ? ServerHost.Trim() : "10.104.4.252");
		if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			return ("http://" + text).TrimEnd('/');
		}
		return text.TrimEnd('/');
	}

	public string GetEffectiveWsEndpoint()
	{
		string text = ((!string.IsNullOrWhiteSpace(ServerHost)) ? ServerHost.Trim() : "10.104.4.252");
		text = text.Replace("http://", "", StringComparison.OrdinalIgnoreCase).Replace("https://", "", StringComparison.OrdinalIgnoreCase).TrimEnd('/');
		return "ws://" + text + "/ws";
	}

	private static string GetConfigFilePath()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl");
		if (!Directory.Exists(text))
		{
			Directory.CreateDirectory(text);
		}
		return Path.Combine(text, "student_config.json");
	}

	public static StudentConfig Load()
	{
		StudentConfig studentConfig = null;
		try
		{
			string configFilePath = GetConfigFilePath();
			if (File.Exists(configFilePath))
			{
				string text = File.ReadAllText(configFilePath).Trim();
				if (!string.IsNullOrWhiteSpace(text))
				{
					string value = Decrypt(text);
					if (!string.IsNullOrWhiteSpace(value))
					{
						studentConfig = JsonConvert.DeserializeObject<StudentConfig>(value);
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("读取学生端本地配置失败: " + ex.Message);
		}
		if (studentConfig == null)
		{
			studentConfig = new StudentConfig();
		}
		studentConfig.StudentId = GenerateDefaultStudentId();
		studentConfig.AllowManualExit = false;
		studentConfig.RequireTeacherApprovalForExit = true;
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
			if (registryKey != null)
			{
				string text2 = registryKey.GetValue("InstallChannel")?.ToString();
				if (!string.IsNullOrWhiteSpace(text2))
				{
					studentConfig.InstallChannel = text2.Trim();
					studentConfig.ClassroomId = studentConfig.InstallChannel;
				}
				string effectiveServerHost = ServerHostConfigHelper.GetEffectiveServerHost();
				if (!string.IsNullOrWhiteSpace(effectiveServerHost))
				{
					studentConfig.ServerHost = effectiveServerHost.Trim();
				}
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("读取注册表配置失败: " + ex2.Message);
		}
		if (string.IsNullOrWhiteSpace(studentConfig.ServerHost))
		{
			studentConfig.ServerHost = ServerHostConfigHelper.GetEffectiveServerHost();
		}
		return studentConfig;
	}

	public void Save()
	{
		lock (_saveLock)
		{
			try
			{
				string configFilePath = GetConfigFilePath();
				string text = Encrypt(JsonConvert.SerializeObject(this, Formatting.None));
				if (!string.IsNullOrWhiteSpace(text))
				{
					File.WriteAllText(configFilePath, text, Encoding.UTF8);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("保存学生端配置失败", ex);
			}
		}
	}
}
