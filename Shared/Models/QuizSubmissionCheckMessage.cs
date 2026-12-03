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

	public byte[]? SnapshotJpeg { get; set; }

	public int Score { get; set; } = -1;

	public int Total { get; set; }

	public int CorrectCount { get; set; }

	public QuizSubmissionCheckMessage()
	{
		base.Type = CommandType.QuizSubmissionCheck;
	}
}
