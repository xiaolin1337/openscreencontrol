using Shared.Enums;

namespace Shared.Models;

public class RollCallCollectStartMessage : BaseMessage
{
	public int? PreviouslySubmittedNumber { get; set; }

	public RollCallCollectStartMessage()
	{
		base.Type = CommandType.RollCallCollectStart;
	}
}
