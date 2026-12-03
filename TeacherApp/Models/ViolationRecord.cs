using System;

namespace TeacherApp.Models;

public class ViolationRecord
{
	public DateTime Time { get; set; }

	public string MatchedWord { get; set; } = string.Empty;

	public string WindowTitle { get; set; } = string.Empty;

	public string Action { get; set; } = string.Empty;
}
