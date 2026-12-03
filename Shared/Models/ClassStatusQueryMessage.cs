using Shared.Enums;

namespace Shared.Models;

public class ClassStatusQueryMessage : BaseMessage
{
	public ClassStatusQueryMessage()
	{
		base.Type = CommandType.ClassStatusQuery;
	}
}
