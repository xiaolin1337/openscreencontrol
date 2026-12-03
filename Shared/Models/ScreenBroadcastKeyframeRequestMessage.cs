using Shared.Enums;

namespace Shared.Models;

public class ScreenBroadcastKeyframeRequestMessage : BaseMessage
{
	public string? Reason { get; set; }

	public ScreenBroadcastKeyframeRequestMessage()
	{
		base.Type = CommandType.ScreenBroadcastKeyframeRequest;
	}
}
