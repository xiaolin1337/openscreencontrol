using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class DisableUsbMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public DisableUsbMessage()
	{
		base.Type = CommandType.DisableUsb;
	}
}
