using Shared.Enums;

namespace Shared.Models;

public class BroadcastStatusResponseMessage : BaseMessage
{
	public bool IsBroadcasting { get; set; }

	public bool IsStudentDemo { get; set; }

	public bool IsControlBroadcast { get; set; }

	public string PresenterStudentName { get; set; } = string.Empty;

	public BroadcastStatusResponseMessage()
	{
		base.Type = CommandType.BroadcastStatusResponse;
	}
}
