using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class QuizSubmissionItem : ObservableObject
{
	[ObservableProperty]
	private bool _isSelected;

	[ObservableProperty]
	[NotifyPropertyChangedFor("StatusDisplay")]
	[NotifyPropertyChangedFor("IsPending")]
	[NotifyPropertyChangedFor("IsApproved")]
	[NotifyPropertyChangedFor("IsRejected")]
	private QuizSubmissionStatus _status;

	[ObservableProperty]
	[NotifyPropertyChangedFor("StatusDisplay")]
	private bool _isAutoApproved;

	[ObservableProperty]
	private string _rejectReason = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor("ScoreDisplay")]
	[NotifyPropertyChangedFor("HasScore")]
	[NotifyPropertyChangedFor("IsPerfectScore")]
	private int _score = -1;

	private byte[]? _snapshotJpeg;

	private BitmapImage? _cachedImage;

	public string ClientId { get; set; } = string.Empty;

	public string StudentId { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string QuizId { get; set; } = string.Empty;

	public string WindowTitle { get; set; } = string.Empty;

	public DateTime SubmitTime { get; set; } = DateTime.Now;

	public string SubmitTimeDisplay => SubmitTime.ToString("HH:mm:ss");

	public bool HasScore => Score >= 0;

	public bool IsPerfectScore => Score >= 100;

	public string ScoreDisplay
	{
		get
		{
			if (Score < 0)
			{
				return "未评判";
			}
			return $"{Score}分";
		}
	}

	public byte[]? SnapshotJpeg
	{
		get
		{
			return _snapshotJpeg;
		}
		set
		{
			if (_snapshotJpeg != value)
			{
				_snapshotJpeg = value;
				_cachedImage = null;
				OnPropertyChanged("SnapshotJpeg");
				OnPropertyChanged("SnapshotImage");
				OnPropertyChanged("HasSnapshot");
			}
		}
	}

	public bool HasSnapshot
	{
		get
		{
			if (SnapshotJpeg != null)
			{
				return SnapshotJpeg.Length != 0;
			}
			return false;
		}
	}

	public BitmapImage? SnapshotImage
	{
		get
		{
			if (_cachedImage != null)
			{
				return _cachedImage;
			}
			if (SnapshotJpeg == null || SnapshotJpeg.Length == 0)
			{
				return null;
			}
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.StreamSource = new MemoryStream(SnapshotJpeg);
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				_cachedImage = bitmapImage;
				return _cachedImage;
			}
			catch
			{
				return null;
			}
		}
	}

	public bool IsPending => Status == QuizSubmissionStatus.Pending;

	public bool IsApproved => Status == QuizSubmissionStatus.Approved;

	public bool IsRejected => Status == QuizSubmissionStatus.Rejected;

	public string StatusDisplay
	{
		get
		{
			if (Status == QuizSubmissionStatus.Approved && IsAutoApproved)
			{
				return "⚡ 达标自动放行";
			}
			return Status switch
			{
				QuizSubmissionStatus.Pending => "⏳ 待检查", 
				QuizSubmissionStatus.Approved => "\ud83d\udd13 已放行", 
				QuizSubmissionStatus.Rejected => "❌ 已驳回", 
				_ => "未知", 
			};
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSelected
	{
		get
		{
			return _isSelected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSelected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSelected);
				_isSelected = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSelected);
			}
		}
	}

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
	public bool IsAutoApproved
	{
		get
		{
			return _isAutoApproved;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAutoApproved, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAutoApproved);
				_isAutoApproved = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAutoApproved);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusDisplay);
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ScoreDisplay);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasScore);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsPerfectScore);
			}
		}
	}
}
