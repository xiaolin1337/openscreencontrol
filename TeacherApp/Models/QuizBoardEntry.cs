using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using Shared.Models;

namespace TeacherApp.Models;

public class QuizBoardEntry : ObservableObject
{
	[ObservableProperty]
	private string _studentName = string.Empty;

	[ObservableProperty]
	private string _machineName = string.Empty;

	[ObservableProperty]
	private int _current;

	[ObservableProperty]
	private int _total;

	[ObservableProperty]
	private int _correctCount;

	[ObservableProperty]
	private int _score;

	[ObservableProperty]
	private long _elapsedMs;

	[ObservableProperty]
	private bool _isFinished;

	[ObservableProperty]
	private string _grade = string.Empty;

	[ObservableProperty]
	private bool _isSuspicious;

	[ObservableProperty]
	private DateTime _lastReportTime = DateTime.Now;

	[ObservableProperty]
	private int _rank;

	[ObservableProperty]
	private int _answeredCount;

	public string ClientId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public Dictionary<int, QuizQuestionRecord> Records { get; } = new Dictionary<int, QuizQuestionRecord>();

	public double ProgressPercent
	{
		get
		{
			if (Total > 0)
			{
				return Math.Min(100.0, (double)(IsFinished ? Total : AnsweredCount) * 100.0 / (double)Total);
			}
			return 0.0;
		}
	}

	public string ProgressText
	{
		get
		{
			if (Total > 0)
			{
				return $"{(IsFinished ? Total : AnsweredCount)}/{Total}";
			}
			return "进行中";
		}
	}

	public string ElapsedDisplay
	{
		get
		{
			TimeSpan timeSpan = TimeSpan.FromMilliseconds(Math.Max(0L, ElapsedMs));
			if (!(timeSpan.TotalHours >= 1.0))
			{
				return timeSpan.ToString("mm\\:ss");
			}
			return timeSpan.ToString("h\\:mm\\:ss");
		}
	}

	public string StatusDisplay
	{
		get
		{
			if (!IsFinished)
			{
				if (Total <= 0 && Current <= 0)
				{
					return "⏳ 已打开";
				}
				return "✏\ufe0f 作答中";
			}
			return "✅ 已完成";
		}
	}

	public string RankDisplay => Rank switch
	{
		1 => "\ud83e\udd47", 
		2 => "\ud83e\udd48", 
		3 => "\ud83e\udd49", 
		_ => (Rank > 0) ? Rank.ToString() : "-", 
	};

	public string SuspiciousDisplay
	{
		get
		{
			if (!IsSuspicious)
			{
				return string.Empty;
			}
			return "⚠\ufe0f 可疑";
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MachineName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Current
	{
		get
		{
			return _current;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_current, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Current);
				_current = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Current);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Total
	{
		get
		{
			return _total;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_total, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Total);
				_total = value;
				OnTotalChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Total);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int CorrectCount
	{
		get
		{
			return _correctCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_correctCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CorrectCount);
				_correctCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CorrectCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Score
	{
		get
		{
			return _score;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_score, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Score);
				_score = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Score);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public long ElapsedMs
	{
		get
		{
			return _elapsedMs;
		}
		set
		{
			if (!EqualityComparer<long>.Default.Equals(_elapsedMs, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ElapsedMs);
				_elapsedMs = value;
				OnElapsedMsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ElapsedMs);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsFinished
	{
		get
		{
			return _isFinished;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isFinished, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsFinished);
				_isFinished = value;
				OnIsFinishedChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsFinished);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string Grade
	{
		get
		{
			return _grade;
		}
		[MemberNotNull("_grade")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_grade, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Grade);
				_grade = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Grade);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSuspicious
	{
		get
		{
			return _isSuspicious;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSuspicious, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSuspicious);
				_isSuspicious = value;
				OnIsSuspiciousChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSuspicious);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime LastReportTime
	{
		get
		{
			return _lastReportTime;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_lastReportTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastReportTime);
				_lastReportTime = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastReportTime);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Rank
	{
		get
		{
			return _rank;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_rank, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Rank);
				_rank = value;
				OnRankChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Rank);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int AnsweredCount
	{
		get
		{
			return _answeredCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_answeredCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AnsweredCount);
				_answeredCount = value;
				OnAnsweredCountChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AnsweredCount);
			}
		}
	}

	private void NotifyDerived()
	{
		OnPropertyChanged("ProgressPercent");
		OnPropertyChanged("ProgressText");
		OnPropertyChanged("StatusDisplay");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnTotalChanged(int value)
	{
		NotifyDerived();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnElapsedMsChanged(long value)
	{
		OnPropertyChanged("ElapsedDisplay");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsFinishedChanged(bool value)
	{
		NotifyDerived();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsSuspiciousChanged(bool value)
	{
		OnPropertyChanged("SuspiciousDisplay");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnRankChanged(int value)
	{
		OnPropertyChanged("RankDisplay");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnAnsweredCountChanged(int value)
	{
		NotifyDerived();
	}
}
