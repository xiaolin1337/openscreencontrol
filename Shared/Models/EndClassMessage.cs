using Shared.Enums;

namespace Shared.Models;

public class EndClassMessage : BaseMessage
{
	public EndClassMessage()
	{
		base.Type = CommandType.EndClass;
	}
}
