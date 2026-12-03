using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class GroupInfo : ObservableObject
{
	[ObservableProperty]
	private string _groupName = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _memberClientIds = new ObservableCollection<string>();

	public int MemberCount => MemberClientIds.Count;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string GroupName
	{
		get
		{
			return _groupName;
		}
		[MemberNotNull("_groupName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_groupName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.GroupName);
				_groupName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.GroupName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> MemberClientIds
	{
		get
		{
			return _memberClientIds;
		}
		[MemberNotNull("_memberClientIds")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_memberClientIds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MemberClientIds);
				_memberClientIds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MemberClientIds);
			}
		}
	}
}
