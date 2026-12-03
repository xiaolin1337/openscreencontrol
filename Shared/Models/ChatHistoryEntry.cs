namespace Shared.Models;

public class ChatHistoryEntry
{
	public string SenderName { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public bool IsTeacher { get; set; }

	public long TimeTicks { get; set; }
}
