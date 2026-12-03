using Shared.Enums;

namespace Shared.Models;

public class LockScreenAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public string Reason { get; set; } = string.Empty;

	public LockScreenAckMessage()
	{
		base.Type = CommandType.LockScreenAck;
	}
}
