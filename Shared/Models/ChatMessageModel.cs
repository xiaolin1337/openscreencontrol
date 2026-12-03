using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ChatMessageModel : BaseMessage
{
	public string SenderName { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public bool IsTeacher { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public string? ImageData { get; set; }

	public ChatMessageModel()
	{
		base.Type = CommandType.ChatMessage;
	}
}
