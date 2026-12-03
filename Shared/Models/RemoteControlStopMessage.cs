using Shared.Enums;

namespace Shared.Models;

public class RemoteControlStopMessage : BaseMessage
{
	public RemoteControlStopMessage()
	{
		base.Type = CommandType.RemoteControlStop;
	}
}
