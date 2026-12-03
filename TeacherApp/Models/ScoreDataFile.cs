using System;
using System.Collections.Generic;

namespace TeacherApp.Models;

public class ScoreDataFile
{
	public DateTime SaveTime { get; set; }

	public List<StudentScoreRecord> Records { get; set; } = new List<StudentScoreRecord>();
}
