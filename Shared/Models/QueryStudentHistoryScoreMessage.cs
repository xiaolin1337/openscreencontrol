using Shared.Enums;

namespace Shared.Models;

public class QueryStudentHistoryScoreMessage : BaseMessage
{
	public string StudentNumber { get; set; } = string.Empty;

	public int Weeks { get; set; } = 30;

	public QueryStudentHistoryScoreMessage()
	{
		base.Type = CommandType.QueryStudentHistoryScore;
	}
}
