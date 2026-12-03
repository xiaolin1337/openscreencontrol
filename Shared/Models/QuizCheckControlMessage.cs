using Shared.Enums;

namespace Shared.Models;

public class QuizCheckControlMessage : BaseMessage
{
	public string QuizId { get; set; } = string.Empty;

	public string TargetClientId { get; set; } = string.Empty;

	public string Action { get; set; } = "approve_normal";

	public string RejectReason { get; set; } = string.Empty;

	public QuizCheckControlMessage()
	{
		base.Type = CommandType.QuizCheckControl;
	}
}
