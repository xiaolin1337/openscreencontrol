using Shared.Enums;

namespace Shared.Models;

public class DiscoveryRequest : BaseMessage
{
	public int StudentPort { get; set; }

	public string ClassroomId { get; set; } = string.Empty;

	public DiscoveryRequest()
	{
		base.Type = CommandType.DiscoveryRequest;
	}
}
