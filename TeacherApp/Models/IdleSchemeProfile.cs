namespace TeacherApp.Models;

public class IdleSchemeProfile
{
	public bool MonitorStudentIdle { get; set; } = true;

	public int IdlePenaltyDelayMinutes { get; set; } = 5;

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

	public static IdleSchemeProfile CreateDefault()
	{
		return new IdleSchemeProfile();
	}
}
