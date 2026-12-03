using Shared.Enums;

namespace Shared.Models;

public class ExitDeniedMessage : BaseMessage
{
	public string Reason { get; set; } = "课堂进行中，暂时无法退出";

	public ExitDeniedMessage()
	{
		base.Type = CommandType.ExitDenied;
	}
}
