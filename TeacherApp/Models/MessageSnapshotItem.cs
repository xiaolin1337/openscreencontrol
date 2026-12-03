using System.Text.Json.Serialization;

namespace TeacherApp.Models;

public class MessageSnapshotItem
{
	public string? sender_name { get; set; }

	public bool is_teacher { get; set; }

	public bool is_private { get; set; }

	public string? time { get; set; }

	public string? content { get; set; }

	[JsonIgnore]
	public string? sender_client_id { get; set; }
}
