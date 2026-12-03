using Newtonsoft.Json;

namespace TeacherApp.Services;

public class OfflineLicensePayload
{
	[JsonProperty("v")]
	public int Version { get; set; } = 1;

	[JsonProperty("mid")]
	public string Mid { get; set; } = string.Empty;

	[JsonProperty("stu")]
	public int Stu { get; set; } = 30;

	[JsonProperty("dev")]
	public int Dev { get; set; } = 1;

	[JsonProperty("exp")]
	public string Exp { get; set; } = string.Empty;

	[JsonProperty("type")]
	public string Type { get; set; } = "trial";

	[JsonProperty("school")]
	public string School { get; set; } = string.Empty;

	[JsonProperty("iat")]
	public string Iat { get; set; } = string.Empty;
}
