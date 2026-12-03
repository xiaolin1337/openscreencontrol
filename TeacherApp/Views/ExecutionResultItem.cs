using System.ComponentModel;

namespace TeacherApp.Views;

public class ExecutionResultItem : INotifyPropertyChanged
{
	private string _displayName = string.Empty;

	private string _statusText = "⏳ 等待响应...";

	private string _statusBg = "#FEF3C7";

	private string _statusFg = "#D97706";

	private string _detailMessage = "指令已发送，等待学生端反馈...";

	public string ClientId { get; set; } = string.Empty;

	public string DisplayName
	{
		get
		{
			return _displayName;
		}
		set
		{
			_displayName = value;
			OnPropertyChanged("DisplayName");
		}
	}

	public string IpAddress { get; set; } = string.Empty;

	public string StatusText
	{
		get
		{
			return _statusText;
		}
		set
		{
			_statusText = value;
			OnPropertyChanged("StatusText");
		}
	}

	public string StatusBg
	{
		get
		{
			return _statusBg;
		}
		set
		{
			_statusBg = value;
			OnPropertyChanged("StatusBg");
		}
	}

	public string StatusFg
	{
		get
		{
			return _statusFg;
		}
		set
		{
			_statusFg = value;
			OnPropertyChanged("StatusFg");
		}
	}

	public string DetailMessage
	{
		get
		{
			return _detailMessage;
		}
		set
		{
			_detailMessage = value;
			OnPropertyChanged("DetailMessage");
		}
	}

	public bool? IsSuccess { get; set; }

	public event PropertyChangedEventHandler? PropertyChanged;

	protected void OnPropertyChanged(string prop)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
	}
}
