using Shared.Enums;

namespace Shared.Models;

public class CloseAppAckMessage : BaseMessage
{
	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string ProcessName { get; set; } = string.Empty;

	public bool Success { get; set; }

	public int TerminatedCount { get; set; }

	public string Message { get; set; } = string.Empty;

	public CloseAppAckMessage()
	{
		base.Type = CommandType.CloseAppAck;
	}
}
