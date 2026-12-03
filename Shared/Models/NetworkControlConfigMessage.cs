using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class NetworkControlConfigMessage : BaseMessage
{
	public bool Enabled { get; set; }

	public bool IsWhitelistMode { get; set; }

	public List<string> AppNames { get; set; } = new List<string>();

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public NetworkControlConfigMessage()
	{
		base.Type = CommandType.NetworkControlConfig;
	}
}
