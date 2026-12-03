using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class HandRaiseRecord : ObservableObject
{
	[ObservableProperty]
	private DateTime? _handledTime;

	[ObservableProperty]
	private bool _isHandled;

	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string ClientId { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentNumber => StudentId;

	public string DisplayName { get; set; } = string.Empty;

	public string Question { get; set; } = string.Empty;

	public DateTime RaiseTime { get; set; } = DateTime.Now;

	public string RaiseTimeText => RaiseTime.ToString("HH:mm:ss");

	public string HandledTimeText
	{
		get
		{
			if (!HandledTime.HasValue)
			{
				return string.Empty;
			}
			return HandledTime.Value.ToString("HH:mm:ss");
		}
	}

	public string StatusText
	{
		get
		{
			if (!IsHandled)
			{
				return "待答复";
			}
			return "已答复";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime? HandledTime
	{
		get
		{
			return _handledTime;
		}
		set
		{
			if (!EqualityComparer<DateTime?>.Default.Equals(_handledTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HandledTime);
				_handledTime = value;
				OnHandledTimeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HandledTime);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHandled
	{
		get
		{
			return _isHandled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHandled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHandled);
				_isHandled = value;
				OnIsHandledChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHandled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHandledTimeChanged(DateTime? value)
	{
		OnPropertyChanged("HandledTimeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsHandledChanged(bool value)
	{
		OnPropertyChanged("StatusText");
	}
}
