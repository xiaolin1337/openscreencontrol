using Shared.Enums;

namespace Shared.Models;

public class RemoteControlStartMessage : BaseMessage
{
	public RemoteControlStartMessage()
	{
		base.Type = CommandType.RemoteControlStart;
	}
}
