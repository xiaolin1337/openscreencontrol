namespace TeacherApp.Models;

public class AttendanceSnapshotItem
{
	public string? student_number { get; set; }

	public string? student_name { get; set; }

	public string? class_name { get; set; }

	public string? status { get; set; }

	public bool is_present { get; set; }
}
