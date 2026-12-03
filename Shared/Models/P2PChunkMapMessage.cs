using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class P2PChunkMapMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public List<int> OwnedChunks { get; set; } = new List<int>();

	public int P2PListenPort { get; set; }

	public P2PChunkMapMessage()
	{
		base.Type = CommandType.P2PChunkMap;
	}
}
