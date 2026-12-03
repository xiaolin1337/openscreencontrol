using Newtonsoft.Json;

namespace TeacherApp.Services;

public class ScheduleMatchItem
{
	[JsonProperty("id")]
	public int Id { get; set; }

	[JsonProperty("semester")]
	public string Semester { get; set; } = string.Empty;

	[JsonProperty("room_name")]
	public string RoomName { get; set; } = string.Empty;

	[JsonProperty("weekday")]
	public int Weekday { get; set; }

	[JsonProperty("period")]
	public string Period { get; set; } = string.Empty;

	[JsonProperty("period_num")]
	public int PeriodNum { get; set; }

	[JsonProperty("weeks")]
	public string Weeks { get; set; } = string.Empty;

	[JsonProperty("course_name")]
	public string CourseName { get; set; } = string.Empty;

	[JsonProperty("teacher_name")]
	public string TeacherName { get; set; } = string.Empty;

	[JsonProperty("class_name")]
	public string ClassName { get; set; } = string.Empty;

	[JsonProperty("student_count")]
	public int StudentCount { get; set; }

	[JsonProperty("is_active_week")]
	public bool IsActiveWeek { get; set; }
}
