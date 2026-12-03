using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class GroupCreateMessage : BaseMessage
{
	public string GroupName { get; set; } = string.Empty;

	public List<string> MemberClientIds { get; set; } = new List<string>();

	public GroupCreateMessage()
	{
		base.Type = CommandType.GroupCreate;
	}
}
