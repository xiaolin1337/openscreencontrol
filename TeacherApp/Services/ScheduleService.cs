using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public static class ScheduleService
{
	private static readonly HttpClient _httpClient = new HttpClient
	{
		Timeout = TimeSpan.FromMilliseconds(1200.0)
	};

	public static async Task<ScheduleCurrentResult?> QueryCurrentScheduleAsync(string roomName, TeacherConfig config)
	{
		if (string.IsNullOrWhiteSpace(roomName))
		{
			SimpleLogger.Warn("[智能排课] 跳过排课查询：机房名称为空（未识别当前机房场地）");
			return null;
		}
		if (string.IsNullOrWhiteSpace(config?.LicenseApiUrl))
		{
			SimpleLogger.Warn("[智能排课] 跳过机房【" + roomName + "】排课查询：LicenseApiUrl 服务器地址未配置");
			return null;
		}
		try
		{
			string cleanRoom = roomName.Trim();
			if (cleanRoom.Contains("校区-"))
			{
				cleanRoom = cleanRoom.Split("校区-")[^1].Trim();
			}
			string requestUri = config.LicenseApiUrl.TrimEnd('/') + "/api/schedule/current?room=" + Uri.EscapeDataString(cleanRoom);
			HttpResponseMessage httpResponseMessage = await _httpClient.GetAsync(requestUri);
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				SimpleLogger.Warn($"[智能排课] 机房【{cleanRoom}】排课查询返回非成功状态码: {httpResponseMessage.StatusCode} {httpResponseMessage.ReasonPhrase}");
				return null;
			}
			string text = await httpResponseMessage.Content.ReadAsStringAsync();
			ScheduleCurrentResult scheduleCurrentResult = JsonConvert.DeserializeObject<ScheduleCurrentResult>(text);
			if (scheduleCurrentResult == null)
			{
				SimpleLogger.Warn("[智能排课] 机房【" + cleanRoom + "】响应解析为空 JSON: " + text);
				return null;
			}
			if (scheduleCurrentResult.CurrentMatch != null)
			{
				SimpleLogger.Info($"[智能排课] 机房【{cleanRoom}】命中当前课程: 时段[{scheduleCurrentResult.CurrentMatch.Period}], 课程[{scheduleCurrentResult.CurrentMatch.CourseName}], 班级[{scheduleCurrentResult.CurrentMatch.ClassName}], 教师[{scheduleCurrentResult.CurrentMatch.TeacherName}]");
			}
			else
			{
				int value = scheduleCurrentResult.TodaySchedules?.Count ?? 0;
				SimpleLogger.Info($"[智能排课] 机房【{cleanRoom}】当前时段无正在上课的课程（今日排课共 {value} 节）");
			}
			return scheduleCurrentResult;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[智能排课] 查询机房【" + roomName + "】智能排课异常: " + ex.Message);
			return null;
		}
	}
}
