namespace TeacherApp.Services;

public class StartupAccessResult
{
	public bool Licensed { get; set; }

	public bool IsEmergencySession { get; set; }

	public bool DirectShutdown { get; set; }

	public string DirectShutdownMessage { get; set; } = string.Empty;

	public bool NeedLicenseDialog { get; set; }
}
