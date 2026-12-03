using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class QuizSubmissionItem : ObservableObject
{
	private QuizSubmissionStatus _status;

	private string _rejectReason = string.Empty;

	public string ClientId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string QuizId { get; set; } = string.Empty;

	public string WindowTitle { get; set; } = string.Empty;

	public DateTime SubmitTime { get; set; } = DateTime.Now;

	public string SubmitTimeDisplay => SubmitTime.ToString("HH:mm:ss");

	public bool IsPending => Status == QuizSubmissionStatus.Pending;

	public bool IsApproved => Status == QuizSubmissionStatus.Approved;

	public bool IsRejected => Status == QuizSubmissionStatus.Rejected;

	public string StatusDisplay => Status switch
	{
		QuizSubmissionStatus.Pending => "⏳ 待检查", 
		QuizSubmissionStatus.Approved => "\ud83d\udd13 已放行(自由模式)", 
		QuizSubmissionStatus.Rejected => "❌ 已驳回", 
		_ => "未知", 
	};

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public QuizSubmissionStatus Status
	{
		get
		{
			return _status;
		}
		set
		{
			if (!EqualityComparer<QuizSubmissionStatus>.Default.Equals(_status, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Status);
				_status = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Status);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusDisplay);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsPending);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsApproved);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRejected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string RejectReason
	{
		get
		{
			return _rejectReason;
		}
		[MemberNotNull("_rejectReason")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_rejectReason, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RejectReason);
				_rejectReason = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RejectReason);
			}
		}
	}
}
