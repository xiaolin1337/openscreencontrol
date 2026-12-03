using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class QuizLeaderboardSyncMessage : BaseMessage
{
	public string QuizId { get; set; } = string.Empty;

	public List<QuizLeaderboardEntryDto> TopEntries { get; set; } = new List<QuizLeaderboardEntryDto>();

	public int TotalStudents { get; set; }

	public int FinishedCount { get; set; }

	public QuizLeaderboardSyncMessage()
	{
		base.Type = CommandType.QuizLeaderboardSync;
	}
}
