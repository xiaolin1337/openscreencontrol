using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Newtonsoft.Json;
using VMProtect;

namespace Shared.Utilities;

public static class ClusterConfigHelper
{
	private const string SubKeyPath = "SOFTWARE\\SmartClassroom";

	private const string ValueName = "ClusterConfig";

	private static readonly byte[] _aesKey;

	private static readonly byte[] _aesIv;

	private const long ConfigCacheTtlMs = 5000L;

	private static string? _cachedConfigJson;

	private static long _cachedConfigTick;

	private static bool _hasCachedConfig;

	private static HashSet<string>? _cachedTrustedMacs;

	private static HashSet<string>? _cachedTrustedMachineIds;

	private static readonly object _lock;

	static ClusterConfigHelper()
	{
		_lock = new object();
		byte[] bytes = Encoding.UTF8.GetBytes("A3F7C9D1E5B20468");
		using Rfc2898DeriveBytes rfc2898DeriveBytes = new Rfc2898DeriveBytes("SmartClassroom@ClusterConfig#AES256_2026!Portable", bytes, 10000, HashAlgorithmName.SHA256);
		_aesKey = rfc2898DeriveBytes.GetBytes(32);
		_aesIv = rfc2898DeriveBytes.GetBytes(16);
	}

	private static byte[] AesEncrypt(byte[] plainBytes)
	{
		using Aes aes = Aes.Create();
		aes.Key = _aesKey;
		aes.IV = _aesIv;
		aes.Mode = CipherMode.CBC;
		aes.Padding = PaddingMode.PKCS7;
		using ICryptoTransform cryptoTransform = aes.CreateEncryptor();
		return cryptoTransform.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
	}

	private static byte[] AesDecrypt(byte[] cipherBytes)
	{
		using Aes aes = Aes.Create();
		aes.Key = _aesKey;
		aes.IV = _aesIv;
		aes.Mode = CipherMode.CBC;
		aes.Padding = PaddingMode.PKCS7;
		using ICryptoTransform cryptoTransform = aes.CreateDecryptor();
		return cryptoTransform.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
	}

	public static string NormalizeMachineId(string? mid)
	{
		if (string.IsNullOrWhiteSpace(mid))
		{
			return string.Empty;
		}
		string text = Regex.Replace(mid.Trim(), "[^a-fA-F0-9]", "").ToUpperInvariant();
		if (text.Length == 16)
		{
			return $"{text.Substring(0, 4)}-{text.Substring(4, 4)}-{text.Substring(8, 4)}-{text.Substring(12, 4)}";
		}
		return mid.Trim().ToUpperInvariant();
	}

	public static string NormalizeMac(string? mac)
	{
		if (string.IsNullOrWhiteSpace(mac))
		{
			return string.Empty;
		}
		string text = Regex.Replace(mac.Trim(), "[^a-fA-F0-9]", "").ToUpperInvariant();
		if (text.Length != 12)
		{
			return string.Empty;
		}
		StringBuilder stringBuilder = new StringBuilder(17);
		for (int i = 0; i < 12; i += 2)
		{
			if (i > 0)
			{
				stringBuilder.Append('-');
			}
			stringBuilder.Append(text[i]).Append(text[i + 1]);
		}
		return stringBuilder.ToString();
	}

	public static bool Save(ClusterConfig config)
	{
		try
		{
			if (config == null)
			{
				return false;
			}
			config.UpdatedAt = DateTime.UtcNow;
			foreach (TeacherClusterNode teacherNode in config.TeacherNodes)
			{
				teacherNode.MachineId = NormalizeMachineId(teacherNode.MachineId);
				teacherNode.MacAddress = NormalizeMac(teacherNode.MacAddress);
			}
			config.TeacherNodes = config.TeacherNodes.Where((TeacherClusterNode n) => !string.IsNullOrEmpty(n.MachineId) || !string.IsNullOrEmpty(n.MacAddress)).ToList();
			string text = JsonConvert.SerializeObject(config, Formatting.None);
			string text2 = Convert.ToBase64String(AesEncrypt(Encoding.UTF8.GetBytes(text)));
			bool flag = false;
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.CreateSubKey("SOFTWARE\\SmartClassroom", writable: true);
				if (registryKey != null)
				{
					registryKey.SetValue("ClusterConfig", text2, RegistryValueKind.String);
					flag = true;
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[ClusterConfig] 写入 HKLM 异常(可能缺少管理员权限): " + ex.Message);
			}
			if (!flag)
			{
				using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("SOFTWARE\\SmartClassroom", writable: true);
				registryKey2?.SetValue("ClusterConfig", text2, RegistryValueKind.String);
				SimpleLogger.Info("[ClusterConfig] 配置已回退保存到 HKCU");
			}
			else
			{
				SimpleLogger.Info($"[ClusterConfig] 配置已成功通过 AES-256 加密固化到 HKLM (包含 {config.TeacherNodes.Count} 个教师机节点)");
			}
			try
			{
				string text3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SmartClassroom");
				if (!Directory.Exists(text3))
				{
					Directory.CreateDirectory(text3);
				}
				File.WriteAllText(Path.Combine(text3, "cluster_config.dat"), text2);
			}
			catch
			{
			}
			lock (_lock)
			{
				_cachedConfigJson = text;
				_cachedConfigTick = Environment.TickCount64;
				_hasCachedConfig = true;
				_cachedTrustedMachineIds = (from n in config.TeacherNodes
					select NormalizeMachineId(n.MachineId) into m
					where !string.IsNullOrEmpty(m)
					select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
				_cachedTrustedMacs = (from n in config.TeacherNodes
					select NormalizeMac(n.MacAddress) into m
					where !string.IsNullOrEmpty(m)
					select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
			}
			return true;
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("[ClusterConfig] 加密保存集群配置失败", ex2);
			return false;
		}
	}

	public static bool RegisterCurrentMachineAsTeacher(string? ipAddress = null, string? classroomId = null, string? note = null)
	{
		try
		{
			string mid = NormalizeMachineId(MachineRoleHelper.GetFastMachineId());
			if (string.IsNullOrEmpty(mid) || mid == "UNKNOWN")
			{
				return false;
			}
			string text = NormalizeMac(NetworkHelper.GetPrimaryPhysicalMac());
			ClusterConfig clusterConfig = Load() ?? new ClusterConfig();
			TeacherClusterNode teacherClusterNode = clusterConfig.TeacherNodes.FirstOrDefault((TeacherClusterNode n) => string.Equals(NormalizeMachineId(n.MachineId), mid, StringComparison.OrdinalIgnoreCase));
			if (teacherClusterNode != null)
			{
				if (!string.IsNullOrWhiteSpace(ipAddress))
				{
					teacherClusterNode.IpAddress = ipAddress.Trim();
				}
				if (!string.IsNullOrWhiteSpace(text))
				{
					teacherClusterNode.MacAddress = text;
				}
				if (!string.IsNullOrWhiteSpace(classroomId))
				{
					teacherClusterNode.ClassroomId = classroomId.Trim();
				}
				if (!string.IsNullOrWhiteSpace(note))
				{
					teacherClusterNode.Note = note.Trim();
				}
			}
			else
			{
				clusterConfig.TeacherNodes.Add(new TeacherClusterNode
				{
					MachineId = mid,
					MacAddress = text,
					IpAddress = (ipAddress?.Trim() ?? string.Empty),
					ClassroomId = ((!string.IsNullOrWhiteSpace(classroomId)) ? classroomId.Trim() : ((!string.IsNullOrWhiteSpace(Environment.MachineName)) ? Environment.MachineName : "教师机")),
					Note = ((!string.IsNullOrWhiteSpace(note)) ? note.Trim() : $"授权激活 ({DateTime.Now:yyyy-MM-dd HH:mm})")
				});
			}
			return Save(clusterConfig);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[ClusterConfig] 注册当前机器为教师机异常", ex);
			return false;
		}
	}

	public static ClusterConfig? Load()
	{
		lock (_lock)
		{
			if (_hasCachedConfig && Environment.TickCount64 - _cachedConfigTick < 5000)
			{
				if (_cachedConfigJson == null)
				{
					return null;
				}
				try
				{
					return JsonConvert.DeserializeObject<ClusterConfig>(_cachedConfigJson);
				}
				catch
				{
					_hasCachedConfig = false;
				}
			}
		}
		try
		{
			string text = null;
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\SmartClassroom");
				text = registryKey?.GetValue("ClusterConfig")?.ToString();
			}
			catch
			{
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				try
				{
					using RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("SOFTWARE\\SmartClassroom");
					text = registryKey2?.GetValue("ClusterConfig")?.ToString();
				}
				catch
				{
				}
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				try
				{
					using RegistryKey registryKey3 = Registry.Users;
					string[] subKeyNames = registryKey3.GetSubKeyNames();
					foreach (string text2 in subKeyNames)
					{
						if (!text2.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || text2.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						using RegistryKey registryKey4 = registryKey3.OpenSubKey(text2 + "\\SOFTWARE\\SmartClassroom");
						string text3 = registryKey4?.GetValue("ClusterConfig")?.ToString();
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
					string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SmartClassroom", "cluster_config.dat");
					if (File.Exists(path))
					{
						text = File.ReadAllText(path)?.Trim();
					}
				}
				catch
				{
				}
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				lock (_lock)
				{
					_cachedConfigJson = null;
					_cachedConfigTick = Environment.TickCount64;
					_hasCachedConfig = true;
				}
				return null;
			}
			byte[] bytes = AesDecrypt(Convert.FromBase64String(text));
			string text4 = Encoding.UTF8.GetString(bytes);
			ClusterConfig clusterConfig = JsonConvert.DeserializeObject<ClusterConfig>(text4);
			if (clusterConfig != null)
			{
				lock (_lock)
				{
					_cachedConfigJson = text4;
					_cachedConfigTick = Environment.TickCount64;
					_hasCachedConfig = true;
					_cachedTrustedMachineIds = (from n in clusterConfig.TeacherNodes
						select NormalizeMachineId(n.MachineId) into m
						where !string.IsNullOrEmpty(m)
						select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
					_cachedTrustedMacs = (from n in clusterConfig.TeacherNodes
						select NormalizeMac(n.MacAddress) into m
						where !string.IsNullOrEmpty(m)
						select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase);
				}
			}
			return clusterConfig;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[ClusterConfig] 解密读取集群配置失败(若未配置请忽略): " + ex.Message);
			return null;
		}
	}

	public static HashSet<string> GetTrustedTeacherMachineIds()
	{
		lock (_lock)
		{
			if (_cachedTrustedMachineIds != null)
			{
				return _cachedTrustedMachineIds;
			}
		}
		ClusterConfig clusterConfig = Load();
		lock (_lock)
		{
			_cachedTrustedMachineIds = (from n in clusterConfig?.TeacherNodes
				select NormalizeMachineId(n.MachineId) into m
				where !string.IsNullOrEmpty(m)
				select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			return _cachedTrustedMachineIds;
		}
	}

	public static HashSet<string> GetTrustedTeacherMacs()
	{
		lock (_lock)
		{
			if (_cachedTrustedMacs != null)
			{
				return _cachedTrustedMacs;
			}
		}
		ClusterConfig clusterConfig = Load();
		lock (_lock)
		{
			_cachedTrustedMacs = (from n in clusterConfig?.TeacherNodes
				select NormalizeMac(n.MacAddress) into m
				where !string.IsNullOrEmpty(m)
				select m).ToHashSet<string>(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			return _cachedTrustedMacs;
		}
	}

	public static bool IsTrustedTeacherMachineId(string? machineId)
	{
		if (string.IsNullOrWhiteSpace(machineId))
		{
			return false;
		}
		string text = NormalizeMachineId(machineId);
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		return GetTrustedTeacherMachineIds().Contains(text);
	}

	public static bool IsTrustedTeacherMac(string? mac)
	{
		if (string.IsNullOrWhiteSpace(mac))
		{
			return false;
		}
		string text = NormalizeMac(mac);
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		return GetTrustedTeacherMacs().Contains(text);
	}

	[BeginVirtualization]
	public static bool IsCurrentMachineTeacher()
	{
		HashSet<string> trustedTeacherMachineIds = GetTrustedTeacherMachineIds();
		if (trustedTeacherMachineIds.Count > 0)
		{
			string text = NormalizeMachineId(MachineRoleHelper.GetFastMachineId());
			if (!string.IsNullOrEmpty(text) && trustedTeacherMachineIds.Contains(text))
			{
				SimpleLogger.Info("[ClusterConfig] 本机主板硬件机器码 (" + text + ") 命中母盘受信任教师机白名单！");
				return true;
			}
		}
		HashSet<string> trustedTeacherMacs = GetTrustedTeacherMacs();
		if (trustedTeacherMacs.Count > 0)
		{
			foreach (string allPhysicalMac in NetworkHelper.GetAllPhysicalMacs())
			{
				string text2 = NormalizeMac(allPhysicalMac);
				if (trustedTeacherMacs.Contains(text2))
				{
					SimpleLogger.Info("[ClusterConfig] 本机物理网卡 MAC (" + text2 + ") 命中母盘受信任教师机白名单！");
					return true;
				}
			}
			string text3 = NormalizeMac(NetworkHelper.GetPrimaryPhysicalMac());
			if (!string.IsNullOrEmpty(text3) && trustedTeacherMacs.Contains(text3))
			{
				SimpleLogger.Info("[ClusterConfig] 本机主网卡 MAC (" + text3 + ") 命中母盘受信任教师机白名单！");
				return true;
			}
		}
		return false;
	}

	public static List<string> GetCandidateTeacherIps()
	{
		List<string> result = new List<string>();
		ClusterConfig clusterConfig = Load();
		if (clusterConfig == null || clusterConfig.TeacherNodes == null || clusterConfig.TeacherNodes.Count == 0)
		{
			return result;
		}
		IPAddress address;
		List<TeacherClusterNode> list = clusterConfig.TeacherNodes.Where((TeacherClusterNode n) => !string.IsNullOrWhiteSpace(n.IpAddress) && IPAddress.TryParse(n.IpAddress, out address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.Broadcast) && !address.ToString().StartsWith("127.")).ToList();
		if (list.Count == 0)
		{
			return result;
		}
		return (from n in list
			where NetworkHelper.IsInSameSubnetAsLocal(n.IpAddress.Trim())
			select n.IpAddress.Trim()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static void InvalidateCache()
	{
		lock (_lock)
		{
			_cachedConfigJson = null;
			_cachedConfigTick = 0L;
			_hasCachedConfig = false;
			_cachedTrustedMachineIds = null;
			_cachedTrustedMacs = null;
		}
	}
}
