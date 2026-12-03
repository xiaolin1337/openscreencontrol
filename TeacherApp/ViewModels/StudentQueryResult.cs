namespace TeacherApp.ViewModels;

internal sealed class StudentQueryResult
{
	public string StudentNumber { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public bool NotFound { get; set; }
}
