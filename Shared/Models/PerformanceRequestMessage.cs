using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class PerformanceRequestMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public PerformanceRequestMessage()
	{
		base.Type = CommandType.PerformanceRequest;
	}
}
