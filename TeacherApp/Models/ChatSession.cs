using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class ChatSession : ObservableObject
{
	[ObservableProperty]
	private string _clientId = string.Empty;

	[ObservableProperty]
	private string _studentName = string.Empty;

	[ObservableProperty]
	private string _machineName = string.Empty;

	[ObservableProperty]
	private string _lastMessage = string.Empty;

	[ObservableProperty]
	private DateTime _lastTime = DateTime.Now;

	[ObservableProperty]
	private int _unreadCount;

	public string DisplayName
	{
		get
		{
			if (!string.IsNullOrEmpty(StudentName) && !(StudentName == "未设置"))
			{
				return StudentName;
			}
			return MachineName;
		}
	}

	public bool HasCustomName
	{
		get
		{
			if (!string.IsNullOrEmpty(StudentName))
			{
				return StudentName != "未设置";
			}
			return false;
		}
	}

	public ObservableCollection<ChatItem> Messages { get; } = new ObservableCollection<ChatItem>();

	public string TimeText => LastTime.ToString("HH:mm");

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClientId
	{
		get
		{
			return _clientId;
		}
		[MemberNotNull("_clientId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_clientId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClientId);
				_clientId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClientId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentName
	{
		get
		{
			return _studentName;
		}
		[MemberNotNull("_studentName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentName);
				_studentName = value;
				OnStudentNameChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string MachineName
	{
		get
		{
			return _machineName;
		}
		[MemberNotNull("_machineName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_machineName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MachineName);
				_machineName = value;
				OnMachineNameChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MachineName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LastMessage
	{
		get
		{
			return _lastMessage;
		}
		[MemberNotNull("_lastMessage")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_lastMessage, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastMessage);
				_lastMessage = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastMessage);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime LastTime
	{
		get
		{
			return _lastTime;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_lastTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastTime);
				_lastTime = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastTime);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int UnreadCount
	{
		get
		{
			return _unreadCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_unreadCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnreadCount);
				_unreadCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnreadCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStudentNameChanged(string value)
	{
		OnPropertyChanged("DisplayName");
		OnPropertyChanged("HasCustomName");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnMachineNameChanged(string value)
	{
		OnPropertyChanged("DisplayName");
	}
}
