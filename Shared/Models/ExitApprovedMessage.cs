using Shared.Enums;

namespace Shared.Models;

public class ExitApprovedMessage : BaseMessage
{
	public ExitApprovedMessage()
	{
		base.Type = CommandType.ExitApproved;
	}
}
