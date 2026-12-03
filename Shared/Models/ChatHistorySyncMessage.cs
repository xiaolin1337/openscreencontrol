using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ChatHistorySyncMessage : BaseMessage
{
	public List<ChatHistoryEntry> Entries { get; set; } = new List<ChatHistoryEntry>();

	public ChatHistorySyncMessage()
	{
		base.Type = CommandType.ChatHistorySync;
	}
}
