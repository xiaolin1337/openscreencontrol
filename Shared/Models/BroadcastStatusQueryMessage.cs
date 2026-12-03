using Shared.Enums;

namespace Shared.Models;

public class BroadcastStatusQueryMessage : BaseMessage
{
	public BroadcastStatusQueryMessage()
	{
		base.Type = CommandType.BroadcastStatusQuery;
	}
}
