using Shared.Enums;

namespace Shared.Models;

public class HeartbeatMessage : BaseMessage
{
	public ClientStatus Status { get; set; }

	public string ForegroundWindowTitle { get; set; } = string.Empty;

	public int IdleSeconds { get; set; }

	public int MouseClickCount5Min { get; set; }

	public int MouseClickCount20Sec { get; set; }

	public int PeakClicksPerSecond { get; set; }

	public int MouseClickCount5Sec { get; set; }

	public int KeyPressCount5Min { get; set; }

	public int MouseCoveragePercent { get; set; }

	public double EventIntervalStdDev { get; set; } = -1.0;

	public string ForegroundProcessName { get; set; } = string.Empty;

	public double ClickPositionStdDev { get; set; } = -1.0;

	public int ActiveKeyCount { get; set; }

	public int WindowSwitchCount5Min { get; set; }

	public int MouseRangeWidth { get; set; }

	public int MouseRangeHeight { get; set; }

	public float DominantKeyRatio { get; set; } = -1f;

	public double AvgKeyHoldMs { get; set; } = -1.0;

	public int InjectedKeyCount5Min { get; set; }

	public int InjectedMouseCount5Min { get; set; }

	public float InjectedInputRatio { get; set; } = -1f;

	public float ToggleKeyRatio { get; set; } = -1f;

	public double EventIntervalCV { get; set; } = -1.0;

	public bool HasSuspiciousProcess { get; set; }

	public string SuspiciousProcessName { get; set; } = string.Empty;

	public bool IsGatewayDisabled { get; set; }

	public bool IsBroadcasting { get; set; }

	public HeartbeatMessage()
	{
		base.Type = CommandType.Heartbeat;
	}
}
