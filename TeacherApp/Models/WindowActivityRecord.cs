using System;

namespace TeacherApp.Models;

public class WindowActivityRecord
{
	public string WindowTitle { get; set; } = string.Empty;

	public DateTime StartTime { get; set; }

	public DateTime EndTime { get; set; }

	public string TimeRange => $"{StartTime:HH:mm} - {EndTime:HH:mm}";

	public string Duration
	{
		get
		{
			TimeSpan timeSpan = EndTime - StartTime;
			if (timeSpan.TotalMinutes >= 1.0)
			{
				return $"{timeSpan.TotalMinutes:F0}分钟";
			}
			return $"{timeSpan.TotalSeconds:F0}秒";
		}
	}
}
