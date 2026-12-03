using Shared.Enums;

namespace Shared.Models;

public class GroupDeleteMessage : BaseMessage
{
	public string GroupName { get; set; } = string.Empty;

	public GroupDeleteMessage()
	{
		base.Type = CommandType.GroupDelete;
	}
}
