using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Shared.Models;

public class P2PDistributionTracker
{
	public string TransferId { get; set; } = string.Empty;

	public string FileName { get; set; } = string.Empty;

	public string FilePath { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public int TotalChunks { get; set; }

	public Dictionary<string, HashSet<int>> PeerChunkMap { get; set; } = new Dictionary<string, HashSet<int>>();

	public ConcurrentDictionary<string, int> PeerPorts { get; set; } = new ConcurrentDictionary<string, int>();

	public ConcurrentDictionary<string, bool> CompletedPeers { get; set; } = new ConcurrentDictionary<string, bool>();

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public DateTime CreatedAt { get; set; } = DateTime.Now;

	public DateTime? CompletedAt { get; set; }

	[JsonIgnore]
	public ConcurrentDictionary<string, ConcurrentDictionary<string, int>> S2STransferMap { get; set; } = new ConcurrentDictionary<string, ConcurrentDictionary<string, int>>();

	[JsonIgnore]
	public Action<string, string, int>? OnPerStudentProgress { get; set; }

	[JsonIgnore]
	public Action<string, string, string, string, string, int>? OnS2STransferReport { get; set; }
}
