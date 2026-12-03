using System;
using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class FileCollectRequestMessage : BaseMessage
{
	public string Title { get; set; } = string.Empty;

	public List<string> AllowedExtensions { get; set; } = new List<string>();

	public DateTime Deadline { get; set; }

	public string CollectionId { get; set; } = string.Empty;

	public bool IsSubmissionGracePeriod { get; set; }

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public string CollectMode { get; set; } = "SingleFile";

	public string NamingMode { get; set; } = "StudentName";

	public int MaxFileSizeMB { get; set; } = 50;

	public FileCollectRequestMessage()
	{
		base.Type = CommandType.FileCollectRequest;
	}
}
