using System.Collections.Generic;

namespace TeacherApp.Models;

public class ClassSnapshotPartition
{
	public string ClassName { get; set; } = string.Empty;

	public bool IsMergedClass { get; set; }

	public List<string> MergedWith { get; set; } = new List<string>();

	public List<AttendanceSnapshotItem> Attendance { get; set; } = new List<AttendanceSnapshotItem>();

	public List<DeviceSnapshotItem> Devices { get; set; } = new List<DeviceSnapshotItem>();

	public List<HomeworkSubmissionSnapshotItem> Homework { get; set; } = new List<HomeworkSubmissionSnapshotItem>();

	public List<AuditLogSnapshotItem> AuditLogs { get; set; } = new List<AuditLogSnapshotItem>();

	public List<LeaveSnapshotItem> Leaves { get; set; } = new List<LeaveSnapshotItem>();

	public List<MessageSnapshotItem> Messages { get; set; } = new List<MessageSnapshotItem>();

	public List<StudentScoreSnapshotItem> Students { get; set; } = new List<StudentScoreSnapshotItem>();
}
