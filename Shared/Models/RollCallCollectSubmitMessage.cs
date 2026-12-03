using Shared.Enums;

namespace Shared.Models;

public class RollCallCollectSubmitMessage : BaseMessage
{
	public string StudentNumber { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public int RollCallNumber { get; set; }

	public RollCallCollectSubmitMessage()
	{
		base.Type = CommandType.RollCallCollectSubmit;
	}
}
