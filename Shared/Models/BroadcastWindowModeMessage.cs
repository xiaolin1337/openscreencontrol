using Shared.Enums;

namespace Shared.Models;

public class BroadcastWindowModeMessage : BaseMessage
{
	public bool IsWindowMode { get; set; }

	public BroadcastWindowLayoutMode LayoutMode { get; set; }

	public bool AllowStudentResize { get; set; }

	public bool IsFixedPosition { get; set; } = true;

	public bool IsFixedSize { get; set; } = true;

	public double CustomX { get; set; }

	public double CustomY { get; set; }

	public double CustomWidth { get; set; }

	public double CustomHeight { get; set; }

	public BroadcastWindowModeMessage()
	{
		base.Type = CommandType.BroadcastWindowMode;
	}
}
