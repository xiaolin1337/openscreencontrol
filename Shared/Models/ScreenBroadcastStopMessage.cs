using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ScreenBroadcastStopMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ScreenBroadcastStopMessage()
	{
		base.Type = CommandType.ScreenBroadcastStop;
	}
}
