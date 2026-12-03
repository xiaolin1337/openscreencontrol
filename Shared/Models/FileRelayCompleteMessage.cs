using Shared.Enums;

namespace Shared.Models;

public class FileRelayCompleteMessage : BaseMessage
{
	public string FileId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public bool Success { get; set; }

	public string Detail { get; set; } = string.Empty;

	public FileRelayCompleteMessage()
	{
		base.Type = CommandType.FileRelayComplete;
	}
}
