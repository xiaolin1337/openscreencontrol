namespace TeacherApp.Models;

public class RandomCallCandidate
{
	public string StudentName { get; set; } = string.Empty;

	public string StudentNumber { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string SeatNumberText { get; set; } = string.Empty;

	public bool IsOnline { get; set; }

	public bool IsExcused { get; set; }

	public string StatusLabel { get; set; } = string.Empty;

	public AttendanceStudentInfo? AttendanceInfo { get; set; }

	public DeviceInfo? Device { get; set; }
}
