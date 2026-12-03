using Shared.Enums;

namespace Shared.Models;

public class StartClassMessage : BaseMessage
{
	public string CourseName { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public string TeacherName { get; set; } = string.Empty;

	public StartClassMessage()
	{
		base.Type = CommandType.StartClass;
	}
}
