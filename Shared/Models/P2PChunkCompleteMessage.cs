using Shared.Enums;

namespace Shared.Models;

public class P2PChunkCompleteMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public P2PChunkCompleteMessage()
	{
		base.Type = CommandType.P2PChunkComplete;
	}
}
