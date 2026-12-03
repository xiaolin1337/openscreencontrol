using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class SilenceOnMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public SilenceOnMessage()
	{
		base.Type = CommandType.SilenceOn;
	}
}
