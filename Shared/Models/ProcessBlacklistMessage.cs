using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ProcessBlacklistMessage : BaseMessage
{
	public List<string> BlockedProcesses { get; set; } = new List<string>();

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ProcessBlacklistMessage()
	{
		base.Type = CommandType.ProcessBlacklist;
	}
}
