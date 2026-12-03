using System.Collections.Generic;

namespace TeacherApp.Models;

public class SeatNumberingOptions
{
	public bool GroupByAisles { get; set; }

	public bool GroupsRightToLeft { get; set; }

	public SeatScanAxis Axis { get; set; }

	public bool RightToLeft { get; set; }

	public bool BackToFront { get; set; }

	public bool IsSnake { get; set; }

	public int StartNumber { get; set; } = 1;

	public HashSet<SeatSlot>? TargetSlots { get; set; }
}
