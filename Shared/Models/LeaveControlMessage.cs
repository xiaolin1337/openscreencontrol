using Shared.Enums;

namespace Shared.Models;

public class LeaveControlMessage : BaseMessage
{
	public bool IsAllowed { get; set; }

	public LeaveControlMessage()
	{
		base.Type = CommandType.LeaveControl;
	}
}
