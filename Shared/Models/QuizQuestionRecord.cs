namespace Shared.Models;

public class QuizQuestionRecord
{
	public int Q { get; set; }

	public string Type { get; set; } = string.Empty;

	public bool Correct { get; set; }

	public int Attempts { get; set; } = 1;

	public long Ms { get; set; }
}
