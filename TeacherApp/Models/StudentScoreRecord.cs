using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace TeacherApp.Models;

public class StudentScoreRecord
{
	public string StudentNumber { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public int ClassroomScore { get; set; } = 100;

	public List<ScoreChangeRecord> ScoreHistory { get; set; } = new List<ScoreChangeRecord>();

	public DateTime? FirstOnlineTime { get; set; }

	public int OnlineTotalSeconds { get; set; }

	[JsonIgnore]
	public DateTime LastOnlineHeartbeatTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public DateTime LastIdleScoreDeductTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public DateTime ContinuousActiveStartTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public DateTime IdleContinuousStartTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public bool HasSentIdleWarning { get; set; }

	[JsonIgnore]
	public DateTime LastActiveRewardTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public DateTime LastIdleAccumulationTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public int IdleTotalSeconds { get; set; }

	public int IdleMaxContinuousSeconds { get; set; }

	public int AttentionEventCount { get; set; }

	[JsonIgnore]
	public DateTime SchemeILastDeductTime { get; set; } = DateTime.MinValue;

	[JsonIgnore]
	public DateTime LastForbiddenWordScoreDeductTime { get; set; } = DateTime.MinValue;
}
