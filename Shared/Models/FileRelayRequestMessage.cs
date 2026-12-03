using Shared.Enums;

namespace Shared.Models;

public class FileRelayRequestMessage : BaseMessage
{
	public string FileId { get; set; } = string.Empty;

	public FileRelayRequestMessage()
	{
		base.Type = CommandType.FileRelayRequest;
	}
}
