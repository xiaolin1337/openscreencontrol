using Shared.Enums;

namespace Shared.Models;

public class FileSubmitMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public string HostName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string CollectionId { get; set; } = string.Empty;

	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public string FileData { get; set; } = string.Empty;

	public bool IsFolderItem { get; set; }

	public string RelativePath { get; set; } = string.Empty;

	public FileSubmitMessage()
	{
		base.Type = CommandType.FileSubmit;
	}
}
