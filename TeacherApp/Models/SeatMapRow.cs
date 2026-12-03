using System.Collections.Generic;

namespace TeacherApp.Models;

public sealed class SeatMapRow
{
	public int RowNumber { get; init; }

	public double GapAfter { get; init; }

	public bool HasHorizontalAisle => GapAfter > 10.0;

	public List<SeatMapCell> Cells { get; init; } = new List<SeatMapCell>();

	public string RowLabel => $"第 {RowNumber} 排";
}
