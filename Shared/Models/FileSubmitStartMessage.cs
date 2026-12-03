using Shared.Enums;

namespace Shared.Models;

public class FileSubmitStartMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string HostName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string CollectionId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public int TotalChunks { get; set; }

	public int ChunkSize { get; set; }

	public bool IsFolderItem { get; set; }

	public string RelativePath { get; set; } = string.Empty;

	public FileSubmitStartMessage()
	{
		base.Type = CommandType.FileSubmitStart;
	}
}
