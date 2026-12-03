using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class StudentHistoryScoreResponseMessage : BaseMessage
{
	public bool Success { get; set; }

	public string Message { get; set; } = string.Empty;

	public string StudentNumber { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string CurrentCourseName { get; set; } = string.Empty;

	public List<StudentScoreHistoryRecordItem> Records { get; set; } = new List<StudentScoreHistoryRecordItem>();

	public StudentHistoryScoreResponseMessage()
	{
		base.Type = CommandType.StudentHistoryScoreResponse;
	}
}
