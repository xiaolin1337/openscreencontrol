using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ProcessControlMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ProcessControlMessage()
	{
		base.Type = CommandType.ProcessControl;
	}
}
