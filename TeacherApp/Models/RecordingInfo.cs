using System;

namespace TeacherApp.Models;

public class RecordingInfo
{
	public string Name { get; set; } = string.Empty;

	public string Path { get; set; } = string.Empty;

	public DateTime CreatedTime { get; set; }

	public int FrameCount { get; set; }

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

	public string Summary
	{
		get
		{
			if (FileSizeBytes > 0)
			{
				return $"{CreatedTime:yyyy-MM-dd HH:mm}  |  {FileSizeFormatted}  |  MP4高清视频";
			}
			return $"{CreatedTime:yyyy-MM-dd HH:mm}  |  {FrameCount} 帧";
		}
	}
}
