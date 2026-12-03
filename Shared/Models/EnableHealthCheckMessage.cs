using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class EnableHealthCheckMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public EnableHealthCheckMessage()
	{
		base.Type = CommandType.EnableHealthCheck;
	}
}
