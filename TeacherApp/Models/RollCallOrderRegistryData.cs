using System.Collections.Generic;

namespace TeacherApp.Models;

public class RollCallOrderRegistryData
{
	public string ActiveVersionId { get; set; } = "default";

	public List<RollCallVersion> Versions { get; set; } = new List<RollCallVersion>();
}
