using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class DisableNetworkMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public DisableNetworkMessage()
	{
		base.Type = CommandType.DisableNetwork;
	}
}
