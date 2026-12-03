using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared.Utilities;
using TeacherApp.Models;
using VMProtect;

namespace TeacherApp.Services;

public static class LicenseService
{
	private static readonly HttpClient _http = CreateSafeHttpClient(TimeSpan.FromSeconds(10.0));

	private static Timer? _heartbeatTimer;

	private static readonly object _verifyCacheLock = new object();

	private static DateTime _lastVerifiedUtc = DateTime.MinValue;

	private static string? _verifiedLicenseKey;

	private static readonly TimeSpan VerifyCacheTtl = TimeSpan.FromMinutes(10.0);

	private const string NodeAuthSecret = "SC-TeacherNode-Sig-2026!#Secure";

	public static bool ShouldAutoSyncSnapshot { get; set; } = false;

	public static bool ShouldAutoSyncIdleScheme { get; set; } = false;

	public static string CurrentRoomName { get; set; } = string.Empty;

	public static HttpClient CreateSafeHttpClient(TimeSpan timeout)
	{
		HttpClientHandler httpClientHandler = new HttpClientHandler
		{
			UseProxy = false,
			CheckCertificateRevocationList = false,
			ServerCertificateCustomValidationCallback = (HttpRequestMessage req, X509Certificate2? cert, X509Chain? chain, SslPolicyErrors errors) => true
		};
		try
		{
			httpClientHandler.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
		}
		catch
		{
		}
		try
		{
			httpClientHandler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
		}
		catch
		{
		}
		return new HttpClient(httpClientHandler)
		{
			Timeout = timeout
		};
	}

	[BeginVirtualization]
	public static string GetMachineId()
	{
		return MachineFingerprintHelper.GetMachineId();
	}

	[BeginMutation]
	public static bool IsOnlineMode(TeacherConfig config)
	{
		if (!string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return !string.IsNullOrWhiteSpace(config.LicenseApiKey);
		}
		return false;
	}

	public static async Task<string?> ActivateOnlineAsync(TeacherConfig config)
	{
		JObject body = new JObject
		{
			["license_key"] = config.LicenseKey,
			["device_id"] = GetMachineId(),
			["mac_address"] = NetworkHelper.GetPrimaryPhysicalMac(),
			["mac_addresses"] = JArray.FromObject(NetworkHelper.GetAllPhysicalMacs()),
			["machine_name"] = Environment.MachineName,
			["ip_address"] = NetworkHelper.GetLocalIPAddress(config.AdvertiseAddress),
			["os_version"] = Environment.OSVersion.ToString(),
			["app_version"] = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0"
		};
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			try
			{
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/activate")
				{
					Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
				};
				request.Headers.Add("x-api-key", config.LicenseApiKey);
				using HttpResponseMessage resp = await _http.SendAsync(request);
				JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync());
				if (!resp.IsSuccessStatusCode)
				{
					string text = jObject["error"]?.ToString() ?? jObject["detail"]?.ToString() ?? "unknown";
					return text switch
					{
						"license_not_found" => "授权码不存在，请核对授权码或登录管理后台生成", 
						"license_disabled" => "授权码已被禁用", 
						"license_expired" => "授权码已过期", 
						"device_limit_exceeded" => "设备数已达上限，请联系管理员解绑旧设备", 
						"device_revoked" => "该设备已被管理员吊销授权，无法重新激活", 
						_ => "激活失败: " + text, 
					};
				}
				config.LicenseExpiresAt = jObject["valid_until"]?.ToString() ?? "";
				config.LicenseSchoolName = jObject["school_name"]?.ToString() ?? "";
				config.LicenseMaxDevices = jObject["max_devices"]?.Value<int>() ?? 0;
				config.LicenseActivatedCount = jObject["activated_count"]?.Value<int>() ?? 0;
				config.LicenseMaxStudents = jObject["max_students"]?.Value<int>() ?? 0;
				config.LastOnlineVerify = DateTime.UtcNow.ToString("o");
				config.RefreshMachineSignature();
				config.Save();
				SimpleLogger.Info($"在线激活成功, 学校: {config.LicenseSchoolName}, 到期: {config.LicenseExpiresAt}, 设备: {config.LicenseActivatedCount}/{config.LicenseMaxDevices}");
				return null;
			}
			catch (Exception ex) when (attempt < 3)
			{
				SimpleLogger.Warn($"在线激活第 {attempt} 次失败，将在 500ms 后重试: {ex.Message}");
				await Task.Delay(500);
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("在线激活异常", ex2);
				return "网络错误: " + ex2.Message;
			}
		}
		return "在线激活失败，请检查网络连接";
	}

	[BeginMutation]
	public static async Task<string?> ActivateRemoteDeviceAsync(TeacherConfig config, string targetMac, string? targetIp)
	{
		string normalizedMac = ArpHelper.NormalizeMac(targetMac);
		if (string.IsNullOrEmpty(normalizedMac))
		{
			return "目标 MAC 地址格式不正确";
		}
		string text = normalizedMac.Replace("-", "");
		JObject body = new JObject
		{
			["license_key"] = config.LicenseKey,
			["target_mac"] = normalizedMac,
			["mac_address"] = normalizedMac,
			["device_id"] = "MAC-" + text,
			["machine_name"] = "TeacherPC-" + (targetIp ?? normalizedMac),
			["ip_address"] = targetIp ?? "",
			["os_version"] = "Windows (Remote)",
			["app_version"] = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0"
		};
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			try
			{
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/activate")
				{
					Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
				};
				request.Headers.Add("x-api-key", config.LicenseApiKey);
				using HttpResponseMessage resp = await _http.SendAsync(request);
				JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync());
				if (!resp.IsSuccessStatusCode)
				{
					string text2 = jObject["error"]?.ToString() ?? jObject["detail"]?.ToString() ?? "unknown";
					return text2 switch
					{
						"license_not_found" => "授权码不存在", 
						"license_disabled" => "授权码已被禁用", 
						"license_expired" => "授权码已过期", 
						"device_limit_exceeded" => "设备数已达上限，请联系管理员解绑旧设备", 
						"device_revoked" => "该设备已被管理员吊销授权，无法重新激活", 
						_ => "远程激活失败: " + text2, 
					};
				}
				config.LicenseExpiresAt = jObject["valid_until"]?.ToString() ?? "";
				config.LicenseSchoolName = jObject["school_name"]?.ToString() ?? "";
				config.LicenseMaxDevices = jObject["max_devices"]?.Value<int>() ?? 0;
				config.LicenseActivatedCount = jObject["activated_count"]?.Value<int>() ?? 0;
				config.LicenseMaxStudents = jObject["max_students"]?.Value<int>() ?? 0;
				config.AuthorizedTeacherMac = normalizedMac;
				config.LastOnlineVerify = DateTime.UtcNow.ToString("o");
				config.RefreshMachineSignature();
				config.Save();
				SimpleLogger.Info($"远程预授权成功! 目标MAC: {normalizedMac}, IP: {targetIp}, 学校: {config.LicenseSchoolName}");
				return null;
			}
			catch (Exception ex) when (attempt < 3)
			{
				SimpleLogger.Warn($"远程激活第 {attempt} 次失败，将在 500ms 后重试: {ex.Message}");
				await Task.Delay(500);
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("远程激活异常", ex2);
				return "网络错误: " + ex2.Message;
			}
		}
		return "远程激活失败，请检查网络连接";
	}

	public static async Task<bool> VerifyOnlineAsync(TeacherConfig config)
	{
		JObject body = new JObject
		{
			["license_key"] = config.LicenseKey,
			["device_id"] = GetMachineId(),
			["mac_address"] = NetworkHelper.GetPrimaryPhysicalMac(),
			["mac_addresses"] = JArray.FromObject(NetworkHelper.GetAllPhysicalMacs())
		};
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			try
			{
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/verify")
				{
					Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
				};
				request.Headers.Add("x-api-key", config.LicenseApiKey);
				using HttpResponseMessage resp = await _http.SendAsync(request);
				JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync());
				bool flag = (jObject["valid"]?.Value<bool>() ?? false) || string.Equals(jObject["status"]?.ToString(), "ok", StringComparison.OrdinalIgnoreCase);
				if (resp.IsSuccessStatusCode && flag)
				{
					config.LicenseExpiresAt = jObject["expires_at"]?.ToString() ?? jObject["valid_until"]?.ToString() ?? "";
					config.LicenseSchoolName = jObject["school_name"]?.ToString() ?? config.LicenseSchoolName;
					config.LicenseMaxDevices = jObject["max_devices"]?.Value<int>() ?? config.LicenseMaxDevices;
					config.LicenseActivatedCount = jObject["activated_count"]?.Value<int>() ?? config.LicenseActivatedCount;
					config.LicenseMaxStudents = jObject["max_students"]?.Value<int>() ?? config.LicenseMaxStudents;
					config.LastOnlineVerify = DateTime.UtcNow.ToString("o");
					config.RefreshMachineSignature();
					config.Save();
					MarkVerified(config);
					SimpleLogger.Info($"在线验证通过, 学校: {config.LicenseSchoolName}, 设备: {config.LicenseActivatedCount}/{config.LicenseMaxDevices}, 学生上限: {config.LicenseMaxStudents}");
					return true;
				}
				SimpleLogger.Warn($"在线验证未通过: {jObject["error"]}");
				if (!string.IsNullOrEmpty(config.AuthorizedTeacherMac))
				{
					SimpleLogger.Info("在线验证未通过，尝试使用 AuthorizedTeacherMac 本地物理网卡凭据兜底放行...");
					return CheckOfflineGrace(config);
				}
				InvalidateVerifyCache();
				return false;
			}
			catch (Exception ex) when (attempt < 3)
			{
				SimpleLogger.Warn($"在线验证第 {attempt} 次失败，将在 500ms 后重试: {ex.Message}");
				await Task.Delay(500);
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("在线验证网络异常，检查离线容忍/MAC预授权凭据", ex2);
				return CheckOfflineGrace(config);
			}
		}
		return CheckOfflineGrace(config);
	}

	[BeginMutation]
	public static bool CheckOfflineGrace(TeacherConfig config)
	{
		if (OfflineLicenseService.IsOfflineLicenseFormat(config.LicenseKey))
		{
			var (flag, text, offlineLicensePayload) = OfflineLicenseService.VerifyLicense(config.LicenseKey, GetMachineId());
			if (flag && offlineLicensePayload != null)
			{
				config.LicenseMaxStudents = offlineLicensePayload.Stu;
				config.LicenseExpiresAt = offlineLicensePayload.Exp;
				config.LicenseSchoolName = ((!string.IsNullOrWhiteSpace(offlineLicensePayload.School)) ? offlineLicensePayload.School : config.LicenseSchoolName);
				SimpleLogger.Info($"[专属离线授权模式] 本机主板码与离线数字签名校验通过！学生上限: {offlineLicensePayload.Stu}台, 到期: {offlineLicensePayload.Exp}, 学校: {offlineLicensePayload.School}");
				MarkVerified(config);
				return true;
			}
			SimpleLogger.Warn("[专属离线授权模式] 离线授权码校验未通过: " + text);
			return false;
		}
		try
		{
			if (ClusterConfigHelper.IsCurrentMachineTeacher())
			{
				if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, out var result) && DateTime.UtcNow > result.ToUniversalTime())
				{
					SimpleLogger.Warn("软件授权已过期 (" + config.LicenseExpiresAt + ")，集群白名单离线模式拒绝放行");
					return false;
				}
				SimpleLogger.Info("[集群白名单模式] 本机物理 MAC 命中注册表多机房教师机白名单，离线兜底授权通过！");
				MarkVerified(config);
				return true;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[集群白名单模式] 检查 ClusterConfig 异常: " + ex.Message);
		}
		if (!string.IsNullOrEmpty(config.AuthorizedTeacherMac))
		{
			string text2 = ArpHelper.NormalizeMac(config.AuthorizedTeacherMac)?.Replace("-", "").ToUpperInvariant();
			if (!string.IsNullOrEmpty(text2))
			{
				List<string> allPhysicalMacs = NetworkHelper.GetAllPhysicalMacs();
				bool flag2 = false;
				foreach (string item in allPhysicalMacs)
				{
					if (item.Replace("-", "").ToUpperInvariant() == text2)
					{
						flag2 = true;
						break;
					}
				}
				if (flag2)
				{
					if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, null, DateTimeStyles.RoundtripKind, out var result2) && DateTime.UtcNow > result2)
					{
						SimpleLogger.Warn("软件授权已过期 (" + config.LicenseExpiresAt + ")，MAC 离线模式拒绝放行");
						return false;
					}
					SimpleLogger.Info($"[MAC优先模式] 物理 MAC 预授权凭据校验通过 (MAC={config.AuthorizedTeacherMac}, 到期={config.LicenseExpiresAt})，放行进入教学界面！");
					MarkVerified(config);
					return true;
				}
				SimpleLogger.Warn($"物理 MAC 不匹配: 目标={config.AuthorizedTeacherMac}, 本机所有物理网卡=[{string.Join(", ", allPhysicalMacs)}]");
			}
		}
		if (config.VerifyMachineSignature())
		{
			if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, null, DateTimeStyles.RoundtripKind, out var result3) && DateTime.UtcNow > result3)
			{
				SimpleLogger.Warn("软件授权已过期 (" + config.LicenseExpiresAt + ")，离线模式拒绝放行");
				return false;
			}
			SimpleLogger.Info("[主板硬件码离线模式] 本机出厂物理指纹签名校验通过 (有效期至: " + (config.LicenseExpiresAt ?? "永久") + ")，离线放行进入教学界面！");
			MarkVerified(config);
			return true;
		}
		SimpleLogger.Warn("离线模式验证失败：当前机器主板硬件指纹与离线凭据不匹配，拒绝放行");
		return false;
	}

	[BeginMutation]
	public static (bool isValid, string modeText, string detail) EvaluateLocalOfflineGrace(TeacherConfig config)
	{
		if (OfflineLicenseService.IsOfflineLicenseFormat(config.LicenseKey))
		{
			var (flag, item, offlineLicensePayload) = OfflineLicenseService.VerifyLicense(config.LicenseKey, GetMachineId());
			if (flag && offlineLicensePayload != null)
			{
				DateTime result;
				string value = (DateTime.TryParse(offlineLicensePayload.Exp, out result) ? result.ToLocalTime().ToString("yyyy-MM-dd") : offlineLicensePayload.Exp);
				return (isValid: true, modeText: "\ud83d\udcbb 本地专属授权 (" + ((offlineLicensePayload.Type == "trial") ? "试用版" : "正式版") + ")", detail: $"学生上限: {offlineLicensePayload.Stu}台，有效期至: {value}");
			}
			return (isValid: false, modeText: "本地专属授权 (已失效或过期)", detail: item);
		}
		try
		{
			if (ClusterConfigHelper.IsCurrentMachineTeacher())
			{
				if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, out var result2) && DateTime.UtcNow > result2.ToUniversalTime())
				{
					return (isValid: false, modeText: "本地离线授权 (母盘白名单已过期)", detail: "注册表集群白名单已过期");
				}
				return (isValid: true, modeText: "\ud83d\udcbb 本地授权 (母盘集群白名单)", detail: "本机物理 MAC 命中注册表多机房母盘白名单");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[集群白名单模式] 检查 ClusterConfig 异常: " + ex.Message);
		}
		if (!string.IsNullOrEmpty(config.AuthorizedTeacherMac))
		{
			string targetMacClean = ArpHelper.NormalizeMac(config.AuthorizedTeacherMac)?.Replace("-", "").ToUpperInvariant();
			if (!string.IsNullOrEmpty(targetMacClean) && NetworkHelper.GetAllPhysicalMacs().Any((string m) => m.Replace("-", "").ToUpperInvariant() == targetMacClean))
			{
				if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, null, DateTimeStyles.RoundtripKind, out var result3) && DateTime.UtcNow > result3)
				{
					return (isValid: false, modeText: "本地离线授权 (物理网卡凭据已过期)", detail: "物理网卡 MAC 授权已过期");
				}
				return (isValid: true, modeText: "\ud83d\udcbb 本地授权 (物理网卡预授权)", detail: "本机物理网卡匹配预授权凭据 (" + config.AuthorizedTeacherMac + ")");
			}
		}
		if (config.VerifyMachineSignature())
		{
			if (!string.IsNullOrEmpty(config.LicenseExpiresAt) && DateTime.TryParse(config.LicenseExpiresAt, null, DateTimeStyles.RoundtripKind, out var result4) && DateTime.UtcNow > result4)
			{
				return (isValid: false, modeText: "本地离线授权 (硬件指纹签名已过期)", detail: "离线机器签名已过期");
			}
			return (isValid: true, modeText: "\ud83d\udcbb 本地授权 (硬件指纹离线签名)", detail: "本机主板出厂物理指纹签名校验通过");
		}
		return (isValid: false, modeText: "未配置本地授权", detail: "未检测到有效的本地离线凭据");
	}

	public static async Task<bool> EnsureLicensedAsync(TeacherConfig config)
	{
		lock (_verifyCacheLock)
		{
			if (_verifiedLicenseKey == (config.LicenseKey ?? string.Empty) && DateTime.UtcNow - _lastVerifiedUtc < VerifyCacheTtl)
			{
				return true;
			}
		}
		if (OfflineLicenseService.IsOfflineLicenseFormat(config.LicenseKey))
		{
			var (flag, _, offlineLicensePayload) = OfflineLicenseService.VerifyLicense(config.LicenseKey, GetMachineId());
			if (flag && offlineLicensePayload != null)
			{
				config.LicenseMaxStudents = offlineLicensePayload.Stu;
				config.LicenseExpiresAt = offlineLicensePayload.Exp;
				MarkVerified(config);
				return true;
			}
			return false;
		}
		if (CheckOfflineGrace(config))
		{
			MarkVerified(config);
			return true;
		}
		return await VerifyOnlineAsync(config);
	}

	public static void MarkVerified(TeacherConfig config)
	{
		lock (_verifyCacheLock)
		{
			_lastVerifiedUtc = DateTime.UtcNow;
			_verifiedLicenseKey = config.LicenseKey ?? string.Empty;
		}
	}

	private static void InvalidateVerifyCache()
	{
		lock (_verifyCacheLock)
		{
			_lastVerifiedUtc = DateTime.MinValue;
			_verifiedLicenseKey = null;
		}
	}

	public static void StartHeartbeat(TeacherConfig config)
	{
		if (!IsOnlineMode(config))
		{
			return;
		}
		_heartbeatTimer?.Dispose();
		_heartbeatTimer = new Timer(async delegate
		{
			try
			{
				JObject jObject = new JObject
				{
					["license_key"] = config.LicenseKey,
					["device_id"] = GetMachineId(),
					["mac_address"] = NetworkHelper.GetPrimaryPhysicalMac(),
					["app_version"] = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0"
				};
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/heartbeat")
				{
					Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
				};
				request.Headers.Add("x-api-key", config.LicenseApiKey);
				using (await _http.SendAsync(request))
				{
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("心跳上报失败", ex);
			}
		}, null, TimeSpan.FromMinutes(1.0), TimeSpan.FromMinutes(5.0));
		SimpleLogger.Info("授权心跳已启动 (5分钟间隔)");
	}

	public static void StopHeartbeat()
	{
		_heartbeatTimer?.Dispose();
		_heartbeatTimer = null;
	}

	public static async Task<(bool success, string message)> UploadRoomSnapshotAsync(TeacherConfig config, List<CachedDevice> devices)
	{
		string deviceId = GetMachineId();
		string primaryPhysicalMac = NetworkHelper.GetPrimaryPhysicalMac();
		try
		{
			string currentRoomName = CurrentRoomName;
			JObject jObject = new JObject
			{
				["action"] = "upload_snapshot",
				["device_id"] = deviceId,
				["mac_address"] = primaryPhysicalMac,
				["room_id"] = currentRoomName ?? "",
				["devices"] = JArray.FromObject(devices)
			};
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/room_snapshot/upload")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			request.Headers.Add("x-api-key", config.LicenseApiKey);
			using HttpResponseMessage resp = await _http.SendAsync(request);
			string text = await resp.Content.ReadAsStringAsync();
			JObject jObject2 = JObject.Parse(text);
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				int value = jObject2["device_count"]?.Value<int>() ?? devices.Count;
				SimpleLogger.Info($"[快照备份] 成功上传教师机 ({deviceId}) 快照，包含 {value} 台设备");
				return (success: true, message: $"已成功备份 {value} 台设备到云端");
			}
			string text2 = jObject2["error"]?.ToString() ?? $"HTTP {resp.StatusCode}: {text}";
			return (success: false, message: "云端拒绝: " + text2);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("上传机房快照异常", ex);
			return (success: false, message: "网络异常: " + ex.Message);
		}
	}

	public static bool IsChannelNumber(string? str)
	{
		if (string.IsNullOrWhiteSpace(str))
		{
			return false;
		}
		string text = str.Trim();
		if (int.TryParse(text, out var result) && result >= 1 && result <= 30)
		{
			return text.Length <= 2;
		}
		return false;
	}

	public static async Task<(bool success, List<CachedDevice> devices, string message)> DownloadRoomSnapshotAsync(TeacherConfig config, bool includeThumbnail = false)
	{
		string deviceId = GetMachineId();
		string primaryPhysicalMac = NetworkHelper.GetPrimaryPhysicalMac();
		try
		{
			JObject jObject = new JObject
			{
				["action"] = "download_snapshot",
				["device_id"] = deviceId,
				["mac_address"] = primaryPhysicalMac,
				["include_thumbnail"] = includeThumbnail
			};
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/room_snapshot/download")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			request.Headers.Add("x-api-key", config.LicenseApiKey);
			using HttpResponseMessage resp = await _http.SendAsync(request);
			string text = await resp.Content.ReadAsStringAsync();
			JObject jObject2 = JObject.Parse(text);
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				JArray jArray = jObject2["devices"] as JArray;
				List<CachedDevice> list = new List<CachedDevice>();
				if (jArray != null)
				{
					foreach (JToken item in jArray)
					{
						CachedDevice cachedDevice = item.ToObject<CachedDevice>();
						if (cachedDevice != null)
						{
							list.Add(cachedDevice);
						}
					}
				}
				SimpleLogger.Info($"[快照同步] 成功拉取教师机 ({deviceId}) 快照，获取到 {list.Count} 台设备");
				return (success: true, devices: list, message: $"成功获取到 {list.Count} 台设备");
			}
			string text2 = jObject2["error"]?.ToString() ?? $"HTTP {resp.StatusCode}: {text}";
			return (success: false, devices: new List<CachedDevice>(), message: "云端拒绝: " + text2);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("下载机房快照异常", ex);
			return (success: false, devices: new List<CachedDevice>(), message: "网络异常: " + ex.Message);
		}
	}

	[BeginMutation]
	public static async Task<(bool success, bool isAuthorized, string message)> ReportTeacherNodeAsync(TeacherConfig config, string roomName, string? notes = null)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (success: false, isAuthorized: false, message: "未配置本地服务器地址(ServerHost)");
		}
		string machineId = GetMachineId();
		string primaryPhysicalMac = NetworkHelper.GetPrimaryPhysicalMac();
		string text = ((!string.IsNullOrWhiteSpace(config.AdvertiseAddress)) ? config.AdvertiseAddress : (NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true).FirstOrDefault()?.Address.ToString() ?? NetworkHelper.GetLocalIPv4Addresses().FirstOrDefault()?.Address.ToString() ?? ""));
		JObject jObject = new JObject
		{
			["machine_id"] = machineId,
			["room_name"] = roomName,
			["ip_address"] = text,
			["mac_address"] = primaryPhysicalMac,
			["notes"] = notes ?? Environment.MachineName
		};
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/api/node/report")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			using HttpResponseMessage resp = await _http.SendAsync(request);
			string text2 = await resp.Content.ReadAsStringAsync();
			JObject jObject2 = JObject.Parse(text2);
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				bool flag = jObject2["is_authorized"]?.Value<bool>() ?? false;
				if (jObject2["auto_sync_snapshot"] != null)
				{
					ShouldAutoSyncSnapshot = jObject2["auto_sync_snapshot"]?.Value<bool>() ?? false;
				}
				if (!string.IsNullOrEmpty(roomName))
				{
					CurrentRoomName = roomName;
				}
				string item = jObject2["message"]?.ToString() ?? "登记成功";
				SimpleLogger.Info($"[节点上报] 本机 ({machineId}) 已登记到 LocalServer, 授权状态: {flag}, 自动同步: {ShouldAutoSyncSnapshot}, 房间: {roomName}");
				return (success: true, isAuthorized: flag, message: item);
			}
			string text3 = jObject2["detail"]?.ToString() ?? jObject2["message"]?.ToString() ?? text2;
			return (success: false, isAuthorized: false, message: "服务器响应: " + text3);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[节点上报] 上报教师机节点异常", ex);
			return (success: false, isAuthorized: false, message: "网络异常: " + ex.Message);
		}
	}

	[BeginUltra]
	public static string ComputeNodeAuthSignature(string secret, string machineId, string roomName, string validUntil, string nonce, long timestamp, bool authorized)
	{
		string value = (authorized ? "1" : "0");
		string s = $"{machineId}|{roomName}|{validUntil}|{nonce}|{timestamp}|{value}";
		using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
		return Convert.ToHexString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
	}

	public static async Task<(bool verified, bool serverReached, string message)> VerifyTeacherNodeAsync(TeacherConfig config)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (verified: false, serverReached: false, message: "未配置本地服务器地址");
		}
		string machineId = GetMachineId();
		string nonce = Guid.NewGuid().ToString("N");
		long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		JObject jObject = new JObject
		{
			["machine_id"] = machineId,
			["nonce"] = nonce,
			["timestamp"] = num
		};
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/api/node/verify")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			using HttpResponseMessage resp = await _http.SendAsync(request);
			using JsonTextReader reader = new JsonTextReader(new StringReader(await resp.Content.ReadAsStringAsync()))
			{
				DateParseHandling = DateParseHandling.None
			};
			JObject jObject2 = JObject.Load(reader);
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				if (jObject2["authorized"]?.Value<bool>() ?? false)
				{
					string text = jObject2["nonce"]?.ToString() ?? "";
					long num2 = jObject2["timestamp"]?.Value<long>() ?? 0;
					string text2 = jObject2["signature"]?.ToString() ?? "";
					string text3 = jObject2["valid_until"]?.ToString() ?? "2099-12-31T23:59:59Z";
					string text4 = jObject2["room_name"]?.ToString() ?? "";
					if (string.IsNullOrEmpty(text2) || text != nonce)
					{
						SimpleLogger.Warn("[主板码鉴权] 拦截：服务端响应未携带有效签名或随机 Nonce 不匹配，疑似假冒服务器！");
						InvalidateVerifyCache();
						return (verified: false, serverReached: true, message: "服务器鉴权签名非法（疑似伪造或被劫持）");
					}
					string b = ComputeNodeAuthSignature("SC-TeacherNode-Sig-2026!#Secure", machineId, text4, text3, text, num2, authorized: true);
					if (!string.Equals(text2, b, StringComparison.OrdinalIgnoreCase))
					{
						SimpleLogger.Warn("[主板码鉴权] 拦截：服务端 HMAC 签名校验失败！");
						InvalidateVerifyCache();
						return (verified: false, serverReached: true, message: "服务器安全签名校验未通过");
					}
					long num3 = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
					if (Math.Abs(num3 - num2) > 300)
					{
						SimpleLogger.Warn($"[主板码鉴权] 拦截：服务器响应时间戳已失效 (偏差 {num3 - num2} 秒)");
						InvalidateVerifyCache();
						return (verified: false, serverReached: true, message: "服务器响应已过期（防重放拦截）");
					}
					if (!string.IsNullOrEmpty(text4))
					{
						CurrentRoomName = text4;
					}
					config.LicenseExpiresAt = text3;
					config.LastOnlineVerify = DateTime.UtcNow.ToString("o");
					if (jObject2["auto_sync_snapshot"] != null)
					{
						ShouldAutoSyncSnapshot = jObject2["auto_sync_snapshot"]?.Value<bool>() ?? false;
					}
					if (jObject2["auto_sync_idle_scheme"] != null)
					{
						ShouldAutoSyncIdleScheme = jObject2["auto_sync_idle_scheme"]?.Value<bool>() ?? false;
					}
					config.AuthorizedTeacherMac = string.Empty;
					config.RefreshMachineSignature();
					config.Save();
					MarkVerified(config);
					SimpleLogger.Info($"[主板码鉴权] 教师机硬件码 ({machineId}) LocalServer 签名安全验签通过！已合法生成离线凭据，自动同步: {ShouldAutoSyncSnapshot}, 房间: {text4}");
					return (verified: true, serverReached: true, message: "核验通过");
				}
				string text5 = jObject2["message"]?.ToString() ?? jObject2["detail"]?.ToString() ?? "未授权";
				SimpleLogger.Warn("[主板码鉴权] LocalServer 拒绝: " + text5);
				InvalidateVerifyCache();
				return (verified: false, serverReached: true, message: text5);
			}
			return (verified: false, serverReached: true, message: $"服务器响应错误: {resp.StatusCode}");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[主板码鉴权] 连接 LocalServer 异常，准备降级离线模式: " + ex.Message);
			return (verified: false, serverReached: false, message: ex.Message);
		}
	}

	public static async Task<(bool success, List<JObject> nodes, string message)> FetchTeacherNodesAsync(TeacherConfig config)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (success: false, nodes: new List<JObject>(), message: "未配置本地服务器地址");
		}
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, config.LicenseApiUrl.TrimEnd('/') + "/api/node/list");
			if (!string.IsNullOrWhiteSpace(config.LicenseApiKey))
			{
				request.Headers.Add("x-api-key", config.LicenseApiKey);
			}
			using HttpResponseMessage resp = await _http.SendAsync(request);
			JObject jObject = JObject.Parse(await resp.Content.ReadAsStringAsync());
			if (resp.IsSuccessStatusCode && jObject["status"]?.ToString() == "ok")
			{
				List<JObject> list = new List<JObject>();
				if (jObject["nodes"] is JArray jArray)
				{
					foreach (JToken item2 in jArray)
					{
						if (item2 is JObject item)
						{
							list.Add(item);
						}
					}
				}
				return (success: true, nodes: list, message: "ok");
			}
			return (success: false, nodes: new List<JObject>(), message: $"拉取失败: {resp.StatusCode}");
		}
		catch (Exception ex)
		{
			return (success: false, nodes: new List<JObject>(), message: "网络异常: " + ex.Message);
		}
	}

	public static async Task<(bool success, int count, string message)> AuthorizeTeacherNodesAsync(TeacherConfig config, List<string> machineIds, bool approve)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (success: false, count: 0, message: "未配置本地服务器地址");
		}
		JObject jObject = new JObject
		{
			["machine_ids"] = JArray.FromObject(machineIds),
			["action"] = (approve ? "approve" : "revoke")
		};
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/api/node/authorize")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			using HttpResponseMessage resp = await _http.SendAsync(request);
			JObject jObject2 = JObject.Parse(await resp.Content.ReadAsStringAsync());
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				int item = jObject2["updated_count"]?.Value<int>() ?? 0;
				return (success: true, count: item, message: "操作成功");
			}
			return (success: false, count: 0, message: $"提交失败: {resp.StatusCode}");
		}
		catch (Exception ex)
		{
			return (success: false, count: 0, message: "网络异常: " + ex.Message);
		}
	}

	public static async Task<(bool success, string scope, string updatedAt, JObject? scheme, string message)> FetchIdleSchemeAsync(TeacherConfig config)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (success: false, scope: "none", updatedAt: "", scheme: null, message: "未配置本地服务器地址");
		}
		try
		{
			string machineId = GetMachineId();
			string requestUri = config.LicenseApiUrl.TrimEnd('/') + "/api/idle_scheme?machine_id=" + Uri.EscapeDataString(machineId);
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, requestUri);
			if (!string.IsNullOrWhiteSpace(config.LicenseApiKey))
			{
				request.Headers.Add("x-api-key", config.LicenseApiKey);
			}
			using HttpResponseMessage resp = await _http.SendAsync(request);
			using JsonTextReader reader = new JsonTextReader(new StringReader(await resp.Content.ReadAsStringAsync()))
			{
				DateParseHandling = DateParseHandling.None
			};
			JObject jObject = JObject.Load(reader);
			if (resp.IsSuccessStatusCode && jObject["status"]?.ToString() == "ok")
			{
				string item = jObject["scope"]?.ToString() ?? "none";
				string item2 = jObject["updated_at"]?.ToString() ?? "";
				JObject item3 = jObject["scheme"] as JObject;
				string item4 = jObject["message"]?.ToString() ?? "拉取成功";
				return (success: true, scope: item, updatedAt: item2, scheme: item3, message: item4);
			}
			return (success: false, scope: "none", updatedAt: "", scheme: null, message: jObject["detail"]?.ToString() ?? $"拉取失败: {resp.StatusCode}");
		}
		catch (Exception ex)
		{
			return (success: false, scope: "none", updatedAt: "", scheme: null, message: "网络异常: " + ex.Message);
		}
	}

	public static async Task<(bool success, string updatedAt, string message)> UploadIdleSchemeAsync(TeacherConfig config, string scope, JObject scheme)
	{
		if (string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			return (success: false, updatedAt: "", message: "未配置本地服务器地址");
		}
		try
		{
			JObject jObject = new JObject
			{
				["machine_id"] = GetMachineId(),
				["scope"] = scope,
				["scheme"] = scheme
			};
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, config.LicenseApiUrl.TrimEnd('/') + "/api/idle_scheme/upload")
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			if (!string.IsNullOrWhiteSpace(config.LicenseApiKey))
			{
				request.Headers.Add("x-api-key", config.LicenseApiKey);
			}
			using HttpResponseMessage resp = await _http.SendAsync(request);
			using JsonTextReader reader = new JsonTextReader(new StringReader(await resp.Content.ReadAsStringAsync()))
			{
				DateParseHandling = DateParseHandling.None
			};
			JObject jObject2 = JObject.Load(reader);
			if (resp.IsSuccessStatusCode && jObject2["status"]?.ToString() == "ok")
			{
				return (success: true, updatedAt: jObject2["updated_at"]?.ToString() ?? "", message: jObject2["message"]?.ToString() ?? "上传成功");
			}
			return (success: false, updatedAt: "", message: jObject2["detail"]?.ToString() ?? $"上传失败: {resp.StatusCode}");
		}
		catch (Exception ex)
		{
			return (success: false, updatedAt: "", message: "网络异常: " + ex.Message);
		}
	}

	public static StartupAccessResult EvaluateStartupAccess(TeacherConfig config, bool isFromStudentSettings, string switchTokenMode)
	{
		StartupAccessResult startupAccessResult = new StartupAccessResult();
		bool flag = false;
		if (isFromStudentSettings && switchTokenMode == "emergency")
		{
			SimpleLogger.Warn("[学生机切换拦截] 已禁用离线应急切换模式，禁止通过 emergency Token 绕过权限校验");
			startupAccessResult.DirectShutdown = true;
			startupAccessResult.DirectShutdownMessage = "【智慧课堂 — 安全拦截】\n\n系统已启用严格权限校验，禁止在无法验证服务器授权时以应急模式切换为教师端。";
			return startupAccessResult;
		}
		if (!string.IsNullOrWhiteSpace(config.LicenseKey) && OfflineLicenseService.IsOfflineLicenseFormat(config.LicenseKey))
		{
			var (flag2, text, offlineLicensePayload) = OfflineLicenseService.VerifyLicense(config.LicenseKey, GetMachineId());
			if (flag2 && offlineLicensePayload != null)
			{
				flag = true;
				config.LicenseMaxStudents = offlineLicensePayload.Stu;
				config.LicenseMaxDevices = ((offlineLicensePayload.Dev <= 0) ? 1 : offlineLicensePayload.Dev);
				config.LicenseExpiresAt = offlineLicensePayload.Exp;
				config.LicenseSchoolName = ((!string.IsNullOrWhiteSpace(offlineLicensePayload.School)) ? offlineLicensePayload.School : config.LicenseSchoolName);
				MarkVerified(config);
				SimpleLogger.Info($"[专属离线授权] 启动验签通过放行: 学生上限={offlineLicensePayload.Stu}, 到期={offlineLicensePayload.Exp}, 学校={offlineLicensePayload.School}");
			}
			else
			{
				SimpleLogger.Warn("[专属离线授权] 启动核验未通过: " + text);
			}
		}
		else if (!string.IsNullOrWhiteSpace(config.LicenseApiUrl))
		{
			var (flag3, flag4, text2) = Task.Run(() => VerifyTeacherNodeAsync(config)).GetAwaiter().GetResult();
			if (flag3)
			{
				flag = true;
				MarkVerified(config);
				SimpleLogger.Info("教师机主板码 LocalServer 签名防伪鉴权通过，已放行");
			}
			else if (flag4)
			{
				if (isFromStudentSettings)
				{
					SimpleLogger.Warn("[学生机切换拦截] LocalServer 主板码明确拒绝授权 (" + text2 + ")，禁止启动教师端");
					startupAccessResult.DirectShutdown = true;
					startupAccessResult.DirectShutdownMessage = "【智慧课堂 — 安全拦截】\n\nLocalServer 服务器明确拒绝本机教师端授权（尚未在后台审批通过或鉴权签名无效）！\n\n本机主板硬件码: " + GetMachineId() + "\n服务器反馈状态: " + text2 + "\n\n学生机切换教师端必须由管理员在 LocalServer 管理后台审批通过该节点。";
					return startupAccessResult;
				}
				SimpleLogger.Warn("LocalServer 主板码核验未通过: " + text2 + "，准备检查本地注册表与离线凭据兜底...");
				flag = CheckOfflineGrace(config);
				if (flag)
				{
					MarkVerified(config);
					SimpleLogger.Info("LocalServer 未通过，但本机命中本地注册表/离线白名单凭据，已成功兜底放行上课！");
				}
			}
			else if (isFromStudentSettings)
			{
				flag = CheckOfflineGrace(config);
				if (!flag)
				{
					SimpleLogger.Warn("[学生机切换拦截] LocalServer 连接不可达且未命中本地离线授权/预设白名单，禁止启动教师端");
					startupAccessResult.DirectShutdown = true;
					startupAccessResult.DirectShutdownMessage = "【智慧课堂 — 安全拦截】\n\n无法连接 LocalServer 管理服务器验证节点权限，且本机未命中预设教师机白名单或有效离线授权，禁止切换为教师端！\n\n本机主板硬件码: " + GetMachineId();
					return startupAccessResult;
				}
				SimpleLogger.Info("LocalServer 连接不可达，但本机命中本地离线/预设白名单凭据，已放行");
			}
			else
			{
				SimpleLogger.Info("LocalServer 连接不可达，平滑降级执行本地离线/母盘凭据核验...");
				flag = CheckOfflineGrace(config);
			}
		}
		else if (isFromStudentSettings)
		{
			flag = CheckOfflineGrace(config);
			if (!flag)
			{
				SimpleLogger.Warn("[学生机切换拦截] 未配置 LocalServer 服务器地址且未命中本地离线授权/预设白名单，禁止启动教师端");
				startupAccessResult.DirectShutdown = true;
				startupAccessResult.DirectShutdownMessage = "【智慧课堂 — 安全拦截】\n\n未配置 LocalServer 管理服务器地址，且本机未命中预设教师机白名单或有效离线授权，禁止切换为教师端！\n\n本机主板硬件码: " + GetMachineId();
				return startupAccessResult;
			}
			SimpleLogger.Info("未配置 LocalServer 服务器地址，但本机命中本地离线/预设白名单凭据，已放行");
		}
		else
		{
			flag = CheckOfflineGrace(config);
		}
		if (!flag && IsOnlineMode(config) && !string.IsNullOrWhiteSpace(config.LicenseKey))
		{
			flag = Task.Run(() => VerifyOnlineAsync(config)).GetAwaiter().GetResult();
		}
		startupAccessResult.Licensed = flag;
		if (!flag)
		{
			if (isFromStudentSettings)
			{
				startupAccessResult.DirectShutdown = true;
				return startupAccessResult;
			}
			startupAccessResult.NeedLicenseDialog = true;
		}
		return startupAccessResult;
	}
}
