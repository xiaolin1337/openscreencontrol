using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class NetworkGatewayControlMessage : BaseMessage
{
	public bool Disabled { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public List<GatewayBackupRecord>? BackupRecords { get; set; }

	public NetworkGatewayControlMessage()
	{
		base.Type = CommandType.NetworkGatewayControl;
	}
}
