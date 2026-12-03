using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class SetDnsMessage : BaseMessage
{
	public bool RestoreAuto { get; set; }

	public string PrimaryDns { get; set; } = "";

	public string SecondaryDns { get; set; } = "";

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public SetDnsMessage()
	{
		base.Type = CommandType.SetDns;
	}
}
