using Shared.Enums;

namespace Shared.Models;

public class ForbiddenWordViolationMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public string ViolatingWindowTitle { get; set; } = string.Empty;

	public string MatchedWord { get; set; } = string.Empty;

	public string ActionTaken { get; set; } = string.Empty;

	public ForbiddenWordViolationMessage()
	{
		base.Type = CommandType.ForbiddenWordViolation;
	}
}
