using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using Newtonsoft.Json;
using Shared.Enums;
using Shared.Models;

namespace TeacherApp.Models;

public class DeviceInfo : ObservableObject
{
	[ObservableProperty]
	private string _clientId = string.Empty;

	[ObservableProperty]
	private string _studentId = string.Empty;

	[ObservableProperty]
	private string _studentName = string.Empty;

	[ObservableProperty]
	private string _className = string.Empty;

	[ObservableProperty]
	private string _machineName = string.Empty;

	[ObservableProperty]
	private string _ipAddress = string.Empty;

	[ObservableProperty]
	private string _macAddress = string.Empty;

	[ObservableProperty]
	private ClientStatus _status = ClientStatus.Online;

	[ObservableProperty]
	private string _foregroundWindow = string.Empty;

	[ObservableProperty]
	private DateTime _lastHeartbeat = DateTime.Now;

	[ObservableProperty]
	private bool _isSelected;

	[ObservableProperty]
	private string _sessionToken = string.Empty;

	[ObservableProperty]
	private BitmapImage? _screenThumbnail;

	[ObservableProperty]
	private DateTime _lastScreenCapture;

	[ObservableProperty]
	private bool _isHandRaised;

	[ObservableProperty]
	private DateTime? _handRaiseTime;

	[ObservableProperty]
	private string _handRaiseQuestion = string.Empty;

	[ObservableProperty]
	private bool _hasViolation;

	[ObservableProperty]
	private string _violationText = string.Empty;

	[ObservableProperty]
	private string _groupName = string.Empty;

	[ObservableProperty]
	private double _cpuUsage;

	[ObservableProperty]
	private double _memoryUsageMB;

	[ObservableProperty]
	private int _networkLatencyMs;

	[ObservableProperty]
	private int _idleSeconds;

	[ObservableProperty]
	private int _mouseClickCount5Min;

	[ObservableProperty]
	private int _keyPressCount5Min;

	[ObservableProperty]
	private int _mouseClickCount20Sec;

	[ObservableProperty]
	private int _peakClicksPerSecond;

	[ObservableProperty]
	private int _mouseClickCount5Sec;

	[ObservableProperty]
	private int _mouseCoveragePercent;

	[ObservableProperty]
	private double _eventIntervalStdDev = -1.0;

	[ObservableProperty]
	private int _windowSwitchCount5Min;

	[ObservableProperty]
	private double _clickPositionStdDev = -1.0;

	[ObservableProperty]
	private string _foregroundProcessName = string.Empty;

	[ObservableProperty]
	private int _activeKeyCount;

	[ObservableProperty]
	private int _mouseRangeWidth;

	[ObservableProperty]
	private int _mouseRangeHeight;

	[ObservableProperty]
	private float _dominantKeyRatio = -1f;

	[ObservableProperty]
	private double _avgKeyHoldMs = -1.0;

	[ObservableProperty]
	private int _activityScore = 100;

	[ObservableProperty]
	private string _challengeResult = string.Empty;

	[ObservableProperty]
	private int _injectedKeyCount5Min;

	[ObservableProperty]
	private int _injectedMouseCount5Min;

	[ObservableProperty]
	private float _injectedInputRatio = -1f;

	[ObservableProperty]
	private float _toggleKeyRatio = -1f;

	[ObservableProperty]
	private double _eventIntervalCV = -1.0;

	[ObservableProperty]
	private bool _hasSuspiciousProcess;

	[ObservableProperty]
	private string _suspiciousProcessName = string.Empty;

	[ObservableProperty]
	private bool _isScriptSuspected;

	[ObservableProperty]
	private int _windowStaleSeconds;

	[ObservableProperty]
	private bool _isWindowCycling;

	[ObservableProperty]
	private int _screenFrozenSeconds;

	[ObservableProperty]
	private bool _isWindowStaleIdle;

	[ObservableProperty]
	private bool _isScreenFreezeIdle;

	[ObservableProperty]
	private BitmapImage? _avatarImage;

	[ObservableProperty]
	private bool _isNetworkDisabled;

	[ObservableProperty]
	private int _classroomScore = 100;

	[ObservableProperty]
	private bool _isRandomCallHighlighted;

	[ObservableProperty]
	private bool _hasPerformanceData;

	[ObservableProperty]
	private DeviceFinalStatus _finalStatus = DeviceFinalStatus.Active;

	[ObservableProperty]
	private bool _isOnLeave;

	public int ProtocolVersion { get; set; }

	public string DisplayName
	{
		get
		{
			if (!string.IsNullOrEmpty(StudentName) && !(StudentName == "未设置"))
			{
				return StudentName;
			}
			return MachineName;
		}
	}

	public bool HasCustomName
	{
		get
		{
			if (!string.IsNullOrEmpty(StudentName))
			{
				return StudentName != "未设置";
			}
			return false;
		}
	}

	public bool IsLoggedIn => HasCustomName;

	public string DisplayStudentName
	{
		get
		{
			if (!IsLoggedIn)
			{
				return "未登录";
			}
			return StudentName;
		}
	}

	public string HandRaiseDisplayName
	{
		get
		{
			if (!HasCustomName)
			{
				return MachineName;
			}
			return MachineName + " (" + StudentName + ")";
		}
	}

	public string RaiseTimeText => HandRaiseTime?.ToString("HH:mm:ss") ?? "—";

	public bool IsSilenced
	{
		get
		{
			if (Status != ClientStatus.Silenced)
			{
				if (Status == ClientStatus.Offline)
				{
					return ControlledStatusBeforeOffline == ClientStatus.Silenced;
				}
				return false;
			}
			return true;
		}
	}

	public string ViolationBadgeText
	{
		get
		{
			if (!HasViolation)
			{
				return "⚠\ufe0f违纪";
			}
			if (string.IsNullOrWhiteSpace(ViolationText))
			{
				return "⚠\ufe0f已违纪";
			}
			return "⚠\ufe0f" + ViolationText;
		}
	}

	public DateTime LastChallengeTime { get; set; } = DateTime.MinValue;

	public int PendingChallengeAnswer { get; set; }

	public string LastThumbnailHash { get; set; } = string.Empty;

	public int ConsecutiveSameFrames { get; set; }

	public DateTime FreezeStartTime { get; set; } = DateTime.MinValue;

	public ClientStatus ControlledStatusBeforeOffline { get; set; } = ClientStatus.Online;

	public List<GatewayBackupRecord>? SavedGateways { get; set; }

	public bool WasScriptSuspectedLastHeartbeat { get; set; }

	public int DisconnectShutdownTier { get; set; }

	public DateTime LeaveEndTime { get; set; } = DateTime.MinValue;

	public bool IsScreenFrozen => IsScreenFreezeIdle;

	public bool IsIdleLikeStatus
	{
		get
		{
			DeviceFinalStatus finalStatus = FinalStatus;
			if ((uint)(finalStatus - 3) <= 9u)
			{
				return true;
			}
			return false;
		}
	}

	public bool IsRewardEligibleStatus => FinalStatus == DeviceFinalStatus.Active;

	public bool IsIdle => IsIdleLikeStatus;

	public string IdleDisplayText
	{
		get
		{
			if (Status == ClientStatus.Offline)
			{
				return "离线";
			}
			return (Status != ClientStatus.LoggedOff) ? (FinalStatus switch
			{
				DeviceFinalStatus.Absent => "缺席", 
				DeviceFinalStatus.Offline => "离线", 
				DeviceFinalStatus.ScriptHangSuspected => (InjectedInputRatio >= 0f && InjectedInputRatio > 0.5f) ? $"⛔ 确认脚本挂机 (注入{InjectedInputRatio * 100f:F0}%)" : ((ToggleKeyRatio >= 0f && ToggleKeyRatio > 0.3f) ? $"⛔ 脚本挂机 (切换键{ToggleKeyRatio * 100f:F0}%)" : "⛔ 疑似脚本挂机"), 
				DeviceFinalStatus.AutoClickSuspected => "⚠ 疑似自动点击器", 
				DeviceFinalStatus.ScriptOperationSuspected => "⚠ 疑似脚本操作", 
				DeviceFinalStatus.ScriptKeySuspected => (MouseRangeWidth < 50 && MouseRangeHeight < 50 && DominantKeyRatio >= 0f && DominantKeyRatio > 0.8f && KeyPressCount5Min > 0) ? $"⚠ 疑似脚本按键 ({KeyPressCount5Min}次/{DominantKeyRatio * 100f:F0}%同键)" : ((!(AvgKeyHoldMs >= 0.0) || !(AvgKeyHoldMs > 2000.0)) ? "⚠ 疑似脚本按键" : $"⚠ 疑似长按操作 ({AvgKeyHoldMs:F0}ms)"), 
				DeviceFinalStatus.ScreenFrozen => $"\ud83e\uddca 画面冻结 {ScreenFrozenSeconds / 60}分钟", 
				DeviceFinalStatus.WindowCycling => "⚠ 疑似脚本窗口循环", 
				DeviceFinalStatus.ReadingWithoutMouse => $"\ud83d\udcd6 挂文档不动鼠标 {WindowStaleSeconds / 60}分钟", 
				DeviceFinalStatus.Active => (!HasSuspiciousProcess) ? "活跃" : ("⛔ 脚本进程: " + SuspiciousProcessName), 
				DeviceFinalStatus.Away => $"⚠ 离开 {IdleSeconds / 60}分钟", 
				DeviceFinalStatus.HangSuspected => (IdleSeconds < 300) ? ((ActivityScore >= 15) ? "活跃" : $"⚠ 疑似挂机 评分{ActivityScore}") : $"⚠ 疑似挂机 {IdleSeconds / 60}分钟", 
				DeviceFinalStatus.Idle => (IdleSeconds < 300) ? "活跃" : $"空闲 {IdleSeconds / 60}分钟", 
				_ => "活跃", 
			}) : "已注销";
		}
	}

	public string IdleDisplayColor
	{
		get
		{
			if (Status == ClientStatus.Offline || Status == ClientStatus.LoggedOff || FinalStatus == DeviceFinalStatus.Absent)
			{
				return "#94A3B8";
			}
			if (HasSuspiciousProcess)
			{
				return "#EF4444";
			}
			if (IdleDisplayText == "活跃")
			{
				if (IsIdleLikeStatus)
				{
					return "#F59E0B";
				}
				return "#10B981";
			}
			return "#EF4444";
		}
	}

	public string PerformanceSummary
	{
		get
		{
			if (!HasPerformanceData)
			{
				return string.Empty;
			}
			return $"CPU:{CpuUsage:F0}%  内存:{MemoryUsageMB / 1024.0:F1}G  延迟:{NetworkLatencyMs}ms";
		}
	}

	public string ConnectionDebugText
	{
		get
		{
			TimeSpan timeSpan = DateTime.Now - LastHeartbeat;
			string value = $"HB:{LastHeartbeat:HH:mm:ss}";
			bool flag = false;
			try
			{
				flag = TcpClient?.Connected ?? false;
			}
			catch
			{
			}
			string value2 = (flag ? "TCP:✓" : "TCP:✗");
			string statusText = StatusText;
			if (!(timeSpan.TotalSeconds < 10.0))
			{
				if (!(timeSpan.TotalMinutes < 1.0))
				{
					return $"❌ 掉线{timeSpan.TotalMinutes:F0}m{timeSpan.Seconds}s {value} {value2} {statusText}";
				}
				return $"⚠ 掉线{timeSpan.TotalSeconds:F0}s {value} {value2} {statusText}";
			}
			return $"{value} {value2} {statusText}";
		}
	}

	public List<ViolationRecord> ViolationHistory { get; } = new List<ViolationRecord>();

	public List<WindowActivityRecord> WindowTimeline { get; } = new List<WindowActivityRecord>();

	public string LastRecordedWindow { get; set; } = string.Empty;

	public DateTime WindowTitleLastChangedTime { get; set; } = DateTime.Now;

	public string LastViolationKey { get; set; } = string.Empty;

	[JsonIgnore]
	public Dictionary<string, DateTime> ViolationCleanCache { get; } = new Dictionary<string, DateTime>();

	public DateTime ViolationWindowStart { get; set; } = DateTime.MinValue;

	public int ViolationCountInWindow { get; set; }

	public List<ScoreChangeRecord> ScoreHistory { get; } = new List<ScoreChangeRecord>();

	public DateTime LastIdleScoreDeductTime { get; set; } = DateTime.MinValue;

	public DateTime LastClickViolationTime { get; set; } = DateTime.MinValue;

	public DateTime LastClickWarningTime { get; set; } = DateTime.MinValue;

	public bool HasClickWarning { get; set; }

	public int ClicksAtWarning { get; set; }

	public DateTime LastIdleNotifyTime { get; set; } = DateTime.MinValue;

	public bool IsVirtual { get; set; }

	public DateTime VirtualClassStartTime { get; set; } = DateTime.MinValue;

	public string RegistryStudentNumber { get; set; } = string.Empty;

	public bool StudentNumberQueryFailed { get; set; }

	public NetworkStream? TcpStream { get; set; }

	public TcpClient? TcpClient { get; set; }

	public SemaphoreSlim WriteLock { get; } = new SemaphoreSlim(1, 1);

	public string StatusText => Status switch
	{
		ClientStatus.Online => "在线", 
		ClientStatus.InClass => "课堂中", 
		ClientStatus.Locked => "已锁屏", 
		ClientStatus.BlackScreen => "黑屏中", 
		ClientStatus.Silenced => "静默中", 
		ClientStatus.HandRaised => "举手中", 
		ClientStatus.ExitRequested => "申请退出", 
		ClientStatus.LoggedOff => "已注销", 
		_ => "离线", 
	};

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClientId
	{
		get
		{
			return _clientId;
		}
		[MemberNotNull("_clientId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_clientId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClientId);
				_clientId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClientId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentId
	{
		get
		{
			return _studentId;
		}
		[MemberNotNull("_studentId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentId);
				_studentId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentId);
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string MachineName
	{
		get
		{
			return _machineName;
		}
		[MemberNotNull("_machineName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_machineName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MachineName);
				_machineName = value;
				OnMachineNameChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MachineName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IpAddress
	{
		get
		{
			return _ipAddress;
		}
		[MemberNotNull("_ipAddress")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_ipAddress, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IpAddress);
				_ipAddress = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IpAddress);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string MacAddress
	{
		get
		{
			return _macAddress;
		}
		[MemberNotNull("_macAddress")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_macAddress, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MacAddress);
				_macAddress = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MacAddress);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ClientStatus Status
	{
		get
		{
			return _status;
		}
		set
		{
			if (!EqualityComparer<ClientStatus>.Default.Equals(_status, value))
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
	public string ForegroundWindow
	{
		get
		{
			return _foregroundWindow;
		}
		[MemberNotNull("_foregroundWindow")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_foregroundWindow, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ForegroundWindow);
				_foregroundWindow = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ForegroundWindow);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime LastHeartbeat
	{
		get
		{
			return _lastHeartbeat;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_lastHeartbeat, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastHeartbeat);
				_lastHeartbeat = value;
				OnLastHeartbeatChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastHeartbeat);
			}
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
	public string SessionToken
	{
		get
		{
			return _sessionToken;
		}
		[MemberNotNull("_sessionToken")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_sessionToken, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SessionToken);
				_sessionToken = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SessionToken);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public BitmapImage? ScreenThumbnail
	{
		get
		{
			return _screenThumbnail;
		}
		set
		{
			if (!EqualityComparer<BitmapImage>.Default.Equals(_screenThumbnail, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ScreenThumbnail);
				_screenThumbnail = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ScreenThumbnail);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime LastScreenCapture
	{
		get
		{
			return _lastScreenCapture;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_lastScreenCapture, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastScreenCapture);
				_lastScreenCapture = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastScreenCapture);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHandRaised
	{
		get
		{
			return _isHandRaised;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHandRaised, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHandRaised);
				_isHandRaised = value;
				OnIsHandRaisedChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHandRaised);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime? HandRaiseTime
	{
		get
		{
			return _handRaiseTime;
		}
		set
		{
			if (!EqualityComparer<DateTime?>.Default.Equals(_handRaiseTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HandRaiseTime);
				_handRaiseTime = value;
				OnHandRaiseTimeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HandRaiseTime);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HandRaiseQuestion
	{
		get
		{
			return _handRaiseQuestion;
		}
		[MemberNotNull("_handRaiseQuestion")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_handRaiseQuestion, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HandRaiseQuestion);
				_handRaiseQuestion = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HandRaiseQuestion);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasViolation
	{
		get
		{
			return _hasViolation;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasViolation, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasViolation);
				_hasViolation = value;
				OnHasViolationChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasViolation);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ViolationText
	{
		get
		{
			return _violationText;
		}
		[MemberNotNull("_violationText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_violationText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ViolationText);
				_violationText = value;
				OnViolationTextChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ViolationText);
			}
		}
	}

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
	public double CpuUsage
	{
		get
		{
			return _cpuUsage;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_cpuUsage, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CpuUsage);
				_cpuUsage = value;
				OnCpuUsageChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CpuUsage);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double MemoryUsageMB
	{
		get
		{
			return _memoryUsageMB;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_memoryUsageMB, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MemoryUsageMB);
				_memoryUsageMB = value;
				OnMemoryUsageMBChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MemoryUsageMB);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int NetworkLatencyMs
	{
		get
		{
			return _networkLatencyMs;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_networkLatencyMs, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NetworkLatencyMs);
				_networkLatencyMs = value;
				OnNetworkLatencyMsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NetworkLatencyMs);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int IdleSeconds
	{
		get
		{
			return _idleSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_idleSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleSeconds);
				_idleSeconds = value;
				OnIdleSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseClickCount5Min
	{
		get
		{
			return _mouseClickCount5Min;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseClickCount5Min, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseClickCount5Min);
				_mouseClickCount5Min = value;
				OnMouseClickCount5MinChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseClickCount5Min);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int KeyPressCount5Min
	{
		get
		{
			return _keyPressCount5Min;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_keyPressCount5Min, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.KeyPressCount5Min);
				_keyPressCount5Min = value;
				OnKeyPressCount5MinChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.KeyPressCount5Min);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseClickCount20Sec
	{
		get
		{
			return _mouseClickCount20Sec;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseClickCount20Sec, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseClickCount20Sec);
				_mouseClickCount20Sec = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseClickCount20Sec);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int PeakClicksPerSecond
	{
		get
		{
			return _peakClicksPerSecond;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_peakClicksPerSecond, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PeakClicksPerSecond);
				_peakClicksPerSecond = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PeakClicksPerSecond);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseClickCount5Sec
	{
		get
		{
			return _mouseClickCount5Sec;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseClickCount5Sec, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseClickCount5Sec);
				_mouseClickCount5Sec = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseClickCount5Sec);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseCoveragePercent
	{
		get
		{
			return _mouseCoveragePercent;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseCoveragePercent, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseCoveragePercent);
				_mouseCoveragePercent = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseCoveragePercent);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double EventIntervalStdDev
	{
		get
		{
			return _eventIntervalStdDev;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_eventIntervalStdDev, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EventIntervalStdDev);
				_eventIntervalStdDev = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EventIntervalStdDev);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int WindowSwitchCount5Min
	{
		get
		{
			return _windowSwitchCount5Min;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_windowSwitchCount5Min, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.WindowSwitchCount5Min);
				_windowSwitchCount5Min = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.WindowSwitchCount5Min);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double ClickPositionStdDev
	{
		get
		{
			return _clickPositionStdDev;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_clickPositionStdDev, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClickPositionStdDev);
				_clickPositionStdDev = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClickPositionStdDev);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ForegroundProcessName
	{
		get
		{
			return _foregroundProcessName;
		}
		[MemberNotNull("_foregroundProcessName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_foregroundProcessName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ForegroundProcessName);
				_foregroundProcessName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ForegroundProcessName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ActiveKeyCount
	{
		get
		{
			return _activeKeyCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_activeKeyCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveKeyCount);
				_activeKeyCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveKeyCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseRangeWidth
	{
		get
		{
			return _mouseRangeWidth;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseRangeWidth, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseRangeWidth);
				_mouseRangeWidth = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseRangeWidth);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MouseRangeHeight
	{
		get
		{
			return _mouseRangeHeight;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_mouseRangeHeight, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MouseRangeHeight);
				_mouseRangeHeight = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MouseRangeHeight);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float DominantKeyRatio
	{
		get
		{
			return _dominantKeyRatio;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_dominantKeyRatio, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DominantKeyRatio);
				_dominantKeyRatio = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DominantKeyRatio);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double AvgKeyHoldMs
	{
		get
		{
			return _avgKeyHoldMs;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_avgKeyHoldMs, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AvgKeyHoldMs);
				_avgKeyHoldMs = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AvgKeyHoldMs);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ActivityScore
	{
		get
		{
			return _activityScore;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_activityScore, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActivityScore);
				_activityScore = value;
				OnActivityScoreChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActivityScore);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ChallengeResult
	{
		get
		{
			return _challengeResult;
		}
		[MemberNotNull("_challengeResult")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_challengeResult, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChallengeResult);
				_challengeResult = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChallengeResult);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int InjectedKeyCount5Min
	{
		get
		{
			return _injectedKeyCount5Min;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_injectedKeyCount5Min, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.InjectedKeyCount5Min);
				_injectedKeyCount5Min = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InjectedKeyCount5Min);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int InjectedMouseCount5Min
	{
		get
		{
			return _injectedMouseCount5Min;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_injectedMouseCount5Min, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.InjectedMouseCount5Min);
				_injectedMouseCount5Min = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InjectedMouseCount5Min);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float InjectedInputRatio
	{
		get
		{
			return _injectedInputRatio;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_injectedInputRatio, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.InjectedInputRatio);
				_injectedInputRatio = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InjectedInputRatio);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float ToggleKeyRatio
	{
		get
		{
			return _toggleKeyRatio;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_toggleKeyRatio, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ToggleKeyRatio);
				_toggleKeyRatio = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ToggleKeyRatio);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double EventIntervalCV
	{
		get
		{
			return _eventIntervalCV;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_eventIntervalCV, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EventIntervalCV);
				_eventIntervalCV = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EventIntervalCV);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasSuspiciousProcess
	{
		get
		{
			return _hasSuspiciousProcess;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasSuspiciousProcess, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasSuspiciousProcess);
				_hasSuspiciousProcess = value;
				OnHasSuspiciousProcessChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasSuspiciousProcess);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SuspiciousProcessName
	{
		get
		{
			return _suspiciousProcessName;
		}
		[MemberNotNull("_suspiciousProcessName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_suspiciousProcessName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SuspiciousProcessName);
				_suspiciousProcessName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SuspiciousProcessName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsScriptSuspected
	{
		get
		{
			return _isScriptSuspected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isScriptSuspected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsScriptSuspected);
				_isScriptSuspected = value;
				OnIsScriptSuspectedChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsScriptSuspected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int WindowStaleSeconds
	{
		get
		{
			return _windowStaleSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_windowStaleSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.WindowStaleSeconds);
				_windowStaleSeconds = value;
				OnWindowStaleSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.WindowStaleSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsWindowCycling
	{
		get
		{
			return _isWindowCycling;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isWindowCycling, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsWindowCycling);
				_isWindowCycling = value;
				OnIsWindowCyclingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsWindowCycling);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ScreenFrozenSeconds
	{
		get
		{
			return _screenFrozenSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_screenFrozenSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ScreenFrozenSeconds);
				_screenFrozenSeconds = value;
				OnScreenFrozenSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ScreenFrozenSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsWindowStaleIdle
	{
		get
		{
			return _isWindowStaleIdle;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isWindowStaleIdle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsWindowStaleIdle);
				_isWindowStaleIdle = value;
				OnIsWindowStaleIdleChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsWindowStaleIdle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsScreenFreezeIdle
	{
		get
		{
			return _isScreenFreezeIdle;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isScreenFreezeIdle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsScreenFreezeIdle);
				_isScreenFreezeIdle = value;
				OnIsScreenFreezeIdleChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsScreenFreezeIdle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public BitmapImage? AvatarImage
	{
		get
		{
			return _avatarImage;
		}
		set
		{
			if (!EqualityComparer<BitmapImage>.Default.Equals(_avatarImage, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AvatarImage);
				_avatarImage = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AvatarImage);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsNetworkDisabled
	{
		get
		{
			return _isNetworkDisabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isNetworkDisabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsNetworkDisabled);
				_isNetworkDisabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsNetworkDisabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ClassroomScore
	{
		get
		{
			return _classroomScore;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_classroomScore, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassroomScore);
				_classroomScore = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassroomScore);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRandomCallHighlighted
	{
		get
		{
			return _isRandomCallHighlighted;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRandomCallHighlighted, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRandomCallHighlighted);
				_isRandomCallHighlighted = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRandomCallHighlighted);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasPerformanceData
	{
		get
		{
			return _hasPerformanceData;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasPerformanceData, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasPerformanceData);
				_hasPerformanceData = value;
				OnHasPerformanceDataChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasPerformanceData);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DeviceFinalStatus FinalStatus
	{
		get
		{
			return _finalStatus;
		}
		set
		{
			if (!EqualityComparer<DeviceFinalStatus>.Default.Equals(_finalStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.FinalStatus);
				_finalStatus = value;
				OnFinalStatusChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FinalStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsOnLeave
	{
		get
		{
			return _isOnLeave;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isOnLeave, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsOnLeave);
				_isOnLeave = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOnLeave);
			}
		}
	}

	public int CalculateActivityScore(int coverageThreshold = 50, int rhythmThreshold = 50, int switchThreshold = 5)
	{
		double num = Math.Max(0.0, 100.0 - (double)IdleSeconds * 100.0 / 300.0);
		double num2 = MouseClickCount5Min + KeyPressCount5Min;
		double num3 = Math.Min(100.0, num2 * 100.0 / 50.0);
		double num4 = ((coverageThreshold > 0) ? Math.Min(100.0, (double)MouseCoveragePercent * 100.0 / (double)coverageThreshold) : Math.Min(100.0, (double)MouseCoveragePercent * 2.0));
		double num5 = 50.0;
		if (EventIntervalStdDev >= 0.0)
		{
			double num6 = (double)rhythmThreshold * 10.0;
			num5 = Math.Clamp((EventIntervalStdDev - (double)rhythmThreshold) * 100.0 / (num6 - (double)rhythmThreshold), 0.0, 100.0);
		}
		double num7 = ((switchThreshold > 0) ? Math.Min(100.0, (double)WindowSwitchCount5Min * 100.0 / (double)switchThreshold) : Math.Min(100.0, (double)WindowSwitchCount5Min * 100.0 / 5.0));
		return (int)Math.Round(num * 0.3 + num3 * 0.2 + num4 * 0.2 + num5 * 0.15 + num7 * 0.15);
	}

	public bool IsSchemeATriggered(int rangeThreshold)
	{
		if (MouseRangeWidth < rangeThreshold)
		{
			return MouseRangeHeight < rangeThreshold;
		}
		return false;
	}

	public bool IsSchemeBTriggered(int fewKeysThreshold, float sameKeyRatio, double longHoldMs, bool combineMouse = true, int mouseThreshold = 5)
	{
		bool num;
		if (!combineMouse)
		{
			num = KeyPressCount5Min < fewKeysThreshold;
		}
		else
		{
			if (KeyPressCount5Min >= fewKeysThreshold)
			{
				goto IL_0027;
			}
			num = MouseClickCount5Min < mouseThreshold;
		}
		if (!num)
		{
			goto IL_0027;
		}
		goto IL_005a;
		IL_0027:
		if (!(DominantKeyRatio >= 0f) || !(DominantKeyRatio > sameKeyRatio))
		{
			if (AvgKeyHoldMs >= 0.0)
			{
				return AvgKeyHoldMs > longHoldMs;
			}
			return false;
		}
		goto IL_005a;
		IL_005a:
		return true;
	}

	public bool IsSchemeCTriggered(int minSwitches)
	{
		return WindowSwitchCount5Min < minSwitches;
	}

	public bool IsScriptDetected(float injectedThreshold, float toggleKeyThreshold, double cvThreshold)
	{
		if (InjectedInputRatio >= 0f && InjectedInputRatio > injectedThreshold && InjectedKeyCount5Min + InjectedMouseCount5Min >= 5)
		{
			return true;
		}
		if (ToggleKeyRatio >= 0f && ToggleKeyRatio > toggleKeyThreshold && KeyPressCount5Min >= 5)
		{
			return true;
		}
		if (EventIntervalCV >= 0.0 && EventIntervalCV < cvThreshold && MouseClickCount5Min + KeyPressCount5Min >= 10)
		{
			return true;
		}
		return false;
	}

	public void RefreshConnectionDebugText()
	{
		OnPropertyChanged("ConnectionDebugText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStudentNameChanged(string value)
	{
		OnPropertyChanged("DisplayName");
		OnPropertyChanged("HasCustomName");
		OnPropertyChanged("HandRaiseDisplayName");
		OnPropertyChanged("IsLoggedIn");
		OnPropertyChanged("DisplayStudentName");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnMachineNameChanged(string value)
	{
		OnPropertyChanged("DisplayName");
		OnPropertyChanged("HandRaiseDisplayName");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStatusChanged(ClientStatus value)
	{
		OnPropertyChanged("StatusText");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
		OnPropertyChanged("IsSilenced");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnLastHeartbeatChanged(DateTime value)
	{
		OnPropertyChanged("ConnectionDebugText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsHandRaisedChanged(bool value)
	{
		if (value)
		{
			if (!HandRaiseTime.HasValue)
			{
				HandRaiseTime = DateTime.Now;
			}
		}
		else
		{
			HandRaiseTime = null;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHandRaiseTimeChanged(DateTime? value)
	{
		OnPropertyChanged("RaiseTimeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHasViolationChanged(bool value)
	{
		OnPropertyChanged("ViolationBadgeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnViolationTextChanged(string value)
	{
		OnPropertyChanged("ViolationBadgeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnCpuUsageChanged(double value)
	{
		OnPropertyChanged("PerformanceSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnMemoryUsageMBChanged(double value)
	{
		OnPropertyChanged("PerformanceSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnNetworkLatencyMsChanged(int value)
	{
		OnPropertyChanged("PerformanceSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleSecondsChanged(int value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnMouseClickCount5MinChanged(int value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnKeyPressCount5MinChanged(int value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnActivityScoreChanged(int value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHasSuspiciousProcessChanged(bool value)
	{
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsScriptSuspectedChanged(bool value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnWindowStaleSecondsChanged(int value)
	{
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsWindowCyclingChanged(bool value)
	{
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnScreenFrozenSecondsChanged(int value)
	{
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsWindowStaleIdleChanged(bool value)
	{
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsScreenFreezeIdleChanged(bool value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
		OnPropertyChanged("IsScreenFrozen");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHasPerformanceDataChanged(bool value)
	{
		OnPropertyChanged("PerformanceSummary");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnFinalStatusChanged(DeviceFinalStatus value)
	{
		OnPropertyChanged("IsIdle");
		OnPropertyChanged("IsIdleLikeStatus");
		OnPropertyChanged("IsRewardEligibleStatus");
		OnPropertyChanged("IdleDisplayText");
		OnPropertyChanged("IdleDisplayColor");
	}
}
