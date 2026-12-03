using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Shared.Enums;
using Shared.Interop;
using Shared.Models;
using Shared.Network;
using Shared.Utilities;
using StudentAgent.Models;
using StudentAgent.Services;
using StudentAgent.Views;
using VMProtect;

namespace StudentAgent.ViewModels;

public class MainViewModel : ObservableObject, IDisposable
{
	private DebugMonitorWindow? _debugMonitorWindow;

	private readonly StudentConfig _config;

	private readonly UdpDiscoveryClient _discoveryClient;

	private readonly TcpStudentClient _tcpClient;

	private readonly Dictionary<string, Dictionary<int, byte[]>> _fileChunkBuffers = new Dictionary<string, Dictionary<int, byte[]>>();

	private readonly Dictionary<string, FileStream> _activeFileStreams = new Dictionary<string, FileStream>();

	private readonly Dictionary<string, HashSet<int>> _receivedChunkSets = new Dictionary<string, HashSet<int>>();

	private readonly Dictionary<string, (long tick, int progress)> _progressThrottleMap = new Dictionary<string, (long, int)>();

	private readonly object _fileStreamLock = new object();

	private readonly Dictionary<string, (string FileName, long FileSize, int TotalChunks)> _transferMeta = new Dictionary<string, (string, long, int)>();

	private readonly HashSet<string> _completedTransferIds = new HashSet<string>();

	private readonly object _transferCompleteLock = new object();

	private const int P2PFileChunkSize = 2097152;

	private int _p2pListenPort;

	private TcpListener? _p2pListener;

	private readonly HeartbeatService _heartbeatService;

	private readonly CommandHandler _commandHandler;

	private readonly ForbiddenWordService _forbiddenWordService;

	private ClassStatusService? _classStatusService;

	private readonly PerformanceMonitorService _performanceMonitor;

	private readonly NetworkEnforcementService _networkEnforcement;

	private readonly LowLevelKeyboardHookService _keyboardHook;

	private readonly InputControlService _inputControl;

	private readonly SecureDesktopMonitorService _secureDesktopMonitor;

	private readonly KernelDriverClient _kernelDriver;

	private readonly DesktopIsolationService _desktopIsolation;

	private readonly NetworkControlService _networkControlService;

	private readonly NetworkManageService _networkManage;

	private System.Threading.Timer? _networkDiscoveryDebounceTimer;

	private System.Threading.Timer? _clusterDirectConnectFallbackTimer;

	private readonly IgmpKeepAliveService _igmpKeepAlive;

	private bool _isExitApproved;

	private volatile bool _sessionPaused;

	private System.Threading.Timer? _processBlacklistTimer;

	private List<string> _blockedProcesses = new List<string>();

	private BroadcastViewWindow? _broadcastWindow;

	private volatile bool _isBroadcastActive;

	private bool _isBroadcastWindowMode;

	private bool? _appliedWindowMode;

	private BroadcastWindowLayoutMode? _appliedLayoutMode;

	private bool? _appliedFixedPosition;

	private bool? _appliedAllowStudentResize;

	private (double x, double y, double w, double h)? _appliedCustomRect;

	private volatile int _desiredWindowMode = -1;

	private readonly SemaphoreSlim _windowModeApplyLock = new SemaphoreSlim(1, 1);

	private CancellationTokenSource? _broadcastDriverCts;

	private CancellationTokenSource? _broadcastStatusFallbackCts;

	private System.Threading.Timer? _kbdBlockRenewalTimer;

	private ToastNotificationWindow? _idleNoticeToast;

	private volatile bool _isTeacherDebugModeEnabled;

	private CancellationTokenSource? _reconnectCountdownCts;

	private CancellationTokenSource? _disconnectShutdownCts;

	private volatile bool _isConnecting;

	private string? _connectingHost;

	private bool _isVoluntaryDisconnect;

	private volatile bool _isSwitchingConnection;

	private CancellationTokenSource? _priorityPollCts;

	private int _disconnectShutdownMinutes;

	private int _disconnectShutdownTier;

	private ToastNotificationWindow? _shutdownToast;

	private bool _isShutdownPaused;

	private System.Threading.Timer? _studentIdCheckTimer;

	private string _lastReportedRegistryId = string.Empty;

	private System.Threading.Timer? _idleCheckTimer;

	private bool _idleDialogShowing;

	private System.Threading.Timer? _silenceEnforcementTimer;

	private const int IdleThresholdSeconds = 300;

	private readonly List<string> _scoreNoticeHistory = new List<string>();

	[ObservableProperty]
	private string _studentName = string.Empty;

	[ObservableProperty]
	private string _studentId = string.Empty;

	[ObservableProperty]
	private bool _isConnected;

	[ObservableProperty]
	[NotifyPropertyChangedFor("HasValidCourseName")]
	[NotifyPropertyChangedFor("HasValidClassName")]
	private bool _isClassInSession;

	[ObservableProperty]
	private bool _isLocked;

	[ObservableProperty]
	private string _connectionStatus = "未连接";

	[ObservableProperty]
	private bool _isCloudConnected;

	[ObservableProperty]
	private string _cloudStatus = "云端断开";

	[ObservableProperty]
	private bool _canOpenScoreHistory;

	[ObservableProperty]
	private string _classStatus = "无课堂";

	[ObservableProperty]
	private string _teacherName = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor("HasValidCourseName")]
	private string _courseName = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor("HasValidClassName")]
	private string _className = string.Empty;

	[ObservableProperty]
	private int _classroomScore = 100;

	[ObservableProperty]
	private string _exitReason = string.Empty;

	[ObservableProperty]
	private string _statusMessage = "正在搜索教师端...";

	[ObservableProperty]
	private string _managementNotice = "本机由学校课堂管理系统管理。如有疑问，请联系教师或管理员。";

	[ObservableProperty]
	private string _lastNoticeTitle = string.Empty;

	[ObservableProperty]
	private string _lastNoticeContent = string.Empty;

	[ObservableProperty]
	private bool _showNoticePopup;

	[ObservableProperty]
	private ObservableCollection<StudentNotification> _notifications = new ObservableCollection<StudentNotification>();

	[ObservableProperty]
	private int _unreadNotificationCount;

	[ObservableProperty]
	private ObservableCollection<ChatDisplayItem> _chatMessages = new ObservableCollection<ChatDisplayItem>();

	[ObservableProperty]
	private string _chatInput = string.Empty;

	[ObservableProperty]
	private BitmapSource? _pendingChatImage;

	[ObservableProperty]
	private string? _pendingChatImageBase64;

	[ObservableProperty]
	private string _handRaiseQuestion = string.Empty;

	[ObservableProperty]
	private bool _isHandRaised;

	[ObservableProperty]
	private bool _isLeaveRequestAllowed = true;

	[ObservableProperty]
	private int _leaveTypeIndex;

	[ObservableProperty]
	private int _leaveDurationMinutes = 10;

	[ObservableProperty]
	private int _leavePeriods = 1;

	[ObservableProperty]
	private string _leaveReason = string.Empty;

	[ObservableProperty]
	private bool _isLeavePending;

	[ObservableProperty]
	private string _leaveResultText = string.Empty;

	[ObservableProperty]
	private int _leaveRemainingSeconds;

	[ObservableProperty]
	private bool _isOnLeave;

	private string _currentLeaveRequestId = string.Empty;

	private System.Threading.Timer? _leaveTimer;

	[ObservableProperty]
	private string _randomCallResult = string.Empty;

	[ObservableProperty]
	private bool _showRandomCall;

	[ObservableProperty]
	private string _homeworkRequestTitle = string.Empty;

	[ObservableProperty]
	private bool _hasHomeworkRequest;

	private DateTime _homeworkDeadline = DateTime.MinValue;

	private string _homeworkCollectionId = string.Empty;

	private DispatcherTimer? _homeworkDeadlineTimer;

	[ObservableProperty]
	private string _homeworkDeadlineText = string.Empty;

	[ObservableProperty]
	private bool _isSubmittingHomework;

	private const int HomeworkChunkThresholdBytes = 1048576;

	private const int HomeworkChunkSize = 1048576;

	private readonly ConcurrentDictionary<string, TaskCompletionSource<FileSubmitAckMessage>> _pendingFileSubmitAcks = new ConcurrentDictionary<string, TaskCompletionSource<FileSubmitAckMessage>>();

	[ObservableProperty]
	private bool _homeworkSubmitted;

	[ObservableProperty]
	private string _homeworkFilePath = string.Empty;

	[ObservableProperty]
	private string _homeworkCollectMode = "SingleFile";

	private int _homeworkMaxFileSizeMB = 50;

	[ObservableProperty]
	private bool _isBlackScreen;

	[ObservableProperty]
	private bool _isSilenced;

	[ObservableProperty]
	private ObservableCollection<ReceivedFileItem> _receivedFiles = new ObservableCollection<ReceivedFileItem>();

	[ObservableProperty]
	private ObservableCollection<UploadHistoryItem> _uploadHistory = new ObservableCollection<UploadHistoryItem>();

	[ObservableProperty]
	private string _currentGroupName = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _availableGroups = new ObservableCollection<string>();

	[ObservableProperty]
	private string _connectedChannel = string.Empty;

	[ObservableProperty]
	private ObservableCollection<NetworkInterfaceInfo> _networkInterfaces = new ObservableCollection<NetworkInterfaceInfo>();

	[ObservableProperty]
	private NetworkInterfaceInfo? _selectedNetworkInterface;

	[ObservableProperty]
	private string _bindAddressDisplay = "自动";

	public Func<bool>? IsChatTabActive;

	private const string HealthCheckTaskName = "\\Microsoft\\Windows\\Application Experience\\StartupAppTask";

	private volatile bool _hasReceivedHealthCheckFromTeacher;

	private bool _attentionUnblockedInput;

	private Mutex? _teacherConnectedMutex;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? clearPendingChatImageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? openScoreHistoryCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? saveConfigCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? requestExitCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? closeNoticeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? handRaiseCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? cancelHandRaiseCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? submitLeaveRequestCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendChatCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendChatImageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? submitHomeworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? closeRandomCallCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<string>? joinGroupCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? markAllNotificationsReadCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<StudentNotification?>? clickNotificationCommand;

	public static MainViewModel? Instance { get; private set; }

	public HeartbeatService Heartbeat => _heartbeatService;

	public StudentConfig Config => _config;

	public bool HasValidCourseName
	{
		get
		{
			if (IsClassInSession && !string.IsNullOrWhiteSpace(CourseName))
			{
				return CourseName != "默认课程";
			}
			return false;
		}
	}

	public bool HasValidClassName
	{
		get
		{
			if (IsClassInSession)
			{
				return !string.IsNullOrWhiteSpace(ClassName);
			}
			return false;
		}
	}

	public ObservableCollection<string> ScoreHistoryItems { get; } = new ObservableCollection<string>();

	public bool HasPendingChatImage => PendingChatImage != null;

	public string LeaveCountdownText => $"{LeaveRemainingSeconds / 60}:{LeaveRemainingSeconds % 60:D2}";

	public bool CanSubmitLeave
	{
		get
		{
			if (IsLeaveRequestAllowed && !IsLeavePending)
			{
				return !IsOnLeave;
			}
			return false;
		}
	}

	public bool CanSubmitHomework
	{
		get
		{
			if (HasHomeworkRequest && _homeworkDeadline > DateTime.Now)
			{
				return !IsSubmittingHomework;
			}
			return false;
		}
	}

	public bool IsFolderCollectMode => HomeworkCollectMode == "Folder";

	public ObservableCollection<string> DiscoveredChannels { get; } = new ObservableCollection<string>();

	public string ActiveTeacherAddress => _tcpClient?.LastHost ?? _config.LastConnectedTeacherAddress ?? string.Empty;

	private static string DisconnectDeadlineFile => Path.Combine(Path.GetTempPath(), "a7f3d205.tmp");

	public RollCallCollectWindow? ActiveRollCallCollectWindow { get; set; }

	public StudentScoreHistoryWindow? ActiveScoreHistoryWindow { get; set; }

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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentName);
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
				OnStudentIdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsConnected
	{
		get
		{
			return _isConnected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isConnected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsConnected);
				_isConnected = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsConnected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsClassInSession
	{
		get
		{
			return _isClassInSession;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isClassInSession, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsClassInSession);
				_isClassInSession = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsClassInSession);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasValidCourseName);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasValidClassName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsLocked
	{
		get
		{
			return _isLocked;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isLocked, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsLocked);
				_isLocked = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsLocked);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ConnectionStatus
	{
		get
		{
			return _connectionStatus;
		}
		[MemberNotNull("_connectionStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_connectionStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ConnectionStatus);
				_connectionStatus = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ConnectionStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsCloudConnected
	{
		get
		{
			return _isCloudConnected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isCloudConnected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsCloudConnected);
				_isCloudConnected = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsCloudConnected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string CloudStatus
	{
		get
		{
			return _cloudStatus;
		}
		[MemberNotNull("_cloudStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_cloudStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CloudStatus);
				_cloudStatus = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CloudStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool CanOpenScoreHistory
	{
		get
		{
			return _canOpenScoreHistory;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_canOpenScoreHistory, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CanOpenScoreHistory);
				_canOpenScoreHistory = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CanOpenScoreHistory);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClassStatus
	{
		get
		{
			return _classStatus;
		}
		[MemberNotNull("_classStatus")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_classStatus, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassStatus);
				_classStatus = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassStatus);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string TeacherName
	{
		get
		{
			return _teacherName;
		}
		[MemberNotNull("_teacherName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_teacherName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TeacherName);
				_teacherName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TeacherName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string CourseName
	{
		get
		{
			return _courseName;
		}
		[MemberNotNull("_courseName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_courseName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CourseName);
				_courseName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CourseName);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasValidCourseName);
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasValidClassName);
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
	public string ExitReason
	{
		get
		{
			return _exitReason;
		}
		[MemberNotNull("_exitReason")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_exitReason, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExitReason);
				_exitReason = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExitReason);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StatusMessage
	{
		get
		{
			return _statusMessage;
		}
		[MemberNotNull("_statusMessage")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_statusMessage, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StatusMessage);
				_statusMessage = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusMessage);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ManagementNotice
	{
		get
		{
			return _managementNotice;
		}
		[MemberNotNull("_managementNotice")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_managementNotice, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ManagementNotice);
				_managementNotice = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ManagementNotice);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LastNoticeTitle
	{
		get
		{
			return _lastNoticeTitle;
		}
		[MemberNotNull("_lastNoticeTitle")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_lastNoticeTitle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastNoticeTitle);
				_lastNoticeTitle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastNoticeTitle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LastNoticeContent
	{
		get
		{
			return _lastNoticeContent;
		}
		[MemberNotNull("_lastNoticeContent")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_lastNoticeContent, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastNoticeContent);
				_lastNoticeContent = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastNoticeContent);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowNoticePopup
	{
		get
		{
			return _showNoticePopup;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showNoticePopup, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowNoticePopup);
				_showNoticePopup = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowNoticePopup);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<StudentNotification> Notifications
	{
		get
		{
			return _notifications;
		}
		[MemberNotNull("_notifications")]
		set
		{
			if (!EqualityComparer<ObservableCollection<StudentNotification>>.Default.Equals(_notifications, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Notifications);
				_notifications = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Notifications);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int UnreadNotificationCount
	{
		get
		{
			return _unreadNotificationCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_unreadNotificationCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnreadNotificationCount);
				_unreadNotificationCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnreadNotificationCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ChatDisplayItem> ChatMessages
	{
		get
		{
			return _chatMessages;
		}
		[MemberNotNull("_chatMessages")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ChatDisplayItem>>.Default.Equals(_chatMessages, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatMessages);
				_chatMessages = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatMessages);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ChatInput
	{
		get
		{
			return _chatInput;
		}
		[MemberNotNull("_chatInput")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_chatInput, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatInput);
				_chatInput = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatInput);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public BitmapSource? PendingChatImage
	{
		get
		{
			return _pendingChatImage;
		}
		set
		{
			if (!EqualityComparer<BitmapSource>.Default.Equals(_pendingChatImage, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PendingChatImage);
				_pendingChatImage = value;
				OnPendingChatImageChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PendingChatImage);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string? PendingChatImageBase64
	{
		get
		{
			return _pendingChatImageBase64;
		}
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_pendingChatImageBase64, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PendingChatImageBase64);
				_pendingChatImageBase64 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PendingChatImageBase64);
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
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHandRaised);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsLeaveRequestAllowed
	{
		get
		{
			return _isLeaveRequestAllowed;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isLeaveRequestAllowed, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsLeaveRequestAllowed);
				_isLeaveRequestAllowed = value;
				OnIsLeaveRequestAllowedChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsLeaveRequestAllowed);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int LeaveTypeIndex
	{
		get
		{
			return _leaveTypeIndex;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_leaveTypeIndex, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveTypeIndex);
				_leaveTypeIndex = value;
				OnLeaveTypeIndexChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveTypeIndex);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int LeaveDurationMinutes
	{
		get
		{
			return _leaveDurationMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_leaveDurationMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveDurationMinutes);
				_leaveDurationMinutes = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveDurationMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int LeavePeriods
	{
		get
		{
			return _leavePeriods;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_leavePeriods, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeavePeriods);
				_leavePeriods = value;
				OnLeavePeriodsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeavePeriods);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LeaveReason
	{
		get
		{
			return _leaveReason;
		}
		[MemberNotNull("_leaveReason")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_leaveReason, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveReason);
				_leaveReason = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveReason);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsLeavePending
	{
		get
		{
			return _isLeavePending;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isLeavePending, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsLeavePending);
				_isLeavePending = value;
				OnIsLeavePendingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsLeavePending);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LeaveResultText
	{
		get
		{
			return _leaveResultText;
		}
		[MemberNotNull("_leaveResultText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_leaveResultText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveResultText);
				_leaveResultText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveResultText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int LeaveRemainingSeconds
	{
		get
		{
			return _leaveRemainingSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_leaveRemainingSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveRemainingSeconds);
				_leaveRemainingSeconds = value;
				OnLeaveRemainingSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveRemainingSeconds);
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
				OnIsOnLeaveChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOnLeave);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string RandomCallResult
	{
		get
		{
			return _randomCallResult;
		}
		[MemberNotNull("_randomCallResult")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_randomCallResult, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RandomCallResult);
				_randomCallResult = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RandomCallResult);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowRandomCall
	{
		get
		{
			return _showRandomCall;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showRandomCall, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowRandomCall);
				_showRandomCall = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowRandomCall);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkRequestTitle
	{
		get
		{
			return _homeworkRequestTitle;
		}
		[MemberNotNull("_homeworkRequestTitle")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkRequestTitle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkRequestTitle);
				_homeworkRequestTitle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkRequestTitle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasHomeworkRequest
	{
		get
		{
			return _hasHomeworkRequest;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasHomeworkRequest, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasHomeworkRequest);
				_hasHomeworkRequest = value;
				OnHasHomeworkRequestChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasHomeworkRequest);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkDeadlineText
	{
		get
		{
			return _homeworkDeadlineText;
		}
		[MemberNotNull("_homeworkDeadlineText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkDeadlineText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkDeadlineText);
				_homeworkDeadlineText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkDeadlineText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSubmittingHomework
	{
		get
		{
			return _isSubmittingHomework;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSubmittingHomework, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSubmittingHomework);
				_isSubmittingHomework = value;
				OnIsSubmittingHomeworkChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSubmittingHomework);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HomeworkSubmitted
	{
		get
		{
			return _homeworkSubmitted;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_homeworkSubmitted, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkSubmitted);
				_homeworkSubmitted = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkSubmitted);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkFilePath
	{
		get
		{
			return _homeworkFilePath;
		}
		[MemberNotNull("_homeworkFilePath")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkFilePath, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkFilePath);
				_homeworkFilePath = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkFilePath);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkCollectMode
	{
		get
		{
			return _homeworkCollectMode;
		}
		[MemberNotNull("_homeworkCollectMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkCollectMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkCollectMode);
				_homeworkCollectMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkCollectMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBlackScreen
	{
		get
		{
			return _isBlackScreen;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isBlackScreen, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBlackScreen);
				_isBlackScreen = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBlackScreen);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSilenced
	{
		get
		{
			return _isSilenced;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSilenced, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSilenced);
				_isSilenced = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSilenced);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ReceivedFileItem> ReceivedFiles
	{
		get
		{
			return _receivedFiles;
		}
		[MemberNotNull("_receivedFiles")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ReceivedFileItem>>.Default.Equals(_receivedFiles, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ReceivedFiles);
				_receivedFiles = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ReceivedFiles);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<UploadHistoryItem> UploadHistory
	{
		get
		{
			return _uploadHistory;
		}
		[MemberNotNull("_uploadHistory")]
		set
		{
			if (!EqualityComparer<ObservableCollection<UploadHistoryItem>>.Default.Equals(_uploadHistory, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UploadHistory);
				_uploadHistory = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UploadHistory);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string CurrentGroupName
	{
		get
		{
			return _currentGroupName;
		}
		[MemberNotNull("_currentGroupName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_currentGroupName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CurrentGroupName);
				_currentGroupName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CurrentGroupName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> AvailableGroups
	{
		get
		{
			return _availableGroups;
		}
		[MemberNotNull("_availableGroups")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_availableGroups, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AvailableGroups);
				_availableGroups = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AvailableGroups);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ConnectedChannel
	{
		get
		{
			return _connectedChannel;
		}
		[MemberNotNull("_connectedChannel")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_connectedChannel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ConnectedChannel);
				_connectedChannel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ConnectedChannel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<NetworkInterfaceInfo> NetworkInterfaces
	{
		get
		{
			return _networkInterfaces;
		}
		[MemberNotNull("_networkInterfaces")]
		set
		{
			if (!EqualityComparer<ObservableCollection<NetworkInterfaceInfo>>.Default.Equals(_networkInterfaces, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NetworkInterfaces);
				_networkInterfaces = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NetworkInterfaces);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public NetworkInterfaceInfo? SelectedNetworkInterface
	{
		get
		{
			return _selectedNetworkInterface;
		}
		set
		{
			if (!EqualityComparer<NetworkInterfaceInfo>.Default.Equals(_selectedNetworkInterface, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedNetworkInterface);
				_selectedNetworkInterface = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedNetworkInterface);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string BindAddressDisplay
	{
		get
		{
			return _bindAddressDisplay;
		}
		[MemberNotNull("_bindAddressDisplay")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_bindAddressDisplay, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BindAddressDisplay);
				_bindAddressDisplay = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BindAddressDisplay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ClearPendingChatImageCommand => clearPendingChatImageCommand ?? (clearPendingChatImageCommand = new RelayCommand(ClearPendingChatImage));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand OpenScoreHistoryCommand => openScoreHistoryCommand ?? (openScoreHistoryCommand = new AsyncRelayCommand(OpenScoreHistory));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SaveConfigCommand => saveConfigCommand ?? (saveConfigCommand = new RelayCommand(SaveConfig));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RequestExitCommand => requestExitCommand ?? (requestExitCommand = new AsyncRelayCommand(RequestExitAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand CloseNoticeCommand => closeNoticeCommand ?? (closeNoticeCommand = new RelayCommand(CloseNotice));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand HandRaiseCommand => handRaiseCommand ?? (handRaiseCommand = new AsyncRelayCommand(HandRaiseAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand CancelHandRaiseCommand => cancelHandRaiseCommand ?? (cancelHandRaiseCommand = new RelayCommand(CancelHandRaise));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SubmitLeaveRequestCommand => submitLeaveRequestCommand ?? (submitLeaveRequestCommand = new AsyncRelayCommand(SubmitLeaveRequestAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendChatCommand => sendChatCommand ?? (sendChatCommand = new AsyncRelayCommand(SendChatAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendChatImageCommand => sendChatImageCommand ?? (sendChatImageCommand = new AsyncRelayCommand(SendChatImageAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SubmitHomeworkCommand => submitHomeworkCommand ?? (submitHomeworkCommand = new AsyncRelayCommand(SubmitHomeworkAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand CloseRandomCallCommand => closeRandomCallCommand ?? (closeRandomCallCommand = new RelayCommand(CloseRandomCall));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<string> JoinGroupCommand => joinGroupCommand ?? (joinGroupCommand = new AsyncRelayCommand<string>(JoinGroupAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand MarkAllNotificationsReadCommand => markAllNotificationsReadCommand ?? (markAllNotificationsReadCommand = new RelayCommand(MarkAllNotificationsRead));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<StudentNotification?> ClickNotificationCommand => clickNotificationCommand ?? (clickNotificationCommand = new RelayCommand<StudentNotification>(ClickNotification));

	public event Action? DiscoveredChannelsChanged;

	public event Action<LockScreenMessage>? LockScreenRequested;

	public event Action? UnlockScreenRequested;

	public event Action? PauseShutdownLockRequested;

	public event Action? PauseShutdownLockReleased;

	public event Action? ExitApprovedEvent;

	public event Action<string>? BlackScreenRequested;

	public event Action? BlackScreenCancelled;

	public event Action<bool>? BroadcastModeChanged;

	public event Action? NewIncomingMessage;

	public event Action? RequestScrollToBottom;

	public event Action<int>? ToastClickedTabIndex;

	private void ResetAppliedWindowModeState()
	{
		_appliedWindowMode = null;
		_appliedLayoutMode = null;
		_appliedFixedPosition = null;
		_appliedAllowStudentResize = null;
		_appliedCustomRect = null;
	}

	public void SetPendingChatImage(BitmapSource? bitmap, string? base64)
	{
		PendingChatImage = bitmap;
		PendingChatImageBase64 = base64;
	}

	[RelayCommand]
	public void ClearPendingChatImage()
	{
		PendingChatImage = null;
		PendingChatImageBase64 = null;
	}

	public static string GetShortIp(string? ip)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			return string.Empty;
		}
		string text = ip.Trim();
		int num = text.IndexOf(':');
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		string[] array = text.Split('.');
		if (array.Length == 4)
		{
			return array[2] + "." + array[3];
		}
		return text;
	}

	public MainViewModel()
	{
		Instance = this;
		_config = StudentConfig.Load();
		if (_config.EnableDebugLog)
		{
			SimpleLogger.Enabled = true;
			SimpleLogger.IsDebugEnabled = true;
		}
		if (string.IsNullOrEmpty(ReadRegistryStudentId()) && !string.IsNullOrEmpty(_config.StudentId) && _config.StudentId.StartsWith("student-"))
		{
			_config.StudentName = "未设置";
			_config.Save();
		}
		StudentName = _config.StudentName;
		StudentId = _config.StudentId;
		UpdateScoreHistoryAvailability();
		RefreshNetworkInterfaces();
		_tcpClient = new TcpStudentClient(_config);
		_heartbeatService = new HeartbeatService(_tcpClient, _config);
		if (_heartbeatService.ActivityMonitor != null)
		{
			_heartbeatService.ActivityMonitor.PeakClicksWarningTriggered += delegate
			{
				if (IsClassInSession)
				{
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						new ToastNotificationWindow("鼠标点击异常警告", "你点击鼠标过于频繁，请专心听讲！", "⚠", isTopRight: true, 5, 5).ShowManaged();
					});
				}
			};
		}
		_commandHandler = new CommandHandler();
		_forbiddenWordService = new ForbiddenWordService();
		_performanceMonitor = new PerformanceMonitorService();
		_networkEnforcement = new NetworkEnforcementService();
		_keyboardHook = new LowLevelKeyboardHookService();
		_inputControl = new InputControlService();
		_secureDesktopMonitor = new SecureDesktopMonitorService(System.Windows.Application.Current.Dispatcher);
		_secureDesktopMonitor.SecureDesktopDetected += delegate
		{
			SendBehaviorLog("安全桌面触发", "学生在广播期间按了 Ctrl+Alt+Del");
		};
		_secureDesktopMonitor.Start();
		_kernelDriver = new KernelDriverClient();
		_kernelDriver.ClearNetLists();
		_kernelDriver.SetNetFilterMode(0);
		_desktopIsolation = new DesktopIsolationService();
		_networkControlService = new NetworkControlService(_kernelDriver);
		_networkManage = new NetworkManageService();
		_discoveryClient = new UdpDiscoveryClient(_config);
		_igmpKeepAlive = new IgmpKeepAliveService("224.52.52.1", "239.255.52.1", "225.42.42.1");
		_igmpKeepAlive.Start();
		SetupEventHandlers();
		_networkEnforcement.GatewayMonitor = _networkManage;
		_networkEnforcement.Start(_config.DisableWifi, _config.KeepEthernetEnabled, (!_config.HasSyncedAdapterPolicy) ? 8000 : 0);
		_heartbeatService.GatewayDisabledProvider = () => _networkManage.IsGatewayDisabled;
		SetupDiscoveryHandler();
		SubscribeNetworkChangeNotifications();
		StartDiscovery();
		Task.Run(delegate
		{
			try
			{
				(bool allOk, bool needsReboot) tuple = DriverInstaller.EnsureDriversInstalled();
				var (flag, _) = tuple;
				if (tuple.needsReboot)
				{
					SimpleLogger.Warn("[MainViewModel] 驱动首次安装，需要重启后生效。");
					System.Windows.Application.Current.Dispatcher.Invoke(delegate
					{
						if (System.Windows.MessageBox.Show("已完成安全管控驱动的首次安装。\n\n需要重启计算机才能加载驱动，是否立即重启？", "需要重启", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
						{
							Process.Start("shutdown", "/r /t 10 /c \"智慧课堂：驱动首次安装完成，即将重启\"");
						}
					});
					return;
				}
				if (flag)
				{
					DriverInstaller.UpgradeToAutoStart();
					DriverInstaller.StartDrivers();
					bool value = _kernelDriver.ProtectProcess(Environment.ProcessId);
					_kernelDriver.SetBlockAllKeys(block: false);
					_kernelDriver.ClearNetLists();
					_kernelDriver.SetNetFilterMode(0);
					SimpleLogger.Info($"[MainViewModel] 内核驱动全部就绪, 进程保护={value}");
				}
				else
				{
					SimpleLogger.Warn("[MainViewModel] 内核驱动安装检查部分失败，尝试启动已注册的驱动");
					DriverInstaller.StartDrivers();
					_kernelDriver.ProtectProcess(Environment.ProcessId);
					_kernelDriver.SetBlockAllKeys(block: false);
					_kernelDriver.ClearNetLists();
					_kernelDriver.SetNetFilterMode(0);
				}
				try
				{
					var (value2, flag2, value3, _, _, _, _) = _kernelDriver.GetDriverDiagnostics();
					SimpleLogger.Info($"[MainViewModel] 内核驱动诊断: KbdFilter={value2}, ProcProtect.ObCallbacks={flag2}, NetFilter={value3}");
					if (!flag2)
					{
						SimpleLogger.Warn("[MainViewModel] ⚠ ScProcProtect 的 ObRegisterCallbacks 未注册，进程无法被保护！可能需要重启系统。");
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[MainViewModel] 驱动诊断查询失败: " + ex.Message);
				}
			}
			catch (Exception ex2)
			{
				SimpleLogger.Warn("[MainViewModel] Driver startup failed: " + ex2.Message);
			}
		});
		_studentIdCheckTimer = new System.Threading.Timer(CheckAndReportStudentId, null, 5000, 60000);
		_idleCheckTimer = new System.Threading.Timer(CheckIdleState, null, 30000, 30000);
		Task.Run(async delegate
		{
			try
			{
				string localIPAddress = NetworkHelper.GetLocalIPAddress(_config.LocalBindAddressForDiscovery);
				_classStatusService = new ClassStatusService(localIPAddress, _config.GetEffectiveWsEndpoint());
				_classStatusService.ClassStarted += OnCloudClassStarted;
				_classStatusService.ClassEnded += OnCloudClassEnded;
				_classStatusService.ConnectionChanged += OnCloudConnectionChanged;
				_classStatusService.Start();
				System.Windows.Application.Current?.Dispatcher.Invoke(() => CloudStatus = "云端连接中… (" + _classStatusService.RoomId + ")");
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[MainViewModel] ClassStatusService 启动失败: " + ex.Message);
			}
		});
	}

	private void RefreshNetworkInterfaces()
	{
		NetworkInterfaces.Clear();
		List<NetworkInterfaceInfo> localIPv4Addresses = NetworkHelper.GetLocalIPv4Addresses();
		foreach (NetworkInterfaceInfo item in localIPv4Addresses)
		{
			NetworkInterfaces.Add(item);
		}
		if (!string.IsNullOrWhiteSpace(_config.LocalBindAddressForDiscovery))
		{
			SelectedNetworkInterface = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => n.Address.ToString() == _config.LocalBindAddressForDiscovery || n.InterfaceName == _config.LocalBindAddressForDiscovery);
			BindAddressDisplay = _config.LocalBindAddressForDiscovery;
		}
		else
		{
			string autoIp = NetworkHelper.GetLocalIPAddress();
			NetworkInterfaceInfo networkInterfaceInfo = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual && n.Address.ToString() == autoIp);
			if (networkInterfaceInfo == null)
			{
				networkInterfaceInfo = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual);
			}
			SelectedNetworkInterface = networkInterfaceInfo;
			BindAddressDisplay = "自动 (默认路由)";
		}
		int num = localIPv4Addresses.Count((NetworkInterfaceInfo n) => n.IsVirtual);
		if (num > 0)
		{
			SimpleLogger.Info($"检测到 {num} 个虚拟网卡（已在自动模式下排除）: " + string.Join(", ", from n in localIPv4Addresses
				where n.IsVirtual
				select $"{n.InterfaceName}({n.Address})"));
		}
	}

	private void SetupEventHandlers()
	{
		_tcpClient.OnConnected += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				_reconnectCountdownCts?.Cancel();
				IsConnected = true;
				UpdateTeacherConnectedMutex(connected: true);
				ConnectionStatus = "已连接";
				StatusMessage = "已连接到教师端";
				_heartbeatService.IsGatewayDisabled = _networkManage.IsGatewayDisabled;
				_heartbeatService.Start();
				SendBehaviorLog("上线", "学生端已连接到教师端");
				GuardianNotifier.IsConnectedToTeacher = true;
				Task.Run(delegate
				{
					GuardianNotifier.SendHeartbeat();
					GuardianNotifier.NotifyTeacherEndpoint(_tcpClient.LastHost, _tcpClient.LastPort, _config.ClassroomId);
				});
				CheckAndCancelDisconnectCountdownInternal();
				StartPriorityChannelPoll();
				if (_networkManage.IsGatewayDisabled)
				{
					List<GatewayBackupRecord> backupRecords = _networkManage.GetBackupRecords();
					NetworkGatewayControlMessage message = new NetworkGatewayControlMessage
					{
						Disabled = true,
						BackupRecords = backupRecords,
						ClientId = _config.StudentId
					};
					_tcpClient.SendMessageAsync(message);
					SimpleLogger.Info("[网络管控] 检测到本地处于断网状态，已主动上报网关备份数据至教师端");
				}
				_tcpClient.SendMessageAsync(new BroadcastStatusQueryMessage
				{
					ClientId = _config.StudentId
				});
				_tcpClient.SendMessageAsync(new ClassStatusQueryMessage
				{
					ClientId = _config.StudentId
				});
			});
		};
		_tcpClient.OnDisconnected += delegate
		{
			TcpStudentClient tcpClient = _tcpClient;
			if (tcpClient == null || !tcpClient.IsConnected)
			{
				_broadcastDriverCts?.Cancel();
				_broadcastDriverCts = null;
				StudentDemoSenderService.Instance.StopDemo();
				foreach (KeyValuePair<string, TaskCompletionSource<FileSubmitAckMessage>> pendingFileSubmitAck in _pendingFileSubmitAcks)
				{
					if (_pendingFileSubmitAcks.TryRemove(pendingFileSubmitAck.Key, out TaskCompletionSource<FileSubmitAckMessage> value))
					{
						value.TrySetResult(new FileSubmitAckMessage
						{
							Success = false,
							Message = "与教师端连接已断开，请重连后重新提交",
							TransferId = pendingFileSubmitAck.Key
						});
					}
				}
				bool isBroadcastActive = _isBroadcastActive;
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					StopPriorityChannelPoll();
					IsConnected = false;
					UpdateTeacherConnectedMutex(connected: false);
					_heartbeatService.Stop();
					_heartbeatService.IsRemoteControlling = false;
					GuardianNotifier.IsConnectedToTeacher = false;
					if (!_sessionPaused)
					{
						Task.Run(delegate
						{
							GuardianNotifier.SendHeartbeat();
						});
					}
					if (_isBroadcastActive)
					{
						ExitBroadcastModeSafely("教师端掉线退出广播");
					}
					if (IsLeavePending)
					{
						IsLeavePending = false;
						_currentLeaveRequestId = string.Empty;
						LeaveResultText = "⚠\ufe0f 教师端已断开，请假申请已取消";
					}
					_ = _networkControlService?.IsEnabled;
					_networkControlService?.ApplyConfig(enabled: false, isWhitelistMode: false, new List<string>());
					if (!_sessionPaused && !_isVoluntaryDisconnect && !_isSwitchingConnection)
					{
						ConnectionStatus = "连接断开";
						StatusMessage = "与教师端的连接已断开，正在重连...";
						_tcpClient.ReconnectAsync();
						if (_disconnectShutdownMinutes > 0)
						{
							StartDisconnectShutdownCountdownAsync();
						}
					}
					else if (_isSwitchingConnection)
					{
						_isSwitchingConnection = false;
						ConnectionStatus = "切换中";
						StatusMessage = "正在切换至目标教师端...";
					}
					else if (_isVoluntaryDisconnect)
					{
						_isVoluntaryDisconnect = false;
						ConnectionStatus = "频道切换";
						StatusMessage = "优先频道已上线，正在重新连接...";
						_config.ClassroomId = _config.InstallChannel;
						_config.TeacherServerAddress = "";
						StartDiscovery();
					}
				});
				if (isBroadcastActive)
				{
					Task.Run(delegate
					{
						try
						{
							_kbdBlockRenewalTimer?.Dispose();
							_kbdBlockRenewalTimer = null;
							_kernelDriver.SetBlockAllKeys(block: false);
							ResetNetFilterMode();
						}
						catch (Exception ex)
						{
							SimpleLogger.Error("掉线清理内核驱动异常", ex);
						}
					});
				}
			}
		};
		_tcpClient.OnReconnectExhausted += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "多次重连失败，正在重新搜索教师端...";
				_discoveryClient.RestartDiscovery();
			});
		};
		_tcpClient.OnReconnectProgress += delegate(int attempt, int delaySec)
		{
			ShowReconnectCountdownAsync(attempt, delaySec);
		};
		_tcpClient.OnMessageReceived += delegate(BaseMessage msg)
		{
			_commandHandler.HandleMessage(msg);
		};
		_commandHandler.OnHeartbeatAckReceived += delegate(HeartbeatAckMessage ackMsg)
		{
			if (_heartbeatService != null && _heartbeatService.ActivityMonitor != null)
			{
				_heartbeatService.ActivityMonitor.EnableClickFrequencyDetection = ackMsg.EnableClickFrequencyDetection;
				_heartbeatService.ActivityMonitor.PeakClicksThreshold = ackMsg.PeakClicksPerSecondThreshold;
				_heartbeatService.ActivityMonitor.PeakClicks5SecThreshold = ackMsg.ClickFrequency5SecThreshold;
			}
			_isTeacherDebugModeEnabled = ackMsg.IsDebugMode;
			ToggleDebugMonitorWindow(ackMsg.IsDebugMode);
			if (!ackMsg.IsBroadcasting && _isBroadcastActive)
			{
				SimpleLogger.Warn("[HeartbeatAck] 心跳回包显示教师端已不在广播状态，学生端自动对齐退出");
				ExitBroadcastModeSafely("心跳ACK状态校准对齐");
			}
		};
		_commandHandler.OnNoticeReceived += delegate(NoticeMessage notice)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				LastNoticeTitle = notice.Title;
				LastNoticeContent = notice.Content;
				StatusMessage = "收到通知: " + notice.Title;
				StudentNotification item = new StudentNotification
				{
					Title = notice.Title,
					Content = notice.Content,
					Time = DateTime.Now,
					TargetTabIndex = 4
				};
				AddNotification(item);
				if (notice.Title == "空闲提醒")
				{
					_idleNoticeToast?.ForceClose();
					ToastNotificationWindow idleToast = new ToastNotificationWindow("\ud83d\udce2 " + notice.Title, notice.Content, "\ud83d\udce2", isTopRight: true, notice.DismissDelay);
					idleToast.OnClicked = delegate
					{
						this.ToastClickedTabIndex?.Invoke(4);
					};
					idleToast.Closed += delegate
					{
						if (_idleNoticeToast == idleToast)
						{
							_idleNoticeToast = null;
						}
					};
					_idleNoticeToast = idleToast;
					idleToast.ShowManaged();
				}
				else
				{
					ShowNoticeToast("\ud83d\udce2 " + notice.Title, notice.Content, "\ud83d\udce2", 4, notice.DismissDelay);
				}
			});
		};
		_commandHandler.OnLockScreen += delegate(LockScreenMessage lockMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsLocked = true;
				UpdateHeartbeatStatus();
				StatusMessage = "屏幕已锁定";
				UpdateKeyboardHookState();
				_inputControl.SetTaskManagerDisabled(disabled: true);
				this.LockScreenRequested?.Invoke(lockMsg);
			});
		};
		_commandHandler.OnUnlockScreen += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsLocked = false;
				IsBlackScreen = false;
				UpdateHeartbeatStatus();
				StatusMessage = "屏幕已解锁";
				UpdateKeyboardHookState();
				if (!_isBroadcastActive)
				{
					_inputControl.SetTaskManagerDisabled(disabled: false);
				}
				this.UnlockScreenRequested?.Invoke();
				this.BlackScreenCancelled?.Invoke();
			});
		};
		_commandHandler.OnClassStarted += delegate(StartClassMessage startMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsClassInSession = true;
				TeacherName = startMsg.TeacherName;
				CourseName = startMsg.CourseName;
				ClassName = startMsg.ClassName;
				ClassStatus = "课堂进行中";
				UpdateHeartbeatStatus();
				_heartbeatService.ClassStartTime = DateTime.Now;
				_heartbeatService.BroadcastEndTime = null;
				StatusMessage = ((!string.IsNullOrWhiteSpace(startMsg.CourseName) && startMsg.CourseName != "默认课程") ? ("课堂已开始: " + startMsg.CourseName) : "课堂已开始");
				SendBehaviorLog("加入课堂", "课程: " + startMsg.CourseName + ", 教师: " + startMsg.TeacherName);
				_heartbeatService.ActivityMonitor?.ResetActivityCounters();
				_scoreNoticeHistory.Clear();
				ScoreHistoryItems.Clear();
				if (IsOnLeave && _leaveTimer == null && LeaveRemainingSeconds > 0)
				{
					_leaveTimer = new System.Threading.Timer(delegate
					{
						System.Windows.Application.Current?.Dispatcher.Invoke(delegate
						{
							LeaveRemainingSeconds--;
							if (LeaveRemainingSeconds <= 0)
							{
								EndLeave();
							}
						});
					}, null, 1000, 1000);
					StatusMessage = $"课堂已恢复，请假计时继续（剩余 {LeaveRemainingSeconds / 60}分{LeaveRemainingSeconds % 60}秒）";
				}
			});
		};
		_commandHandler.OnClassEnded += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(ExitClassSession);
		};
		_commandHandler.OnExitApproved += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				_isExitApproved = true;
				StatusMessage = "退出申请已批准，即将退出...";
				this.ExitApprovedEvent?.Invoke();
			});
		};
		_commandHandler.OnExitDenied += delegate(string reason)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				StatusMessage = "退出被拒绝: " + reason;
				System.Windows.MessageBox.Show("退出申请被拒绝\n原因：" + reason, "退出被拒绝", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			});
		};
		_commandHandler.OnBlackScreen += delegate(BlackScreenMessage bsMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsBlackScreen = true;
				UpdateHeartbeatStatus();
				StatusMessage = "黑屏中 - 请认真听讲";
				UpdateKeyboardHookState();
				_inputControl.SetTaskManagerDisabled(disabled: true);
				this.BlackScreenRequested?.Invoke(bsMsg.DisplayText);
			});
		};
		_commandHandler.OnScreenCaptureRequest += async delegate(ScreenCaptureRequest req)
		{
			try
			{
				var (imageData, width, height) = ScreenCaptureService.CaptureScreen(req.Quality, req.Scale);
				if (!string.IsNullOrEmpty(imageData))
				{
					ScreenCaptureResponse message = new ScreenCaptureResponse
					{
						ImageData = imageData,
						ScreenWidth = width,
						ScreenHeight = height,
						CaptureTime = DateTime.Now,
						ClientId = _config.StudentId
					};
					await _tcpClient.SendMessageAsync(message);
					SimpleLogger.Debug($"[Screenshot] 已发送截图: {imageData.Length} chars, {width}x{height}");
				}
				else
				{
					SimpleLogger.Warn("[Screenshot] 截图返回空数据，跳过发送（NativeCaster 和 GDI+ 均失败）");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("发送屏幕截图失败", ex);
			}
		};
		_commandHandler.OnSilenceOn += delegate
		{
			AudioService.SetSystemMute(mute: true);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsSilenced = true;
				UpdateHeartbeatStatus();
				StatusMessage = "静默模式已开启 - 系统已静音";
			});
			_silenceEnforcementTimer?.Dispose();
			_silenceEnforcementTimer = new System.Threading.Timer(delegate
			{
				if (IsSilenced)
				{
					AudioService.SetSystemMute(mute: true);
				}
			}, null, 3000, 3000);
		};
		_commandHandler.OnSilenceOff += delegate
		{
			_silenceEnforcementTimer?.Dispose();
			_silenceEnforcementTimer = null;
			AudioService.SetSystemMute(mute: false);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsSilenced = false;
				UpdateHeartbeatStatus();
				StatusMessage = "静默模式已关闭 - 系统已取消静音";
			});
		};
		_commandHandler.OnDisableUsb += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "USB存储已禁用";
				SimpleLogger.Info("[审计] USB存储已禁用");
			});
		};
		_commandHandler.OnEnableUsb += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "USB存储已启用";
				SimpleLogger.Info("[审计] USB存储已启用");
			});
		};
		_commandHandler.OnDisableHealthCheck += delegate
		{
			_hasReceivedHealthCheckFromTeacher = true;
			SetHealthCheckTask(enable: false);
		};
		_commandHandler.OnEnableHealthCheck += delegate
		{
			_hasReceivedHealthCheckFromTeacher = true;
			SetHealthCheckTask(enable: true);
		};
		Task.Run(async delegate
		{
			await Task.Delay(2000);
			if (!_hasReceivedHealthCheckFromTeacher)
			{
				SetHealthCheckTask(enable: false);
			}
		});
		_commandHandler.OnDisconnectShutdownConfig += delegate(DisconnectShutdownConfigMessage dsMsg)
		{
			_disconnectShutdownMinutes = (dsMsg.Enabled ? dsMsg.ShutdownMinutes : 0);
			_disconnectShutdownTier = dsMsg.Tier;
			if (!dsMsg.Enabled || dsMsg.ShutdownMinutes == 0)
			{
				_disconnectShutdownCts?.Cancel();
				_shutdownToast?.ForceClose();
				_shutdownToast = null;
				ClearDisconnectDeadline();
			}
			try
			{
				string text = (dsMsg.Enabled ? $"SET_DISCONNECT_SHUTDOWN|{dsMsg.ShutdownMinutes}|{dsMsg.WarningMinutes}" : "SET_DISCONNECT_SHUTDOWN|0|0");
				GuardianNotifier.SendIpcCommandSafe(text);
				SimpleLogger.Info("已转发掉线关机配置到守护进程: " + text);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("转发掉线关机配置失败", ex);
			}
		};
		_commandHandler.OnUninstallAuthorize += delegate(UninstallAuthorizeMessage msg)
		{
			WriteUninstallToken(msg);
		};
		_commandHandler.OnIdleChallenge += delegate(IdleChallengeMessage challengeMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke((Func<Task>)async delegate
			{
				int num = ((challengeMsg.TimeoutSeconds > 0) ? challengeMsg.TimeoutSeconds : 30);
				CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(num));
				int? num2 = await ShowIdleChallengeDialogAsync(challengeMsg.Question, num, cancellationTokenSource.Token);
				IdleChallengeResponseMessage message = new IdleChallengeResponseMessage
				{
					ClientId = _config.StudentId,
					TimedOut = !num2.HasValue,
					Answer = num2.GetValueOrDefault()
				};
				await _tcpClient.SendMessageAsync(message);
			});
		};
		_commandHandler.OnAttentionCheck += delegate(AttentionCheckMessage attentionMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				HandleAttentionCheckReceived(attentionMsg);
			});
		};
		_commandHandler.OnProcessBlacklist += delegate(ProcessBlacklistMessage msg)
		{
			_blockedProcesses = msg.BlockedProcesses;
			_processBlacklistTimer?.Dispose();
			_processBlacklistTimer = new System.Threading.Timer(EnforceProcessBlacklist, null, 0, 3000);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "已设置进程黑名单: " + string.Join(", ", msg.BlockedProcesses);
			});
		};
		_commandHandler.OnProcessControl += delegate
		{
			ForbiddenWordService.TryTerminateForegroundWindow(out string result);
			System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = result);
		};
		_commandHandler.OnRandomCall += delegate(RandomCallMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				RandomCallResult = msg.TargetStudentName;
				ShowRandomCall = true;
				if (msg.TargetStudentId == _config.StudentId)
				{
					StatusMessage = "\ud83c\udfaf 你被点名了！";
					System.Windows.MessageBox.Show("你被教师点名了！\n请回答问题。", "随机点名", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
				else
				{
					StatusMessage = "随机点名: " + msg.TargetStudentName;
				}
			});
		};
		_commandHandler.OnRollCallCollectStart += delegate(RollCallCollectStartMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				if (ActiveRollCallCollectWindow != null)
				{
					try
					{
						ActiveRollCallCollectWindow.ForceClose();
					}
					catch
					{
					}
				}
				ActiveRollCallCollectWindow = new RollCallCollectWindow(this, msg.PreviouslySubmittedNumber);
				ActiveRollCallCollectWindow.Show();
			});
		};
		_commandHandler.OnRollCallCollectReject += delegate(RollCallCollectRejectMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				if (ActiveRollCallCollectWindow != null)
				{
					ActiveRollCallCollectWindow.ShowConflict(msg.ConflictStudentName, msg.Reason);
				}
			});
		};
		_commandHandler.OnRollCallCollectEnd += delegate
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				if (ActiveRollCallCollectWindow != null)
				{
					try
					{
						ActiveRollCallCollectWindow.ForceClose();
					}
					catch
					{
					}
					ActiveRollCallCollectWindow = null;
				}
			});
		};
		_commandHandler.OnChatMessage += delegate(ChatMessageModel chat)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				if (!(chat.ClientId == _config.StudentId))
				{
					_ = chat.IsTeacher;
					ChatMessages.Add(new ChatDisplayItem
					{
						SenderName = chat.SenderName,
						Content = chat.Content,
						ImageData = chat.ImageData,
						IsTeacher = chat.IsTeacher,
						IsMe = false
					});
					if (chat.IsTeacher)
					{
						ShowToast("\ud83d\udcac " + chat.SenderName, string.IsNullOrEmpty(chat.ImageData) ? chat.Content : "[图片]", "\ud83d\udcac", 2);
						AddNotification(new StudentNotification
						{
							Title = "\ud83d\udcac " + chat.SenderName,
							Content = (string.IsNullOrEmpty(chat.ImageData) ? chat.Content : "[图片]"),
							Time = DateTime.Now,
							TargetTabIndex = 2
						});
					}
					this.NewIncomingMessage?.Invoke();
				}
			});
		};
		_commandHandler.OnChatHistorySync += delegate(ChatHistorySyncMessage histMsg)
		{
			System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
			{
				if (histMsg.Entries.Count == 0)
				{
					return;
				}
				ChatMessages.Clear();
				foreach (ChatHistoryEntry item8 in histMsg.Entries.OrderBy((ChatHistoryEntry x) => x.TimeTicks))
				{
					ChatMessages.Add(new ChatDisplayItem
					{
						SenderName = item8.SenderName,
						Content = item8.Content,
						IsTeacher = item8.IsTeacher,
						IsMe = false,
						Time = new DateTime(item8.TimeTicks, DateTimeKind.Utc).ToLocalTime()
					});
				}
			});
		};
		_commandHandler.OnFileCollectRequest += delegate(FileCollectRequestMessage req)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				bool num = !string.Equals(_homeworkCollectionId, req.CollectionId, StringComparison.Ordinal);
				HomeworkRequestTitle = req.Title;
				_homeworkCollectionId = req.CollectionId;
				_homeworkDeadline = req.Deadline;
				HasHomeworkRequest = req.Deadline > DateTime.Now;
				if (num)
				{
					HomeworkSubmitted = false;
					HomeworkFilePath = string.Empty;
				}
				HomeworkCollectMode = req.CollectMode ?? "SingleFile";
				_homeworkMaxFileSizeMB = ((req.MaxFileSizeMB >= 0) ? req.MaxFileSizeMB : 50);
				OnPropertyChanged("IsFolderCollectMode");
				UpdateHomeworkDeadline();
				StatusMessage = (req.IsSubmissionGracePeriod ? ("作业收集已结束，可在剩余时间内补交: " + req.Title) : ("\ud83d\udce5 收到作业收集请求: " + req.Title));
				ShowToast("\ud83d\udcdd 作业收集", req.IsSubmissionGracePeriod ? ("作业收集已结束，请在剩余时间内补交：" + req.Title) : ("教师发起作业收集：" + req.Title), "\ud83d\udce4", 3);
				AddNotification(new StudentNotification
				{
					Title = "\ud83d\udcdd 作业收集",
					Content = (req.IsSubmissionGracePeriod ? ("作业收集已结束，请在剩余时间内补交：" + req.Title) : $"教师发起作业收集：{req.Title} (截止时间: {_homeworkDeadline:HH:mm})"),
					Time = DateTime.Now,
					TargetTabIndex = 3
				});
			});
		};
		_commandHandler.OnFileSubmitAck += delegate(FileSubmitAckMessage ack)
		{
			if (!string.IsNullOrEmpty(ack.TransferId) && _pendingFileSubmitAcks.TryRemove(ack.TransferId, out TaskCompletionSource<FileSubmitAckMessage> value))
			{
				value.TrySetResult(ack);
			}
			else
			{
				string text = _pendingFileSubmitAcks.Keys.FirstOrDefault();
				if (text != null && _pendingFileSubmitAcks.TryRemove(text, out TaskCompletionSource<FileSubmitAckMessage> value2))
				{
					value2.TrySetResult(ack);
				}
			}
		};
		_commandHandler.OnFileReceived += delegate(FileSubmitMessage fileMsg)
		{
			try
			{
				string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
				string saveDir = Path.Combine(folderPath, "教师下发文件");
				if (!Directory.Exists(saveDir))
				{
					Directory.CreateDirectory(saveDir);
				}
				string filePath = Path.Combine(saveDir, fileMsg.FileName);
				byte[] bytes = Convert.FromBase64String(fileMsg.FileData);
				File.WriteAllBytes(filePath, bytes);
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					string sizeText = ((fileMsg.FileSize < 1048576) ? $"{fileMsg.FileSize / 1024}KB" : $"{(double)fileMsg.FileSize / 1024.0 / 1024.0:F1}MB");
					ReceivedFiles.Add(new ReceivedFileItem
					{
						FileName = fileMsg.FileName,
						SizeText = sizeText,
						SavePath = filePath,
						FolderPath = saveDir,
						Progress = 100,
						IsCompleted = true
					});
					StatusMessage = "已接收文件: " + fileMsg.FileName;
					ShowToast("\ud83d\udce5 收到文件", fileMsg.FileName, "\ud83d\udcc1", 3);
					AddNotification(new StudentNotification
					{
						Title = "\ud83d\udce5 收到文件",
						Content = fileMsg.FileName,
						Time = DateTime.Now,
						TargetTabIndex = 3
					});
				});
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("保存接收文件失败", ex);
			}
		};
		_commandHandler.OnFileChunkReceived += delegate(FileChunkMessage chunk)
		{
			try
			{
				byte[] payloadBytes = chunk.GetPayloadBytes();
				if (payloadBytes != null && payloadBytes.Length != 0)
				{
					string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
					string saveDir = Path.Combine(folderPath, "教师下发文件");
					if (!Directory.Exists(saveDir))
					{
						Directory.CreateDirectory(saveDir);
					}
					string finalPath = Path.Combine(saveDir, chunk.FileName);
					string text = ((chunk.TransferId.Length >= 8) ? chunk.TransferId.Substring(0, 8) : chunk.TransferId);
					string text2 = Path.Combine(saveDir, chunk.FileName + "." + text + ".tmp");
					if (!_transferMeta.ContainsKey(chunk.TransferId))
					{
						_transferMeta[chunk.TransferId] = (chunk.FileName, chunk.FileSize, chunk.TotalChunks);
					}
					FileStream value;
					HashSet<int> hashSet;
					lock (_fileStreamLock)
					{
						if (!_activeFileStreams.TryGetValue(chunk.TransferId, out value))
						{
							value = new FileStream(text2, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, 1048576, useAsync: true);
							if (chunk.FileSize > 0 && value.Length < chunk.FileSize)
							{
								value.SetLength(chunk.FileSize);
							}
							_activeFileStreams[chunk.TransferId] = value;
							hashSet = new HashSet<int>();
							_receivedChunkSets[chunk.TransferId] = hashSet;
						}
						else
						{
							hashSet = _receivedChunkSets[chunk.TransferId];
						}
					}
					long offset = (long)chunk.ChunkIndex * 2097152L;
					lock (value)
					{
						value.Seek(offset, SeekOrigin.Begin);
						value.Write(payloadBytes, 0, payloadBytes.Length);
					}
					bool flag = false;
					int num = 0;
					lock (_fileStreamLock)
					{
						hashSet.Add(chunk.ChunkIndex);
						num = hashSet.Count;
						flag = num >= chunk.TotalChunks;
					}
					int progress = num * 100 / Math.Max(1, chunk.TotalChunks);
					long tickCount = Environment.TickCount64;
					bool flag2 = flag;
					if (!flag2 && (!_progressThrottleMap.TryGetValue(chunk.TransferId, out (long, int) value2) || tickCount - value2.Item1 >= 150 || progress - value2.Item2 >= 2))
					{
						_progressThrottleMap[chunk.TransferId] = (tickCount, progress);
						flag2 = true;
					}
					if (flag2)
					{
						System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
						{
							ReceivedFileItem receivedFileItem = ReceivedFiles.FirstOrDefault((ReceivedFileItem f) => f.FileName == chunk.FileName && !f.IsCompleted);
							if (receivedFileItem == null)
							{
								string sizeText = ((chunk.FileSize < 1048576) ? $"{chunk.FileSize / 1024}KB" : $"{(double)chunk.FileSize / 1024.0 / 1024.0:F1}MB");
								receivedFileItem = new ReceivedFileItem
								{
									FileName = chunk.FileName,
									SizeText = sizeText,
									FolderPath = saveDir,
									SavePath = finalPath
								};
								ReceivedFiles.Add(receivedFileItem);
							}
							receivedFileItem.Progress = progress;
							StatusMessage = $"接收文件: {chunk.FileName} ({progress}%)";
						});
					}
					if (flag)
					{
						bool flag3;
						lock (_transferCompleteLock)
						{
							flag3 = _completedTransferIds.Add(chunk.TransferId);
						}
						if (flag3)
						{
							lock (_fileStreamLock)
							{
								if (_activeFileStreams.Remove(chunk.TransferId, out FileStream value3))
								{
									value3.Flush();
									value3.Dispose();
								}
								_receivedChunkSets.Remove(chunk.TransferId);
								_progressThrottleMap.Remove(chunk.TransferId);
							}
							if (File.Exists(finalPath))
							{
								File.Delete(finalPath);
							}
							File.Move(text2, finalPath);
							System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
							{
								ReceivedFileItem receivedFileItem = ReceivedFiles.FirstOrDefault((ReceivedFileItem f) => f.FileName == chunk.FileName && !f.IsCompleted);
								if (receivedFileItem != null)
								{
									receivedFileItem.Progress = 100;
									receivedFileItem.IsCompleted = true;
								}
								StatusMessage = "已接收文件: " + chunk.FileName;
								ShowToast("\ud83d\udce5 收到文件", $"{chunk.FileName} ({chunk.FileSize / 1024 / 1024}MB)", "\ud83d\udcc1", 3);
							});
							_tcpClient.SendMessageAsync(new FileChunkAckMessage
							{
								ClientId = _config.StudentId,
								TransferId = chunk.TransferId,
								ChunkIndex = -1,
								Success = true
							});
							StartP2PListener();
							_tcpClient.SendMessageAsync(new P2PChunkMapMessage
							{
								ClientId = _config.StudentId,
								TransferId = chunk.TransferId,
								OwnedChunks = Enumerable.Range(0, chunk.TotalChunks).ToList(),
								P2PListenPort = _p2pListenPort
							});
							_tcpClient.SendMessageAsync(new P2PChunkCompleteMessage
							{
								ClientId = _config.StudentId,
								TransferId = chunk.TransferId,
								FileName = chunk.FileName
							});
							SimpleLogger.Info($"[流式分块] 文件落盘完成: {chunk.FileName} ({chunk.FileSize} 字节)，P2P监听端口={_p2pListenPort}");
						}
					}
					else if (num % 10 == 0)
					{
						StartP2PListener();
						List<int> ownedChunks;
						lock (_fileStreamLock)
						{
							ownedChunks = (_receivedChunkSets.TryGetValue(chunk.TransferId, out HashSet<int> value4) ? value4.ToList() : new List<int>());
						}
						_tcpClient.SendMessageAsync(new P2PChunkMapMessage
						{
							ClientId = _config.StudentId,
							TransferId = chunk.TransferId,
							OwnedChunks = ownedChunks,
							P2PListenPort = _p2pListenPort
						});
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("处理文件分块失败: " + chunk.FileName, ex);
			}
		};
		_commandHandler.OnOpenApp += delegate(OpenAppMessage msg)
		{
			string ipAddress = _tcpClient.LocalConnectedAddress ?? NetworkHelper.GetLocalIPAddress();
			try
			{
				ProcessStartInfo processStartInfo = new ProcessStartInfo
				{
					FileName = msg.AppPath,
					Arguments = (msg.Arguments ?? string.Empty),
					UseShellExecute = true
				};
				switch (msg.WindowStyle)
				{
				case 1:
					processStartInfo.WindowStyle = ProcessWindowStyle.Minimized;
					break;
				case 2:
					processStartInfo.WindowStyle = ProcessWindowStyle.Maximized;
					break;
				default:
					processStartInfo.WindowStyle = ProcessWindowStyle.Normal;
					break;
				}
				Process.Start(processStartInfo);
				SimpleLogger.Info($"[审计] 打开程序: {msg.AppPath} (参数: {msg.Arguments}, 窗口模式: {msg.WindowStyle})");
				OpenAppAckMessage message = new OpenAppAckMessage
				{
					ClientId = _config.StudentId,
					StudentId = _config.StudentId,
					StudentName = _config.StudentName,
					MachineName = Environment.MachineName,
					IpAddress = ipAddress,
					AppPath = msg.AppPath,
					Success = true,
					Message = "已成功启动"
				};
				_tcpClient.SendMessageAsync(message);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("打开程序失败: " + msg.AppPath, ex);
				OpenAppAckMessage message2 = new OpenAppAckMessage
				{
					ClientId = _config.StudentId,
					StudentId = _config.StudentId,
					StudentName = _config.StudentName,
					MachineName = Environment.MachineName,
					IpAddress = ipAddress,
					AppPath = msg.AppPath,
					Success = false,
					Message = ex.Message
				};
				_tcpClient.SendMessageAsync(message2);
			}
		};
		_commandHandler.OnCloseApp += delegate(CloseAppMessage msg)
		{
			string ipAddress = _tcpClient.LocalConnectedAddress ?? NetworkHelper.GetLocalIPAddress();
			try
			{
				if (!string.IsNullOrWhiteSpace(msg.ProcessName))
				{
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(msg.ProcessName.Trim());
					if (!string.IsNullOrWhiteSpace(fileNameWithoutExtension))
					{
						Process[] processesByName = Process.GetProcessesByName(fileNameWithoutExtension);
						if (processesByName.Length == 0)
						{
							CloseAppAckMessage message = new CloseAppAckMessage
							{
								ClientId = _config.StudentId,
								StudentId = _config.StudentId,
								StudentName = _config.StudentName,
								MachineName = Environment.MachineName,
								IpAddress = ipAddress,
								ProcessName = msg.ProcessName,
								Success = false,
								TerminatedCount = 0,
								Message = "未发现该程序的运行进程"
							};
							_tcpClient.SendMessageAsync(message);
						}
						else
						{
							int num = 0;
							string text = null;
							Process[] array = processesByName;
							foreach (Process process in array)
							{
								try
								{
									if (msg.ForceKill)
									{
										process.Kill(entireProcessTree: true);
									}
									else if (!process.CloseMainWindow())
									{
										process.Kill();
									}
									num++;
								}
								catch (Exception ex)
								{
									text = ex.Message;
									SimpleLogger.Warn($"结束进程 {process.ProcessName} (PID: {process.Id}) 异常: {ex.Message}");
								}
								finally
								{
									process.Dispose();
								}
							}
							bool flag = num > 0;
							string message2 = (flag ? $"已成功终止 {num} 个进程实例" : ("终止失败: " + (text ?? "权限不足")));
							CloseAppAckMessage message3 = new CloseAppAckMessage
							{
								ClientId = _config.StudentId,
								StudentId = _config.StudentId,
								StudentName = _config.StudentName,
								MachineName = Environment.MachineName,
								IpAddress = ipAddress,
								ProcessName = msg.ProcessName,
								Success = flag,
								TerminatedCount = num,
								Message = message2
							};
							_tcpClient.SendMessageAsync(message3);
							SimpleLogger.Info($"[审计] 关闭程序: {fileNameWithoutExtension}, 找到 {processesByName.Length} 个进程实例, 成功终止 {num} 个");
						}
					}
				}
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("关闭程序失败: " + msg.ProcessName, ex2);
				CloseAppAckMessage message4 = new CloseAppAckMessage
				{
					ClientId = _config.StudentId,
					StudentId = _config.StudentId,
					StudentName = _config.StudentName,
					MachineName = Environment.MachineName,
					IpAddress = ipAddress,
					ProcessName = msg.ProcessName,
					Success = false,
					TerminatedCount = 0,
					Message = ex2.Message
				};
				_tcpClient.SendMessageAsync(message4);
			}
		};
		_commandHandler.OnShutdown += delegate(ShutdownMessage msg)
		{
			int delaySec = Math.Max(0, msg.DelaySeconds);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = $"教师发出关机命令，{delaySec}秒后关机...";
			});
			try
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "shutdown.exe",
					Arguments = $"/s /f /t {delaySec} /c \"教师已发送远程关机指令\"",
					UseShellExecute = false,
					CreateNoWindow = true
				});
				SimpleLogger.Info($"[远程关机] 已发起关机，延迟: {delaySec}s，附加 /f 强制参数");
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("执行关机失败", ex);
			}
			Task.Run(async delegate
			{
				try
				{
					await Task.Delay(TimeSpan.FromSeconds(delaySec + 3));
					SimpleLogger.Warn("[远程关机看门狗] 预定倒计时已过，系统仍处于运行状态，触发保底强制秒关！");
					try
					{
						Process.Start(new ProcessStartInfo
						{
							FileName = "shutdown.exe",
							Arguments = "/a",
							UseShellExecute = false,
							CreateNoWindow = true
						})?.WaitForExit(1000);
					}
					catch
					{
					}
					Process.Start(new ProcessStartInfo
					{
						FileName = "shutdown.exe",
						Arguments = "/s /f /t 0",
						UseShellExecute = false,
						CreateNoWindow = true
					});
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("[远程关机看门狗] 保底秒关触发异常", ex2);
				}
			});
		};
		_commandHandler.OnReboot += delegate(RebootMessage msg)
		{
			int delaySec = Math.Max(0, msg.DelaySeconds);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = $"教师发出重启命令，{delaySec}秒后重启...";
			});
			try
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "shutdown.exe",
					Arguments = $"/r /f /t {delaySec} /c \"教师已发送远程重启指令\"",
					UseShellExecute = false,
					CreateNoWindow = true
				});
				SimpleLogger.Info($"[远程重启] 已发起重启，延迟: {delaySec}s，附加 /f 强制参数");
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("执行重启失败", ex);
			}
			Task.Run(async delegate
			{
				try
				{
					await Task.Delay(TimeSpan.FromSeconds(delaySec + 3));
					SimpleLogger.Warn("[远程重启看门狗] 预定倒计时已过，系统仍处于运行状态，触发保底强制秒重启！");
					try
					{
						Process.Start(new ProcessStartInfo
						{
							FileName = "shutdown.exe",
							Arguments = "/a",
							UseShellExecute = false,
							CreateNoWindow = true
						})?.WaitForExit(1000);
					}
					catch
					{
					}
					Process.Start(new ProcessStartInfo
					{
						FileName = "shutdown.exe",
						Arguments = "/r /f /t 0",
						UseShellExecute = false,
						CreateNoWindow = true
					});
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("[远程重启看门狗] 保底秒重启触发异常", ex2);
				}
			});
		};
		_commandHandler.OnBroadcastStart += delegate(ScreenBroadcastStartMessage msg)
		{
			bool isMulticast = msg.NetworkMode == 1;
			if (isMulticast && !string.IsNullOrWhiteSpace(msg.MulticastAddress))
			{
				_igmpKeepAlive.AddMulticastAddress(msg.MulticastAddress);
			}
			string value = (isMulticast ? ("组播=" + msg.MulticastAddress) : "单播");
			SendDebugLog($"[BroadcastStart] 收到广播开始, 模式={value}:{msg.MulticastPort}, CaptureMode={msg.CaptureMode}", "INFO", "MainViewModel");
			_broadcastStatusFallbackCts?.Cancel();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				SendDebugLog("[BroadcastStart] Dispatcher开始执行", "INFO", "MainViewModel");
				if (_broadcastWindow == null)
				{
					_broadcastWindow = new BroadcastViewWindow();
					_broadcastWindow.OnQualityChangeRequested += OnBroadcastQualityChangeRequested;
					_broadcastWindow.OnKeyframeRequested += OnBroadcastKeyframeRequested;
					_broadcastWindow.OnTcpFallbackRequested += OnBroadcastTcpFallbackRequested;
					_broadcastWindow.OnStatsReported += delegate(string log)
					{
						SendDebugLog(log, "INFO", "ScreenBroadcast");
					};
					_broadcastWindow.OnStudentWindowModeToggled += delegate(bool isWindow)
					{
						_inputControl.SetInputBlocked(!isWindow);
						_isBroadcastWindowMode = isWindow;
						UpdateKeyboardHookState();
					};
					SendDebugLog("[BroadcastStart] BroadcastViewWindow 已创建", "INFO", "MainViewModel");
				}
				_broadcastWindow.SetWindowMode(windowed: false);
				_broadcastWindow.SetDemoInfo(msg.IsStudentDemo, msg.PresenterStudentName, msg.IsControlBroadcast);
				_broadcastWindow.ApplyPermissions(msg.AllowStudentRecord, msg.AllowStudentYield, msg.AllowStudentWindowAdjust);
				_broadcastWindow.ResetYieldQuota();
				_broadcastWindow.ResetTcpFallbackState();
				SendDebugLog($"[BroadcastStart] SetWindowMode(false) 已完成, 初始权限: Record={msg.AllowStudentRecord}, Yield={msg.AllowStudentYield}", "INFO", "MainViewModel");
				BroadcastViewWindow.DismissSystemMenus();
				_broadcastWindow.Activate();
				_broadcastWindow.Show();
				_isBroadcastActive = true;
				_isBroadcastWindowMode = false;
				ResetAppliedWindowModeState();
				bool flag = true;
				UpdateKeyboardHookState();
				_inputControl.EnterFullBlockMode();
				bool isFullscreenCopy = flag;
				_broadcastDriverCts?.Cancel();
				CancellationTokenSource cts = new CancellationTokenSource();
				_broadcastDriverCts = cts;
				Task.Run(delegate
				{
					if (!cts.Token.IsCancellationRequested)
					{
						try
						{
							DriverInstaller.StartDrivers(_kernelDriver);
						}
						catch (Exception ex2)
						{
							SimpleLogger.Warn("[BroadcastStart] DriverInstaller.StartDrivers: " + ex2.Message);
						}
						if (!cts.Token.IsCancellationRequested)
						{
							bool flag2 = isFullscreenCopy && _kernelDriver.SetBlockAllKeys(block: true);
							bool flag3 = _kernelDriver.ProtectProcess(Environment.ProcessId);
							bool flag4 = isFullscreenCopy && _kernelDriver.SetNetFilterMode(2);
							if (isFullscreenCopy)
							{
								_kernelDriver.AddNetAllowedProcess(Environment.ProcessId);
							}
							if (isFullscreenCopy)
							{
								_kbdBlockRenewalTimer?.Dispose();
								_kbdBlockRenewalTimer = new System.Threading.Timer(delegate
								{
									try
									{
										_kernelDriver.SetBlockAllKeys(block: true);
									}
									catch
									{
									}
								}, null, 30000, 30000);
							}
							SendDebugLog($"[BroadcastStart] 驱动状态: 全屏={isFullscreenCopy}, 键盘拦截={flag2}, 进程保护={flag3}, 网络过滤={flag4}", "INFO", "MainViewModel");
							if (isFullscreenCopy && !flag2 && !flag3 && !flag4)
							{
								SimpleLogger.Warn("[BroadcastStart] 所有内核驱动均未生效，广播仅依赖用户态保护");
							}
						}
					}
				});
				_secureDesktopMonitor.IsBlockingActive = true;
				_heartbeatService.IsBroadcasting = true;
				_heartbeatService.BroadcastEndTime = null;
				this.BroadcastModeChanged?.Invoke(obj: true);
				StatusMessage = BuildBroadcastStatusMessage(msg.IsStudentDemo, msg.PresenterStudentName, msg.IsControlBroadcast);
				SendDebugLog("[BroadcastStart] Dispatcher执行完成, 广播窗口已显示", "INFO", "MainViewModel");
			});
			bool nativeStarted = false;
			string bindAddr = null;
			if (msg.MulticastPort > 0)
			{
				try
				{
					bindAddr = ((!string.IsNullOrWhiteSpace(_config.LocalBindAddressForDiscovery)) ? _config.LocalBindAddressForDiscovery : (_tcpClient.LocalConnectedAddress ?? NetworkHelper.GetLocalIPAddress()));
					ScreenBroadcastSDK.SB_NetworkMode netMode = (isMulticast ? ScreenBroadcastSDK.SB_NetworkMode.Multicast : ScreenBroadcastSDK.SB_NetworkMode.Unicast);
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						nativeStarted = _broadcastWindow?.StartNativeReceiver(isMulticast ? msg.MulticastAddress : null, msg.MulticastPort, bindAddr, netMode) ?? false;
					});
				}
				catch (Exception ex)
				{
					SendDebugLog("[BroadcastStart] SDK 接收初始化异常: " + ex.Message, "INFO", "MainViewModel");
				}
			}
			if (nativeStarted)
			{
				if (isMulticast)
				{
					SendDebugLog($"\ud83d\udfe2 [广播模式] 成功启用【UDP 组播流】(组播地址: {msg.MulticastAddress ?? "225.42.42.1"}:{msg.MulticastPort}, 绑定网卡: {bindAddr})", "INFO", "ScreenBroadcast");
				}
				else
				{
					SendDebugLog($"\ud83d\udfe2 [广播模式] 成功启用【UDP 单播流】(监听端口: {msg.MulticastPort}, 绑定网卡: {bindAddr})", "INFO", "ScreenBroadcast");
				}
				Task.Delay(500).ContinueWith(delegate
				{
					OnBroadcastQualityChangeRequested(1.0, 70);
				});
			}
			else
			{
				OnBroadcastQualityChangeRequested(1.0, 70);
				SendDebugLog("\ud83d\udfe1 [广播模式] UDP 启动失败/未配置，回退为【TCP 单播流】", "WARN", "ScreenBroadcast");
			}
		};
		_commandHandler.OnBroadcastStop += delegate
		{
			ExitBroadcastModeSafely("收到教师端屏幕广播停止指令");
		};
		_commandHandler.OnStudentDemoStart += async delegate(StudentDemoStartMessage msg)
		{
			string presenterName = NormalizeStudentName(msg.PresenterStudentName) ?? NormalizeStudentName(_config.StudentName);
			SendDebugLog($"[StudentDemo] 收到学生演示开始指令: {presenterName ?? "(未设置姓名)"}, 组播: {msg.MulticastAddress}:{msg.MulticastPort}", "INFO", "MainViewModel");
			if (await StudentDemoSenderService.Instance.StartDemoAsync(msg.MulticastAddress, msg.MulticastPort, msg.FrameRate, msg.BitrateKbps))
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					string message = (string.IsNullOrEmpty(presenterName) ? "你正在向全班进行屏幕演示" : (presenterName + " 正在向全班进行屏幕演示"));
					new ToastNotificationWindow("学生演示", message, "\ud83d\udda5", isTopRight: true, 5000).ShowManaged();
				});
			}
		};
		_commandHandler.OnStudentDemoStop += delegate(StudentDemoStopMessage msg)
		{
			SendDebugLog("[StudentDemo] 收到学生演示停止指令: " + msg.Reason, "INFO", "MainViewModel");
			StudentDemoSenderService.Instance.StopDemo();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				new ToastNotificationWindow("演示结束", "学生演示已结束", "ℹ", isTopRight: true, 3000).ShowManaged();
			});
		};
		_commandHandler.OnBroadcastFrame += delegate(ScreenBroadcastFrameMessage msg)
		{
			try
			{
				byte[] array = msg.BinaryFrameData ?? Convert.FromBase64String(msg.ImageData);
				if (msg.CodecType == "h264")
				{
					_broadcastWindow?.UpdateH264Frame(array, msg.ScreenWidth, msg.ScreenHeight);
				}
				else
				{
					byte[] imageData;
					if (msg.IsCompressed)
					{
						using MemoryStream stream = new MemoryStream(array);
						using GZipStream gZipStream = new GZipStream(stream, CompressionMode.Decompress);
						using MemoryStream memoryStream = new MemoryStream();
						gZipStream.CopyTo(memoryStream);
						imageData = memoryStream.ToArray();
					}
					else
					{
						imageData = array;
					}
					_broadcastWindow?.UpdateFrame(imageData);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("处理广播帧失败", ex);
				SendDebugLog("[BroadcastFrame] 处理帧失败: " + ex.Message + "\n" + ex.StackTrace, "ERROR", "MainViewModel");
			}
		};
		_commandHandler.OnBroadcastStatusResponse += delegate(BroadcastStatusResponseMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!msg.IsBroadcasting && _isBroadcastActive)
				{
					ExitBroadcastModeSafely("教师端广播状态查询回复未广播");
				}
				else if (msg.IsBroadcasting && !_isBroadcastActive)
				{
					StatusMessage = "教师正在广播屏幕，正在接入...";
					_broadcastStatusFallbackCts?.Cancel();
					CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
					_broadcastStatusFallbackCts = cancellationTokenSource;
					Task.Delay(600, cancellationTokenSource.Token).ContinueWith(delegate(Task t)
					{
						if (!t.IsCanceled)
						{
							System.Windows.Application.Current?.Dispatcher.Invoke(delegate
							{
								if (!_isBroadcastActive)
								{
									SimpleLogger.Warn("[重连自愈] 600ms 内未收到完整广播流参数，触发安全保底打开广播窗口");
									if (_broadcastWindow == null)
									{
										_broadcastWindow = new BroadcastViewWindow();
										_broadcastWindow.OnQualityChangeRequested += OnBroadcastQualityChangeRequested;
										_broadcastWindow.OnKeyframeRequested += OnBroadcastKeyframeRequested;
										_broadcastWindow.OnTcpFallbackRequested += OnBroadcastTcpFallbackRequested;
										_broadcastWindow.OnStatsReported += delegate(string log)
										{
											SendDebugLog(log, "INFO", "ScreenBroadcast");
										};
										_broadcastWindow.OnStudentWindowModeToggled += delegate(bool isWindow)
										{
											_inputControl.SetInputBlocked(!isWindow);
											_isBroadcastWindowMode = isWindow;
											UpdateKeyboardHookState();
										};
									}
									_broadcastWindow.SetWindowMode(windowed: false);
									_broadcastWindow.SetDemoInfo(msg.IsStudentDemo, msg.PresenterStudentName, msg.IsControlBroadcast);
									_broadcastWindow.ResetTcpFallbackState();
									BroadcastViewWindow.DismissSystemMenus();
									_broadcastWindow.Activate();
									_broadcastWindow.Show();
									_isBroadcastActive = true;
									_isBroadcastWindowMode = false;
									ResetAppliedWindowModeState();
									UpdateKeyboardHookState();
									_inputControl.EnterFullBlockMode();
									_inputControl.SetTaskManagerDisabled(disabled: true);
									_secureDesktopMonitor.IsBlockingActive = true;
									_heartbeatService.IsBroadcasting = true;
									_heartbeatService.BroadcastEndTime = null;
									this.BroadcastModeChanged?.Invoke(obj: true);
									StatusMessage = BuildBroadcastStatusMessage(msg.IsStudentDemo, msg.PresenterStudentName, msg.IsControlBroadcast);
									SimpleLogger.Info("[重连自愈] 保底广播窗口已开启，主动向教师端索要关键帧");
									OnBroadcastKeyframeRequested("重连状态应答保底自愈");
								}
							});
						}
					}, TaskScheduler.Default);
				}
			});
		};
		_commandHandler.OnClassStatusResponse += delegate(ClassStatusResponseMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!msg.IsInClass && IsClassInSession)
				{
					ExitClassSession();
					StatusMessage = "教师端已不在上课状态，已退出课堂";
					SimpleLogger.Info("重连后教师端非上课状态，学生退出上课");
				}
				else if (msg.IsInClass && !IsClassInSession)
				{
					_commandHandler.RaiseClassStarted(new StartClassMessage
					{
						CourseName = msg.CourseName,
						ClassName = msg.ClassName,
						TeacherName = msg.TeacherName
					});
					SimpleLogger.Info("重连后发现教师正在上课，学生重新进入课堂");
				}
			});
		};
		_commandHandler.OnHandRaiseAck += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsHandRaised = false;
				UpdateHeartbeatStatus();
				StatusMessage = "教师已处理你的举手";
			});
		};
		_commandHandler.OnBroadcastWindowMode += delegate(BroadcastWindowModeMessage msg)
		{
			SendDebugLog($"[WindowMode] 收到窗口模式切换: IsWindowMode={msg.IsWindowMode}, _isBroadcastActive={_isBroadcastActive}", "INFO", "MainViewModel");
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				SendDebugLog("[WindowMode] Dispatcher开始执行, _broadcastWindow=" + ((_broadcastWindow == null) ? "null" : "存在"), "INFO", "MainViewModel");
				if (!_isBroadcastActive || _broadcastWindow == null)
				{
					SendDebugLog($"[WindowMode] 跳过: _isBroadcastActive={_isBroadcastActive}, _broadcastWindow={((_broadcastWindow == null) ? "null" : "存在")}", "WARN", "MainViewModel");
					return;
				}
				BroadcastWindowLayoutMode broadcastWindowLayoutMode = msg.LayoutMode;
				if (!Enum.IsDefined(broadcastWindowLayoutMode))
				{
					broadcastWindowLayoutMode = BroadcastWindowLayoutMode.CenterLarge;
				}
				if (broadcastWindowLayoutMode == BroadcastWindowLayoutMode.Fullscreen && msg.IsWindowMode)
				{
					broadcastWindowLayoutMode = BroadcastWindowLayoutMode.CenterLarge;
				}
				else if (!msg.IsWindowMode)
				{
					broadcastWindowLayoutMode = BroadcastWindowLayoutMode.Fullscreen;
				}
				bool flag = broadcastWindowLayoutMode != BroadcastWindowLayoutMode.Fullscreen;
				bool flag2 = flag && msg.IsFixedPosition;
				bool flag3 = flag && msg.AllowStudentResize;
				(double, double, double, double) tuple = (flag ? (msg.CustomX, msg.CustomY, msg.CustomWidth, msg.CustomHeight) : (0.0, 0.0, 0.0, 0.0));
				if (_appliedLayoutMode == broadcastWindowLayoutMode && _appliedWindowMode == flag && _appliedFixedPosition == flag2 && _appliedAllowStudentResize == flag3)
				{
					(double, double, double, double)? appliedCustomRect = _appliedCustomRect;
					(double, double, double, double) tuple2 = tuple;
					bool hasValue = appliedCustomRect.HasValue;
					if (hasValue)
					{
						if (hasValue)
						{
							(double, double, double, double) valueOrDefault = appliedCustomRect.GetValueOrDefault();
							if (valueOrDefault.Item1 != tuple2.Item1 || valueOrDefault.Item2 != tuple2.Item2 || valueOrDefault.Item3 != tuple2.Item3 || valueOrDefault.Item4 != tuple2.Item4)
							{
								goto IL_02a2;
							}
						}
						SendDebugLog($"[WindowMode] 布局与锁定状态未变({broadcastWindowLayoutMode}, fixed={flag2}, allowResize={flag3})，跳过重复切换", "INFO", "MainViewModel");
						return;
					}
				}
				goto IL_02a2;
				IL_02a2:
				if (_appliedLayoutMode == broadcastWindowLayoutMode && _appliedWindowMode == flag && flag)
				{
					(double, double, double, double)? appliedCustomRect = _appliedCustomRect;
					(double, double, double, double) tuple2 = tuple;
					bool hasValue = appliedCustomRect.HasValue;
					if (hasValue)
					{
						if (hasValue)
						{
							(double, double, double, double) valueOrDefault = appliedCustomRect.GetValueOrDefault();
							if (valueOrDefault.Item1 != tuple2.Item1 || valueOrDefault.Item2 != tuple2.Item2 || valueOrDefault.Item3 != tuple2.Item3 || valueOrDefault.Item4 != tuple2.Item4)
							{
								goto IL_0442;
							}
						}
						if (_appliedFixedPosition != flag2 || _appliedAllowStudentResize != flag3)
						{
							SendDebugLog($"[WindowMode] 动态切换窗口锁定/调窗状态: fixed={flag2}, allowResize={flag3}", "INFO", "MainViewModel");
							_broadcastWindow.SetPositionFixed(flag2, flag3);
							_appliedFixedPosition = flag2;
							_appliedAllowStudentResize = flag3;
							return;
						}
					}
				}
				goto IL_0442;
				IL_0442:
				SendDebugLog($"[WindowMode] 调用 ApplyWindowLayout({broadcastWindowLayoutMode}, fixed={flag2})...", "INFO", "MainViewModel");
				if (flag)
				{
					_inputControl.SetInputBlocked(block: false);
					_broadcastWindow.ApplyWindowLayout(broadcastWindowLayoutMode, flag2, msg.CustomX, msg.CustomY, msg.CustomWidth, msg.CustomHeight, flag3);
					_broadcastWindow.SetFixedSize(msg.IsFixedSize);
					BroadcastViewWindow.RestoreAllWindows();
				}
				else
				{
					_broadcastWindow.ApplyWindowLayout(BroadcastWindowLayoutMode.Fullscreen);
					_inputControl.SetInputBlocked(block: true);
				}
				_appliedLayoutMode = broadcastWindowLayoutMode;
				_appliedWindowMode = flag;
				_appliedFixedPosition = flag2;
				_appliedAllowStudentResize = flag3;
				_appliedCustomRect = tuple;
				_isBroadcastWindowMode = flag;
				UpdateKeyboardHookState();
				SendDebugLog($"[WindowMode] ApplyWindowLayout({broadcastWindowLayoutMode}) 已完成", "INFO", "MainViewModel");
				_desiredWindowMode = (flag ? 1 : 0);
				ApplyWindowModePolicyAsync();
				StatusMessage = "教师已切换为" + broadcastWindowLayoutMode switch
				{
					BroadcastWindowLayoutMode.LeftLarge => "靠左大分屏", 
					BroadcastWindowLayoutMode.CenterLarge => "居中大窗", 
					BroadcastWindowLayoutMode.CustomRect => "自定义范围", 
					BroadcastWindowLayoutMode.FreeWindow => "窗口模式", 
					_ => "全屏", 
				} + "广播" + (flag2 ? "" : " (可移动)");
				SendDebugLog("[WindowMode] 处理完成, 钩子状态=" + (_keyboardHook.BlockAllKeys ? "拦截" : "放行"), "INFO", "MainViewModel");
			});
			SendDebugLog("[WindowMode] Dispatcher已调度完成", "INFO", "MainViewModel");
		};
		_commandHandler.OnBroadcastPermission += delegate(BroadcastPermissionMessage msg)
		{
			SendDebugLog($"[BroadcastPermission] 收到广播权限更新: AllowRecord={msg.AllowStudentRecord}, AllowYield={msg.AllowStudentYield}, AllowWindowAdjust={msg.AllowStudentWindowAdjust}", "INFO", "MainViewModel");
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				_broadcastWindow?.ApplyPermissions(msg.AllowStudentRecord, msg.AllowStudentYield, msg.AllowStudentWindowAdjust);
			});
		};
		_commandHandler.OnBroadcastPause += delegate(BroadcastPauseMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (_isBroadcastActive && _broadcastWindow != null)
				{
					if (msg.IsPaused)
					{
						_broadcastWindow.ShowPauseOverlay();
					}
					else
					{
						_broadcastWindow.HidePauseOverlay();
					}
					StatusMessage = (msg.IsPaused ? "教师广播已暂停" : "教师广播已恢复");
				}
			});
		};
		_commandHandler.OnBroadcastDisplayMode += delegate(BroadcastDisplayModeMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (_isBroadcastActive && _broadcastWindow != null)
				{
					_broadcastWindow.SetDisplayMode(msg.DisplayMode);
				}
			});
		};
		_commandHandler.OnBroadcastFixedSize += delegate(BroadcastFixedSizeMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (_isBroadcastActive && _broadcastWindow != null)
				{
					_broadcastWindow.SetFixedSize(msg.IsFixedSize);
				}
			});
		};
		_commandHandler.OnForbiddenWordsUpdate += delegate(ForbiddenWordsUpdateMessage msg)
		{
			_forbiddenWordService.UpdateConfig(msg.ForbiddenWords, msg.LenientMode, msg.ForceTerminateWords);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = $"已更新违禁词列表: {msg.ForbiddenWords.Count} 个词";
			});
		};
		_forbiddenWordService.OnViolation += async delegate(ForbiddenWordViolationMessage violation)
		{
			try
			{
				await _tcpClient.SendMessageAsync(violation);
				SimpleLogger.Info($"[审计] 违禁词触发: {violation.ViolatingWindowTitle} → {violation.MatchedWord} ({violation.ActionTaken})");
				SendDebugLog($"[违禁词] 窗口「{violation.ViolatingWindowTitle}」命中「{violation.MatchedWord}」-> 动作: {violation.ActionTaken}", "WARN", "ForbiddenWord");
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("发送违禁词报告失败", ex);
			}
		};
		_commandHandler.OnPerformanceRequest += async delegate
		{
			try
			{
				PerformanceReportMessage message = _performanceMonitor.CollectPerformance(_config.StudentName, _config.StudentId);
				await _tcpClient.SendMessageAsync(message);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("发送性能报告失败", ex);
			}
		};
		_commandHandler.OnPrivateChatMessage += delegate(PrivateChatMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				ChatMessages.Add(new ChatDisplayItem
				{
					SenderName = msg.SenderName,
					Content = msg.Content,
					ImageData = msg.ImageData,
					IsTeacher = true,
					IsMe = false,
					IsPrivate = true
				});
				StatusMessage = "收到 " + msg.SenderName + " 的私聊消息";
				Func<bool>? isChatTabActive = IsChatTabActive;
				if (isChatTabActive == null || !isChatTabActive())
				{
					ShowToast("\ud83d\udd12 " + msg.SenderName + " 的私聊", string.IsNullOrEmpty(msg.ImageData) ? msg.Content : "[图片]", "\ud83d\udd12", 2);
					AddNotification(new StudentNotification
					{
						Title = "\ud83d\udd12 " + msg.SenderName + " 的私聊",
						Content = (string.IsNullOrEmpty(msg.ImageData) ? msg.Content : "[图片]"),
						Time = DateTime.Now,
						TargetTabIndex = 2
					});
				}
				this.NewIncomingMessage?.Invoke();
			});
		};
		_commandHandler.OnGroupAssign += delegate(GroupAssignMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				CurrentGroupName = msg.GroupName;
				if (msg.AvailableGroups.Count > 0)
				{
					AvailableGroups.Clear();
					foreach (string availableGroup in msg.AvailableGroups)
					{
						AvailableGroups.Add(availableGroup);
					}
				}
				if (string.IsNullOrEmpty(msg.GroupName))
				{
					StatusMessage = "已退出分组";
				}
				else
				{
					StatusMessage = "已加入分组: " + msg.GroupName;
					ShowToast("✅ 加入分组成功", "已成功加入分组: " + msg.GroupName, "✅", 0);
				}
			});
		};
		_commandHandler.OnGroupCreated += delegate(GroupCreateMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!AvailableGroups.Contains(msg.GroupName))
				{
					AvailableGroups.Add(msg.GroupName);
				}
			});
		};
		_commandHandler.OnStudentIdReportRequest += delegate
		{
			Task.Run(() => ReportStudentId(force: true));
		};
		_commandHandler.OnNameAssignment += delegate(NameAssignmentMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				string value = ReadRegistryStudentId();
				if (!string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(msg.StudentNumber) && !msg.StudentNumber.Equals(value, StringComparison.OrdinalIgnoreCase))
				{
					SimpleLogger.Warn($"收到教师端下发姓名 {msg.AssignedName}（学号 {msg.StudentNumber}），但本机注册表学号为 {value}，忽略下发");
				}
				else
				{
					if (!string.IsNullOrEmpty(msg.AssignedName) && msg.AssignedName != "未设置")
					{
						StudentName = msg.AssignedName;
						_config.StudentName = msg.AssignedName;
						_config.Save();
						StatusMessage = "教师已分配姓名: " + msg.AssignedName;
						SimpleLogger.Info($"收到姓名下发: {msg.AssignedName}, 学号: {msg.StudentNumber}, 班级: {msg.ClassName}");
					}
					if (!string.IsNullOrEmpty(msg.StudentNumber) && !msg.StudentNumber.StartsWith("student-"))
					{
						StudentId = msg.StudentNumber;
					}
				}
			});
		};
		_commandHandler.OnRemoteControlInput += delegate(RemoteControlInputMessage msg)
		{
			RemoteInputSimulator.HandleInput(msg);
		};
		_commandHandler.OnRemoteControlStart += delegate
		{
			SimpleLogger.Info("远程控制已启动");
			_heartbeatService.IsRemoteControlling = true;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "教师正在远程控制...";
			});
		};
		_commandHandler.OnRemoteControlStop += delegate
		{
			SimpleLogger.Info("远程控制已停止");
			_heartbeatService.IsRemoteControlling = false;
			_heartbeatService.ClearInjectedCounters();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "远程控制已结束";
			});
		};
		_commandHandler.OnQuizCheckControl += delegate(QuizCheckControlMessage ctrlMsg)
		{
			HtmlQuizWindow.HandleCheckControl(ctrlMsg);
		};
		_commandHandler.OnScoreUpdate += delegate(ScoreUpdateMessage scoreMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				_ = ClassroomScore;
				ClassroomScore = scoreMsg.CurrentScore;
				if (scoreMsg.Delta < 0 && (scoreMsg.Reason ?? string.Empty).Contains("鼠标点击"))
				{
					_heartbeatService?.ActivityMonitor?.ResetMouseClicks();
				}
				if (scoreMsg.History != null && scoreMsg.History.Count > 0)
				{
					_scoreNoticeHistory.Clear();
					ScoreHistoryItems.Clear();
					foreach (ScoreHistoryEntry item9 in scoreMsg.History.OrderBy((ScoreHistoryEntry x) => x.Time))
					{
						if (item9.Delta != 0)
						{
							string value = ((item9.Delta > 0) ? "+" : "");
							string value2 = item9.Time.ToString("HH:mm:ss");
							string text = item9.Reason ?? string.Empty;
							if (item9.Delta < 0 && text.Contains("违禁词"))
							{
								text = "课堂违纪";
							}
							string item = $"{value2}  课堂表现{value}{item9.Delta} {text} 剩余分数：{item9.ScoreAfter}";
							_scoreNoticeHistory.Add(item);
							ScoreHistoryItems.Insert(0, item);
						}
					}
					if (scoreMsg.Delta == 0)
					{
						return;
					}
				}
				if (scoreMsg.Delta != 0)
				{
					string value3 = ((scoreMsg.Delta > 0) ? "+" : "");
					string value4 = ((scoreMsg.Delta > 0) ? "⬆" : "⬇");
					string value5 = DateTime.Now.ToString("HH:mm:ss");
					string text2 = scoreMsg.Reason;
					if (scoreMsg.Delta < 0 && text2.Contains("违禁词"))
					{
						text2 = "课堂违纪";
					}
					string item2 = $"{value5}  课堂表现{value3}{scoreMsg.Delta} {text2} 剩余分数：{scoreMsg.CurrentScore}";
					if (scoreMsg.History == null || scoreMsg.History.Count == 0)
					{
						_scoreNoticeHistory.Add(item2);
						ScoreHistoryItems.Insert(0, item2);
					}
					ToastNotificationWindow.CloseAllTopToasts();
					string text3 = scoreMsg.Reason;
					if (scoreMsg.Delta < 0 && text3.Contains("违禁词"))
					{
						text3 = "课堂违纪";
					}
					ShowNoticeToast($"{value4} 课堂表现分 {value3}{scoreMsg.Delta}", $"{text3}\n当前积分: {scoreMsg.CurrentScore}", (scoreMsg.Delta > 0) ? "\ud83c\udfc6" : "⚠", 0, 8);
				}
			});
		};
		_commandHandler.OnStudentHistoryScoreResponse += delegate(StudentHistoryScoreResponseMessage historyMsg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (ActiveScoreHistoryWindow != null && ActiveScoreHistoryWindow.IsLoaded)
				{
					ActiveScoreHistoryWindow.UpdateData(historyMsg);
				}
			});
		};
		_commandHandler.OnNetworkControlConfig += delegate(NetworkControlConfigMessage msg)
		{
			try
			{
				_networkControlService.ApplyConfig(msg.Enabled, msg.IsWhitelistMode, msg.AppNames);
				SimpleLogger.Info($"[网络管控] 已应用配置: Enabled={msg.Enabled}, WhitelistMode={msg.IsWhitelistMode}, Apps=[{string.Join(",", msg.AppNames)}]");
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = (msg.Enabled ? "网络管控已启用" : "网络管控已关闭"));
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[网络管控] 应用配置失败", ex);
			}
		};
		_commandHandler.OnSetDns += delegate(SetDnsMessage msg)
		{
			try
			{
				if (msg.RestoreAuto)
				{
					_networkManage.RestoreDns();
				}
				else
				{
					_networkManage.SetDns(msg.PrimaryDns, msg.SecondaryDns);
				}
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = (msg.RestoreAuto ? "DNS 已恢复自动获取" : ("DNS 已设置: " + msg.PrimaryDns)));
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[DNS 设置] 失败", ex);
			}
		};
		_commandHandler.OnNetworkGatewayControl += delegate(NetworkGatewayControlMessage msg)
		{
			try
			{
				if (msg.Disabled)
				{
					if (_networkManage.DisableGateway())
					{
						List<GatewayBackupRecord> backupRecords = _networkManage.GetBackupRecords();
						NetworkGatewayControlMessage message = new NetworkGatewayControlMessage
						{
							Disabled = true,
							BackupRecords = backupRecords,
							ClientId = _config.StudentId
						};
						_tcpClient.SendMessageAsync(message);
						SimpleLogger.Info("[断网管控] 网关已禁用，备份数据已上报");
					}
					else
					{
						SimpleLogger.Warn("[断网管控] 网关禁用失败（可能未以管理员权限运行），未上报断网状态");
					}
				}
				else
				{
					_networkManage.RestoreGateway(msg.BackupRecords);
				}
				_heartbeatService.IsGatewayDisabled = _networkManage.IsGatewayDisabled;
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = (_networkManage.IsGatewayDisabled ? "网络已断开" : "网络已恢复"));
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[断网管控] 失败", ex);
			}
		};
		_commandHandler.OnNetworkAdapterPolicy += delegate(NetworkAdapterPolicyMessage msg)
		{
			try
			{
				_networkEnforcement.ApplyPolicy(msg.DisableWifi, msg.KeepEthernetEnabled);
				_config.DisableWifi = msg.DisableWifi;
				_config.KeepEthernetEnabled = msg.KeepEthernetEnabled;
				_config.HasSyncedAdapterPolicy = true;
				_config.Save();
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[网卡策略] 应用失败", ex);
			}
		};
		_commandHandler.OnDiagnosticRequest += delegate
		{
			Task.Run(async delegate
			{
				try
				{
					(bool kbd, bool procObActive, bool net, bool kbdBlockAll, int procProtectedCount, int procBlockedCount, int netMode) driverDiagnostics = _kernelDriver.GetDriverDiagnostics();
					bool item = driverDiagnostics.kbd;
					bool item2 = driverDiagnostics.procObActive;
					bool item3 = driverDiagnostics.net;
					bool item4 = driverDiagnostics.kbdBlockAll;
					int item5 = driverDiagnostics.procProtectedCount;
					int item6 = driverDiagnostics.procBlockedCount;
					int item7 = driverDiagnostics.netMode;
					DiagnosticResponseMessage message = new DiagnosticResponseMessage
					{
						DisconnectShutdownEnabled = (_disconnectShutdownMinutes > 0),
						DisconnectShutdownCountdownSeconds = _disconnectShutdownMinutes * 60,
						DisconnectShutdownTier = _disconnectShutdownTier,
						IsKbdDriverInstalled = DriverInstaller.IsDriverRegistered("ScKbdFilter"),
						IsKbdDriverRunning = item,
						IsKeyboardBlocked = (_keyboardHook.BlockAllKeys && _keyboardHook.IsEnabled),
						IsProcDriverInstalled = DriverInstaller.IsDriverRegistered("ScProcProtect"),
						IsProcDriverRunning = (item2 || _kernelDriver.IsProcDriverAvailable),
						IsProcessProtected = item2,
						IsNetDriverInstalled = DriverInstaller.IsDriverRegistered("ScNetFilter"),
						IsNetDriverRunning = item3,
						NetFilterMode = item7,
						KernelBlockAllKeys = item4,
						ObCallbacksActive = item2,
						BlockedTerminateCount = item6,
						ProtectedPidCount = item5,
						IsInputBlocked = _inputControl.IsInputBlocked,
						IsTaskMgrDisabled = _inputControl.IsTaskMgrDisabled,
						IsAccessibilityDisabled = _inputControl.IsAccessibilityDisabled,
						IsKeyboardHookEnabled = _keyboardHook.IsEnabled,
						IsBroadcastActive = _isBroadcastActive,
						IsBroadcastWindowMode = _isBroadcastWindowMode
					};
					await _tcpClient.SendMessageAsync(message);
					SimpleLogger.Info("[Diagnostic] 已发送诊断响应");
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[Diagnostic] 发送诊断响应失败", ex);
				}
			});
		};
		_commandHandler.OnLeaveControl += delegate(LeaveControlMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsLeaveRequestAllowed = msg.IsAllowed;
			});
		};
		_commandHandler.OnLeaveResponse += delegate(LeaveResponseMessage msg)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (msg.RequestId != null && msg.RequestId.StartsWith("assigned-"))
				{
					_currentLeaveRequestId = msg.RequestId;
				}
				IsLeavePending = false;
				if (!(msg.RequestId != _currentLeaveRequestId))
				{
					if (msg.Approved)
					{
						IsOnLeave = true;
						LeaveRemainingSeconds = msg.ApprovedMinutes * 60;
						LeaveResultText = $"✅ 已批准请假 {msg.ApprovedMinutes} 分钟";
						StatusMessage = $"请假已批准，{msg.ApprovedMinutes} 分钟后自动恢复";
						_heartbeatService.IsBroadcasting = true;
						_leaveTimer?.Dispose();
						_leaveTimer = new System.Threading.Timer(delegate
						{
							System.Windows.Application.Current?.Dispatcher.Invoke(delegate
							{
								LeaveRemainingSeconds--;
								if (LeaveRemainingSeconds <= 0)
								{
									EndLeave();
								}
							});
						}, null, 1000, 1000);
					}
					else
					{
						LeaveResultText = (string.IsNullOrEmpty(msg.RejectReason) ? "❌ 请假被拒绝" : ("❌ 请假被拒绝: " + msg.RejectReason));
						StatusMessage = "请假申请被拒绝";
					}
				}
			});
		};
		_commandHandler.OnP2PChunkRequest += delegate(P2PChunkRequestMessage msg)
		{
			Task.Run(() => FetchChunkFromPeerAsync(msg));
		};
	}

	private void EndLeave()
	{
		_leaveTimer?.Dispose();
		_leaveTimer = null;
		IsOnLeave = false;
		IsLeavePending = false;
		LeaveRemainingSeconds = 0;
		LeaveResultText = "请假已结束";
		_currentLeaveRequestId = string.Empty;
		if (!_isBroadcastActive)
		{
			_heartbeatService.IsBroadcasting = false;
		}
		StatusMessage = "请假结束，已恢复正常状态";
	}

	private void StartP2PListener()
	{
		if (_p2pListener != null)
		{
			return;
		}
		try
		{
			_p2pListener = new TcpListener(IPAddress.Any, 0);
			_p2pListener.Start();
			_p2pListenPort = ((IPEndPoint)_p2pListener.LocalEndpoint).Port;
			SimpleLogger.Info($"P2P监听器已启动，端口: {_p2pListenPort}");
			Task.Run(async delegate
			{
				while (_p2pListener != null)
				{
					try
					{
						HandleP2PPeerConnectionAsync(await _p2pListener.AcceptTcpClientAsync());
					}
					catch (SocketException)
					{
						break;
					}
					catch (ObjectDisposedException)
					{
						break;
					}
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("启动P2P监听器失败", ex);
		}
	}

	private async Task HandleP2PPeerConnectionAsync(TcpClient client)
	{
		client.NoDelay = true;
		string remoteEp = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
		SimpleLogger.Debug("P2P[发送方]: 收到来自 " + remoteEp + " 的连接");
		int chunksServed = 0;
		try
		{
			using (client)
			{
				using NetworkStream stream = client.GetStream();
				byte[] lenBuf = new byte[4];
				bool firstReadOk = true;
				try
				{
					await stream.ReadExactlyAsync(lenBuf);
				}
				catch (EndOfStreamException)
				{
					firstReadOk = false;
				}
				catch (IOException)
				{
					firstReadOk = false;
				}
				if (firstReadOk)
				{
					int num = BitConverter.ToInt32(lenBuf, 0);
					if (num > 0 && num <= 10485760)
					{
						byte[] msgBuf = new byte[num];
						await stream.ReadExactlyAsync(msgBuf);
						string text = Encoding.UTF8.GetString(msgBuf);
						bool flag;
						using (JsonDocument jsonDocument = JsonDocument.Parse(text))
						{
							flag = jsonDocument.RootElement.TryGetProperty("RequestedChunks", out var _);
						}
						if (flag)
						{
							P2PChunkRequestMessage p2PChunkRequestMessage = JsonSerializer.Deserialize<P2PChunkRequestMessage>(text);
							if (p2PChunkRequestMessage?.RequestedChunks != null)
							{
								string transferId = p2PChunkRequestMessage.TransferId;
								_transferMeta.TryGetValue(transferId, out var meta);
								int num2 = 2097160;
								byte[] sendBuf = new byte[num2];
								FileStream diskFs = null;
								if (meta.FileName != null)
								{
									string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "教师下发文件");
									string text2 = Path.Combine(path, meta.FileName);
									string text3 = Path.Combine(path, string.Concat(str2: (transferId.Length >= 8) ? transferId.Substring(0, 8) : transferId, str0: meta.FileName, str1: ".", str3: ".tmp"));
									string text4 = (File.Exists(text2) ? text2 : (File.Exists(text3) ? text3 : null));
									if (text4 != null)
									{
										diskFs = new FileStream(text4, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1048576, useAsync: true);
									}
								}
								try
								{
									foreach (int chunkIndex in p2PChunkRequestMessage.RequestedChunks)
									{
										int dataLen = 0;
										if (_fileChunkBuffers.TryGetValue(transferId, out Dictionary<int, byte[]> value2) && value2.TryGetValue(chunkIndex, out var value3) && value3 != null)
										{
											dataLen = value3.Length;
											value3.CopyTo(sendBuf.AsSpan(8, dataLen));
										}
										else if (diskFs != null && meta.FileSize > 0)
										{
											long num3 = (long)chunkIndex * 2097152L;
											int size = (int)Math.Min(2097152L, meta.FileSize - num3);
											if (size > 0 && num3 < meta.FileSize)
											{
												diskFs.Seek(num3, SeekOrigin.Begin);
												int totalRead;
												int num4;
												for (totalRead = 0; totalRead < size; totalRead += num4)
												{
													num4 = await diskFs.ReadAsync(sendBuf.AsMemory(8 + totalRead, size - totalRead));
													if (num4 == 0)
													{
														break;
													}
												}
												if (totalRead == size)
												{
													dataLen = size;
												}
											}
										}
										BitConverter.TryWriteBytes(sendBuf.AsSpan(0, 4), chunkIndex);
										BitConverter.TryWriteBytes(sendBuf.AsSpan(4, 4), dataLen);
										await stream.WriteAsync(sendBuf.AsMemory(0, 8 + dataLen));
										if (dataLen > 0)
										{
											chunksServed++;
											if (meta.TotalChunks > 0)
											{
												int num5 = Math.Max(1, meta.TotalChunks / 10);
												if (chunksServed % num5 == 0)
												{
													SimpleLogger.Info($"P2P[发送方]: 向 {remoteEp} 已提供 {chunksServed * 100 / meta.TotalChunks}% ({chunksServed}/{meta.TotalChunks})");
												}
											}
										}
										else
										{
											SimpleLogger.Warn($"P2P[发送方]: 无法提供分块 {chunkIndex}，transferId={transferId.Substring(0, 8)}（内存已清空且磁盘读取失败）");
										}
									}
								}
								finally
								{
									diskFs?.Dispose();
								}
							}
						}
						else
						{
							string text5 = text;
							while (text5 != null)
							{
								P2PChunkDataMessage p2PChunkDataMessage = JsonSerializer.Deserialize<P2PChunkDataMessage>(text5);
								if (p2PChunkDataMessage == null)
								{
									break;
								}
								string transferId = p2PChunkDataMessage.TransferId;
								int chunkIndex = p2PChunkDataMessage.ChunkIndex;
								byte[] sendBuf = null;
								if (_fileChunkBuffers.TryGetValue(transferId, out Dictionary<int, byte[]> value4))
								{
									value4.TryGetValue(chunkIndex, out sendBuf);
								}
								if (sendBuf == null && _transferMeta.TryGetValue(transferId, out (string, long, int) value5))
								{
									string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "教师下发文件");
									string text6 = Path.Combine(path2, value5.Item1);
									string text7 = Path.Combine(path2, string.Concat(str2: (transferId.Length >= 8) ? transferId.Substring(0, 8) : transferId, str0: value5.Item1, str1: ".", str3: ".tmp"));
									string text8 = (File.Exists(text6) ? text6 : (File.Exists(text7) ? text7 : null));
									if (text8 != null)
									{
										long num6 = (long)chunkIndex * 2097152L;
										int dataLen = (int)Math.Min(2097152L, value5.Item2 - num6);
										if (dataLen > 0)
										{
											sendBuf = new byte[dataLen];
											using FileStream diskFs2 = new FileStream(text8, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
											diskFs2.Seek(num6, SeekOrigin.Begin);
											int size;
											int num7;
											for (size = 0; size < dataLen; size += num7)
											{
												num7 = await diskFs2.ReadAsync(sendBuf.AsMemory(size, dataLen - size));
												if (num7 == 0)
												{
													break;
												}
											}
											if (size < dataLen)
											{
												sendBuf = null;
											}
										}
									}
								}
								string s = JsonSerializer.Serialize(new P2PChunkDataMessage
								{
									TransferId = transferId,
									ChunkIndex = chunkIndex,
									ChunkData = ((sendBuf != null) ? Convert.ToBase64String(sendBuf) : string.Empty)
								});
								byte[] respBytes = Encoding.UTF8.GetBytes(s);
								await stream.WriteAsync(BitConverter.GetBytes(respBytes.Length));
								await stream.WriteAsync(respBytes);
								if (sendBuf != null)
								{
									chunksServed++;
									if (_transferMeta.TryGetValue(transferId, out (string, long, int) value6) && value6.Item3 > 0)
									{
										int num8 = Math.Max(1, value6.Item3 / 10);
										if (chunksServed % num8 == 0)
										{
											SimpleLogger.Info($"P2P[发送方]: 向 {remoteEp} 已提供 {chunksServed * 100 / value6.Item3}% ({chunksServed}/{value6.Item3})");
										}
									}
								}
								else
								{
									SimpleLogger.Warn($"P2P[发送方]: 无法提供分块 {chunkIndex}，transferId={transferId.Substring(0, 8)}（内存已清空且磁盘读取失败）");
								}
								byte[] nextLenBuf = new byte[4];
								try
								{
									await stream.ReadExactlyAsync(nextLenBuf);
								}
								catch (EndOfStreamException)
								{
									break;
								}
								catch (IOException)
								{
									break;
								}
								int num9 = BitConverter.ToInt32(nextLenBuf, 0);
								if (num9 > 0 && num9 <= 10485760)
								{
									byte[] nextBuf = new byte[num9];
									await stream.ReadExactlyAsync(nextBuf);
									text5 = Encoding.UTF8.GetString(nextBuf);
									continue;
								}
								break;
							}
						}
					}
				}
			}
		}
		catch (Exception ex5)
		{
			SimpleLogger.Warn("P2P对等连接处理失败: " + ex5.Message);
		}
		if (chunksServed > 0)
		{
			SimpleLogger.Info($"P2P[发送方]: 向 {remoteEp} 提供了 {chunksServed} 块 (~{(long)chunksServed * 2097152L / 1024 / 1024}MB)");
		}
	}

	private async Task FetchChunkFromPeerAsync(P2PChunkRequestMessage request)
	{
		StartP2PListener();
		SimpleLogger.Info($"[P2P接力] 开始拉取: 本机P2P端口={_p2pListenPort} → 源节点={request.SourcePeer.IpAddress}:{request.SourcePeer.Port} 源ClientId={request.SourcePeer.ClientId} 文件={request.FileName} 分块数={request.RequestedChunks.Count} TransferId={request.TransferId}");
		int chunksFetched = 0;
		try
		{
			using CancellationTokenSource connectCts = new CancellationTokenSource(5000);
			using TcpClient peerClient = new TcpClient();
			peerClient.NoDelay = true;
			await peerClient.ConnectAsync(request.SourcePeer.IpAddress, request.SourcePeer.Port, connectCts.Token);
			using NetworkStream stream = peerClient.GetStream();
			string s = JsonSerializer.Serialize(request);
			byte[] pushReqBytes = Encoding.UTF8.GetBytes(s);
			await stream.WriteAsync(BitConverter.GetBytes(pushReqBytes.Length));
			await stream.WriteAsync(pushReqBytes);
			byte[] headerBuf = new byte[8];
			foreach (int expectedChunkIndex in request.RequestedChunks)
			{
				bool flag;
				lock (_transferCompleteLock)
				{
					flag = _completedTransferIds.Contains(request.TransferId);
				}
				if (flag)
				{
					SimpleLogger.Info("[P2P接力] 文件已由其他路径完成，停止P2P拉取: " + request.FileName);
					break;
				}
				try
				{
					using CancellationTokenSource rtCts = new CancellationTokenSource(30000);
					await stream.ReadExactlyAsync(headerBuf, rtCts.Token);
					int receivedIndex = BitConverter.ToInt32(headerBuf, 0);
					int num = BitConverter.ToInt32(headerBuf, 4);
					if (num <= 0 || num > 10485760)
					{
						continue;
					}
					byte[] chunkBytes = new byte[num];
					await stream.ReadExactlyAsync(chunkBytes, rtCts.Token);
					string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "教师下发文件");
					if (!Directory.Exists(text))
					{
						Directory.CreateDirectory(text);
					}
					Path.Combine(text, request.FileName);
					string text2 = ((request.TransferId.Length >= 8) ? request.TransferId.Substring(0, 8) : request.TransferId);
					string path = Path.Combine(text, request.FileName + "." + text2 + ".tmp");
					if (!_transferMeta.ContainsKey(request.TransferId))
					{
						_transferMeta[request.TransferId] = (request.FileName, request.FileSize, request.TotalChunks);
					}
					FileStream value;
					HashSet<int> hashSet;
					lock (_fileStreamLock)
					{
						if (!_activeFileStreams.TryGetValue(request.TransferId, out value))
						{
							value = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, 1048576, useAsync: true);
							if (request.FileSize > 0 && value.Length < request.FileSize)
							{
								value.SetLength(request.FileSize);
							}
							_activeFileStreams[request.TransferId] = value;
							hashSet = new HashSet<int>();
							_receivedChunkSets[request.TransferId] = hashSet;
						}
						else
						{
							hashSet = _receivedChunkSets[request.TransferId];
						}
					}
					long offset = (long)receivedIndex * 2097152L;
					lock (value)
					{
						value.Seek(offset, SeekOrigin.Begin);
						value.Write(chunkBytes, 0, chunkBytes.Length);
					}
					lock (_fileStreamLock)
					{
						hashSet.Add(receivedIndex);
					}
					chunksFetched++;
					if (request.TotalChunks > 0 && chunksFetched % Math.Max(1, request.TotalChunks / 10) == 0)
					{
						SimpleLogger.Info($"P2P[接收方]: 从 {request.SourcePeer.IpAddress} 接收进度 {chunksFetched * 100 / request.TotalChunks}% ({chunksFetched}/{request.TotalChunks})");
					}
					if (chunksFetched % 20 == 0)
					{
						int totalOwned;
						lock (_fileStreamLock)
						{
							totalOwned = (_receivedChunkSets.TryGetValue(request.TransferId, out HashSet<int> value2) ? value2.Count : chunksFetched);
						}
						_tcpClient.SendMessageAsync(new P2PTransferReportMessage
						{
							ClientId = _config.StudentId,
							TransferId = request.TransferId,
							FileName = request.FileName,
							SourceClientId = request.SourcePeer.ClientId,
							ChunksFetched = chunksFetched,
							TotalOwned = totalOwned,
							TotalChunks = request.TotalChunks
						});
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn($"P2P: 分块 {expectedChunkIndex} 读写失败，连接已中断: {ex.Message}");
					break;
				}
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn($"P2P: 连接 {request.SourcePeer.IpAddress}:{request.SourcePeer.Port} 失败：{ex2.Message}，通知教师直接补发");
			_tcpClient.SendMessageAsync(new P2PTransferReportMessage
			{
				ClientId = _config.StudentId,
				TransferId = request.TransferId,
				FileName = request.FileName,
				SourceClientId = request.SourcePeer.ClientId,
				ChunksFetched = 0,
				TotalOwned = 0,
				TotalChunks = request.TotalChunks
			});
			return;
		}
		List<int> list;
		int count;
		lock (_fileStreamLock)
		{
			list = (_receivedChunkSets.TryGetValue(request.TransferId, out HashSet<int> value3) ? value3.ToList() : new List<int>());
			count = list.Count;
		}
		if (count <= 0)
		{
			return;
		}
		_tcpClient.SendMessageAsync(new P2PChunkMapMessage
		{
			ClientId = _config.StudentId,
			TransferId = request.TransferId,
			OwnedChunks = list,
			P2PListenPort = _p2pListenPort
		});
		if (chunksFetched > 0)
		{
			_tcpClient.SendMessageAsync(new P2PTransferReportMessage
			{
				ClientId = _config.StudentId,
				TransferId = request.TransferId,
				FileName = request.FileName,
				SourceClientId = request.SourcePeer.ClientId,
				ChunksFetched = chunksFetched,
				TotalOwned = count,
				TotalChunks = request.TotalChunks
			});
		}
		if (count < request.TotalChunks)
		{
			return;
		}
		bool flag2;
		lock (_transferCompleteLock)
		{
			flag2 = _completedTransferIds.Add(request.TransferId);
		}
		if (!flag2)
		{
			SimpleLogger.Info("[DupGuard] FetchChunkFromPeer路径跳过重复组装: " + request.FileName);
			return;
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
		string saveDir = Path.Combine(folderPath, "教师下发文件");
		string finalPath = Path.Combine(saveDir, request.FileName);
		string text3 = ((request.TransferId.Length >= 8) ? request.TransferId.Substring(0, 8) : request.TransferId);
		string sourceFileName = Path.Combine(saveDir, request.FileName + "." + text3 + ".tmp");
		lock (_fileStreamLock)
		{
			if (_activeFileStreams.Remove(request.TransferId, out FileStream value4))
			{
				value4.Flush();
				value4.Dispose();
			}
			_receivedChunkSets.Remove(request.TransferId);
			_progressThrottleMap.Remove(request.TransferId);
		}
		if (File.Exists(finalPath))
		{
			File.Delete(finalPath);
		}
		File.Move(sourceFileName, finalPath);
		_tcpClient.SendMessageAsync(new P2PChunkCompleteMessage
		{
			ClientId = _config.StudentId,
			TransferId = request.TransferId,
			FileName = request.FileName
		});
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (!ReceivedFiles.Any((ReceivedFileItem f) => f.FileName == request.FileName))
			{
				ReceivedFiles.Add(new ReceivedFileItem
				{
					FileName = request.FileName,
					SizeText = $"{request.FileSize / 1024}KB",
					SavePath = finalPath,
					FolderPath = saveDir,
					Progress = 100,
					IsCompleted = true
				});
			}
			StatusMessage = "已接收文件(P2P): " + request.FileName;
			ShowToast("\ud83d\udce5 收到文件", request.FileName, "\ud83d\udcc1", 3);
		});
		SimpleLogger.Info("P2P文件组装完成: " + request.FileName);
	}

	private void SetHealthCheckTask(bool enable)
	{
		try
		{
			string ipcCmd = (enable ? "ENABLE_HEALTH_CHECK" : "DISABLE_HEALTH_CHECK");
			Task.Run(delegate
			{
				GuardianNotifier.SendIpcCommandSafe(ipcCmd);
			});
			string healthCheckParam = (enable ? "/ENABLE" : "/DISABLE");
			Task.Run(delegate
			{
				try
				{
					using Process process = new Process
					{
						StartInfo = new ProcessStartInfo("schtasks", "/Change /TN \"\\Microsoft\\Windows\\Application Experience\\StartupAppTask\" " + healthCheckParam)
						{
							CreateNoWindow = true,
							UseShellExecute = false,
							RedirectStandardOutput = true,
							RedirectStandardError = true
						}
					};
					process.Start();
					process.WaitForExit(3000);
				}
				catch
				{
				}
			});
			string text = (enable ? "严格授课模式 (启用关机巡检)" : "宽松考试模式 (关闭关机巡检)");
			SimpleLogger.Info("[审计] 计划任务状态已切换至: " + text);
			System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = (enable ? "已切换至严格授课模式" : "已切换至宽松考试模式"));
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("切换计划任务状态失败", ex);
		}
	}

	[BeginMutation]
	private void WriteUninstallToken(UninstallAuthorizeMessage msg)
	{
		try
		{
			string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".uninstall_authorized");
			File.WriteAllText(text, msg.AuthCode + "\n");
			SimpleLogger.Info($"[审计] 卸载授权码已写入: {text}, 有效 {msg.ValidMinutes} 分钟");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("写入卸载授权令牌失败", ex);
		}
	}

	private void EnforceProcessBlacklist(object? state)
	{
		try
		{
			foreach (string blockedProcess in _blockedProcesses)
			{
				Process[] processesByName = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(blockedProcess));
				foreach (Process process in processesByName)
				{
					try
					{
						process.Kill();
						SimpleLogger.Info("[审计] 已终止黑名单进程: " + process.ProcessName);
					}
					catch
					{
					}
					finally
					{
						process.Dispose();
					}
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("执行进程黑名单失败", ex);
		}
	}

	private async Task ShowReconnectCountdownAsync(int attempt, int totalSeconds)
	{
		_reconnectCountdownCts?.Cancel();
		CancellationTokenSource cts = (_reconnectCountdownCts = new CancellationTokenSource());
		try
		{
			int remaining;
			for (remaining = totalSeconds; remaining > 0; remaining--)
			{
				if (cts.Token.IsCancellationRequested)
				{
					break;
				}
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					ConnectionStatus = "重连中";
					StatusMessage = $"第 {attempt} 次重连，{remaining}秒后重试...";
				});
				await Task.Delay(1000, cts.Token);
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	private static DateTime? ReadDisconnectDeadline()
	{
		try
		{
			if (!File.Exists(DisconnectDeadlineFile))
			{
				return null;
			}
			if (long.TryParse(File.ReadAllText(DisconnectDeadlineFile).Trim(), out var result))
			{
				return new DateTime(result, DateTimeKind.Local);
			}
		}
		catch
		{
		}
		return null;
	}

	private static void SaveDisconnectDeadline(DateTime deadline)
	{
		try
		{
			File.WriteAllText(DisconnectDeadlineFile, deadline.Ticks.ToString());
		}
		catch
		{
		}
	}

	private static void ClearDisconnectDeadline()
	{
		try
		{
			if (File.Exists(DisconnectDeadlineFile))
			{
				File.Delete(DisconnectDeadlineFile);
			}
		}
		catch
		{
		}
	}

	private void CheckAndCancelDisconnectCountdownInternal()
	{
		if (!IsConnected && (!IsCloudConnected || (_classStatusService != null && _classStatusService.IsTeacherOnline)))
		{
			return;
		}
		_disconnectShutdownCts?.Cancel();
		_shutdownToast?.ForceClose();
		_shutdownToast = null;
		ClearDisconnectDeadline();
		if (_isShutdownPaused)
		{
			_isShutdownPaused = false;
			UpdateKeyboardHookState();
			_inputControl.ExitFullBlockMode();
			_inputControl.ForceUnblockInput();
			_inputControl.SetTaskManagerDisabled(disabled: false);
			Task.Run(() => _kernelDriver.SetBlockAllKeys(block: false));
			GuardianNotifier.ResumeShutdown();
			this.PauseShutdownLockReleased?.Invoke();
		}
		Task.Run(delegate
		{
			GuardianNotifier.ResumeShutdown();
		});
		string configCmd = ((_disconnectShutdownMinutes > 0) ? $"SET_DISCONNECT_SHUTDOWN|{_disconnectShutdownMinutes}|{((_disconnectShutdownMinutes > 2) ? (_disconnectShutdownMinutes - 2) : 0)}" : "SET_DISCONNECT_SHUTDOWN|0|0");
		Task.Run(delegate
		{
			GuardianNotifier.SendIpcCommandSafe(configCmd);
		});
	}

	private async Task StartDisconnectShutdownCountdownAsync(int? overrideMinutes = null)
	{
		if (_disconnectShutdownMinutes <= 0)
		{
			return;
		}
		int num = overrideMinutes ?? _disconnectShutdownMinutes;
		if (num <= 0)
		{
			return;
		}
		_disconnectShutdownCts?.Cancel();
		CancellationTokenSource cts = (_disconnectShutdownCts = new CancellationTokenSource());
		DateTime? dateTime = ReadDisconnectDeadline();
		int localRemaining;
		if (dateTime.HasValue && dateTime.Value > DateTime.Now)
		{
			localRemaining = (int)(dateTime.Value - DateTime.Now).TotalSeconds;
			SimpleLogger.Info($"[MainViewModel] 恢复断连关机倒计时，剩余约 {localRemaining / 60}分{localRemaining % 60:D2}秒");
		}
		else
		{
			localRemaining = num * 60;
			SaveDisconnectDeadline(DateTime.Now.AddSeconds(localRemaining));
			SimpleLogger.Info($"[MainViewModel] 新建断连关机倒计时，{localRemaining / 60}分{localRemaining % 60:D2}秒后关机");
		}
		int minutes = localRemaining / 60;
		int warning = ((minutes > 2) ? (minutes - 2) : 0);
		if (minutes > 0)
		{
			Task.Run(delegate
			{
				GuardianNotifier.SendIpcCommandSafe($"SET_DISCONNECT_SHUTDOWN|{minutes}|{warning}");
			});
		}
		bool expired = false;
		try
		{
			int min = localRemaining / 60;
			int sec = localRemaining % 60;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				_shutdownToast?.ForceClose();
				_shutdownToast = new ToastNotificationWindow("⚠ 掉线关机警告", $"未连接教师端，{min}分{sec:D2}秒后自动关机", "⚠", isTopRight: true);
				_shutdownToast.IsUndismissable = true;
				_shutdownToast.CloseButton.Visibility = Visibility.Collapsed;
				_shutdownToast.PauseButton.Visibility = Visibility.Visible;
				_shutdownToast.OnPauseClicked = PauseShutdownCountdown;
				_shutdownToast.ShowManaged();
			});
			while (localRemaining > 0 && !cts.Token.IsCancellationRequested)
			{
				await Task.Delay(5000, cts.Token);
				if (cts.Token.IsCancellationRequested)
				{
					return;
				}
				(bool, int, bool) obj = await Task.Run(() => GuardianNotifier.GetCountdownStatus(), cts.Token);
				var (flag, num2, _) = obj;
				if (obj.Item3)
				{
					_shutdownToast?.UpdateMessage("系统将在 60 秒内自动关机，请保存工作...");
					SimpleLogger.Info("[MainViewModel] Guardian 已发起关机，倒计时 UI 停止更新");
					expired = true;
					return;
				}
				localRemaining = ((!flag) ? (localRemaining - 5) : num2);
				if (localRemaining <= 0)
				{
					expired = true;
					return;
				}
				int value = localRemaining / 60;
				int value2 = localRemaining % 60;
				_shutdownToast?.UpdateMessage($"未连接教师端，{value}分{value2:D2}秒后自动关机");
			}
			if (localRemaining <= 0)
			{
				expired = true;
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			if (expired)
			{
				ClearDisconnectDeadline();
			}
			if (cts == _disconnectShutdownCts)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					_shutdownToast?.ForceClose();
					_shutdownToast = null;
				});
			}
		}
	}

	private void PauseShutdownCountdown()
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (!_isShutdownPaused)
			{
				_isShutdownPaused = true;
				_disconnectShutdownCts?.Cancel();
				Task.Run(delegate
				{
					GuardianNotifier.PauseShutdown();
				});
				UpdateKeyboardHookState();
				_inputControl.EnterFullBlockMode();
				_inputControl.SetTaskManagerDisabled(disabled: true);
				Task.Run(() => _kernelDriver.SetBlockAllKeys(block: true));
				_shutdownToast?.ForceClose();
				_shutdownToast = null;
				this.PauseShutdownLockRequested?.Invoke();
			}
		});
	}

	private void OnCloudClassStarted()
	{
		SimpleLogger.Info("[MainViewModel] 云端信号：教师端已上线（class_started）");
		GuardianNotifier.IsTeacherOnline = true;
		Task.Run(delegate
		{
			GuardianNotifier.SendHeartbeat();
		});
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			CloudStatus = "☁ 云端已连 · 教师在线 (" + _classStatusService?.RoomId + ")";
			if (!IsConnected && !_isShutdownPaused)
			{
				SimpleLogger.Warn("[MainViewModel] ⚠ 教师端云端在线但局域网未连通，可能存在网络屏蔽");
				if (_disconnectShutdownMinutes > 0)
				{
					if (_disconnectShutdownCts != null && !_disconnectShutdownCts.IsCancellationRequested)
					{
						_shutdownToast?.UpdateMessage("⚠ 教师端已在云端上线，但本机仍无法连接——请检查网络");
						StartDisconnectShutdownCountdownAsync(5);
					}
					else
					{
						Task.Run(async delegate
						{
							await Task.Delay(TimeSpan.FromSeconds(30.0));
							System.Windows.Application.Current?.Dispatcher.Invoke(delegate
							{
								if (!IsConnected && !_isShutdownPaused && _disconnectShutdownMinutes > 0)
								{
									SimpleLogger.Warn("[MainViewModel] ⚠ 30s 宽限后仍未连接教师端局域网，启动关机倒计时");
									StartDisconnectShutdownCountdownAsync();
								}
							});
						});
					}
				}
			}
		});
	}

	private string GetScoreStudentId()
	{
		string text = ReadRegistryStudentId();
		if (!string.IsNullOrWhiteSpace(text))
		{
			return text;
		}
		return StudentId;
	}

	private void UpdateScoreHistoryAvailability()
	{
		CanOpenScoreHistory = !string.IsNullOrWhiteSpace(GetScoreStudentId());
	}

	[RelayCommand]
	private async Task OpenScoreHistory()
	{
		string scoreStudentId = GetScoreStudentId();
		if (string.IsNullOrWhiteSpace(scoreStudentId))
		{
			System.Windows.MessageBox.Show("当前尚未获得学生学号，暂时无法查询历史得分。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		if (_tcpClient == null || !_tcpClient.IsConnected)
		{
			System.Windows.MessageBox.Show("当前未连接到教师端，无法获取历史课堂得分。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		try
		{
			if (ActiveScoreHistoryWindow != null && ActiveScoreHistoryWindow.IsLoaded)
			{
				ActiveScoreHistoryWindow.Activate();
			}
			else
			{
				ActiveScoreHistoryWindow = new StudentScoreHistoryWindow(scoreStudentId, StudentName);
				ActiveScoreHistoryWindow.Closed += delegate
				{
					ActiveScoreHistoryWindow = null;
				};
				ActiveScoreHistoryWindow.Show();
			}
			QueryStudentHistoryScoreMessage message = new QueryStudentHistoryScoreMessage
			{
				ClientId = _config.StudentId,
				StudentNumber = scoreStudentId,
				Weeks = 30
			};
			await _tcpClient.SendMessageAsync(message);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("查询历史得分失败", ex);
			System.Windows.MessageBox.Show("查询历史得分失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void OnCloudClassEnded()
	{
		SimpleLogger.Info("[MainViewModel] 云端信号：教师端已离线（class_ended）");
		GuardianNotifier.IsTeacherOnline = false;
		Task.Run(delegate
		{
			GuardianNotifier.SendHeartbeat();
		});
		ClearDisconnectDeadline();
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			CloudStatus = "☁ 云端已连 · 教师离线 (" + _classStatusService?.RoomId + ")";
			CheckAndCancelDisconnectCountdownInternal();
		});
	}

	private void OnCloudConnectionChanged(bool connected)
	{
		GuardianNotifier.IsConnectedToCloud = connected;
		if (!connected)
		{
			GuardianNotifier.IsTeacherOnline = false;
		}
		Task.Run(delegate
		{
			GuardianNotifier.SendHeartbeat();
		});
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			IsCloudConnected = connected;
			if (connected)
			{
				MainViewModel mainViewModel = this;
				ClassStatusService? classStatusService = _classStatusService;
				mainViewModel.CloudStatus = ((classStatusService != null && classStatusService.IsTeacherOnline) ? ("☁ 云端已连 · 教师在线 (" + _classStatusService?.RoomId + ")") : ("☁ 云端已连 · 教师离线 (" + _classStatusService?.RoomId + ")"));
			}
			else
			{
				CloudStatus = "☁ 云端断开";
			}
			if (!IsConnected && !connected && _disconnectShutdownMinutes > 0)
			{
				if (_disconnectShutdownCts == null || _disconnectShutdownCts.IsCancellationRequested)
				{
					StartDisconnectShutdownCountdownAsync();
				}
			}
			else
			{
				CheckAndCancelDisconnectCountdownInternal();
			}
		});
	}

	private void SetupDiscoveryHandler()
	{
		if (!string.IsNullOrEmpty(_config.TeacherServerAddress))
		{
			return;
		}
		_discoveryClient.OnTeachersDiscovered += async delegate(List<DiscoveryResponse> responses)
		{
			_clusterDirectConnectFallbackTimer?.Dispose();
			_clusterDirectConnectFallbackTimer = null;
			HashSet<string> conflictChannels = (from r in responses
				group r by r.ClassroomId into g
				where g.Select((DiscoveryResponse x) => x.TeacherAddress).Distinct().Count() > 1
				select g.Key).ToHashSet();
			List<string> newChannels = responses.Select(delegate(DiscoveryResponse r)
			{
				if (conflictChannels.Contains(r.ClassroomId))
				{
					string shortIp = GetShortIp(r.TeacherAddress);
					return $"{r.ClassroomId} ({r.TeacherName} - {shortIp})";
				}
				return r.ClassroomId + " (" + r.TeacherName + ")";
			}).Distinct().ToList();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!DiscoveredChannels.SequenceEqual(newChannels))
				{
					DiscoveredChannels.Clear();
					foreach (string item in newChannels)
					{
						DiscoveredChannels.Add(item);
					}
					this.DiscoveredChannelsChanged?.Invoke();
				}
			});
			string text = responses.FirstOrDefault((DiscoveryResponse r) => !string.IsNullOrWhiteSpace(r.ServerHost))?.ServerHost;
			if (!string.IsNullOrWhiteSpace(text) && text != _config.ServerHost && _classStatusService != null)
			{
				SimpleLogger.Info("[Master自动对齐] 教师端宣告服务器变更: " + _config.ServerHost + " -> " + text);
				_config.ServerHost = text;
				_classStatusService.UpdateEndpoint(_config.GetEffectiveWsEndpoint());
				ServerHostConfigHelper.SaveOrUpdateServerHost(text);
			}
			List<DiscoveryResponse> list = responses.Where((DiscoveryResponse r) => NetworkHelper.IsInSameSubnetAsLocal(r.TeacherAddress)).ToList();
			List<DiscoveryResponse> list2 = ((list.Count > 0) ? list : responses);
			bool flag = IsConnected || (_tcpClient?.IsConnected ?? false);
			if (flag)
			{
				string text2 = _tcpClient?.LastHost ?? _config.LastConnectedTeacherAddress;
				string activeTeacherIp = ((!string.IsNullOrWhiteSpace(text2) && text2.Contains(':')) ? text2.Split(':')[0].Trim() : (text2?.Trim() ?? string.Empty));
				DiscoveryResponse discoveryResponse = responses.FirstOrDefault((DiscoveryResponse r) => string.Equals(r.TeacherAddress, activeTeacherIp, StringComparison.OrdinalIgnoreCase));
				if (discoveryResponse == null || string.IsNullOrWhiteSpace(discoveryResponse.TeacherMac) || !ClusterConfigHelper.IsTrustedTeacherMac(discoveryResponse.TeacherMac))
				{
					DiscoveryResponse discoveryResponse2 = list2.FirstOrDefault((DiscoveryResponse r) => !string.IsNullOrWhiteSpace(r.TeacherMac) && ClusterConfigHelper.IsTrustedTeacherMac(r.TeacherMac));
					if (discoveryResponse2 != null && !string.Equals(discoveryResponse2.TeacherAddress, activeTeacherIp, StringComparison.OrdinalIgnoreCase))
					{
						SimpleLogger.Info($"[白名单权威抢占] 发现注册表受信任教师机上线 ({discoveryResponse2.TeacherAddress}:{discoveryResponse2.TeacherPort}, 频道: {discoveryResponse2.ClassroomId})，强制断开临时连接切换归队！");
						_isSwitchingConnection = true;
						_config.ClassroomId = discoveryResponse2.ClassroomId;
						ConnectedChannel = discoveryResponse2.ClassroomId;
						await ConnectToTeacher(discoveryResponse2.TeacherAddress, discoveryResponse2.TeacherPort);
					}
					else if (string.IsNullOrWhiteSpace(_config.InstallChannel) || !(ConnectedChannel == _config.InstallChannel) || string.IsNullOrWhiteSpace(TeacherName) || !(TeacherName != "教师"))
					{
						if (!string.IsNullOrWhiteSpace(_config.InstallChannel) && ConnectedChannel != _config.InstallChannel)
						{
							DiscoveryResponse discoveryResponse3 = list2.FirstOrDefault((DiscoveryResponse r) => r.ClassroomId == _config.InstallChannel);
							if (discoveryResponse3 != null && !string.Equals(discoveryResponse3.TeacherAddress, activeTeacherIp, StringComparison.OrdinalIgnoreCase))
							{
								SimpleLogger.Info($"[优先频道权威抢占] 本班优先频道 ({_config.InstallChannel}) 教师机上线 ({discoveryResponse3.TeacherAddress})，主动切换归队！");
								_isSwitchingConnection = true;
								_config.ClassroomId = _config.InstallChannel;
								ConnectedChannel = _config.InstallChannel;
								await ConnectToTeacher(discoveryResponse3.TeacherAddress, discoveryResponse3.TeacherPort);
								return;
							}
						}
						if (TeacherName == "教师" || string.IsNullOrWhiteSpace(TeacherName))
						{
							DiscoveryResponse discoveryResponse4 = list2.FirstOrDefault((DiscoveryResponse r) => !string.IsNullOrWhiteSpace(r.TeacherName) && r.TeacherName != "教师");
							if (discoveryResponse4 != null && !string.Equals(discoveryResponse4.TeacherAddress, activeTeacherIp, StringComparison.OrdinalIgnoreCase))
							{
								SimpleLogger.Info($"[认证提权抢占] 发现已认证真实教师 {discoveryResponse4.TeacherName} (频道: {discoveryResponse4.ClassroomId})，切换连接。");
								_isSwitchingConnection = true;
								_config.ClassroomId = discoveryResponse4.ClassroomId;
								ConnectedChannel = discoveryResponse4.ClassroomId;
								await ConnectToTeacher(discoveryResponse4.TeacherAddress, discoveryResponse4.TeacherPort);
							}
						}
					}
				}
			}
			else if (!(_sessionPaused || flag) && (!_isConnecting || string.IsNullOrEmpty(_connectingHost) || !list2.Any((DiscoveryResponse r) => r.TeacherAddress == _connectingHost)))
			{
				DiscoveryResponse discoveryResponse5 = list2.FirstOrDefault((DiscoveryResponse r) => !string.IsNullOrWhiteSpace(r.TeacherMac) && ClusterConfigHelper.IsTrustedTeacherMac(r.TeacherMac));
				if (discoveryResponse5 != null)
				{
					SimpleLogger.Info($"[硬件对齐直连] 发现受信任教师机 (IP: {discoveryResponse5.TeacherAddress}, 频道: {discoveryResponse5.ClassroomId}, 同网段: {list.Contains(discoveryResponse5)})，优先建立直连。");
					_config.ClassroomId = discoveryResponse5.ClassroomId;
					ConnectedChannel = discoveryResponse5.ClassroomId;
					await ConnectToTeacher(discoveryResponse5.TeacherAddress, discoveryResponse5.TeacherPort);
				}
				else
				{
					if (!string.IsNullOrWhiteSpace(_config.InstallChannel))
					{
						DiscoveryResponse discoveryResponse6 = list2.FirstOrDefault((DiscoveryResponse r) => r.ClassroomId == _config.InstallChannel);
						if (discoveryResponse6 != null)
						{
							_config.ClassroomId = _config.InstallChannel;
							ConnectedChannel = _config.InstallChannel;
							await ConnectToTeacher(discoveryResponse6.TeacherAddress, discoveryResponse6.TeacherPort);
							return;
						}
					}
					DiscoveryResponse discoveryResponse7 = list2.FirstOrDefault((DiscoveryResponse r) => !string.IsNullOrWhiteSpace(r.TeacherName) && r.TeacherName != "教师");
					if (discoveryResponse7 != null)
					{
						_config.ClassroomId = discoveryResponse7.ClassroomId;
						ConnectedChannel = discoveryResponse7.ClassroomId;
						await ConnectToTeacher(discoveryResponse7.TeacherAddress, discoveryResponse7.TeacherPort);
					}
					else if (list2.Count == 1)
					{
						DiscoveryResponse discoveryResponse8 = list2.First();
						_config.ClassroomId = discoveryResponse8.ClassroomId;
						ConnectedChannel = discoveryResponse8.ClassroomId;
						await ConnectToTeacher(discoveryResponse8.TeacherAddress, discoveryResponse8.TeacherPort);
					}
					else
					{
						SimpleLogger.Warn($"发现多个候选教师机在线 (候选数: {list2.Count})，保持断开连接等待。");
					}
				}
			}
		};
	}

	private void StartDiscovery()
	{
		if (!string.IsNullOrEmpty(_config.TeacherServerAddress))
		{
			ConnectToTeacher(_config.TeacherServerAddress, _config.TeacherServerPort);
			return;
		}
		_discoveryClient.StartDiscovery();
		StatusMessage = "正在搜索教师端...";
		ScheduleClusterDirectConnectFallback();
	}

	private void ScheduleClusterDirectConnectFallback()
	{
		_clusterDirectConnectFallbackTimer?.Dispose();
		_clusterDirectConnectFallbackTimer = new System.Threading.Timer(async delegate
		{
			if (!_sessionPaused && !IsConnected && !_isConnecting)
			{
				List<string> candidateTeacherIps = ClusterConfigHelper.GetCandidateTeacherIps();
				string text = null;
				if (candidateTeacherIps.Count == 1)
				{
					text = candidateTeacherIps[0];
				}
				else if (candidateTeacherIps.Count > 1)
				{
					if (!string.IsNullOrWhiteSpace(_config.LastConnectedTeacherAddress) && candidateTeacherIps.Contains<string>(_config.LastConnectedTeacherAddress.Trim(), StringComparer.OrdinalIgnoreCase))
					{
						text = _config.LastConnectedTeacherAddress.Trim();
						SimpleLogger.Info("[母盘兜底] 同网段存在多台教师机，但历史记忆 IP (" + text + ") 命中候选集，精准直连。");
					}
					else
					{
						SimpleLogger.Warn($"[母盘兜底] 同网段存在 {candidateTeacherIps.Count} 台教师机候选且均为频道1，为防串班不执行盲目 TCP 直连，继续等待单播/广播协商。");
					}
				}
				else if (!string.IsNullOrWhiteSpace(_config.LastConnectedTeacherAddress) && NetworkHelper.IsInSameSubnetAsLocal(_config.LastConnectedTeacherAddress))
				{
					text = _config.LastConnectedTeacherAddress.Trim();
				}
				if (!string.IsNullOrEmpty(text))
				{
					SimpleLogger.Info($"[母盘兜底] UDP 探测暂无响应，启动 TCP 直连同网段确认教师端: {text}:{_config.TeacherServerPort}");
					await ConnectToTeacher(text, _config.TeacherServerPort);
				}
			}
		}, null, 6000, -1);
	}

	private void SubscribeNetworkChangeNotifications()
	{
		NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
		NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
	}

	private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
	{
		if (e.IsAvailable)
		{
			ScheduleDiscoveryAfterNetworkChange();
		}
	}

	private void OnNetworkAddressChanged(object? sender, EventArgs e)
	{
		ScheduleDiscoveryAfterNetworkChange();
	}

	private void ScheduleDiscoveryAfterNetworkChange()
	{
		if (_sessionPaused || IsConnected)
		{
			return;
		}
		if (_networkDiscoveryDebounceTimer == null)
		{
			_networkDiscoveryDebounceTimer = new System.Threading.Timer(delegate(object? _)
			{
				if (!_sessionPaused && !IsConnected && !_isConnecting)
				{
					SimpleLogger.Info("检测到网络恢复或地址变化，立即重新发现教师端");
					if (string.IsNullOrEmpty(_config.TeacherServerAddress))
					{
						_discoveryClient.RestartDiscovery();
						ScheduleClusterDirectConnectFallback();
					}
					else
					{
						_ = ConnectToTeacher(_config.TeacherServerAddress, _config.TeacherServerPort);
					}
				}
			});
		}
		_networkDiscoveryDebounceTimer.Change(1000, -1);
	}

	private void StartPriorityChannelPoll()
	{
		if (!(_config.ClassroomId == _config.InstallChannel))
		{
			StopPriorityChannelPoll();
			_priorityPollCts = new CancellationTokenSource();
			PriorityChannelPollLoop(_priorityPollCts.Token);
		}
	}

	private void StopPriorityChannelPoll()
	{
		if (_priorityPollCts != null)
		{
			_priorityPollCts.Cancel();
			_priorityPollCts.Dispose();
			_priorityPollCts = null;
		}
	}

	private async Task PriorityChannelPollLoop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			await Task.Delay(30000, ct);
			if (ct.IsCancellationRequested)
			{
				break;
			}
			try
			{
				using UdpClient udpClient = new UdpClient();
				udpClient.Client.ReceiveTimeout = 1500;
				byte[] array = MessageSerializer.SerializeToBytes(new DiscoveryRequest
				{
					ClientId = _config.StudentId,
					ClassroomId = _config.InstallChannel,
					StudentPort = 0
				});
				IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse("224.52.52.1"), _config.BroadcastPort);
				if (!string.IsNullOrEmpty(_config.LocalBindAddressForDiscovery))
				{
					IPEndPoint localEP = new IPEndPoint(IPAddress.Parse(_config.LocalBindAddressForDiscovery), 0);
					udpClient.Client.Bind(localEP);
				}
				await udpClient.SendAsync(array, array.Length, endPoint);
				using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				timeoutCts.CancelAfter(1500);
				try
				{
					UdpReceiveResult udpReceiveResult = await udpClient.ReceiveAsync(timeoutCts.Token);
					if (MessageSerializer.Deserialize(Encoding.UTF8.GetString(udpReceiveResult.Buffer)) is DiscoveryResponse discoveryResponse && discoveryResponse.ClassroomId == _config.InstallChannel)
					{
						SimpleLogger.Info("优先频道探针发现教师端 (" + _config.InstallChannel + ") 重新上线，准备主动回切...");
						System.Windows.Application.Current?.Dispatcher.Invoke(delegate
						{
							_isVoluntaryDisconnect = true;
							_tcpClient.Disconnect();
						});
						break;
					}
				}
				catch (OperationCanceledException)
				{
				}
			}
			catch
			{
			}
		}
	}

	private void CheckIdleState(object? state)
	{
		if (_sessionPaused || _idleDialogShowing || _isBroadcastActive || _heartbeatService.IsRemoteControlling)
		{
			return;
		}
		ClientStatus currentStatus = _heartbeatService.CurrentStatus;
		if ((uint)(currentStatus - 3) > 2u)
		{
			int idleSeconds = HeartbeatService.GetIdleSeconds();
			if (idleSeconds >= 300)
			{
				_ = idleSeconds / 60;
			}
		}
	}

	private Task<int?> ShowIdleChallengeDialogAsync(string question, int timeoutSeconds, CancellationToken ct)
	{
		TaskCompletionSource<int?> taskCompletionSource = new TaskCompletionSource<int?>();
		try
		{
			Window window = new Window
			{
				Title = "空闲验证",
				Width = 350.0,
				Height = 200.0,
				WindowStartupLocation = WindowStartupLocation.CenterScreen,
				Topmost = true,
				ResizeMode = ResizeMode.NoResize
			};
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(15.0)
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = $"教师发起空闲验证，请在 {timeoutSeconds} 秒内回答：\n{question}",
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			});
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				FontSize = 18.0
			};
			stackPanel.Children.Add(textBox);
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = "提交",
				Width = 80.0,
				Height = 30.0
			};
			button.Click += delegate
			{
				window.DialogResult = true;
			};
			stackPanel.Children.Add(button);
			window.Content = stackPanel;
			DispatcherTimer timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(timeoutSeconds)
			};
			timer.Tick += delegate
			{
				timer.Stop();
				try
				{
					window.Close();
				}
				catch
				{
				}
			};
			timer.Start();
			bool? flag = window.ShowDialog();
			timer.Stop();
			if (flag == true && int.TryParse(textBox.Text.Trim(), out var result))
			{
				taskCompletionSource.SetResult(result);
			}
			else
			{
				taskCompletionSource.SetResult(null);
			}
		}
		catch
		{
			taskCompletionSource.SetResult(null);
		}
		return taskCompletionSource.Task;
	}

	private void ReleaseInputForAttentionCheck()
	{
		if (_inputControl.IsInputBlocked)
		{
			_inputControl.SetInputBlocked(block: false);
			_attentionUnblockedInput = true;
		}
	}

	private void RestoreInputAfterAttentionCheck()
	{
		if (_attentionUnblockedInput)
		{
			_attentionUnblockedInput = false;
			if (_isBroadcastActive && !_isBroadcastWindowMode)
			{
				_inputControl.SetInputBlocked(block: true);
			}
		}
	}

	private void HandleAttentionCheckReceived(AttentionCheckMessage msg)
	{
		ReleaseInputForAttentionCheck();
		Action<bool, int> onResult = async delegate(bool success, int elapsedSeconds)
		{
			RestoreInputAfterAttentionCheck();
			try
			{
				AttentionCheckResponseMessage message = new AttentionCheckResponseMessage
				{
					ClientId = _config.StudentId,
					CheckId = msg.CheckId,
					StudentId = _config.StudentId,
					StudentName = _config.StudentName,
					MachineName = Environment.MachineName,
					Success = success,
					ElapsedSeconds = elapsedSeconds
				};
				await _tcpClient.SendMessageAsync(message);
				SimpleLogger.Info($"[防挂机抽查] 已回传打卡结果: Success={success}, 耗时={elapsedSeconds}s");
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[防挂机抽查] 回传打卡结果异常", ex);
			}
		};
		HtmlQuizWindow currentActiveExamWindow = HtmlQuizWindow.CurrentActiveExamWindow;
		if (currentActiveExamWindow != null && currentActiveExamWindow.IsVisible)
		{
			currentActiveExamWindow.ShowExamAttentionCheck(msg, onResult);
		}
		else if (_broadcastWindow != null && _broadcastWindow.IsVisible)
		{
			try
			{
				_broadcastWindow.Activate();
				_broadcastWindow.Focus();
			}
			catch
			{
			}
			_broadcastWindow.ShowAttentionCheck(msg, onResult);
		}
		else
		{
			ShowStandaloneAttentionCheckWindow(msg, onResult);
		}
	}

	public async Task SendAttentionCheckResponseAsync(AttentionCheckResponseMessage response)
	{
		try
		{
			await _tcpClient.SendMessageAsync(response);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[考场打卡] 向教师端发送回执失败", ex);
		}
	}

	public async Task SendQuizProgressReportAsync(QuizProgressReportMessage msg)
	{
		try
		{
			if (_tcpClient != null && _tcpClient.IsConnected)
			{
				await _tcpClient.SendMessageAsync(msg);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习看板] 上报进度失败: " + ex.Message);
		}
	}

	public async Task SendQuizFinalResultAsync(QuizFinalResultMessage msg)
	{
		try
		{
			if (_tcpClient != null && _tcpClient.IsConnected)
			{
				await _tcpClient.SendMessageAsync(msg);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习看板] 上报成绩失败: " + ex.Message);
		}
	}

	public async Task SendQuizSubmissionCheckAsync(QuizSubmissionCheckMessage msg)
	{
		try
		{
			if (_tcpClient != null && _tcpClient.IsConnected)
			{
				await _tcpClient.SendMessageAsync(msg);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[交卷检查] 向教师端发送交卷核验申请失败", ex);
		}
	}

	private void ShowStandaloneAttentionCheckWindow(AttentionCheckMessage msg, Action<bool, int> onResult)
	{
		try
		{
			int timeout = Math.Max(5, msg.TimeoutSeconds);
			int remaining = timeout;
			bool completed = false;
			Window win = new Window
			{
				Title = "听课抽查",
				Width = 380.0,
				Height = 220.0,
				WindowStyle = WindowStyle.None,
				AllowsTransparency = true,
				Background = System.Windows.Media.Brushes.Transparent,
				WindowStartupLocation = WindowStartupLocation.CenterScreen,
				Topmost = true,
				ResizeMode = ResizeMode.NoResize,
				ShowInTaskbar = false
			};
			Border border = new Border
			{
				Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F21E293B")),
				BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B")),
				BorderThickness = new Thickness(2.0),
				CornerRadius = new CornerRadius(16.0),
				Padding = new Thickness(20.0),
				Effect = new DropShadowEffect
				{
					BlurRadius = 25.0,
					ShadowDepth = 6.0,
					Opacity = 0.8,
					Color = Colors.Black
				}
			};
			StackPanel stackPanel = new StackPanel
			{
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			TextBlock element = new TextBlock
			{
				Text = "\ud83c\udfaf 听课防挂机抽查",
				FontSize = 18.0,
				FontWeight = FontWeights.Bold,
				Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FBBF24")),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			stackPanel.Children.Add(element);
			TextBlock element2 = new TextBlock
			{
				Text = "点击下方按钮立即打卡加分！超时将扣分",
				FontSize = 12.0,
				Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E2E8F0")),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
			};
			stackPanel.Children.Add(element2);
			System.Windows.Controls.Button btn = new System.Windows.Controls.Button
			{
				Content = $"✨ 立即打卡 (+{msg.RewardPoints}分)",
				FontSize = 16.0,
				FontWeight = FontWeights.Bold,
				Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B")),
				Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#0F172A")),
				Padding = new Thickness(30.0, 10.0, 30.0, 10.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				BorderThickness = new Thickness(0.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			};
			stackPanel.Children.Add(btn);
			TextBlock countBlock = new TextBlock
			{
				Text = $"⏳ 剩余时间: {remaining} 秒",
				FontSize = 12.0,
				Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8")),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			stackPanel.Children.Add(countBlock);
			border.Child = stackPanel;
			win.Content = border;
			DispatcherTimer timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.0)
			};
			btn.Click += delegate
			{
				if (!completed)
				{
					completed = true;
					timer.Stop();
					int arg = Math.Max(1, timeout - remaining);
					btn.Content = "✅ 打卡成功！";
					btn.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#10B981"));
					btn.IsEnabled = false;
					onResult(arg1: true, arg);
					Task.Delay(800).ContinueWith(delegate
					{
						System.Windows.Application.Current?.Dispatcher.Invoke(delegate
						{
							try
							{
								win.Close();
							}
							catch
							{
							}
						});
					});
				}
			};
			timer.Tick += delegate
			{
				remaining--;
				if (remaining <= 0)
				{
					timer.Stop();
					if (!completed)
					{
						completed = true;
						btn.Content = "❌ 已超时";
						btn.IsEnabled = false;
						countBlock.Text = "超时未打卡，已扣分";
						countBlock.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
						onResult(arg1: false, timeout);
						Task.Delay(800).ContinueWith(delegate
						{
							System.Windows.Application.Current?.Dispatcher.Invoke(delegate
							{
								try
								{
									win.Close();
								}
								catch
								{
								}
							});
						});
					}
				}
				else
				{
					countBlock.Text = $"⏳ 剩余时间: {remaining} 秒";
				}
			};
			timer.Start();
			win.Show();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[防挂机抽查] 显示独立弹窗异常", ex);
			onResult(arg1: false, msg.TimeoutSeconds);
		}
	}

	public void PauseForInactiveSession()
	{
		if (!_sessionPaused)
		{
			_sessionPaused = true;
			SimpleLogger.Info("用户会话切换至非活跃状态，暂停网络连接");
			GuardianNotifier.StopHeartbeat();
			_discoveryClient.StopDiscovery();
			_heartbeatService.Stop();
			_tcpClient.PauseAutoReconnect();
			_tcpClient.Disconnect();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsConnected = false;
				ConnectionStatus = "会话非活跃";
				StatusMessage = "当前会话非活跃，网络连接已暂停";
			});
		}
	}

	public void ResumeForActiveSession()
	{
		if (_sessionPaused)
		{
			_sessionPaused = false;
			SimpleLogger.Info("用户会话恢复活跃状态，恢复网络连接");
			GuardianNotifier.StartHeartbeat();
			_tcpClient.ResumeAutoReconnect();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				StatusMessage = "正在恢复连接...";
			});
			StartDiscovery();
		}
	}

	private async Task ConnectToTeacher(string host, int port)
	{
		if ((_isConnecting && string.Equals(_connectingHost, host, StringComparison.OrdinalIgnoreCase)) || ((_tcpClient?.IsConnected ?? false) && string.Equals(_tcpClient.LastHost, host, StringComparison.OrdinalIgnoreCase) && _tcpClient.LastPort == port))
		{
			return;
		}
		_isConnecting = true;
		_connectingHost = host;
		try
		{
			_tcpClient?.CancelReconnect();
			if ((_tcpClient?.IsConnected ?? false) || IsConnected)
			{
				SimpleLogger.Info($"[切换连接] 从旧教师端 ({_tcpClient?.LastHost}) 切换至目标教师端: {host}:{port}");
				_tcpClient?.Disconnect();
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					StopPriorityChannelPoll();
					IsConnected = false;
					UpdateTeacherConnectedMutex(connected: false);
					_heartbeatService.Stop();
					_heartbeatService.IsRemoteControlling = false;
					GuardianNotifier.IsConnectedToTeacher = false;
				});
			}
			if (_sessionPaused)
			{
				return;
			}
			try
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = $"正在连接教师端 {host}:{port}...");
				await _tcpClient.ConnectAsync(host, port);
				_clusterDirectConnectFallbackTimer?.Dispose();
				_clusterDirectConnectFallbackTimer = null;
				if (_config.LastConnectedTeacherAddress != host)
				{
					_config.LastConnectedTeacherAddress = host;
					_config.Save();
				}
			}
			catch (Exception ex)
			{
				if (TcpMessageHelper.IsNormalDisconnectionException(ex))
				{
					SimpleLogger.Warn($"连接教师端失败: {host}:{port} ({ex.Message})");
				}
				else
				{
					SimpleLogger.Error($"连接教师端失败: {host}:{port}", ex);
				}
				Task.Run(delegate
				{
					_networkEnforcement.EnsureEthernetEnabled();
				});
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusMessage = "连接失败，正在搜索可用教师端...");
			}
		}
		finally
		{
			_isConnecting = false;
			_connectingHost = null;
			_isSwitchingConnection = false;
		}
	}

	[RelayCommand]
	private void SaveConfig()
	{
		if (SelectedNetworkInterface != null)
		{
			_config.LocalBindAddressForDiscovery = SelectedNetworkInterface.Address.ToString();
			BindAddressDisplay = SelectedNetworkInterface.ShortDisplayText;
		}
		else
		{
			_config.LocalBindAddressForDiscovery = null;
			BindAddressDisplay = "自动 (默认路由)";
		}
		_config.Save();
		StatusMessage = "配置已保存";
	}

	[RelayCommand]
	private async Task RequestExitAsync()
	{
		if (!IsClassInSession && !_config.RequireTeacherApprovalForExit)
		{
			DoExit();
		}
		else if (IsClassInSession)
		{
			if (!string.IsNullOrWhiteSpace(ExitReason))
			{
				try
				{
					ExitRequestMessage message = new ExitRequestMessage
					{
						ClientId = _config.StudentId,
						StudentName = _config.StudentName,
						Reason = ExitReason
					};
					await _tcpClient.SendMessageAsync(message);
					StatusMessage = "退出申请已发送，等待教师审批...";
					return;
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("发送退出申请失败", ex);
					System.Windows.MessageBox.Show("发送退出申请失败，请稍后重试。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
					return;
				}
			}
			System.Windows.MessageBox.Show("课堂进行中，请填写退出理由后提交申请。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		else if (_config.RequireTeacherApprovalForExit && IsConnected)
		{
			ExitRequestMessage message2 = new ExitRequestMessage
			{
				ClientId = _config.StudentId,
				StudentName = _config.StudentName,
				Reason = (string.IsNullOrWhiteSpace(ExitReason) ? "非课堂时间申请退出" : ExitReason)
			};
			await _tcpClient.SendMessageAsync(message2);
			StatusMessage = "退出申请已发送，等待教师审批...";
		}
		else
		{
			DoExit();
		}
	}

	[RelayCommand]
	private void CloseNotice()
	{
		ShowNoticePopup = false;
	}

	[RelayCommand]
	private async Task HandRaiseAsync()
	{
		if (!IsConnected)
		{
			System.Windows.MessageBox.Show("未连接到教师端", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (IsHandRaised)
		{
			StatusMessage = "已举手，请等待教师处理...";
			return;
		}
		try
		{
			HandRaiseMessage msg = new HandRaiseMessage
			{
				StudentName = StudentName,
				Question = (string.IsNullOrWhiteSpace(HandRaiseQuestion) ? "举手" : HandRaiseQuestion),
				ClientId = _config.StudentId
			};
			await _tcpClient.SendMessageAsync(msg);
			IsHandRaised = true;
			UpdateHeartbeatStatus();
			StatusMessage = "已举手，等待教师响应...";
			HandRaiseQuestion = string.Empty;
			SendBehaviorLog("电子举手", msg.Question);
			System.Windows.MessageBox.Show("举手成功，请等待教师响应！", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("举手失败", ex);
			System.Windows.MessageBox.Show("举手失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private void CancelHandRaise()
	{
		IsHandRaised = false;
		UpdateHeartbeatStatus();
		StatusMessage = "已取消举手";
	}

	[RelayCommand]
	private async Task SubmitLeaveRequestAsync()
	{
		if (!IsConnected)
		{
			System.Windows.MessageBox.Show("未连接到教师端", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (IsLeavePending || IsOnLeave)
		{
			StatusMessage = (IsOnLeave ? "已在请假中" : "请假申请已发送，请等待审批");
			return;
		}
		try
		{
			_currentLeaveRequestId = Guid.NewGuid().ToString("N").Substring(0, 12);
			LeaveRequestMessage msg = new LeaveRequestMessage
			{
				ClientId = _config.StudentId,
				RequestId = _currentLeaveRequestId,
				StudentName = StudentName,
				LeaveType = (LeaveType)LeaveTypeIndex,
				DurationMinutes = LeaveDurationMinutes,
				Reason = LeaveReason
			};
			await _tcpClient.SendMessageAsync(msg);
			IsLeavePending = true;
			LeaveResultText = "⏳ 请假申请已发送，等待教师审批...";
			StatusMessage = "请假申请已发送";
			SendBehaviorLog("请假申请", $"{msg.LeaveType}, {msg.DurationMinutes}分钟, {msg.Reason}");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送请假申请失败", ex);
		}
	}

	[RelayCommand]
	private async Task SendChatAsync()
	{
		if (!IsConnected)
		{
			return;
		}
		bool flag = !string.IsNullOrWhiteSpace(ChatInput);
		bool flag2 = HasPendingChatImage && !string.IsNullOrEmpty(PendingChatImageBase64);
		if (!flag && !flag2)
		{
			return;
		}
		string content = (flag ? ChatInput.Trim() : "[图片]");
		string imageData = (flag2 ? PendingChatImageBase64 : null);
		try
		{
			string displayName = ((string.IsNullOrWhiteSpace(StudentName) || StudentName == "未设置") ? Environment.MachineName : StudentName);
			PrivateChatMessage message = new PrivateChatMessage
			{
				SenderName = displayName,
				SenderId = _config.StudentId,
				TargetClientId = "teacher-server",
				Content = content,
				ImageData = imageData,
				IsTeacher = false,
				ClientId = _config.StudentId
			};
			await _tcpClient.SendMessageAsync(message);
			ChatMessages.Add(new ChatDisplayItem
			{
				SenderName = displayName,
				Content = content,
				ImageData = imageData,
				IsTeacher = false,
				IsMe = true
			});
			ChatInput = string.Empty;
			ClearPendingChatImage();
			this.RequestScrollToBottom?.Invoke();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送聊天消息失败", ex);
		}
	}

	[RelayCommand]
	private async Task SendChatImageAsync()
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			Window mainWindow = System.Windows.Application.Current?.MainWindow;
			float bitmapDpiX = 96f;
			float bitmapDpiY = 96f;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (mainWindow != null)
				{
					PresentationSource presentationSource = PresentationSource.FromVisual(mainWindow);
					if (presentationSource?.CompositionTarget != null)
					{
						bitmapDpiX = (float)(96.0 * presentationSource.CompositionTarget.TransformToDevice.M11);
						bitmapDpiY = (float)(96.0 * presentationSource.CompositionTarget.TransformToDevice.M22);
					}
					mainWindow.Hide();
				}
			});
			await Task.Delay(400);
			Screen primaryScreen = Screen.PrimaryScreen;
			if (primaryScreen == null)
			{
				return;
			}
			Bitmap fullshot = new Bitmap(primaryScreen.Bounds.Width, primaryScreen.Bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
			fullshot.SetResolution(bitmapDpiX, bitmapDpiY);
			using (Graphics graphics = Graphics.FromImage(fullshot))
			{
				graphics.CopyFromScreen(primaryScreen.Bounds.Location, System.Drawing.Point.Empty, primaryScreen.Bounds.Size);
			}
			string imageData = null;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				ScreenRegionSelectorWindow screenRegionSelectorWindow = new ScreenRegionSelectorWindow(fullshot);
				if (screenRegionSelectorWindow.ShowDialog() == true)
				{
					imageData = screenRegionSelectorWindow.ResultImageData;
				}
				(mainWindow as MainWindow)?.ShowOnRightEdge();
			});
			fullshot.Dispose();
			if (!string.IsNullOrEmpty(imageData))
			{
				string displayName = ((string.IsNullOrWhiteSpace(StudentName) || StudentName == "未设置") ? Environment.MachineName : StudentName);
				PrivateChatMessage message = new PrivateChatMessage
				{
					SenderName = displayName,
					SenderId = _config.StudentId,
					TargetClientId = "teacher-server",
					Content = "[图片]",
					ImageData = imageData,
					IsTeacher = false,
					ClientId = _config.StudentId
				};
				await _tcpClient.SendMessageAsync(message);
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					ChatMessages.Add(new ChatDisplayItem
					{
						SenderName = displayName,
						Content = "[图片]",
						ImageData = imageData,
						IsTeacher = false,
						IsMe = true
					});
					this.RequestScrollToBottom?.Invoke();
				});
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送截图失败", ex);
		}
	}

	[RelayCommand]
	private async Task SubmitHomeworkAsync()
	{
		if (IsSubmittingHomework)
		{
			return;
		}
		if (!HasHomeworkRequest || _homeworkDeadline <= DateTime.Now)
		{
			System.Windows.MessageBox.Show("该作业的提交时间已结束", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (string.IsNullOrWhiteSpace(HomeworkFilePath))
		{
			System.Windows.MessageBox.Show("请选择要提交的文件或文件夹", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (!_tcpClient.IsConnected)
		{
			System.Windows.MessageBox.Show("当前未连接到教师端，无法提交作业，请等待连接恢复后重试。", "未连接", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		long maxBytes = ((_homeworkMaxFileSizeMB > 0) ? ((long)_homeworkMaxFileSizeMB * 1024L * 1024) : long.MaxValue);
		IsSubmittingHomework = true;
		try
		{
			string hostName = Environment.MachineName;
			string ipAddress = NetworkHelper.GetLocalIPAddress();
			if (HomeworkCollectMode == "Folder" && Directory.Exists(HomeworkFilePath))
			{
				string[] files = Directory.GetFiles(HomeworkFilePath, "*", SearchOption.AllDirectories);
				if (files.Length == 0)
				{
					System.Windows.MessageBox.Show("选中的文件夹为空", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					return;
				}
				if (_homeworkMaxFileSizeMB > 0)
				{
					List<FileInfo> list = (from f in files
						select new FileInfo(f) into fi
						where fi.Length > maxBytes
						select fi).ToList();
					if (list.Count > 0)
					{
						string value = string.Join("\n", from fi in list.Take(5)
							select $"  {fi.Name} ({(double)fi.Length / 1024.0 / 1024.0:F1} MB)");
						System.Windows.MessageBox.Show($"以下文件超过大小限制（{_homeworkMaxFileSizeMB} MB），无法提交：\n{value}" + ((list.Count > 5) ? $"\n  …共 {list.Count} 个文件超限" : ""), "文件过大", MessageBoxButton.OK, MessageBoxImage.Exclamation);
						return;
					}
				}
				string basePath = HomeworkFilePath;
				int sent = 0;
				string[] array = files;
				foreach (string text in array)
				{
					string relativePath = Path.GetRelativePath(basePath, text);
					long fileSize = new FileInfo(text).Length;
					string progressLabel = $"[{sent + 1}/{files.Length}] {relativePath}";
					await SendHomeworkFileWithAckAsync(text, relativePath, isFolderItem: true, relativePath, hostName, ipAddress, progressLabel);
					sent++;
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						UploadHistory.Insert(0, new UploadHistoryItem
						{
							FileName = relativePath,
							HomeworkTitle = HomeworkRequestTitle,
							FileSize = fileSize,
							UploadTime = DateTime.Now,
							Success = true
						});
					});
				}
				HomeworkFilePath = string.Empty;
				HomeworkSubmitted = true;
				StatusMessage = $"作业已提交: {sent} 个文件（可重新选择文件补交）";
			}
			else if (File.Exists(HomeworkFilePath))
			{
				FileInfo fileInfo = new FileInfo(HomeworkFilePath);
				if (_homeworkMaxFileSizeMB > 0 && fileInfo.Length > maxBytes)
				{
					System.Windows.MessageBox.Show($"文件大小 {(double)fileInfo.Length / 1024.0 / 1024.0:F1} MB 超过限制（{_homeworkMaxFileSizeMB} MB），无法提交。\n请联系教师调整大小限制或换用更小的文件。", "文件过大", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					return;
				}
				string fileName = Path.GetFileName(HomeworkFilePath);
				await SendHomeworkFileWithAckAsync(HomeworkFilePath, fileName, isFolderItem: false, string.Empty, hostName, ipAddress, fileName);
				HomeworkFilePath = string.Empty;
				HomeworkSubmitted = true;
				StatusMessage = "作业已提交: " + fileName + "（可重新选择文件补交）";
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					UploadHistory.Insert(0, new UploadHistoryItem
					{
						FileName = fileName,
						HomeworkTitle = HomeworkRequestTitle,
						FileSize = fileInfo.Length,
						UploadTime = DateTime.Now,
						Success = true
					});
				});
			}
			else
			{
				System.Windows.MessageBox.Show("请选择要提交的文件", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("提交作业失败", ex);
			StatusMessage = "提交作业失败: " + ex.Message;
			System.Windows.MessageBox.Show("提交作业失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		finally
		{
			IsSubmittingHomework = false;
		}
	}

	private async Task SendHomeworkFileWithAckAsync(string filePath, string displayLabel, bool isFolderItem, string relativePath, string hostName, string ipAddress, string progressLabel)
	{
		string fileName = Path.GetFileName(filePath);
		long fileSize = new FileInfo(filePath).Length;
		string transferId = Guid.NewGuid().ToString("N").Substring(0, 16);
		TaskCompletionSource<FileSubmitAckMessage> ackTcs = new TaskCompletionSource<FileSubmitAckMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pendingFileSubmitAcks[transferId] = ackTcs;
		try
		{
			if (fileSize <= 1048576)
			{
				StatusMessage = "正在提交: " + progressLabel;
				byte[] array = await File.ReadAllBytesAsync(filePath);
				FileSubmitMessage message = new FileSubmitMessage
				{
					StudentName = StudentName,
					HostName = hostName,
					IpAddress = ipAddress,
					StudentId = _config.StudentId,
					CollectionId = _homeworkCollectionId,
					TransferId = transferId,
					FileName = fileName,
					FileSize = array.Length,
					FileData = Convert.ToBase64String(array),
					ClientId = _config.StudentId,
					IsFolderItem = isFolderItem,
					RelativePath = relativePath
				};
				await _tcpClient.SendMessageOrThrowAsync(message);
			}
			else
			{
				int totalChunks = (int)Math.Ceiling((double)fileSize / 1048576.0);
				FileSubmitStartMessage message2 = new FileSubmitStartMessage
				{
					TransferId = transferId,
					StudentName = StudentName,
					HostName = hostName,
					IpAddress = ipAddress,
					StudentId = _config.StudentId,
					CollectionId = _homeworkCollectionId,
					FileName = fileName,
					FileSize = fileSize,
					TotalChunks = totalChunks,
					ChunkSize = 1048576,
					ClientId = _config.StudentId,
					IsFolderItem = isFolderItem,
					RelativePath = relativePath
				};
				await _tcpClient.SendMessageOrThrowAsync(message2);
				byte[] buffer = new byte[1048576];
				using FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1048576, useAsync: true);
				for (int chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
				{
					int chunkOffset = 0;
					int expected;
					int num;
					for (expected = (int)Math.Min(1048576L, fileSize - (long)chunkIndex * 1048576L); chunkOffset < expected; chunkOffset += num)
					{
						num = await fs.ReadAsync(buffer.AsMemory(chunkOffset, expected - chunkOffset));
						if (num == 0)
						{
							break;
						}
					}
					if (chunkOffset != expected)
					{
						throw new IOException("读取文件分块失败（文件大小可能已变化）: " + displayLabel);
					}
					await _tcpClient.SendBinaryHomeworkChunkAsync(transferId, chunkIndex, totalChunks, buffer, 0, chunkOffset);
					int value = (int)((long)(chunkIndex + 1) * 100L / totalChunks);
					StatusMessage = $"正在提交 {progressLabel}: {value}% ({chunkIndex + 1}/{totalChunks})";
					await Task.Yield();
				}
			}
			StatusMessage = "等待教师端确认接收: " + progressLabel;
			using CancellationTokenSource ackTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(45.0));
			using (ackTimeoutCts.Token.Register(delegate
			{
				ackTcs.TrySetCanceled();
			}))
			{
				_ = 6;
				FileSubmitAckMessage fileSubmitAckMessage;
				try
				{
					fileSubmitAckMessage = await ackTcs.Task;
				}
				catch (OperationCanceledException)
				{
					throw new TimeoutException("等待教师端确认超时: " + displayLabel);
				}
				if (!fileSubmitAckMessage.Success)
				{
					throw new InvalidOperationException(string.IsNullOrWhiteSpace(fileSubmitAckMessage.Message) ? "教师端保存失败" : fileSubmitAckMessage.Message);
				}
			}
		}
		finally
		{
			_pendingFileSubmitAcks.TryRemove(transferId, out TaskCompletionSource<FileSubmitAckMessage> _);
		}
	}

	private void UpdateHomeworkDeadline()
	{
		if (_homeworkDeadlineTimer == null)
		{
			_homeworkDeadlineTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.0)
			};
		}
		_homeworkDeadlineTimer.Tick -= HomeworkDeadlineTimer_Tick;
		_homeworkDeadlineTimer.Tick += HomeworkDeadlineTimer_Tick;
		_homeworkDeadlineTimer.Start();
		RefreshHomeworkDeadlineState();
	}

	private void HomeworkDeadlineTimer_Tick(object? sender, EventArgs e)
	{
		RefreshHomeworkDeadlineState();
	}

	private void RefreshHomeworkDeadlineState()
	{
		TimeSpan timeSpan = _homeworkDeadline - DateTime.Now;
		if (timeSpan <= TimeSpan.Zero)
		{
			_homeworkDeadlineTimer?.Stop();
			HasHomeworkRequest = false;
			HomeworkDeadlineText = "提交时间已结束";
			OnPropertyChanged("CanSubmitHomework");
		}
		else
		{
			HomeworkDeadlineText = $"剩余 {Math.Max(0, (int)timeSpan.TotalMinutes)} 分 {timeSpan.Seconds:D2} 秒";
			OnPropertyChanged("CanSubmitHomework");
		}
	}

	[RelayCommand]
	private void CloseRandomCall()
	{
		ShowRandomCall = false;
	}

	[RelayCommand]
	private async Task JoinGroupAsync(string groupName)
	{
		if (!IsConnected || string.IsNullOrWhiteSpace(groupName))
		{
			return;
		}
		try
		{
			GroupJoinRequestMessage message = new GroupJoinRequestMessage
			{
				StudentName = StudentName,
				GroupName = groupName,
				ClientId = _config.StudentId
			};
			await _tcpClient.SendMessageAsync(message);
			StatusMessage = "已申请加入分组: " + groupName;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("申请加入分组失败", ex);
		}
	}

	public bool CanClose()
	{
		if (_isExitApproved)
		{
			return true;
		}
		if (IsClassInSession)
		{
			System.Windows.MessageBox.Show("课堂进行中，无法直接退出。\n请使用[申请退出]功能向教师提出退出申请。", "无法退出", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		if (_config.RequireTeacherApprovalForExit && IsConnected)
		{
			System.Windows.MessageBox.Show("请使用[申请退出]功能。退出需要教师批准。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return false;
		}
		return true;
	}

	private void DoExit()
	{
		SimpleLogger.Info("[审计] 学生端正常退出");
		SendBehaviorLog("离线", "学生端正常退出");
		GuardianNotifier.NotifyGracefulExit();
		Dispose();
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			System.Windows.Application.Current?.Shutdown();
		});
	}

	private void ResetNetFilterMode()
	{
		NetworkControlService networkControlService = _networkControlService;
		if (networkControlService != null && networkControlService.IsEnabled)
		{
			_networkControlService.RestoreFilterMode();
		}
		else
		{
			_kernelDriver.SetNetFilterMode(0);
		}
	}

	public void SendDebugLog(string content, string level = "INFO", string source = "Student")
	{
		if (!IsConnected || !_isTeacherDebugModeEnabled)
		{
			return;
		}
		try
		{
			DebugLogMessage message = new DebugLogMessage
			{
				ClientId = _config.StudentId,
				Level = level,
				Content = content,
				Source = source,
				Timestamp = DateTime.Now
			};
			_tcpClient.SendMessageAsync(message);
			SimpleLogger.Info("[DebugLog] " + content);
		}
		catch
		{
		}
	}

	public void ToggleDebugMonitorWindow(bool show)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (show)
			{
				if (_debugMonitorWindow == null)
				{
					_debugMonitorWindow = new DebugMonitorWindow(this);
				}
				_debugMonitorWindow.Show();
				_debugMonitorWindow.Activate();
			}
			else
			{
				_debugMonitorWindow?.Hide();
			}
		});
	}

	public void Dispose()
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			try
			{
				_debugMonitorWindow?.Close();
			}
			catch
			{
			}
		});
		_processBlacklistTimer?.Dispose();
		_studentIdCheckTimer?.Dispose();
		_idleCheckTimer?.Dispose();
		_leaveTimer?.Dispose();
		NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
		NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
		_networkDiscoveryDebounceTimer?.Dispose();
		_clusterDirectConnectFallbackTimer?.Dispose();
		_igmpKeepAlive.Dispose();
		_p2pListener?.Stop();
		_forbiddenWordService.Stop();
		_networkEnforcement.Dispose();
		_networkControlService?.Dispose();
		try
		{
			_networkManage.RestoreGateway();
		}
		catch
		{
		}
		_networkManage.Dispose();
		_keyboardHook.Dispose();
		_heartbeatService.Dispose();
		_tcpClient.Dispose();
		_discoveryClient.Dispose();
	}

	private static string? NormalizeStudentName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		string text = name.Trim();
		if (!(text == "未设置"))
		{
			return text;
		}
		return null;
	}

	private static string BuildBroadcastStatusMessage(bool isStudentDemo, string? presenterName, bool isControlBroadcast = false)
	{
		if (!isStudentDemo)
		{
			return "教师正在广播屏幕...";
		}
		string text = NormalizeStudentName(presenterName);
		if (isControlBroadcast)
		{
			if (!string.IsNullOrEmpty(text))
			{
				return "正在收看 " + text + " 的控屏转播 (教师操控)...";
			}
			return "正在收看控屏转播 (教师操控)...";
		}
		if (!string.IsNullOrEmpty(text))
		{
			return "正在观看 " + text + " 的屏幕演示...";
		}
		return "正在观看学生演示...";
	}

	private void ExitBroadcastModeSafely(string reason)
	{
		if (!_isBroadcastActive && (_broadcastWindow == null || !_broadcastWindow.IsVisible))
		{
			return;
		}
		SendDebugLog("[BroadcastStop] 开始安全退出广播: reason=" + reason, "INFO", "MainViewModel");
		_broadcastDriverCts?.Cancel();
		_broadcastDriverCts = null;
		_broadcastStatusFallbackCts?.Cancel();
		_broadcastStatusFallbackCts = null;
		try
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				try
				{
					_broadcastWindow?.HidePauseOverlay();
					_broadcastWindow?.Deactivate();
					_broadcastWindow?.StopRecordingIfActive();
					_broadcastWindow?.ResetYieldState();
					_broadcastWindow?.StopNativeReceiver();
					_broadcastWindow?.ResetTcpFallbackState();
					_broadcastWindow?.SetDemoInfo(isStudentDemo: false, null);
					_broadcastWindow?.Hide();
					BroadcastViewWindow.RestoreAllWindows();
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("广播停止隐藏窗口异常 (" + reason + ")", ex2);
				}
				_isBroadcastActive = false;
				_isBroadcastWindowMode = false;
				ResetAppliedWindowModeState();
				try
				{
					UpdateKeyboardHookState();
					_inputControl.ExitFullBlockMode();
					_inputControl.SetTaskManagerDisabled(disabled: false);
					_inputControl.ForceUnblockInput();
				}
				catch (Exception ex3)
				{
					SimpleLogger.Error("释放键盘与输入控制异常 (" + reason + ")", ex3);
				}
				_secureDesktopMonitor.IsBlockingActive = false;
				_heartbeatService.IsBroadcasting = false;
				_heartbeatService.BroadcastEndTime = DateTime.Now;
				_heartbeatService.ActivityMonitor?.ResetActivityCounters();
				this.BroadcastModeChanged?.Invoke(obj: false);
				StatusMessage = "屏幕广播已结束";
				SendDebugLog("[BroadcastStop] 广播退出完成 (" + reason + ")", "INFO", "MainViewModel");
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("ExitBroadcastModeSafely Dispatcher调度异常 (" + reason + ")", ex);
		}
		finally
		{
			Task.Run(delegate
			{
				try
				{
					_kbdBlockRenewalTimer?.Dispose();
					_kbdBlockRenewalTimer = null;
					_kernelDriver.SetBlockAllKeys(block: false);
					ResetNetFilterMode();
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("内核驱动清理异常 (" + reason + ")", ex2);
				}
			});
		}
	}

	private void OnBroadcastQualityChangeRequested(double scale, int quality)
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			BroadcastQualityRequestMessage message = new BroadcastQualityRequestMessage
			{
				ClientId = _config.StudentId,
				RequestedScale = scale,
				RequestedQuality = quality
			};
			_tcpClient.SendMessageAsync(message);
			SimpleLogger.Info($"已请求调整广播画质: Scale={scale}, Quality={quality}");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("请求调整广播画质失败", ex);
		}
	}

	private void OnBroadcastKeyframeRequested(string reason)
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			ScreenBroadcastKeyframeRequestMessage message = new ScreenBroadcastKeyframeRequestMessage
			{
				ClientId = _config.StudentId,
				Reason = reason
			};
			_tcpClient.SendMessageAsync(message);
			SimpleLogger.Info("已向教师端发送广播丢包关键帧自愈请求: " + reason);
			SendDebugLog("\ud83d\udd04 [广播丢包自愈] 收到丢包，请求教师端强制下发关键帧: " + reason, "INFO", "ScreenBroadcast");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送广播关键帧请求失败", ex);
		}
	}

	private void OnBroadcastTcpFallbackRequested(string reason)
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			ScreenBroadcastTcpFallbackRequestMessage message = new ScreenBroadcastTcpFallbackRequestMessage
			{
				ClientId = _config.StudentId,
				Enable = true,
				Reason = reason
			};
			_tcpClient.SendMessageAsync(message);
			SimpleLogger.Warn("已向教师端发送广播 TCP 单播推流兜底请求: " + reason);
			SendDebugLog("⚠\ufe0f [广播链路切换] 组播受阻/严重卡顿，已申请切换为【TCP 单播推流】: " + reason, "WARN", "ScreenBroadcast");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送广播 TCP 兜底请求失败", ex);
		}
	}

	private void SendBehaviorLog(string action, string detail, string severity = "Normal")
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			BehaviorLogMessage message = new BehaviorLogMessage
			{
				StudentName = StudentName,
				Action = action,
				Detail = detail,
				Severity = severity,
				ClientId = _config.StudentId
			};
			_tcpClient.SendMessageAsync(message);
			SimpleLogger.Info("[行为] " + action + ": " + detail);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送行为日志失败", ex);
		}
	}

	private void ShowToast(string title, string message, string icon, int tabIndex)
	{
		ToastNotificationWindow toastNotificationWindow = new ToastNotificationWindow(title, message, icon);
		toastNotificationWindow.OnClicked = delegate
		{
			this.ToastClickedTabIndex?.Invoke(tabIndex);
		};
		toastNotificationWindow.ShowManaged();
	}

	private void ShowNoticeToast(string title, string message, string icon, int tabIndex, int dismissDelay = 60)
	{
		ToastNotificationWindow toastNotificationWindow = new ToastNotificationWindow(title, message, icon, isTopRight: true, dismissDelay);
		toastNotificationWindow.OnClicked = delegate
		{
			this.ToastClickedTabIndex?.Invoke(tabIndex);
		};
		toastNotificationWindow.ShowManaged();
	}

	[RelayCommand]
	private void MarkAllNotificationsRead()
	{
		foreach (StudentNotification notification in Notifications)
		{
			notification.IsRead = true;
		}
		UnreadNotificationCount = 0;
	}

	private void AddNotification(StudentNotification item)
	{
		Notifications.Insert(0, item);
		UnreadNotificationCount = Notifications.Count((StudentNotification n) => !n.IsRead);
	}

	[RelayCommand]
	public void ClickNotification(StudentNotification? item)
	{
		if (item != null)
		{
			item.IsRead = true;
			UnreadNotificationCount = Notifications.Count((StudentNotification n) => !n.IsRead);
			if (item.TargetTabIndex >= 0)
			{
				this.ToastClickedTabIndex?.Invoke(item.TargetTabIndex);
			}
		}
	}

	private string ReadRegistryStudentId()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Huawei\\Secospace Agent\\Config");
			if (registryKey != null)
			{
				return (registryKey.GetValue("CurrentIBMUser") as string)?.Trim() ?? string.Empty;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("读取注册表学号失败", ex);
		}
		return string.Empty;
	}

	private void CheckAndReportStudentId(object? state)
	{
		ReportStudentId(force: false);
	}

	private void ExitClassSession()
	{
		IsClassInSession = false;
		ClassStatus = "课堂已结束";
		_heartbeatService.ClassStartTime = null;
		StatusMessage = "课堂已结束";
		if (IsOnLeave)
		{
			_leaveTimer?.Dispose();
			_leaveTimer = null;
			StatusMessage = $"课堂已结束，请假已暂停（剩余 {LeaveRemainingSeconds / 60}分{LeaveRemainingSeconds % 60}秒）";
		}
		IsBlackScreen = false;
		IsSilenced = false;
		IsHandRaised = false;
		UpdateHeartbeatStatus();
		UpdateKeyboardHookState();
		_blockedProcesses.Clear();
		_processBlacklistTimer?.Dispose();
		_processBlacklistTimer = null;
		_silenceEnforcementTimer?.Dispose();
		_silenceEnforcementTimer = null;
		_inputControl.ExitFullBlockMode();
		_inputControl.SetTaskManagerDisabled(disabled: false);
		_kbdBlockRenewalTimer?.Dispose();
		_kbdBlockRenewalTimer = null;
		_kernelDriver.SetBlockAllKeys(block: false);
		_kernelDriver.SetNetFilterMode(0);
		_networkControlService?.ApplyConfig(enabled: false, isWhitelistMode: false, new List<string>());
		this.BlackScreenCancelled?.Invoke();
		this.UnlockScreenRequested?.Invoke();
		HtmlQuizWindow.CloseAll();
	}

	private async Task ApplyWindowModePolicyAsync()
	{
		await _windowModeApplyLock.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (_desiredWindowMode == 1)
			{
				_inputControl.ApplyWindowBroadcastPolicy();
				_kbdBlockRenewalTimer?.Dispose();
				_kbdBlockRenewalTimer = null;
				_kernelDriver.SetBlockAllKeys(block: false);
				ResetNetFilterMode();
				return;
			}
			_inputControl.ApplyFullBlockPolicy();
			_kernelDriver.SetBlockAllKeys(block: true);
			_kernelDriver.SetNetFilterMode(2);
			_kbdBlockRenewalTimer?.Dispose();
			_kbdBlockRenewalTimer = new System.Threading.Timer(delegate
			{
				try
				{
					_kernelDriver.SetBlockAllKeys(block: true);
				}
				catch
				{
				}
			}, null, 30000, 30000);
		}
		catch (Exception ex)
		{
			SendDebugLog("[WindowMode] 后台策略应用失败: " + ex.Message, "WARN", "MainViewModel");
		}
		finally
		{
			_windowModeApplyLock.Release();
		}
	}

	private void UpdateKeyboardHookState()
	{
		bool flag = (_isBroadcastActive && !_isBroadcastWindowMode) || _isShutdownPaused;
		if (flag || IsLocked || IsBlackScreen)
		{
			_keyboardHook.BlockAllKeys = flag;
			_keyboardHook.Enable();
		}
		else
		{
			_keyboardHook.BlockAllKeys = false;
			_keyboardHook.Disable();
		}
	}

	private async Task ReportStudentId(bool force)
	{
		if (!IsConnected)
		{
			return;
		}
		try
		{
			string registryId = ReadRegistryStudentId();
			if (!string.IsNullOrEmpty(registryId) && (force || registryId != _lastReportedRegistryId))
			{
				_lastReportedRegistryId = registryId;
				StudentIdReportMessage message = new StudentIdReportMessage
				{
					ClientId = _config.StudentId,
					RegistryStudentId = registryId,
					CurrentName = StudentName
				};
				await _tcpClient.SendMessageAsync(message);
				SimpleLogger.Info("上报学号: " + registryId);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("检查/上报学号失败", ex);
		}
	}

	public void SendRollCallCollectSubmit(int num)
	{
		RollCallCollectSubmitMessage message = new RollCallCollectSubmitMessage
		{
			StudentNumber = _config.StudentId,
			StudentName = _config.StudentName,
			RollCallNumber = num
		};
		_tcpClient.SendMessageAsync(message);
		SimpleLogger.Info($"向教师端上报填写的点名号: {num}");
	}

	private void UpdateHeartbeatStatus()
	{
		if (IsLocked)
		{
			_heartbeatService.CurrentStatus = ClientStatus.Locked;
		}
		else if (IsBlackScreen)
		{
			_heartbeatService.CurrentStatus = ClientStatus.BlackScreen;
		}
		else if (IsSilenced)
		{
			_heartbeatService.CurrentStatus = ClientStatus.Silenced;
		}
		else if (IsHandRaised)
		{
			_heartbeatService.CurrentStatus = ClientStatus.HandRaised;
		}
		else
		{
			_heartbeatService.CurrentStatus = ((!IsClassInSession) ? ClientStatus.Online : ClientStatus.InClass);
		}
	}

	private void UpdateTeacherConnectedMutex(bool connected)
	{
		try
		{
			if (connected)
			{
				if (_teacherConnectedMutex == null)
				{
					_teacherConnectedMutex = new Mutex(initiallyOwned: true, "Global\\ScreenControl_TeacherConnected", out var _);
				}
			}
			else
			{
				_teacherConnectedMutex?.Dispose();
				_teacherConnectedMutex = null;
			}
		}
		catch
		{
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStudentIdChanged(string value)
	{
		UpdateScoreHistoryAvailability();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnPendingChatImageChanged(BitmapSource? value)
	{
		OnPropertyChanged("HasPendingChatImage");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsLeaveRequestAllowedChanged(bool value)
	{
		OnPropertyChanged("CanSubmitLeave");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnLeaveTypeIndexChanged(int value)
	{
		switch (value)
		{
		case 0:
			LeaveDurationMinutes = 10;
			break;
		case 1:
		case 2:
			LeaveDurationMinutes = LeavePeriods * 40;
			break;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnLeavePeriodsChanged(int value)
	{
		if (LeaveTypeIndex == 1 || LeaveTypeIndex == 2)
		{
			LeaveDurationMinutes = value * 40;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsLeavePendingChanged(bool value)
	{
		OnPropertyChanged("CanSubmitLeave");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnLeaveRemainingSecondsChanged(int value)
	{
		OnPropertyChanged("LeaveCountdownText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsOnLeaveChanged(bool value)
	{
		OnPropertyChanged("CanSubmitLeave");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHasHomeworkRequestChanged(bool value)
	{
		OnPropertyChanged("CanSubmitHomework");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsSubmittingHomeworkChanged(bool value)
	{
		OnPropertyChanged("CanSubmitHomework");
	}
}
