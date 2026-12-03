using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class ActiveQuizItem : ObservableObject
{
	private bool _isExamMode;

	private bool _isActive = true;

	public string QuizId { get; set; } = string.Empty;

	public string Title { get; set; } = string.Empty;

	public DateTime SentTime { get; set; } = DateTime.Now;

	public string TargetDescription { get; set; } = "全体学生";

	public List<string> TargetClientIds { get; set; } = new List<string>();

	public string HtmlContent { get; set; } = string.Empty;

	public string Url { get; set; } = string.Empty;

	public bool AntiCheat { get; set; } = true;

	public string SentTimeDisplay => SentTime.ToString("HH:mm:ss");

	public string StatusDisplay
	{
		get
		{
			if (!IsActive)
			{
				if (!IsExamMode)
				{
					return "○ 练习已收回";
				}
				return "○ 考试已收回";
			}
			if (!IsExamMode)
			{
				return "● 练习进行中";
			}
			return "\ud83d\udd12 考试进行中";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsExamMode
	{
		get
		{
			return _isExamMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isExamMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsExamMode);
				_isExamMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsExamMode);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusDisplay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsActive
	{
		get
		{
			return _isActive;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isActive, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsActive);
				_isActive = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsActive);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusDisplay);
			}
		}
	}
}
