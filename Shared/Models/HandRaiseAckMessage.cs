using Shared.Enums;

namespace Shared.Models;

public class HandRaiseAckMessage : BaseMessage
{
	public bool Acknowledged { get; set; }

	public HandRaiseAckMessage()
	{
		base.Type = CommandType.HandRaiseAck;
	}
}
