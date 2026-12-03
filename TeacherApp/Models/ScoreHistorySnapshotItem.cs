namespace TeacherApp.Models;

public class ScoreHistorySnapshotItem
{
	public string? time { get; set; }

	public int delta { get; set; }

	public int score_after { get; set; }

	public string? reason { get; set; }

	public string? evidence_url { get; set; }
}
