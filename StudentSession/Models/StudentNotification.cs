using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace StudentAgent.Models;

public class StudentNotification : ObservableObject
{
	[ObservableProperty]
	private bool _isRead;

	public string Title { get; set; } = string.Empty;

	public string Content { get; set; } = string.Empty;

	public DateTime Time { get; set; } = DateTime.Now;

	public int TargetTabIndex { get; set; } = -1;

	public bool HasTargetTab => TargetTabIndex >= 0;

	public string TimeText => Time.ToString("HH:mm:ss");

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
