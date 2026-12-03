namespace TeacherApp.Models;

public sealed class SeatMapCell
{
	public int SeatNumber { get; init; }

	public int Facing { get; init; }

	public bool IsAisle { get; init; }

	public bool IsFirstRow { get; init; }

	public bool IsDisabled { get; init; }

	public double CellWidth => IsAisle ? 28 : 154;

	public DeviceInfo? Device { get; init; }

	public string MachineName { get; init; } = string.Empty;

	public string IpAddress { get; init; } = string.Empty;

	public string FacingTag => Facing switch
	{
		1 => "▲", 
		2 => "◀", 
		3 => "▶", 
		_ => "▼", 
	};

	public string FacingBadgeText => Facing switch
	{
		1 => "▲ 面对面", 
		2 => "◀ 朝左", 
		3 => "▶ 朝右", 
		_ => "▼ 朝讲台", 
	};

	public string FacingDescription => Facing switch
	{
		1 => "背对讲台·面对面对排 (▲)", 
		2 => "侧向讲台·朝左 (◀)", 
		3 => "侧向讲台·朝右 (▶)", 
		_ => "面向讲台 (▼)", 
	};

	public string SeatLabel
	{
		get
		{
			if (SeatNumber <= 0)
			{
				return "空位";
			}
			return $"机位 #{SeatNumber:D2}";
		}
	}
}
