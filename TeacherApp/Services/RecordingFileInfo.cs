using System;

namespace TeacherApp.Services;

public class RecordingFileInfo
{
	public string Name { get; set; } = string.Empty;

	public string FilePath { get; set; } = string.Empty;

	public DateTime CreatedTime { get; set; }

	public long FileSizeBytes { get; set; }

	public string FileSizeFormatted
	{
		get
		{
			if (FileSizeBytes < 1048576)
			{
				return $"{(double)FileSizeBytes / 1024.0:F1} KB";
			}
			return $"{(double)FileSizeBytes / 1048576.0:F1} MB";
		}
	}
}
