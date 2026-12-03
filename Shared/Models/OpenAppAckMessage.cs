using Shared.Enums;

namespace Shared.Models;

public class OpenAppAckMessage : BaseMessage
{
	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string AppPath { get; set; } = string.Empty;

	public bool Success { get; set; }

	public string Message { get; set; } = string.Empty;

	public OpenAppAckMessage()
	{
		base.Type = CommandType.OpenAppAck;
	}
}
