using System.Collections.Generic;

namespace TeacherApp.Models;

public class RollCallVersion
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public bool IsSystem { get; set; }

	public bool IsSynced { get; set; }

	public Dictionary<string, int> Orders { get; set; } = new Dictionary<string, int>();
}
