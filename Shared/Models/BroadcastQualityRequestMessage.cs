using Shared.Enums;

namespace Shared.Models;

public class BroadcastQualityRequestMessage : BaseMessage
{
	public double RequestedScale { get; set; } = 0.75;

	public int RequestedQuality { get; set; } = 60;

	public BroadcastQualityRequestMessage()
	{
		base.Type = CommandType.BroadcastQualityRequest;
	}
}
