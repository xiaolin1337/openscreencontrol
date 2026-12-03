using Shared.Enums;

namespace Shared.Models;

public class IdleChallengeResponseMessage : BaseMessage
{
	public int Answer { get; set; }

	public bool TimedOut { get; set; }

	public IdleChallengeResponseMessage()
	{
		base.Type = CommandType.IdleChallengeResponse;
	}
}
