using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class OpenAppMessage : BaseMessage
{
	public string AppPath { get; set; } = string.Empty;

	public string Arguments { get; set; } = string.Empty;

	public int WindowStyle { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public OpenAppMessage()
	{
		base.Type = CommandType.OpenApp;
	}
}
