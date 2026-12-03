namespace TeacherApp.Models;

public enum DeviceFinalStatus
{
	Absent,
	Offline,
	Active,
	AutoClickSuspected,
	ScriptOperationSuspected,
	ScriptKeySuspected,
	ScriptHangSuspected,
	ScreenFrozen,
	WindowCycling,
	ReadingWithoutMouse,
	HangSuspected,
	Idle,
	Away
}
