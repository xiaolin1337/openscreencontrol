using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class DisableHealthCheckMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public DisableHealthCheckMessage()
	{
		base.Type = CommandType.DisableHealthCheck;
	}
}
