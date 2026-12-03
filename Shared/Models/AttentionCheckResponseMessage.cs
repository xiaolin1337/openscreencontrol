using Shared.Enums;

namespace Shared.Models;

public class AttentionCheckResponseMessage : BaseMessage
{
	public string CheckId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public bool Success { get; set; }

	public int ElapsedSeconds { get; set; }

	public AttentionCheckResponseMessage()
	{
		base.Type = CommandType.AttentionCheckResponse;
	}
}
