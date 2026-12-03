using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class QuizQuestionStat : ObservableObject
{
	[ObservableProperty]
	private string _type = string.Empty;

	[ObservableProperty]
	private int _answered;

	[ObservableProperty]
	private int _correct;

	public int Q { get; set; }

	public double CorrectRate
	{
		get
		{
			if (Answered > 0)
			{
				return (double)Correct * 100.0 / (double)Answered;
			}
			return 0.0;
		}
	}

	public string RateDisplay
	{
		get
		{
			if (Answered > 0)
			{
				return $"{CorrectRate:0}%（{Correct}/{Answered}）";
			}
			return "-";
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string Type
	{
		get
		{
			return _type;
		}
		[MemberNotNull("_type")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_type, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Type);
				_type = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Type);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Answered
	{
		get
		{
			return _answered;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_answered, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Answered);
				_answered = value;
				OnAnsweredChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Answered);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int Correct
	{
		get
		{
			return _correct;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_correct, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Correct);
				_correct = value;
				OnCorrectChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Correct);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnAnsweredChanged(int value)
	{
		OnPropertyChanged("CorrectRate");
		OnPropertyChanged("RateDisplay");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnCorrectChanged(int value)
	{
		OnPropertyChanged("CorrectRate");
		OnPropertyChanged("RateDisplay");
	}
}
