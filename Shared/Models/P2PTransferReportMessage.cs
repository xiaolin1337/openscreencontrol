using Shared.Enums;

namespace Shared.Models;

public class P2PTransferReportMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public string SourceClientId { get; set; } = string.Empty;

	public int ChunksFetched { get; set; }

	public int TotalOwned { get; set; }

	public int TotalChunks { get; set; }

	public P2PTransferReportMessage()
	{
		base.Type = CommandType.P2PTransferReport;
	}
}
