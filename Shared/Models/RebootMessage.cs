using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class RebootMessage : BaseMessage
{
	public int DelaySeconds { get; set; } = 60;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public RebootMessage()
	{
		base.Type = CommandType.Reboot;
	}
}
