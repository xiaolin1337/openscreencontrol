using System;
using System.Collections.Generic;

namespace Shared.Utilities;

public class ClusterConfig
{
	public int Version { get; set; } = 2;

	public List<TeacherClusterNode> TeacherNodes { get; set; } = new List<TeacherClusterNode>();

	public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
