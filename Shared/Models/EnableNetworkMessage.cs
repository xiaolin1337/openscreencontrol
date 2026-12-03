using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class EnableNetworkMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public EnableNetworkMessage()
	{
		base.Type = CommandType.EnableNetwork;
	}
}
