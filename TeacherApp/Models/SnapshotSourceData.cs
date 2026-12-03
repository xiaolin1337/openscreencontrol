using System;
using System.Collections.Generic;

namespace TeacherApp.Models;

public class SnapshotSourceData
{
	public List<AttendanceSnapshotItem> Attendance { get; set; } = new List<AttendanceSnapshotItem>();

	public List<DeviceSnapshotItem> Devices { get; set; } = new List<DeviceSnapshotItem>();

	public List<HomeworkSubmissionSnapshotItem> Homework { get; set; } = new List<HomeworkSubmissionSnapshotItem>();

	public List<AuditLogSnapshotItem> AuditLogs { get; set; } = new List<AuditLogSnapshotItem>();

	public List<LeaveSnapshotItem> Leaves { get; set; } = new List<LeaveSnapshotItem>();

	public List<MessageSnapshotItem> Messages { get; set; } = new List<MessageSnapshotItem>();

	public List<StudentScoreSnapshotItem> Students { get; set; } = new List<StudentScoreSnapshotItem>();

	public Dictionary<string, string> ClientClassMap { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
