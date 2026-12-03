using Shared.Enums;

namespace Shared.Models;

public class RollCallCollectRejectMessage : BaseMessage
{
	public string ConflictStudentName { get; set; } = string.Empty;

	public string Reason { get; set; } = string.Empty;

	public RollCallCollectRejectMessage()
	{
		base.Type = CommandType.RollCallCollectReject;
	}
}
