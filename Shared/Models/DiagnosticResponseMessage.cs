using Shared.Enums;

namespace Shared.Models;

public class DiagnosticResponseMessage : BaseMessage
{
	public int DisconnectShutdownCountdownSeconds { get; set; }

	public int DisconnectShutdownTier { get; set; }

	public bool DisconnectShutdownEnabled { get; set; }

	public bool IsKbdDriverInstalled { get; set; }

	public bool IsKbdDriverRunning { get; set; }

	public bool IsKeyboardBlocked { get; set; }

	public bool IsProcDriverInstalled { get; set; }

	public bool IsProcDriverRunning { get; set; }

	public bool IsProcessProtected { get; set; }

	public bool IsNetDriverInstalled { get; set; }

	public bool IsNetDriverRunning { get; set; }

	public int NetFilterMode { get; set; }

	public bool KernelBlockAllKeys { get; set; }

	public bool ObCallbacksActive { get; set; }

	public int BlockedTerminateCount { get; set; }

	public int ProtectedPidCount { get; set; }

	public bool IsInputBlocked { get; set; }

	public bool IsTaskMgrDisabled { get; set; }

	public bool IsAccessibilityDisabled { get; set; }

	public bool IsKeyboardHookEnabled { get; set; }

	public bool IsBroadcastActive { get; set; }

	public bool IsBroadcastWindowMode { get; set; }

	public DiagnosticResponseMessage()
	{
		base.Type = CommandType.DiagnosticResponse;
	}
}
