using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ClassroomModeUpdateMessage : BaseMessage
{
	public bool DisableStudentChat { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ClassroomModeUpdateMessage()
	{
		base.Type = CommandType.ClassroomModeUpdate;
	}
}
