using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class QuizFinalResultMessage : BaseMessage
{
	public string QuizId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public int Total { get; set; }

	public int CorrectCount { get; set; }

	public int Score { get; set; }

	public string Grade { get; set; } = string.Empty;

	public long ElapsedMs { get; set; }

	public List<QuizQuestionRecord> Records { get; set; } = new List<QuizQuestionRecord>();

	public QuizFinalResultMessage()
	{
		base.Type = CommandType.QuizFinalResult;
	}
}
