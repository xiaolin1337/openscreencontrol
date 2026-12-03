using Shared.Enums;

namespace Shared.Models;

public class ExitRequestMessage : BaseMessage
{
	public string Reason { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public ExitRequestMessage()
	{
		base.Type = CommandType.ExitRequest;
	}
}
