using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class OpenUrlMessage : BaseMessage
{
	public string QuizId { get; set; } = string.Empty;

	public string Action { get; set; } = "open";

	public string Url { get; set; } = string.Empty;

	public string? HtmlContent { get; set; }

	public string? WindowTitle { get; set; }

	public bool AntiCheat { get; set; } = true;

	public bool IsExamMode { get; set; }

	public bool EnableExamAttentionCheck { get; set; } = true;

	public int ExamIdleMinutes { get; set; } = 5;

	public int ExamHighTrustMinutes { get; set; } = 15;

	public int ExamTimeoutSeconds { get; set; } = 30;

	public int ExamPenaltyPoints { get; set; } = 3;

	public int ExamRewardPoints { get; set; } = 2;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public int ResumeCurrent { get; set; }

	public int ResumeScore { get; set; }

	public bool EnableLeaderboard { get; set; } = true;

	public OpenUrlMessage()
	{
		base.Type = CommandType.OpenUrl;
	}
}
