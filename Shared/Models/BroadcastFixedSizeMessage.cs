using Shared.Enums;

namespace Shared.Models;

public class BroadcastFixedSizeMessage : BaseMessage
{
	public bool IsFixedSize { get; set; }

	public BroadcastFixedSizeMessage()
	{
		base.Type = CommandType.BroadcastFixedSize;
	}
}
