using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class UnlockScreenMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public UnlockScreenMessage()
	{
		base.Type = CommandType.UnlockScreen;
	}
}
