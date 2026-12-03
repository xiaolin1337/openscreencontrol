using CommunityToolkit.Mvvm.ComponentModel;

namespace TeacherApp.Views;

public class VersionItemViewModel : ObservableObject
{
	private string _name = string.Empty;

	private bool _isSynced;

	private string _infoText = string.Empty;

	public string Id { get; set; } = string.Empty;

	public string Name
	{
		get
		{
			return _name;
		}
		set
		{
			SetProperty(ref _name, value, "Name");
		}
	}

	public bool IsSystem { get; set; }

	public bool IsSynced
	{
		get
		{
			return _isSynced;
		}
		set
		{
			SetProperty(ref _isSynced, value, "IsSynced");
		}
	}

	public string InfoText
	{
		get
		{
			return _infoText;
		}
		set
		{
			SetProperty(ref _infoText, value, "InfoText");
		}
	}
}
