using System.ComponentModel;

namespace StudentAgent.Models;

public class ReceivedFileItem : INotifyPropertyChanged
{
	private int _progress;

	private bool _isCompleted;

	public string FileName { get; set; } = string.Empty;

	public string SizeText { get; set; } = string.Empty;

	public string SavePath { get; set; } = string.Empty;

	public string FolderPath { get; set; } = string.Empty;

	public int Progress
	{
		get
		{
			return _progress;
		}
		set
		{
			_progress = value;
			OnPropertyChanged("Progress");
			OnPropertyChanged("IsCompleted");
		}
	}

	public bool IsCompleted
	{
		get
		{
			return _isCompleted;
		}
		set
		{
			_isCompleted = value;
			OnPropertyChanged("IsCompleted");
		}
	}

	public string StatusText
	{
		get
		{
			if (!IsCompleted)
			{
				return $"{Progress}%";
			}
			return "✅";
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	private void OnPropertyChanged(string name)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}
}
