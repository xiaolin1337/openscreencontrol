using Shared.Enums;

namespace Shared.Models;

public class ScreenDrawBroadcastMessage : BaseMessage
{
	public string? ImageData { get; set; }

	public ScreenDrawBroadcastMessage()
	{
		base.Type = CommandType.ScreenDrawBroadcast;
	}
}
