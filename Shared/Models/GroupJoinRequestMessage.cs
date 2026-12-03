using Shared.Enums;

namespace Shared.Models;

public class GroupJoinRequestMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public string GroupName { get; set; } = string.Empty;

	public GroupJoinRequestMessage()
	{
		base.Type = CommandType.GroupAssign;
	}
}
