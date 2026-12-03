using Shared.Enums;

namespace Shared.Models;

public class NameAssignmentMessage : BaseMessage
{
	public string AssignedName { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public string StudentNumber { get; set; } = string.Empty;

	public NameAssignmentMessage()
	{
		base.Type = CommandType.NameAssignment;
	}
}
