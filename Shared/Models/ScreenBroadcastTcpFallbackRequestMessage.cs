using Shared.Enums;

namespace Shared.Models;

public class ScreenBroadcastTcpFallbackRequestMessage : BaseMessage
{
	public bool Enable { get; set; } = true;

	public string? Reason { get; set; }

	public ScreenBroadcastTcpFallbackRequestMessage()
	{
		base.Type = CommandType.ScreenBroadcastTcpFallbackRequest;
	}
}
