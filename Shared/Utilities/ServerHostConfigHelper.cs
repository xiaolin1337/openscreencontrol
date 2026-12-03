using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Shared.Utilities;

public static class ServerHostConfigHelper
{
	public const string DefaultServerHost = "10.104.4.252";

	private const string RegSubKey = "Software\\SmartClassroom";

	private const string RegValueName = "ServerHost";

	private const string FieldEncrypted = "ServerHostEncrypted";

	private const string FieldPlain = "ServerHost";

	private static readonly byte[] _aesKey;

	private static readonly byte[] _aesIv;

	private static readonly object _syncLock;

	static ServerHostConfigHelper()
	{
		_syncLock = new object();
		byte[] bytes = Encoding.UTF8.GetBytes("B5E3F8A1C4D29076");
		using Rfc2898DeriveBytes rfc2898DeriveBytes = new Rfc2898DeriveBytes("SmartClassroom@ServerHost#AES256_2026!MasterSync", bytes, 10000, HashAlgorithmName.SHA256);
		_aesKey = rfc2898DeriveBytes.GetBytes(32);
		_aesIv = rfc2898DeriveBytes.GetBytes(16);
	}

	public static string EncryptServerHost(string plainHost)
	{
		if (string.IsNullOrWhiteSpace(plainHost))
		{
			return string.Empty;
		}
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(plainHost.Trim());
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
			SimpleLogger.Warn("[ServerHostCrypto] 加密异常: " + ex.Message);
			return string.Empty;
		}
	}

	public static string? DecryptServerHost(string cipherBase64)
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
			return Encoding.UTF8.GetString(bytes).Trim();
		}
		catch
		{
			return null;
		}
	}

	public static List<string> GetClassroomConfigPaths()
	{
		List<string> list = new List<string>();
		string item = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SmartClassroom", "classroom_config.json");
		list.Add(item);
		try
		{
			string text = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			string item2 = Path.Combine(text, "classroom_config.json");
			if (!list.Contains(item2))
			{
				list.Add(item2);
			}
			DirectoryInfo parent = Directory.GetParent(text);
			if (parent != null)
			{
				string item3 = Path.Combine(parent.FullName, "classroom_config.json");
				if (!list.Contains(item3))
				{
					list.Add(item3);
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static string GetEffectiveServerHost()
	{
		lock (_syncLock)
		{
			string text = ReadFromRegistry();
			bool needUpgradePlain;
			string text2 = ReadFromFile(out needUpgradePlain);
			if (!string.IsNullOrWhiteSpace(text))
			{
				if (string.IsNullOrWhiteSpace(text2) || needUpgradePlain)
				{
					SaveToFileEncryptedOnly(text);
				}
				return text;
			}
			if (!string.IsNullOrWhiteSpace(text2))
			{
				SimpleLogger.Warn("[ServerHost自愈] 检测到注册表 ServerHost 缺失，从加密配置文件自愈恢复: " + text2);
				WriteToRegistry(text2);
				if (needUpgradePlain)
				{
					SaveToFileEncryptedOnly(text2);
				}
				return text2;
			}
			SimpleLogger.Info("[ServerHost默认] 注册表与配置文件均未检测到 ServerHost，采用软件内置默认地址");
			WriteToRegistry("10.104.4.252");
			SaveToFileEncryptedOnly("10.104.4.252");
			return "10.104.4.252";
		}
	}

	public static bool SaveOrUpdateServerHost(string newHost, bool forceSync = false)
	{
		if (string.IsNullOrWhiteSpace(newHost))
		{
			return false;
		}
		newHost = newHost.Trim();
		lock (_syncLock)
		{
			string a = ReadFromRegistry();
			bool needUpgradePlain;
			string a2 = ReadFromFile(out needUpgradePlain);
			if (!forceSync && string.Equals(a, newHost, StringComparison.OrdinalIgnoreCase) && string.Equals(a2, newHost, StringComparison.OrdinalIgnoreCase) && !needUpgradePlain)
			{
				return false;
			}
			SimpleLogger.Info("[ServerHostConfig] 权威同步持久化 ServerHost: " + newHost);
			WriteToRegistry(newHost);
			SaveToFileEncryptedOnly(newHost);
			return true;
		}
	}

	private static string? ReadFromRegistry()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\SmartClassroom");
			string text = registryKey?.GetValue("ServerHost")?.ToString()?.Trim();
			if (!string.IsNullOrWhiteSpace(text))
			{
				return text;
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("Software\\SmartClassroom");
			string text2 = registryKey2?.GetValue("ServerHost")?.ToString()?.Trim();
			if (!string.IsNullOrWhiteSpace(text2))
			{
				return text2;
			}
		}
		catch
		{
		}
		return null;
	}

	private static void WriteToRegistry(string host)
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("Software\\SmartClassroom", writable: true);
			registryKey?.SetValue("ServerHost", host, RegistryValueKind.String);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[ServerHostConfig] 写入 HKLM 注册表异常: " + ex.Message);
			try
			{
				using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\SmartClassroom", writable: true);
				registryKey2?.SetValue("ServerHost", host, RegistryValueKind.String);
			}
			catch
			{
			}
		}
	}

	private static string? ReadFromFile(out bool needUpgradePlain)
	{
		needUpgradePlain = false;
		foreach (string classroomConfigPath in GetClassroomConfigPaths())
		{
			if (!File.Exists(classroomConfigPath))
			{
				continue;
			}
			try
			{
				JObject jObject = JObject.Parse(File.ReadAllText(classroomConfigPath));
				string text = jObject["ServerHostEncrypted"]?.ToString()?.Trim();
				if (!string.IsNullOrWhiteSpace(text))
				{
					string text2 = DecryptServerHost(text);
					if (!string.IsNullOrWhiteSpace(text2))
					{
						if (jObject["ServerHost"] != null)
						{
							needUpgradePlain = true;
						}
						return text2;
					}
				}
				string text3 = jObject["ServerHost"]?.ToString()?.Trim();
				if (!string.IsNullOrWhiteSpace(text3))
				{
					needUpgradePlain = true;
					return text3;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static void SaveToFileEncryptedOnly(string host)
	{
		string text = EncryptServerHost(host);
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SmartClassroom", "classroom_config.json");
		WriteEncryptedToFile(text2, text);
		try
		{
			DirectoryInfo parent = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
			if (parent != null)
			{
				string text3 = Path.Combine(parent.FullName, "classroom_config.json");
				if (File.Exists(text3) && !string.Equals(text3, text2, StringComparison.OrdinalIgnoreCase))
				{
					WriteEncryptedToFile(text3, text);
				}
			}
		}
		catch
		{
		}
	}

	private static void WriteEncryptedToFile(string filePath, string encryptedHost)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(filePath);
			if (!string.IsNullOrWhiteSpace(directoryName) && !Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			JObject jObject = new JObject();
			if (File.Exists(filePath))
			{
				try
				{
					jObject = JObject.Parse(File.ReadAllText(filePath));
				}
				catch
				{
				}
			}
			jObject.Remove("ServerHost");
			jObject["ServerHostEncrypted"] = encryptedHost;
			File.WriteAllText(filePath, jObject.ToString(Formatting.Indented));
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[ServerHostConfig] 写入加密配置异常 (" + filePath + "): " + ex.Message);
		}
	}
}
