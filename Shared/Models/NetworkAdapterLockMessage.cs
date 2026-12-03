using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class NetworkAdapterLockMessage : BaseMessage
{
	public bool Locked { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public NetworkAdapterLockMessage()
	{
		base.Type = CommandType.NetworkAdapterLock;
	}
}
