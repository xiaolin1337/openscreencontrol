using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class RecordingStopMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public RecordingStopMessage()
	{
		base.Type = CommandType.RecordingStop;
	}
}
