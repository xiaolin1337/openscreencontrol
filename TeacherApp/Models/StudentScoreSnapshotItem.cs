using System.Collections.Generic;

namespace TeacherApp.Models;

public class StudentScoreSnapshotItem
{
	public string? student_number { get; set; }

	public string? student_name { get; set; }

	public int classroom_score { get; set; }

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

	public List<ScoreHistorySnapshotItem> score_history { get; set; } = new List<ScoreHistorySnapshotItem>();
}
