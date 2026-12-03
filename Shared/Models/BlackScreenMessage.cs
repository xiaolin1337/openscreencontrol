using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class BlackScreenMessage : BaseMessage
{
	public string DisplayText { get; set; } = "教师已开启黑屏，请认真听讲";

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public BlackScreenMessage()
	{
		base.Type = CommandType.BlackScreen;
	}
}
