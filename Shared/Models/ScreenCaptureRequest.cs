using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ScreenCaptureRequest : BaseMessage
{
	public int Quality { get; set; } = 30;

	public double Scale { get; set; } = 0.25;

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public ScreenCaptureRequest()
	{
		base.Type = CommandType.ScreenCaptureRequest;
	}
}
