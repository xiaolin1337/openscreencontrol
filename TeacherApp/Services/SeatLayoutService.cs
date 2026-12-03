using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Shared.Enums;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public static class SeatLayoutService
{
	private static readonly HttpClient _http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(5.0)
	};

	private static IEnumerable<string> GetCandidateEndpoints(string baseUrl)
	{
		string baseClean = baseUrl.TrimEnd('/');
		yield return baseClean + "/portal";
		yield return baseClean + "/api/admin/action";
		yield return baseClean + "/admin";
	}

	public static async Task<SeatLayoutConfig> LoadLayoutAsync(string? roomName, TeacherConfig? config)
	{
		SeatLayoutConfig localLayout = SeatLayoutConfig.Load(roomName);
		if (config != null && !string.IsNullOrWhiteSpace(config.LicenseApiUrl) && !string.IsNullOrWhiteSpace(roomName))
		{
			foreach (string candidateEndpoint in GetCandidateEndpoints(config.LicenseApiUrl))
			{
				try
				{
					SimpleLogger.Info("[机位排布] 正在向 LocalServer 请求机房【" + roomName + "】的机位排布...");
					JObject jObject = new JObject
					{
						["action"] = "get_room_layout",
						["room_id"] = roomName
					};
					using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, candidateEndpoint)
					{
						Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
					})
					{
						if (!string.IsNullOrWhiteSpace(config.LicenseApiKey))
						{
							request.Headers.Add("x-api-key", config.LicenseApiKey);
						}
						using HttpResponseMessage resp = await _http.SendAsync(request);
						if (resp.IsSuccessStatusCode)
						{
							string text = JObject.Parse(await resp.Content.ReadAsStringAsync())["layout_data"]?.ToString();
							if (!string.IsNullOrWhiteSpace(text) && text != "{}" && text != "[]")
							{
								SeatLayoutConfig seatLayoutConfig = SeatLayoutConfig.FromJson(text, roomName);
								if (seatLayoutConfig.Slots.Count > 0)
								{
									SimpleLogger.Info($"[机位排布] 成功从 LocalServer 获取机房【{roomName}】最新排布！(规格: {seatLayoutConfig.Rows}排×{seatLayoutConfig.Cols}列, 机位: {seatLayoutConfig.Slots.Count}台, 网段: {seatLayoutConfig.IpSubnet})");
									seatLayoutConfig.Save();
									return seatLayoutConfig;
								}
							}
							else
							{
								SimpleLogger.Info("[机位排布] LocalServer 中机房【" + roomName + "】暂无自定义机位数据 (返回空或空JSON)，沿用本地/默认排布");
							}
							break;
						}
						SimpleLogger.Warn($"[机位排布] LocalServer 响应失败: HTTP {resp.StatusCode} {resp.ReasonPhrase}");
					}
					continue;
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[机位排布] 连通 LocalServer 拉取机房【" + roomName + "】布局失败: " + ex.Message);
					continue;
				}
			}
		}
		else
		{
			SimpleLogger.Info("[机位排布] 跳过云端拉取 (LocalServer 地址未配置或机房名称为空)");
		}
		return localLayout;
	}

	public static async Task<(bool remoteSuccess, string message)> SaveLayoutAsync(SeatLayoutConfig layout, TeacherConfig? config)
	{
		layout.Save();
		if (config == null || string.IsNullOrWhiteSpace(config.LicenseApiUrl) || string.IsNullOrWhiteSpace(layout.RoomName))
		{
			return (remoteSuccess: false, message: "机位排布已更新 (未配置 LocalServer 服务端或机房名)");
		}
		string text = string.Empty;
		foreach (string candidateEndpoint in GetCandidateEndpoints(config.LicenseApiUrl))
		{
			try
			{
				JObject jObject = new JObject
				{
					["action"] = "save_room_layout",
					["room_id"] = layout.RoomName,
					["ip_prefix"] = ((!string.IsNullOrWhiteSpace(layout.IpSubnet)) ? layout.IpSubnet : string.Empty),
					["layout_data"] = layout.ToJson()
				};
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, candidateEndpoint)
				{
					Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
				};
				if (!string.IsNullOrWhiteSpace(config.LicenseApiKey))
				{
					request.Headers.Add("x-api-key", config.LicenseApiKey);
				}
				using HttpResponseMessage resp = await _http.SendAsync(request);
				if (resp.IsSuccessStatusCode)
				{
					if ((await resp.Content.ReadAsStringAsync()).Contains("unhandled action"))
					{
						text = "服务端版本较旧，尚未启用机位排布模块";
						continue;
					}
					return (remoteSuccess: true, message: "已同步保存到 LocalServer 并在本地生效！");
				}
				text = $"HTTP {resp.StatusCode}";
			}
			catch (Exception ex)
			{
				text = ex.Message;
			}
		}
		return (remoteSuccess: false, message: "本地已保存，但 LocalServer 同步未完成 (" + text + ")");
	}

	public static async Task CalibrateScreensAsync(TcpTeacherServer tcpServer, IEnumerable<DeviceInfo> devices, SeatLayoutConfig layout)
	{
		List<DeviceInfo> list = devices.Where((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Dictionary<string, int> ipToNum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> nameToNum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (SeatSlot slot in layout.Slots)
		{
			if (!string.IsNullOrWhiteSpace(slot.IpAddress))
			{
				ipToNum[slot.IpAddress] = slot.SeatNumber;
			}
			if (!string.IsNullOrWhiteSpace(slot.MachineName))
			{
				nameToNum[slot.MachineName] = slot.SeatNumber;
			}
		}
		List<DeviceInfo> list2 = (from d in list
			where !ipToNum.ContainsKey(d.IpAddress) && !nameToNum.ContainsKey(d.MachineName)
			orderby ParseIp(d.IpAddress)
			select d).ToList();
		int num = ((layout.Slots.Count <= 0) ? 1 : (layout.Slots.Max((SeatSlot s) => s.SeatNumber) + 1));
		foreach (DeviceInfo item in list2)
		{
			ipToNum[item.IpAddress] = num++;
		}
		await Task.WhenAll(((IEnumerable<DeviceInfo>)list).Select((Func<DeviceInfo, Task>)async delegate(DeviceInfo dev)
		{
			int value2;
			int value3;
			int value = (ipToNum.TryGetValue(dev.IpAddress, out value2) ? value2 : ((!nameToNum.TryGetValue(dev.MachineName, out value3)) ? 99 : value3));
			LockScreenMessage message = new LockScreenMessage
			{
				TeacherName = "__SEAT_CALIBRATION__",
				CourseName = dev.IpAddress,
				DisplayText = $"{value:D2}",
				TargetClientIds = new List<string> { dev.ClientId }
			};
			try
			{
				await tcpServer.SendToTargetsAsync(new List<string> { dev.ClientId }, message);
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[标号广播] 向 " + dev.IpAddress + " 发送标号失败: " + ex.Message);
			}
		}));
	}

	public static async Task DismissCalibrationAsync(TcpTeacherServer tcpServer, IEnumerable<DeviceInfo> devices)
	{
		List<string> list = (from d in devices
			where !d.IsVirtual && d.Status != ClientStatus.Offline
			select d.ClientId).ToList();
		if (list.Count != 0)
		{
			UnlockScreenMessage message = new UnlockScreenMessage
			{
				TargetClientIds = list
			};
			await tcpServer.SendToTargetsAsync(list, message);
		}
	}

	private static uint ParseIp(string ip)
	{
		if (IPAddress.TryParse(ip, out IPAddress address))
		{
			byte[] addressBytes = address.GetAddressBytes();
			if (addressBytes.Length == 4)
			{
				return (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
			}
		}
		return uint.MaxValue;
	}
}
