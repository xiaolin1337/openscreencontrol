namespace Shared.Models;

public class QuizLeaderboardEntryDto
{
	public int Rank { get; set; }

	public string StudentName { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public int Score { get; set; }

	public string Grade { get; set; } = string.Empty;

	public long ElapsedMs { get; set; }

	public bool IsFinished { get; set; }
}
