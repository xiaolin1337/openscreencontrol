using Newtonsoft.Json;
using Shared.Enums;

namespace Shared.Models;

public class ScreenBroadcastFrameMessage : BaseMessage
{
	public string ImageData { get; set; } = string.Empty;

	[JsonIgnore]
	public byte[]? BinaryFrameData { get; set; }

	public int FrameIndex { get; set; }

	public int ScreenWidth { get; set; }

	public int ScreenHeight { get; set; }

	public bool IsCompressed { get; set; }

	public string CodecType { get; set; } = "jpeg";

	public bool IsKeyFrame { get; set; }

	public ScreenBroadcastFrameMessage()
	{
		base.Type = CommandType.ScreenBroadcastFrame;
	}
}
