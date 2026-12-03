namespace TeacherApp.Models;

public class IdleSchemeProfile
{
	public bool MonitorStudentIdle { get; set; } = true;

	public int IdlePenaltyDelayMinutes { get; set; } = 8;

	public int IdlePenaltyPoints { get; set; } = 5;

	public int IdlePenaltyIntervalMinutes { get; set; } = 5;

	public int ActiveRewardMinutes { get; set; } = 5;

	public int ActiveRewardPoints { get; set; } = 2;

	public bool EnableScheme1 { get; set; } = true;

	public bool EnableScheme2 { get; set; } = true;

	public bool EnableScheme3 { get; set; } = true;

	public bool EnableScheme9 { get; set; }

	public bool EnableScheme10 { get; set; }

	public bool EnableSchemeABCCombined { get; set; } = true;

	public int SchemeACoverageThreshold { get; set; } = 50;

	public int SchemeAMouseRangeThreshold { get; set; } = 100;

	public int SchemeBRhythmThreshold { get; set; } = 50;

	public int SchemeBFewKeysThreshold { get; set; } = 5;

	public bool SchemeBFewKeysCombineMouse { get; set; } = true;

	public int SchemeBFewKeysMouseThreshold { get; set; } = 5;

	public float SchemeBSameKeyRatio { get; set; } = 0.9f;

	public double SchemeBLongHoldMs { get; set; } = 2000.0;

	public int SchemeCSwitchThreshold { get; set; } = 5;

	public int SchemeCSwitchMinThreshold { get; set; } = 1;

	public string IdleExcludeApps { get; set; } = string.Empty;

	public string IdleOnlyApps { get; set; } = string.Empty;

	public int SchemeIDeductPoints { get; set; } = 2;

	public int SchemeICooldownMinutes { get; set; } = 10;

	public bool EnableImmediateDeductOnABCCombined { get; set; }

	public bool PauseIdlePenaltyWhileScriptSuspected { get; set; } = true;

	public bool EnableClickFrequencyDetection { get; set; } = true;

	public int ClickFrequency20SecThreshold { get; set; } = 60;

	public int PeakClicksPerSecondThreshold { get; set; } = 6;

	public int ClickFrequency5SecThreshold { get; set; } = 15;

	public int ClickFrequencyWarningBufferSeconds { get; set; } = 10;

	public bool EnableIdleActiveTimeWindow { get; set; } = true;

	public string IdleActiveTimeRanges { get; set; } = "08:10-12:00, 13:00-16:30";

	public bool EnableIdleBreakTimeSkip { get; set; } = true;

	public string IdleBreakTimeRanges { get; set; } = "10:10-10:40, 15:00-15:10";

	public string IdleDetectMode { get; set; } = "lenient";

	public static IdleSchemeProfile CreateLenient()
	{
		return new IdleSchemeProfile
		{
			IdleDetectMode = "lenient",
			MonitorStudentIdle = true,
			IdlePenaltyDelayMinutes = 8,
			IdlePenaltyPoints = 5,
			IdlePenaltyIntervalMinutes = 5,
			ActiveRewardMinutes = 5,
			ActiveRewardPoints = 2,
			EnableScheme1 = true,
			SchemeAMouseRangeThreshold = 50,
			EnableScheme2 = true,
			SchemeBFewKeysThreshold = 5,
			SchemeBFewKeysCombineMouse = true,
			SchemeBFewKeysMouseThreshold = 5,
			SchemeBSameKeyRatio = 0.9f,
			SchemeBLongHoldMs = 2000.0,
			EnableScheme3 = false,
			SchemeCSwitchMinThreshold = 0,
			EnableClickFrequencyDetection = true,
			ClickFrequency20SecThreshold = 60,
			PeakClicksPerSecondThreshold = 6,
			ClickFrequency5SecThreshold = 15,
			ClickFrequencyWarningBufferSeconds = 10
		};
	}

	public static IdleSchemeProfile CreateStrict()
	{
		return new IdleSchemeProfile
		{
			IdleDetectMode = "strict",
			MonitorStudentIdle = true,
			IdlePenaltyDelayMinutes = 5,
			IdlePenaltyPoints = 5,
			IdlePenaltyIntervalMinutes = 5,
			ActiveRewardMinutes = 5,
			ActiveRewardPoints = 2,
			EnableScheme1 = true,
			SchemeAMouseRangeThreshold = 100,
			EnableScheme2 = true,
			SchemeBFewKeysThreshold = 10,
			SchemeBFewKeysCombineMouse = false,
			SchemeBFewKeysMouseThreshold = 5,
			SchemeBSameKeyRatio = 0.8f,
			SchemeBLongHoldMs = 1500.0,
			EnableScheme3 = true,
			SchemeCSwitchMinThreshold = 1,
			EnableClickFrequencyDetection = true,
			ClickFrequency20SecThreshold = 50,
			PeakClicksPerSecondThreshold = 6,
			ClickFrequency5SecThreshold = 15,
			ClickFrequencyWarningBufferSeconds = 10
		};
	}

	public static IdleSchemeProfile CreateDefault()
	{
		return CreateLenient();
	}
}
