using System.Text.Json.Serialization;

namespace TeacherApp.Models;

public class DeviceSnapshotItem
{
	public string? class_name { get; set; }

	public string? student_number { get; set; }

	public string? student_name { get; set; }

	public string? host_name { get; set; }

	public string? device_name { get; set; }

	public string? ip_address { get; set; }

	public string? status { get; set; }

	public string? active_status { get; set; }

	public int idle_seconds { get; set; }

	public int idle_minutes { get; set; }

	public int away_minutes { get; set; }

	public int classroom_score { get; set; }

	public bool has_violation { get; set; }

	public int violation_count { get; set; }

	public int max_continuous_idle_minutes { get; set; }

	public int cumulative_idle_minutes { get; set; }

	public int online_minutes { get; set; }

	public string? first_online_time { get; set; }

	public int late_minutes { get; set; }

	public string? class_start_time { get; set; }

	public int attention_event_count { get; set; }

	public int score_delta_total { get; set; }

	public int auto_idle_deduction { get; set; }

	public int manual_deduction { get; set; }

	public double cpu_usage { get; set; }

	public double memory_mb { get; set; }

	public bool is_virtual { get; set; }

	[JsonIgnore]
	public string? client_id { get; set; }
}
