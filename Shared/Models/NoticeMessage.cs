using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class NoticeMessage : BaseMessage
{
	public string Title { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public int DismissDelay { get; set; }

	public NoticeMessage()
	{
		base.Type = CommandType.SendNotice;
	}
}
