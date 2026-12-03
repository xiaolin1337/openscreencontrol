using Shared.Enums;

namespace Shared.Models;

public class IdleChallengeMessage : BaseMessage
{
	public string Question { get; set; } = string.Empty;

	public int TimeoutSeconds { get; set; } = 30;

	public IdleChallengeMessage()
	{
		base.Type = CommandType.IdleChallenge;
	}
}
