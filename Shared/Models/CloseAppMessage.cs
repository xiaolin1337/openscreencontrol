using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class CloseAppMessage : BaseMessage
{
	public string ProcessName { get; set; } = string.Empty;

	public bool ForceKill { get; set; } = true;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public CloseAppMessage()
	{
		base.Type = CommandType.CloseApp;
	}
}
