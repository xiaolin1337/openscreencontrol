using Shared.Enums;

namespace Shared.Models;

public class DebugLogMessage : BaseMessage
{
	public string Level { get; set; } = "INFO";

	public string Content { get; set; } = string.Empty;

	public string Source { get; set; } = string.Empty;

	public DebugLogMessage()
	{
		base.Type = CommandType.DebugLog;
	}
}
