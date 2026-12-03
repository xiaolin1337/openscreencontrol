using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class WhiteScreenMessage : BaseMessage
{
	public string DisplayText { get; set; } = "教师已开启白屏，请认真听讲";

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public WhiteScreenMessage()
	{
		base.Type = CommandType.WhiteScreen;
	}
}
