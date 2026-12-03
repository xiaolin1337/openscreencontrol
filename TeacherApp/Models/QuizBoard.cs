using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class QuizBoard : ObservableObject
{
	[ObservableProperty]
	private string _title = string.Empty;

	public string QuizId { get; set; } = string.Empty;

	public ObservableCollection<QuizBoardEntry> Entries { get; } = new ObservableCollection<QuizBoardEntry>();

	public ObservableCollection<QuizQuestionStat> QuestionStats { get; } = new ObservableCollection<QuizQuestionStat>();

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
}
