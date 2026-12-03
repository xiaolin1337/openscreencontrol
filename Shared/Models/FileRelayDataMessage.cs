using Shared.Enums;

namespace Shared.Models;

public class FileRelayDataMessage : BaseMessage
{
	public string FileId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public string FileData { get; set; } = string.Empty;

	public int ChunkIndex { get; set; }

	public int TotalChunks { get; set; } = 1;

	public FileRelayDataMessage()
	{
		base.Type = CommandType.FileRelayData;
	}
}
