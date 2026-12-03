using System;

namespace StudentAgent.Models;

public class UploadHistoryItem
{
	public string FileName { get; set; } = string.Empty;

	public string HomeworkTitle { get; set; } = string.Empty;

	public long FileSize { get; set; }

	public DateTime UploadTime { get; set; }

	public bool Success { get; set; }

	public string SizeDisplay
	{
		get
		{
			if (FileSize >= 1024)
			{
				if (FileSize < 1048576)
				{
					return $"{FileSize / 1024}KB";
				}
				return $"{(double)FileSize / 1024.0 / 1024.0:F1}MB";
			}
			return $"{FileSize}B";
		}
	}

	public string TimeDisplay => UploadTime.ToString("HH:mm:ss");

	public string StatusIcon
	{
		get
		{
			if (!Success)
			{
				return "❌";
			}
			return "✅";
		}
	}
}
