using Shared.Enums;

namespace Shared.Models;

public class StudentDemoStopMessage : BaseMessage
{
	public string PresenterStudentId { get; set; } = "";

	public string Reason { get; set; } = "";

	public StudentDemoStopMessage()
	{
		base.Type = CommandType.StudentDemoStop;
	}
}
