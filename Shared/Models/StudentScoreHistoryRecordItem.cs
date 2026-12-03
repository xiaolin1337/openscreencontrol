using System.Collections.Generic;

namespace Shared.Models;

public class StudentScoreHistoryRecordItem
{
	public string CourseName { get; set; } = string.Empty;

	public string Week { get; set; } = string.Empty;

	public string RecordDate { get; set; } = string.Empty;

	public string Period { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public int Score { get; set; } = 100;

	public string AttendanceStatus { get; set; } = "normal";

	public string HomeworkStatus { get; set; } = "none";

	public List<string> Details { get; set; } = new List<string>();
}
