using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class NotificationItem : ObservableObject
{
	[ObservableProperty]
	private string _title = string.Empty;

	[ObservableProperty]
	private string _message = string.Empty;

	[ObservableProperty]
	private string _senderClientId = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor("TimeText")]
	private DateTime _time = DateTime.Now;

	[ObservableProperty]
	[NotifyPropertyChangedFor("TimeText")]
	private DateTime _firstTime = DateTime.Now;

	[ObservableProperty]
	[NotifyPropertyChangedFor("TimeText")]
	private int _duplicateCount = 1;

	[ObservableProperty]
	private NotificationPriority _priority = NotificationPriority.Normal;

	[ObservableProperty]
	private bool _isRead;

	public string TimeText
	{
		get
		{
			if (DuplicateCount > 1)
			{
				return $"{FirstTime:HH:mm:ss} - {Time:HH:mm:ss} ({DuplicateCount}次)";
			}
			return Time.ToString("HH:mm:ss");
		}
	}

	public string PriorityIcon => Priority switch
	{
		NotificationPriority.High => "\ud83d\udd34", 
		NotificationPriority.Normal => "\ud83d\udd35", 
		NotificationPriority.Low => "⚪", 
		_ => "⚪", 
	};

	public string DedupKey { get; set; } = string.Empty;

	public string Category { get; set; } = "alert";

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string Title
	{
		get
		{
			return _title;
		}
		[MemberNotNull("_title")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_title, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Title);
				_title = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Title);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string Message
	{
		get
		{
			return _message;
		}
		[MemberNotNull("_message")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_message, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Message);
				_message = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Message);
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TimeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime FirstTime
	{
		get
		{
			return _firstTime;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_firstTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.FirstTime);
				_firstTime = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FirstTime);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TimeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int DuplicateCount
	{
		get
		{
			return _duplicateCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_duplicateCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DuplicateCount);
				_duplicateCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DuplicateCount);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TimeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public NotificationPriority Priority
	{
		get
		{
			return _priority;
		}
		set
		{
			if (!EqualityComparer<NotificationPriority>.Default.Equals(_priority, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Priority);
				_priority = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Priority);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRead
	{
		get
		{
			return _isRead;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRead, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRead);
				_isRead = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRead);
			}
		}
	}
}
