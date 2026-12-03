using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class P2PChunkRequestMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public int TotalChunks { get; set; }

	public List<int> RequestedChunks { get; set; } = new List<int>();

	public PeerTarget SourcePeer { get; set; } = new PeerTarget();

	public P2PChunkRequestMessage()
	{
		base.Type = CommandType.P2PChunkRequest;
	}
}
