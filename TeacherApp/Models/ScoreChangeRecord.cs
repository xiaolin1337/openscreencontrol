using System;

namespace TeacherApp.Models;

public class ScoreChangeRecord
{
	public DateTime Time { get; set; }

	public int Delta { get; set; }

	public int ScoreAfter { get; set; }

	public string Reason { get; set; } = string.Empty;

	public string? EvidenceUrl { get; set; }
}
