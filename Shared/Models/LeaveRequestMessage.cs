using System;
using Shared.Enums;

namespace Shared.Models;

public class LeaveRequestMessage : BaseMessage
{
	public string RequestId { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 12);

	public string StudentName { get; set; } = string.Empty;

	public LeaveType LeaveType { get; set; }

	public int DurationMinutes { get; set; } = 10;

	public string Reason { get; set; } = string.Empty;

	public LeaveRequestMessage()
	{
		base.Type = CommandType.LeaveRequest;
	}
}
