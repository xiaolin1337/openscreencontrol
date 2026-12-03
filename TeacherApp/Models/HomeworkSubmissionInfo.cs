using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class HomeworkSubmissionInfo : ObservableObject
{
	[ObservableProperty]
	private string _displayName = string.Empty;

	[ObservableProperty]
	private bool _hasSubmitted;

	[ObservableProperty]
	private int _fileCount;

	[ObservableProperty]
	[NotifyPropertyChangedFor("SizeDisplay")]
	private long _totalSize;

	[ObservableProperty]
	private DateTime? _lastSubmitTime;

	public string ClientId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string HostName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public bool IsAbsent { get; set; }

	public string SizeDisplay
	{
		get
		{
			if (TotalSize >= 1024)
			{
				if (TotalSize < 1048576)
				{
					return $"{TotalSize / 1024}KB";
				}
				return $"{(double)TotalSize / 1024.0 / 1024.0:F1}MB";
			}
			return $"{TotalSize}B";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string DisplayName
	{
		get
		{
			return _displayName;
		}
		[MemberNotNull("_displayName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_displayName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DisplayName);
				_displayName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DisplayName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasSubmitted
	{
		get
		{
			return _hasSubmitted;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasSubmitted, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasSubmitted);
				_hasSubmitted = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasSubmitted);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int FileCount
	{
		get
		{
			return _fileCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_fileCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.FileCount);
				_fileCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FileCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public long TotalSize
	{
		get
		{
			return _totalSize;
		}
		set
		{
			if (!EqualityComparer<long>.Default.Equals(_totalSize, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TotalSize);
				_totalSize = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TotalSize);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SizeDisplay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime? LastSubmitTime
	{
		get
		{
			return _lastSubmitTime;
		}
		set
		{
			if (!EqualityComparer<DateTime?>.Default.Equals(_lastSubmitTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastSubmitTime);
				_lastSubmitTime = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastSubmitTime);
			}
		}
	}
}
