using System.Text.Json.Serialization;
using Newtonsoft.Json;
using Shared.Enums;

namespace Shared.Models;

public class FileSubmitChunkMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public int ChunkIndex { get; set; }

	public int TotalChunks { get; set; }

	[Newtonsoft.Json.JsonIgnore]
	[System.Text.Json.Serialization.JsonIgnore]
	public byte[]? RawPayload { get; set; }

	public FileSubmitChunkMessage()
	{
		base.Type = CommandType.FileSubmitChunk;
	}
}
