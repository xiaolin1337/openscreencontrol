using Shared.Enums;

namespace Shared.Models;

public class UnlockScreenAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public UnlockScreenAckMessage()
	{
		base.Type = CommandType.UnlockScreenAck;
	}
}
