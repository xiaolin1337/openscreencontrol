using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class ScreenBroadcastStartMessage : BaseMessage
{
	public List<string> TargetClientIds { get; set; } = new List<string>();

	public int FrameRate { get; set; } = 5;

	public int Quality { get; set; } = 50;

	public string CodecType { get; set; } = "jpeg";

	public int BitrateKbps { get; set; } = 2000;

	public string? MulticastAddress { get; set; }

	public int MulticastPort { get; set; }

	public int CaptureMode { get; set; }

	public int EncoderType { get; set; }

	public int EncoderPreset { get; set; }

	public int Crf { get; set; } = 23;

	public int KeyframeInterval { get; set; } = 150;

	public int NetworkMode { get; set; }

	public bool AllowStudentRecord { get; set; } = true;

	public bool AllowStudentYield { get; set; } = true;

	public bool AllowStudentWindowAdjust { get; set; }

	public bool IsStudentDemo { get; set; }

	public bool IsControlBroadcast { get; set; }

	public string PresenterStudentName { get; set; } = string.Empty;

	public ScreenBroadcastStartMessage()
	{
		base.Type = CommandType.ScreenBroadcastStart;
	}
}
