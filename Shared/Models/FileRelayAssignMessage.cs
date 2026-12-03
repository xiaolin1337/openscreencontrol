using System.Collections.Generic;
using Shared.Enums;

namespace Shared.Models;

public class FileRelayAssignMessage : BaseMessage
{
	public string FileId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public List<PeerTarget> RelayTargets { get; set; } = new List<PeerTarget>();

	public FileRelayAssignMessage()
	{
		base.Type = CommandType.FileRelayAssign;
	}
}
