using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class ChatItem : ObservableObject
{
	[ObservableProperty]
	private string _senderName = string.Empty;

	[ObservableProperty]
	private string _senderClientId = string.Empty;

	[ObservableProperty]
	private string _content = string.Empty;

	[ObservableProperty]
	private DateTime _time = DateTime.Now;

	[ObservableProperty]
	private bool _isTeacher;

	[ObservableProperty]
	private bool _isPrivate;

	[ObservableProperty]
	private string _targetClientId = string.Empty;

	[ObservableProperty]
	private bool _isLeaveRequest;

	[ObservableProperty]
	private string _leaveRequestId = string.Empty;

	[ObservableProperty]
	private string _leaveTypeText = string.Empty;

	[ObservableProperty]
	private int _leaveDurationMinutes;

	[ObservableProperty]
	private string _leaveStatus = string.Empty;

	[ObservableProperty]
	private string? _imageData;

	public bool HasImage => !string.IsNullOrEmpty(ImageData);

	public string TimeText => Time.ToString("HH:mm:ss");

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

	public string Avatar
	{
		get
		{
			if (!IsLeaveRequest)
			{
				if (!IsTeacher)
				{
					return "\ud83d\ude4b";
				}
				return "\ud83d\udc68\u200d\ud83c\udfeb";
			}
			return "\ud83d\udcdd";
		}
	}

	public ImageSource AvatarImage
	{
		get
		{
			if (!IsLeaveRequest)
			{
				if (!IsTeacher)
				{
					return AvatarManager.StudentMeAvatar;
				}
				return AvatarManager.TeacherAvatar;
			}
			return AvatarManager.LeaveAvatar;
		}
	}

	public string DisplayText
	{
		get
		{
			if (!IsLeaveRequest)
			{
				if (!IsTeacher)
				{
					if (IsPrivate)
					{
						return $"[{TimeText}] [私聊] {SenderName}: {Content}";
					}
					return $"[{TimeText}] {SenderName}: {Content}";
				}
				return $"[{TimeText}] [教师] {SenderName}: {Content}";
			}
			return $"[{TimeText}] [请假] {SenderName}: {Content}";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SenderName
	{
		get
		{
			return _senderName;
		}
		[MemberNotNull("_senderName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_senderName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SenderName);
				_senderName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SenderName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SenderClientId
	{
		get
		{
			return _senderClientId;
		}
		[MemberNotNull("_senderClientId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_senderClientId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SenderClientId);
				_senderClientId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SenderClientId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string Content
	{
		get
		{
			return _content;
		}
		[MemberNotNull("_content")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_content, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Content);
				_content = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Content);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime Time
	{
		get
		{
			return _time;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_time, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Time);
				_time = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Time);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsTeacher
	{
		get
		{
			return _isTeacher;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isTeacher, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsTeacher);
				_isTeacher = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsTeacher);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsPrivate
	{
		get
		{
			return _isPrivate;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isPrivate, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsPrivate);
				_isPrivate = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsPrivate);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string TargetClientId
	{
		get
		{
			return _targetClientId;
		}
		[MemberNotNull("_targetClientId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_targetClientId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TargetClientId);
				_targetClientId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TargetClientId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsLeaveRequest
	{
		get
		{
			return _isLeaveRequest;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isLeaveRequest, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsLeaveRequest);
				_isLeaveRequest = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsLeaveRequest);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LeaveRequestId
	{
		get
		{
			return _leaveRequestId;
		}
		[MemberNotNull("_leaveRequestId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_leaveRequestId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveRequestId);
				_leaveRequestId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveRequestId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LeaveTypeText
	{
		get
		{
			return _leaveTypeText;
		}
		[MemberNotNull("_leaveTypeText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_leaveTypeText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveTypeText);
				_leaveTypeText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveTypeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int LeaveDurationMinutes
	{
		get
		{
			return _leaveDurationMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_leaveDurationMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveDurationMinutes);
				_leaveDurationMinutes = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveDurationMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LeaveStatus
	{
		get
		{
			return _leaveStatus;
		}
		[MemberNotNull("_leaveStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_leaveStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveStatus);
				_leaveStatus = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string? ImageData
	{
		get
		{
			return _imageData;
		}
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_imageData, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ImageData);
				_imageData = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ImageData);
			}
		}
	}
}
