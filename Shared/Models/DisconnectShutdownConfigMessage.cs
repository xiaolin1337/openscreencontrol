using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class DisconnectShutdownConfigMessage : BaseMessage
{
	public int ShutdownMinutes { get; set; }

	public int WarningMinutes { get; set; }

	public bool Enabled { get; set; } = true;

	public int Tier { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public DisconnectShutdownConfigMessage()
	{
		base.Type = CommandType.DisconnectShutdownConfig;
	}
}
