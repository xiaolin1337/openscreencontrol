using Shared.Enums;

namespace Shared.Models;

public class HandRaiseMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public string Question { get; set; } = string.Empty;

	public HandRaiseMessage()
	{
		base.Type = CommandType.HandRaise;
	}
}
