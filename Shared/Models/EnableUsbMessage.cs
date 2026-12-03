using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class EnableUsbMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public EnableUsbMessage()
	{
		base.Type = CommandType.EnableUsb;
	}
}
