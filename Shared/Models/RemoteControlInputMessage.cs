using Shared.Enums;

namespace Shared.Models;

public class RemoteControlInputMessage : BaseMessage
{
	public RemoteInputType InputType { get; set; }

	public double RelativeX { get; set; }

	public double RelativeY { get; set; }

	public int MouseButton { get; set; }

	public int WheelDelta { get; set; }

	public int VirtualKeyCode { get; set; }

	public RemoteControlInputMessage()
	{
		base.Type = CommandType.RemoteControlInput;
	}
}
