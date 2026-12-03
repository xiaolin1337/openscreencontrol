using System;
using System.Text.Json.Serialization;
using Shared.Enums;

namespace Shared.Models;

public class FileChunkMessage : BaseMessage
{
	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public int ChunkIndex { get; set; }

	public int TotalChunks { get; set; }

	public string ChunkData { get; set; } = string.Empty;

	[JsonIgnore]
	public byte[]? RawPayload { get; set; }

	public FileChunkMessage()
	{
		base.Type = CommandType.FileChunk;
	}

	public byte[] GetPayloadBytes()
	{
		if (RawPayload != null && RawPayload.Length != 0)
		{
			return RawPayload;
		}
		if (!string.IsNullOrEmpty(ChunkData))
		{
			return Convert.FromBase64String(ChunkData);
		}
		return Array.Empty<byte>();
	}
}
