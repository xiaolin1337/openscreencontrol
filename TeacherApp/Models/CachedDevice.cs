namespace TeacherApp.Models;

public class CachedDevice
{
	public string ClientId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public string MacAddress { get; set; } = string.Empty;

	public string RegistryStudentNumber { get; set; } = string.Empty;

	public string ClassName { get; set; } = string.Empty;

	public string ThumbnailBase64 { get; set; } = string.Empty;
}
