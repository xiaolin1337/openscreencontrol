using System;
using System.Windows.Media;

namespace StudentAgent.Models;

public class ChatDisplayItem
{
	public string SenderName { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public DateTime Time { get; set; } = DateTime.Now;

	public bool IsTeacher { get; set; }

	public bool IsMe { get; set; }

	public bool IsPrivate { get; set; }

	public string? ImageData { get; set; }

	public bool HasImage => !string.IsNullOrEmpty(ImageData);

	public string TimeText => Time.ToString("HH:mm:ss");

	public string Avatar
	{
		get
		{
			if (!IsTeacher)
			{
				if (!IsMe)
				{
					return "\ud83d\udc64";
				}
				return "\ud83d\ude4b";
			}
			return "\ud83d\udc68\u200d\ud83c\udfeb";
		}
	}

	public ImageSource AvatarImage
	{
		get
		{
			if (!IsTeacher)
			{
				if (!IsMe)
				{
					return AvatarManager.StudentOtherAvatar;
				}
				return AvatarManager.StudentMeAvatar;
			}
			return AvatarManager.TeacherAvatar;
		}
	}

	public string FullText => $"[{TimeText}] {SenderName}: {Content}";

	public string DisplaySenderName
	{
		get
		{
			if (!IsTeacher)
			{
				return SenderName;
			}
			return "教师";
		}
	}
}
