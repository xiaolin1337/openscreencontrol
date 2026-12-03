namespace TeacherApp.Services;

public class LeaveRecord
{
	public string RequestId { get; set; } = string.Empty;

	public string ClientId { get; set; } = string.Empty;

	public string SenderName { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public string LeaveTypeText { get; set; } = string.Empty;

	public int LeaveDurationMinutes { get; set; }

	public string LeaveStatus { get; set; } = string.Empty;

	public long TimeTicks { get; set; }

	public long LeaveEndTimeTicks { get; set; }
}
