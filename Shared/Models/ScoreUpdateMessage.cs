using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ScoreUpdateMessage : BaseMessage
{
	public int CurrentScore { get; set; }

	public int Delta { get; set; }

	public string Reason { get; set; } = string.Empty;

	public List<ScoreHistoryEntry>? History { get; set; }

	public ScoreUpdateMessage()
	{
		base.Type = CommandType.ScoreUpdate;
	}
}
