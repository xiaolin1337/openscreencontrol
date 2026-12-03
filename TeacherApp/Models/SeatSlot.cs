namespace TeacherApp.Models;

public class SeatSlot
{
	public int Row { get; set; }

	public int Col { get; set; }

	public int SeatNumber { get; set; }

	public string IpAddress { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string MacAddress { get; set; } = string.Empty;

	public bool IsDisabled { get; set; }

	public int Facing { get; set; }

	public static string GetFacingDescription(int facing)
	{
		return facing switch
		{
			1 => "背对讲台·面对面对排 (▲)", 
			2 => "侧向讲台·朝左 (◀)", 
			3 => "侧向讲台·朝右 (▶)", 
			_ => "面向讲台 (▼)", 
		};
	}

	public static string GetFacingTag(int facing)
	{
		return facing switch
		{
			1 => "▲面对面", 
			2 => "◀朝左", 
			3 => "▶朝右", 
			_ => "▼朝讲台", 
		};
	}
}
