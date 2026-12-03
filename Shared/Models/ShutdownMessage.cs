using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ShutdownMessage : BaseMessage
{
	public int DelaySeconds { get; set; } = 60;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ShutdownMessage()
	{
		base.Type = CommandType.Shutdown;
	}
}
