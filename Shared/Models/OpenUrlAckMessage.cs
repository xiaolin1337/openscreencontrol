using Shared.Enums;

namespace Shared.Models;

public class OpenUrlAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public string Reason { get; set; } = string.Empty;

	public OpenUrlAckMessage()
	{
		base.Type = CommandType.OpenUrlAck;
	}
}
