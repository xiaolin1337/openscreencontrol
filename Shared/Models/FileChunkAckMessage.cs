using Shared.Enums;

namespace Shared.Models;

public class FileChunkAckMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public int ChunkIndex { get; set; }

	public bool Success { get; set; }

	public FileChunkAckMessage()
	{
		base.Type = CommandType.FileChunkAck;
	}
}
