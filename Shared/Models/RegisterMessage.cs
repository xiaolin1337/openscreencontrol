using Shared.Enums;

namespace Shared.Models;

public class RegisterMessage : BaseMessage
{
	public const int CurrentProtocolVersion = 2;

	public int ProtocolVersion { get; set; }

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string ClassroomId { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string MacAddress { get; set; } = string.Empty;

	public RegisterMessage()
	{
		base.Type = CommandType.Register;
	}
}
