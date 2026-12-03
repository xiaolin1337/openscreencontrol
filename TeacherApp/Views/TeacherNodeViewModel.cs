using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TeacherApp.Views;

public class TeacherNodeViewModel : INotifyPropertyChanged
{
	private bool _isSelected;

	private bool _isAuthorized;

	public bool IsSelected
	{
		get
		{
			return _isSelected;
		}
		set
		{
			_isSelected = value;
			OnPropertyChanged("IsSelected");
		}
	}

	public string MachineId { get; set; } = "";

	public string RoomName { get; set; } = "";

	public string IpAddress { get; set; } = "";

	public string MacAddress { get; set; } = "";

	public bool IsAuthorized
	{
		get
		{
			return _isAuthorized;
		}
		set
		{
			_isAuthorized = value;
			OnPropertyChanged("IsAuthorized");
		}
	}

	public string AuthorizedAt { get; set; } = "";

	public string CreatedAt { get; set; } = "";

	public string Notes { get; set; } = "";

	public event PropertyChangedEventHandler? PropertyChanged;

	protected void OnPropertyChanged([CallerMemberName] string? name = null)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}
}
