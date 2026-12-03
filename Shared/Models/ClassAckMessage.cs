using Shared.Enums;

namespace Shared.Models;

public class ClassAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public ClassAckMessage(CommandType ackType)
	{
		base.Type = ackType;
	}
}
