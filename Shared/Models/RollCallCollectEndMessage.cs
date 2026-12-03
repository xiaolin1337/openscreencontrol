using Shared.Enums;

namespace Shared.Models;

public class RollCallCollectEndMessage : BaseMessage
{
	public bool IsCancelled { get; set; }

	public RollCallCollectEndMessage()
	{
		base.Type = CommandType.RollCallCollectEnd;
	}
}
