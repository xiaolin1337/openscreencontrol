using System.Text.Json.Serialization;

namespace TeacherApp.Models;

public class AuditLogSnapshotItem
{
	public string? time { get; set; }

	public string? operation { get; set; }

	public string? target { get; set; }

	public string? detail { get; set; }

	public string? result { get; set; }

	[JsonIgnore]
	public string? client_id { get; set; }
}
