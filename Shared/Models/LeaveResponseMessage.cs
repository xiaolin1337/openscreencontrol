using Shared.Enums;

namespace Shared.Models;

public class LeaveResponseMessage : BaseMessage
{
	public string RequestId { get; set; } = string.Empty;

	public bool Approved { get; set; }

	public int ApprovedMinutes { get; set; }

	public string RejectReason { get; set; } = string.Empty;

	public LeaveResponseMessage()
	{
		base.Type = CommandType.LeaveResponse;
	}
}
