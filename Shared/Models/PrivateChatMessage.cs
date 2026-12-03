using Shared.Enums;

namespace Shared.Models;

public class PrivateChatMessage : BaseMessage
{
	public string SenderName { get; set; } = string.Empty;

	public string SenderId { get; set; } = string.Empty;

	public string TargetClientId { get; set; } = string.Empty;

	public string TargetName { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public bool IsTeacher { get; set; }

	public bool IsRead { get; set; }

	public string? ImageData { get; set; }

	public PrivateChatMessage()
	{
		base.Type = CommandType.PrivateChatMessage;
	}
}
