using System;

namespace TeacherApp.Models;

public class AuditLogEntry
{
	public DateTime Timestamp { get; set; } = DateTime.Now;

	public string Operation { get; set; } = string.Empty;

	public string TargetDevices { get; set; } = string.Empty;

	public string Detail { get; set; } = string.Empty;

	public string Result { get; set; } = string.Empty;

	public bool IsUnread { get; set; }

	public string Category { get; set; } = string.Empty;
}
