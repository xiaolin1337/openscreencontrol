using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class SilenceOffMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public SilenceOffMessage()
	{
		base.Type = CommandType.SilenceOff;
	}
}
