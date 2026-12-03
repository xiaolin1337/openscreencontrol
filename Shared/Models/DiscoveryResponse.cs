using Shared.Enums;

namespace Shared.Models;

public class DiscoveryResponse : BaseMessage
{
	public string TeacherAddress { get; set; } = string.Empty;

	public int TeacherPort { get; set; }

	public string TeacherName { get; set; } = string.Empty;

	public string ClassroomToken { get; set; } = string.Empty;

	public string ClassroomId { get; set; } = string.Empty;

	public string? TeacherSubnet { get; set; }

	public int PrefixLength { get; set; }

	public string AddressSource { get; set; } = "auto";

	public string? AdvertiseInterfaceName { get; set; }

	public string? ServerHost { get; set; }

	public string? TeacherMac { get; set; }

	public DiscoveryResponse()
	{
		base.Type = CommandType.DiscoveryResponse;
	}
}
