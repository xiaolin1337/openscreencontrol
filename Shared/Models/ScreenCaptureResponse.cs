using System;
using Shared.Enums;

namespace Shared.Models;

public class ScreenCaptureResponse : BaseMessage
{
	public string ImageData { get; set; } = string.Empty;

	public DateTime CaptureTime { get; set; } = DateTime.Now;

	public int ScreenWidth { get; set; }

	public int ScreenHeight { get; set; }

	public ScreenCaptureResponse()
	{
		base.Type = CommandType.ScreenCaptureResponse;
	}
}
