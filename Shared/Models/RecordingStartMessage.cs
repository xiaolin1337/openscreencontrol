using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class RecordingStartMessage : BaseMessage
{
	public string SessionName { get; set; } = string.Empty;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public RecordingStartMessage()
	{
		base.Type = CommandType.RecordingStart;
	}
}
