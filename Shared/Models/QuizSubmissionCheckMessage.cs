using System;
using Shared.Enums;

namespace Shared.Models;

public class QuizSubmissionCheckMessage : BaseMessage
{
	public string QuizId { get; set; } = string.Empty;

	public string WindowTitle { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public DateTime SubmitTime { get; set; } = DateTime.Now;

	public QuizSubmissionCheckMessage()
	{
		base.Type = CommandType.QuizSubmissionCheck;
	}
}
