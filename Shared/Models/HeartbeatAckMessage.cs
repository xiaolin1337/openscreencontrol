using System;
using Shared.Enums;

namespace Shared.Models;

public class HeartbeatAckMessage : BaseMessage
{
	public DateTime ServerTime { get; set; } = DateTime.Now;

	public bool EnableClickFrequencyDetection { get; set; } = true;

	public int PeakClicksPerSecondThreshold { get; set; } = 6;

	public int ClickFrequency5SecThreshold { get; set; } = 15;

	public bool IsDebugMode { get; set; }

	public bool IsBroadcasting { get; set; }

	public HeartbeatAckMessage()
	{
		base.Type = CommandType.HeartbeatAck;
	}
}
