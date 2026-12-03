using Shared.Enums;

namespace Shared.Models;

public class FileSubmitAckMessage : BaseMessage
{
	public bool Success { get; set; }

	public string Message { get; set; } = string.Empty;

	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public FileSubmitAckMessage()
	{
		base.Type = CommandType.FileSubmitAck;
	}
}
