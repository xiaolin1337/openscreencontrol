using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;

namespace TeacherApp.Models;

public class AttendanceStudentInfo : ObservableObject
{
	[ObservableProperty]
	private string _studentNumber = string.Empty;

	[ObservableProperty]
	private string _studentName = string.Empty;

	[ObservableProperty]
	private string _className = string.Empty;

	[ObservableProperty]
	private bool _isPresent;

	private DeviceInfo? _device;

	[ObservableProperty]
	private AttendanceStatus _status;

	[ObservableProperty]
	private int? _tempRollCallNumber;

	[ObservableProperty]
	private bool _isRollCallConflict;

	[ObservableProperty]
	private string _conflictStudentName = string.Empty;

	public DeviceInfo? Device
	{
		get
		{
			return _device;
		}
		set
		{
			if (_device != value)
			{
				_device = value;
				OnPropertyChanged("Device");
				OnPropertyChanged("PresenceLabel");
				OnPropertyChanged("PresenceColor");
				OnPropertyChanged("HasRealDevice");
			}
		}
	}

	public bool HasRealDevice
	{
		get
		{
			if (Device != null)
			{
				return !Device.IsVirtual;
			}
			return false;
		}
	}

	public bool IsHidden
	{
		get
		{
			if (Status != AttendanceStatus.Withdrawn && Status != AttendanceStatus.OnLeave && Status != AttendanceStatus.EliteClass && Status != AttendanceStatus.ProjectClass)
			{
				return Status == AttendanceStatus.LongTermOfficialLeave;
			}
			return true;
		}
	}

	public bool IsExcused
	{
		get
		{
			if (Status != AttendanceStatus.Excused && Status != AttendanceStatus.SickLeave && Status != AttendanceStatus.PersonalLeave)
			{
				return Status == AttendanceStatus.OfficialLeave;
			}
			return true;
		}
	}

	public bool IsNormal => Status == AttendanceStatus.Normal;

	public string PresenceLabel
	{
		get
		{
			if (!IsPresent)
			{
				if (!HasRealDevice)
				{
					return "未知";
				}
				return "离线";
			}
			return "在线";
		}
	}

	public string PresenceColor
	{
		get
		{
			if (!IsPresent)
			{
				if (!HasRealDevice)
				{
					return "#F59E0B";
				}
				return "#64748B";
			}
			return "#10B981";
		}
	}

	public string DisplayLabel
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(ClassName))
			{
				return ClassName + "·" + StudentName;
			}
			return StudentName;
		}
	}

	public string StatusLabel => Status switch
	{
		AttendanceStatus.Withdrawn => "退学", 
		AttendanceStatus.OnLeave => "休学", 
		AttendanceStatus.Excused => "请假", 
		AttendanceStatus.SickLeave => "病假", 
		AttendanceStatus.PersonalLeave => "事假", 
		AttendanceStatus.OfficialLeave => "公假", 
		AttendanceStatus.EliteClass => "精英班", 
		AttendanceStatus.ProjectClass => "项目班", 
		AttendanceStatus.LongTermOfficialLeave => "长期公假", 
		_ => string.Empty, 
	};

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentNumber
	{
		get
		{
			return _studentNumber;
		}
		[MemberNotNull("_studentNumber")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentNumber, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentNumber);
				_studentNumber = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentNumber);
			}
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
				OnStudentNameChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClassName
	{
		get
		{
			return _className;
		}
		[MemberNotNull("_className")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_className, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassName);
				_className = value;
				OnClassNameChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsPresent
	{
		get
		{
			return _isPresent;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isPresent, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsPresent);
				_isPresent = value;
				OnIsPresentChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsPresent);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public AttendanceStatus Status
	{
		get
		{
			return _status;
		}
		set
		{
			if (!EqualityComparer<AttendanceStatus>.Default.Equals(_status, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Status);
				_status = value;
				OnStatusChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Status);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int? TempRollCallNumber
	{
		get
		{
			return _tempRollCallNumber;
		}
		set
		{
			if (!EqualityComparer<int?>.Default.Equals(_tempRollCallNumber, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TempRollCallNumber);
				_tempRollCallNumber = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TempRollCallNumber);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRollCallConflict
	{
		get
		{
			return _isRollCallConflict;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRollCallConflict, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRollCallConflict);
				_isRollCallConflict = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRollCallConflict);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ConflictStudentName
	{
		get
		{
			return _conflictStudentName;
		}
		[MemberNotNull("_conflictStudentName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_conflictStudentName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ConflictStudentName);
				_conflictStudentName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ConflictStudentName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStudentNameChanged(string value)
	{
		OnPropertyChanged("DisplayLabel");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnClassNameChanged(string value)
	{
		OnPropertyChanged("DisplayLabel");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsPresentChanged(bool value)
	{
		OnPropertyChanged("PresenceLabel");
		OnPropertyChanged("PresenceColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStatusChanged(AttendanceStatus value)
	{
		OnPropertyChanged("IsHidden");
		OnPropertyChanged("IsExcused");
		OnPropertyChanged("IsNormal");
		OnPropertyChanged("StatusLabel");
	}
}
