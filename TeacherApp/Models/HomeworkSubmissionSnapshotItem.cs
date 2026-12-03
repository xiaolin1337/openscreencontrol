namespace TeacherApp.Models;

public class HomeworkSubmissionSnapshotItem
{
	public string? student_number { get; set; }

	public string? student_name { get; set; }

	public string? host_name { get; set; }

	public string? ip_address { get; set; }

	public bool has_submitted { get; set; }

	public int file_count { get; set; }

	public long total_size { get; set; }

	public string? last_submit_time { get; set; }

	public bool is_absent { get; set; }

	public string? class_name { get; set; }
}
