using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class NetworkAdapterPolicyMessage : BaseMessage
{
	public bool DisableWifi { get; set; } = true;

	public bool KeepEthernetEnabled { get; set; } = true;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public NetworkAdapterPolicyMessage()
	{
		base.Type = CommandType.NetworkAdapterPolicy;
	}
}
