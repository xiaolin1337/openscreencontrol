namespace TeacherApp.Models;

public class LeaveSnapshotItem
{
	public string? student_name { get; set; }

	public string? sender_client_id { get; set; }

	public string? time { get; set; }

	public string? leave_type { get; set; }

	public int duration_minutes { get; set; }

	public string? status { get; set; }

	public string? content { get; set; }
}
