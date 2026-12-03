using Shared.Enums;

namespace Shared.Models;

public class RegisterAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public string SessionToken { get; set; } = string.Empty;

	public string Reason { get; set; } = string.Empty;

	public RegisterAckMessage()
	{
		base.Type = CommandType.RegisterAck;
	}
}
