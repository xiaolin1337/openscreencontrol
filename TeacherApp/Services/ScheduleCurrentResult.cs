using System.Collections.Generic;
using Newtonsoft.Json;

namespace TeacherApp.Services;

public class ScheduleCurrentResult
{
	[JsonProperty("code")]
	public int Code { get; set; }

	[JsonProperty("status")]
	public string Status { get; set; } = string.Empty;

	[JsonProperty("room")]
	public string Room { get; set; } = string.Empty;

	[JsonProperty("semester")]
	public string Semester { get; set; } = string.Empty;

	[JsonProperty("date")]
	public string Date { get; set; } = string.Empty;

	[JsonProperty("time")]
	public string Time { get; set; } = string.Empty;

	[JsonProperty("weekday")]
	public int Weekday { get; set; }

	[JsonProperty("week_num")]
	public int WeekNum { get; set; }

	[JsonProperty("week_label")]
	public string WeekLabel { get; set; } = string.Empty;

	[JsonProperty("current_period")]
	public string CurrentPeriod { get; set; } = string.Empty;

	[JsonProperty("current_match")]
	public ScheduleMatchItem? CurrentMatch { get; set; }

	[JsonProperty("today_schedules")]
	public List<ScheduleMatchItem>? TodaySchedules { get; set; }

	[JsonProperty("active_schedules")]
	public List<ScheduleMatchItem>? ActiveSchedules { get; set; }
}
