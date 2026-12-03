using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class LockScreenMessage : BaseMessage
{
	public string TeacherName { get; set; } = string.Empty;

	public string CourseName { get; set; } = string.Empty;

	public string DisplayText { get; set; } = "当前为课堂锁定状态，请等待教师解除";

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public LockScreenMessage()
	{
		base.Type = CommandType.LockScreen;
	}
}
