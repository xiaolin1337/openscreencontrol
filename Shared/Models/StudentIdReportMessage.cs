using Shared.Enums;

namespace Shared.Models;

public class StudentIdReportMessage : BaseMessage
{
	public string RegistryStudentId { get; set; } = string.Empty;

	public string CurrentName { get; set; } = string.Empty;

	public StudentIdReportMessage()
	{
		base.Type = CommandType.StudentIdReport;
	}
}
