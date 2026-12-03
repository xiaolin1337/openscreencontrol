using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class BroadcastQualityAdjustMessage : BaseMessage
{
	public int NewFrameRate { get; set; }

	public int NewQuality { get; set; }

	public double NewScale { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public BroadcastQualityAdjustMessage()
	{
		base.Type = CommandType.BroadcastQualityAdjust;
	}
}
