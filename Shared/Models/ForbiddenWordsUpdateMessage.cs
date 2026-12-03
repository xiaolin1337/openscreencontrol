using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ForbiddenWordsUpdateMessage : BaseMessage
{
	public List<string> ForbiddenWords { get; set; } = new List<string>();

	public List<string> ForceTerminateWords { get; set; } = new List<string>();

	public bool LenientMode { get; set; } = true;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ForbiddenWordsUpdateMessage()
	{
		base.Type = CommandType.ForbiddenWordsUpdate;
	}
}
