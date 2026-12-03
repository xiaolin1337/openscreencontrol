using Shared.Enums;

namespace Shared.Models;

public class ClassStatusResponseMessage : BaseMessage
{
	public bool IsInClass { get; set; }

	public string CourseName { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public string TeacherName { get; set; } = string.Empty;

	public ClassStatusResponseMessage()
	{
		base.Type = CommandType.ClassStatusResponse;
	}
}
