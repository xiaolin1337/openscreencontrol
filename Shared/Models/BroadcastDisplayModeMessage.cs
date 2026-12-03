using Shared.Enums;

namespace Shared.Models;

public class BroadcastDisplayModeMessage : BaseMessage
{
	public BroadcastDisplayMode DisplayMode { get; set; }

	public BroadcastDisplayModeMessage()
	{
		base.Type = CommandType.BroadcastDisplayMode;
	}
}
