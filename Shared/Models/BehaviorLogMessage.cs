using Shared.Enums;

namespace Shared.Models;

public class BehaviorLogMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public string Action { get; set; } = string.Empty;

	public string Detail { get; set; } = string.Empty;

	public string Severity { get; set; } = "Normal";

	public BehaviorLogMessage()
	{
		base.Type = CommandType.BehaviorLog;
	}
}
