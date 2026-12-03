using Shared.Enums;

namespace Shared.Models;

public class BroadcastPermissionMessage : BaseMessage
{
	public bool AllowStudentRecord { get; set; } = true;

	public bool AllowStudentYield { get; set; } = true;

	public bool AllowStudentWindowAdjust { get; set; }

	public BroadcastPermissionMessage()
	{
		base.Type = CommandType.BroadcastPermission;
	}
}
