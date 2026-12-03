using TeacherApp.Models;

namespace TeacherApp.Views;

public class ClassStatItem
{
	public string ClassName { get; set; } = string.Empty;

	public string DisplayClassName => ClassMatchHelper.SimplifyClassName(ClassName);

	public string ClassColor { get; set; } = "#94A3B8";

	public int Online { get; set; }

	public int Total { get; set; }

	public string SummaryText => $"{Online}/{Total} 人";

	public string RateText
	{
		get
		{
			if (Total <= 0)
			{
				return "—";
			}
			return $"{(double)Online * 100.0 / (double)Total:F0}%";
		}
	}
}
