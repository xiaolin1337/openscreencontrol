using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class GroupAssignMessage : BaseMessage
{
	public string GroupName { get; set; } = string.Empty;

	public List<string> AvailableGroups { get; set; } = new List<string>();

	public GroupAssignMessage()
	{
		base.Type = CommandType.GroupAssign;
	}
}
