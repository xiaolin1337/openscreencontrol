using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Shared.Enums;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class FileDistributeWindow : Window
{
	public class FileEntry
	{
		public string FilePath { get; set; } = string.Empty;

		public string FileName { get; set; } = string.Empty;

		public long FileSize { get; set; }

		public string SizeText
		{
			get
			{
				if (FileSize >= 1024)
				{
					if (FileSize < 1048576)
					{
						return $"{(double)FileSize / 1024.0:F1} KB";
					}
					return $"{(double)FileSize / 1048576.0:F1} MB";
				}
				return $"{FileSize} B";
			}
		}
	}

	public partial class TransferStatusEntry : INotifyPropertyChanged
	{
		private int _progress;

		private string _statusText = "等待中";

		private string _icon = "\ud83d\udcc4";

		public string DisplayName { get; set; } = string.Empty;

		public string Icon
		{
			get
			{
				return _icon;
			}
			set
			{
				_icon = value;
				OnPropertyChanged("Icon");
			}
		}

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
				OnPropertyChanged("ProgressColor");
			}
		}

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

		public Brush ProgressColor
		{
			get
			{
				if (Progress < 100)
				{
					return new SolidColorBrush(Color.FromRgb(37, 99, 235));
				}
				return new SolidColorBrush(Color.FromRgb(16, 185, 129));
			}
		}

		public event PropertyChangedEventHandler? PropertyChanged;

		private void OnPropertyChanged(string name)
		{
			this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}

	public partial class StudentStatusEntry : INotifyPropertyChanged
	{
		public enum TransferState
		{
			Waiting,
			InProgress,
			Success,
			Failed
		}

		private TransferState _state;

		public string ClientId { get; set; } = string.Empty;

		public string DisplayName { get; set; } = string.Empty;

		public TransferState State
		{
			get
			{
				return _state;
			}
			set
			{
				_state = value;
				OnPropertyChanged("State");
				OnPropertyChanged("ChipBackground");
				OnPropertyChanged("TextColor");
				OnPropertyChanged("StatusIcon");
			}
		}

		public Brush ChipBackground => _state switch
		{
			TransferState.Waiting => new SolidColorBrush(Color.FromRgb(241, 245, 249)), 
			TransferState.InProgress => new SolidColorBrush(Color.FromRgb(219, 234, 254)), 
			TransferState.Success => new SolidColorBrush(Color.FromRgb(209, 250, 229)), 
			TransferState.Failed => new SolidColorBrush(Color.FromRgb(254, 226, 226)), 
			_ => new SolidColorBrush(Color.FromRgb(241, 245, 249)), 
		};

		public Brush TextColor => _state switch
		{
			TransferState.Waiting => new SolidColorBrush(Color.FromRgb(100, 116, 139)), 
			TransferState.InProgress => new SolidColorBrush(Color.FromRgb(37, 99, 235)), 
			TransferState.Success => new SolidColorBrush(Color.FromRgb(5, 150, 105)), 
			TransferState.Failed => new SolidColorBrush(Color.FromRgb(220, 38, 38)), 
			_ => new SolidColorBrush(Color.FromRgb(100, 116, 139)), 
		};

		public string StatusIcon => _state switch
		{
			TransferState.Waiting => "⏳", 
			TransferState.InProgress => "\ud83d\udce1", 
			TransferState.Success => "✅", 
			TransferState.Failed => "❌", 
			_ => "⏳", 
		};

		public event PropertyChangedEventHandler? PropertyChanged;

		private void OnPropertyChanged(string name)
		{
			this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}

	public partial class TransferHistoryEntry : INotifyPropertyChanged
	{
		private int _progress;

		private string _statusText = "传输中";

		private string _icon = "\ud83d\udce4";

		public string Key { get; set; } = string.Empty;

		public string SenderName { get; set; } = string.Empty;

		public string ReceiverName { get; set; } = string.Empty;

		public string FileName { get; set; } = string.Empty;

		public string TimeText { get; set; } = string.Empty;

		public string Icon
		{
			get
			{
				return _icon;
			}
			set
			{
				_icon = value;
				OnPropertyChanged("Icon");
			}
		}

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
				OnPropertyChanged("ProgressColor");
			}
		}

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

		public string DisplayText => $"{SenderName} → {ReceiverName}  |  {FileName}";

		public Brush ProgressColor
		{
			get
			{
				if (Progress < 100)
				{
					return new SolidColorBrush(Color.FromRgb(37, 99, 235));
				}
				return new SolidColorBrush(Color.FromRgb(16, 185, 129));
			}
		}

		public event PropertyChangedEventHandler? PropertyChanged;

		private void OnPropertyChanged(string name)
		{
			this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}

	private bool _isDistributing;

	private CancellationTokenSource? _distributeCts;














	public ObservableCollection<FileEntry> Files { get; } = new ObservableCollection<FileEntry>();

	public ObservableCollection<TransferStatusEntry> TransferStatuses { get; } = new ObservableCollection<TransferStatusEntry>();

	public ObservableCollection<StudentStatusEntry> StudentStatuses { get; } = new ObservableCollection<StudentStatusEntry>();

	public ObservableCollection<TransferHistoryEntry> TransferHistory { get; } = new ObservableCollection<TransferHistoryEntry>();

	public int FileCount => Files.Count;

	public List<string> SelectedFilePaths { get; private set; } = new List<string>();

	public bool Confirmed { get; private set; }

	public bool IsDistributing => _isDistributing;

	public MainViewModel? ViewModel { get; set; }

	public FileDistributeWindow()
	{
		InitializeComponent();
		FileListBox.ItemsSource = Files;
		TransferStatusList.ItemsSource = TransferStatuses;
		TransferHistoryList.ItemsSource = TransferHistory;
		StudentStatusList.ItemsSource = StudentStatuses;
	}

	private void AddFiles_Click(object sender, RoutedEventArgs e)
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Title = "选择要分发的文件",
			Filter = "所有文件|*.*",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			string[] fileNames = openFileDialog.FileNames;
			foreach (string filePath in fileNames)
			{
				AddFileIfNotExists(filePath);
			}
		}
	}

	private void AddFolder_Click(object sender, RoutedEventArgs e)
	{
		using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
		{
			Description = "选择要分发的文件夹",
			ShowNewFolderButton = false
		};
		if (folderBrowserDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
		{
			string[] files = Directory.GetFiles(folderBrowserDialog.SelectedPath, "*", SearchOption.AllDirectories);
			foreach (string filePath in files)
			{
				AddFileIfNotExists(filePath);
			}
		}
	}

	private void AddFileIfNotExists(string filePath)
	{
		if (File.Exists(filePath) && !Files.Any((FileEntry f) => f.FilePath == filePath))
		{
			FileInfo fileInfo = new FileInfo(filePath);
			Files.Add(new FileEntry
			{
				FilePath = filePath,
				FileName = fileInfo.Name,
				FileSize = fileInfo.Length
			});
		}
	}

	private void RemoveFile_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: FileEntry tag })
		{
			Files.Remove(tag);
		}
	}

	private void ClearList_Click(object sender, RoutedEventArgs e)
	{
		Files.Clear();
	}

	private void FileListBox_DragOver(object sender, System.Windows.DragEventArgs e)
	{
		if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
		{
			e.Effects = System.Windows.DragDropEffects.Copy;
		}
		else
		{
			e.Effects = System.Windows.DragDropEffects.None;
		}
		e.Handled = true;
	}

	private void FileListBox_Drop(object sender, System.Windows.DragEventArgs e)
	{
		if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
		{
			return;
		}
		string[] array = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
		foreach (string text in array)
		{
			if (File.Exists(text))
			{
				AddFileIfNotExists(text);
			}
			else if (Directory.Exists(text))
			{
				string[] files = Directory.GetFiles(text, "*", SearchOption.AllDirectories);
				foreach (string filePath in files)
				{
					AddFileIfNotExists(filePath);
				}
			}
		}
	}

	private async void Distribute_Click(object sender, RoutedEventArgs e)
	{
		if (Files.Count == 0)
		{
			StyledMessageBox.Show("请先添加要分发的文件", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else
		{
			if (_isDistributing)
			{
				return;
			}
			if (ViewModel == null)
			{
				SelectedFilePaths = Files.Select((FileEntry f) => f.FilePath).ToList();
				Confirmed = true;
				base.DialogResult = true;
				Close();
			}
			else
			{
				await DistributeFilesInternalAsync();
			}
		}
	}

	private async Task DistributeFilesInternalAsync()
	{
		_isDistributing = true;
		_distributeCts = new CancellationTokenSource();
		CancellationToken ct = _distributeCts.Token;
		DistributeBtn.IsEnabled = false;
		DistributeBtn.Content = "⏳ 分发中...";
		CancelBtn.Content = "⏹ 中止分发";
		ProgressPanel.Visibility = Visibility.Visible;
		HistoryPanel.Visibility = Visibility.Visible;
		TransferStatuses.Clear();
		StudentStatuses.Clear();
		if (ViewModel != null)
		{
			List<DeviceInfo> list = ViewModel.Devices.Where((DeviceInfo d) => d.IsSelected && d.Status != ClientStatus.Offline && !d.IsVirtual).ToList();
			if (list.Count == 0)
			{
				list = ViewModel.Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline && !d.IsVirtual).ToList();
			}
			foreach (DeviceInfo item3 in list)
			{
				StudentStatuses.Add(new StudentStatusEntry
				{
					ClientId = item3.ClientId,
					DisplayName = item3.DisplayName
				});
			}
		}
		StudentStatusPanel.Visibility = ((StudentStatuses.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		List<string> list2 = Files.Select((FileEntry f) => f.FilePath).ToList();
		int totalFiles = list2.Count;
		int completedFiles = 0;
		bool wasCancelled = false;
		foreach (string filePath in list2)
		{
			if (ct.IsCancellationRequested)
			{
				wasCancelled = true;
				break;
			}
			try
			{
				if (!File.Exists(filePath))
				{
					continue;
				}
				string fileName = Path.GetFileName(filePath);
				long length = new FileInfo(filePath).Length;
				string text = ((length < 1048576) ? $"{length / 1024}KB" : ((length < 1073741824) ? $"{(double)length / 1024.0 / 1024.0:F1}MB" : $"{(double)length / 1024.0 / 1024.0 / 1024.0:F2}GB"));
				TransferStatusEntry entry = new TransferStatusEntry
				{
					DisplayName = fileName + " (" + text + ")",
					Icon = "\ud83d\udce4",
					StatusText = "发送中..."
				};
				TransferStatuses.Add(entry);
				TransferHistoryEntry teacherHistEntry = new TransferHistoryEntry
				{
					Key = "teacher->" + fileName,
					SenderName = "教师",
					ReceiverName = "学生",
					FileName = fileName,
					TimeText = DateTime.Now.ToString("HH:mm:ss"),
					Icon = "\ud83d\udce4"
				};
				TransferHistory.Insert(0, teacherHistEntry);
				await ViewModel.DistributeFileWithProgressAsync(filePath, delegate(int progress)
				{
					base.Dispatcher.InvokeAsync(delegate
					{
						entry.Progress = progress;
						if (progress >= 100)
						{
							entry.StatusText = "✅ 完成";
							entry.Icon = "✅";
						}
						teacherHistEntry.Progress = progress;
						if (progress >= 100)
						{
							teacherHistEntry.StatusText = "✅ 完成";
							teacherHistEntry.Icon = "✅";
						}
						if (progress >= 100)
						{
							foreach (StudentStatusEntry item4 in StudentStatuses.Where((StudentStatusEntry s) => s.State != StudentStatusEntry.TransferState.Success))
							{
								item4.State = StudentStatusEntry.TransferState.Success;
							}
						}
					}, DispatcherPriority.Background);
				}, delegate(string blockText)
				{
					base.Dispatcher.InvokeAsync(delegate
					{
						entry.StatusText = blockText;
					}, DispatcherPriority.Background);
				}, ct, delegate(string clientId, string studentName, int studentProgress)
				{
					UpdatePeerTransferStatus(studentName, Path.GetFileName(filePath), studentProgress);
					UpdateStudentStatusChip(clientId, studentProgress);
				}, delegate(string senderClientId, string senderName, string receiverClientId, string receiverName, string fname, int receiverProgress)
				{
					UpdateS2STransferStatus(senderClientId, senderName, receiverClientId, receiverName, fname, receiverProgress);
					UpdateStudentStatusChip(receiverClientId, receiverProgress);
				});
				completedFiles++;
				OverallProgressBar.Value = (double)completedFiles * 100.0 / (double)totalFiles;
				ProgressTitle.Text = $"\ud83d\udce1 分发进度 ({completedFiles}/{totalFiles})";
			}
			catch (OperationCanceledException)
			{
				wasCancelled = true;
				TransferStatusEntry item = new TransferStatusEntry
				{
					DisplayName = Path.GetFileName(filePath),
					Icon = "⏹",
					StatusText = "已中止",
					Progress = 0
				};
				TransferStatuses.Add(item);
				break;
			}
			catch (Exception ex2)
			{
				TransferStatusEntry item2 = new TransferStatusEntry
				{
					DisplayName = Path.GetFileName(filePath),
					Icon = "❌",
					StatusText = "失败",
					Progress = 0
				};
				TransferStatuses.Add(item2);
				completedFiles++;
				OverallProgressBar.Value = (double)completedFiles * 100.0 / (double)totalFiles;
				SimpleLogger.Error("分发文件失败: " + filePath, ex2);
			}
		}
		DistributeBtn.Content = (wasCancelled ? "⏹ 已中止" : "✅ 分发完成");
		ProgressTitle.Text = (wasCancelled ? $"⏹ 已中止 ({completedFiles}/{totalFiles})" : $"✅ 分发完成 ({completedFiles}/{totalFiles})");
		if (wasCancelled)
		{
			foreach (StudentStatusEntry item5 in StudentStatuses.Where((StudentStatusEntry s) => s.State == StudentStatusEntry.TransferState.InProgress || s.State == StudentStatusEntry.TransferState.Waiting))
			{
				item5.State = StudentStatusEntry.TransferState.Failed;
			}
		}
		_isDistributing = false;
		_distributeCts?.Dispose();
		_distributeCts = null;
		CancelBtn.Content = "取消";
		Confirmed = !wasCancelled;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		if (_isDistributing)
		{
			if (StyledMessageBox.Show("确定要中止文件分发吗？", "确认中止", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				_distributeCts?.Cancel();
				ViewModel?.CancelFileDistribution();
			}
		}
		else
		{
			base.Owner?.Activate();
			Close();
		}
	}

	private void UpdateStudentStatusChip(string clientId, int progress)
	{
		base.Dispatcher.InvokeAsync(delegate
		{
			StudentStatusEntry studentStatusEntry = StudentStatuses.FirstOrDefault((StudentStatusEntry s) => s.ClientId == clientId);
			if (studentStatusEntry != null)
			{
				StudentStatusEntry.TransferState transferState = ((progress < 100) ? StudentStatusEntry.TransferState.InProgress : StudentStatusEntry.TransferState.Success);
				if (studentStatusEntry.State != transferState)
				{
					studentStatusEntry.State = transferState;
				}
			}
		}, DispatcherPriority.Background);
	}

	public void UpdatePeerTransferStatus(string studentName, string fileName, int progress)
	{
		base.Dispatcher.InvokeAsync(delegate
		{
			string key = fileName + " → " + studentName;
			TransferStatusEntry transferStatusEntry = TransferStatuses.FirstOrDefault((TransferStatusEntry s) => s.DisplayName == key);
			if (transferStatusEntry == null)
			{
				transferStatusEntry = new TransferStatusEntry
				{
					DisplayName = key,
					Icon = "\ud83d\udd04",
					StatusText = $"{progress}%"
				};
				TransferStatuses.Add(transferStatusEntry);
			}
			transferStatusEntry.Progress = Math.Max(transferStatusEntry.Progress, progress);
			transferStatusEntry.StatusText = ((progress >= 100) ? "✅ 完成" : $"{progress}%");
			if (progress >= 100)
			{
				transferStatusEntry.Icon = "✅";
			}
		}, DispatcherPriority.Background);
	}

	public void UpdateS2STransferStatus(string senderClientId, string senderName, string receiverClientId, string receiverName, string fileName, int receiverProgress)
	{
		base.Dispatcher.InvokeAsync(delegate
		{
			string statusKey = $"\ud83d\udd04 {fileName}  {senderName} → {receiverName}";
			TransferStatusEntry transferStatusEntry = TransferStatuses.FirstOrDefault((TransferStatusEntry s) => s.DisplayName == statusKey);
			if (transferStatusEntry == null)
			{
				transferStatusEntry = new TransferStatusEntry
				{
					DisplayName = statusKey,
					Icon = "\ud83d\udd04",
					StatusText = $"{receiverProgress}%"
				};
				TransferStatuses.Add(transferStatusEntry);
			}
			transferStatusEntry.Progress = receiverProgress;
			transferStatusEntry.StatusText = ((receiverProgress >= 100) ? "✅ 完成" : $"{receiverProgress}%");
			if (receiverProgress >= 100)
			{
				transferStatusEntry.Icon = "✅";
			}
			string histKey = $"{senderClientId}->{receiverClientId}->{fileName}";
			TransferHistoryEntry transferHistoryEntry = TransferHistory.FirstOrDefault((TransferHistoryEntry h) => h.Key == histKey);
			if (transferHistoryEntry == null)
			{
				transferHistoryEntry = new TransferHistoryEntry
				{
					Key = histKey,
					SenderName = senderName,
					ReceiverName = receiverName,
					FileName = fileName,
					TimeText = DateTime.Now.ToString("HH:mm:ss"),
					Icon = "\ud83d\udd04"
				};
				TransferHistory.Insert(0, transferHistoryEntry);
			}
			transferHistoryEntry.Progress = receiverProgress;
			transferHistoryEntry.StatusText = ((receiverProgress >= 100) ? "✅ 完成" : $"接收中 {receiverProgress}%");
			if (receiverProgress >= 100)
			{
				transferHistoryEntry.Icon = "✅";
			}
		}, DispatcherPriority.Background);
	}

}
