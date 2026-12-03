using Shared.Enums;

namespace Shared.Models;

public class BroadcastPauseMessage : BaseMessage
{
	public bool IsPaused { get; set; }

	public BroadcastPauseMessage()
	{
		base.Type = CommandType.BroadcastPause;
	}
}
