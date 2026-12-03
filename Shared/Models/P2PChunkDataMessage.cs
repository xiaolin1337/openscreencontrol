using Shared.Enums;

namespace Shared.Models;

public class P2PChunkDataMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public int ChunkIndex { get; set; }

	public string ChunkData { get; set; } = string.Empty;

	public P2PChunkDataMessage()
	{
		base.Type = CommandType.P2PChunkData;
	}
}
