using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClosedXML.Excel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shared.Enums;
using Shared.Interop;
using Shared.Models;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;
using TeacherApp.Views;
using VMProtect;

namespace TeacherApp.ViewModels;

public class MainViewModel : ObservableObject, IDisposable
{
	private class AttentionCheckSession
	{
		public string CheckId { get; set; } = string.Empty;

		public HashSet<string> TargetClientIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string> RespondedClientIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public int TimeoutSeconds { get; set; } = 15;

		public int RewardPoints { get; set; } = 1;

		public int PenaltyPoints { get; set; } = 1;

		public int SucceededCount { get; set; }

		public int ReportedTimeoutCount { get; set; }

		public CancellationTokenSource Cts { get; set; } = new CancellationTokenSource();
	}

	private sealed class HomeworkUploadSession
	{
		public required string ClientId { get; init; }

		public required string TransferId { get; init; }

		public required string DisplayName { get; init; }

		public required string FileName { get; init; }

		public required long FileSize { get; init; }

		public required int TotalChunks { get; init; }

		public required int ChunkSize { get; init; }

		public required string FinalPath { get; init; }

		public required string TempPath { get; init; }

		public required FileStream Stream { get; init; }

		public HashSet<int> ReceivedChunks { get; } = new HashSet<int>();

		public object SyncLock { get; } = new object();

		public bool IsCompleted { get; set; }
	}

	private class ActiveQuizSaveDto
	{
		public string QuizId { get; set; } = string.Empty;

		public string Title { get; set; } = string.Empty;

		public DateTime SentTime { get; set; }

		public string TargetDescription { get; set; } = string.Empty;

		public List<string> TargetClientIds { get; set; } = new List<string>();

		public string HtmlContent { get; set; } = string.Empty;

		public string Url { get; set; } = string.Empty;

		public bool AntiCheat { get; set; }

		public bool EnableLeaderboard { get; set; }

		public bool AutoApproveEnabled { get; set; } = true;

		public int AutoApproveScoreThreshold { get; set; } = 100;

		public bool IsExamMode { get; set; }

		public bool IsActive { get; set; }
	}

	private class QuizSubmissionSaveDto
	{
		public string ClientId { get; set; } = string.Empty;

		public string StudentId { get; set; } = string.Empty;

		public string StudentName { get; set; } = string.Empty;

		public string MachineName { get; set; } = string.Empty;

		public string QuizId { get; set; } = string.Empty;

		public string WindowTitle { get; set; } = string.Empty;

		public DateTime SubmitTime { get; set; }

		public QuizSubmissionStatus Status { get; set; }

		public string RejectReason { get; set; } = string.Empty;

		public int Score { get; set; } = -1;

		public bool IsAutoApproved { get; set; }
	}

	private class QuizBoardSaveDto
	{
		public string QuizId { get; set; } = string.Empty;

		public string Title { get; set; } = string.Empty;

		public List<QuizBoardEntryDto> Entries { get; set; } = new List<QuizBoardEntryDto>();
	}

	private class QuizBoardEntryDto
	{
		public string ClientId { get; set; } = string.Empty;

		public string StudentId { get; set; } = string.Empty;

		public string StudentName { get; set; } = string.Empty;

		public string MachineName { get; set; } = string.Empty;

		public int Current { get; set; }

		public int Total { get; set; }

		public int CorrectCount { get; set; }

		public int Score { get; set; }

		public long ElapsedMs { get; set; }

		public bool IsFinished { get; set; }

		public string Grade { get; set; } = string.Empty;

		public bool IsSuspicious { get; set; }

		public int Rank { get; set; }

		public int AnsweredCount { get; set; }

		public List<QuizQuestionRecord> Records { get; set; } = new List<QuizQuestionRecord>();
	}

	[ObservableProperty]
	private ObservableCollection<WindowItem> _broadcastWindows = new ObservableCollection<WindowItem>();

	[ObservableProperty]
	private WindowItem? _selectedBroadcastWindow;

	[ObservableProperty]
	private string _currentBroadcastWindowTitle = "全屏广播";

	[ObservableProperty]
	private ObservableCollection<BroadcastAppGroup> _pinnedGroups = new ObservableCollection<BroadcastAppGroup>();

	[ObservableProperty]
	private ObservableCollection<WindowItem> _otherBroadcastWindows = new ObservableCollection<WindowItem>();

	[ObservableProperty]
	private bool _isMaintenanceModeEnabled;

	private static readonly int[] DisconnectShutdownTiers = new int[4] { 10, 5, 3, 1 };

	private bool _disconnectShutdownEnabled;

	private readonly TeacherConfig _config;

	private readonly UdpDiscoveryService _discoveryService;

	private readonly TcpTeacherServer _tcpServer;

	private readonly AuditService _auditService;

	private readonly ScreenBroadcastService _broadcastService;

	private readonly ConcurrentDictionary<string, DateTime> _lastStopCompensationTime = new ConcurrentDictionary<string, DateTime>();

	private readonly ScreenRecordingService _recordingService;

	private volatile bool _isDisposed;

	private readonly ScoreRegistry _scoreRegistry = new ScoreRegistry();

	private readonly ConcurrentDictionary<string, int> _violationSnapshotQuota = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly HttpClient _httpClient = new HttpClient();

	private readonly BroadcastChatHistoryService _chatHistoryService = new BroadcastChatHistoryService();

	private readonly LeaveHistoryService _leaveHistoryService = new LeaveHistoryService();

	private readonly StudentPhotoService _studentPhotoService = new StudentPhotoService();

	[ObservableProperty]
	private bool _showAvatarInsteadOfScreen;

	[ObservableProperty]
	[NotifyPropertyChangedFor("IsStrictClassroomMode")]
	private string _classroomMode = "lenient";

	[ObservableProperty]
	[NotifyPropertyChangedFor("FallbackButtonText")]
	[NotifyPropertyChangedFor("FallbackButtonBackground")]
	[NotifyPropertyChangedFor("FallbackButtonBorder")]
	[NotifyPropertyChangedFor("FallbackButtonForeground")]
	private bool _isFallbackActive;

	[ObservableProperty]
	private DateTime _classStartTime = DateTime.MinValue;

	private bool _isInternalModeChange;

	[ObservableProperty]
	private bool _isZhxgLoggedIn;

	[ObservableProperty]
	private bool _isStudentDemoActive;

	[ObservableProperty]
	private bool _isControlBroadcasting;

	[ObservableProperty]
	private string _studentDemoStatusText = "";

	[ObservableProperty]
	private string? _currentDemoStudentId;

	private string _currentDemoPresenterName = string.Empty;

	private System.Threading.Timer? _heartbeatCheckTimer;

	private System.Threading.Timer? _screenMonitorTimer;

	private readonly Random _random = new Random();

	private bool _wasMonitoringBeforeBroadcast;

	private InspectionNoticeService? _inspectionService;

	[ObservableProperty]
	private bool _inspectionConnected;

	[ObservableProperty]
	[NotifyPropertyChangedFor("HasRoomId")]
	private string _detectedRoomId = string.Empty;

	[ObservableProperty]
	private bool _hasUnreadInspection;

	private readonly ConcurrentDictionary<string, string> _pendingStudentIdQueries = new ConcurrentDictionary<string, string>();

	private System.Threading.Timer? _batchQueryTimer;

	private System.Threading.Timer? _studentIdPeriodicRefreshTimer;

	private string? _autoFilledFromEmployeeId;

	private System.Threading.Timer? _registryPollTimer;

	[ObservableProperty]
	private bool _isTeacherNameResolved;

	[ObservableProperty]
	[NotifyPropertyChangedFor("InspectionNoticeIcon", new string[] { "InspectionNoticeToolTip" })]
	private bool _isMuteInspectionNotice;

	private DateTime _lastSentNoticeTime = DateTime.MinValue;

	[ObservableProperty]
	[NotifyPropertyChangedFor("CanCancelInspectionNotice", new string[] { "InspectionNoticeToolTip" })]
	private string _lastSentNoticeRoomId = string.Empty;

	private System.Threading.Timer? _snapshotTimer;

	private const int SnapshotIntervalMs = 600000;

	private DateTime _nextSnapshotTime = DateTime.MinValue;

	private DispatcherTimer? _countdownTimer;

	private readonly ConcurrentDictionary<string, TaskCompletionSource<DiagnosticResponseMessage>> _pendingDiagnostics = new ConcurrentDictionary<string, TaskCompletionSource<DiagnosticResponseMessage>>();

	[ObservableProperty]
	private ObservableCollection<DeviceInfo> _devices = new ObservableCollection<DeviceInfo>();

	private readonly CollectionViewSource _loggedInDevicesCvs = new CollectionViewSource();

	private readonly CollectionViewSource _unloggedDevicesCvs = new CollectionViewSource();

	private int _openDeviceContextMenuCount;

	private bool _pendingSortWhileMenuOpen;

	private bool _pendingLoginGroupRefreshWhileMenuOpen;

	[ObservableProperty]
	private ObservableCollection<SeatMapRow> _seatMapRows = new ObservableCollection<SeatMapRow>();

	[ObservableProperty]
	[NotifyPropertyChangedFor("UnassignedSeatDeviceCount")]
	private ObservableCollection<DeviceInfo> _unassignedSeatDevices = new ObservableCollection<DeviceInfo>();

	[ObservableProperty]
	private DeviceInfo? _selectedDevice;

	[ObservableProperty]
	private string _noticeTitle = string.Empty;

	[ObservableProperty]
	private string _noticeContent = string.Empty;

	[ObservableProperty]
	private int _noticeDismissDelay = 60;

	[ObservableProperty]
	private string _openUrlText = string.Empty;

	[ObservableProperty]
	private string _openAppPath = string.Empty;

	[ObservableProperty]
	private string _teacherId = string.Empty;

	[ObservableProperty]
	private string _teacherName = "教师";

	[ObservableProperty]
	private string _courseName = "默认课程";

	[ObservableProperty]
	private bool _isClassInSession;

	[ObservableProperty]
	private string _statusText = "就绪";

	[ObservableProperty]
	private string _serverIp = string.Empty;

	[ObservableProperty]
	private int _onlineCount;

	[ObservableProperty]
	private ObservableCollection<AuditLogEntry> _auditLogs = new ObservableCollection<AuditLogEntry>();

	[ObservableProperty]
	private string _lockScreenDisplayText = "当前为课堂锁定状态，请等待教师解除";

	[ObservableProperty]
	private bool _isMonitoring;

	[ObservableProperty]
	private int _monitorInterval = 10;

	[ObservableProperty]
	private bool _isBroadcasting;

	[ObservableProperty]
	private bool _isBroadcastWindowMode;

	[ObservableProperty]
	private BroadcastWindowLayoutMode _broadcastLayoutMode;

	[ObservableProperty]
	private bool _isBroadcastWindowFixedPosition;

	[ObservableProperty]
	private Rect? _customBroadcastWindowRect;

	[ObservableProperty]
	private bool _isBroadcastWindowPaused;

	[ObservableProperty]
	private bool _isWindowCaptureBroadcast;

	[ObservableProperty]
	private bool _isRegionBroadcast;

	[ObservableProperty]
	private Rectangle? _regionCropRect;

	private BroadcastDisplayMode _broadcastDisplayMode;

	[ObservableProperty]
	private bool _isMouseFocusLocked;

	private bool _isBroadcastFixedSize = true;

	[ObservableProperty]
	private bool _allowStudentBroadcastRecord = true;

	[ObservableProperty]
	private bool _allowStudentBroadcastYield = true;

	[ObservableProperty]
	private bool _allowStudentWindowAdjust;

	private int _isTogglingWindowMode;

	private int _isSwitchingDisplayMode;

	[ObservableProperty]
	private bool _hasSelectedStudents;

	[ObservableProperty]
	private bool _hasSelectedOnlineDevices;

	[ObservableProperty]
	private bool _hasSelectedOfflineDevices;

	[ObservableProperty]
	private string _selectedCountText = "默认所有人";

	[ObservableProperty]
	private int _broadcastFrameRate = 30;

	[ObservableProperty]
	private int _broadcastBitrateKbps = 4000;

	[ObservableProperty]
	private int _broadcastCrf = 23;

	[ObservableProperty]
	private bool _broadcastUseCrf = true;

	[ObservableProperty]
	private int _broadcastCaptureMode;

	[ObservableProperty]
	private int _broadcastEncoderType;

	[ObservableProperty]
	private int _broadcastEncoderPreset = 2;

	private readonly ConcurrentDictionary<string, DateTime> _lastBroadcastStartSentTimes = new ConcurrentDictionary<string, DateTime>();

	private DateTime _lastRemoteKeyframeRequestTime = DateTime.MinValue;

	[ObservableProperty]
	private int _broadcastKeyframeInterval = 30;

	[ObservableProperty]
	private int _broadcastMonitorIndex;

	[ObservableProperty]
	private int _broadcastFocusWidth = 1280;

	[ObservableProperty]
	private int _broadcastFocusHeight = 720;

	[ObservableProperty]
	private int _broadcastFocusPercent = 70;

	[ObservableProperty]
	private string _activeFocusPreset = "70%";

	private const int SM_CXSCREEN = 0;

	private const int SM_CYSCREEN = 1;

	[ObservableProperty]
	private int _broadcastNetworkMode = 1;

	[ObservableProperty]
	private string _broadcastTargetAddress = "225.42.42.1";

	[ObservableProperty]
	private int _tcpFallbackJpegQuality = 65;

	[ObservableProperty]
	private bool _enableBroadcastAttentionCheck;

	[ObservableProperty]
	private int _broadcastAttentionCheckMinMinutes = 8;

	[ObservableProperty]
	private int _broadcastAttentionCheckMaxMinutes = 14;

	[ObservableProperty]
	private int _broadcastAttentionCheckTimeoutSeconds = 15;

	[ObservableProperty]
	private int _broadcastAttentionCheckRewardPoints = 2;

	[ObservableProperty]
	private int _broadcastAttentionCheckPenaltyPoints = 3;

	[ObservableProperty]
	private bool _enableExamAttentionCheck = true;

	[ObservableProperty]
	private int _examAttentionCheckIdleMinutes = 5;

	[ObservableProperty]
	private int _examAttentionCheckHighTrustMinutes = 15;

	[ObservableProperty]
	private int _examAttentionCheckTimeoutSeconds = 30;

	[ObservableProperty]
	private int _examAttentionCheckPenaltyPoints = 3;

	[ObservableProperty]
	private int _examAttentionCheckRewardPoints = 2;

	private System.Threading.Timer? _broadcastAttentionCheckTimer;

	private AttentionCheckSession? _activeAttentionCheckSession;

	private readonly object _attentionCheckLock = new object();

	private HashSet<string> _attentionBroadcastTargetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	[ObservableProperty]
	private string _activeBroadcastPreset = "medium";

	[ObservableProperty]
	private int _broadcastFocusEdgeThreshold = 100;

	[ObservableProperty]
	private bool _showMouseFocusOverlay = true;

	[ObservableProperty]
	private string _viewMode = "list";

	[ObservableProperty]
	private double _seatMapZoomRatio = 1.0;

	[ObservableProperty]
	private string _studentLabelMode = "name";

	[ObservableProperty]
	private bool _isDebugMode;

	[ObservableProperty]
	private bool _isWriteDebugLog;

	[ObservableProperty]
	private bool _isLoggingEnabled;

	[ObservableProperty]
	private bool _monitorStudentIdle;

	[ObservableProperty]
	private bool _notifyStudentScore;

	[ObservableProperty]
	private int _remoteControlRefreshSetting = 80;

	[ObservableProperty]
	private int _remoteControlQualitySetting = 60;

	[ObservableProperty]
	private string _processBlacklistText = string.Empty;

	[ObservableProperty]
	private bool _enableScheme1 = true;

	[ObservableProperty]
	private bool _enableScheme2 = true;

	[ObservableProperty]
	private bool _enableScheme3 = true;

	[ObservableProperty]
	private bool _enableScheme9;

	[ObservableProperty]
	private bool _enableScheme10;

	[ObservableProperty]
	private bool _enableSchemeABCCombined = true;

	[ObservableProperty]
	private int _schemeACoverageThreshold = 50;

	[ObservableProperty]
	private int _schemeAMouseRangeThreshold = 100;

	[ObservableProperty]
	private int _schemeBRhythmThreshold = 50;

	[ObservableProperty]
	private int _schemeBFewKeysThreshold = 5;

	[ObservableProperty]
	private bool _schemeBFewKeysCombineMouse = true;

	[ObservableProperty]
	private int _schemeBFewKeysMouseThreshold = 5;

	[ObservableProperty]
	private float _schemeBSameKeyRatio = 0.9f;

	[ObservableProperty]
	private double _schemeBLongHoldMs = 2000.0;

	[ObservableProperty]
	private int _schemeCSwitchThreshold = 5;

	[ObservableProperty]
	private int _schemeCSwitchMinThreshold = 1;

	[ObservableProperty]
	private string _idleExcludeApps = string.Empty;

	[ObservableProperty]
	private string _idleOnlyApps = string.Empty;

	[ObservableProperty]
	private int _idlePenaltyDelayMinutes = 8;

	[ObservableProperty]
	private int _idlePenaltyPoints = 5;

	[ObservableProperty]
	private int _idlePenaltyIntervalMinutes = 5;

	[ObservableProperty]
	private bool _enableIdleActiveTimeWindow = true;

	[ObservableProperty]
	private string _idleActiveTimeRanges = "08:10-12:00, 13:00-16:30";

	[ObservableProperty]
	private bool _enableIdleBreakTimeSkip = true;

	[ObservableProperty]
	private string _idleBreakTimeRanges = "10:10-10:40, 15:00-15:10";

	[ObservableProperty]
	private int _activeRewardMinutes = 5;

	[ObservableProperty]
	private int _activeRewardPoints = 2;

	[ObservableProperty]
	private int _schemeIDeductPoints = 2;

	[ObservableProperty]
	private int _schemeICooldownMinutes = 10;

	[ObservableProperty]
	private bool _enableImmediateDeductOnABCCombined;

	[ObservableProperty]
	private bool _pauseIdlePenaltyWhileScriptSuspected = true;

	[ObservableProperty]
	private bool _enableScheme4 = true;

	[ObservableProperty]
	private float _injectedInputRatioThreshold = 0.8f;

	[ObservableProperty]
	private float _toggleKeyRatioThreshold = 0.5f;

	[ObservableProperty]
	private double _eventIntervalCVThreshold = 0.1;

	[ObservableProperty]
	private string _extraSuspiciousProcesses = string.Empty;

	[ObservableProperty]
	private bool _enableClickFrequencyDetection = true;

	[ObservableProperty]
	private int _clickFrequency20SecThreshold = 60;

	[ObservableProperty]
	private int _peakClicksPerSecondThreshold = 6;

	[ObservableProperty]
	private int _clickFrequency5SecThreshold = 15;

	[ObservableProperty]
	private int _clickFrequencyWarningBufferSeconds = 10;

	[ObservableProperty]
	private string _idleDetectMode = "lenient";

	[ObservableProperty]
	private bool _enableScheme6 = true;

	[ObservableProperty]
	private int _windowStaleThresholdSeconds = 600;

	[ObservableProperty]
	private int _windowStaleCoverageMaxPct = 2;

	[ObservableProperty]
	private bool _enableScheme7 = true;

	[ObservableProperty]
	private double _windowCyclingCVThreshold = 0.15;

	[ObservableProperty]
	private bool _enableScheme8 = true;

	[ObservableProperty]
	private int _screenFreezeThresholdSeconds = 300;

	[ObservableProperty]
	private int _alertIdleThresholdSeconds = 180;

	[ObservableProperty]
	private int _alertMinOpsCount = 10;

	[ObservableProperty]
	private int _alertMinWindowSwitches = 1;

	[ObservableProperty]
	private bool _showAlertSettingsPanel;

	[ObservableProperty]
	private int _selectedThemeIndex;

	[ObservableProperty]
	private string _licenseMachineId = string.Empty;

	[ObservableProperty]
	private string _licenseStatusText = "未验证";

	[ObservableProperty]
	private string _licenseExpiresText = "—";

	[ObservableProperty]
	private string _licenseMode = "—";

	[ObservableProperty]
	private string _licenseMaxNodes = "—";

	[ObservableProperty]
	private string _licenseSchoolName = "—";

	[ObservableProperty]
	private string _licenseDeviceCount = "—";

	[ObservableProperty]
	private string _licenseStudentLimit = "—";

	private int _licenseMaxStudents = -1;

	[ObservableProperty]
	private string _studentSortMode = "ip_address";

	private SeatLayoutConfig? _currentSeatLayout;

	private static readonly HttpClient RoomLookupHttp = new HttpClient
	{
		Timeout = TimeSpan.FromMilliseconds(1200.0)
	};

	private DateTime _lastRoomLookupFailedUtc = DateTime.MinValue;

	private string? _lastSyncedRemoteRoom;

	[ObservableProperty]
	private bool _showSortPanel;

	[ObservableProperty]
	private bool _showInfoPanel;

	[ObservableProperty]
	private bool _isHomeworkPanelExpanded = true;

	[ObservableProperty]
	private bool _enableLoginGrouping = true;

	[ObservableProperty]
	private bool _showAbsentStudents;

	private const int MinOnlineStudentsForReport = 10;

	private bool _hasReachedMinOnlineThisSession;

	private DateTime _minOnlineReachedTime = DateTime.MinValue;

	[ObservableProperty]
	private bool _requireMinOnlineForReport = true;

	[ObservableProperty]
	private bool _showFieldStudentId;

	[ObservableProperty]
	private bool _showFieldStudentName = true;

	[ObservableProperty]
	private bool _showFieldPerformance;

	[ObservableProperty]
	private bool _autoRequestPerformance;

	[ObservableProperty]
	private bool _showFieldIpAddress;

	[ObservableProperty]
	private bool _showFieldMachineName = true;

	[ObservableProperty]
	private bool _showFieldActivityScore;

	[ObservableProperty]
	private double _thumbnailScale = 0.5;

	[ObservableProperty]
	private double _avatarScaleValue = 1.4;

	[ObservableProperty]
	private double _avatarYOffsetValue = 20.0;

	private double _availableWidth = 948.0;

	[ObservableProperty]
	private int _thumbnailZoomLevel = 1;

	[ObservableProperty]
	private string _activeSidebarPanel = "monitor";

	[ObservableProperty]
	private string _activeRightPanel = "overview";

	[ObservableProperty]
	private int _overviewAutoReturnSeconds;

	[ObservableProperty]
	private string _handRaiseTabMode = "current";

	[ObservableProperty]
	private string _fileDistributePath = string.Empty;

	[ObservableProperty]
	private string _homeworkTitle = string.Empty;

	[ObservableProperty]
	private string _homeworkSavePath = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _collectedFiles = new ObservableCollection<string>();

	[ObservableProperty]
	private string _homeworkCollectMode = "SingleFile";

	[ObservableProperty]
	private string _homeworkNamingMode = "HostNameStudentName";

	[ObservableProperty]
	private int _homeworkMaxFileSizeMB = 50;

	[ObservableProperty]
	private bool _isCollectingHomework;

	private string _homeworkCollectionId = string.Empty;

	private DateTime _homeworkSubmissionDeadline = DateTime.MinValue;

	[ObservableProperty]
	private ObservableCollection<HomeworkSubmissionInfo> _homeworkSubmissions = new ObservableCollection<HomeworkSubmissionInfo>();

	[ObservableProperty]
	private bool _isHomeworkListView;

	[ObservableProperty]
	private string _homeworkSortMode = "display_name";

	[ObservableProperty]
	private bool _showHomeworkSortPanel;

	[ObservableProperty]
	private string _terminateForbiddenWords = "任务管理器|WeChatAppEx.exe|steam.exe";

	[ObservableProperty]
	private bool _isDnsApplied;

	[ObservableProperty]
	private string _dnsPrimary = "";

	[ObservableProperty]
	private string _dnsSecondary = "";

	[ObservableProperty]
	private bool _gatewayDisabled;

	[ObservableProperty]
	private bool _disableStudentWifi = true;

	[ObservableProperty]
	private bool _keepStudentEthernetEnabled = true;

	[ObservableProperty]
	private string _chatInput = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _chatMessages = new ObservableCollection<string>();

	[ObservableProperty]
	private ObservableCollection<ChatItem> _chatItems = new ObservableCollection<ChatItem>();

	[ObservableProperty]
	private bool _isPrivateChatMode;

	[ObservableProperty]
	private DeviceInfo? _chatTargetDevice;

	[ObservableProperty]
	private bool _isClassroomChatMode;

	[ObservableProperty]
	private int _unreadBroadcastCount;

	[ObservableProperty]
	private BitmapSource? _pendingChatImage;

	[ObservableProperty]
	private string? _pendingChatImageBase64;

	[ObservableProperty]
	private int _unreadChatCount;

	[ObservableProperty]
	private int _unreadLeaveCount;

	[ObservableProperty]
	private ObservableCollection<ChatItem> _approvedLeaveItems = new ObservableCollection<ChatItem>();

	private ListCollectionView? _chatItemsView;

	[ObservableProperty]
	private bool _isLeaveRequestAllowed = true;

	[ObservableProperty]
	private bool _isExtPanelOpen;

	[ObservableProperty]
	private bool _isMessagePanelExpanded;

	[ObservableProperty]
	[NotifyPropertyChangedFor("IsExtLeave")]
	[NotifyPropertyChangedFor("IsExtSession")]
	private string _extPanelTab = "leave";

	[ObservableProperty]
	private ObservableCollection<ChatItem> _leaveItems = new ObservableCollection<ChatItem>();

	[ObservableProperty]
	private ObservableCollection<ChatSession> _chatSessions = new ObservableCollection<ChatSession>();

	private readonly Dictionary<string, ChatSession> _sessionMap = new Dictionary<string, ChatSession>();

	[ObservableProperty]
	private int _selectedFunctionTabIndex;

	[ObservableProperty]
	private ObservableCollection<GroupInfo> _groups = new ObservableCollection<GroupInfo>();

	[ObservableProperty]
	private GroupInfo? _selectedGroup;

	[ObservableProperty]
	private string _newGroupName = string.Empty;

	[ObservableProperty]
	private ObservableCollection<NotificationItem> _notifications = new ObservableCollection<NotificationItem>();

	[ObservableProperty]
	private bool _hasUnreadNotifications;

	[ObservableProperty]
	private int _unreadNotificationCount;

	[ObservableProperty]
	private string _forbiddenWords = "抖音|快手|短视频|免费玩|免费游戏|免费在线|在线玩|全集视频|腾讯视频|爱奇艺|优酷|西瓜视频|在线观看|好看视频|TapTap|Poki|Game|小游戏|游戏大全|Steam|Minecraft|中国游戏|虎牙直播|斗鱼|植物大战|哔哩哔哩|云·|金铲铲|三角洲|VALORANT|云游戏|画中画|MC.JS|腾讯手游|模拟器";

	[ObservableProperty]
	private bool _lenientMode = true;

	[ObservableProperty]
	private bool _isForbiddenWordsEnabled = true;

	private bool _isSyncingForbiddenWordsFromTags;

	[ObservableProperty]
	private string _randomCallResult = string.Empty;

	[ObservableProperty]
	private int _randomCallScope;

	[ObservableProperty]
	private ObservableCollection<string> _handRaiseNotices = new ObservableCollection<string>();

	[ObservableProperty]
	private int _shutdownDelay;

	private DateTime _shutdownAllActiveUntil = DateTime.MinValue;

	[ObservableProperty]
	private bool _isAllSilenced;

	[ObservableProperty]
	private bool _isAllBlackScreen;

	[ObservableProperty]
	private bool _isAllLocked;

	[ObservableProperty]
	private bool _isRecording;

	[ObservableProperty]
	private ObservableCollection<RecordingInfo> _recordingHistory = new ObservableCollection<RecordingInfo>();

	[ObservableProperty]
	private ObservableCollection<NetworkInterfaceInfo> _networkInterfaces = new ObservableCollection<NetworkInterfaceInfo>();

	[ObservableProperty]
	private NetworkInterfaceInfo? _selectedNetworkInterface;

	[ObservableProperty]
	private bool _bindTcpToSelectedAddress;

	[ObservableProperty]
	private string _classStatusSearch = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _classStatusMatchingClasses = new ObservableCollection<string>();

	[ObservableProperty]
	private string _selectedClassStatusClass = string.Empty;

	[ObservableProperty]
	private bool _isClassStatusSearching;

	[ObservableProperty]
	private bool _isClassStatusSearchExpanded = true;

	[ObservableProperty]
	private string _snapshotCountdownText = "—";

	[ObservableProperty]
	private bool _isSnapshotUploading;

	[ObservableProperty]
	private string _attendanceClassSearch = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _matchingClasses = new ObservableCollection<string>();

	[ObservableProperty]
	private string _selectedAttendanceClass = string.Empty;

	[ObservableProperty]
	private ObservableCollection<string> _loadedClasses = new ObservableCollection<string>();

	[ObservableProperty]
	private ObservableCollection<AttendanceStudentInfo> _attendanceStudents = new ObservableCollection<AttendanceStudentInfo>();

	[ObservableProperty]
	private bool _isOnlineStudentsExpanded = true;

	[ObservableProperty]
	private bool _isOfflineStudentsExpanded;

	[ObservableProperty]
	private bool _isExcusedStudentsExpanded = true;

	[ObservableProperty]
	private bool _isHiddenStudentsExpanded;

	[ObservableProperty]
	private bool _isAttendanceSearchExpanded = true;

	[ObservableProperty]
	private bool _isAttendanceLoading;

	private bool _isStartingClass;

	[ObservableProperty]
	private string _suggestionText = string.Empty;

	[ObservableProperty]
	private bool _isSuggestionSubmitting;

	private readonly ConcurrentDictionary<string, HomeworkUploadSession> _activeHomeworkUploads = new ConcurrentDictionary<string, HomeworkUploadSession>();

	private bool _hasSyncedRoomSnapshot;

	[ObservableProperty]
	private bool _isRefreshingStudentIds;

	private static readonly HttpClient _forbiddenWordHttp = new HttpClient(new SocketsHttpHandler
	{
		PooledConnectionLifetime = TimeSpan.FromMinutes(5.0)
	})
	{
		Timeout = TimeSpan.FromSeconds(10.0)
	};

	private DateTime _lastToastTime = DateTime.MinValue;

	[ObservableProperty]
	private bool _isHandRaiseToastEnabled = true;

	[ObservableProperty]
	private bool _isChatToastEnabled = true;

	[ObservableProperty]
	private bool _isOtherToastEnabled;

	[ObservableProperty]
	private bool _isNotificationSoundEnabled;

	private const int FileChunkSize = 2097152;

	private CancellationTokenSource? _fileDistributeCts;

	private readonly ConcurrentDictionary<string, P2PDistributionTracker> _p2pTrackers = new ConcurrentDictionary<string, P2PDistributionTracker>();

	private readonly List<P2PDistributionTracker> _p2pTrackerHistory = new List<P2PDistributionTracker>();

	private readonly ConcurrentDictionary<string, TaskCompletionSource<bool>> _relayCompletionTcs = new ConcurrentDictionary<string, TaskCompletionSource<bool>>();

	private readonly ConcurrentDictionary<string, bool> _relayEarlyFail = new ConcurrentDictionary<string, bool>();

	private readonly ConcurrentDictionary<string, DateTime> _relayLastProgressTime = new ConcurrentDictionary<string, DateTime>();

	[ObservableProperty]
	private string _idleSchemeSyncStatusText = "当前状态: 本地配置";

	[ObservableProperty]
	private bool _isIdleSchemeSyncBusy;

	private bool _isApplyingIdleProfile;

	[ObservableProperty]
	private bool _isIdleTimeExemptActive;

	[ObservableProperty]
	private string _idleTimeExemptBadgeText = string.Empty;

	[ObservableProperty]
	private string _idleTimeExemptBadgeToolTip = string.Empty;

	[ObservableProperty]
	private string _loadedClassesText = string.Empty;

	private string? _ignoredSwitchClassName;

	private DateTime _ignoredSwitchTime = DateTime.MinValue;

	private string? _lastPromptedSwitchClassName;

	private DateTime _lastClassSwitchPromptTime = DateTime.MinValue;

	[ObservableProperty]
	private string? _detectedSwitchClassName;

	[ObservableProperty]
	private bool _hasClassSwitchRecommendation;

	[ObservableProperty]
	private string _classSwitchRecommendationText = string.Empty;

	[ObservableProperty]
	private bool _disableClassSwitchDetectionThisSession;

	private const string SnapshotAdminToken = "ClassRecords-Admin-2026!";

	[ObservableProperty]
	[NotifyPropertyChangedFor("RecordingButtonText")]
	[NotifyPropertyChangedFor("FloatingRecordingButtonText")]
	private bool _isRecordingScreen;

	[ObservableProperty]
	[NotifyPropertyChangedFor("RecordingButtonText")]
	[NotifyPropertyChangedFor("FloatingRecordingButtonText")]
	private string _recordingDurationText = "00:00";

	private readonly Dictionary<string, QuizBoard> _quizBoards = new Dictionary<string, QuizBoard>();

	private const long SuspiciousQuestionMs = 800L;

	private DateTime _lastLeaderboardBroadcastTime = DateTime.MinValue;

	private static readonly object _quizSaveLock = new object();

	private static string? _currentQuizPromptSpec;

	private static DateTime _lastPromptFetchUtc = DateTime.MinValue;

	private static readonly TimeSpan PromptCacheTtl = TimeSpan.FromSeconds(60.0);

	public const string DefaultClassQuizPromptSpec = "学生需要调动兴趣，题目类型要丰富多样，不能只有选择题，也不能只做情景题、界面熟悉题、连线题、卡片题这几种。需自行设计并实现多种题型，包括但不限于：单选、多选、判断、填空、连线、配对、排序、分类、翻牌、闪卡、抽卡、卡牌、分支剧情、案例分析、角色扮演、对话选择、客服/销售模拟、故障排查、热点点击、界面标注、菜单寻宝、路径导航、模拟操作、沙箱任务、拖拽、拼图、简答、反思日志、方案设计、作品提交、闯关、限时挑战、答题PK、打地鼠、跑酷、塔防、转盘、大富翁、宾果、盲盒、消除、找茬、迷宫、密室逃脱、侦探推理、音频听辨、视频观察、代码填空、代码纠错、逻辑推理、数独、同伴互评、投票、问卷、模拟实验等；至少实现 8—12 种，选择题占比不超过 30%，可自行扩展。得分分为A、B、C、D几个档次（A≥90，B≥75，C≥60，其余D），游戏结束后在结算页显示姓名、得分、等级和用时。可以设计一下防止学生乱选的功能，选错的可以等待30s（旧课回顾不需要等待），错了也不要直接显示答案，可以等待期间将一些概念告诉他，让他自己从中找答案。每个知识点可以单独设计一个html页面。\r\n\r\n【页面要和课堂管理软件对接，请一并遵守】\r\n这个 html 会运行在课堂管理软件内置的浏览器里，软件提供全局对象 window.ClassQuiz，用来把学生的进度和成绩上报给教师端，教师端会实时显示进度和排行榜。在普通浏览器里预览时该对象不存在，必须静默忽略，页面仍要能独立运行。请在 <script> 最开头加上这一行，之后统一用 CQ：\r\n\r\nconst CQ = window.ClassQuiz || { start(){}, progress(){}, report(){}, finish(){}, getStudent(){ return {id:'',name:''}; }, getLastProgress(){ return { current: 1, score: 0 }; }, getLeaderboard(){ return { top: [], total: 0, finished: 0 }; } };\r\n\r\n1. 姓名与断点续答（防重启/换机/刷新）：用 CQ.getStudent() 取 {id, name}，name 不为空就直接使用，不要让学生再输入姓名；游戏载入时调用 const last = CQ.getLastProgress()，如果 last.current > 1，说明是学生重启电脑或刷新后继续答题，请直接跳到第 last.current 题/关卡继续作答，并恢复已有得分 last.score；如果 last.current <= 1 则正常从第 1 题开始。\r\n2. 点击开始游戏时调用一次 CQ.start()。\r\n3. 每进入新的一题或新的一关，调用 CQ.progress(当前题号, 总题数, 可选当前累计得分)，题号从 1 开始。\r\n4. 每道题最终确定对错后，调用一次 CQ.report({ q: 题号, type: '题型英文名', correct: true或false, attempts: 本题尝试次数, ms: 本题耗时毫秒, score: 当前累计得分 })。答错重试不要重复上报，只在该题最终答对或放弃时上报一次。简答、反思日志、方案设计、作品提交这类没有标准答案的题，correct 填 true。\r\n5. 全部结束时调用一次 CQ.finish({ score: 总分0到100的整数, total: 总题数, correct: 答对题数 })。游戏结算页可通过 CQ.getLeaderboard() 获取全班实时排行榜（包含 top 列表：rank, studentName, score, grade），展示班级前几名同学，增加全班竞赛氛围。\r\n6. 以上调用都用 try/catch 包起来，出错不能影响游戏。\r\n7. 只输出一个完整的 html 文件，不要输出解释文字。";

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? refreshBroadcastWindowsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<WindowItem?>? selectBroadcastWindowCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<WindowItem?>? changeBroadcastWindowCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? startBroadcastCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleBroadcastWindowModeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleMouseFocusLockCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? resumeWindowBroadcastCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? stopBroadcastCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<DeviceInfo>? startControlBroadcastCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? stopStudentDemoCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? lockScreenCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? unlockScreenCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? blackScreenCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleSelectedBlackScreenCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleSelectedSilenceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleSelectedNetworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? refreshMonitorCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? startMonitoringCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? stopMonitoringCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchToListViewCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchToThumbnailViewCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchToSeatMapViewCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? sidebarNavigateCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? openSettingsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? openUrlCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? triggerExamAttentionCheckCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<ActiveQuizItem?>? closeQuizCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<ActiveQuizItem?>? resumeQuizCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? openAppCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? silenceOnCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? silenceOffCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleAllSilenceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleAllBlackScreenCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? shutdownAllConfirmCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? wakeAllConfirmCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchToChatBroadcastCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? disableUsbCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? enableUsbCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleMaintenanceModeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? openSeatLayoutEditorCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? disableHealthCheckCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? enableHealthCheckCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? disableDisconnectShutdownCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? enableDisconnectShutdownCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? authorizeAllUninstallCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? disableNetworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? enableNetworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? updateTerminateForbiddenWordsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? applyDnsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? restoreDnsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleAllGatewayCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? disableGatewayCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? enableGatewayCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? applyAdapterPolicyCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleMuteInspectionNoticeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? showGuideCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? applyFocusPresetCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? triggerAttentionCheckCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? applyBroadcastPresetCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? zoomInSeatMapCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? zoomOutSeatMapCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? resetSeatMapZoomCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? clearStudentDebugLogsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? refreshLicenseStatusCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? cycleStudentLabelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendIdleChallengeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleAlertSettingsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? setSortModeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleHomeworkPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleSortPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleInfoPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? switchHandRaiseTabCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? clearHandRaiseHistoryCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<HandRaiseRecord?>? handleHandRaiseRecordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? switchRightPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchHomeworkToCardCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? switchHomeworkToListCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleHomeworkSortPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? clearPendingChatImageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleExtPanelCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<NotificationItem?>? clickAlertNotificationCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleMessageExpandCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? switchExtTabCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<ChatSession?>? openSessionCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? addForbiddenWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? removeForbiddenWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? restoreForbiddenWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? addTerminateWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? removeTerminateWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? restoreTerminateWordCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleClassStatusSearchCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? searchClassStatusClassesCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? openClassStatusPageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? manualUploadSnapshotCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleAttendanceSearchCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleOnlineStudentsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleOfflineStudentsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleExcusedStudentsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? openRollCallCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? refreshAvailableMonitorsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? saveNetworkConfigCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? refreshNetworkInterfacesListCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? openStartupWizardCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? startClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? endClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? addScoreCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? deductScoreCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? importScoreDataCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? clearAllHandRaisesCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? clearAllViolationsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? submitSuggestionCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendNoticeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<DeviceInfo>? clearStudentHandRaiseCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<ChatItem>? approveLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<ChatItem>? rejectLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? loginZhxgCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? refreshAllStudentIdsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? searchClassesCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<string?>? loadClassAttendanceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentWithdrawnCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentOnLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentExcusedCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentSickLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentPersonalLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentOfficialLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentEliteClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentProjectClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? markStudentLongTermOfficialLeaveCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? restoreAttendanceStudentCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? copyStudentNameCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<AttendanceStudentInfo>? copyStudentNumberCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleHiddenStudentsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? randomCallCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendChatCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleChatModeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendChatImageCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? createGroupCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? deleteGroupCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? broadcastGroupListCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? updateForbiddenWordsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? sendInspectionNoticeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? cancelInspectionNoticeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? requestPerformanceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? showNotificationsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? exportViolationReportCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? approveExitCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? denyExitCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? distributeFileCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? collectHomeworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? stopCollectingHomeworkCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? syncIdleSchemeFromServerCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? restoreDefaultIdleSchemeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? switchIdleDetectModeCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<string?>? uploadIdleSchemeToServerCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand<string?>? appendClassAttendanceCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string>? removeLoadedClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? adoptAllDetectedClassesCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? muteClassDetectionForSessionCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? switchToDetectedClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? appendDetectedClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? ignoreDetectedClassCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? shutdownCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? rebootCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? wakeOnLanCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? uploadRoomSnapshotToCloudCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? syncRoomSnapshotFromCloudCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? selectAllCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? deselectAllCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? toggleScreenRecordingCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? startScreenRecordingCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? stopScreenRecordingCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? refreshRecordingHistoryCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand<string?>? openRecordingFolderCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private AsyncRelayCommand? toggleFallbackCommand;

	public string StudentDemoMulticastAddress
	{
		get
		{
			string targetAddress = _broadcastService.TargetAddress;
			if (IPAddress.TryParse(targetAddress, out IPAddress address) && address.AddressFamily == AddressFamily.InterNetwork)
			{
				byte b = address.GetAddressBytes()[0];
				if (b >= 224 && b <= 239)
				{
					return targetAddress;
				}
			}
			return "225.42.42.1";
		}
	}

	public int StudentDemoMulticastPort
	{
		get
		{
			if (_broadcastService.TargetPort <= 0)
			{
				return 19800;
			}
			return _broadcastService.TargetPort;
		}
	}

	public int RemoteControlRefreshMs => Math.Clamp(_config.RemoteControlRefreshMs, 40, 500);

	public int RemoteControlQuality => Math.Clamp(_config.RemoteControlQuality, 30, 90);

	public ObservableCollection<ActiveQuizItem> ActiveQuizzes { get; } = new ObservableCollection<ActiveQuizItem>();

	public ObservableCollection<QuizSubmissionItem> QuizSubmissions { get; } = new ObservableCollection<QuizSubmissionItem>();

	public TeacherConfig Config => _config;

	public HttpClient HttpClient => _httpClient;

	public bool IsStrictClassroomMode => ClassroomMode == "strict";

	public string FallbackButtonText
	{
		get
		{
			if (!IsFallbackActive)
			{
				return "\ud83d\udee1\ufe0f 离线兜底";
			}
			return "\ud83d\udee1\ufe0f 兜底生效中";
		}
	}

	public string FallbackButtonBackground
	{
		get
		{
			if (!IsFallbackActive)
			{
				return "#FFFFFF";
			}
			return "#DC2626";
		}
	}

	public string FallbackButtonBorder
	{
		get
		{
			if (!IsFallbackActive)
			{
				return "#CBD5E1";
			}
			return "#B91C1C";
		}
	}

	public string FallbackButtonForeground
	{
		get
		{
			if (!IsFallbackActive)
			{
				return "#475569";
			}
			return "#FFFFFF";
		}
	}

	public bool HasRoomId => !string.IsNullOrEmpty(DetectedRoomId);

	public string InspectionNoticeIcon
	{
		get
		{
			if (!IsMuteInspectionNotice)
			{
				return "\ud83d\udd14";
			}
			return "\ud83d\udd15";
		}
	}

	public bool CanCancelInspectionNotice
	{
		get
		{
			if (!string.IsNullOrEmpty(LastSentNoticeRoomId))
			{
				return (DateTime.UtcNow - _lastSentNoticeTime).TotalSeconds < 300.0;
			}
			return false;
		}
	}

	public string InspectionNoticeToolTip
	{
		get
		{
			if (IsMuteInspectionNotice)
			{
				return "向其他教师端发送提醒 (当前已静音免打扰，右键可取消静音)";
			}
			if (CanCancelInspectionNotice)
			{
				return "向其他教师端发送提醒 (点错可在 5 分钟内右键此处进行撤销，已发机房: " + LastSentNoticeRoomId + ")";
			}
			return "向其他教师端发送提醒 (右键可切换静音/撤销)";
		}
	}

	private string StudentApiBase
	{
		get
		{
			if (string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
			{
				return string.Empty;
			}
			return _config.LicenseApiUrl.TrimEnd('/') + "/studentInfo";
		}
	}

	public string? FullscreenMonitorClientId { get; set; }

	public ICollectionView LoggedInDevicesView => _loggedInDevicesCvs.View;

	public ICollectionView UnloggedDevicesView => _unloggedDevicesCvs.View;

	public int LoggedInDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && d.IsLoggedIn);

	public int UnloggedDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && !d.IsLoggedIn);

	public bool HasLoggedInDevices => LoggedInDeviceCount > 0;

	public bool HasUnloggedDevices => UnloggedDeviceCount > 0;

	public int UnassignedSeatDeviceCount => UnassignedSeatDevices.Count;

	public BroadcastDisplayMode CurrentBroadcastDisplayMode => _broadcastDisplayMode;

	public bool IsMouseFocusBroadcast => _broadcastDisplayMode == BroadcastDisplayMode.MouseFocus;

	public bool IsBroadcastFixedSize => _isBroadcastFixedSize;

	public bool IsSelectedAnyBlackScreen => Devices.Any((DeviceInfo d) => d.IsSelected && d.Status == ClientStatus.BlackScreen);

	public bool IsSelectedAnySilenced => Devices.Any((DeviceInfo d) => d.IsSelected && d.Status == ClientStatus.Silenced);

	public bool IsSelectedAnyNetworkDisabled => Devices.Any((DeviceInfo d) => d.IsSelected && d.IsNetworkDisabled);

	public ObservableCollection<string> AvailableMonitors { get; } = new ObservableCollection<string>();

	public string BroadcastFocusRangeText => $"{BroadcastFocusPercent}% ({BroadcastFocusWidth}×{BroadcastFocusHeight} px)";

	public bool IsListView => ViewMode == "list";

	public bool IsThumbnailView => ViewMode == "thumbnail";

	public bool IsSeatMapView => ViewMode == "seat_map";

	public string SeatMapZoomPercentText => $"{(int)Math.Round(SeatMapZoomRatio * 100.0)}%";

	public ObservableCollection<string> StudentDebugLogs { get; } = new ObservableCollection<string>();

	public bool IsIdleModeLenient
	{
		get
		{
			return IdleDetectMode == "lenient";
		}
		set
		{
			if (value)
			{
				SwitchIdleDetectMode("lenient");
			}
		}
	}

	public bool IsIdleModeStrict
	{
		get
		{
			return IdleDetectMode == "strict";
		}
		set
		{
			if (value)
			{
				SwitchIdleDetectMode("strict");
			}
		}
	}

	public bool IsIdleModeCustom
	{
		get
		{
			return IdleDetectMode == "custom";
		}
		set
		{
			if (value)
			{
				SwitchIdleDetectMode("custom");
			}
		}
	}

	public string IdleDetectModeDisplay
	{
		get
		{
			string idleDetectMode = IdleDetectMode;
			if (!(idleDetectMode == "strict"))
			{
				if (idleDetectMode == "custom")
				{
					return "\ud83d\udee0 自定义模式";
				}
				return "\ud83c\udf43 宽松日常模式（默认）";
			}
			return "\ud83c\udfaf 严格实训模式";
		}
	}

	public string IdleDetectModeDescription
	{
		get
		{
			string idleDetectMode = IdleDetectMode;
			if (!(idleDetectMode == "strict"))
			{
				if (idleDetectMode == "custom")
				{
					return "\ud83d\udee0 自定义模式：当前参数由教师手动微调设定。";
				}
				return "\ud83c\udf43 宽松日常模式（推荐）：首次连续空闲满8分钟扣分，后续每隔5分钟追加扣分；兼顾听课与纯鼠标操作（看课件/做题/画图），按键与鼠标综合核算，窗口不强制频繁切换，彻底避免误伤正常学生。";
			}
			return "\ud83c\udfaf 严格实训模式：首次连续空闲满5分钟扣分，后续每隔5分钟追加扣分；强化键盘敲击频次（少于10次即判定）与窗口切换监控，专门防范代码/打字实训课中学生只看不动手或挂机摸鱼。";
		}
	}

	public double ThumbnailCardWidth => 205.0 * ThumbnailScale;

	public double ThumbnailPreviewHeight
	{
		get
		{
			if (!ShowAvatarInsteadOfScreen)
			{
				return 110.0 * ThumbnailScale;
			}
			return 165.0 * ThumbnailScale;
		}
	}

	public double AvatarWidth
	{
		get
		{
			if (!ShowAvatarInsteadOfScreen)
			{
				return 205.0 * ThumbnailScale;
			}
			return 125.0 * ThumbnailScale;
		}
	}

	public double AvatarYOffset => AvatarYOffsetValue * ThumbnailScale;

	public double HostNameFontSize => Math.Max(5.0, 7.0 + 10.0 * (ThumbnailScale - 0.5));

	public bool IsSidebarMonitor => ActiveSidebarPanel == "monitor";

	public bool IsSidebarBroadcast => ActiveSidebarPanel == "broadcast";

	public bool IsSidebarControl => ActiveSidebarPanel == "control";

	public bool IsSidebarHomework => ActiveSidebarPanel == "homework";

	public bool IsSidebarFile => ActiveSidebarPanel == "file";

	public bool IsSidebarInteract => ActiveSidebarPanel == "interact";

	public bool IsSidebarSettings => ActiveSidebarPanel == "settings";

	public bool IsSidebarGroup => ActiveSidebarPanel == "group";

	public bool IsSidebarLog => ActiveSidebarPanel == "log";

	public bool IsSidebarRecording => ActiveSidebarPanel == "recording";

	public bool IsSidebarSuggestion => ActiveSidebarPanel == "suggestion";

	public bool IsSidebarClassStatus => ActiveSidebarPanel == "classstatus";

	public int SelectedSidebarTabIndex => ActiveSidebarPanel switch
	{
		"monitor" => 0, 
		"control" => 1, 
		"interact" => 2, 
		"broadcast" => 3, 
		"file" => 4, 
		"group" => 5, 
		"settings" => 6, 
		"log" => 7, 
		"recording" => 8, 
		"suggestion" => 9, 
		_ => 0, 
	};

	public bool IsRightPanelOverview => ActiveRightPanel == "overview";

	public bool IsRightPanelChat => ActiveRightPanel == "chat";

	public bool IsRightPanelAttend => ActiveRightPanel == "attend";

	public bool IsRightPanelHand => ActiveRightPanel == "hand";

	public IEnumerable<DeviceInfo> HandRaisedStudentsList => from d in Devices
		where d.IsHandRaised
		orderby d.HandRaiseTime ?? DateTime.MinValue descending
		select d;

	public int HandRaisedStudentsCount => Devices.Count((DeviceInfo d) => d.IsHandRaised);

	public ObservableCollection<HandRaiseRecord> HandRaiseHistory { get; } = new ObservableCollection<HandRaiseRecord>();

	public bool IsHandRaiseTabCurrent => HandRaiseTabMode == "current";

	public bool IsHandRaiseTabHistory => HandRaiseTabMode == "history";

	public int TotalDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual);

	public int OfflineDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status == ClientStatus.Offline);

	public int LockedDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && (d.Status == ClientStatus.Locked || d.Status == ClientStatus.BlackScreen));

	public int OnlineDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);

	public int ActiveDeviceCount => Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline && !d.IsIdleLikeStatus && d.Status != ClientStatus.Locked && d.Status != ClientStatus.BlackScreen);

	public ObservableCollection<string> SelectedStudentNames => new ObservableCollection<string>(from d in Devices
		where d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline
		select $"• {((string.IsNullOrEmpty(d.StudentName) || d.StudentName == "未设置") ? d.MachineName : d.StudentName)}（{(string.IsNullOrEmpty(d.RegistryStudentNumber) ? d.StudentId : d.RegistryStudentNumber)}）");

	public bool IsHomeworkCardView => !IsHomeworkListView;

	public bool HasPendingChatImage => PendingChatImage != null;

	public int UnreadPrivateChatCount => ChatSessions?.Sum((ChatSession s) => s.UnreadCount) ?? 0;

	public int PendingLeaveCount => LeaveItems?.Count((ChatItem l) => l.LeaveStatus != "Approved" && l.LeaveStatus != "Rejected") ?? 0;

	public int UnreadAssistTotal => UnreadChatCount + PendingLeaveCount;

	public int UnreadPrivateAssistTotal => UnreadPrivateChatCount + PendingLeaveCount;

	public string ChatTargetDisplay
	{
		get
		{
			if (!IsPrivateChatMode)
			{
				return "全体广播";
			}
			if (ChatTargetDevice == null)
			{
				return "私聊模式 - 请选择学生";
			}
			if (!ChatTargetDevice.HasCustomName)
			{
				return "私聊: " + ChatTargetDevice.MachineName;
			}
			return $"私聊: {ChatTargetDevice.DisplayName} ({ChatTargetDevice.MachineName})";
		}
	}

	public ListCollectionView ChatItemsView
	{
		get
		{
			if (_chatItemsView == null)
			{
				_chatItemsView = new ListCollectionView(ChatItems);
				_chatItemsView.Filter = ChatItemFilter;
			}
			return _chatItemsView;
		}
	}

	public bool IsExtLeave => ExtPanelTab == "leave";

	public bool IsExtSession => ExtPanelTab == "session";

	public bool IsTabOverview => SelectedFunctionTabIndex == 0;

	public bool IsTabControl => SelectedFunctionTabIndex == 1;

	public bool IsTabInteract => SelectedFunctionTabIndex == 2;

	public bool IsTabBroadcast => SelectedFunctionTabIndex == 3;

	public bool IsTabFile => SelectedFunctionTabIndex == 4;

	public bool IsTabGroup => SelectedFunctionTabIndex == 5;

	public bool IsTabSettings => SelectedFunctionTabIndex == 6;

	public bool IsTabLog => SelectedFunctionTabIndex == 7;

	public bool IsTabRecording => SelectedFunctionTabIndex == 8;

	public ObservableCollection<string> SelectedGroupMemberNames { get; } = new ObservableCollection<string>();

	public IEnumerable<NotificationItem> AlertNotifications => Notifications.Where((NotificationItem n) => n.Category != "chat" && n.Category != "online").Take(10);

	public string BackupForbiddenWords { get; set; } = string.Empty;

	public string BackupTerminateForbiddenWords { get; set; } = string.Empty;

	public string CurrentChannel => _config.ChannelId;

	public ObservableCollection<string> ForbiddenWordsTags { get; } = new ObservableCollection<string>();

	public ObservableCollection<string> ForbiddenWordsTrashTags { get; } = new ObservableCollection<string>();

	public ObservableCollection<string> TerminateForbiddenWordsTags { get; } = new ObservableCollection<string>();

	public ObservableCollection<string> TerminateForbiddenWordsTrashTags { get; } = new ObservableCollection<string>();

	public bool HasForbiddenTrash => ForbiddenWordsTrashTags.Count > 0;

	public bool HasTerminateTrash => TerminateForbiddenWordsTrashTags.Count > 0;

	public bool HasRandomResult => !string.IsNullOrEmpty(RandomCallResult);

	private string ClassStatusPublicBase
	{
		get
		{
			if (string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
			{
				return string.Empty;
			}
			return _config.LicenseApiUrl.TrimEnd('/') + "/portal/#/class-status";
		}
	}

	public ObservableCollection<AttendanceStudentInfo> OnlineAttendanceStudents { get; } = new ObservableCollection<AttendanceStudentInfo>();

	public ObservableCollection<AttendanceStudentInfo> OfflineAttendanceStudents { get; } = new ObservableCollection<AttendanceStudentInfo>();

	public ObservableCollection<AttendanceStudentInfo> ExcusedAttendanceStudents { get; } = new ObservableCollection<AttendanceStudentInfo>();

	public ObservableCollection<AttendanceStudentInfo> HiddenAttendanceStudents { get; } = new ObservableCollection<AttendanceStudentInfo>();

	public RollCallWindow? ActiveRollCallWindow { get; set; }

	public string DominantClassNameRaw
	{
		get
		{
			(string, int) tuple = (from d in Devices
				where !string.IsNullOrEmpty(d.ClassName) && d.Status != ClientStatus.Offline
				group d by d.ClassName into g
				select (ClassName: g.Key, Count: g.Count()) into x
				orderby x.Count descending
				select x).FirstOrDefault();
			(string, int) tuple2 = tuple;
			if (!(tuple2.Item1 == null) || tuple2.Item2 != 0)
			{
				return tuple.Item1;
			}
			return string.Empty;
		}
	}

	public string DominantClassName
	{
		get
		{
			string raw = DominantClassNameRaw;
			if (string.IsNullOrEmpty(raw))
			{
				return string.Empty;
			}
			int value = Devices.Count((DeviceInfo d) => d.ClassName == raw && d.Status != ClientStatus.Offline);
			return $"{raw}（{value} 人在线）";
		}
	}

	public ScoreRegistry ScoreRegistryInstance => _scoreRegistry;

	public bool HasIdleActiveTimeError
	{
		get
		{
			if (!EnableIdleActiveTimeWindow)
			{
				return false;
			}
			return ValidateIdleBreakTimeRanges(IdleActiveTimeRanges).invalidSegments.Count > 0;
		}
	}

	public string IdleActiveTimeValidationMessage
	{
		get
		{
			if (!EnableIdleActiveTimeWindow)
			{
				return "未开启限制，全天上课期间均正常检测（免检时段除外）。";
			}
			var (num, list) = ValidateIdleBreakTimeRanges(IdleActiveTimeRanges);
			if (list.Count > 0)
			{
				return "⚠ 格式有误（未生效）：" + string.Join("、", list) + " — 请使用 HH:mm-HH:mm 格式（如 08:00-12:00）";
			}
			if (num == 0)
			{
				return "提示：当前未填写有效检测时段，将按全天检测处理（可填如 08:10-12:00, 13:00-16:30）。";
			}
			return $"✓ 格式正确，已识别 {num} 个有效检测时段（时段外自动暂停，免检时段优先）。";
		}
	}

	public bool HasIdleBreakTimeError
	{
		get
		{
			if (!EnableIdleBreakTimeSkip)
			{
				return false;
			}
			return ValidateIdleBreakTimeRanges(IdleBreakTimeRanges).invalidSegments.Count > 0;
		}
	}

	public string IdleBreakTimeValidationMessage
	{
		get
		{
			if (!EnableIdleBreakTimeSkip)
			{
				return "已关闭课间免检，所有检测时段内均正常执行空闲检测。";
			}
			var (num, list) = ValidateIdleBreakTimeRanges(IdleBreakTimeRanges);
			if (list.Count > 0)
			{
				return "⚠ 格式有误（未生效）：" + string.Join("、", list) + " — 请使用 HH:mm-HH:mm 格式（如 15:00-15:10）";
			}
			if (num == 0)
			{
				return "提示：当前未填写任何免检时段（可填如 10:10-10:40, 15:00-15:10）。";
			}
			return $"✓ 格式正确，已识别 {num} 个有效免检时段（优先级高于检测时段）。";
		}
	}

	public bool IsMergedClass => LoadedClasses.Count > 1;

	public string ClassModeBadge => LoadedClasses.Count switch
	{
		0 => string.IsNullOrWhiteSpace(SelectedAttendanceClass) ? "选择班级" : ClassMatchHelper.SimplifyClassName(SelectedAttendanceClass), 
		1 => ClassMatchHelper.SimplifyClassName(LoadedClasses[0]), 
		_ => $"合班 · {string.Join(" + ", LoadedClasses.Select(ClassMatchHelper.SimplifyClassName))}（{LoadedClasses.Count} 个班）", 
	};

	public string ClassBreakdownText
	{
		get
		{
			if (LoadedClasses.Count <= 1)
			{
				return string.Empty;
			}
			IEnumerable<string> values = LoadedClasses.Select(delegate(string c)
			{
				int value = AttendanceStudents.Count((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, c));
				int value2 = AttendanceStudents.Count((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, c) && s.IsPresent);
				return $"{ClassMatchHelper.SimplifyClassName(c)} {value2}/{value}";
			});
			return string.Join(" · ", values);
		}
	}

	public List<string> OnlineDetectedClasses => (from g in Devices.Where((DeviceInfo d) => !string.IsNullOrWhiteSpace(d.ClassName) && !d.IsVirtual && d.Status != ClientStatus.Offline).GroupBy<DeviceInfo, string>((DeviceInfo d) => d.ClassName, StringComparer.OrdinalIgnoreCase)
		where g.Count() >= 2
		orderby g.Count() descending
		select g.Key).ToList();

	public List<string> UnloadedDetectedClasses => OnlineDetectedClasses.Where((string c) => !LoadedClasses.Contains<string>(c, StringComparer.OrdinalIgnoreCase)).ToList();

	public bool HasUnloadedDetectedClasses
	{
		get
		{
			if (!IsMixedClassDetected && !HasClassSwitchRecommendation)
			{
				return UnloadedDetectedClasses.Count > 0;
			}
			return false;
		}
	}

	public string MultiClassRecommendationText
	{
		get
		{
			List<string> unloadedDetectedClasses = UnloadedDetectedClasses;
			if (unloadedDetectedClasses.Count == 0)
			{
				return string.Empty;
			}
			IEnumerable<string> values = unloadedDetectedClasses.Select(delegate(string c)
			{
				int value = Devices.Count((DeviceInfo d) => ClassMatchHelper.SameClass(d.ClassName, c) && !d.IsVirtual && d.Status != ClientStatus.Offline);
				return $"{c}（{value} 人在线）";
			});
			return "\ud83d\udca1 检测到在线但未加入花名册：" + string.Join("、", values);
		}
	}

	public bool IsMixedClassDetected => OnlineDetectedClasses.Count >= 3;

	public string RecordingButtonText
	{
		get
		{
			if (!IsRecordingScreen)
			{
				return "本地录屏";
			}
			return "录制中 " + RecordingDurationText;
		}
	}

	public string FloatingRecordingButtonText
	{
		get
		{
			if (!IsRecordingScreen)
			{
				return "录屏";
			}
			return RecordingDurationText;
		}
	}

	public int QuizGradeA { get; set; } = 90;

	public int QuizGradeB { get; set; } = 75;

	public int QuizGradeC { get; set; } = 60;

	public static bool IsCustomPromptSpec { get; private set; }

	public static bool HasLoadedQuizPromptSpec => _currentQuizPromptSpec != null;

	public static string ClassQuizPromptSpec => _currentQuizPromptSpec ?? "学生需要调动兴趣，题目类型要丰富多样，不能只有选择题，也不能只做情景题、界面熟悉题、连线题、卡片题这几种。需自行设计并实现多种题型，包括但不限于：单选、多选、判断、填空、连线、配对、排序、分类、翻牌、闪卡、抽卡、卡牌、分支剧情、案例分析、角色扮演、对话选择、客服/销售模拟、故障排查、热点点击、界面标注、菜单寻宝、路径导航、模拟操作、沙箱任务、拖拽、拼图、简答、反思日志、方案设计、作品提交、闯关、限时挑战、答题PK、打地鼠、跑酷、塔防、转盘、大富翁、宾果、盲盒、消除、找茬、迷宫、密室逃脱、侦探推理、音频听辨、视频观察、代码填空、代码纠错、逻辑推理、数独、同伴互评、投票、问卷、模拟实验等；至少实现 8—12 种，选择题占比不超过 30%，可自行扩展。得分分为A、B、C、D几个档次（A≥90，B≥75，C≥60，其余D），游戏结束后在结算页显示姓名、得分、等级和用时。可以设计一下防止学生乱选的功能，选错的可以等待30s（旧课回顾不需要等待），错了也不要直接显示答案，可以等待期间将一些概念告诉他，让他自己从中找答案。每个知识点可以单独设计一个html页面。\r\n\r\n【页面要和课堂管理软件对接，请一并遵守】\r\n这个 html 会运行在课堂管理软件内置的浏览器里，软件提供全局对象 window.ClassQuiz，用来把学生的进度和成绩上报给教师端，教师端会实时显示进度和排行榜。在普通浏览器里预览时该对象不存在，必须静默忽略，页面仍要能独立运行。请在 <script> 最开头加上这一行，之后统一用 CQ：\r\n\r\nconst CQ = window.ClassQuiz || { start(){}, progress(){}, report(){}, finish(){}, getStudent(){ return {id:'',name:''}; }, getLastProgress(){ return { current: 1, score: 0 }; }, getLeaderboard(){ return { top: [], total: 0, finished: 0 }; } };\r\n\r\n1. 姓名与断点续答（防重启/换机/刷新）：用 CQ.getStudent() 取 {id, name}，name 不为空就直接使用，不要让学生再输入姓名；游戏载入时调用 const last = CQ.getLastProgress()，如果 last.current > 1，说明是学生重启电脑或刷新后继续答题，请直接跳到第 last.current 题/关卡继续作答，并恢复已有得分 last.score；如果 last.current <= 1 则正常从第 1 题开始。\r\n2. 点击开始游戏时调用一次 CQ.start()。\r\n3. 每进入新的一题或新的一关，调用 CQ.progress(当前题号, 总题数, 可选当前累计得分)，题号从 1 开始。\r\n4. 每道题最终确定对错后，调用一次 CQ.report({ q: 题号, type: '题型英文名', correct: true或false, attempts: 本题尝试次数, ms: 本题耗时毫秒, score: 当前累计得分 })。答错重试不要重复上报，只在该题最终答对或放弃时上报一次。简答、反思日志、方案设计、作品提交这类没有标准答案的题，correct 填 true。\r\n5. 全部结束时调用一次 CQ.finish({ score: 总分0到100的整数, total: 总题数, correct: 答对题数 })。游戏结算页可通过 CQ.getLeaderboard() 获取全班实时排行榜（包含 top 列表：rank, studentName, score, grade），展示班级前几名同学，增加全班竞赛氛围。\r\n6. 以上调用都用 try/catch 包起来，出错不能影响游戏。\r\n7. 只输出一个完整的 html 文件，不要输出解释文字。";

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<WindowItem> BroadcastWindows
	{
		get
		{
			return _broadcastWindows;
		}
		[MemberNotNull("_broadcastWindows")]
		set
		{
			if (!EqualityComparer<ObservableCollection<WindowItem>>.Default.Equals(_broadcastWindows, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastWindows);
				_broadcastWindows = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastWindows);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public WindowItem? SelectedBroadcastWindow
	{
		get
		{
			return _selectedBroadcastWindow;
		}
		set
		{
			if (!EqualityComparer<WindowItem>.Default.Equals(_selectedBroadcastWindow, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedBroadcastWindow);
				_selectedBroadcastWindow = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedBroadcastWindow);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string CurrentBroadcastWindowTitle
	{
		get
		{
			return _currentBroadcastWindowTitle;
		}
		[MemberNotNull("_currentBroadcastWindowTitle")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_currentBroadcastWindowTitle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CurrentBroadcastWindowTitle);
				_currentBroadcastWindowTitle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CurrentBroadcastWindowTitle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<BroadcastAppGroup> PinnedGroups
	{
		get
		{
			return _pinnedGroups;
		}
		[MemberNotNull("_pinnedGroups")]
		set
		{
			if (!EqualityComparer<ObservableCollection<BroadcastAppGroup>>.Default.Equals(_pinnedGroups, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PinnedGroups);
				_pinnedGroups = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PinnedGroups);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<WindowItem> OtherBroadcastWindows
	{
		get
		{
			return _otherBroadcastWindows;
		}
		[MemberNotNull("_otherBroadcastWindows")]
		set
		{
			if (!EqualityComparer<ObservableCollection<WindowItem>>.Default.Equals(_otherBroadcastWindows, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.OtherBroadcastWindows);
				_otherBroadcastWindows = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.OtherBroadcastWindows);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsMaintenanceModeEnabled
	{
		get
		{
			return _isMaintenanceModeEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isMaintenanceModeEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsMaintenanceModeEnabled);
				_isMaintenanceModeEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsMaintenanceModeEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowAvatarInsteadOfScreen
	{
		get
		{
			return _showAvatarInsteadOfScreen;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showAvatarInsteadOfScreen, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowAvatarInsteadOfScreen);
				_showAvatarInsteadOfScreen = value;
				OnShowAvatarInsteadOfScreenChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowAvatarInsteadOfScreen);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClassroomMode
	{
		get
		{
			return _classroomMode;
		}
		[MemberNotNull("_classroomMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_classroomMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassroomMode);
				_classroomMode = value;
				OnClassroomModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassroomMode);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsStrictClassroomMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsFallbackActive
	{
		get
		{
			return _isFallbackActive;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isFallbackActive, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsFallbackActive);
				_isFallbackActive = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsFallbackActive);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FallbackButtonText);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FallbackButtonBackground);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FallbackButtonBorder);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FallbackButtonForeground);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DateTime ClassStartTime
	{
		get
		{
			return _classStartTime;
		}
		set
		{
			if (!EqualityComparer<DateTime>.Default.Equals(_classStartTime, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassStartTime);
				_classStartTime = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassStartTime);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsZhxgLoggedIn
	{
		get
		{
			return _isZhxgLoggedIn;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isZhxgLoggedIn, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsZhxgLoggedIn);
				_isZhxgLoggedIn = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsZhxgLoggedIn);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsStudentDemoActive
	{
		get
		{
			return _isStudentDemoActive;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isStudentDemoActive, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsStudentDemoActive);
				_isStudentDemoActive = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsStudentDemoActive);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsControlBroadcasting
	{
		get
		{
			return _isControlBroadcasting;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isControlBroadcasting, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsControlBroadcasting);
				_isControlBroadcasting = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsControlBroadcasting);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentDemoStatusText
	{
		get
		{
			return _studentDemoStatusText;
		}
		[MemberNotNull("_studentDemoStatusText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentDemoStatusText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentDemoStatusText);
				_studentDemoStatusText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentDemoStatusText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string? CurrentDemoStudentId
	{
		get
		{
			return _currentDemoStudentId;
		}
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_currentDemoStudentId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CurrentDemoStudentId);
				_currentDemoStudentId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CurrentDemoStudentId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool InspectionConnected
	{
		get
		{
			return _inspectionConnected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_inspectionConnected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.InspectionConnected);
				_inspectionConnected = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InspectionConnected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string DetectedRoomId
	{
		get
		{
			return _detectedRoomId;
		}
		[MemberNotNull("_detectedRoomId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_detectedRoomId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DetectedRoomId);
				_detectedRoomId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DetectedRoomId);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasRoomId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasUnreadInspection
	{
		get
		{
			return _hasUnreadInspection;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasUnreadInspection, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasUnreadInspection);
				_hasUnreadInspection = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasUnreadInspection);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsTeacherNameResolved
	{
		get
		{
			return _isTeacherNameResolved;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isTeacherNameResolved, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsTeacherNameResolved);
				_isTeacherNameResolved = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsTeacherNameResolved);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsMuteInspectionNotice
	{
		get
		{
			return _isMuteInspectionNotice;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isMuteInspectionNotice, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsMuteInspectionNotice);
				_isMuteInspectionNotice = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsMuteInspectionNotice);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InspectionNoticeIcon);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InspectionNoticeToolTip);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LastSentNoticeRoomId
	{
		get
		{
			return _lastSentNoticeRoomId;
		}
		[MemberNotNull("_lastSentNoticeRoomId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_lastSentNoticeRoomId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LastSentNoticeRoomId);
				_lastSentNoticeRoomId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LastSentNoticeRoomId);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CanCancelInspectionNotice);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InspectionNoticeToolTip);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<DeviceInfo> Devices
	{
		get
		{
			return _devices;
		}
		[MemberNotNull("_devices")]
		set
		{
			if (!EqualityComparer<ObservableCollection<DeviceInfo>>.Default.Equals(_devices, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Devices);
				_devices = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Devices);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<SeatMapRow> SeatMapRows
	{
		get
		{
			return _seatMapRows;
		}
		[MemberNotNull("_seatMapRows")]
		set
		{
			if (!EqualityComparer<ObservableCollection<SeatMapRow>>.Default.Equals(_seatMapRows, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SeatMapRows);
				_seatMapRows = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SeatMapRows);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<DeviceInfo> UnassignedSeatDevices
	{
		get
		{
			return _unassignedSeatDevices;
		}
		[MemberNotNull("_unassignedSeatDevices")]
		set
		{
			if (!EqualityComparer<ObservableCollection<DeviceInfo>>.Default.Equals(_unassignedSeatDevices, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnassignedSeatDevices);
				_unassignedSeatDevices = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnassignedSeatDevices);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnassignedSeatDeviceCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DeviceInfo? SelectedDevice
	{
		get
		{
			return _selectedDevice;
		}
		set
		{
			if (!EqualityComparer<DeviceInfo>.Default.Equals(_selectedDevice, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedDevice);
				_selectedDevice = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedDevice);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string NoticeTitle
	{
		get
		{
			return _noticeTitle;
		}
		[MemberNotNull("_noticeTitle")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_noticeTitle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NoticeTitle);
				_noticeTitle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NoticeTitle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string NoticeContent
	{
		get
		{
			return _noticeContent;
		}
		[MemberNotNull("_noticeContent")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_noticeContent, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NoticeContent);
				_noticeContent = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NoticeContent);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int NoticeDismissDelay
	{
		get
		{
			return _noticeDismissDelay;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_noticeDismissDelay, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NoticeDismissDelay);
				_noticeDismissDelay = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NoticeDismissDelay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string OpenUrlText
	{
		get
		{
			return _openUrlText;
		}
		[MemberNotNull("_openUrlText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_openUrlText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.OpenUrlText);
				_openUrlText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.OpenUrlText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string OpenAppPath
	{
		get
		{
			return _openAppPath;
		}
		[MemberNotNull("_openAppPath")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_openAppPath, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.OpenAppPath);
				_openAppPath = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.OpenAppPath);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string TeacherId
	{
		get
		{
			return _teacherId;
		}
		[MemberNotNull("_teacherId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_teacherId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TeacherId);
				_teacherId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TeacherId);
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
				OnIsClassInSessionChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsClassInSession);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StatusText
	{
		get
		{
			return _statusText;
		}
		[MemberNotNull("_statusText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_statusText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StatusText);
				_statusText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StatusText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ServerIp
	{
		get
		{
			return _serverIp;
		}
		[MemberNotNull("_serverIp")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_serverIp, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ServerIp);
				_serverIp = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ServerIp);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int OnlineCount
	{
		get
		{
			return _onlineCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_onlineCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.OnlineCount);
				_onlineCount = value;
				OnOnlineCountChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.OnlineCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<AuditLogEntry> AuditLogs
	{
		get
		{
			return _auditLogs;
		}
		[MemberNotNull("_auditLogs")]
		set
		{
			if (!EqualityComparer<ObservableCollection<AuditLogEntry>>.Default.Equals(_auditLogs, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AuditLogs);
				_auditLogs = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AuditLogs);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LockScreenDisplayText
	{
		get
		{
			return _lockScreenDisplayText;
		}
		[MemberNotNull("_lockScreenDisplayText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_lockScreenDisplayText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LockScreenDisplayText);
				_lockScreenDisplayText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LockScreenDisplayText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsMonitoring
	{
		get
		{
			return _isMonitoring;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isMonitoring, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsMonitoring);
				_isMonitoring = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsMonitoring);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int MonitorInterval
	{
		get
		{
			return _monitorInterval;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_monitorInterval, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MonitorInterval);
				_monitorInterval = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MonitorInterval);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBroadcasting
	{
		get
		{
			return _isBroadcasting;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isBroadcasting, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBroadcasting);
				_isBroadcasting = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBroadcasting);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBroadcastWindowMode
	{
		get
		{
			return _isBroadcastWindowMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isBroadcastWindowMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBroadcastWindowMode);
				_isBroadcastWindowMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBroadcastWindowMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public BroadcastWindowLayoutMode BroadcastLayoutMode
	{
		get
		{
			return _broadcastLayoutMode;
		}
		set
		{
			if (!EqualityComparer<BroadcastWindowLayoutMode>.Default.Equals(_broadcastLayoutMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastLayoutMode);
				_broadcastLayoutMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastLayoutMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBroadcastWindowFixedPosition
	{
		get
		{
			return _isBroadcastWindowFixedPosition;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isBroadcastWindowFixedPosition, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBroadcastWindowFixedPosition);
				_isBroadcastWindowFixedPosition = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBroadcastWindowFixedPosition);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public Rect? CustomBroadcastWindowRect
	{
		get
		{
			return _customBroadcastWindowRect;
		}
		set
		{
			if (!EqualityComparer<Rect?>.Default.Equals(_customBroadcastWindowRect, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CustomBroadcastWindowRect);
				_customBroadcastWindowRect = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CustomBroadcastWindowRect);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsBroadcastWindowPaused
	{
		get
		{
			return _isBroadcastWindowPaused;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isBroadcastWindowPaused, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsBroadcastWindowPaused);
				_isBroadcastWindowPaused = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsBroadcastWindowPaused);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsWindowCaptureBroadcast
	{
		get
		{
			return _isWindowCaptureBroadcast;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isWindowCaptureBroadcast, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsWindowCaptureBroadcast);
				_isWindowCaptureBroadcast = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsWindowCaptureBroadcast);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRegionBroadcast
	{
		get
		{
			return _isRegionBroadcast;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRegionBroadcast, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRegionBroadcast);
				_isRegionBroadcast = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRegionBroadcast);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public Rectangle? RegionCropRect
	{
		get
		{
			return _regionCropRect;
		}
		set
		{
			if (!EqualityComparer<Rectangle?>.Default.Equals(_regionCropRect, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RegionCropRect);
				_regionCropRect = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RegionCropRect);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsMouseFocusLocked
	{
		get
		{
			return _isMouseFocusLocked;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isMouseFocusLocked, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsMouseFocusLocked);
				_isMouseFocusLocked = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsMouseFocusLocked);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AllowStudentBroadcastRecord
	{
		get
		{
			return _allowStudentBroadcastRecord;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_allowStudentBroadcastRecord, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AllowStudentBroadcastRecord);
				_allowStudentBroadcastRecord = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AllowStudentBroadcastRecord);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AllowStudentBroadcastYield
	{
		get
		{
			return _allowStudentBroadcastYield;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_allowStudentBroadcastYield, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AllowStudentBroadcastYield);
				_allowStudentBroadcastYield = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AllowStudentBroadcastYield);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AllowStudentWindowAdjust
	{
		get
		{
			return _allowStudentWindowAdjust;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_allowStudentWindowAdjust, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AllowStudentWindowAdjust);
				_allowStudentWindowAdjust = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AllowStudentWindowAdjust);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasSelectedStudents
	{
		get
		{
			return _hasSelectedStudents;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasSelectedStudents, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasSelectedStudents);
				_hasSelectedStudents = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasSelectedStudents);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasSelectedOnlineDevices
	{
		get
		{
			return _hasSelectedOnlineDevices;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasSelectedOnlineDevices, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasSelectedOnlineDevices);
				_hasSelectedOnlineDevices = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasSelectedOnlineDevices);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasSelectedOfflineDevices
	{
		get
		{
			return _hasSelectedOfflineDevices;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasSelectedOfflineDevices, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasSelectedOfflineDevices);
				_hasSelectedOfflineDevices = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasSelectedOfflineDevices);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SelectedCountText
	{
		get
		{
			return _selectedCountText;
		}
		[MemberNotNull("_selectedCountText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_selectedCountText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedCountText);
				_selectedCountText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedCountText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastFrameRate
	{
		get
		{
			return _broadcastFrameRate;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastFrameRate, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastFrameRate);
				_broadcastFrameRate = value;
				OnBroadcastFrameRateChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastFrameRate);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastBitrateKbps
	{
		get
		{
			return _broadcastBitrateKbps;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastBitrateKbps, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastBitrateKbps);
				_broadcastBitrateKbps = value;
				OnBroadcastBitrateKbpsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastBitrateKbps);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastCrf
	{
		get
		{
			return _broadcastCrf;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastCrf, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastCrf);
				_broadcastCrf = value;
				OnBroadcastCrfChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastCrf);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool BroadcastUseCrf
	{
		get
		{
			return _broadcastUseCrf;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_broadcastUseCrf, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastUseCrf);
				_broadcastUseCrf = value;
				OnBroadcastUseCrfChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastUseCrf);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastCaptureMode
	{
		get
		{
			return _broadcastCaptureMode;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastCaptureMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastCaptureMode);
				_broadcastCaptureMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastCaptureMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastEncoderType
	{
		get
		{
			return _broadcastEncoderType;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastEncoderType, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastEncoderType);
				_broadcastEncoderType = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastEncoderType);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastEncoderPreset
	{
		get
		{
			return _broadcastEncoderPreset;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastEncoderPreset, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastEncoderPreset);
				_broadcastEncoderPreset = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastEncoderPreset);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastKeyframeInterval
	{
		get
		{
			return _broadcastKeyframeInterval;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastKeyframeInterval, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastKeyframeInterval);
				_broadcastKeyframeInterval = value;
				OnBroadcastKeyframeIntervalChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastKeyframeInterval);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastMonitorIndex
	{
		get
		{
			return _broadcastMonitorIndex;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastMonitorIndex, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastMonitorIndex);
				_broadcastMonitorIndex = value;
				OnBroadcastMonitorIndexChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastMonitorIndex);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastFocusWidth
	{
		get
		{
			return _broadcastFocusWidth;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastFocusWidth, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastFocusWidth);
				_broadcastFocusWidth = value;
				OnBroadcastFocusWidthChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastFocusWidth);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastFocusHeight
	{
		get
		{
			return _broadcastFocusHeight;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastFocusHeight, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastFocusHeight);
				_broadcastFocusHeight = value;
				OnBroadcastFocusHeightChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastFocusHeight);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastFocusPercent
	{
		get
		{
			return _broadcastFocusPercent;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastFocusPercent, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastFocusPercent);
				_broadcastFocusPercent = value;
				OnBroadcastFocusPercentChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastFocusPercent);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ActiveFocusPreset
	{
		get
		{
			return _activeFocusPreset;
		}
		[MemberNotNull("_activeFocusPreset")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_activeFocusPreset, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveFocusPreset);
				_activeFocusPreset = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveFocusPreset);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastNetworkMode
	{
		get
		{
			return _broadcastNetworkMode;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastNetworkMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastNetworkMode);
				_broadcastNetworkMode = value;
				OnBroadcastNetworkModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastNetworkMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string BroadcastTargetAddress
	{
		get
		{
			return _broadcastTargetAddress;
		}
		[MemberNotNull("_broadcastTargetAddress")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_broadcastTargetAddress, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastTargetAddress);
				_broadcastTargetAddress = value;
				OnBroadcastTargetAddressChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastTargetAddress);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int TcpFallbackJpegQuality
	{
		get
		{
			return _tcpFallbackJpegQuality;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_tcpFallbackJpegQuality, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TcpFallbackJpegQuality);
				_tcpFallbackJpegQuality = value;
				OnTcpFallbackJpegQualityChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TcpFallbackJpegQuality);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableBroadcastAttentionCheck
	{
		get
		{
			return _enableBroadcastAttentionCheck;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableBroadcastAttentionCheck, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableBroadcastAttentionCheck);
				_enableBroadcastAttentionCheck = value;
				OnEnableBroadcastAttentionCheckChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableBroadcastAttentionCheck);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastAttentionCheckMinMinutes
	{
		get
		{
			return _broadcastAttentionCheckMinMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastAttentionCheckMinMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastAttentionCheckMinMinutes);
				_broadcastAttentionCheckMinMinutes = value;
				OnBroadcastAttentionCheckMinMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastAttentionCheckMinMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastAttentionCheckMaxMinutes
	{
		get
		{
			return _broadcastAttentionCheckMaxMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastAttentionCheckMaxMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastAttentionCheckMaxMinutes);
				_broadcastAttentionCheckMaxMinutes = value;
				OnBroadcastAttentionCheckMaxMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastAttentionCheckMaxMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastAttentionCheckTimeoutSeconds
	{
		get
		{
			return _broadcastAttentionCheckTimeoutSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastAttentionCheckTimeoutSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastAttentionCheckTimeoutSeconds);
				_broadcastAttentionCheckTimeoutSeconds = value;
				OnBroadcastAttentionCheckTimeoutSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastAttentionCheckTimeoutSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastAttentionCheckRewardPoints
	{
		get
		{
			return _broadcastAttentionCheckRewardPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastAttentionCheckRewardPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastAttentionCheckRewardPoints);
				_broadcastAttentionCheckRewardPoints = value;
				OnBroadcastAttentionCheckRewardPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastAttentionCheckRewardPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastAttentionCheckPenaltyPoints
	{
		get
		{
			return _broadcastAttentionCheckPenaltyPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastAttentionCheckPenaltyPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastAttentionCheckPenaltyPoints);
				_broadcastAttentionCheckPenaltyPoints = value;
				OnBroadcastAttentionCheckPenaltyPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastAttentionCheckPenaltyPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableExamAttentionCheck
	{
		get
		{
			return _enableExamAttentionCheck;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableExamAttentionCheck, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableExamAttentionCheck);
				_enableExamAttentionCheck = value;
				OnEnableExamAttentionCheckChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableExamAttentionCheck);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ExamAttentionCheckIdleMinutes
	{
		get
		{
			return _examAttentionCheckIdleMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_examAttentionCheckIdleMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExamAttentionCheckIdleMinutes);
				_examAttentionCheckIdleMinutes = value;
				OnExamAttentionCheckIdleMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExamAttentionCheckIdleMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ExamAttentionCheckHighTrustMinutes
	{
		get
		{
			return _examAttentionCheckHighTrustMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_examAttentionCheckHighTrustMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExamAttentionCheckHighTrustMinutes);
				_examAttentionCheckHighTrustMinutes = value;
				OnExamAttentionCheckHighTrustMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExamAttentionCheckHighTrustMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ExamAttentionCheckTimeoutSeconds
	{
		get
		{
			return _examAttentionCheckTimeoutSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_examAttentionCheckTimeoutSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExamAttentionCheckTimeoutSeconds);
				_examAttentionCheckTimeoutSeconds = value;
				OnExamAttentionCheckTimeoutSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExamAttentionCheckTimeoutSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ExamAttentionCheckPenaltyPoints
	{
		get
		{
			return _examAttentionCheckPenaltyPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_examAttentionCheckPenaltyPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExamAttentionCheckPenaltyPoints);
				_examAttentionCheckPenaltyPoints = value;
				OnExamAttentionCheckPenaltyPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExamAttentionCheckPenaltyPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ExamAttentionCheckRewardPoints
	{
		get
		{
			return _examAttentionCheckRewardPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_examAttentionCheckRewardPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExamAttentionCheckRewardPoints);
				_examAttentionCheckRewardPoints = value;
				OnExamAttentionCheckRewardPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExamAttentionCheckRewardPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ActiveBroadcastPreset
	{
		get
		{
			return _activeBroadcastPreset;
		}
		[MemberNotNull("_activeBroadcastPreset")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_activeBroadcastPreset, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveBroadcastPreset);
				_activeBroadcastPreset = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveBroadcastPreset);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int BroadcastFocusEdgeThreshold
	{
		get
		{
			return _broadcastFocusEdgeThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_broadcastFocusEdgeThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BroadcastFocusEdgeThreshold);
				_broadcastFocusEdgeThreshold = value;
				OnBroadcastFocusEdgeThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BroadcastFocusEdgeThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowMouseFocusOverlay
	{
		get
		{
			return _showMouseFocusOverlay;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showMouseFocusOverlay, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowMouseFocusOverlay);
				_showMouseFocusOverlay = value;
				OnShowMouseFocusOverlayChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowMouseFocusOverlay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ViewMode
	{
		get
		{
			return _viewMode;
		}
		[MemberNotNull("_viewMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_viewMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ViewMode);
				_viewMode = value;
				OnViewModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ViewMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double SeatMapZoomRatio
	{
		get
		{
			return _seatMapZoomRatio;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_seatMapZoomRatio, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SeatMapZoomRatio);
				_seatMapZoomRatio = value;
				OnSeatMapZoomRatioChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SeatMapZoomRatio);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentLabelMode
	{
		get
		{
			return _studentLabelMode;
		}
		[MemberNotNull("_studentLabelMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentLabelMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentLabelMode);
				_studentLabelMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentLabelMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsDebugMode
	{
		get
		{
			return _isDebugMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isDebugMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsDebugMode);
				_isDebugMode = value;
				OnIsDebugModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsDebugMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsWriteDebugLog
	{
		get
		{
			return _isWriteDebugLog;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isWriteDebugLog, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsWriteDebugLog);
				_isWriteDebugLog = value;
				OnIsWriteDebugLogChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsWriteDebugLog);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsLoggingEnabled
	{
		get
		{
			return _isLoggingEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isLoggingEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsLoggingEnabled);
				_isLoggingEnabled = value;
				OnIsLoggingEnabledChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsLoggingEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool MonitorStudentIdle
	{
		get
		{
			return _monitorStudentIdle;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_monitorStudentIdle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MonitorStudentIdle);
				_monitorStudentIdle = value;
				OnMonitorStudentIdleChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MonitorStudentIdle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool NotifyStudentScore
	{
		get
		{
			return _notifyStudentScore;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_notifyStudentScore, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NotifyStudentScore);
				_notifyStudentScore = value;
				OnNotifyStudentScoreChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NotifyStudentScore);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int RemoteControlRefreshSetting
	{
		get
		{
			return _remoteControlRefreshSetting;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_remoteControlRefreshSetting, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RemoteControlRefreshSetting);
				_remoteControlRefreshSetting = value;
				OnRemoteControlRefreshSettingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RemoteControlRefreshSetting);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int RemoteControlQualitySetting
	{
		get
		{
			return _remoteControlQualitySetting;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_remoteControlQualitySetting, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RemoteControlQualitySetting);
				_remoteControlQualitySetting = value;
				OnRemoteControlQualitySettingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RemoteControlQualitySetting);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ProcessBlacklistText
	{
		get
		{
			return _processBlacklistText;
		}
		[MemberNotNull("_processBlacklistText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_processBlacklistText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ProcessBlacklistText);
				_processBlacklistText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ProcessBlacklistText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme1
	{
		get
		{
			return _enableScheme1;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme1, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme1);
				_enableScheme1 = value;
				OnEnableScheme1Changed(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme1);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme2
	{
		get
		{
			return _enableScheme2;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme2, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme2);
				_enableScheme2 = value;
				OnEnableScheme2Changed(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme2);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme3
	{
		get
		{
			return _enableScheme3;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme3, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme3);
				_enableScheme3 = value;
				OnEnableScheme3Changed(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme3);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme9
	{
		get
		{
			return _enableScheme9;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme9, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme9);
				_enableScheme9 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme9);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme10
	{
		get
		{
			return _enableScheme10;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme10, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme10);
				_enableScheme10 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme10);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableSchemeABCCombined
	{
		get
		{
			return _enableSchemeABCCombined;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableSchemeABCCombined, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableSchemeABCCombined);
				_enableSchemeABCCombined = value;
				OnEnableSchemeABCCombinedChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableSchemeABCCombined);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeACoverageThreshold
	{
		get
		{
			return _schemeACoverageThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeACoverageThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeACoverageThreshold);
				_schemeACoverageThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeACoverageThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeAMouseRangeThreshold
	{
		get
		{
			return _schemeAMouseRangeThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeAMouseRangeThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeAMouseRangeThreshold);
				_schemeAMouseRangeThreshold = value;
				OnSchemeAMouseRangeThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeAMouseRangeThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeBRhythmThreshold
	{
		get
		{
			return _schemeBRhythmThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeBRhythmThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBRhythmThreshold);
				_schemeBRhythmThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBRhythmThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeBFewKeysThreshold
	{
		get
		{
			return _schemeBFewKeysThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeBFewKeysThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBFewKeysThreshold);
				_schemeBFewKeysThreshold = value;
				OnSchemeBFewKeysThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBFewKeysThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool SchemeBFewKeysCombineMouse
	{
		get
		{
			return _schemeBFewKeysCombineMouse;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_schemeBFewKeysCombineMouse, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBFewKeysCombineMouse);
				_schemeBFewKeysCombineMouse = value;
				OnSchemeBFewKeysCombineMouseChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBFewKeysCombineMouse);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeBFewKeysMouseThreshold
	{
		get
		{
			return _schemeBFewKeysMouseThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeBFewKeysMouseThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBFewKeysMouseThreshold);
				_schemeBFewKeysMouseThreshold = value;
				OnSchemeBFewKeysMouseThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBFewKeysMouseThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float SchemeBSameKeyRatio
	{
		get
		{
			return _schemeBSameKeyRatio;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_schemeBSameKeyRatio, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBSameKeyRatio);
				_schemeBSameKeyRatio = value;
				OnSchemeBSameKeyRatioChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBSameKeyRatio);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double SchemeBLongHoldMs
	{
		get
		{
			return _schemeBLongHoldMs;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_schemeBLongHoldMs, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeBLongHoldMs);
				_schemeBLongHoldMs = value;
				OnSchemeBLongHoldMsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeBLongHoldMs);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeCSwitchThreshold
	{
		get
		{
			return _schemeCSwitchThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeCSwitchThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeCSwitchThreshold);
				_schemeCSwitchThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeCSwitchThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeCSwitchMinThreshold
	{
		get
		{
			return _schemeCSwitchMinThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeCSwitchMinThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeCSwitchMinThreshold);
				_schemeCSwitchMinThreshold = value;
				OnSchemeCSwitchMinThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeCSwitchMinThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleExcludeApps
	{
		get
		{
			return _idleExcludeApps;
		}
		[MemberNotNull("_idleExcludeApps")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleExcludeApps, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleExcludeApps);
				_idleExcludeApps = value;
				OnIdleExcludeAppsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleExcludeApps);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleOnlyApps
	{
		get
		{
			return _idleOnlyApps;
		}
		[MemberNotNull("_idleOnlyApps")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleOnlyApps, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleOnlyApps);
				_idleOnlyApps = value;
				OnIdleOnlyAppsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleOnlyApps);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int IdlePenaltyDelayMinutes
	{
		get
		{
			return _idlePenaltyDelayMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_idlePenaltyDelayMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdlePenaltyDelayMinutes);
				_idlePenaltyDelayMinutes = value;
				OnIdlePenaltyDelayMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdlePenaltyDelayMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int IdlePenaltyPoints
	{
		get
		{
			return _idlePenaltyPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_idlePenaltyPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdlePenaltyPoints);
				_idlePenaltyPoints = value;
				OnIdlePenaltyPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdlePenaltyPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int IdlePenaltyIntervalMinutes
	{
		get
		{
			return _idlePenaltyIntervalMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_idlePenaltyIntervalMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdlePenaltyIntervalMinutes);
				_idlePenaltyIntervalMinutes = value;
				OnIdlePenaltyIntervalMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdlePenaltyIntervalMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableIdleActiveTimeWindow
	{
		get
		{
			return _enableIdleActiveTimeWindow;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableIdleActiveTimeWindow, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableIdleActiveTimeWindow);
				_enableIdleActiveTimeWindow = value;
				OnEnableIdleActiveTimeWindowChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableIdleActiveTimeWindow);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleActiveTimeRanges
	{
		get
		{
			return _idleActiveTimeRanges;
		}
		[MemberNotNull("_idleActiveTimeRanges")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleActiveTimeRanges, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleActiveTimeRanges);
				_idleActiveTimeRanges = value;
				OnIdleActiveTimeRangesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleActiveTimeRanges);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableIdleBreakTimeSkip
	{
		get
		{
			return _enableIdleBreakTimeSkip;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableIdleBreakTimeSkip, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableIdleBreakTimeSkip);
				_enableIdleBreakTimeSkip = value;
				OnEnableIdleBreakTimeSkipChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableIdleBreakTimeSkip);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleBreakTimeRanges
	{
		get
		{
			return _idleBreakTimeRanges;
		}
		[MemberNotNull("_idleBreakTimeRanges")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleBreakTimeRanges, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleBreakTimeRanges);
				_idleBreakTimeRanges = value;
				OnIdleBreakTimeRangesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleBreakTimeRanges);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ActiveRewardMinutes
	{
		get
		{
			return _activeRewardMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_activeRewardMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveRewardMinutes);
				_activeRewardMinutes = value;
				OnActiveRewardMinutesChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveRewardMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ActiveRewardPoints
	{
		get
		{
			return _activeRewardPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_activeRewardPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveRewardPoints);
				_activeRewardPoints = value;
				OnActiveRewardPointsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveRewardPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeIDeductPoints
	{
		get
		{
			return _schemeIDeductPoints;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeIDeductPoints, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeIDeductPoints);
				_schemeIDeductPoints = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeIDeductPoints);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SchemeICooldownMinutes
	{
		get
		{
			return _schemeICooldownMinutes;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_schemeICooldownMinutes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SchemeICooldownMinutes);
				_schemeICooldownMinutes = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SchemeICooldownMinutes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableImmediateDeductOnABCCombined
	{
		get
		{
			return _enableImmediateDeductOnABCCombined;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableImmediateDeductOnABCCombined, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableImmediateDeductOnABCCombined);
				_enableImmediateDeductOnABCCombined = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableImmediateDeductOnABCCombined);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool PauseIdlePenaltyWhileScriptSuspected
	{
		get
		{
			return _pauseIdlePenaltyWhileScriptSuspected;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_pauseIdlePenaltyWhileScriptSuspected, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PauseIdlePenaltyWhileScriptSuspected);
				_pauseIdlePenaltyWhileScriptSuspected = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PauseIdlePenaltyWhileScriptSuspected);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme4
	{
		get
		{
			return _enableScheme4;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme4, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme4);
				_enableScheme4 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme4);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float InjectedInputRatioThreshold
	{
		get
		{
			return _injectedInputRatioThreshold;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_injectedInputRatioThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.InjectedInputRatioThreshold);
				_injectedInputRatioThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.InjectedInputRatioThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public float ToggleKeyRatioThreshold
	{
		get
		{
			return _toggleKeyRatioThreshold;
		}
		set
		{
			if (!EqualityComparer<float>.Default.Equals(_toggleKeyRatioThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ToggleKeyRatioThreshold);
				_toggleKeyRatioThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ToggleKeyRatioThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double EventIntervalCVThreshold
	{
		get
		{
			return _eventIntervalCVThreshold;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_eventIntervalCVThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EventIntervalCVThreshold);
				_eventIntervalCVThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EventIntervalCVThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ExtraSuspiciousProcesses
	{
		get
		{
			return _extraSuspiciousProcesses;
		}
		[MemberNotNull("_extraSuspiciousProcesses")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_extraSuspiciousProcesses, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExtraSuspiciousProcesses);
				_extraSuspiciousProcesses = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExtraSuspiciousProcesses);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableClickFrequencyDetection
	{
		get
		{
			return _enableClickFrequencyDetection;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableClickFrequencyDetection, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableClickFrequencyDetection);
				_enableClickFrequencyDetection = value;
				OnEnableClickFrequencyDetectionChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableClickFrequencyDetection);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ClickFrequency20SecThreshold
	{
		get
		{
			return _clickFrequency20SecThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_clickFrequency20SecThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClickFrequency20SecThreshold);
				_clickFrequency20SecThreshold = value;
				OnClickFrequency20SecThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClickFrequency20SecThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int PeakClicksPerSecondThreshold
	{
		get
		{
			return _peakClicksPerSecondThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_peakClicksPerSecondThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.PeakClicksPerSecondThreshold);
				_peakClicksPerSecondThreshold = value;
				OnPeakClicksPerSecondThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.PeakClicksPerSecondThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ClickFrequency5SecThreshold
	{
		get
		{
			return _clickFrequency5SecThreshold;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_clickFrequency5SecThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClickFrequency5SecThreshold);
				_clickFrequency5SecThreshold = value;
				OnClickFrequency5SecThresholdChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClickFrequency5SecThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ClickFrequencyWarningBufferSeconds
	{
		get
		{
			return _clickFrequencyWarningBufferSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_clickFrequencyWarningBufferSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClickFrequencyWarningBufferSeconds);
				_clickFrequencyWarningBufferSeconds = value;
				OnClickFrequencyWarningBufferSecondsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClickFrequencyWarningBufferSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleDetectMode
	{
		get
		{
			return _idleDetectMode;
		}
		[MemberNotNull("_idleDetectMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleDetectMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleDetectMode);
				_idleDetectMode = value;
				OnIdleDetectModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleDetectMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme6
	{
		get
		{
			return _enableScheme6;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme6, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme6);
				_enableScheme6 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme6);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int WindowStaleThresholdSeconds
	{
		get
		{
			return _windowStaleThresholdSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_windowStaleThresholdSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.WindowStaleThresholdSeconds);
				_windowStaleThresholdSeconds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.WindowStaleThresholdSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int WindowStaleCoverageMaxPct
	{
		get
		{
			return _windowStaleCoverageMaxPct;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_windowStaleCoverageMaxPct, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.WindowStaleCoverageMaxPct);
				_windowStaleCoverageMaxPct = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.WindowStaleCoverageMaxPct);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme7
	{
		get
		{
			return _enableScheme7;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme7, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme7);
				_enableScheme7 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme7);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double WindowCyclingCVThreshold
	{
		get
		{
			return _windowCyclingCVThreshold;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_windowCyclingCVThreshold, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.WindowCyclingCVThreshold);
				_windowCyclingCVThreshold = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.WindowCyclingCVThreshold);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableScheme8
	{
		get
		{
			return _enableScheme8;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableScheme8, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableScheme8);
				_enableScheme8 = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableScheme8);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ScreenFreezeThresholdSeconds
	{
		get
		{
			return _screenFreezeThresholdSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_screenFreezeThresholdSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ScreenFreezeThresholdSeconds);
				_screenFreezeThresholdSeconds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ScreenFreezeThresholdSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int AlertIdleThresholdSeconds
	{
		get
		{
			return _alertIdleThresholdSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_alertIdleThresholdSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AlertIdleThresholdSeconds);
				_alertIdleThresholdSeconds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AlertIdleThresholdSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int AlertMinOpsCount
	{
		get
		{
			return _alertMinOpsCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_alertMinOpsCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AlertMinOpsCount);
				_alertMinOpsCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AlertMinOpsCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int AlertMinWindowSwitches
	{
		get
		{
			return _alertMinWindowSwitches;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_alertMinWindowSwitches, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AlertMinWindowSwitches);
				_alertMinWindowSwitches = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AlertMinWindowSwitches);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowAlertSettingsPanel
	{
		get
		{
			return _showAlertSettingsPanel;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showAlertSettingsPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowAlertSettingsPanel);
				_showAlertSettingsPanel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowAlertSettingsPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SelectedThemeIndex
	{
		get
		{
			return _selectedThemeIndex;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_selectedThemeIndex, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedThemeIndex);
				_selectedThemeIndex = value;
				OnSelectedThemeIndexChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedThemeIndex);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseMachineId
	{
		get
		{
			return _licenseMachineId;
		}
		[MemberNotNull("_licenseMachineId")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseMachineId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseMachineId);
				_licenseMachineId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseMachineId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseStatusText
	{
		get
		{
			return _licenseStatusText;
		}
		[MemberNotNull("_licenseStatusText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseStatusText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseStatusText);
				_licenseStatusText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseStatusText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseExpiresText
	{
		get
		{
			return _licenseExpiresText;
		}
		[MemberNotNull("_licenseExpiresText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseExpiresText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseExpiresText);
				_licenseExpiresText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseExpiresText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseMode
	{
		get
		{
			return _licenseMode;
		}
		[MemberNotNull("_licenseMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseMode);
				_licenseMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseMaxNodes
	{
		get
		{
			return _licenseMaxNodes;
		}
		[MemberNotNull("_licenseMaxNodes")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseMaxNodes, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseMaxNodes);
				_licenseMaxNodes = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseMaxNodes);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseSchoolName
	{
		get
		{
			return _licenseSchoolName;
		}
		[MemberNotNull("_licenseSchoolName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseSchoolName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseSchoolName);
				_licenseSchoolName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseSchoolName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseDeviceCount
	{
		get
		{
			return _licenseDeviceCount;
		}
		[MemberNotNull("_licenseDeviceCount")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseDeviceCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseDeviceCount);
				_licenseDeviceCount = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseDeviceCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LicenseStudentLimit
	{
		get
		{
			return _licenseStudentLimit;
		}
		[MemberNotNull("_licenseStudentLimit")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_licenseStudentLimit, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LicenseStudentLimit);
				_licenseStudentLimit = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LicenseStudentLimit);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string StudentSortMode
	{
		get
		{
			return _studentSortMode;
		}
		[MemberNotNull("_studentSortMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_studentSortMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.StudentSortMode);
				_studentSortMode = value;
				OnStudentSortModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.StudentSortMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowSortPanel
	{
		get
		{
			return _showSortPanel;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showSortPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowSortPanel);
				_showSortPanel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowSortPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowInfoPanel
	{
		get
		{
			return _showInfoPanel;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showInfoPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowInfoPanel);
				_showInfoPanel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowInfoPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHomeworkPanelExpanded
	{
		get
		{
			return _isHomeworkPanelExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHomeworkPanelExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHomeworkPanelExpanded);
				_isHomeworkPanelExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHomeworkPanelExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool EnableLoginGrouping
	{
		get
		{
			return _enableLoginGrouping;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_enableLoginGrouping, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.EnableLoginGrouping);
				_enableLoginGrouping = value;
				OnEnableLoginGroupingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.EnableLoginGrouping);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowAbsentStudents
	{
		get
		{
			return _showAbsentStudents;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showAbsentStudents, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowAbsentStudents);
				_showAbsentStudents = value;
				OnShowAbsentStudentsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowAbsentStudents);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool RequireMinOnlineForReport
	{
		get
		{
			return _requireMinOnlineForReport;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_requireMinOnlineForReport, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RequireMinOnlineForReport);
				_requireMinOnlineForReport = value;
				OnRequireMinOnlineForReportChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RequireMinOnlineForReport);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldStudentId
	{
		get
		{
			return _showFieldStudentId;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldStudentId, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldStudentId);
				_showFieldStudentId = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldStudentId);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldStudentName
	{
		get
		{
			return _showFieldStudentName;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldStudentName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldStudentName);
				_showFieldStudentName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldStudentName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldPerformance
	{
		get
		{
			return _showFieldPerformance;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldPerformance, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldPerformance);
				_showFieldPerformance = value;
				OnShowFieldPerformanceChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldPerformance);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool AutoRequestPerformance
	{
		get
		{
			return _autoRequestPerformance;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_autoRequestPerformance, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AutoRequestPerformance);
				_autoRequestPerformance = value;
				OnAutoRequestPerformanceChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AutoRequestPerformance);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldIpAddress
	{
		get
		{
			return _showFieldIpAddress;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldIpAddress, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldIpAddress);
				_showFieldIpAddress = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldIpAddress);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldMachineName
	{
		get
		{
			return _showFieldMachineName;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldMachineName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldMachineName);
				_showFieldMachineName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldMachineName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowFieldActivityScore
	{
		get
		{
			return _showFieldActivityScore;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showFieldActivityScore, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowFieldActivityScore);
				_showFieldActivityScore = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowFieldActivityScore);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double ThumbnailScale
	{
		get
		{
			return _thumbnailScale;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_thumbnailScale, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ThumbnailScale);
				_thumbnailScale = value;
				OnThumbnailScaleChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ThumbnailScale);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double AvatarScaleValue
	{
		get
		{
			return _avatarScaleValue;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_avatarScaleValue, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AvatarScaleValue);
				_avatarScaleValue = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AvatarScaleValue);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public double AvatarYOffsetValue
	{
		get
		{
			return _avatarYOffsetValue;
		}
		set
		{
			if (!EqualityComparer<double>.Default.Equals(_avatarYOffsetValue, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AvatarYOffsetValue);
				_avatarYOffsetValue = value;
				OnAvatarYOffsetValueChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AvatarYOffsetValue);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ThumbnailZoomLevel
	{
		get
		{
			return _thumbnailZoomLevel;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_thumbnailZoomLevel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ThumbnailZoomLevel);
				_thumbnailZoomLevel = value;
				OnThumbnailZoomLevelChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ThumbnailZoomLevel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ActiveSidebarPanel
	{
		get
		{
			return _activeSidebarPanel;
		}
		[MemberNotNull("_activeSidebarPanel")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_activeSidebarPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveSidebarPanel);
				_activeSidebarPanel = value;
				OnActiveSidebarPanelChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveSidebarPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ActiveRightPanel
	{
		get
		{
			return _activeRightPanel;
		}
		[MemberNotNull("_activeRightPanel")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_activeRightPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ActiveRightPanel);
				_activeRightPanel = value;
				OnActiveRightPanelChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ActiveRightPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int OverviewAutoReturnSeconds
	{
		get
		{
			return _overviewAutoReturnSeconds;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_overviewAutoReturnSeconds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.OverviewAutoReturnSeconds);
				_overviewAutoReturnSeconds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.OverviewAutoReturnSeconds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HandRaiseTabMode
	{
		get
		{
			return _handRaiseTabMode;
		}
		[MemberNotNull("_handRaiseTabMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_handRaiseTabMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HandRaiseTabMode);
				_handRaiseTabMode = value;
				OnHandRaiseTabModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HandRaiseTabMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string FileDistributePath
	{
		get
		{
			return _fileDistributePath;
		}
		[MemberNotNull("_fileDistributePath")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_fileDistributePath, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.FileDistributePath);
				_fileDistributePath = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FileDistributePath);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkTitle
	{
		get
		{
			return _homeworkTitle;
		}
		[MemberNotNull("_homeworkTitle")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkTitle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkTitle);
				_homeworkTitle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkTitle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkSavePath
	{
		get
		{
			return _homeworkSavePath;
		}
		[MemberNotNull("_homeworkSavePath")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkSavePath, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkSavePath);
				_homeworkSavePath = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkSavePath);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> CollectedFiles
	{
		get
		{
			return _collectedFiles;
		}
		[MemberNotNull("_collectedFiles")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_collectedFiles, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.CollectedFiles);
				_collectedFiles = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.CollectedFiles);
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
	public string HomeworkNamingMode
	{
		get
		{
			return _homeworkNamingMode;
		}
		[MemberNotNull("_homeworkNamingMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkNamingMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkNamingMode);
				_homeworkNamingMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkNamingMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int HomeworkMaxFileSizeMB
	{
		get
		{
			return _homeworkMaxFileSizeMB;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_homeworkMaxFileSizeMB, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkMaxFileSizeMB);
				_homeworkMaxFileSizeMB = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkMaxFileSizeMB);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsCollectingHomework
	{
		get
		{
			return _isCollectingHomework;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isCollectingHomework, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsCollectingHomework);
				_isCollectingHomework = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsCollectingHomework);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<HomeworkSubmissionInfo> HomeworkSubmissions
	{
		get
		{
			return _homeworkSubmissions;
		}
		[MemberNotNull("_homeworkSubmissions")]
		set
		{
			if (!EqualityComparer<ObservableCollection<HomeworkSubmissionInfo>>.Default.Equals(_homeworkSubmissions, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkSubmissions);
				_homeworkSubmissions = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkSubmissions);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHomeworkListView
	{
		get
		{
			return _isHomeworkListView;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHomeworkListView, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHomeworkListView);
				_isHomeworkListView = value;
				OnIsHomeworkListViewChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHomeworkListView);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string HomeworkSortMode
	{
		get
		{
			return _homeworkSortMode;
		}
		[MemberNotNull("_homeworkSortMode")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_homeworkSortMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HomeworkSortMode);
				_homeworkSortMode = value;
				OnHomeworkSortModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HomeworkSortMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool ShowHomeworkSortPanel
	{
		get
		{
			return _showHomeworkSortPanel;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_showHomeworkSortPanel, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShowHomeworkSortPanel);
				_showHomeworkSortPanel = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShowHomeworkSortPanel);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string TerminateForbiddenWords
	{
		get
		{
			return _terminateForbiddenWords;
		}
		[MemberNotNull("_terminateForbiddenWords")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_terminateForbiddenWords, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.TerminateForbiddenWords);
				_terminateForbiddenWords = value;
				OnTerminateForbiddenWordsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.TerminateForbiddenWords);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsDnsApplied
	{
		get
		{
			return _isDnsApplied;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isDnsApplied, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsDnsApplied);
				_isDnsApplied = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsDnsApplied);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string DnsPrimary
	{
		get
		{
			return _dnsPrimary;
		}
		[MemberNotNull("_dnsPrimary")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_dnsPrimary, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DnsPrimary);
				_dnsPrimary = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DnsPrimary);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string DnsSecondary
	{
		get
		{
			return _dnsSecondary;
		}
		[MemberNotNull("_dnsSecondary")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_dnsSecondary, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DnsSecondary);
				_dnsSecondary = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DnsSecondary);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool GatewayDisabled
	{
		get
		{
			return _gatewayDisabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_gatewayDisabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.GatewayDisabled);
				_gatewayDisabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.GatewayDisabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool DisableStudentWifi
	{
		get
		{
			return _disableStudentWifi;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_disableStudentWifi, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DisableStudentWifi);
				_disableStudentWifi = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DisableStudentWifi);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool KeepStudentEthernetEnabled
	{
		get
		{
			return _keepStudentEthernetEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_keepStudentEthernetEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.KeepStudentEthernetEnabled);
				_keepStudentEthernetEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.KeepStudentEthernetEnabled);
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
	public ObservableCollection<string> ChatMessages
	{
		get
		{
			return _chatMessages;
		}
		[MemberNotNull("_chatMessages")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_chatMessages, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatMessages);
				_chatMessages = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatMessages);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ChatItem> ChatItems
	{
		get
		{
			return _chatItems;
		}
		[MemberNotNull("_chatItems")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ChatItem>>.Default.Equals(_chatItems, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatItems);
				_chatItems = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatItems);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsPrivateChatMode
	{
		get
		{
			return _isPrivateChatMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isPrivateChatMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsPrivateChatMode);
				_isPrivateChatMode = value;
				OnIsPrivateChatModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsPrivateChatMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public DeviceInfo? ChatTargetDevice
	{
		get
		{
			return _chatTargetDevice;
		}
		set
		{
			if (!EqualityComparer<DeviceInfo>.Default.Equals(_chatTargetDevice, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatTargetDevice);
				_chatTargetDevice = value;
				OnChatTargetDeviceChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatTargetDevice);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsClassroomChatMode
	{
		get
		{
			return _isClassroomChatMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isClassroomChatMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsClassroomChatMode);
				_isClassroomChatMode = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsClassroomChatMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int UnreadBroadcastCount
	{
		get
		{
			return _unreadBroadcastCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_unreadBroadcastCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnreadBroadcastCount);
				_unreadBroadcastCount = value;
				OnUnreadBroadcastCountChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnreadBroadcastCount);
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
	public int UnreadChatCount
	{
		get
		{
			return _unreadChatCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_unreadChatCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnreadChatCount);
				_unreadChatCount = value;
				OnUnreadChatCountChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnreadChatCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int UnreadLeaveCount
	{
		get
		{
			return _unreadLeaveCount;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_unreadLeaveCount, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.UnreadLeaveCount);
				_unreadLeaveCount = value;
				OnUnreadLeaveCountChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.UnreadLeaveCount);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ChatItem> ApprovedLeaveItems
	{
		get
		{
			return _approvedLeaveItems;
		}
		[MemberNotNull("_approvedLeaveItems")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ChatItem>>.Default.Equals(_approvedLeaveItems, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ApprovedLeaveItems);
				_approvedLeaveItems = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ApprovedLeaveItems);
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
	public bool IsExtPanelOpen
	{
		get
		{
			return _isExtPanelOpen;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isExtPanelOpen, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsExtPanelOpen);
				_isExtPanelOpen = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsExtPanelOpen);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsMessagePanelExpanded
	{
		get
		{
			return _isMessagePanelExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isMessagePanelExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsMessagePanelExpanded);
				_isMessagePanelExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsMessagePanelExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ExtPanelTab
	{
		get
		{
			return _extPanelTab;
		}
		[MemberNotNull("_extPanelTab")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_extPanelTab, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ExtPanelTab);
				_extPanelTab = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ExtPanelTab);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsExtLeave);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsExtSession);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ChatItem> LeaveItems
	{
		get
		{
			return _leaveItems;
		}
		[MemberNotNull("_leaveItems")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ChatItem>>.Default.Equals(_leaveItems, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LeaveItems);
				_leaveItems = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LeaveItems);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<ChatSession> ChatSessions
	{
		get
		{
			return _chatSessions;
		}
		[MemberNotNull("_chatSessions")]
		set
		{
			if (!EqualityComparer<ObservableCollection<ChatSession>>.Default.Equals(_chatSessions, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ChatSessions);
				_chatSessions = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ChatSessions);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SelectedFunctionTabIndex
	{
		get
		{
			return _selectedFunctionTabIndex;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_selectedFunctionTabIndex, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedFunctionTabIndex);
				_selectedFunctionTabIndex = value;
				OnSelectedFunctionTabIndexChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedFunctionTabIndex);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<GroupInfo> Groups
	{
		get
		{
			return _groups;
		}
		[MemberNotNull("_groups")]
		set
		{
			if (!EqualityComparer<ObservableCollection<GroupInfo>>.Default.Equals(_groups, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Groups);
				_groups = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Groups);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public GroupInfo? SelectedGroup
	{
		get
		{
			return _selectedGroup;
		}
		set
		{
			if (!EqualityComparer<GroupInfo>.Default.Equals(_selectedGroup, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedGroup);
				_selectedGroup = value;
				OnSelectedGroupChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedGroup);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string NewGroupName
	{
		get
		{
			return _newGroupName;
		}
		[MemberNotNull("_newGroupName")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_newGroupName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NewGroupName);
				_newGroupName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NewGroupName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<NotificationItem> Notifications
	{
		get
		{
			return _notifications;
		}
		[MemberNotNull("_notifications")]
		set
		{
			if (!EqualityComparer<ObservableCollection<NotificationItem>>.Default.Equals(_notifications, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.Notifications);
				_notifications = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.Notifications);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasUnreadNotifications
	{
		get
		{
			return _hasUnreadNotifications;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasUnreadNotifications, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasUnreadNotifications);
				_hasUnreadNotifications = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasUnreadNotifications);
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
	public string ForbiddenWords
	{
		get
		{
			return _forbiddenWords;
		}
		[MemberNotNull("_forbiddenWords")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_forbiddenWords, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ForbiddenWords);
				_forbiddenWords = value;
				OnForbiddenWordsChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ForbiddenWords);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool LenientMode
	{
		get
		{
			return _lenientMode;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_lenientMode, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LenientMode);
				_lenientMode = value;
				OnLenientModeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LenientMode);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsForbiddenWordsEnabled
	{
		get
		{
			return _isForbiddenWordsEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isForbiddenWordsEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsForbiddenWordsEnabled);
				_isForbiddenWordsEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsForbiddenWordsEnabled);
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
	public int RandomCallScope
	{
		get
		{
			return _randomCallScope;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_randomCallScope, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RandomCallScope);
				_randomCallScope = value;
				OnRandomCallScopeChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RandomCallScope);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> HandRaiseNotices
	{
		get
		{
			return _handRaiseNotices;
		}
		[MemberNotNull("_handRaiseNotices")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_handRaiseNotices, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HandRaiseNotices);
				_handRaiseNotices = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HandRaiseNotices);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int ShutdownDelay
	{
		get
		{
			return _shutdownDelay;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_shutdownDelay, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ShutdownDelay);
				_shutdownDelay = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ShutdownDelay);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsAllSilenced
	{
		get
		{
			return _isAllSilenced;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAllSilenced, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAllSilenced);
				_isAllSilenced = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAllSilenced);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsAllBlackScreen
	{
		get
		{
			return _isAllBlackScreen;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAllBlackScreen, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAllBlackScreen);
				_isAllBlackScreen = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAllBlackScreen);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsAllLocked
	{
		get
		{
			return _isAllLocked;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAllLocked, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAllLocked);
				_isAllLocked = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAllLocked);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRecording
	{
		get
		{
			return _isRecording;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRecording, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRecording);
				_isRecording = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRecording);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<RecordingInfo> RecordingHistory
	{
		get
		{
			return _recordingHistory;
		}
		[MemberNotNull("_recordingHistory")]
		set
		{
			if (!EqualityComparer<ObservableCollection<RecordingInfo>>.Default.Equals(_recordingHistory, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RecordingHistory);
				_recordingHistory = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RecordingHistory);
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
				OnSelectedNetworkInterfaceChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedNetworkInterface);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool BindTcpToSelectedAddress
	{
		get
		{
			return _bindTcpToSelectedAddress;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_bindTcpToSelectedAddress, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.BindTcpToSelectedAddress);
				_bindTcpToSelectedAddress = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.BindTcpToSelectedAddress);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClassStatusSearch
	{
		get
		{
			return _classStatusSearch;
		}
		[MemberNotNull("_classStatusSearch")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_classStatusSearch, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassStatusSearch);
				_classStatusSearch = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassStatusSearch);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> ClassStatusMatchingClasses
	{
		get
		{
			return _classStatusMatchingClasses;
		}
		[MemberNotNull("_classStatusMatchingClasses")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_classStatusMatchingClasses, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassStatusMatchingClasses);
				_classStatusMatchingClasses = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassStatusMatchingClasses);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SelectedClassStatusClass
	{
		get
		{
			return _selectedClassStatusClass;
		}
		[MemberNotNull("_selectedClassStatusClass")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_selectedClassStatusClass, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedClassStatusClass);
				_selectedClassStatusClass = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedClassStatusClass);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsClassStatusSearching
	{
		get
		{
			return _isClassStatusSearching;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isClassStatusSearching, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsClassStatusSearching);
				_isClassStatusSearching = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsClassStatusSearching);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsClassStatusSearchExpanded
	{
		get
		{
			return _isClassStatusSearchExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isClassStatusSearchExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsClassStatusSearchExpanded);
				_isClassStatusSearchExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsClassStatusSearchExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SnapshotCountdownText
	{
		get
		{
			return _snapshotCountdownText;
		}
		[MemberNotNull("_snapshotCountdownText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_snapshotCountdownText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SnapshotCountdownText);
				_snapshotCountdownText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SnapshotCountdownText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSnapshotUploading
	{
		get
		{
			return _isSnapshotUploading;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSnapshotUploading, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSnapshotUploading);
				_isSnapshotUploading = value;
				OnIsSnapshotUploadingChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSnapshotUploading);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string AttendanceClassSearch
	{
		get
		{
			return _attendanceClassSearch;
		}
		[MemberNotNull("_attendanceClassSearch")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_attendanceClassSearch, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AttendanceClassSearch);
				_attendanceClassSearch = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AttendanceClassSearch);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> MatchingClasses
	{
		get
		{
			return _matchingClasses;
		}
		[MemberNotNull("_matchingClasses")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_matchingClasses, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MatchingClasses);
				_matchingClasses = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MatchingClasses);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SelectedAttendanceClass
	{
		get
		{
			return _selectedAttendanceClass;
		}
		[MemberNotNull("_selectedAttendanceClass")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_selectedAttendanceClass, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedAttendanceClass);
				_selectedAttendanceClass = value;
				OnSelectedAttendanceClassChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedAttendanceClass);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<string> LoadedClasses
	{
		get
		{
			return _loadedClasses;
		}
		[MemberNotNull("_loadedClasses")]
		set
		{
			if (!EqualityComparer<ObservableCollection<string>>.Default.Equals(_loadedClasses, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LoadedClasses);
				_loadedClasses = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LoadedClasses);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public ObservableCollection<AttendanceStudentInfo> AttendanceStudents
	{
		get
		{
			return _attendanceStudents;
		}
		[MemberNotNull("_attendanceStudents")]
		set
		{
			if (!EqualityComparer<ObservableCollection<AttendanceStudentInfo>>.Default.Equals(_attendanceStudents, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.AttendanceStudents);
				_attendanceStudents = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.AttendanceStudents);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsOnlineStudentsExpanded
	{
		get
		{
			return _isOnlineStudentsExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isOnlineStudentsExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsOnlineStudentsExpanded);
				_isOnlineStudentsExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOnlineStudentsExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsOfflineStudentsExpanded
	{
		get
		{
			return _isOfflineStudentsExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isOfflineStudentsExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsOfflineStudentsExpanded);
				_isOfflineStudentsExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOfflineStudentsExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsExcusedStudentsExpanded
	{
		get
		{
			return _isExcusedStudentsExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isExcusedStudentsExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsExcusedStudentsExpanded);
				_isExcusedStudentsExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsExcusedStudentsExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHiddenStudentsExpanded
	{
		get
		{
			return _isHiddenStudentsExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHiddenStudentsExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHiddenStudentsExpanded);
				_isHiddenStudentsExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHiddenStudentsExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsAttendanceSearchExpanded
	{
		get
		{
			return _isAttendanceSearchExpanded;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAttendanceSearchExpanded, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAttendanceSearchExpanded);
				_isAttendanceSearchExpanded = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAttendanceSearchExpanded);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsAttendanceLoading
	{
		get
		{
			return _isAttendanceLoading;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isAttendanceLoading, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsAttendanceLoading);
				_isAttendanceLoading = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsAttendanceLoading);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string SuggestionText
	{
		get
		{
			return _suggestionText;
		}
		[MemberNotNull("_suggestionText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_suggestionText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SuggestionText);
				_suggestionText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SuggestionText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsSuggestionSubmitting
	{
		get
		{
			return _isSuggestionSubmitting;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isSuggestionSubmitting, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsSuggestionSubmitting);
				_isSuggestionSubmitting = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsSuggestionSubmitting);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRefreshingStudentIds
	{
		get
		{
			return _isRefreshingStudentIds;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRefreshingStudentIds, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRefreshingStudentIds);
				_isRefreshingStudentIds = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRefreshingStudentIds);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsHandRaiseToastEnabled
	{
		get
		{
			return _isHandRaiseToastEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isHandRaiseToastEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsHandRaiseToastEnabled);
				_isHandRaiseToastEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsHandRaiseToastEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsChatToastEnabled
	{
		get
		{
			return _isChatToastEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isChatToastEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsChatToastEnabled);
				_isChatToastEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsChatToastEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsOtherToastEnabled
	{
		get
		{
			return _isOtherToastEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isOtherToastEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsOtherToastEnabled);
				_isOtherToastEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsOtherToastEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsNotificationSoundEnabled
	{
		get
		{
			return _isNotificationSoundEnabled;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isNotificationSoundEnabled, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsNotificationSoundEnabled);
				_isNotificationSoundEnabled = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsNotificationSoundEnabled);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleSchemeSyncStatusText
	{
		get
		{
			return _idleSchemeSyncStatusText;
		}
		[MemberNotNull("_idleSchemeSyncStatusText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleSchemeSyncStatusText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleSchemeSyncStatusText);
				_idleSchemeSyncStatusText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleSchemeSyncStatusText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsIdleSchemeSyncBusy
	{
		get
		{
			return _isIdleSchemeSyncBusy;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isIdleSchemeSyncBusy, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsIdleSchemeSyncBusy);
				_isIdleSchemeSyncBusy = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsIdleSchemeSyncBusy);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsIdleTimeExemptActive
	{
		get
		{
			return _isIdleTimeExemptActive;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isIdleTimeExemptActive, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsIdleTimeExemptActive);
				_isIdleTimeExemptActive = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsIdleTimeExemptActive);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleTimeExemptBadgeText
	{
		get
		{
			return _idleTimeExemptBadgeText;
		}
		[MemberNotNull("_idleTimeExemptBadgeText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleTimeExemptBadgeText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleTimeExemptBadgeText);
				_idleTimeExemptBadgeText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleTimeExemptBadgeText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string IdleTimeExemptBadgeToolTip
	{
		get
		{
			return _idleTimeExemptBadgeToolTip;
		}
		[MemberNotNull("_idleTimeExemptBadgeToolTip")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_idleTimeExemptBadgeToolTip, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IdleTimeExemptBadgeToolTip);
				_idleTimeExemptBadgeToolTip = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IdleTimeExemptBadgeToolTip);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string LoadedClassesText
	{
		get
		{
			return _loadedClassesText;
		}
		[MemberNotNull("_loadedClassesText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_loadedClassesText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.LoadedClassesText);
				_loadedClassesText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.LoadedClassesText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string? DetectedSwitchClassName
	{
		get
		{
			return _detectedSwitchClassName;
		}
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_detectedSwitchClassName, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DetectedSwitchClassName);
				_detectedSwitchClassName = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DetectedSwitchClassName);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool HasClassSwitchRecommendation
	{
		get
		{
			return _hasClassSwitchRecommendation;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_hasClassSwitchRecommendation, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.HasClassSwitchRecommendation);
				_hasClassSwitchRecommendation = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.HasClassSwitchRecommendation);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string ClassSwitchRecommendationText
	{
		get
		{
			return _classSwitchRecommendationText;
		}
		[MemberNotNull("_classSwitchRecommendationText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_classSwitchRecommendationText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ClassSwitchRecommendationText);
				_classSwitchRecommendationText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ClassSwitchRecommendationText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool DisableClassSwitchDetectionThisSession
	{
		get
		{
			return _disableClassSwitchDetectionThisSession;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_disableClassSwitchDetectionThisSession, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.DisableClassSwitchDetectionThisSession);
				_disableClassSwitchDetectionThisSession = value;
				OnDisableClassSwitchDetectionThisSessionChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.DisableClassSwitchDetectionThisSession);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool IsRecordingScreen
	{
		get
		{
			return _isRecordingScreen;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_isRecordingScreen, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.IsRecordingScreen);
				_isRecordingScreen = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.IsRecordingScreen);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RecordingButtonText);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FloatingRecordingButtonText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string RecordingDurationText
	{
		get
		{
			return _recordingDurationText;
		}
		[MemberNotNull("_recordingDurationText")]
		set
		{
			if (!EqualityComparer<string>.Default.Equals(_recordingDurationText, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.RecordingDurationText);
				_recordingDurationText = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RecordingDurationText);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.RecordingButtonText);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.FloatingRecordingButtonText);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RefreshBroadcastWindowsCommand => refreshBroadcastWindowsCommand ?? (refreshBroadcastWindowsCommand = new RelayCommand(RefreshBroadcastWindows));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<WindowItem?> SelectBroadcastWindowCommand => selectBroadcastWindowCommand ?? (selectBroadcastWindowCommand = new RelayCommand<WindowItem>(SelectBroadcastWindow));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<WindowItem?> ChangeBroadcastWindowCommand => changeBroadcastWindowCommand ?? (changeBroadcastWindowCommand = new RelayCommand<WindowItem>(ChangeBroadcastWindow));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand StartBroadcastCommand => startBroadcastCommand ?? (startBroadcastCommand = new AsyncRelayCommand(StartBroadcastAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleBroadcastWindowModeCommand => toggleBroadcastWindowModeCommand ?? (toggleBroadcastWindowModeCommand = new AsyncRelayCommand(ToggleBroadcastWindowModeAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleMouseFocusLockCommand => toggleMouseFocusLockCommand ?? (toggleMouseFocusLockCommand = new RelayCommand(ToggleMouseFocusLock));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ResumeWindowBroadcastCommand => resumeWindowBroadcastCommand ?? (resumeWindowBroadcastCommand = new AsyncRelayCommand(ResumeWindowBroadcastAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand StopBroadcastCommand => stopBroadcastCommand ?? (stopBroadcastCommand = new AsyncRelayCommand(StopBroadcastAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<DeviceInfo> StartControlBroadcastCommand => startControlBroadcastCommand ?? (startControlBroadcastCommand = new AsyncRelayCommand<DeviceInfo>(StartControlBroadcastAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand StopStudentDemoCommand => stopStudentDemoCommand ?? (stopStudentDemoCommand = new AsyncRelayCommand(StopStudentDemoAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand LockScreenCommand => lockScreenCommand ?? (lockScreenCommand = new AsyncRelayCommand(LockScreenAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand UnlockScreenCommand => unlockScreenCommand ?? (unlockScreenCommand = new AsyncRelayCommand(UnlockScreenAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand BlackScreenCommand => blackScreenCommand ?? (blackScreenCommand = new AsyncRelayCommand(BlackScreenAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleSelectedBlackScreenCommand => toggleSelectedBlackScreenCommand ?? (toggleSelectedBlackScreenCommand = new AsyncRelayCommand(ToggleSelectedBlackScreenAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleSelectedSilenceCommand => toggleSelectedSilenceCommand ?? (toggleSelectedSilenceCommand = new AsyncRelayCommand(ToggleSelectedSilenceAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleSelectedNetworkCommand => toggleSelectedNetworkCommand ?? (toggleSelectedNetworkCommand = new AsyncRelayCommand(ToggleSelectedNetworkAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RefreshMonitorCommand => refreshMonitorCommand ?? (refreshMonitorCommand = new AsyncRelayCommand(RefreshMonitorAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand StartMonitoringCommand => startMonitoringCommand ?? (startMonitoringCommand = new RelayCommand(StartMonitoring));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand StopMonitoringCommand => stopMonitoringCommand ?? (stopMonitoringCommand = new RelayCommand(StopMonitoring));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchToListViewCommand => switchToListViewCommand ?? (switchToListViewCommand = new RelayCommand(SwitchToListView));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchToThumbnailViewCommand => switchToThumbnailViewCommand ?? (switchToThumbnailViewCommand = new RelayCommand(SwitchToThumbnailView));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchToSeatMapViewCommand => switchToSeatMapViewCommand ?? (switchToSeatMapViewCommand = new RelayCommand(SwitchToSeatMapView));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SidebarNavigateCommand => sidebarNavigateCommand ?? (sidebarNavigateCommand = new RelayCommand<string>(SidebarNavigate));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenSettingsCommand => openSettingsCommand ?? (openSettingsCommand = new RelayCommand(OpenSettings));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand OpenUrlCommand => openUrlCommand ?? (openUrlCommand = new AsyncRelayCommand(OpenUrlAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand TriggerExamAttentionCheckCommand => triggerExamAttentionCheckCommand ?? (triggerExamAttentionCheckCommand = new AsyncRelayCommand(TriggerExamAttentionCheckAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<ActiveQuizItem?> CloseQuizCommand => closeQuizCommand ?? (closeQuizCommand = new AsyncRelayCommand<ActiveQuizItem>(CloseQuizAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<ActiveQuizItem?> ResumeQuizCommand => resumeQuizCommand ?? (resumeQuizCommand = new AsyncRelayCommand<ActiveQuizItem>(ResumeQuizAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand OpenAppCommand => openAppCommand ?? (openAppCommand = new AsyncRelayCommand(OpenAppAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SilenceOnCommand => silenceOnCommand ?? (silenceOnCommand = new AsyncRelayCommand(SilenceOnAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SilenceOffCommand => silenceOffCommand ?? (silenceOffCommand = new AsyncRelayCommand(SilenceOffAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleAllSilenceCommand => toggleAllSilenceCommand ?? (toggleAllSilenceCommand = new AsyncRelayCommand(ToggleAllSilenceAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleAllBlackScreenCommand => toggleAllBlackScreenCommand ?? (toggleAllBlackScreenCommand = new AsyncRelayCommand(ToggleAllBlackScreenAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ShutdownAllConfirmCommand => shutdownAllConfirmCommand ?? (shutdownAllConfirmCommand = new AsyncRelayCommand(ShutdownAllConfirmAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand WakeAllConfirmCommand => wakeAllConfirmCommand ?? (wakeAllConfirmCommand = new AsyncRelayCommand(WakeAllConfirmAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchToChatBroadcastCommand => switchToChatBroadcastCommand ?? (switchToChatBroadcastCommand = new RelayCommand(SwitchToChatBroadcast));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DisableUsbCommand => disableUsbCommand ?? (disableUsbCommand = new AsyncRelayCommand(DisableUsbAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EnableUsbCommand => enableUsbCommand ?? (enableUsbCommand = new AsyncRelayCommand(EnableUsbAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleMaintenanceModeCommand => toggleMaintenanceModeCommand ?? (toggleMaintenanceModeCommand = new RelayCommand(ToggleMaintenanceMode));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand OpenSeatLayoutEditorCommand => openSeatLayoutEditorCommand ?? (openSeatLayoutEditorCommand = new AsyncRelayCommand(OpenSeatLayoutEditor));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DisableHealthCheckCommand => disableHealthCheckCommand ?? (disableHealthCheckCommand = new AsyncRelayCommand(DisableHealthCheckAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EnableHealthCheckCommand => enableHealthCheckCommand ?? (enableHealthCheckCommand = new AsyncRelayCommand(EnableHealthCheckAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DisableDisconnectShutdownCommand => disableDisconnectShutdownCommand ?? (disableDisconnectShutdownCommand = new AsyncRelayCommand(DisableDisconnectShutdownAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EnableDisconnectShutdownCommand => enableDisconnectShutdownCommand ?? (enableDisconnectShutdownCommand = new AsyncRelayCommand(EnableDisconnectShutdownAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand AuthorizeAllUninstallCommand => authorizeAllUninstallCommand ?? (authorizeAllUninstallCommand = new AsyncRelayCommand(AuthorizeAllUninstallAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DisableNetworkCommand => disableNetworkCommand ?? (disableNetworkCommand = new AsyncRelayCommand(DisableNetworkAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EnableNetworkCommand => enableNetworkCommand ?? (enableNetworkCommand = new AsyncRelayCommand(EnableNetworkAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand UpdateTerminateForbiddenWordsCommand => updateTerminateForbiddenWordsCommand ?? (updateTerminateForbiddenWordsCommand = new AsyncRelayCommand(UpdateTerminateForbiddenWordsAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ApplyDnsCommand => applyDnsCommand ?? (applyDnsCommand = new AsyncRelayCommand(ApplyDnsAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RestoreDnsCommand => restoreDnsCommand ?? (restoreDnsCommand = new AsyncRelayCommand(RestoreDnsAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleAllGatewayCommand => toggleAllGatewayCommand ?? (toggleAllGatewayCommand = new AsyncRelayCommand(ToggleAllGatewayAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DisableGatewayCommand => disableGatewayCommand ?? (disableGatewayCommand = new AsyncRelayCommand(DisableGatewayAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EnableGatewayCommand => enableGatewayCommand ?? (enableGatewayCommand = new AsyncRelayCommand(EnableGatewayAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ApplyAdapterPolicyCommand => applyAdapterPolicyCommand ?? (applyAdapterPolicyCommand = new AsyncRelayCommand(ApplyAdapterPolicyAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleMuteInspectionNoticeCommand => toggleMuteInspectionNoticeCommand ?? (toggleMuteInspectionNoticeCommand = new RelayCommand(ToggleMuteInspectionNotice));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ShowGuideCommand => showGuideCommand ?? (showGuideCommand = new RelayCommand(ShowGuide));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> ApplyFocusPresetCommand => applyFocusPresetCommand ?? (applyFocusPresetCommand = new RelayCommand<string>(ApplyFocusPreset));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand TriggerAttentionCheckCommand => triggerAttentionCheckCommand ?? (triggerAttentionCheckCommand = new AsyncRelayCommand(TriggerAttentionCheckAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> ApplyBroadcastPresetCommand => applyBroadcastPresetCommand ?? (applyBroadcastPresetCommand = new RelayCommand<string>(ApplyBroadcastPreset));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ZoomInSeatMapCommand => zoomInSeatMapCommand ?? (zoomInSeatMapCommand = new RelayCommand(ZoomInSeatMap));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ZoomOutSeatMapCommand => zoomOutSeatMapCommand ?? (zoomOutSeatMapCommand = new RelayCommand(ZoomOutSeatMap));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ResetSeatMapZoomCommand => resetSeatMapZoomCommand ?? (resetSeatMapZoomCommand = new RelayCommand(ResetSeatMapZoom));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ClearStudentDebugLogsCommand => clearStudentDebugLogsCommand ?? (clearStudentDebugLogsCommand = new RelayCommand(ClearStudentDebugLogs));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RefreshLicenseStatusCommand => refreshLicenseStatusCommand ?? (refreshLicenseStatusCommand = new AsyncRelayCommand(RefreshLicenseStatusAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand CycleStudentLabelCommand => cycleStudentLabelCommand ?? (cycleStudentLabelCommand = new RelayCommand(CycleStudentLabel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendIdleChallengeCommand => sendIdleChallengeCommand ?? (sendIdleChallengeCommand = new AsyncRelayCommand(SendIdleChallengeAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleAlertSettingsCommand => toggleAlertSettingsCommand ?? (toggleAlertSettingsCommand = new RelayCommand(ToggleAlertSettings));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SetSortModeCommand => setSortModeCommand ?? (setSortModeCommand = new RelayCommand<string>(SetSortMode));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleHomeworkPanelCommand => toggleHomeworkPanelCommand ?? (toggleHomeworkPanelCommand = new RelayCommand(ToggleHomeworkPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleSortPanelCommand => toggleSortPanelCommand ?? (toggleSortPanelCommand = new RelayCommand(ToggleSortPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleInfoPanelCommand => toggleInfoPanelCommand ?? (toggleInfoPanelCommand = new RelayCommand(ToggleInfoPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SwitchHandRaiseTabCommand => switchHandRaiseTabCommand ?? (switchHandRaiseTabCommand = new RelayCommand<string>(SwitchHandRaiseTab));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ClearHandRaiseHistoryCommand => clearHandRaiseHistoryCommand ?? (clearHandRaiseHistoryCommand = new RelayCommand(ClearHandRaiseHistory));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<HandRaiseRecord?> HandleHandRaiseRecordCommand => handleHandRaiseRecordCommand ?? (handleHandRaiseRecordCommand = new AsyncRelayCommand<HandRaiseRecord>(HandleHandRaiseRecordAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SwitchRightPanelCommand => switchRightPanelCommand ?? (switchRightPanelCommand = new RelayCommand<string>(SwitchRightPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchHomeworkToCardCommand => switchHomeworkToCardCommand ?? (switchHomeworkToCardCommand = new RelayCommand(SwitchHomeworkToCard));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SwitchHomeworkToListCommand => switchHomeworkToListCommand ?? (switchHomeworkToListCommand = new RelayCommand(SwitchHomeworkToList));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleHomeworkSortPanelCommand => toggleHomeworkSortPanelCommand ?? (toggleHomeworkSortPanelCommand = new RelayCommand(ToggleHomeworkSortPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ClearPendingChatImageCommand => clearPendingChatImageCommand ?? (clearPendingChatImageCommand = new RelayCommand(ClearPendingChatImage));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleExtPanelCommand => toggleExtPanelCommand ?? (toggleExtPanelCommand = new RelayCommand(ToggleExtPanel));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<NotificationItem?> ClickAlertNotificationCommand => clickAlertNotificationCommand ?? (clickAlertNotificationCommand = new RelayCommand<NotificationItem>(ClickAlertNotification));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleMessageExpandCommand => toggleMessageExpandCommand ?? (toggleMessageExpandCommand = new RelayCommand(ToggleMessageExpand));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SwitchExtTabCommand => switchExtTabCommand ?? (switchExtTabCommand = new RelayCommand<string>(SwitchExtTab));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<ChatSession?> OpenSessionCommand => openSessionCommand ?? (openSessionCommand = new RelayCommand<ChatSession>(OpenSession));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> AddForbiddenWordCommand => addForbiddenWordCommand ?? (addForbiddenWordCommand = new RelayCommand<string>(AddForbiddenWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> RemoveForbiddenWordCommand => removeForbiddenWordCommand ?? (removeForbiddenWordCommand = new RelayCommand<string>(RemoveForbiddenWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> RestoreForbiddenWordCommand => restoreForbiddenWordCommand ?? (restoreForbiddenWordCommand = new RelayCommand<string>(RestoreForbiddenWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> AddTerminateWordCommand => addTerminateWordCommand ?? (addTerminateWordCommand = new RelayCommand<string>(AddTerminateWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> RemoveTerminateWordCommand => removeTerminateWordCommand ?? (removeTerminateWordCommand = new RelayCommand<string>(RemoveTerminateWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> RestoreTerminateWordCommand => restoreTerminateWordCommand ?? (restoreTerminateWordCommand = new RelayCommand<string>(RestoreTerminateWord));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleClassStatusSearchCommand => toggleClassStatusSearchCommand ?? (toggleClassStatusSearchCommand = new RelayCommand(ToggleClassStatusSearch));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SearchClassStatusClassesCommand => searchClassStatusClassesCommand ?? (searchClassStatusClassesCommand = new AsyncRelayCommand(SearchClassStatusClasses));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenClassStatusPageCommand => openClassStatusPageCommand ?? (openClassStatusPageCommand = new RelayCommand(OpenClassStatusPage));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ManualUploadSnapshotCommand => manualUploadSnapshotCommand ?? (manualUploadSnapshotCommand = new AsyncRelayCommand(ManualUploadSnapshotAsync, CanManualUploadSnapshot));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleAttendanceSearchCommand => toggleAttendanceSearchCommand ?? (toggleAttendanceSearchCommand = new RelayCommand(ToggleAttendanceSearch));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleOnlineStudentsCommand => toggleOnlineStudentsCommand ?? (toggleOnlineStudentsCommand = new RelayCommand(ToggleOnlineStudents));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleOfflineStudentsCommand => toggleOfflineStudentsCommand ?? (toggleOfflineStudentsCommand = new RelayCommand(ToggleOfflineStudents));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleExcusedStudentsCommand => toggleExcusedStudentsCommand ?? (toggleExcusedStudentsCommand = new RelayCommand(ToggleExcusedStudents));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand OpenRollCallCommand => openRollCallCommand ?? (openRollCallCommand = new RelayCommand(OpenRollCall));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RefreshAvailableMonitorsCommand => refreshAvailableMonitorsCommand ?? (refreshAvailableMonitorsCommand = new RelayCommand(RefreshAvailableMonitors));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SaveNetworkConfigCommand => saveNetworkConfigCommand ?? (saveNetworkConfigCommand = new RelayCommand(SaveNetworkConfig));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RefreshNetworkInterfacesListCommand => refreshNetworkInterfacesListCommand ?? (refreshNetworkInterfacesListCommand = new RelayCommand(RefreshNetworkInterfacesList));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand OpenStartupWizardCommand => openStartupWizardCommand ?? (openStartupWizardCommand = new AsyncRelayCommand(OpenStartupWizardAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand StartClassCommand => startClassCommand ?? (startClassCommand = new AsyncRelayCommand(StartClassAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand EndClassCommand => endClassCommand ?? (endClassCommand = new AsyncRelayCommand(EndClassAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand AddScoreCommand => addScoreCommand ?? (addScoreCommand = new AsyncRelayCommand(AddScoreAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DeductScoreCommand => deductScoreCommand ?? (deductScoreCommand = new AsyncRelayCommand(DeductScoreAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ImportScoreDataCommand => importScoreDataCommand ?? (importScoreDataCommand = new RelayCommand(ImportScoreData));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ClearAllHandRaisesCommand => clearAllHandRaisesCommand ?? (clearAllHandRaisesCommand = new AsyncRelayCommand(ClearAllHandRaisesAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ClearAllViolationsCommand => clearAllViolationsCommand ?? (clearAllViolationsCommand = new RelayCommand(ClearAllViolations));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SubmitSuggestionCommand => submitSuggestionCommand ?? (submitSuggestionCommand = new AsyncRelayCommand(SubmitSuggestionAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendNoticeCommand => sendNoticeCommand ?? (sendNoticeCommand = new AsyncRelayCommand(SendNoticeAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<DeviceInfo> ClearStudentHandRaiseCommand => clearStudentHandRaiseCommand ?? (clearStudentHandRaiseCommand = new AsyncRelayCommand<DeviceInfo>(ClearStudentHandRaiseAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<ChatItem> ApproveLeaveCommand => approveLeaveCommand ?? (approveLeaveCommand = new AsyncRelayCommand<ChatItem>(ApproveLeaveAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<ChatItem> RejectLeaveCommand => rejectLeaveCommand ?? (rejectLeaveCommand = new AsyncRelayCommand<ChatItem>(RejectLeaveAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand LoginZhxgCommand => loginZhxgCommand ?? (loginZhxgCommand = new RelayCommand(LoginZhxg));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RefreshAllStudentIdsCommand => refreshAllStudentIdsCommand ?? (refreshAllStudentIdsCommand = new RelayCommand(RefreshAllStudentIds));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SearchClassesCommand => searchClassesCommand ?? (searchClassesCommand = new AsyncRelayCommand(SearchClasses));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<string?> LoadClassAttendanceCommand => loadClassAttendanceCommand ?? (loadClassAttendanceCommand = new AsyncRelayCommand<string>(LoadClassAttendance));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentWithdrawnCommand => markStudentWithdrawnCommand ?? (markStudentWithdrawnCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentWithdrawn));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentOnLeaveCommand => markStudentOnLeaveCommand ?? (markStudentOnLeaveCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentOnLeave));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentExcusedCommand => markStudentExcusedCommand ?? (markStudentExcusedCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentExcused));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentSickLeaveCommand => markStudentSickLeaveCommand ?? (markStudentSickLeaveCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentSickLeave));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentPersonalLeaveCommand => markStudentPersonalLeaveCommand ?? (markStudentPersonalLeaveCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentPersonalLeave));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentOfficialLeaveCommand => markStudentOfficialLeaveCommand ?? (markStudentOfficialLeaveCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentOfficialLeave));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentEliteClassCommand => markStudentEliteClassCommand ?? (markStudentEliteClassCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentEliteClass));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentProjectClassCommand => markStudentProjectClassCommand ?? (markStudentProjectClassCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentProjectClass));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> MarkStudentLongTermOfficialLeaveCommand => markStudentLongTermOfficialLeaveCommand ?? (markStudentLongTermOfficialLeaveCommand = new RelayCommand<AttendanceStudentInfo>(MarkStudentLongTermOfficialLeave));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> RestoreAttendanceStudentCommand => restoreAttendanceStudentCommand ?? (restoreAttendanceStudentCommand = new RelayCommand<AttendanceStudentInfo>(RestoreAttendanceStudent));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> CopyStudentNameCommand => copyStudentNameCommand ?? (copyStudentNameCommand = new RelayCommand<AttendanceStudentInfo>(CopyStudentName));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<AttendanceStudentInfo> CopyStudentNumberCommand => copyStudentNumberCommand ?? (copyStudentNumberCommand = new RelayCommand<AttendanceStudentInfo>(CopyStudentNumber));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleHiddenStudentsCommand => toggleHiddenStudentsCommand ?? (toggleHiddenStudentsCommand = new RelayCommand(ToggleHiddenStudents));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RandomCallCommand => randomCallCommand ?? (randomCallCommand = new RelayCommand(RandomCall));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendChatCommand => sendChatCommand ?? (sendChatCommand = new AsyncRelayCommand(SendChatAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleChatModeCommand => toggleChatModeCommand ?? (toggleChatModeCommand = new RelayCommand(ToggleChatMode));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendChatImageCommand => sendChatImageCommand ?? (sendChatImageCommand = new AsyncRelayCommand(SendChatImageAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand CreateGroupCommand => createGroupCommand ?? (createGroupCommand = new AsyncRelayCommand(CreateGroupAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DeleteGroupCommand => deleteGroupCommand ?? (deleteGroupCommand = new AsyncRelayCommand(DeleteGroupAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand BroadcastGroupListCommand => broadcastGroupListCommand ?? (broadcastGroupListCommand = new AsyncRelayCommand(BroadcastGroupListAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand UpdateForbiddenWordsCommand => updateForbiddenWordsCommand ?? (updateForbiddenWordsCommand = new AsyncRelayCommand(UpdateForbiddenWordsAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SendInspectionNoticeCommand => sendInspectionNoticeCommand ?? (sendInspectionNoticeCommand = new AsyncRelayCommand(SendInspectionNoticeAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand CancelInspectionNoticeCommand => cancelInspectionNoticeCommand ?? (cancelInspectionNoticeCommand = new AsyncRelayCommand(CancelInspectionNoticeAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RequestPerformanceCommand => requestPerformanceCommand ?? (requestPerformanceCommand = new AsyncRelayCommand(RequestPerformanceAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ShowNotificationsCommand => showNotificationsCommand ?? (showNotificationsCommand = new RelayCommand(ShowNotifications));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ExportViolationReportCommand => exportViolationReportCommand ?? (exportViolationReportCommand = new RelayCommand(ExportViolationReport));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ApproveExitCommand => approveExitCommand ?? (approveExitCommand = new AsyncRelayCommand(ApproveExitAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DenyExitCommand => denyExitCommand ?? (denyExitCommand = new AsyncRelayCommand(DenyExitAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand DistributeFileCommand => distributeFileCommand ?? (distributeFileCommand = new AsyncRelayCommand(DistributeFileAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand CollectHomeworkCommand => collectHomeworkCommand ?? (collectHomeworkCommand = new AsyncRelayCommand(CollectHomeworkAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand StopCollectingHomeworkCommand => stopCollectingHomeworkCommand ?? (stopCollectingHomeworkCommand = new RelayCommand(StopCollectingHomework));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SyncIdleSchemeFromServerCommand => syncIdleSchemeFromServerCommand ?? (syncIdleSchemeFromServerCommand = new AsyncRelayCommand(SyncIdleSchemeFromServerAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RestoreDefaultIdleSchemeCommand => restoreDefaultIdleSchemeCommand ?? (restoreDefaultIdleSchemeCommand = new RelayCommand(RestoreDefaultIdleScheme));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> SwitchIdleDetectModeCommand => switchIdleDetectModeCommand ?? (switchIdleDetectModeCommand = new RelayCommand<string>(SwitchIdleDetectMode));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<string?> UploadIdleSchemeToServerCommand => uploadIdleSchemeToServerCommand ?? (uploadIdleSchemeToServerCommand = new AsyncRelayCommand<string>(UploadIdleSchemeToServerAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand<string?> AppendClassAttendanceCommand => appendClassAttendanceCommand ?? (appendClassAttendanceCommand = new AsyncRelayCommand<string>(AppendClassAttendance));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string> RemoveLoadedClassCommand => removeLoadedClassCommand ?? (removeLoadedClassCommand = new RelayCommand<string>(RemoveLoadedClass));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand AdoptAllDetectedClassesCommand => adoptAllDetectedClassesCommand ?? (adoptAllDetectedClassesCommand = new AsyncRelayCommand(AdoptAllDetectedClasses));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand MuteClassDetectionForSessionCommand => muteClassDetectionForSessionCommand ?? (muteClassDetectionForSessionCommand = new RelayCommand(MuteClassDetectionForSession));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SwitchToDetectedClassCommand => switchToDetectedClassCommand ?? (switchToDetectedClassCommand = new AsyncRelayCommand(SwitchToDetectedClassAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand AppendDetectedClassCommand => appendDetectedClassCommand ?? (appendDetectedClassCommand = new AsyncRelayCommand(AppendDetectedClassAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand IgnoreDetectedClassCommand => ignoreDetectedClassCommand ?? (ignoreDetectedClassCommand = new RelayCommand(IgnoreDetectedClass));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ShutdownCommand => shutdownCommand ?? (shutdownCommand = new AsyncRelayCommand(ShutdownAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand RebootCommand => rebootCommand ?? (rebootCommand = new AsyncRelayCommand(RebootAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand WakeOnLanCommand => wakeOnLanCommand ?? (wakeOnLanCommand = new AsyncRelayCommand(WakeOnLanAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand UploadRoomSnapshotToCloudCommand => uploadRoomSnapshotToCloudCommand ?? (uploadRoomSnapshotToCloudCommand = new AsyncRelayCommand(UploadRoomSnapshotToCloudAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand SyncRoomSnapshotFromCloudCommand => syncRoomSnapshotFromCloudCommand ?? (syncRoomSnapshotFromCloudCommand = new AsyncRelayCommand(SyncRoomSnapshotFromCloudAsync));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SelectAllCommand => selectAllCommand ?? (selectAllCommand = new RelayCommand(SelectAll));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand DeselectAllCommand => deselectAllCommand ?? (deselectAllCommand = new RelayCommand(DeselectAll));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ToggleScreenRecordingCommand => toggleScreenRecordingCommand ?? (toggleScreenRecordingCommand = new RelayCommand(ToggleScreenRecording));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand StartScreenRecordingCommand => startScreenRecordingCommand ?? (startScreenRecordingCommand = new RelayCommand(StartScreenRecording));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand StopScreenRecordingCommand => stopScreenRecordingCommand ?? (stopScreenRecordingCommand = new RelayCommand(StopScreenRecording));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand RefreshRecordingHistoryCommand => refreshRecordingHistoryCommand ?? (refreshRecordingHistoryCommand = new RelayCommand(RefreshRecordingHistory));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand<string?> OpenRecordingFolderCommand => openRecordingFolderCommand ?? (openRecordingFolderCommand = new RelayCommand<string>(OpenRecordingFolder));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand ToggleFallbackCommand => toggleFallbackCommand ?? (toggleFallbackCommand = new AsyncRelayCommand(ToggleFallbackAsync));

	public event Action? OnQuizSubmissionsStateChanged;

	public event Action<OpenAppAckMessage>? OnOpenAppAckReceived;

	public event Action<CloseAppAckMessage>? OnCloseAppAckReceived;

	public event Action<bool>? WindowBroadcastFocusLost;

	public event Action? RequestScrollToBottom;

	public event Action? NewIncomingMessage;

	public event Action? RequestActivateWindow;

	public event Action<DeviceInfo>? RequestOpenFullscreenMonitor;

	public event Action<DeviceInfo>? RequestScrollToDevice;

	private void InitPinnedGroupsIfNeeded()
	{
		if (PinnedGroups.Count <= 0)
		{
			BroadcastAppGroup[] array = new BroadcastAppGroup[7]
			{
				new BroadcastAppGroup
				{
					Name = "WPS Office",
					Icon = "\ud83d\udcdd\ufe0f",
					ProcessNames = new string[3] { "wps", "wpp", "et" },
					Keywords = new string[4] { "wps", "金山文字", "金山表格", "金山演示" }
				},
				new BroadcastAppGroup
				{
					Name = "Microsoft Office",
					Icon = "\ud83d\udcdd\ufe0f",
					ProcessNames = new string[7] { "winword", "excel", "powerpnt", "onenote", "outlook", "msaccess", "visio" },
					Keywords = new string[8] { "word", "excel", "powerpoint", "onenote", "outlook", "access", "visio", "publisher" }
				},
				new BroadcastAppGroup
				{
					Name = "Google Chrome",
					Icon = "\ud83c\udf0d\ufe0f",
					ProcessNames = new string[1] { "chrome" },
					Keywords = new string[3] { "google chrome", " - google chrome", "chrome" }
				},
				new BroadcastAppGroup
				{
					Name = "Microsoft Edge",
					Icon = "\ud83c\udf10\ufe0f",
					ProcessNames = new string[1] { "msedge" },
					Keywords = new string[3] { "microsoft edge", " - microsoft edge", "edge" }
				},
				new BroadcastAppGroup
				{
					Name = "VMware Workstation",
					Icon = "\ud83d\udda5\ufe0f",
					ProcessNames = new string[2] { "vmware", "vmplayer" },
					Keywords = new string[2] { "vmware workstation", "vmware player" }
				},
				new BroadcastAppGroup
				{
					Name = "华为 eNSP",
					Icon = "\ud83d\udcbb\ufe0f",
					ProcessNames = new string[1] { "ensp" },
					Keywords = new string[2] { "ensp", "enterprise network simulation" }
				},
				new BroadcastAppGroup
				{
					Name = "Cisco Packet Tracer",
					Icon = "\ud83d\udcbb\ufe0f",
					ProcessNames = new string[3] { "packettracer", "packettracer7", "packettracer8" },
					Keywords = new string[2] { "packet tracer", "cisco" }
				}
			};
			foreach (BroadcastAppGroup item in array)
			{
				PinnedGroups.Add(item);
			}
		}
	}

	[RelayCommand]
	private void RefreshBroadcastWindows()
	{
		InitPinnedGroupsIfNeeded();
		foreach (BroadcastAppGroup pinnedGroup in PinnedGroups)
		{
			pinnedGroup.Windows.Clear();
		}
		OtherBroadcastWindows.Clear();
		BroadcastWindows.Clear();
		BroadcastWindows.Add(new WindowItem(IntPtr.Zero, "\ud83d\udda5\ufe0f 全屏广播（默认）"));
		foreach (var openWindow in ScreenBroadcastService.GetOpenWindows())
		{
			nint item = openWindow.Handle;
			string title = openWindow.Title;
			string processName = openWindow.ProcessName;
			BroadcastAppGroup broadcastAppGroup = PinnedGroups.FirstOrDefault((BroadcastAppGroup g) => g.Matches(title, processName));
			WindowItem item2 = new WindowItem(item, title, processName);
			if (broadcastAppGroup != null)
			{
				broadcastAppGroup.Windows.Add(item2);
			}
			else
			{
				OtherBroadcastWindows.Add(item2);
			}
			BroadcastWindows.Add(item2);
		}
		if (SelectedBroadcastWindow == null)
		{
			SelectedBroadcastWindow = BroadcastWindows.FirstOrDefault();
		}
	}

	[RelayCommand]
	private void SelectBroadcastWindow(WindowItem? item)
	{
		SelectedBroadcastWindow = item;
		if (item != null && item.Handle != IntPtr.Zero)
		{
			CurrentBroadcastWindowTitle = item.Title;
		}
		else
		{
			CurrentBroadcastWindowTitle = "全屏广播";
		}
	}

	private async Task<bool> CheckLicenseAsync()
	{
		TeacherConfig teacherConfig = await Task.Run(() => TeacherConfig.Load());
		if (string.IsNullOrWhiteSpace(teacherConfig.LicenseApiUrl) || string.IsNullOrWhiteSpace(teacherConfig.LicenseApiKey))
		{
			StyledMessageBox.Show("未配置在线授权，请在配置文件中填写 LicenseApiUrl 和 LicenseApiKey", "授权错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
		if (!(await LicenseService.EnsureLicensedAsync(teacherConfig)))
		{
			StyledMessageBox.Show("授权验证失败，请检查授权码是否有效或网络是否连通", "授权失败", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
		return true;
	}

	[BeginMutation]
	private bool CheckDeviceLimit(List<string>? targetIds = null)
	{
		TeacherConfig teacherConfig = TeacherConfig.Load();
		if (teacherConfig.LicenseMaxStudents <= 0)
		{
			return true;
		}
		int num = targetIds?.Count ?? GetSelectedClientIds().Count;
		int num2 = ((num == 0) ? Devices.Count : num);
		if (num2 > teacherConfig.LicenseMaxStudents)
		{
			StyledMessageBox.Show($"当前选择了 {num2} 台设备，超出授权数量 {teacherConfig.LicenseMaxStudents} 台。\n请勿选择大于授权数的设备进行控屏。", "设备数超限", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		return true;
	}

	private bool ConfirmBroadcastTargets(ref List<string> targetIds)
	{
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
		int count = list.Count;
		int count2 = Devices.Count;
		if (count == 0 || count == count2 || count2 <= 1)
		{
			return true;
		}
		string message;
		if (count == 1)
		{
			DeviceInfo deviceInfo = list[0];
			string text = ((!string.IsNullOrWhiteSpace(deviceInfo.DisplayName)) ? deviceInfo.DisplayName : ((!string.IsNullOrWhiteSpace(deviceInfo.MachineName)) ? deviceInfo.MachineName : deviceInfo.IpAddress));
			if (!string.IsNullOrWhiteSpace(deviceInfo.IpAddress) && !text.Contains(deviceInfo.IpAddress))
			{
				text = text + " (" + deviceInfo.IpAddress + ")";
			}
			message = $"当前仅选中了 1 位学生：【{text}】（全班共 {count2} 人）。\n\n您是要向全班进行全体广播，还是仅向该学生单独广播？";
		}
		else
		{
			message = $"当前仅选中了 {count} 位学生（全班共 {count2} 人）。\n\n您是要向全班进行全体广播，还是仅向选中的 {count} 位学生广播？";
		}
		string text2 = StyledMessageBox.ShowOptions(message, "广播目标确认", "\ud83d\udce1", ("全体广播", "all", true, true, false), ("仅对已选广播", "selected", false, false, false), ("取消", "cancel", false, false, true));
		if (text2 == "all")
		{
			DeselectAll();
			targetIds = new List<string>();
			return true;
		}
		if (text2 == "selected")
		{
			targetIds = list.Select((DeviceInfo d) => d.ClientId).ToList();
			return true;
		}
		return false;
	}

	[RelayCommand]
	private void ChangeBroadcastWindow(WindowItem? newWindow)
	{
		if (IsBroadcasting && newWindow != null)
		{
			SelectedBroadcastWindow = newWindow;
			if (newWindow.Handle != IntPtr.Zero)
			{
				ScreenBroadcastSDK.SB_CaptureModeParams modeParams = new ScreenBroadcastSDK.SB_CaptureModeParams
				{
					target_hwnd = newWindow.Handle
				};
				_broadcastService.SetCaptureMode(ScreenBroadcastSDK.SB_CaptureMode.Window, modeParams);
				CurrentBroadcastWindowTitle = newWindow.Title;
				IsWindowCaptureBroadcast = true;
				IsRegionBroadcast = false;
				_broadcastService.BringBroadcastWindowToFront();
				_broadcastService.ForceKeyframe();
			}
			else
			{
				ScreenBroadcastSDK.SB_CaptureModeParams modeParams2 = new ScreenBroadcastSDK.SB_CaptureModeParams
				{
					monitor_index = BroadcastMonitorIndex
				};
				_broadcastService.SetCaptureMode(ScreenBroadcastSDK.SB_CaptureMode.Fullscreen, modeParams2);
				CurrentBroadcastWindowTitle = "全屏广播";
				IsWindowCaptureBroadcast = false;
				IsRegionBroadcast = false;
				_broadcastService.ForceKeyframe();
			}
		}
	}

	[RelayCommand]
	private async Task StartBroadcastAsync()
	{
		if (IsBroadcasting)
		{
			return;
		}
		if (IsStudentDemoActive)
		{
			StyledMessageBox.Show("当前正在进行学生演示，请先结束学生演示后再发起屏幕广播。");
		}
		else if (!IsClassInSession)
		{
			StyledMessageBox.Show("请先点击「上课」按钮开始课堂后再进行广播控屏", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else
		{
			if (!(await CheckLicenseAsync()))
			{
				return;
			}
			List<string> targetIds = GetSelectedClientIds();
			if (!ConfirmBroadcastTargets(ref targetIds) || !CheckDeviceLimit(targetIds))
			{
				return;
			}
			try
			{
				ResetBroadcastSettings();
				_broadcastService.FrameRate = BroadcastFrameRate;
				_broadcastService.BitrateKbps = BroadcastBitrateKbps;
				_broadcastService.Crf = (BroadcastUseCrf ? BroadcastCrf : (-1));
				_broadcastService.KeyframeInterval = BroadcastKeyframeInterval;
				_broadcastService.MonitorIndex = BroadcastMonitorIndex;
				_broadcastService.FocusWidth = BroadcastFocusWidth;
				_broadcastService.FocusHeight = BroadcastFocusHeight;
				_broadcastService.FocusEdgeThreshold = BroadcastFocusEdgeThreshold;
				_broadcastService.CaptureMode = (ScreenBroadcastSDK.SB_CaptureMode)BroadcastCaptureMode;
				_broadcastService.EncoderType = (ScreenBroadcastSDK.SB_EncoderType)BroadcastEncoderType;
				_broadcastService.EncoderPreset = (ScreenBroadcastSDK.SB_EncoderPreset)BroadcastEncoderPreset;
				_broadcastService.MulticastInterface = SelectedNetworkInterface?.Address.ToString() ?? "";
				_broadcastService.CropRect = null;
				_broadcastService.NetworkMode = (ScreenBroadcastSDK.SB_NetworkMode)BroadcastNetworkMode;
				_broadcastService.TargetAddress = BroadcastTargetAddress;
				_broadcastService.AllowStudentRecord = AllowStudentBroadcastRecord;
				_broadcastService.AllowStudentYield = AllowStudentBroadcastYield;
				_broadcastService.AllowStudentWindowAdjust = AllowStudentWindowAdjust;
				if (SelectedBroadcastWindow != null && SelectedBroadcastWindow.Handle != IntPtr.Zero)
				{
					_broadcastService.WindowHandle = SelectedBroadcastWindow.Handle;
					_broadcastService.CaptureMode = ScreenBroadcastSDK.SB_CaptureMode.Window;
					CurrentBroadcastWindowTitle = SelectedBroadcastWindow.Title;
					IsWindowCaptureBroadcast = true;
					_broadcastService.BringBroadcastWindowToFront();
					await Task.Delay(200);
				}
				else
				{
					_broadcastService.WindowHandle = IntPtr.Zero;
					CurrentBroadcastWindowTitle = "全屏广播";
					IsWindowCaptureBroadcast = false;
				}
				IsBroadcasting = true;
				try
				{
					await _broadcastService.StartBroadcastAsync(targetIds);
				}
				catch
				{
					IsBroadcasting = false;
					throw;
				}
				ResetAllIdleTracking();
				OnBroadcastStartedForAttentionCheck(targetIds);
				_wasMonitoringBeforeBroadcast = IsMonitoring;
				if (IsMonitoring)
				{
					StopMonitoring();
				}
				_auditService.Log("屏幕广播", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "开始广播");
				StatusText = "屏幕广播中...";
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("启动屏幕广播失败", ex);
				StyledMessageBox.Show("启动广播失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	[RelayCommand]
	private async Task ToggleBroadcastWindowModeAsync()
	{
		if (!IsBroadcasting || Interlocked.CompareExchange(ref _isTogglingWindowMode, 1, 0) != 0)
		{
			return;
		}
		try
		{
			if (IsBroadcastWindowMode)
			{
				await SetBroadcastWindowLayoutAsync(BroadcastWindowLayoutMode.Fullscreen);
			}
			else
			{
				BroadcastWindowLayoutMode layoutMode = ((BroadcastLayoutMode == BroadcastWindowLayoutMode.Fullscreen) ? BroadcastWindowLayoutMode.FreeWindow : BroadcastLayoutMode);
				await SetBroadcastWindowLayoutAsync(layoutMode, false);
			}
			await _tcpServer.BroadcastAsync(new BroadcastDisplayModeMessage
			{
				DisplayMode = _broadcastDisplayMode
			});
		}
		finally
		{
			Interlocked.Exchange(ref _isTogglingWindowMode, 0);
		}
	}

	public async Task SetBroadcastWindowLayoutAsync(BroadcastWindowLayoutMode layoutMode, bool? isFixedPosition = null)
	{
		if (!IsBroadcasting)
		{
			return;
		}
		BroadcastLayoutMode = layoutMode;
		IsBroadcastWindowMode = layoutMode != BroadcastWindowLayoutMode.Fullscreen;
		if (!IsBroadcastWindowMode)
		{
			IsBroadcastWindowFixedPosition = false;
		}
		else if (isFixedPosition.HasValue)
		{
			IsBroadcastWindowFixedPosition = isFixedPosition.Value;
			if (IsBroadcastWindowFixedPosition && AllowStudentWindowAdjust)
			{
				AllowStudentWindowAdjust = false;
				_broadcastService.AllowStudentWindowAdjust = false;
				await _tcpServer.BroadcastAsync(new BroadcastPermissionMessage
				{
					AllowStudentRecord = AllowStudentBroadcastRecord,
					AllowStudentYield = AllowStudentBroadcastYield,
					AllowStudentWindowAdjust = false
				});
			}
		}
		await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
		if (IsBroadcastWindowMode)
		{
			await _tcpServer.BroadcastAsync(new BroadcastFixedSizeMessage
			{
				IsFixedSize = _isBroadcastFixedSize
			});
		}
		SimpleLogger.Info($"[广播] 教师已下发学生端广播分屏布局: {layoutMode}, 固定位置={IsBroadcastWindowFixedPosition}, 限制在屏幕内={_isBroadcastFixedSize}, 允许自主调窗={AllowStudentWindowAdjust}");
	}

	private BroadcastWindowModeMessage BuildBroadcastWindowModeMessage()
	{
		return new BroadcastWindowModeMessage
		{
			IsWindowMode = IsBroadcastWindowMode,
			LayoutMode = BroadcastLayoutMode,
			IsFixedPosition = IsBroadcastWindowFixedPosition,
			IsFixedSize = _isBroadcastFixedSize,
			CustomX = (CustomBroadcastWindowRect?.X ?? 0.0),
			CustomY = (CustomBroadcastWindowRect?.Y ?? 0.0),
			CustomWidth = (CustomBroadcastWindowRect?.Width ?? 0.0),
			CustomHeight = (CustomBroadcastWindowRect?.Height ?? 0.0),
			AllowStudentResize = AllowStudentWindowAdjust
		};
	}

	public async Task SetBroadcastWindowCustomRectAsync(Rect rect, bool isFixedPosition)
	{
		if (IsBroadcasting)
		{
			CustomBroadcastWindowRect = rect;
			IsBroadcastWindowFixedPosition = isFixedPosition;
			BroadcastLayoutMode = BroadcastWindowLayoutMode.CustomRect;
			IsBroadcastWindowMode = true;
			if (isFixedPosition && AllowStudentWindowAdjust)
			{
				AllowStudentWindowAdjust = false;
				_broadcastService.AllowStudentWindowAdjust = false;
				await _tcpServer.BroadcastAsync(new BroadcastPermissionMessage
				{
					AllowStudentRecord = AllowStudentBroadcastRecord,
					AllowStudentYield = AllowStudentBroadcastYield,
					AllowStudentWindowAdjust = false
				});
			}
			await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
			await _tcpServer.BroadcastAsync(new BroadcastFixedSizeMessage
			{
				IsFixedSize = _isBroadcastFixedSize
			});
			SimpleLogger.Info($"[广播] 教师已圈定学生端窗口范围: ({rect.X}, {rect.Y}, {rect.Width}x{rect.Height}), 固定位置={isFixedPosition}, 限制在屏幕内={_isBroadcastFixedSize}");
		}
	}

	public async Task SetBroadcastWindowFixedPositionAsync(bool isFixedPosition)
	{
		IsBroadcastWindowFixedPosition = isFixedPosition;
		if (isFixedPosition && AllowStudentWindowAdjust)
		{
			AllowStudentWindowAdjust = false;
			_broadcastService.AllowStudentWindowAdjust = false;
		}
		if (IsBroadcasting && IsBroadcastWindowMode)
		{
			if (isFixedPosition)
			{
				BroadcastPermissionMessage message = new BroadcastPermissionMessage
				{
					AllowStudentRecord = AllowStudentBroadcastRecord,
					AllowStudentYield = AllowStudentBroadcastYield,
					AllowStudentWindowAdjust = false
				};
				await _tcpServer.BroadcastAsync(message);
			}
			await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
			SimpleLogger.Info($"[广播] 教师已更新学生端窗口固定状态: 固定={isFixedPosition}, 允许自主调窗={AllowStudentWindowAdjust}");
		}
	}

	public async Task SetBroadcastDisplayModeAsync(BroadcastDisplayMode mode, bool force = false)
	{
		if (!IsBroadcasting || (!force && _broadcastDisplayMode == mode) || Interlocked.CompareExchange(ref _isSwitchingDisplayMode, 1, 0) != 0)
		{
			return;
		}
		_broadcastDisplayMode = mode;
		OnPropertyChanged("CurrentBroadcastDisplayMode");
		OnPropertyChanged("IsMouseFocusBroadcast");
		if (mode != BroadcastDisplayMode.MouseFocus)
		{
			IsMouseFocusLocked = false;
			_broadcastService?.SetFocusLocked(isLocked: false);
		}
		try
		{
			StatusText = ((mode == BroadcastDisplayMode.MouseFocus) ? "切换鼠标焦点模式..." : "恢复全屏广播...");
			await _broadcastService.StopBroadcastAsync(new List<string>());
			await Task.Delay(150);
			_broadcastService.FrameRate = BroadcastFrameRate;
			_broadcastService.BitrateKbps = BroadcastBitrateKbps;
			_broadcastService.Crf = (BroadcastUseCrf ? BroadcastCrf : (-1));
			_broadcastService.KeyframeInterval = BroadcastKeyframeInterval;
			_broadcastService.MonitorIndex = BroadcastMonitorIndex;
			_broadcastService.FocusWidth = BroadcastFocusWidth;
			_broadcastService.FocusHeight = BroadcastFocusHeight;
			_broadcastService.EncoderType = (ScreenBroadcastSDK.SB_EncoderType)BroadcastEncoderType;
			_broadcastService.EncoderPreset = (ScreenBroadcastSDK.SB_EncoderPreset)BroadcastEncoderPreset;
			_broadcastService.MulticastInterface = SelectedNetworkInterface?.Address.ToString() ?? "";
			_broadcastService.NetworkMode = (ScreenBroadcastSDK.SB_NetworkMode)BroadcastNetworkMode;
			_broadcastService.TargetAddress = BroadcastTargetAddress;
			if (mode == BroadcastDisplayMode.MouseFocus)
			{
				_broadcastService.CaptureMode = ScreenBroadcastSDK.SB_CaptureMode.MouseFocus;
				_broadcastService.FocusEdgeThreshold = BroadcastFocusEdgeThreshold;
			}
			else
			{
				_broadcastService.CaptureMode = ((_broadcastService.WindowHandle != IntPtr.Zero) ? ScreenBroadcastSDK.SB_CaptureMode.Window : ((ScreenBroadcastSDK.SB_CaptureMode)BroadcastCaptureMode));
			}
			List<string> selectedClientIds = GetSelectedClientIds();
			await _broadcastService.StartBroadcastAsync(selectedClientIds);
			ResetAllIdleTracking();
			StatusText = "屏幕广播中...";
			if (IsBroadcastWindowMode)
			{
				await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
			}
			await _tcpServer.BroadcastAsync(new BroadcastDisplayModeMessage
			{
				DisplayMode = mode
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("切换广播显示模式失败", ex);
		}
		finally
		{
			Interlocked.Exchange(ref _isSwitchingDisplayMode, 0);
		}
	}

	public async Task ApplyBroadcastFocusAreaLiveAsync()
	{
		if (IsBroadcasting && _broadcastDisplayMode == BroadcastDisplayMode.MouseFocus)
		{
			(int W, int H) tuple = ComputePresetPixels(BroadcastFocusPercent);
			int item = tuple.W;
			int item2 = tuple.H;
			BroadcastFocusWidth = Math.Max(200, item);
			BroadcastFocusHeight = Math.Max(150, item2);
			bool liveUpdated = false;
			if (_broadcastService != null)
			{
				liveUpdated = _broadcastService.UpdateFocusArea(BroadcastFocusWidth, BroadcastFocusHeight, BroadcastFocusEdgeThreshold);
			}
			if (!liveUpdated)
			{
				await SetBroadcastDisplayModeAsync(BroadcastDisplayMode.MouseFocus, force: true);
			}
			SimpleLogger.Info($"[广播] 已动态应用鼠标焦点视野: {BroadcastFocusPercent}% ({BroadcastFocusWidth}×{BroadcastFocusHeight}), Live={liveUpdated}");
			_config?.Save();
		}
	}

	[RelayCommand]
	public void ToggleMouseFocusLock()
	{
		if (IsBroadcasting && IsMouseFocusBroadcast)
		{
			IsMouseFocusLocked = !IsMouseFocusLocked;
			_broadcastService?.SetFocusLocked(IsMouseFocusLocked);
			MainWindow.ShowBroadcastModeNotification(IsMouseFocusLocked ? "\ud83d\udd12 广播视野已锁定\n(按 Alt+Q 恢复跟随)" : "▶ 广播视野已恢复跟随");
			SimpleLogger.Info($"[广播] 鼠标焦点视野锁定状态变更: {IsMouseFocusLocked}");
		}
	}

	public async Task ToggleBroadcastFixedSizeAsync()
	{
		if (IsBroadcasting && IsBroadcastWindowMode)
		{
			SetBroadcastFixedSizeState(!_isBroadcastFixedSize);
			await _tcpServer.BroadcastAsync(new BroadcastFixedSizeMessage
			{
				IsFixedSize = _isBroadcastFixedSize
			});
		}
	}

	public async Task UpdateStudentBroadcastPermissionsAsync(bool allowRecord, bool allowYield, bool allowWindowAdjust)
	{
		AllowStudentBroadcastRecord = allowRecord;
		AllowStudentBroadcastYield = allowYield;
		AllowStudentWindowAdjust = allowWindowAdjust;
		_broadcastService.AllowStudentRecord = allowRecord;
		_broadcastService.AllowStudentYield = allowYield;
		_broadcastService.AllowStudentWindowAdjust = allowWindowAdjust;
		if (allowWindowAdjust)
		{
			IsBroadcastWindowFixedPosition = false;
			if (IsBroadcastWindowMode && BroadcastLayoutMode != BroadcastWindowLayoutMode.FreeWindow)
			{
				BroadcastLayoutMode = BroadcastWindowLayoutMode.FreeWindow;
			}
		}
		if (IsBroadcasting)
		{
			BroadcastPermissionMessage message = new BroadcastPermissionMessage
			{
				AllowStudentRecord = allowRecord,
				AllowStudentYield = allowYield,
				AllowStudentWindowAdjust = allowWindowAdjust
			};
			await _tcpServer.BroadcastAsync(message);
			if (IsBroadcastWindowMode)
			{
				await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
			}
			SimpleLogger.Info($"[广播] 已向所有学生下发权限控制: 录屏={allowRecord}, 避让={allowYield}, 自主调窗={allowWindowAdjust}, 锁死位置={IsBroadcastWindowFixedPosition}");
		}
	}

	[RelayCommand]
	private async Task ResumeWindowBroadcastAsync()
	{
		if (IsBroadcasting && IsBroadcastWindowPaused)
		{
			_broadcastService.BringBroadcastWindowToFront();
			await Task.Delay(200);
			IsBroadcastWindowPaused = false;
			BroadcastPauseMessage message = new BroadcastPauseMessage
			{
				IsPaused = false
			};
			await _tcpServer.BroadcastAsync(message);
			StatusText = "窗口广播已恢复";
		}
	}

	private async Task RestartBroadcastAsync()
	{
		if (!IsBroadcasting)
		{
			return;
		}
		try
		{
			await _broadcastService.StopBroadcastAsync(new List<string>());
			await Task.Delay(200);
			_broadcastService.FrameRate = BroadcastFrameRate;
			_broadcastService.BitrateKbps = BroadcastBitrateKbps;
			_broadcastService.Crf = (BroadcastUseCrf ? BroadcastCrf : (-1));
			_broadcastService.KeyframeInterval = BroadcastKeyframeInterval;
			_broadcastService.MonitorIndex = BroadcastMonitorIndex;
			_broadcastService.FocusWidth = BroadcastFocusWidth;
			_broadcastService.FocusHeight = BroadcastFocusHeight;
			_broadcastService.FocusEdgeThreshold = BroadcastFocusEdgeThreshold;
			_broadcastService.CaptureMode = (ScreenBroadcastSDK.SB_CaptureMode)BroadcastCaptureMode;
			_broadcastService.EncoderType = (ScreenBroadcastSDK.SB_EncoderType)BroadcastEncoderType;
			_broadcastService.EncoderPreset = (ScreenBroadcastSDK.SB_EncoderPreset)BroadcastEncoderPreset;
			_broadcastService.MulticastInterface = SelectedNetworkInterface?.Address.ToString() ?? "";
			_broadcastService.NetworkMode = (ScreenBroadcastSDK.SB_NetworkMode)BroadcastNetworkMode;
			_broadcastService.TargetAddress = BroadcastTargetAddress;
			List<string> selectedClientIds = GetSelectedClientIds();
			await _broadcastService.StartBroadcastAsync(selectedClientIds);
			ResetAllIdleTracking();
			if (IsBroadcastWindowMode)
			{
				await _tcpServer.BroadcastAsync(BuildBroadcastWindowModeMessage());
			}
			StatusText = "广播已重启";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("重启广播失败", ex);
		}
	}

	[RelayCommand]
	private async Task StopBroadcastAsync()
	{
		if (!IsBroadcasting)
		{
			return;
		}
		try
		{
			await _broadcastService.StopBroadcastAsync(new List<string>());
			IsBroadcasting = false;
			ResetBroadcastSettings();
			CancelActiveAttentionCheck();
			if (IsRecordingScreen)
			{
				StopScreenRecording();
			}
			ResetAllIdleTracking();
			if (_wasMonitoringBeforeBroadcast)
			{
				_wasMonitoringBeforeBroadcast = false;
				StartMonitoring();
			}
			_auditService.Log("屏幕广播", "全体", "停止广播");
			StatusText = "广播已停止";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("停止屏幕广播失败", ex);
		}
	}

	private ScreenBroadcastStartMessage BuildStudentDemoViewMessage(bool? overrideControlBroadcast = null)
	{
		return new ScreenBroadcastStartMessage
		{
			CodecType = "h264",
			MulticastAddress = StudentDemoMulticastAddress,
			MulticastPort = StudentDemoMulticastPort,
			FrameRate = 25,
			BitrateKbps = 2500,
			NetworkMode = 1,
			IsStudentDemo = true,
			IsControlBroadcast = (overrideControlBroadcast ?? IsControlBroadcasting),
			PresenterStudentName = _currentDemoPresenterName
		};
	}

	public async Task StartStudentDemoAsync(DeviceInfo targetStudent)
	{
		await StartStudentDemoAsync(targetStudent, isControlBroadcast: false);
	}

	[RelayCommand]
	public async Task StartControlBroadcastAsync(DeviceInfo targetStudent)
	{
		await StartStudentDemoAsync(targetStudent, isControlBroadcast: true);
	}

	public async Task StartStudentDemoAsync(DeviceInfo targetStudent, bool isControlBroadcast)
	{
		if (targetStudent == null || string.IsNullOrWhiteSpace(targetStudent.ClientId))
		{
			return;
		}
		if (IsBroadcasting)
		{
			StyledMessageBox.Show("当前正在教师屏幕广播，请先停止教师广播后再发起" + (isControlBroadcast ? "控屏转播" : "学生演示") + "。");
		}
		else if (targetStudent.Status == ClientStatus.Offline)
		{
			StyledMessageBox.Show("该学生当前离线，无法发起" + (isControlBroadcast ? "控屏转播" : "学生演示") + "。");
		}
		else if (!IsClassInSession)
		{
			StyledMessageBox.Show("请先点击「上课」按钮开始课堂后再发起" + (isControlBroadcast ? "控屏转播" : "学生演示"), "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else
		{
			if (!(await CheckLicenseAsync()))
			{
				return;
			}
			if (IsStudentDemoActive)
			{
				await StopStudentDemoAsync();
			}
			try
			{
				string text = (targetStudent.HasCustomName ? targetStudent.StudentName.Trim() : string.Empty);
				CurrentDemoStudentId = targetStudent.ClientId;
				_currentDemoPresenterName = text;
				IsStudentDemoActive = true;
				IsControlBroadcasting = isControlBroadcast;
				_tcpServer.IsBroadcasting = true;
				StudentDemoStatusText = (isControlBroadcast ? ("\ud83c\udfae 控屏转播中: " + targetStudent.DisplayName) : ("\ud83d\udda5 正在演示: " + targetStudent.DisplayName));
				string studentDemoMulticastAddress = StudentDemoMulticastAddress;
				int studentDemoMulticastPort = StudentDemoMulticastPort;
				SimpleLogger.Info($"[StudentDemo] 启动{(isControlBroadcast ? "控屏转播" : "学生演示")}: {targetStudent.DisplayName} ({targetStudent.ClientId}), 组播={studentDemoMulticastAddress}:{studentDemoMulticastPort}");
				StudentDemoStartMessage message = new StudentDemoStartMessage
				{
					PresenterStudentId = targetStudent.ClientId,
					PresenterStudentName = text,
					MulticastAddress = studentDemoMulticastAddress,
					MulticastPort = studentDemoMulticastPort,
					FrameRate = 25,
					BitrateKbps = 2500
				};
				await _tcpServer.SendToClientAsync(targetStudent.ClientId, message);
				List<string> list = (from d in Devices
					where d.Status != ClientStatus.Offline && d.ClientId != targetStudent.ClientId
					select d.ClientId).ToList();
				if (list.Any())
				{
					DateTime utcNow = DateTime.UtcNow;
					foreach (string item in list)
					{
						_lastBroadcastStartSentTimes[item] = utcNow;
					}
					await _tcpServer.SendToTargetsAsync(list, BuildStudentDemoViewMessage(isControlBroadcast));
				}
				_auditService.Log(isControlBroadcast ? "控屏转播" : "学生演示", targetStudent.DisplayName, isControlBroadcast ? "发起控屏转播(接管)" : "发起学生屏幕演示");
				StatusText = (isControlBroadcast ? ("控屏转播中: " + targetStudent.DisplayName) : ("学生演示中: " + targetStudent.DisplayName));
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					this.RequestOpenFullscreenMonitor?.Invoke(targetStudent);
				});
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[StudentDemo] 启动" + (isControlBroadcast ? "控屏转播" : "学生演示") + "失败", ex);
				StatusText = "发起" + (isControlBroadcast ? "控屏转播" : "学生演示") + "失败: " + ex.Message;
				await StopStudentDemoAsync();
			}
		}
	}

	[RelayCommand]
	public async Task StopStudentDemoAsync()
	{
		if (!IsStudentDemoActive && string.IsNullOrEmpty(CurrentDemoStudentId))
		{
			return;
		}
		try
		{
			string text = CurrentDemoStudentId ?? "";
			bool wasControlBroadcast = IsControlBroadcasting;
			CurrentDemoStudentId = null;
			_currentDemoPresenterName = string.Empty;
			IsStudentDemoActive = false;
			IsControlBroadcasting = false;
			_tcpServer.IsBroadcasting = false;
			StudentDemoStatusText = "";
			if (!string.IsNullOrEmpty(text))
			{
				StudentDemoStopMessage message = new StudentDemoStopMessage
				{
					PresenterStudentId = text,
					Reason = "教师终止演示"
				};
				await _tcpServer.SendToClientAsync(text, message);
			}
			ScreenBroadcastStopMessage message2 = new ScreenBroadcastStopMessage();
			await _tcpServer.BroadcastAsync(message2);
			_auditService.Log(wasControlBroadcast ? "控屏转播" : "学生演示", "全体", wasControlBroadcast ? "结束控屏转播" : "结束学生屏幕演示");
			StatusText = (wasControlBroadcast ? "控屏转播已结束" : "学生演示已结束");
			SimpleLogger.Info("[StudentDemo] " + (wasControlBroadcast ? "控屏转播" : "学生演示") + "已成功终止并通知全班退出收看");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[StudentDemo] 停止学生演示异常", ex);
		}
	}

	private void ResetBroadcastSettings()
	{
		IsBroadcastWindowMode = false;
		BroadcastLayoutMode = BroadcastWindowLayoutMode.Fullscreen;
		IsBroadcastWindowFixedPosition = false;
		CustomBroadcastWindowRect = null;
		IsBroadcastWindowPaused = false;
		IsWindowCaptureBroadcast = false;
		IsRegionBroadcast = false;
		RegionCropRect = null;
		_broadcastDisplayMode = BroadcastDisplayMode.Default;
		OnPropertyChanged("CurrentBroadcastDisplayMode");
		OnPropertyChanged("IsMouseFocusBroadcast");
		IsMouseFocusLocked = false;
		_broadcastService?.SetFocusLocked(isLocked: false);
		SetBroadcastFixedSizeState(isFixedSize: true);
		AllowStudentWindowAdjust = false;
		AllowStudentBroadcastRecord = true;
		AllowStudentBroadcastYield = true;
		_broadcastService.AllowStudentRecord = true;
		_broadcastService.AllowStudentYield = true;
		_broadcastService.AllowStudentWindowAdjust = false;
	}

	public async Task StartRegionBroadcastAsync(Rectangle cropRect)
	{
		if (IsBroadcasting)
		{
			return;
		}
		if (IsStudentDemoActive)
		{
			StyledMessageBox.Show("当前正在进行学生演示，请先结束学生演示后再发起区域广播。");
		}
		else if (!IsClassInSession)
		{
			StyledMessageBox.Show("请先点击「上课」按钮开始课堂后再进行广播控屏", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		else
		{
			if (!(await CheckLicenseAsync()))
			{
				return;
			}
			List<string> targetIds = GetSelectedClientIds();
			if (!ConfirmBroadcastTargets(ref targetIds) || !CheckDeviceLimit(targetIds))
			{
				return;
			}
			try
			{
				ResetBroadcastSettings();
				RegionCropRect = cropRect;
				_broadcastService.AllowStudentRecord = AllowStudentBroadcastRecord;
				_broadcastService.AllowStudentYield = AllowStudentBroadcastYield;
				_broadcastService.AllowStudentWindowAdjust = AllowStudentWindowAdjust;
				_broadcastService.FrameRate = BroadcastFrameRate;
				_broadcastService.BitrateKbps = BroadcastBitrateKbps;
				_broadcastService.Crf = BroadcastCrf;
				_broadcastService.CaptureMode = ScreenBroadcastSDK.SB_CaptureMode.Fullscreen;
				_broadcastService.EncoderType = (ScreenBroadcastSDK.SB_EncoderType)BroadcastEncoderType;
				_broadcastService.EncoderPreset = (ScreenBroadcastSDK.SB_EncoderPreset)BroadcastEncoderPreset;
				_broadcastService.MulticastInterface = SelectedNetworkInterface?.Address.ToString() ?? "";
				_broadcastService.NetworkMode = (ScreenBroadcastSDK.SB_NetworkMode)BroadcastNetworkMode;
				_broadcastService.TargetAddress = BroadcastTargetAddress;
				_broadcastService.WindowHandle = IntPtr.Zero;
				_broadcastService.CropRect = cropRect;
				CurrentBroadcastWindowTitle = $"区域广播 ({cropRect.Width}×{cropRect.Height})";
				await _broadcastService.StartBroadcastAsync(targetIds);
				IsRegionBroadcast = true;
				IsBroadcasting = true;
				ResetAllIdleTracking();
				OnBroadcastStartedForAttentionCheck(targetIds);
				_wasMonitoringBeforeBroadcast = IsMonitoring;
				if (IsMonitoring)
				{
					StopMonitoring();
				}
				_auditService.Log("区域广播", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"区域={cropRect}");
				StatusText = "区域广播中...";
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("启动区域广播失败", ex);
				StyledMessageBox.Show("启动区域广播失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	private void ResetAllIdleTracking()
	{
		foreach (StudentScoreRecord item in _scoreRegistry.GetAll())
		{
			item.IdleContinuousStartTime = DateTime.MinValue;
			item.LastIdleScoreDeductTime = DateTime.MinValue;
			item.HasSentIdleWarning = false;
		}
	}

	[RelayCommand]
	private async Task LockScreenAsync()
	{
		if (!(await CheckLicenseAsync()) || !CheckDeviceLimit())
		{
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			LockScreenMessage message = new LockScreenMessage
			{
				TeacherName = TeacherName,
				CourseName = CourseName,
				DisplayText = LockScreenDisplayText,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			UpdateDeviceStatus(targetIds, ClientStatus.Locked);
			if (targetIds.Count == 0)
			{
				IsAllLocked = true;
			}
			_auditService.Log("锁屏", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "锁屏命令已发送";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("锁屏失败", ex);
			StyledMessageBox.Show("锁屏失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task UnlockScreenAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			UnlockScreenMessage message = new UnlockScreenMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			UnlockDevicesStatus(targetIds);
			_auditService.Log("解锁", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "解锁命令已发送";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("解锁失败", ex);
			StyledMessageBox.Show("解锁失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task BlackScreenAsync()
	{
		if (!(await CheckLicenseAsync()) || !CheckDeviceLimit())
		{
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			BlackScreenMessage message = new BlackScreenMessage
			{
				DisplayText = "教师已开启黑屏，请认真听讲",
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			UpdateDeviceStatus(targetIds, ClientStatus.BlackScreen);
			if (targetIds.Count == 0)
			{
				IsAllBlackScreen = true;
			}
			_auditService.Log("黑屏", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "黑屏命令已发送";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("黑屏失败", ex);
			StyledMessageBox.Show("黑屏失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task ToggleSelectedBlackScreenAsync()
	{
		if (!IsSelectedAnyBlackScreen)
		{
			await BlackScreenAsync();
		}
		else
		{
			await UnlockScreenAsync();
		}
		OnPropertyChanged("IsSelectedAnyBlackScreen");
	}

	[RelayCommand]
	private async Task ToggleSelectedSilenceAsync()
	{
		if (!IsSelectedAnySilenced)
		{
			await SilenceOnAsync();
		}
		else
		{
			await SilenceOffAsync();
		}
		OnPropertyChanged("IsSelectedAnySilenced");
	}

	[RelayCommand]
	private async Task ToggleSelectedNetworkAsync()
	{
		List<string> targetIds = GetSelectedClientIds();
		if (targetIds.Count == 0)
		{
			return;
		}
		if (Devices.Any((DeviceInfo d) => d.IsSelected && d.IsNetworkDisabled))
		{
			try
			{
				List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
				foreach (DeviceInfo item in list)
				{
					NetworkGatewayControlMessage message = new NetworkGatewayControlMessage
					{
						Disabled = false,
						TargetClientIds = new List<string> { item.ClientId },
						ClientId = "teacher-server",
						BackupRecords = item.SavedGateways
					};
					await _tcpServer.SendToClientAsync(item.ClientId, message);
				}
				_auditService.Log("恢复网络", string.Join(", ", targetIds), "已恢复网关");
				StatusText = "所选学生网络已恢复";
				UpdateDevicesNetworkStatus(targetIds, isDisabled: false);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("恢复网络失败", ex);
			}
		}
		else
		{
			try
			{
				await _tcpServer.SendToTargetsAsync(targetIds, new NetworkGatewayControlMessage
				{
					Disabled = true,
					TargetClientIds = targetIds,
					ClientId = "teacher-server"
				});
				_auditService.Log("断网", string.Join(", ", targetIds), "已断开网关");
				StatusText = "所选学生网络已断开";
				UpdateDevicesNetworkStatus(targetIds, isDisabled: true);
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("断网失败", ex2);
			}
		}
		OnPropertyChanged("IsSelectedAnyNetworkDisabled");
	}

	public async Task SendBlackScreenToDeviceAsync(string clientId)
	{
		BlackScreenMessage message = new BlackScreenMessage
		{
			DisplayText = "教师已开启黑屏，请认真听讲",
			TargetClientIds = new List<string> { clientId },
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		UpdateDeviceStatus(new List<string> { clientId }, ClientStatus.BlackScreen);
	}

	public async Task SendLockToDeviceAsync(string clientId)
	{
		LockScreenMessage message = new LockScreenMessage
		{
			TeacherName = TeacherName,
			CourseName = CourseName,
			DisplayText = LockScreenDisplayText,
			TargetClientIds = new List<string> { clientId },
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		UpdateDeviceStatus(new List<string> { clientId }, ClientStatus.Locked);
	}

	public async Task SendUnlockToDeviceAsync(string clientId)
	{
		UnlockScreenMessage message = new UnlockScreenMessage
		{
			TargetClientIds = new List<string> { clientId },
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		UnlockDevicesStatus(new List<string> { clientId });
	}

	public async Task SendNoticeToDeviceAsync(string clientId, string title, string content)
	{
		NoticeMessage message = new NoticeMessage
		{
			Title = (string.IsNullOrWhiteSpace(title) ? "课堂通知" : title),
			Content = content,
			TargetClientIds = new List<string> { clientId },
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		_auditService.Log("发送通知", clientId, content);
	}

	public async Task SendShutdownToDeviceAsync(string clientId, int? delaySeconds = null)
	{
		int delay = delaySeconds ?? ShutdownDelay;
		await ExecuteRobustShutdownAsync(new List<string> { clientId }, delay, "单机 " + clientId);
		_auditService.Log("远程关机", clientId, $"延迟 {delay}s (多波次加固)");
	}

	public async Task SendRebootToDeviceAsync(string clientId, int? delaySeconds = null)
	{
		int delay = delaySeconds ?? ShutdownDelay;
		await ExecuteRobustRebootAsync(new List<string> { clientId }, delay, "单机 " + clientId);
		_auditService.Log("远程重启", clientId, $"延迟 {delay}s (多波次加固)");
	}

	public async Task SendWakeOnLanToDeviceAsync(DeviceInfo device)
	{
		if (string.IsNullOrWhiteSpace(device.MacAddress))
		{
			StyledMessageBox.Show("该机位【" + device.DisplayName + "】暂无 MAC 地址记录，无法发送开机唤醒包。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			await SendWolPacketAsync(device.MacAddress);
			_auditService.Log("远程开机", device.ClientId, "发送WOL包到 " + device.MacAddress);
			StatusText = "已向【" + device.DisplayName + "】发送远程开机指令";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("远程开机失败: " + device.MachineName, ex);
			StyledMessageBox.Show("发送开机包失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public async Task TerminateForegroundWindowAsync(DeviceInfo device)
	{
		if (device.Status == ClientStatus.Offline)
		{
			StyledMessageBox.Show("该学生当前离线，无法终止最顶层窗口。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		await _tcpServer.SendToTargetsAsync(new List<string> { device.ClientId }, new ProcessControlMessage
		{
			TargetClientIds = new List<string> { device.ClientId },
			ClientId = "teacher-server"
		});
		_auditService.Log("终止最顶层窗口", device.StudentName, "窗口: " + device.ForegroundWindow);
	}

	[RelayCommand]
	private async Task RefreshMonitorAsync()
	{
		_ = 1;
		try
		{
			ScreenCaptureRequest message = new ScreenCaptureRequest
			{
				Quality = 30,
				Scale = 0.25,
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message);
			PerformanceRequestMessage message2 = new PerformanceRequestMessage
			{
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message2);
			StatusText = "已刷新监控数据";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("刷新监控失败", ex);
		}
	}

	[RelayCommand]
	private void StartMonitoring()
	{
		IsMonitoring = true;
		ViewMode = "thumbnail";
		_screenMonitorTimer = new System.Threading.Timer(RequestScreenCaptures, null, 0, MonitorInterval * 1000);
		_auditService.Log("屏幕监看", "全体", "开始监看");
		StatusText = $"屏幕监看中 (间隔 {MonitorInterval}s)";
	}

	[RelayCommand]
	private void StopMonitoring()
	{
		IsMonitoring = false;
		_screenMonitorTimer?.Dispose();
		_screenMonitorTimer = null;
		_auditService.Log("屏幕监看", "全体", "停止监看");
		StatusText = "已停止屏幕监看";
	}

	private async void RequestScreenCaptures(object? state)
	{
		_ = 2;
		try
		{
			ScreenCaptureRequest message = new ScreenCaptureRequest
			{
				Quality = 30,
				Scale = 0.25,
				ClientId = "teacher-server"
			};
			string fsClientId = FullscreenMonitorClientId;
			if (string.IsNullOrEmpty(fsClientId))
			{
				await _tcpServer.BroadcastAsync(message);
			}
			else
			{
				List<string> list = (from d in Devices
					where d.ClientId != fsClientId
					select d.ClientId).ToList();
				if (list.Count > 0)
				{
					await _tcpServer.SendToTargetsAsync(list, message);
				}
			}
			if (AutoRequestPerformance)
			{
				PerformanceRequestMessage message2 = new PerformanceRequestMessage
				{
					ClientId = "teacher-server"
				};
				await _tcpServer.BroadcastAsync(message2);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("请求屏幕截图失败", ex);
		}
	}

	public async Task RequestHighQualityCaptureAsync(string clientId)
	{
		try
		{
			ScreenCaptureRequest message = new ScreenCaptureRequest
			{
				Quality = 85,
				Scale = 0.9,
				ClientId = "teacher-server",
				TargetClientIds = new List<string> { clientId }
			};
			await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("请求高画质截图失败: " + clientId, ex);
		}
	}

	public async Task RequestRemoteControlCaptureAsync(string clientId)
	{
		try
		{
			ScreenCaptureRequest message = new ScreenCaptureRequest
			{
				Quality = RemoteControlQuality,
				Scale = 0.75,
				ClientId = "teacher-server",
				TargetClientIds = new List<string> { clientId }
			};
			await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, message);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("请求远控截图失败: " + clientId, ex);
		}
	}

	public async Task SendRemoteInputAsync(string clientId, RemoteControlInputMessage msg)
	{
		try
		{
			msg.ClientId = "teacher-server";
			await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, msg);
		}
		catch
		{
		}
	}

	public async Task SendRemoteControlStartAsync(string clientId)
	{
		try
		{
			await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, new RemoteControlStartMessage
			{
				ClientId = "teacher-server"
			});
			SimpleLogger.Info("开始远程控制: " + clientId);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("开始远程控制失败: " + clientId, ex);
		}
	}

	public async Task SendRemoteControlStopAsync(string clientId)
	{
		try
		{
			await _tcpServer.SendToTargetsAsync(new List<string> { clientId }, new RemoteControlStopMessage
			{
				ClientId = "teacher-server"
			});
			SimpleLogger.Info("停止远程控制: " + clientId);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("停止远程控制失败: " + clientId, ex);
		}
	}

	[RelayCommand]
	private void SwitchToListView()
	{
		ViewMode = "list";
	}

	[RelayCommand]
	private void SwitchToThumbnailView()
	{
		ViewMode = "thumbnail";
	}

	[RelayCommand]
	private void SwitchToSeatMapView()
	{
		ViewMode = "seat_map";
	}

	[RelayCommand]
	private void SidebarNavigate(string panel)
	{
		ActiveSidebarPanel = panel;
		if (panel == "log")
		{
			_auditService.MarkInspectionsRead();
		}
	}

	[RelayCommand]
	private void OpenSettings()
	{
		if (!File.Exists(ScoreRegistry.DefaultFilePath))
		{
			return;
		}
		_scoreRegistry.ImportFromFile(ScoreRegistry.DefaultFilePath);
		foreach (DeviceInfo device in Devices)
		{
			string studentNumber = GetStudentNumber(device);
			if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record))
			{
				device.ClassroomScore = record.ClassroomScore;
			}
		}
	}

	[RelayCommand]
	private async Task OpenUrlAsync()
	{
		if (string.IsNullOrWhiteSpace(OpenUrlText))
		{
			StyledMessageBox.Show("请输入网址", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			OpenUrlMessage message = new OpenUrlMessage
			{
				Url = OpenUrlText,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			_auditService.Log("打开网址", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), OpenUrlText);
			OpenUrlText = string.Empty;
			StatusText = "打开网址命令已发送";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("打开网址失败", ex);
			StyledMessageBox.Show("打开网址失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public async Task<string?> SendHtmlQuizAsync(string htmlContent, string windowTitle, bool antiCheat, bool isExamMode = false, bool enableLeaderboard = true)
	{
		if (string.IsNullOrWhiteSpace(htmlContent))
		{
			return null;
		}
		try
		{
			List<string> selectedClientIds = GetSelectedClientIds();
			string quizId = $"quiz_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}".Substring(0, 24);
			string targetDesc = ((selectedClientIds.Count == 0) ? "全体学生" : $"{selectedClientIds.Count} 位选中学生");
			string typeName = (isExamMode ? "在线考试" : "随堂练习");
			ActiveQuizItem quizItem = new ActiveQuizItem
			{
				QuizId = quizId,
				Title = windowTitle,
				SentTime = DateTime.Now,
				TargetDescription = targetDesc,
				TargetClientIds = new List<string>(selectedClientIds),
				HtmlContent = htmlContent,
				AntiCheat = antiCheat,
				IsExamMode = isExamMode,
				EnableLeaderboard = enableLeaderboard,
				IsActive = true
			};
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				ActiveQuizzes.Insert(0, quizItem);
				SaveActiveQuizzesToFile();
			});
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quizId,
				Action = "open",
				HtmlContent = htmlContent,
				WindowTitle = windowTitle,
				AntiCheat = antiCheat,
				IsExamMode = isExamMode,
				EnableLeaderboard = enableLeaderboard,
				EnableExamAttentionCheck = EnableExamAttentionCheck,
				ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
				ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
				ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
				ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
				ExamRewardPoints = ExamAttentionCheckRewardPoints,
				TargetClientIds = selectedClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(selectedClientIds, message);
			_auditService.Log("下发" + typeName, targetDesc, windowTitle + " (ID:" + quizId + ")");
			StatusText = $"{typeName}「{windowTitle}」已成功下发至 {targetDesc}";
			return quizId;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("下发随堂练习/考试失败", ex);
			StyledMessageBox.Show("下发失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return null;
		}
	}

	public async Task SendExamUrlAsync(string url, string windowTitle, bool antiCheat, bool isExamMode)
	{
		if (string.IsNullOrWhiteSpace(url))
		{
			return;
		}
		try
		{
			List<string> selectedClientIds = GetSelectedClientIds();
			string quizId = $"exam_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}".Substring(0, 24);
			string targetDesc = ((selectedClientIds.Count == 0) ? "全体学生" : $"{selectedClientIds.Count} 位选中学生");
			string typeName = (isExamMode ? "在线考试系统" : "网页分发");
			ActiveQuizItem quizItem = new ActiveQuizItem
			{
				QuizId = quizId,
				Title = windowTitle,
				SentTime = DateTime.Now,
				TargetDescription = targetDesc,
				TargetClientIds = new List<string>(selectedClientIds),
				Url = url,
				AntiCheat = antiCheat,
				IsExamMode = isExamMode,
				IsActive = true
			};
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				ActiveQuizzes.Insert(0, quizItem);
				SaveActiveQuizzesToFile();
			});
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quizId,
				Action = "open",
				Url = url,
				WindowTitle = windowTitle,
				AntiCheat = antiCheat,
				IsExamMode = isExamMode,
				EnableExamAttentionCheck = EnableExamAttentionCheck,
				ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
				ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
				ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
				ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
				ExamRewardPoints = ExamAttentionCheckRewardPoints,
				TargetClientIds = selectedClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(selectedClientIds, message);
			_auditService.Log("下发" + typeName, targetDesc, windowTitle + " (" + url + ")");
			StatusText = $"{typeName}「{windowTitle}」已成功下发至 {targetDesc}";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("下发考试网址失败", ex);
			StyledMessageBox.Show("下发考试网址失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	public async Task TriggerExamAttentionCheckAsync()
	{
		try
		{
			HashSet<string> hashSet = new HashSet<string>();
			List<ActiveQuizItem> list = ActiveQuizzes.Where((ActiveQuizItem q) => q.IsActive).ToList();
			if (list.Count == 0)
			{
				foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline && !string.IsNullOrEmpty(d.ClientId)))
				{
					hashSet.Add(item.ClientId);
				}
			}
			else
			{
				foreach (ActiveQuizItem item2 in list)
				{
					if (item2.TargetClientIds == null || item2.TargetClientIds.Count == 0)
					{
						foreach (DeviceInfo item3 in Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline && !string.IsNullOrEmpty(d.ClientId)))
						{
							hashSet.Add(item3.ClientId);
						}
						break;
					}
					foreach (string targetClientId in item2.TargetClientIds)
					{
						hashSet.Add(targetClientId);
					}
				}
			}
			if (hashSet.Count == 0)
			{
				StyledMessageBox.Show("当前暂无在线或正在进行随堂考试的学生！");
				return;
			}
			int timeout = Math.Max(10, ExamAttentionCheckTimeoutSeconds);
			AttentionCheckSession session = new AttentionCheckSession
			{
				CheckId = $"exam_{Guid.NewGuid():N}".Substring(0, 24),
				TargetClientIds = new HashSet<string>(hashSet, StringComparer.OrdinalIgnoreCase),
				TimeoutSeconds = timeout,
				RewardPoints = Math.Max(0, ExamAttentionCheckRewardPoints),
				PenaltyPoints = Math.Max(0, ExamAttentionCheckPenaltyPoints)
			};
			lock (_attentionCheckLock)
			{
				_activeAttentionCheckSession = session;
			}
			AttentionCheckMessage message = new AttentionCheckMessage
			{
				CheckId = session.CheckId,
				TimeoutSeconds = session.TimeoutSeconds,
				Title = "考场专注度打卡",
				Prompt = "教师发起了考场专注度核验，请立即点击打卡！",
				RewardPoints = session.RewardPoints,
				PenaltyPoints = session.PenaltyPoints,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(session.TargetClientIds.ToList(), message);
			_auditService.Log("考场查岗", $"{session.TargetClientIds.Count} 位学生", $"发起考场抽查（倒计时 {timeout}s，+{session.RewardPoints}/-{session.PenaltyPoints}分）");
			StatusText = $"已向 {session.TargetClientIds.Count} 位考试学生发起专注度打卡核验，限时 {timeout} 秒...";
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					await Task.Delay(TimeSpan.FromSeconds(session.TimeoutSeconds + 2), session.Cts.Token);
					await CompleteAttentionCheckSessionAsync(session);
				}
				catch (TaskCanceledException)
				{
				}
				catch (Exception ex3)
				{
					SimpleLogger.Error("[考场查岗] 结算异常", ex3);
				}
			});
			StyledMessageBox.Show($"已成功向 {session.TargetClientIds.Count} 位考试学生下发专注度打卡核验卡片！\n学生端将在考试界面中央弹出 {timeout} 秒倒计时打卡。", "发起成功");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发起考场查岗失败", ex);
			StyledMessageBox.Show("发起考场查岗失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	public async Task CloseQuizAsync(ActiveQuizItem? quiz)
	{
		if (quiz == null || !quiz.IsActive)
		{
			return;
		}
		try
		{
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quiz.QuizId,
				Action = "close",
				WindowTitle = quiz.Title,
				TargetClientIds = quiz.TargetClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(quiz.TargetClientIds, message);
			quiz.IsActive = false;
			SaveActiveQuizzesToFile();
			lock (_attentionCheckLock)
			{
				if (_activeAttentionCheckSession != null && _activeAttentionCheckSession.CheckId.StartsWith("exam"))
				{
					try
					{
						_activeAttentionCheckSession.Cts.Cancel();
					}
					catch
					{
					}
					_activeAttentionCheckSession = null;
					SimpleLogger.Info("[收回考试] 已取消正在进行的考场抽查任务，避免残留超时误扣分 [" + quiz.QuizId + "]");
				}
			}
			foreach (DeviceInfo item in (quiz.TargetClientIds == null || quiz.TargetClientIds.Count == 0) ? Devices.Where((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline).ToList() : Devices.Where((DeviceInfo d) => quiz.TargetClientIds.Contains(d.ClientId)).ToList())
			{
				string studentNumber = GetStudentNumber(item);
				if (!string.IsNullOrEmpty(studentNumber))
				{
					StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(studentNumber, item.StudentName);
					orCreate.IdleContinuousStartTime = DateTime.MinValue;
					orCreate.LastIdleScoreDeductTime = DateTime.MinValue;
					orCreate.HasSentIdleWarning = false;
					orCreate.ContinuousActiveStartTime = DateTime.Now;
				}
				item.LastIdleNotifyTime = DateTime.Now.AddSeconds(60.0);
			}
			string text = (quiz.IsExamMode ? "在线考试" : "随堂练习");
			_auditService.Log("收回" + text, quiz.TargetDescription, quiz.Title + " (ID:" + quiz.QuizId + ")");
			StatusText = $"已收回{text}「{quiz.Title}」";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("收回随堂练习/考试失败: " + quiz.Title, ex);
		}
	}

	public async Task CloseAllActiveQuizzesAsync()
	{
		try
		{
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = "all",
				Action = "close",
				WindowTitle = "收回所有做题窗口",
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				foreach (ActiveQuizItem activeQuiz in ActiveQuizzes)
				{
					activeQuiz.IsActive = false;
				}
			});
			SaveActiveQuizzesToFile();
			lock (_attentionCheckLock)
			{
				if (_activeAttentionCheckSession != null)
				{
					try
					{
						_activeAttentionCheckSession.Cts.Cancel();
					}
					catch
					{
					}
					_activeAttentionCheckSession = null;
				}
			}
			StatusText = "已向全体学生下发强行收回命令，正在关闭所有做题与全屏考试窗口";
			_auditService.Log("一键收回所有试卷", "全体学生", "远程强制关闭全班所有做题窗口");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("一键收回所有做题窗口异常", ex);
		}
	}

	[RelayCommand]
	public async Task ResumeQuizAsync(ActiveQuizItem? quiz)
	{
		if (quiz == null || quiz.IsActive)
		{
			return;
		}
		try
		{
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quiz.QuizId,
				Action = "open",
				HtmlContent = quiz.HtmlContent,
				Url = quiz.Url,
				WindowTitle = quiz.Title,
				AntiCheat = quiz.AntiCheat,
				IsExamMode = quiz.IsExamMode,
				EnableExamAttentionCheck = EnableExamAttentionCheck,
				ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
				ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
				ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
				ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
				ExamRewardPoints = ExamAttentionCheckRewardPoints,
				TargetClientIds = quiz.TargetClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(quiz.TargetClientIds, message);
			quiz.IsActive = true;
			SaveActiveQuizzesToFile();
			string text = (quiz.IsExamMode ? "在线考试" : "随堂练习");
			_auditService.Log("恢复" + text, quiz.TargetDescription, quiz.Title + " (ID:" + quiz.QuizId + ")");
			StatusText = $"已恢复{text}「{quiz.Title}」并重新下发至学生端";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("恢复随堂练习/考试失败: " + quiz.Title, ex);
		}
	}

	public async Task UpdateQuizExamModeAsync(ActiveQuizItem? quiz)
	{
		if (quiz == null || !quiz.IsActive)
		{
			return;
		}
		try
		{
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quiz.QuizId,
				Action = "open",
				HtmlContent = quiz.HtmlContent,
				Url = quiz.Url,
				WindowTitle = quiz.Title,
				AntiCheat = quiz.AntiCheat,
				IsExamMode = quiz.IsExamMode,
				EnableLeaderboard = quiz.EnableLeaderboard,
				EnableExamAttentionCheck = EnableExamAttentionCheck,
				ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
				ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
				ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
				ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
				ExamRewardPoints = ExamAttentionCheckRewardPoints,
				TargetClientIds = quiz.TargetClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(quiz.TargetClientIds, message);
			SaveActiveQuizzesToFile();
			string text = (quiz.IsExamMode ? "强制全屏" : "小屏自由窗口");
			StatusText = "已将「" + quiz.Title + "」做题模式切换为: " + text;
			_auditService.Log("切换做题窗口模式", quiz.TargetDescription, quiz.Title + " -> " + text);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("动态切换做题窗口模式失败: " + quiz.Title, ex);
		}
	}

	public async Task UpdateQuizLeaderboardAsync(ActiveQuizItem? quiz)
	{
		if (quiz == null || !quiz.IsActive)
		{
			return;
		}
		try
		{
			OpenUrlMessage message = new OpenUrlMessage
			{
				QuizId = quiz.QuizId,
				Action = "open",
				HtmlContent = quiz.HtmlContent,
				Url = quiz.Url,
				WindowTitle = quiz.Title,
				AntiCheat = quiz.AntiCheat,
				IsExamMode = quiz.IsExamMode,
				EnableLeaderboard = quiz.EnableLeaderboard,
				EnableExamAttentionCheck = EnableExamAttentionCheck,
				ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
				ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
				ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
				ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
				ExamRewardPoints = ExamAttentionCheckRewardPoints,
				TargetClientIds = quiz.TargetClientIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(quiz.TargetClientIds, message);
			SaveActiveQuizzesToFile();
			string text = (quiz.EnableLeaderboard ? "开启" : "隐藏");
			StatusText = "已将「" + quiz.Title + "」全班实时排行榜切换为: " + text;
			_auditService.Log("切换做题排行榜设置", quiz.TargetDescription, quiz.Title + " -> 排行榜" + text);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("动态切换排行榜设置失败: " + quiz.Title, ex);
		}
	}

	public async Task CloseAllQuizzesAsync()
	{
		List<ActiveQuizItem> list = ActiveQuizzes.Where((ActiveQuizItem q) => q.IsActive).ToList();
		foreach (ActiveQuizItem item in list)
		{
			await CloseQuizAsync(item);
		}
	}

	private string ResolveActiveClientId(QuizSubmissionItem item)
	{
		DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == item.ClientId && d.Status != ClientStatus.Offline) ?? Devices.FirstOrDefault((DeviceInfo d) => d.Status != ClientStatus.Offline && !string.IsNullOrEmpty(d.ClientId) && ((!string.IsNullOrEmpty(item.StudentId) && (d.StudentId == item.StudentId || d.RegistryStudentNumber == item.StudentId)) || (!string.IsNullOrEmpty(item.MachineName) && string.Equals(d.MachineName, item.MachineName, StringComparison.OrdinalIgnoreCase))));
		if (deviceInfo != null && !string.IsNullOrEmpty(deviceInfo.ClientId))
		{
			item.ClientId = deviceInfo.ClientId;
			return deviceInfo.ClientId;
		}
		return item.ClientId;
	}

	public async Task ApproveQuizCheckAsync(QuizSubmissionItem item, string mode = "approve_normal", bool isAuto = false)
	{
		if (item == null)
		{
			return;
		}
		try
		{
			string clientId = ResolveActiveClientId(item);
			QuizCheckControlMessage message = new QuizCheckControlMessage
			{
				QuizId = item.QuizId,
				Action = mode,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToClientAsync(clientId, message);
			item.Status = QuizSubmissionStatus.Approved;
			if (isAuto)
			{
				item.IsAutoApproved = true;
			}
			SaveQuizSubmissionsToFile();
			this.OnQuizSubmissionsStateChanged?.Invoke();
			string value = ((mode == "approve_close") ? "直接收回试卷" : "解除全屏限制(自由模式)");
			string value2 = (isAuto ? "【达标自动放行】" : string.Empty);
			StatusText = $"{value2}已同意学生「{item.StudentName}」交卷并{value}";
			_auditService.Log(isAuto ? "达标自动放行" : "交卷放行", item.StudentName, $"{item.WindowTitle} (得分: {item.ScoreDisplay}, 模式: {value})");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[交卷检查] 同意放行异常: " + item.StudentName, ex);
			if (isAuto)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					item.Status = QuizSubmissionStatus.Pending;
					item.IsAutoApproved = false;
					int num = QuizSubmissions.IndexOf(item);
					if (num >= 0)
					{
						QuizSubmissions[num] = item;
					}
				});
				SaveQuizSubmissionsToFile();
				StatusText = "学生「" + item.StudentName + "」自动放行指令发送失败，已回退为待核验";
			}
			else
			{
				StyledMessageBox.Show("放行指令下发失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	public List<DeviceInfo> GetUnsubmittedQuizStudents()
	{
		List<ActiveQuizItem> list = ActiveQuizzes.Where((ActiveQuizItem q) => q.IsActive).ToList();
		if (list.Count == 0)
		{
			return new List<DeviceInfo>();
		}
		List<DeviceInfo> list2 = Devices.Where((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		List<DeviceInfo> list3 = new List<DeviceInfo>();
		foreach (DeviceInfo dev in list2)
		{
			if (list.Any((ActiveQuizItem q) => q.TargetClientIds == null || q.TargetClientIds.Count == 0 || q.TargetClientIds.Contains(dev.ClientId)))
			{
				HashSet<string> activeQuizIds = list.Select((ActiveQuizItem q) => q.QuizId).ToHashSet();
				if (!QuizSubmissions.Any((QuizSubmissionItem s) => (s.IsPending || s.IsApproved) && (string.IsNullOrEmpty(s.QuizId) || activeQuizIds.Contains(s.QuizId)) && (s.ClientId == dev.ClientId || (!string.IsNullOrEmpty(dev.StudentId) && s.StudentId == dev.StudentId) || (!string.IsNullOrEmpty(dev.MachineName) && string.Equals(s.MachineName, dev.MachineName, StringComparison.OrdinalIgnoreCase)))))
				{
					list3.Add(dev);
				}
			}
		}
		return list3;
	}

	public async Task<int> RemindUnsubmittedQuizStudentsAsync(List<DeviceInfo> targets, string content)
	{
		if (targets == null || targets.Count == 0)
		{
			return 0;
		}
		List<string> targetIds = targets.Select((DeviceInfo d) => d.ClientId).Distinct().ToList();
		NoticeMessage notice = new NoticeMessage
		{
			Title = "\ud83d\udce2 随堂收卷提醒",
			Content = (string.IsNullOrWhiteSpace(content) ? "距离收卷时间不多了，请抓紧检查并点击提交交卷！" : content.Trim()),
			ClientId = "teacher-server",
			TargetClientIds = targetIds,
			DismissDelay = 12
		};
		await _tcpServer.SendToTargetsAsync(targetIds, notice);
		StatusText = $"已向 {targetIds.Count} 名尚未交卷的学生发送催交提醒";
		_auditService.Log("随堂催交提醒", $"{targetIds.Count}名未交卷学生", notice.Content);
		return targetIds.Count;
	}

	public List<QuizSubmissionItem> GetEligiblePendingSubmissionsForAutoApprove(ActiveQuizItem quiz)
	{
		List<QuizSubmissionItem> list = new List<QuizSubmissionItem>();
		if (quiz == null || !quiz.AutoApproveEnabled)
		{
			return list;
		}
		foreach (QuizSubmissionItem item in QuizSubmissions.Where((QuizSubmissionItem s) => s.IsPending && s.QuizId == quiz.QuizId).ToList())
		{
			if (TryGetVerifiedStudentQuizScore(item.QuizId, item.ClientId, item.StudentId, item.MachineName, out var verifiedScore, out var _) && verifiedScore >= quiz.AutoApproveScoreThreshold)
			{
				item.Score = verifiedScore;
				list.Add(item);
			}
		}
		return list;
	}

	public async Task<int> BatchApproveQuizCheckAsync(IEnumerable<QuizSubmissionItem> items, string mode = "approve_normal", bool isAuto = false)
	{
		List<QuizSubmissionItem> list = items.Where((QuizSubmissionItem i) => i.IsPending).ToList();
		if (list.Count == 0)
		{
			return 0;
		}
		int count = 0;
		foreach (QuizSubmissionItem item in list)
		{
			try
			{
				string clientId = ResolveActiveClientId(item);
				QuizCheckControlMessage message = new QuizCheckControlMessage
				{
					QuizId = item.QuizId,
					Action = mode,
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToClientAsync(clientId, message);
				item.Status = QuizSubmissionStatus.Approved;
				item.IsAutoApproved = isAuto;
				item.IsSelected = false;
				count++;
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[交卷批量放行] 放行失败: " + item.StudentName, ex);
			}
		}
		SaveQuizSubmissionsToFile();
		this.OnQuizSubmissionsStateChanged?.Invoke();
		string operation = (isAuto ? "达标自动放行" : "批量交卷放行");
		StatusText = (isAuto ? $"【达标自动放行】已回溯放行 {count} 名已达标学生并解除全屏" : $"已批量放行 {count} 名学生的交卷申请并解除全屏");
		_auditService.Log(operation, $"{count}名学生", $"成功解除全屏限制: {count}/{list.Count}");
		return count;
	}

	public async Task RelockExamQuizAsync(QuizSubmissionItem item)
	{
		if (item == null)
		{
			return;
		}
		try
		{
			string clientId = ResolveActiveClientId(item);
			QuizCheckControlMessage message = new QuizCheckControlMessage
			{
				QuizId = item.QuizId,
				Action = "relock_exam",
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToClientAsync(clientId, message);
			item.Status = QuizSubmissionStatus.Pending;
			item.IsAutoApproved = false;
			item.IsSelected = false;
			SaveQuizSubmissionsToFile();
			this.OnQuizSubmissionsStateChanged?.Invoke();
			StatusText = "已撤回放行，学生「" + item.StudentName + "」已秒级重新进入全屏锁定考试！";
			_auditService.Log("撤回放行", item.StudentName, "重新强制锁定全屏: " + item.WindowTitle);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[交卷检查] 撤回放行异常: " + item.StudentName, ex);
			StyledMessageBox.Show("撤回放行指令下发失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public async Task RejectQuizCheckAsync(QuizSubmissionItem item, string reason)
	{
		if (item == null)
		{
			return;
		}
		try
		{
			string clientId = ResolveActiveClientId(item);
			QuizCheckControlMessage message = new QuizCheckControlMessage
			{
				QuizId = item.QuizId,
				Action = "reject",
				RejectReason = reason,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToClientAsync(clientId, message);
			item.Status = QuizSubmissionStatus.Rejected;
			item.IsAutoApproved = false;
			item.IsSelected = false;
			item.RejectReason = reason;
			SaveQuizSubmissionsToFile();
			this.OnQuizSubmissionsStateChanged?.Invoke();
			StatusText = "已驳回学生「" + item.StudentName + "」的交卷检查申请";
			_auditService.Log("驳回交卷", item.StudentName, item.WindowTitle + " (理由: " + reason + ")");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[交卷检查] 驳回交卷申请异常: " + item.StudentName, ex);
			StyledMessageBox.Show("驳回指令下发失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public void WatchQuizStudentScreen(QuizSubmissionItem item)
	{
		if (item == null)
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string targetId = ResolveActiveClientId(item);
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == targetId) ?? Devices.FirstOrDefault((DeviceInfo d) => !string.IsNullOrEmpty(item.StudentId) && (d.StudentId == item.StudentId || d.RegistryStudentNumber == item.StudentId)) ?? Devices.FirstOrDefault((DeviceInfo d) => !string.IsNullOrEmpty(item.MachineName) && string.Equals(d.MachineName, item.MachineName, StringComparison.OrdinalIgnoreCase));
			if (deviceInfo == null)
			{
				StyledMessageBox.Show("未找到学生「" + item.StudentName + "」的在线设备，可能已离线。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			else
			{
				Window window = System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault((Window w) => w.IsActive && w is OpenUrlWindow);
				FullscreenMonitorWindow fullscreenMonitorWindow = new FullscreenMonitorWindow(deviceInfo, this);
				if (window != null)
				{
					fullscreenMonitorWindow.Owner = window;
				}
				fullscreenMonitorWindow.Show();
			}
		});
	}

	public async Task<bool> OpenAppWithParamsAsync(string appPath, string arguments, int windowStyle, List<string>? targetClientIds)
	{
		if (string.IsNullOrWhiteSpace(appPath))
		{
			StyledMessageBox.Show("请输入程序路径或执行文件", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		try
		{
			List<string> targetIds = targetClientIds ?? GetSelectedClientIds();
			OpenAppMessage message = new OpenAppMessage
			{
				AppPath = appPath.Trim(),
				Arguments = (arguments?.Trim() ?? string.Empty),
				WindowStyle = windowStyle,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			string text = ((targetIds.Count == 0) ? "全体在线学生" : $"{targetIds.Count} 台指定学生机");
			string value = windowStyle switch
			{
				1 => "最小化", 
				2 => "最大化", 
				_ => "常规", 
			};
			_auditService.Log("开启程序", text, $"{appPath} (参数: {arguments}, 模式: {value})");
			StatusText = "已向 " + text + " 发送开启程序命令: " + Path.GetFileName(appPath);
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("开启程序失败", ex);
			StyledMessageBox.Show("开启程序失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
	}

	public async Task<bool> CloseAppAsync(string processName, bool forceKill, List<string>? targetClientIds)
	{
		if (string.IsNullOrWhiteSpace(processName))
		{
			StyledMessageBox.Show("请输入要关闭的进程名称", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return false;
		}
		try
		{
			List<string> targetIds = targetClientIds ?? GetSelectedClientIds();
			CloseAppMessage message = new CloseAppMessage
			{
				ProcessName = processName.Trim(),
				ForceKill = forceKill,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			string text = ((targetIds.Count == 0) ? "全体在线学生" : $"{targetIds.Count} 台指定学生机");
			string text2 = (forceKill ? "强制结束进程树" : "温和关闭主窗口");
			_auditService.Log("关闭程序", text, processName + " (" + text2 + ")");
			StatusText = "已向 " + text + " 发送关闭程序命令: " + processName;
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("关闭程序失败", ex);
			StyledMessageBox.Show("关闭程序失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
	}

	[RelayCommand]
	private async Task OpenAppAsync()
	{
		await OpenAppWithParamsAsync(OpenAppPath, string.Empty, 0, null);
	}

	[RelayCommand]
	private async Task SilenceOnAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			SilenceOnMessage message = new SilenceOnMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			UpdateDeviceStatus(targetIds, ClientStatus.Silenced);
			if (targetIds.Count == 0)
			{
				IsAllSilenced = true;
			}
			_auditService.Log("开启静默", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "静默模式已开启";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("开启静默失败", ex);
			StyledMessageBox.Show("开启静默失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task SilenceOffAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			SilenceOffMessage message = new SilenceOffMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			RemoveSilenceStatus(targetIds);
			_auditService.Log("关闭静默", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "静默模式已关闭";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("关闭静默失败", ex);
			StyledMessageBox.Show("关闭静默失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task ToggleAllSilenceAsync()
	{
		_ = 1;
		try
		{
			if (IsAllSilenced)
			{
				SilenceOffMessage message = new SilenceOffMessage
				{
					TargetClientIds = new List<string>(),
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(new List<string>(), message);
				RemoveSilenceStatus(new List<string>());
				_auditService.Log("取消全体静默", "全体", "");
				StatusText = "已取消全体静默";
			}
			else
			{
				SilenceOnMessage message2 = new SilenceOnMessage
				{
					TargetClientIds = new List<string>(),
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(new List<string>(), message2);
				UpdateDeviceStatus(new List<string>(), ClientStatus.Silenced);
				IsAllSilenced = true;
				_auditService.Log("全体静默", "全体", "");
				StatusText = "全体静默已开启";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("全体静默切换失败", ex);
		}
	}

	[RelayCommand]
	private async Task ToggleAllBlackScreenAsync()
	{
		_ = 1;
		try
		{
			if (IsAllBlackScreen)
			{
				UnlockScreenMessage message = new UnlockScreenMessage
				{
					TargetClientIds = new List<string>(),
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(new List<string>(), message);
				RemoveBlackScreenStatus(new List<string>());
				_auditService.Log("取消全体黑屏", "全体", "");
				StatusText = "已取消全体黑屏";
			}
			else
			{
				BlackScreenMessage message2 = new BlackScreenMessage
				{
					DisplayText = "教师已开启黑屏，请认真听讲",
					TargetClientIds = new List<string>(),
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(new List<string>(), message2);
				UpdateDeviceStatus(new List<string>(), ClientStatus.BlackScreen);
				IsAllBlackScreen = true;
				_auditService.Log("全体黑屏", "全体", "");
				StatusText = "全体黑屏已开启";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("全体黑屏切换失败", ex);
		}
	}

	[RelayCommand]
	private async Task ShutdownAllConfirmAsync()
	{
		int targetCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
		ConfirmShutdownDialog dlg = new ConfirmShutdownDialog("全体关机", "即将向当前机房内所有在线学生机发送关机指令，请确保学生已保存作业。", showCountdown: true, targetCount);
		if (dlg.ShowDialog() != true)
		{
			return;
		}
		try
		{
			_shutdownAllActiveUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, dlg.CountdownSeconds + 30));
			await ExecuteRobustShutdownAsync(new List<string>(), dlg.CountdownSeconds, "全体关机");
			_auditService.Log("全体关机", "全体", $"倒计时 {dlg.CountdownSeconds}s (多波次加固)");
			StatusText = $"全体关机多波次指令已发送（倒计时 {dlg.CountdownSeconds}s）";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("全体关机失败", ex);
		}
	}

	[RelayCommand]
	private async Task WakeAllConfirmAsync()
	{
		List<DeviceInfo> offlineDevices = Devices.Where((DeviceInfo d) => d.Status == ClientStatus.Offline && !string.IsNullOrEmpty(d.MacAddress)).ToList();
		if (offlineDevices.Count == 0)
		{
			StyledMessageBox.Show("没有可唤醒的离线设备（需要有 MAC 地址记录）");
		}
		else
		{
			if (new ConfirmShutdownDialog("全体开机", "即将向当前所有离线机位发送网络唤醒（WOL）数据包（通过当前选中的网卡多波次发送）。", showCountdown: false, offlineDevices.Count, isShutdown: false).ShowDialog() != true)
			{
				return;
			}
			int sent = 0;
			await Task.WhenAll(((IEnumerable<DeviceInfo>)offlineDevices).Select((Func<DeviceInfo, Task>)async delegate(DeviceInfo device)
			{
				try
				{
					await SendWolPacketAsync(device.MacAddress);
					Interlocked.Increment(ref sent);
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("WOL发送失败: " + device.MachineName, ex);
				}
			}));
			_auditService.Log("全体开机", $"{sent}/{offlineDevices.Count} 台", "3轮脉冲双端口WOL");
			StatusText = $"已发送全体开机指令 ({sent}/{offlineDevices.Count} 台，共3轮多波次广播)";
		}
	}

	[RelayCommand]
	private void SwitchToChatBroadcast()
	{
		ActiveRightPanel = "chat";
		IsPrivateChatMode = false;
	}

	[RelayCommand]
	private async Task DisableUsbAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new DisableUsbMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("禁用USB", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "USB已禁用";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("禁用USB失败", ex);
		}
	}

	[RelayCommand]
	private async Task EnableUsbAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new EnableUsbMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("启用USB", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "USB已启用";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("启用USB失败", ex);
		}
	}

	[RelayCommand]
	private void ToggleMaintenanceMode()
	{
		IsMaintenanceModeEnabled = !IsMaintenanceModeEnabled;
		if (IsMaintenanceModeEnabled)
		{
			StatusText = "\ud83d\udee0 已解锁高级运维模式 (设置中已显示「运维与诊断」Tab)";
			StyledMessageBox.ShowToast("\ud83d\udee0 已解锁高级运维模式 (设置中已显示「运维与诊断」)");
			_auditService.Log("进入高级运维模式", "本地", "通过快捷键解锁隐藏运维功能");
		}
		else
		{
			StatusText = "\ud83d\udd12 已锁定并隐藏高级运维模式";
			StyledMessageBox.ShowToast("\ud83d\udd12 已锁定并隐藏高级运维模式", 2500);
			_auditService.Log("退出高级运维模式", "本地", "已重新隐藏运维功能");
		}
	}

	[RelayCommand]
	private async Task OpenSeatLayoutEditor()
	{
		try
		{
			string text = await ResolveRoomNameAsync();
			if (string.IsNullOrWhiteSpace(text))
			{
				string text2 = ((!string.IsNullOrWhiteSpace(ServerIp)) ? ServerIp : "未获取到有效IP");
				SimpleLogger.Warn("[机位编排拦截] 当前网段未匹配到机房场地，拒绝打开编排器。本机IP: " + text2);
				StyledMessageBox.Show("未检测到当前网络环境所归属的机房场地！\n\n当前网络IP：" + text2 + "\n\n该网段尚未在管理平台登记机房，暂无法使用机位可视化编排。\n请先联系管理员在服务器管理后台添加该机房并绑定对应网段。", "无法使用机位编排", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			SeatLayoutEditorWindow seatLayoutEditorWindow = new SeatLayoutEditorWindow(text, Devices, _tcpServer, _config, delegate(SeatLayoutConfig newLayout)
			{
				_currentSeatLayout = newLayout;
				RefreshSeatMap();
				if (StudentSortMode == "seat_layout")
				{
					SortDevices();
				}
			});
			if (System.Windows.Application.Current?.MainWindow != null && System.Windows.Application.Current.MainWindow.IsVisible)
			{
				seatLayoutEditorWindow.Owner = System.Windows.Application.Current.MainWindow;
			}
			seatLayoutEditorWindow.ShowDialog();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("打开机位可视化编排窗口失败", ex);
			StyledMessageBox.Show("打开机位可视化编排窗口失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task DisableHealthCheckAsync()
	{
		if (StyledMessageBox.Show("此操作将取消学生端进程守护自动关机的计划任务。\n\n⚠ 执行时请确保没有学生在机房，防止学生趁机破解。\n\n确定继续吗？", "取消进程守护关机", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new DisableHealthCheckMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("取消进程守护关机", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "已向学生端发送取消进程守护关机信号";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("取消进程守护关机失败", ex);
		}
	}

	[RelayCommand]
	private async Task EnableHealthCheckAsync()
	{
		if (StyledMessageBox.Show("此操作将还原学生端进程守护自动关机的计划任务。\n\n⚠ 执行时请确保没有学生在机房，防止学生趁机破解。\n\n确定继续吗？", "还原进程守护关机", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new EnableHealthCheckMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("还原进程守护关机", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "已向学生端发送还原进程守护关机信号";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("还原进程守护关机失败", ex);
		}
	}

	private static int GetShutdownMinutesForTier(int tier)
	{
		if (tier >= DisconnectShutdownTiers.Length)
		{
			return DisconnectShutdownTiers[^1];
		}
		return DisconnectShutdownTiers[tier];
	}

	private static int GetWarningMinutesForShutdown(int shutdownMinutes)
	{
		if (shutdownMinutes <= 2)
		{
			return 0;
		}
		return shutdownMinutes - 2;
	}

	private async Task SendDisconnectShutdownConfigAsync(DeviceInfo device)
	{
		int shutdownMinutes = (_disconnectShutdownEnabled ? GetShutdownMinutesForTier(device.DisconnectShutdownTier) : 0);
		int warningMinutes = (_disconnectShutdownEnabled ? GetWarningMinutesForShutdown(shutdownMinutes) : 0);
		try
		{
			await _tcpServer.SendToTargetsAsync(new List<string> { device.ClientId }, new DisconnectShutdownConfigMessage
			{
				ShutdownMinutes = shutdownMinutes,
				WarningMinutes = warningMinutes,
				Enabled = _disconnectShutdownEnabled,
				Tier = device.DisconnectShutdownTier,
				ClientId = "teacher-server"
			});
			SimpleLogger.Info($"已向 {device.ClientId} 发送掉线关机配置: Enabled={_disconnectShutdownEnabled}, Tier={device.DisconnectShutdownTier}, {shutdownMinutes}分钟");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送掉线关机配置失败: " + device.ClientId, ex);
		}
	}

	[RelayCommand]
	private async Task DisableDisconnectShutdownAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new DisconnectShutdownConfigMessage
			{
				ShutdownMinutes = 0,
				WarningMinutes = 0,
				Enabled = false,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_disconnectShutdownEnabled = false;
			_auditService.Log("取消连接掉线关机", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "已取消连接教师端掉线关机";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("取消连接掉线关机失败", ex);
		}
	}

	[RelayCommand]
	private async Task EnableDisconnectShutdownAsync()
	{
		try
		{
			_disconnectShutdownEnabled = true;
			List<string> targetIds = GetSelectedClientIds();
			List<DeviceInfo> list = ((targetIds.Count == 0) ? Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).ToList() : Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList());
			foreach (DeviceInfo item in list)
			{
				await SendDisconnectShutdownConfigAsync(item);
			}
			_auditService.Log("还原连接掉线关机", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "已还原连接教师端掉线关机";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("还原连接掉线关机失败", ex);
		}
	}

	[RelayCommand]
	private async Task AuthorizeAllUninstallAsync()
	{
		List<DeviceInfo> onlineDevices = Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).ToList();
		if (onlineDevices.Count == 0)
		{
			StyledMessageBox.Show("当前没有在线的学生设备。");
		}
		else if (StyledMessageBox.Show($"⚠ 危险操作！\n\n即将授权所有在线学生（共 {onlineDevices.Count} 台）卸载学生端。\n\n卸载后将移除守护服务、开机自启和掉线关机保护等全部防护机制。\n\n授权有效期 30 分钟，过期后需重新授权。\n\n确定要开放卸载吗？", "授权全体学生卸载", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes && VerifyTeacherIdentityForUninstall())
		{
			try
			{
				string authCode = UninstallAuthorizeMessage.GenerateAuthCode(_config.TeacherName);
				await _tcpServer.BroadcastAsync(new UninstallAuthorizeMessage
				{
					ClientId = "teacher-server",
					TeacherName = _config.TeacherName,
					ValidMinutes = 30,
					AuthCode = authCode
				});
				_auditService.Log("一键授权卸载", "全体在线学生", $"共 {onlineDevices.Count} 台");
				StatusText = $"已授权全部 {onlineDevices.Count} 台在线学生卸载（30分钟有效）";
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("授权卸载失败", ex);
				StyledMessageBox.Show("授权卸载失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	private bool VerifyTeacherIdentityForUninstall()
	{
		string text = null;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Huawei\\Secospace Agent\\Config", writable: false);
			text = registryKey?.GetValue("CurrentIBMUser") as string;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("读取教师工号异常", ex);
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			StyledMessageBox.Show("未检测到教师有效认证状态，操作已被拒绝。\n请先登录教师上网账号后再试。", "验证失败", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
		Window window = System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault((Window w) => w.IsActive) ?? System.Windows.Application.Current?.MainWindow;
		InputDialog inputDialog = new InputDialog("教师身份安全验证", "⚠ 警告：学生端卸载将彻底解除机房管控与关机保护！\n为防止学生擅自操作教师机，请输入当前教师工号进行确认：");
		if (window != null)
		{
			inputDialog.Owner = window;
		}
		if (inputDialog.ShowDialog() == true)
		{
			string text2 = inputDialog.InputText?.Trim();
			if (string.Equals(text2, text.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				_auditService?.Log("卸载授权校验通过", "工号: " + text, "");
				return true;
			}
			_auditService?.Log("卸载授权校验失败", "输入: " + text2, "实际工号: " + text);
			StyledMessageBox.Show("工号校验不匹配，操作已被拒绝！", "验证失败", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		return false;
	}

	[RelayCommand]
	private async Task DisableNetworkAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new DisableNetworkMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("禁用网络", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "网络已禁用";
			UpdateDevicesNetworkStatus(targetIds, isDisabled: true);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("禁用网络失败", ex);
		}
	}

	[RelayCommand]
	private async Task EnableNetworkAsync()
	{
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			await _tcpServer.SendToTargetsAsync(targetIds, new EnableNetworkMessage
			{
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("启用网络", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), "");
			StatusText = "网络已启用";
			UpdateDevicesNetworkStatus(targetIds, isDisabled: false);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("启用网络失败", ex);
		}
	}

	[RelayCommand]
	private async Task UpdateTerminateForbiddenWordsAsync()
	{
		try
		{
			_isSyncingForbiddenWordsFromTags = true;
			try
			{
				ForbiddenWords = string.Join("|", ForbiddenWordsTags);
				TerminateForbiddenWords = string.Join("|", TerminateForbiddenWordsTags);
			}
			finally
			{
				_isSyncingForbiddenWordsFromTags = false;
			}
			List<string> targetIds = GetSelectedClientIds();
			List<string> forceList = TerminateForbiddenWordsTags.ToList();
			List<string> forbiddenWords = ForbiddenWordsTags.ToList();
			await _tcpServer.SendToTargetsAsync(targetIds, new ForbiddenWordsUpdateMessage
			{
				ForbiddenWords = forbiddenWords,
				ForceTerminateWords = forceList,
				LenientMode = LenientMode,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			_auditService.Log("终止违禁词下发", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"终止词: {forceList.Count}个");
			StatusText = $"终止违禁词已下发 ({forceList.Count} 个词)";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("下发终止违禁词失败", ex);
		}
	}

	[RelayCommand]
	private async Task ApplyDnsAsync()
	{
		if (string.IsNullOrWhiteSpace(DnsPrimary))
		{
			return;
		}
		try
		{
			List<string> list = new List<string>();
			await _tcpServer.SendToTargetsAsync(list, new SetDnsMessage
			{
				RestoreAuto = false,
				PrimaryDns = DnsPrimary.Trim(),
				SecondaryDns = DnsSecondary.Trim(),
				TargetClientIds = list,
				ClientId = "teacher-server"
			});
			_auditService.Log("DNS 设置", "全体", DnsPrimary + " / " + DnsSecondary);
			StatusText = "DNS 已设置(全体): " + DnsPrimary;
			IsDnsApplied = true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("DNS 设置失败", ex);
		}
	}

	[RelayCommand]
	private async Task RestoreDnsAsync()
	{
		try
		{
			List<string> list = new List<string>();
			await _tcpServer.SendToTargetsAsync(list, new SetDnsMessage
			{
				RestoreAuto = true,
				TargetClientIds = list,
				ClientId = "teacher-server"
			});
			_auditService.Log("DNS 还原", "全体", "");
			StatusText = "DNS 已还原至原始状态(全体)";
			IsDnsApplied = false;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("DNS 恢复失败", ex);
		}
	}

	[RelayCommand]
	private async Task ToggleAllGatewayAsync()
	{
		if (GatewayDisabled)
		{
			await EnableGatewayAsync();
		}
		else
		{
			await DisableGatewayAsync();
		}
	}

	[RelayCommand]
	private async Task DisableGatewayAsync()
	{
		if (StyledMessageBox.Show("确定要对全体学生进行断网管控吗？", "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			List<string> targetIds = new List<string>();
			await _tcpServer.SendToTargetsAsync(targetIds, new NetworkGatewayControlMessage
			{
				Disabled = true,
				TargetClientIds = targetIds,
				ClientId = "teacher-server"
			});
			GatewayDisabled = true;
			_auditService.Log("断网", "全体", "已断开网关");
			StatusText = "学生网络已断开(全体)";
			UpdateDevicesNetworkStatus(targetIds, isDisabled: true);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("断网失败", ex);
		}
	}

	[RelayCommand]
	private async Task EnableGatewayAsync()
	{
		try
		{
			List<string> targetIds = new List<string>();
			List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline && d.IsNetworkDisabled).ToList();
			foreach (DeviceInfo item in list)
			{
				NetworkGatewayControlMessage message = new NetworkGatewayControlMessage
				{
					Disabled = false,
					TargetClientIds = new List<string> { item.ClientId },
					ClientId = "teacher-server",
					BackupRecords = item.SavedGateways
				};
				await _tcpServer.SendToClientAsync(item.ClientId, message);
			}
			GatewayDisabled = false;
			_auditService.Log("恢复网络", "全体", "已恢复网关");
			StatusText = "学生网络已恢复(全体)";
			UpdateDevicesNetworkStatus(targetIds, isDisabled: false);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("恢复网络失败", ex);
		}
	}

	[RelayCommand]
	private async Task ApplyAdapterPolicyAsync()
	{
		try
		{
			_config.DisableStudentWifi = DisableStudentWifi;
			_config.KeepStudentEthernetEnabled = KeepStudentEthernetEnabled;
			_config.Save();
			List<string> list = new List<string>();
			await _tcpServer.SendToTargetsAsync(list, new NetworkAdapterPolicyMessage
			{
				DisableWifi = DisableStudentWifi,
				KeepEthernetEnabled = KeepStudentEthernetEnabled,
				TargetClientIds = list,
				ClientId = "teacher-server"
			});
			string text = "Wi-Fi=" + (DisableStudentWifi ? "禁止打开" : "允许打开") + ", 以太网=" + (KeepStudentEthernetEnabled ? "禁止禁用(自动恢复)" : "允许禁用");
			_auditService.Log("网卡策略", "全体", text);
			StatusText = "网卡策略已下发(全体): " + text;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("下发网卡策略失败", ex);
		}
	}

	[RelayCommand]
	private void ToggleMuteInspectionNotice()
	{
		IsMuteInspectionNotice = !IsMuteInspectionNotice;
		SimpleLogger.Info($"[巡课提醒] 静音状态切换为: {IsMuteInspectionNotice}");
	}

	[RelayCommand]
	private void ShowGuide()
	{
		try
		{
			string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "手册.html");
			if (File.Exists(text))
			{
				SimpleLogger.Info("[教学引导] 正在使用系统默认浏览器打开手册: " + text);
				Process.Start(new ProcessStartInfo
				{
					FileName = text,
					UseShellExecute = true
				});
			}
			else
			{
				SimpleLogger.Warn("[教学引导] 打开手册失败，文件不存在: " + text);
				StyledMessageBox.Show("未找到使用手册文件，请检查安装目录下是否存在《手册.html》。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[教学引导] 打开手册异常", ex);
			StyledMessageBox.Show("无法打开使用手册：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void InitLoginGroupViews()
	{
		_loggedInDevicesCvs.Source = Devices;
		_loggedInDevicesCvs.Filter += delegate(object s, FilterEventArgs e)
		{
			if (e.Item is DeviceInfo deviceInfo)
			{
				e.Accepted = deviceInfo.IsLoggedIn;
			}
		};
		_unloggedDevicesCvs.Source = Devices;
		_unloggedDevicesCvs.Filter += delegate(object s, FilterEventArgs e)
		{
			if (e.Item is DeviceInfo deviceInfo)
			{
				e.Accepted = !deviceInfo.IsLoggedIn;
			}
		};
		Devices.CollectionChanged += OnDevicesCollectionChangedForLoginGroups;
		foreach (DeviceInfo device in Devices)
		{
			device.PropertyChanged += OnDevicePropertyChangedForLoginGroups;
		}
	}

	private void OnDevicesCollectionChangedForLoginGroups(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.NewItems != null)
		{
			foreach (DeviceInfo newItem in e.NewItems)
			{
				newItem.PropertyChanged += OnDevicePropertyChangedForLoginGroups;
			}
		}
		if (e.OldItems != null)
		{
			foreach (DeviceInfo oldItem in e.OldItems)
			{
				oldItem.PropertyChanged -= OnDevicePropertyChangedForLoginGroups;
			}
		}
		UpdateLoginGroupCounts();
	}

	private void OnDevicePropertyChangedForLoginGroups(object? sender, PropertyChangedEventArgs e)
	{
		string propertyName = e.PropertyName;
		if ((propertyName == "IsLoggedIn" || propertyName == "StudentName") ? true : false)
		{
			RefreshLoginGroupViews();
		}
	}

	public void SetDeviceContextMenuOpen(bool isOpen)
	{
		if (isOpen)
		{
			_openDeviceContextMenuCount++;
			return;
		}
		_openDeviceContextMenuCount = Math.Max(0, _openDeviceContextMenuCount - 1);
		if (_openDeviceContextMenuCount == 0)
		{
			bool pendingSortWhileMenuOpen = _pendingSortWhileMenuOpen;
			bool pendingLoginGroupRefreshWhileMenuOpen = _pendingLoginGroupRefreshWhileMenuOpen;
			_pendingSortWhileMenuOpen = false;
			_pendingLoginGroupRefreshWhileMenuOpen = false;
			if (pendingSortWhileMenuOpen)
			{
				SortDevices();
			}
			else if (pendingLoginGroupRefreshWhileMenuOpen)
			{
				RefreshLoginGroupViews();
			}
		}
	}

	public void RefreshLoginGroupViews()
	{
		if (_openDeviceContextMenuCount > 0)
		{
			_pendingLoginGroupRefreshWhileMenuOpen = true;
			UpdateLoginGroupCounts();
			return;
		}
		Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher;
		if (dispatcher != null)
		{
			dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(update));
		}
		else
		{
			update();
		}
		void update()
		{
			if (_openDeviceContextMenuCount > 0)
			{
				_pendingLoginGroupRefreshWhileMenuOpen = true;
			}
			else
			{
				_loggedInDevicesCvs.View?.Refresh();
				_unloggedDevicesCvs.View?.Refresh();
				UpdateLoginGroupCounts();
			}
		}
	}

	private void UpdateLoginGroupCounts()
	{
		Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess())
		{
			dispatcher.BeginInvoke(new Action(update));
		}
		else
		{
			update();
		}
		void update()
		{
			OnPropertyChanged("LoggedInDeviceCount");
			OnPropertyChanged("UnloggedDeviceCount");
			OnPropertyChanged("HasLoggedInDevices");
			OnPropertyChanged("HasUnloggedDevices");
		}
	}

	private void SetBroadcastFixedSizeState(bool isFixedSize)
	{
		if (_isBroadcastFixedSize != isFixedSize)
		{
			_isBroadcastFixedSize = isFixedSize;
			OnPropertyChanged("IsBroadcastFixedSize");
		}
	}

	public bool BringBroadcastWindowToFront()
	{
		return _broadcastService.BringBroadcastWindowToFront();
	}

	public void RefreshHasSelectedStudents()
	{
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected).ToList();
		HasSelectedStudents = list.Count > 0;
		HasSelectedOnlineDevices = list.Any((DeviceInfo d) => d.Status != ClientStatus.Offline);
		HasSelectedOfflineDevices = list.Any((DeviceInfo d) => d.Status == ClientStatus.Offline);
		SelectedCountText = ((list.Count == 0 || list.Count == Devices.Count) ? "默认所有人" : $"已选 {list.Count}/{Devices.Count} 人");
		OnPropertyChanged("SelectedStudentNames");
		OnPropertyChanged("IsSelectedAnyBlackScreen");
		OnPropertyChanged("IsSelectedAnySilenced");
		OnPropertyChanged("IsSelectedAnyNetworkDisabled");
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	private (int W, int H) ComputePresetPixels(int pct)
	{
		int num = GetSystemMetrics(0);
		int num2 = GetSystemMetrics(1);
		if (num <= 0)
		{
			num = (int)SystemParameters.PrimaryScreenWidth;
		}
		if (num2 <= 0)
		{
			num2 = (int)SystemParameters.PrimaryScreenHeight;
		}
		if (num <= 0)
		{
			num = 1920;
		}
		if (num2 <= 0)
		{
			num2 = 1080;
		}
		int item = (int)((double)(num * pct) / 100.0) & -2;
		int item2 = (int)((double)(num2 * pct) / 100.0) & -2;
		return (W: item, H: item2);
	}

	[RelayCommand]
	private void ApplyFocusPreset(string preset)
	{
		if (preset.EndsWith("%") && int.TryParse(preset.TrimEnd('%'), out var result))
		{
			(int W, int H) tuple = ComputePresetPixels(result);
			int item = tuple.W;
			int item2 = tuple.H;
			BroadcastFocusWidth = item;
			BroadcastFocusHeight = item2;
		}
		else
		{
			string[] array = preset.Split('x');
			if (array.Length == 2 && int.TryParse(array[0], out var result2) && int.TryParse(array[1], out var result3))
			{
				BroadcastFocusWidth = result2;
				BroadcastFocusHeight = result3;
			}
		}
		ActiveFocusPreset = preset;
	}

	private void OnBroadcastStartedForAttentionCheck(List<string> targetIds)
	{
		_attentionBroadcastTargetIds = new HashSet<string>(targetIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
		if (EnableBroadcastAttentionCheck)
		{
			ScheduleNextAttentionCheck();
		}
	}

	private void CancelActiveAttentionCheck()
	{
		lock (_attentionCheckLock)
		{
			_broadcastAttentionCheckTimer?.Dispose();
			_broadcastAttentionCheckTimer = null;
			AttentionCheckSession activeAttentionCheckSession = _activeAttentionCheckSession;
			_activeAttentionCheckSession = null;
			try
			{
				activeAttentionCheckSession?.Cts.Cancel();
			}
			catch
			{
			}
		}
	}

	private void StopAttentionCheckTimer()
	{
		lock (_attentionCheckLock)
		{
			_broadcastAttentionCheckTimer?.Dispose();
			_broadcastAttentionCheckTimer = null;
		}
	}

	private void ScheduleNextAttentionCheck()
	{
		lock (_attentionCheckLock)
		{
			_broadcastAttentionCheckTimer?.Dispose();
			_broadcastAttentionCheckTimer = null;
			if (!IsBroadcasting || !EnableBroadcastAttentionCheck)
			{
				return;
			}
			int num = Math.Max(1, BroadcastAttentionCheckMinMinutes);
			int num2 = Math.Max(num, BroadcastAttentionCheckMaxMinutes);
			int minValue = num * 60;
			int num3 = num2 * 60;
			int num4 = Random.Shared.Next(minValue, num3 + 1);
			SimpleLogger.Info($"[防挂机抽查] 已安排下一次随机抽查：将在 {num4 / 60}分{num4 % 60}秒 后触发");
			_broadcastAttentionCheckTimer = new System.Threading.Timer(async delegate
			{
				try
				{
					if (IsBroadcasting && EnableBroadcastAttentionCheck)
					{
						await RunAttentionCheckAsync(isManual: false);
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[防挂机抽查] 定时抽查执行异常", ex);
				}
			}, null, TimeSpan.FromSeconds(num4), Timeout.InfiniteTimeSpan);
		}
	}

	[RelayCommand]
	public async Task TriggerAttentionCheckAsync()
	{
		await RunAttentionCheckAsync(isManual: true);
	}

	private async Task RunAttentionCheckAsync(bool isManual)
	{
		List<string> list = System.Windows.Application.Current.Dispatcher.Invoke(() => (from d in Devices
			where !d.IsVirtual && d.Status != ClientStatus.Offline
			select d.ClientId).ToList());
		if (_attentionBroadcastTargetIds.Count > 0 && IsBroadcasting)
		{
			list = list.Where((string id) => _attentionBroadcastTargetIds.Contains(id)).ToList();
		}
		AttentionCheckSession session = null;
		string tip = null;
		bool flag = false;
		lock (_attentionCheckLock)
		{
			if (!isManual && (!IsBroadcasting || !EnableBroadcastAttentionCheck))
			{
				return;
			}
			if (_activeAttentionCheckSession != null)
			{
				tip = "当前已有听课抽查正在进行中，请等待本轮结束。";
			}
			else if (list.Count == 0)
			{
				tip = "当前没有在线学生，无法发起抽查。";
				flag = !isManual;
			}
			else
			{
				session = new AttentionCheckSession
				{
					CheckId = Guid.NewGuid().ToString("N"),
					TargetClientIds = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase),
					TimeoutSeconds = Math.Max(5, BroadcastAttentionCheckTimeoutSeconds),
					RewardPoints = Math.Max(1, BroadcastAttentionCheckRewardPoints),
					PenaltyPoints = Math.Max(0, BroadcastAttentionCheckPenaltyPoints)
				};
				_activeAttentionCheckSession = session;
			}
		}
		if (session == null)
		{
			if (isManual && tip != null)
			{
				System.Windows.Application.Current.Dispatcher.Invoke(() => StyledMessageBox.Show(tip));
			}
			if (flag)
			{
				ScheduleNextAttentionCheck();
			}
			return;
		}
		try
		{
			AttentionCheckMessage message = new AttentionCheckMessage
			{
				CheckId = session.CheckId,
				TimeoutSeconds = session.TimeoutSeconds,
				RewardPoints = session.RewardPoints,
				PenaltyPoints = session.PenaltyPoints,
				Title = "\ud83c\udfaf 听课防挂机抽查",
				Prompt = "教师发起了听课抽查，请立即点击打卡加分！"
			};
			await _tcpServer.SendToTargetsAsync(session.TargetClientIds.ToList(), message);
			_auditService.Log("听课抽查", "全体", $"发起抽查（批次:{session.CheckId.Substring(0, 6)}，限时:{session.TimeoutSeconds}秒，+{session.RewardPoints}/-{session.PenaltyPoints}分）");
			StatusText = $"[听课抽查] 已向全班发起打卡抽查，限时 {session.TimeoutSeconds} 秒...";
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					await Task.Delay(TimeSpan.FromSeconds(session.TimeoutSeconds + 2), session.Cts.Token);
					await CompleteAttentionCheckSessionAsync(session);
				}
				catch (TaskCanceledException)
				{
				}
				catch (Exception ex3)
				{
					SimpleLogger.Error("[防挂机抽查] 结算异常", ex3);
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[防挂机抽查] 发起抽查失败", ex);
			lock (_attentionCheckLock)
			{
				if (_activeAttentionCheckSession == session)
				{
					_activeAttentionCheckSession = null;
				}
			}
			if (!isManual && IsBroadcasting && EnableBroadcastAttentionCheck)
			{
				ScheduleNextAttentionCheck();
			}
		}
	}

	private void HandleAttentionCheckResponse(string clientId, AttentionCheckResponseMessage response)
	{
		if (response == null)
		{
			return;
		}
		if (!string.IsNullOrEmpty(response.CheckId) && response.CheckId.StartsWith("exam_local_"))
		{
			System.Windows.Application.Current?.Dispatcher.InvokeAsync((Func<Task>)async delegate
			{
				_ = 1;
				try
				{
					DeviceInfo device = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId) ?? Devices.FirstOrDefault((DeviceInfo d) => (!string.IsNullOrEmpty(response.ClientId) && d.ClientId == response.ClientId) || (!string.IsNullOrEmpty(response.StudentId) && (d.StudentId == response.StudentId || d.RegistryStudentNumber == response.StudentId)));
					if (device != null)
					{
						if (response.Success)
						{
							if (ExamAttentionCheckRewardPoints > 0)
							{
								await AdjustScoreForDeviceAsync(device, ExamAttentionCheckRewardPoints, "考场在位核验打卡");
								SimpleLogger.Info($"[考场在位核验] 学生 {device.StudentName}({device.ClientId}) 试卷静止在位打卡通过 (+{ExamAttentionCheckRewardPoints}分)");
							}
						}
						else if (ExamAttentionCheckPenaltyPoints > 0)
						{
							await AdjustScoreForDeviceAsync(device, -ExamAttentionCheckPenaltyPoints, "考场试卷脱岗未确认");
							SimpleLogger.Warn($"[考场在位核验] 学生 {device.StudentName}({device.ClientId}) 试卷长时间静止且超时脱岗 (-{ExamAttentionCheckPenaltyPoints}分)");
						}
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[考场在位核验] 处理学生 " + clientId + " 本地打卡回执异常", ex);
				}
			});
			return;
		}
		string effectiveClientId = clientId;
		AttentionCheckSession session;
		lock (_attentionCheckLock)
		{
			session = _activeAttentionCheckSession;
			if (session == null || session.CheckId != response.CheckId)
			{
				return;
			}
			string text = null;
			if (session.TargetClientIds.Contains(clientId))
			{
				text = clientId;
			}
			else if (!string.IsNullOrEmpty(response.ClientId) && session.TargetClientIds.Contains(response.ClientId))
			{
				text = response.ClientId;
			}
			else
			{
				DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId || (!string.IsNullOrEmpty(response.ClientId) && d.ClientId == response.ClientId) || (!string.IsNullOrEmpty(response.StudentId) && (d.StudentId == response.StudentId || d.RegistryStudentNumber == response.StudentId)));
				if (deviceInfo != null && session.TargetClientIds.Contains(deviceInfo.ClientId))
				{
					text = deviceInfo.ClientId;
				}
			}
			if (text == null)
			{
				SimpleLogger.Warn($"[防挂机抽查] 收到未在抽查目标列表中的学生回执: ClientId={clientId}, RespClientId={response.ClientId}, CheckId={response.CheckId}");
				return;
			}
			effectiveClientId = text;
			session.RespondedClientIds.Add(text);
			session.RespondedClientIds.Add(clientId);
			if (!string.IsNullOrEmpty(response.ClientId))
			{
				session.RespondedClientIds.Add(response.ClientId);
			}
			if (response.Success)
			{
				session.SucceededCount++;
			}
			else
			{
				session.ReportedTimeoutCount++;
			}
		}
		System.Windows.Application.Current?.Dispatcher.InvokeAsync((Func<Task>)async delegate
		{
			_ = 1;
			try
			{
				DeviceInfo device = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == effectiveClientId) ?? Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId) ?? Devices.FirstOrDefault((DeviceInfo d) => (!string.IsNullOrEmpty(response.ClientId) && d.ClientId == response.ClientId) || (!string.IsNullOrEmpty(response.StudentId) && (d.StudentId == response.StudentId || d.RegistryStudentNumber == response.StudentId)));
				if (device != null)
				{
					bool num = session.CheckId.StartsWith("exam");
					string reason = (num ? "考场专注度打卡" : "听课抽查打卡");
					string reason2 = (num ? "考场抽查超时未响应" : "听课抽查超时未响应");
					if (response.Success)
					{
						await AdjustScoreForDeviceAsync(device, session.RewardPoints, reason);
						SimpleLogger.Info($"[防挂机抽查] 学生 {device.StudentName}({device.ClientId}) 打卡成功 (+{session.RewardPoints}分, 耗时{response.ElapsedSeconds}s)");
					}
					else
					{
						if (session.PenaltyPoints > 0)
						{
							await AdjustScoreForDeviceAsync(device, -session.PenaltyPoints, reason2);
						}
						SimpleLogger.Warn($"[防挂机抽查] 学生 {device.StudentName}({device.ClientId}) 超时未打卡 (-{session.PenaltyPoints}分)");
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[防挂机抽查] 处理学生 " + clientId + " 打卡回执异常", ex);
			}
		});
	}

	private async Task CompleteAttentionCheckSessionAsync(AttentionCheckSession session)
	{
		List<string> unrespondedClientIds;
		int rewardCount;
		int reportedTimeoutCount;
		lock (_attentionCheckLock)
		{
			if (_activeAttentionCheckSession != session)
			{
				return;
			}
			_activeAttentionCheckSession = null;
			unrespondedClientIds = session.TargetClientIds.Except(session.RespondedClientIds).ToList();
			rewardCount = session.SucceededCount;
			reportedTimeoutCount = session.ReportedTimeoutCount;
		}
		bool isExam = session.CheckId.StartsWith("exam");
		string failReason = (isExam ? "考场抽查超时未响应" : "听课抽查超时未响应");
		string titlePrefix = (isExam ? "考场专注度抽查" : "听课抽查");
		await System.Windows.Application.Current.Dispatcher.InvokeAsync((Func<Task>)async delegate
		{
			int penaltyCount = reportedTimeoutCount;
			if (session.PenaltyPoints > 0 && unrespondedClientIds.Count > 0)
			{
				foreach (string cid in unrespondedClientIds)
				{
					DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == cid);
					if (deviceInfo != null && deviceInfo.Status != ClientStatus.Offline)
					{
						await AdjustScoreForDeviceAsync(deviceInfo, -session.PenaltyPoints, failReason);
						penaltyCount++;
					}
				}
			}
			string text = $"{titlePrefix}结束：{rewardCount} 人打卡成功(+{session.RewardPoints}分)，{penaltyCount} 人未响应(-{session.PenaltyPoints}分)";
			_auditService.Log(titlePrefix + "结果", "全体", text);
			StatusText = text;
			SimpleLogger.Info("[防挂机抽查] " + text);
		}).Task.Unwrap();
		if (!isExam && IsBroadcasting && EnableBroadcastAttentionCheck)
		{
			ScheduleNextAttentionCheck();
		}
	}

	[RelayCommand]
	private void ApplyBroadcastPreset(string preset)
	{
		switch (preset)
		{
		case "low":
			BroadcastFrameRate = 15;
			BroadcastBitrateKbps = 2000;
			BroadcastCrf = 28;
			BroadcastEncoderPreset = 0;
			BroadcastUseCrf = true;
			break;
		case "medium":
			BroadcastFrameRate = 30;
			BroadcastBitrateKbps = 4000;
			BroadcastCrf = 23;
			BroadcastEncoderPreset = 2;
			BroadcastUseCrf = true;
			break;
		case "high":
			BroadcastFrameRate = 30;
			BroadcastBitrateKbps = 8000;
			BroadcastCrf = 18;
			BroadcastEncoderPreset = 3;
			BroadcastUseCrf = true;
			break;
		}
		ActiveBroadcastPreset = preset;
	}

	private bool IsFocusPresetMatchingDimensions(int w, int h)
	{
		string activeFocusPreset = ActiveFocusPreset;
		if (string.IsNullOrEmpty(activeFocusPreset))
		{
			return false;
		}
		if (activeFocusPreset.EndsWith("%") && int.TryParse(activeFocusPreset.TrimEnd('%'), out var result))
		{
			var (num, num2) = ComputePresetPixels(result);
			if (w == num)
			{
				return h == num2;
			}
			return false;
		}
		string[] array = activeFocusPreset.Split('x');
		if (array.Length == 2 && int.TryParse(array[0], out var result2) && int.TryParse(array[1], out var result3))
		{
			if (w == result2)
			{
				return h == result3;
			}
			return false;
		}
		return false;
	}

	[RelayCommand]
	private void ZoomInSeatMap()
	{
		SeatMapZoomRatio = Math.Clamp(Math.Round(SeatMapZoomRatio + 0.1, 2), 0.4, 1.5);
	}

	[RelayCommand]
	private void ZoomOutSeatMap()
	{
		SeatMapZoomRatio = Math.Clamp(Math.Round(SeatMapZoomRatio - 0.1, 2), 0.4, 1.5);
	}

	[RelayCommand]
	private void ResetSeatMapZoom()
	{
		SeatMapZoomRatio = 1.0;
	}

	[RelayCommand]
	private void ClearStudentDebugLogs()
	{
		StudentDebugLogs.Clear();
	}

	[RelayCommand]
	public async Task RefreshLicenseStatusAsync()
	{
		TeacherConfig cfg = TeacherConfig.Load();
		LicenseMachineId = LicenseService.GetMachineId();
		bool onlineVerified = false;
		bool isOnlineMode = LicenseService.IsOnlineMode(cfg);
		if (isOnlineMode)
		{
			LicenseStatusText = "\ud83d\udd04 验证中...";
			try
			{
				onlineVerified = await LicenseService.VerifyOnlineAsync(cfg);
				cfg = TeacherConfig.Load();
			}
			catch
			{
			}
		}
		(bool, string, string) tuple = LicenseService.EvaluateLocalOfflineGrace(cfg);
		if (onlineVerified)
		{
			LicenseMode = "\ud83c\udf10 服务器在线授权";
			LicenseStatusText = "✅ 已授权 (服务器实时核验)";
		}
		else if (tuple.Item1)
		{
			LicenseMode = tuple.Item2;
			LicenseStatusText = (isOnlineMode ? "✅ 已授权 (服务器未连接，已自动使用本地授权)" : "✅ 已授权 (本地离线授权)");
		}
		else if (isOnlineMode)
		{
			LicenseMode = "\ud83c\udf10 服务器在线授权 (未通过)";
			LicenseStatusText = "❌ 验证未通过或连接超时";
		}
		else
		{
			LicenseMode = "⚠ 未配置授权";
			LicenseStatusText = "⚠ 未配置服务器或本地授权凭据";
		}
		LicenseSchoolName = ((!string.IsNullOrWhiteSpace(cfg.LicenseSchoolName)) ? cfg.LicenseSchoolName : "—");
		_tcpServer.MaxStudents = cfg.LicenseMaxStudents;
		_licenseMaxStudents = cfg.LicenseMaxStudents;
		if (cfg.LicenseMaxDevices > 0)
		{
			LicenseDeviceCount = $"{cfg.LicenseActivatedCount} / {cfg.LicenseMaxDevices}";
		}
		else
		{
			LicenseDeviceCount = "—";
		}
		int value = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
		if (cfg.LicenseMaxStudents > 0)
		{
			LicenseStudentLimit = $"{value} / {cfg.LicenseMaxStudents}";
		}
		else
		{
			LicenseStudentLimit = $"{value} / 不限制";
		}
		if (!string.IsNullOrWhiteSpace(cfg.LicenseExpiresAt))
		{
			if (DateTime.TryParse(cfg.LicenseExpiresAt, null, DateTimeStyles.RoundtripKind, out var result))
			{
				LicenseExpiresText = result.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
				if (result <= DateTime.UtcNow)
				{
					LicenseStatusText = "❌ 授权已过期";
				}
			}
			else
			{
				LicenseExpiresText = cfg.LicenseExpiresAt;
			}
		}
		else
		{
			LicenseExpiresText = (tuple.Item1 ? "永久有效 (或未设限制)" : "—");
		}
		LicenseMaxNodes = ((cfg.LicenseMaxDevices > 0) ? cfg.LicenseMaxDevices.ToString() : "—");
	}

	private void RefreshLicenseStatus()
	{
		RefreshLicenseStatusAsync();
	}

	[RelayCommand]
	private void CycleStudentLabel()
	{
		string studentLabelMode = StudentLabelMode;
		string studentLabelMode2 = ((studentLabelMode == "name") ? "ip" : ((!(studentLabelMode == "ip")) ? "name" : "hostname"));
		StudentLabelMode = studentLabelMode2;
	}

	[RelayCommand]
	private async Task SendIdleChallengeAsync()
	{
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Random rng = new Random();
		foreach (DeviceInfo item in list)
		{
			int num = rng.Next(1, 50);
			int num2 = rng.Next(1, 50);
			int pendingChallengeAnswer = num + num2;
			item.PendingChallengeAnswer = pendingChallengeAnswer;
			item.LastChallengeTime = DateTime.Now;
			item.ChallengeResult = "待回答";
			IdleChallengeMessage message = new IdleChallengeMessage
			{
				ClientId = item.ClientId,
				Question = $"{num} + {num2} = ?",
				TimeoutSeconds = 30
			};
			await _tcpServer.SendToClientAsync(item.ClientId, message);
		}
	}

	[RelayCommand]
	private void ToggleAlertSettings()
	{
		ShowAlertSettingsPanel = !ShowAlertSettingsPanel;
	}

	private bool CheckMultiIndicatorAlert(DeviceInfo device)
	{
		if (device.IdleSeconds >= AlertIdleThresholdSeconds && device.MouseClickCount5Min + device.KeyPressCount5Min < AlertMinOpsCount)
		{
			return device.WindowSwitchCount5Min < AlertMinWindowSwitches;
		}
		return false;
	}

	[RelayCommand]
	private void SetSortMode(string mode)
	{
		StudentSortMode = mode;
	}

	private static bool IsValidRoomName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		string text = name.Trim();
		if (text.Contains('/') || text.Contains('\\') || text == "未识别机房")
		{
			return false;
		}
		if ((text.Contains('.') || text.Contains(':')) && IPAddress.TryParse(text, out IPAddress _))
		{
			return false;
		}
		return true;
	}

	private List<string> GetRoomLookupCandidateIps()
	{
		Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess())
		{
			return dispatcher.Invoke((Func<List<string>>)GetRoomLookupCandidateIps);
		}
		List<string> list = new List<string>(3);
		string text = ((!string.IsNullOrWhiteSpace(ServerIp)) ? ServerIp : _config?.AdvertiseAddress);
		if (!string.IsNullOrWhiteSpace(text) && !list.Contains(text))
		{
			list.Add(text);
		}
		string text2 = Devices.FirstOrDefault((DeviceInfo d) => !d.IsVirtual && d.Status == ClientStatus.Online && !string.IsNullOrWhiteSpace(d.IpAddress))?.IpAddress;
		if (!string.IsNullOrWhiteSpace(text2) && !list.Contains(text2))
		{
			list.Add(text2);
		}
		return list;
	}

	public string GetRoomNameBySubnet()
	{
		foreach (string roomLookupCandidateIp in GetRoomLookupCandidateIps())
		{
			string text = SeatLayoutConfig.FindRoomNameByIp(roomLookupCandidateIp);
			if (IsValidRoomName(text))
			{
				if (string.IsNullOrEmpty(DetectedRoomId))
				{
					DetectedRoomId = text;
				}
				return text;
			}
		}
		if (IsValidRoomName(DetectedRoomId))
		{
			return DetectedRoomId;
		}
		if (IsValidRoomName(LicenseService.CurrentRoomName))
		{
			if (string.IsNullOrEmpty(DetectedRoomId))
			{
				DetectedRoomId = LicenseService.CurrentRoomName;
			}
			return LicenseService.CurrentRoomName;
		}
		return string.Empty;
	}

	public async Task<string> ResolveRoomNameAsync(bool allowSkipOnRecentFailure = false)
	{
		string roomNameBySubnet = GetRoomNameBySubnet();
		if (!string.IsNullOrWhiteSpace(roomNameBySubnet))
		{
			return roomNameBySubnet;
		}
		if (string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
		{
			return string.Empty;
		}
		if (allowSkipOnRecentFailure && (DateTime.UtcNow - _lastRoomLookupFailedUtc).TotalSeconds < 30.0)
		{
			return string.Empty;
		}
		List<string> roomLookupCandidateIps = GetRoomLookupCandidateIps();
		if (roomLookupCandidateIps.Count == 0)
		{
			return string.Empty;
		}
		string url = _config.LicenseApiUrl.TrimEnd('/') + "/lookup_room";
		string resolved = (await Task.WhenAll(roomLookupCandidateIps.Select(async delegate(string ip)
		{
			_ = 1;
			try
			{
				JObject jObject = new JObject { ["ip"] = ip };
				using StringContent content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json");
				HttpResponseMessage httpResponseMessage = await RoomLookupHttp.PostAsync(url, content);
				if (httpResponseMessage.IsSuccessStatusCode)
				{
					string text = JObject.Parse(await httpResponseMessage.Content.ReadAsStringAsync())["room_id"]?.ToString()?.Trim() ?? string.Empty;
					if (IsValidRoomName(text))
					{
						return text;
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[机位场地解析] 尝试从后端解析机房失败 (IP: " + ip + "): " + ex.Message);
			}
			return string.Empty;
		}).ToList())).FirstOrDefault((string r) => !string.IsNullOrWhiteSpace(r)) ?? string.Empty;
		if (IsValidRoomName(resolved))
		{
			Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher;
			if (dispatcher != null && !dispatcher.CheckAccess())
			{
				dispatcher.Invoke(() => DetectedRoomId = resolved);
			}
			else
			{
				DetectedRoomId = resolved;
			}
			return resolved;
		}
		_lastRoomLookupFailedUtc = DateTime.UtcNow;
		return string.Empty;
	}

	private int GetDeviceSeatOrder(DeviceInfo d)
	{
		if (_currentSeatLayout == null || (!_currentSeatLayout.MatchesIp(d.IpAddress) && !string.IsNullOrWhiteSpace(_currentSeatLayout.IpSubnet)))
		{
			SeatLayoutConfig seatLayoutConfig = ((!string.IsNullOrWhiteSpace(d.IpAddress)) ? SeatLayoutConfig.FindLayoutByIp(d.IpAddress) : null);
			if (seatLayoutConfig != null)
			{
				_currentSeatLayout = seatLayoutConfig;
			}
			else if (_currentSeatLayout == null)
			{
				string roomNameBySubnet = GetRoomNameBySubnet();
				if (!string.IsNullOrWhiteSpace(roomNameBySubnet))
				{
					_currentSeatLayout = SeatLayoutConfig.Load(roomNameBySubnet);
				}
			}
		}
		return _currentSeatLayout?.GetSeatNumber(d.IpAddress, d.MachineName) ?? 0;
	}

	public async Task EnsureRemoteSeatLayoutLoadedAsync(string roomName)
	{
		if (string.IsNullOrWhiteSpace(roomName) || string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
		{
			return;
		}
		try
		{
			SeatLayoutConfig seatLayoutConfig = await SeatLayoutService.LoadLayoutAsync(roomName, _config);
			if (seatLayoutConfig == null || seatLayoutConfig.Slots.Count <= 0 || (_currentSeatLayout != null && string.Equals(_currentSeatLayout.RoomName, seatLayoutConfig.RoomName, StringComparison.OrdinalIgnoreCase) && !(seatLayoutConfig.UpdatedAt > _currentSeatLayout.UpdatedAt) && !_currentSeatLayout.Slots.All((SeatSlot s) => string.IsNullOrEmpty(s.IpAddress))))
			{
				return;
			}
			_currentSeatLayout = seatLayoutConfig;
			SimpleLogger.Info("[机位排布] 成功获取机房【" + roomName + "】服务端最新排布，热刷新机位图...");
			(System.Windows.Application.Current?.Dispatcher)?.Invoke(delegate
			{
				RefreshSeatMap();
				if (StudentSortMode == "seat_layout")
				{
					SortDevices();
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[机位排布] 异步同步机房【" + roomName + "】排布异常: " + ex.Message);
		}
	}

	private void RefreshSeatMap()
	{
		if (System.Windows.Application.Current?.Dispatcher != null && !System.Windows.Application.Current.Dispatcher.CheckAccess())
		{
			System.Windows.Application.Current.Dispatcher.Invoke(RefreshSeatMap);
			return;
		}
		string roomNameBySubnet = GetRoomNameBySubnet();
		SimpleLogger.Info($"[机位排布] 正在刷新机位图 (识别场地: '{(string.IsNullOrWhiteSpace(roomNameBySubnet) ? "未识别" : roomNameBySubnet)}', 在线设备: {Devices.Count((DeviceInfo d) => !d.IsVirtual)}台)...");
		SeatLayoutConfig seatLayoutConfig = (from d in Devices
			where !d.IsVirtual && !string.IsNullOrWhiteSpace(d.IpAddress)
			select SeatLayoutConfig.FindLayoutByIp(d.IpAddress)).FirstOrDefault((SeatLayoutConfig layout) => layout != null);
		if (seatLayoutConfig != null)
		{
			_currentSeatLayout = seatLayoutConfig;
		}
		else if (!string.IsNullOrWhiteSpace(roomNameBySubnet) && (_currentSeatLayout == null || !string.Equals(_currentSeatLayout.RoomName, roomNameBySubnet, StringComparison.OrdinalIgnoreCase)))
		{
			_currentSeatLayout = SeatLayoutConfig.Load(roomNameBySubnet);
		}
		if (!string.IsNullOrWhiteSpace(roomNameBySubnet) && !string.Equals(_lastSyncedRemoteRoom, roomNameBySubnet, StringComparison.OrdinalIgnoreCase))
		{
			_lastSyncedRemoteRoom = roomNameBySubnet;
			EnsureRemoteSeatLayoutLoadedAsync(roomNameBySubnet);
		}
		SeatLayoutConfig currentSeatLayout = _currentSeatLayout;
		if (currentSeatLayout == null)
		{
			return;
		}
		int num = Math.Max(1, currentSeatLayout.Rows);
		int num2 = Math.Max(1, currentSeatLayout.Cols);
		HashSet<DeviceInfo> hashSet = new HashSet<DeviceInfo>(Devices.Where((DeviceInfo d) => !d.IsVirtual).ToList());
		Dictionary<(int, int), SeatSlot> dictionary = (from seatSlot in currentSeatLayout.Slots
			group seatSlot by (Row: seatSlot.Row, Col: seatSlot.Col)).ToDictionary((IGrouping<(int Row, int Col), SeatSlot> group) => group.Key, (IGrouping<(int Row, int Col), SeatSlot> group) => group.First());
		HashSet<int> hashSet2 = new HashSet<int>(currentSeatLayout.AisleCols ?? new List<int>());
		HashSet<int> hashSet3 = new HashSet<int>(currentSeatLayout.AisleRows ?? new List<int>());
		List<SeatMapRow> list = new List<SeatMapRow>(num);
		for (int num3 = num - 1; num3 >= 0; num3--)
		{
			List<SeatMapCell> list2 = new List<SeatMapCell>(num2 * 2);
			for (int num4 = 0; num4 < num2; num4++)
			{
				dictionary.TryGetValue((num3, num4), out var slot);
				DeviceInfo deviceInfo = null;
				if (slot != null && !slot.IsDisabled)
				{
					if (!string.IsNullOrWhiteSpace(slot.IpAddress))
					{
						deviceInfo = hashSet.FirstOrDefault((DeviceInfo d) => string.Equals(d.IpAddress, slot.IpAddress, StringComparison.OrdinalIgnoreCase));
					}
					if (deviceInfo == null && !string.IsNullOrWhiteSpace(slot.MachineName))
					{
						deviceInfo = hashSet.FirstOrDefault((DeviceInfo d) => string.Equals(d.MachineName, slot.MachineName, StringComparison.OrdinalIgnoreCase));
					}
					if (deviceInfo != null)
					{
						hashSet.Remove(deviceInfo);
					}
				}
				list2.Add(new SeatMapCell
				{
					SeatNumber = (slot?.SeatNumber ?? 0),
					Facing = (slot?.Facing ?? 0),
					IsDisabled = (slot?.IsDisabled ?? false),
					Device = deviceInfo,
					MachineName = (slot?.MachineName ?? string.Empty),
					IpAddress = (slot?.IpAddress ?? string.Empty)
				});
				if (num4 < num2 - 1 && hashSet2.Contains(num4))
				{
					list2.Add(new SeatMapCell
					{
						IsAisle = true,
						IsFirstRow = (num3 == 0)
					});
				}
			}
			list.Add(new SeatMapRow
			{
				RowNumber = num3 + 1,
				GapAfter = ((num3 > 0 && hashSet3.Contains(num3 - 1)) ? 22 : 5),
				Cells = list2
			});
		}
		SeatMapRows = new ObservableCollection<SeatMapRow>(list);
		UnassignedSeatDevices = new ObservableCollection<DeviceInfo>((from d in Devices.Where(hashSet.Contains)
			orderby d.IsVirtual, ParseIpForSort(d.IpAddress)
			select d).ThenBy<DeviceInfo, string>((DeviceInfo d) => d.MachineName, StringComparer.OrdinalIgnoreCase));
		OnPropertyChanged("UnassignedSeatDeviceCount");
	}

	private void SortDevices()
	{
		if (_openDeviceContextMenuCount > 0)
		{
			_pendingSortWhileMenuOpen = true;
			return;
		}
		List<DeviceInfo> list = StudentSortMode switch
		{
			"student_id" => Devices.OrderBy<DeviceInfo, string>((DeviceInfo d) => d.StudentId, StringComparer.OrdinalIgnoreCase).ToList(), 
			"ip_address" => Devices.OrderBy((DeviceInfo d) => ParseIpForSort(d.IpAddress)).ToList(), 
			"online_first" => Devices.OrderBy((DeviceInfo d) => (d.Status == ClientStatus.Offline) ? 1 : 0).ThenBy<DeviceInfo, string>((DeviceInfo d) => d.MachineName, StringComparer.OrdinalIgnoreCase).ToList(), 
			"idle_status" => (from d in Devices
				orderby d.IsIdle descending, d.IdleSeconds descending
				select d).ThenBy<DeviceInfo, string>((DeviceInfo d) => d.MachineName, StringComparer.OrdinalIgnoreCase).ToList(), 
			"score" => Devices.OrderBy((DeviceInfo d) => d.ClassroomScore).ThenBy<DeviceInfo, string>((DeviceInfo d) => d.MachineName, StringComparer.OrdinalIgnoreCase).ToList(), 
			"seat_layout" => (from d in Devices
				orderby GetDeviceSeatOrder(d), ParseIpForSort(d.IpAddress)
				select d).ToList(), 
			_ => Devices.OrderBy<DeviceInfo, string>((DeviceInfo d) => d.MachineName, StringComparer.OrdinalIgnoreCase).ToList(), 
		};
		bool flag = false;
		for (int num = 0; num < list.Count; num++)
		{
			DeviceInfo item = list[num];
			int num2 = Devices.IndexOf(item);
			if (num2 != num)
			{
				Devices.Move(num2, num);
				flag = true;
			}
		}
		SortHomeworkSubmissions();
		if (flag)
		{
			RefreshLoginGroupViews();
		}
		else
		{
			UpdateLoginGroupCounts();
		}
	}

	private void SortHomeworkSubmissions()
	{
		if (HomeworkSubmissions.Count == 0)
		{
			return;
		}
		List<HomeworkSubmissionInfo> list = StudentSortMode switch
		{
			"student_id" => HomeworkSubmissions.OrderBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.StudentId, StringComparer.OrdinalIgnoreCase).ToList(), 
			"ip_address" => HomeworkSubmissions.OrderBy((HomeworkSubmissionInfo s) => ParseIpForSort(s.IpAddress)).ToList(), 
			"online_first" => HomeworkSubmissions.OrderBy((HomeworkSubmissionInfo s) => s.HasSubmitted ? 1 : 0).ThenBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(), 
			"seat_layout" => (from s in HomeworkSubmissions
				orderby _currentSeatLayout?.GetSeatNumber(s.IpAddress, s.HostName) ?? int.MaxValue, ParseIpForSort(s.IpAddress)
				select s).ToList(), 
			_ => HomeworkSubmissions.OrderBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.HostName, StringComparer.OrdinalIgnoreCase).ToList(), 
		};
		for (int num = 0; num < list.Count; num++)
		{
			HomeworkSubmissionInfo item = list[num];
			int num2 = HomeworkSubmissions.IndexOf(item);
			if (num2 != num)
			{
				HomeworkSubmissions.Move(num2, num);
			}
		}
	}

	private static uint ParseIpForSort(string ip)
	{
		if (IPAddress.TryParse(ip, out IPAddress address))
		{
			byte[] addressBytes = address.GetAddressBytes();
			return (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
		}
		return 0u;
	}

	[RelayCommand]
	private void ToggleHomeworkPanel()
	{
		IsHomeworkPanelExpanded = !IsHomeworkPanelExpanded;
	}

	[RelayCommand]
	private void ToggleSortPanel()
	{
		ShowSortPanel = !ShowSortPanel;
		if (ShowSortPanel)
		{
			ShowInfoPanel = false;
		}
	}

	[RelayCommand]
	private void ToggleInfoPanel()
	{
		ShowInfoPanel = !ShowInfoPanel;
		if (ShowInfoPanel)
		{
			ShowSortPanel = false;
		}
	}

	private int GetRealOnlineStudentCount()
	{
		return Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
	}

	private bool CheckOrUpdateMinOnlineGate(int onlineCount)
	{
		if (!RequireMinOnlineForReport)
		{
			return true;
		}
		if (onlineCount >= 10)
		{
			if (!_hasReachedMinOnlineThisSession)
			{
				_hasReachedMinOnlineThisSession = true;
				_minOnlineReachedTime = DateTime.Now;
				SimpleLogger.Info($"[课堂门槛] 在线学生已达 {onlineCount} 人（>= {10}），开始允许自动上报与缺席扣分");
			}
			return true;
		}
		return _hasReachedMinOnlineThisSession;
	}

	public void SyncAbsentVirtualDevices()
	{
		if (System.Windows.Application.Current != null && !System.Windows.Application.Current.Dispatcher.CheckAccess())
		{
			System.Windows.Application.Current.Dispatcher.Invoke(SyncAbsentVirtualDevices);
			return;
		}
		if (!ShowAbsentStudents)
		{
			foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d.IsVirtual).ToList())
			{
				Devices.Remove(item);
			}
			foreach (AttendanceStudentInfo attendanceStudent in AttendanceStudents)
			{
				if (attendanceStudent.Device != null && attendanceStudent.Device.IsVirtual)
				{
					attendanceStudent.Device = null;
				}
			}
			RefreshOverviewStats();
			RefreshHasSelectedStudents();
			return;
		}
		List<AttendanceStudentInfo> list = AttendanceStudents.Where((AttendanceStudentInfo a) => !a.IsPresent && !a.IsExcused && !a.IsHidden && a.Status == AttendanceStatus.Normal && (a.Device == null || a.Device.IsVirtual)).ToList();
		List<DeviceInfo> list2 = Devices.Where((DeviceInfo d) => d.IsVirtual).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (AttendanceStudentInfo item2 in list)
		{
			string vid = ClassMatchHelper.VirtualClientId(item2.ClassName, item2.StudentNumber, item2.StudentName);
			hashSet.Add(vid);
			DeviceInfo deviceInfo = list2.FirstOrDefault((DeviceInfo d) => string.Equals(d.ClientId, vid, StringComparison.OrdinalIgnoreCase));
			StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(item2.StudentNumber, item2.StudentName);
			if (deviceInfo == null)
			{
				deviceInfo = new DeviceInfo
				{
					IsVirtual = true,
					ClientId = vid,
					StudentId = item2.StudentNumber,
					StudentName = item2.StudentName,
					MachineName = "[缺席] " + item2.StudentName,
					RegistryStudentNumber = item2.StudentNumber,
					ClassName = item2.ClassName,
					Status = ClientStatus.Offline,
					ClassroomScore = orCreate.ClassroomScore
				};
				Devices.Add(deviceInfo);
			}
			else
			{
				deviceInfo.ClassroomScore = orCreate.ClassroomScore;
				deviceInfo.StudentName = item2.StudentName;
				deviceInfo.StudentId = item2.StudentNumber;
			}
			item2.Device = deviceInfo;
		}
		foreach (DeviceInfo v in list2)
		{
			if (!hashSet.Contains(v.ClientId))
			{
				Devices.Remove(v);
				AttendanceStudentInfo attendanceStudentInfo = AttendanceStudents.FirstOrDefault((AttendanceStudentInfo s) => s.Device == v);
				if (attendanceStudentInfo != null)
				{
					attendanceStudentInfo.Device = null;
				}
			}
		}
		RefreshOverviewStats();
		RefreshHasSelectedStudents();
	}

	public void UpdateAvailableWidth(double width)
	{
		if (width > 50.0)
		{
			_availableWidth = width;
			RecalculateThumbnailScale();
		}
	}

	private void RecalculateThumbnailScale()
	{
		int num = 9 - ThumbnailZoomLevel;
		if (num < 4)
		{
			num = 4;
		}
		if (num > 8)
		{
			num = 8;
		}
		double num2 = (_availableWidth - 2.0) / (double)num - 8.0;
		if (num2 < 50.0)
		{
			num2 = 50.0;
		}
		double num3 = num2 / 205.0;
		if (num3 < 0.3)
		{
			num3 = 0.3;
		}
		if (num3 > 3.0)
		{
			num3 = 3.0;
		}
		ThumbnailScale = num3;
	}

	[RelayCommand]
	public void SwitchHandRaiseTab(string mode)
	{
		HandRaiseTabMode = mode;
	}

	[RelayCommand]
	public void ClearHandRaiseHistory()
	{
		HandRaiseHistory.Clear();
	}

	[RelayCommand]
	public async Task HandleHandRaiseRecordAsync(HandRaiseRecord? record)
	{
		if (record != null)
		{
			record.IsHandled = true;
			record.HandledTime = DateTime.Now;
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == record.ClientId);
			if (deviceInfo != null && deviceInfo.IsHandRaised)
			{
				await ClearHandRaiseAsync(deviceInfo);
			}
		}
	}

	public void NotifyHandRaisedChanged()
	{
		OnPropertyChanged("HandRaisedStudentsList");
		OnPropertyChanged("HandRaisedStudentsCount");
	}

	[RelayCommand]
	private void SwitchRightPanel(string panel)
	{
		ActiveRightPanel = panel;
	}

	public void RefreshOverviewStats()
	{
		OnPropertyChanged("TotalDeviceCount");
		OnPropertyChanged("OfflineDeviceCount");
		OnPropertyChanged("LockedDeviceCount");
		OnPropertyChanged("OnlineDeviceCount");
		OnPropertyChanged("ActiveDeviceCount");
		OnPropertyChanged("SelectedStudentNames");
	}

	[RelayCommand]
	private void SwitchHomeworkToCard()
	{
		IsHomeworkListView = false;
	}

	[RelayCommand]
	private void SwitchHomeworkToList()
	{
		IsHomeworkListView = true;
	}

	[RelayCommand]
	private void ToggleHomeworkSortPanel()
	{
		ShowHomeworkSortPanel = !ShowHomeworkSortPanel;
	}

	private void SortHomeworkByMode()
	{
		if (HomeworkSubmissions.Count == 0)
		{
			return;
		}
		List<HomeworkSubmissionInfo> list = HomeworkSortMode switch
		{
			"student_id" => HomeworkSubmissions.OrderBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.StudentId, StringComparer.OrdinalIgnoreCase).ToList(), 
			"ip_address" => HomeworkSubmissions.OrderBy((HomeworkSubmissionInfo s) => ParseIpForSort(s.IpAddress)).ToList(), 
			"host_name" => HomeworkSubmissions.OrderBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.HostName, StringComparer.OrdinalIgnoreCase).ToList(), 
			"submit_first" => (from s in HomeworkSubmissions
				orderby (!s.HasSubmitted) ? 1 : 0, s.LastSubmitTime ?? DateTime.MaxValue
				select s).ToList(), 
			"unsubmit_first" => HomeworkSubmissions.OrderBy((HomeworkSubmissionInfo s) => s.HasSubmitted ? 1 : 0).ThenBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(), 
			_ => HomeworkSubmissions.OrderBy<HomeworkSubmissionInfo, string>((HomeworkSubmissionInfo s) => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(), 
		};
		for (int num = 0; num < list.Count; num++)
		{
			HomeworkSubmissionInfo item = list[num];
			int num2 = HomeworkSubmissions.IndexOf(item);
			if (num2 != num)
			{
				HomeworkSubmissions.Move(num2, num);
			}
		}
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

	private void UpdateUnreadProperties()
	{
		int num = UnreadBroadcastCount + UnreadPrivateChatCount;
		if (UnreadChatCount != num)
		{
			UnreadChatCount = num;
		}
		OnPropertyChanged("UnreadPrivateChatCount");
		OnPropertyChanged("UnreadPrivateAssistTotal");
		OnPropertyChanged("UnreadAssistTotal");
	}

	private bool ChatItemFilter(object obj)
	{
		if (!(obj is ChatItem chatItem))
		{
			return false;
		}
		if (IsPrivateChatMode && ChatTargetDevice != null)
		{
			if (chatItem.IsPrivate)
			{
				if (!(chatItem.SenderClientId == ChatTargetDevice.ClientId))
				{
					return chatItem.TargetClientId == ChatTargetDevice.ClientId;
				}
				return true;
			}
			return false;
		}
		if (!chatItem.IsPrivate)
		{
			return !chatItem.IsLeaveRequest;
		}
		return false;
	}

	[RelayCommand]
	private void ToggleExtPanel()
	{
		IsExtPanelOpen = !IsExtPanelOpen;
		if (IsExtPanelOpen)
		{
			bool flag = LeaveItems.Any((ChatItem l) => l.LeaveStatus != "Approved" && l.LeaveStatus != "Rejected");
			ExtPanelTab = (flag ? "leave" : "session");
			if (flag)
			{
				UnreadLeaveCount = 0;
			}
		}
	}

	[RelayCommand]
	private void ClickAlertNotification(NotificationItem? item)
	{
		if (item == null)
		{
			return;
		}
		item.IsRead = true;
		if (item.Category == "leave")
		{
			IsExtPanelOpen = true;
			ExtPanelTab = "leave";
			UnreadLeaveCount = 0;
			this.RequestActivateWindow?.Invoke();
		}
		else if (!string.IsNullOrEmpty(item.SenderClientId))
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == item.SenderClientId);
			if (deviceInfo != null)
			{
				this.RequestActivateWindow?.Invoke();
				this.RequestScrollToDevice?.Invoke(deviceInfo);
				FlashDeviceHighlight(deviceInfo);
			}
		}
	}

	private static void FlashDeviceHighlight(DeviceInfo device)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(() => device.IsRandomCallHighlighted = true);
		Task.Run(async delegate
		{
			await Task.Delay(3000);
			System.Windows.Application.Current?.Dispatcher.Invoke(() => device.IsRandomCallHighlighted = false);
		});
	}

	[RelayCommand]
	private void ToggleMessageExpand()
	{
		IsMessagePanelExpanded = !IsMessagePanelExpanded;
	}

	[RelayCommand]
	private void SwitchExtTab(string tab)
	{
		ExtPanelTab = tab;
		if (tab == "leave")
		{
			UnreadLeaveCount = 0;
		}
	}

	[RelayCommand]
	private void OpenSession(ChatSession? session)
	{
		if (session != null)
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == session.ClientId);
			if (deviceInfo != null)
			{
				IsPrivateChatMode = true;
				ChatTargetDevice = deviceInfo;
			}
			if (ActiveRightPanel != "chat")
			{
				ActiveRightPanel = "chat";
			}
			session.UnreadCount = 0;
			UpdateUnreadProperties();
			IsExtPanelOpen = false;
			this.RequestActivateWindow?.Invoke();
		}
	}

	private void UpdateChatSession(string clientId, string studentName, string machineName, string lastMessage, bool isActivelyViewing = false)
	{
		if (!_sessionMap.TryGetValue(clientId, out ChatSession value))
		{
			value = new ChatSession
			{
				ClientId = clientId,
				StudentName = studentName,
				MachineName = machineName
			};
			_sessionMap[clientId] = value;
			ChatSessions.Insert(0, value);
		}
		else
		{
			ChatSessions.Remove(value);
			ChatSessions.Insert(0, value);
		}
		value.StudentName = studentName;
		value.MachineName = machineName;
		value.LastMessage = lastMessage.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		value.LastTime = DateTime.Now;
		if (!isActivelyViewing && (!IsExtPanelOpen || !IsExtSession))
		{
			value.UnreadCount++;
		}
	}

	private void RefreshSelectedGroupMembers()
	{
		SelectedGroupMemberNames.Clear();
		if (SelectedGroup == null)
		{
			return;
		}
		foreach (string clientId in SelectedGroup.MemberClientIds)
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			SelectedGroupMemberNames.Add((deviceInfo != null) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : clientId);
		}
	}

	[RelayCommand]
	public void AddForbiddenWord(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return;
		}
		IEnumerable<string> enumerable = from p in word.Split(new char[7] { '|', ';', ',', '，', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
			select p.Trim() into p
			where !string.IsNullOrEmpty(p)
			select p;
		bool flag = false;
		foreach (string item in enumerable)
		{
			if (ForbiddenWordsTags.Contains(item))
			{
				SimpleLogger.Info("[添加违禁词] 词汇已存在于活动 Tags 列表中，忽略后台提交建议: " + item);
				continue;
			}
			if (ForbiddenWordsTrashTags.Contains(item))
			{
				ForbiddenWordsTrashTags.Remove(item);
				OnPropertyChanged("HasForbiddenTrash");
			}
			ForbiddenWordsTags.Add(item);
			flag = true;
			SimpleLogger.Info("[添加违禁词] 成功加入 Tags 列表: " + item);
			SubmitForbiddenWordAsync(item);
		}
		if (flag && IsClassInSession)
		{
			UpdateForbiddenWordsAsync();
			SimpleLogger.Info("[添加违禁词] 当前处于上课状态，已自动下发最新违禁词给全体学生端");
		}
	}

	[RelayCommand]
	private void RemoveForbiddenWord(string word)
	{
		if (ForbiddenWordsTags.Contains(word))
		{
			ForbiddenWordsTags.Remove(word);
			if (!ForbiddenWordsTrashTags.Contains(word))
			{
				ForbiddenWordsTrashTags.Add(word);
				OnPropertyChanged("HasForbiddenTrash");
			}
		}
	}

	[RelayCommand]
	private void RestoreForbiddenWord(string word)
	{
		if (ForbiddenWordsTrashTags.Contains(word))
		{
			ForbiddenWordsTrashTags.Remove(word);
			OnPropertyChanged("HasForbiddenTrash");
			if (!ForbiddenWordsTags.Contains(word))
			{
				ForbiddenWordsTags.Add(word);
			}
		}
	}

	[RelayCommand]
	public void AddTerminateWord(string word)
	{
		if (string.IsNullOrWhiteSpace(word))
		{
			return;
		}
		IEnumerable<string> enumerable = from p in word.Split(new char[7] { '|', ';', ',', '，', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
			select p.Trim() into p
			where !string.IsNullOrEmpty(p)
			select p;
		bool flag = false;
		foreach (string item in enumerable)
		{
			if (!TerminateForbiddenWordsTags.Contains(item))
			{
				if (TerminateForbiddenWordsTrashTags.Contains(item))
				{
					TerminateForbiddenWordsTrashTags.Remove(item);
					OnPropertyChanged("HasTerminateTrash");
				}
				TerminateForbiddenWordsTags.Add(item);
				flag = true;
				SimpleLogger.Info("[添加终止词] 成功加入 Tags 列表: " + item);
				SubmitForbiddenWordAsync(item);
			}
		}
		if (flag && IsClassInSession)
		{
			UpdateTerminateForbiddenWordsAsync();
			SimpleLogger.Info("[添加终止词] 当前处于上课状态，已自动下发最新终止违禁词给全体学生端");
		}
	}

	[RelayCommand]
	private void RemoveTerminateWord(string word)
	{
		if (TerminateForbiddenWordsTags.Contains(word))
		{
			TerminateForbiddenWordsTags.Remove(word);
			if (!TerminateForbiddenWordsTrashTags.Contains(word))
			{
				TerminateForbiddenWordsTrashTags.Add(word);
				OnPropertyChanged("HasTerminateTrash");
			}
		}
	}

	[RelayCommand]
	private void RestoreTerminateWord(string word)
	{
		if (TerminateForbiddenWordsTrashTags.Contains(word))
		{
			TerminateForbiddenWordsTrashTags.Remove(word);
			OnPropertyChanged("HasTerminateTrash");
			if (!TerminateForbiddenWordsTags.Contains(word))
			{
				TerminateForbiddenWordsTags.Add(word);
			}
		}
	}

	[RelayCommand]
	private void ToggleClassStatusSearch()
	{
		IsClassStatusSearchExpanded = !IsClassStatusSearchExpanded;
	}

	[RelayCommand]
	private async Task SearchClassStatusClasses()
	{
		if (ClassStatusSearch.Length < 1)
		{
			return;
		}
		IsClassStatusSearching = true;
		ClassStatusMatchingClasses.Clear();
		try
		{
			string requestUri = StudentApiBase + "/classes?prefix=" + Uri.EscapeDataString(ClassStatusSearch);
			HttpResponseMessage httpResponseMessage = await _httpClient.GetAsync(requestUri);
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
			if (!jsonDocument.RootElement.TryGetProperty("classes", out var value))
			{
				return;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text = item.GetString();
				if (!string.IsNullOrEmpty(text))
				{
					ClassStatusMatchingClasses.Add(text);
				}
			}
		}
		catch
		{
		}
		finally
		{
			IsClassStatusSearching = false;
		}
	}

	[RelayCommand]
	private void OpenClassStatusPage()
	{
		List<string> list = new List<string>();
		if (LoadedClasses.Count > 0)
		{
			list.AddRange(LoadedClasses);
		}
		else if (!string.IsNullOrEmpty(SelectedClassStatusClass))
		{
			list.Add(SelectedClassStatusClass);
		}
		else if (!string.IsNullOrEmpty(SelectedAttendanceClass) && !string.Equals(SelectedAttendanceClass, CourseName, StringComparison.OrdinalIgnoreCase))
		{
			list.Add(SelectedAttendanceClass);
		}
		if (list.Count == 0)
		{
			try
			{
				Process.Start(new ProcessStartInfo(ClassStatusPublicBase)
				{
					UseShellExecute = true
				});
				return;
			}
			catch
			{
				return;
			}
		}
		foreach (string item in list.Distinct())
		{
			string fileName = ClassStatusPublicBase + "?class_name=" + Uri.EscapeDataString(item);
			try
			{
				Process.Start(new ProcessStartInfo(fileName)
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
	}

	[RelayCommand(CanExecute = "CanManualUploadSnapshot")]
	private async Task ManualUploadSnapshotAsync()
	{
		string text = null;
		if (LoadedClasses.Count > 0)
		{
			text = LoadedClasses[0];
		}
		else if (!string.IsNullOrWhiteSpace(SelectedAttendanceClass) && !string.Equals(SelectedAttendanceClass, CourseName, StringComparison.OrdinalIgnoreCase))
		{
			text = SelectedAttendanceClass;
		}
		else if (!string.IsNullOrWhiteSpace(SelectedClassStatusClass))
		{
			text = SelectedClassStatusClass;
		}
		else if (Devices.Any((DeviceInfo d) => !string.IsNullOrWhiteSpace(d.ClassName)))
		{
			text = Devices.First((DeviceInfo d) => !string.IsNullOrWhiteSpace(d.ClassName)).ClassName;
		}
		else if (AttendanceStudents.Any((AttendanceStudentInfo s) => !string.IsNullOrWhiteSpace(s.ClassName)))
		{
			text = AttendanceStudents.First((AttendanceStudentInfo s) => !string.IsNullOrWhiteSpace(s.ClassName)).ClassName;
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			StyledMessageBox.Show("请先选择班级（在右侧考勤中确认花名册后），再上传课堂快照。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (string.IsNullOrWhiteSpace(SelectedAttendanceClass))
		{
			SelectedAttendanceClass = text;
		}
		int realOnlineStudentCount = GetRealOnlineStudentCount();
		if (!RequireMinOnlineForReport || realOnlineStudentCount >= 10 || StyledMessageBox.Show($"当前仅 {realOnlineStudentCount} 名学生在线（未达到 {10} 人），立即上传可能会将未上线学生记为缺勤。\n\n确定仍要立即上传快照吗？", "确认上传", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			_snapshotTimer?.Change(TimeSpan.FromMilliseconds(600000.0), TimeSpan.FromMilliseconds(600000.0));
			_nextSnapshotTime = DateTime.Now + TimeSpan.FromMilliseconds(600000.0);
			await UploadClassSnapshotAsync(isManual: true);
		}
	}

	private bool CanManualUploadSnapshot()
	{
		return !IsSnapshotUploading;
	}

	private void StartCountdownTimer()
	{
		_countdownTimer?.Stop();
		_countdownTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_countdownTimer.Tick += delegate
		{
			UpdateSnapshotCountdown();
		};
		_countdownTimer.Start();
	}

	private void StopCountdownTimer()
	{
		_countdownTimer?.Stop();
		_countdownTimer = null;
		SnapshotCountdownText = "—";
	}

	private void UpdateSnapshotCountdown()
	{
		if (_nextSnapshotTime == DateTime.MinValue)
		{
			SnapshotCountdownText = "—";
			return;
		}
		TimeSpan timeSpan = _nextSnapshotTime - DateTime.Now;
		if (timeSpan <= TimeSpan.Zero)
		{
			SnapshotCountdownText = "上传中…";
			return;
		}
		SnapshotCountdownText = ((timeSpan.TotalSeconds < 60.0) ? $"{(int)timeSpan.TotalSeconds} 秒后" : $"{(int)timeSpan.TotalMinutes} 分 {timeSpan.Seconds:D2} 秒后");
	}

	[RelayCommand]
	private void ToggleAttendanceSearch()
	{
		IsAttendanceSearchExpanded = !IsAttendanceSearchExpanded;
	}

	[RelayCommand]
	private void ToggleOnlineStudents()
	{
		IsOnlineStudentsExpanded = !IsOnlineStudentsExpanded;
	}

	[RelayCommand]
	private void ToggleOfflineStudents()
	{
		IsOfflineStudentsExpanded = !IsOfflineStudentsExpanded;
	}

	[RelayCommand]
	private void ToggleExcusedStudents()
	{
		IsExcusedStudentsExpanded = !IsExcusedStudentsExpanded;
	}

	[RelayCommand]
	private void OpenRollCall()
	{
		ObservableCollection<AttendanceStudentInfo> attendanceStudents = AttendanceStudents;
		if (attendanceStudents.Count != 0)
		{
			IEnumerable<string> classNames;
			if (LoadedClasses.Count <= 0)
			{
				IEnumerable<string> enumerable = new string[1] { SelectedAttendanceClass ?? "班级" };
				classNames = enumerable;
			}
			else
			{
				IEnumerable<string> enumerable = LoadedClasses;
				classNames = enumerable;
			}
			RollCallWindow rollCallWindow = new RollCallWindow(classNames, attendanceStudents, this);
			rollCallWindow.Owner = System.Windows.Application.Current.MainWindow;
			rollCallWindow.Show();
		}
	}

	public async Task BroadcastMessageAsync(BaseMessage message)
	{
		if (_tcpServer != null)
		{
			await _tcpServer.BroadcastAsync(message);
		}
	}

	public async Task BroadcastScreenDrawImageAsync(string base64Image)
	{
		ChatMessageModel message = new ChatMessageModel
		{
			SenderName = TeacherName,
			Content = "[屏幕标注图片]",
			ImageData = base64Image,
			IsTeacher = true,
			ClientId = "teacher-server"
		};
		if (_tcpServer != null)
		{
			await _tcpServer.BroadcastAsync(message);
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			ChatItem item = new ChatItem
			{
				SenderName = TeacherName,
				SenderClientId = "teacher-server",
				Content = "[屏幕标注图片]",
				ImageData = base64Image,
				Time = DateTime.Now,
				IsTeacher = true,
				IsPrivate = false
			};
			ChatItems.Add(item);
			this.RequestScrollToBottom?.Invoke();
		});
	}

	public async Task SendToClientAsync(string clientId, BaseMessage message)
	{
		if (_tcpServer != null)
		{
			await _tcpServer.SendToClientAsync(clientId, message);
		}
	}

	private void TryAutoFillAttendanceClassSearch()
	{
		string dominantClassNameRaw = DominantClassNameRaw;
		if (!string.IsNullOrEmpty(dominantClassNameRaw) && string.IsNullOrWhiteSpace(AttendanceClassSearch))
		{
			AttendanceClassSearch = dominantClassNameRaw;
			SimpleLogger.Info("[考勤] 已根据主要班级自动填充班级搜索框: " + dominantClassNameRaw);
		}
	}

	public MainViewModel()
	{
		_config = TeacherConfig.Load();
		InitLoginGroupViews();
		Devices.CollectionChanged += delegate
		{
			if (ViewMode == "seat_map")
			{
				RefreshSeatMap();
			}
		};
		_auditService = new AuditService();
		AuditLogs = _auditService.Logs;
		_auditService.UnreadInspectionCountChanged += delegate(int count)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(() => HasUnreadInspection = count > 0);
		};
		_studentPhotoService.SessionExpired += delegate
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsZhxgLoggedIn = false;
				StatusText = "学工系统会话已失效，请重新登录后再加载一卡通照片。";
			});
			SimpleLogger.Warn("[登录学工] 检测到学工系统会话已失效（服务端返回登录超时），已复位登录状态。");
		};
		(int W, int H) tuple = ComputePresetPixels(_broadcastFocusPercent = ((_config.MouseFocusPercent > 0) ? _config.MouseFocusPercent : 70));
		int item = tuple.W;
		int item2 = tuple.H;
		_broadcastFocusWidth = item;
		_broadcastFocusHeight = item2;
		TeacherId = _config.TeacherId;
		TeacherName = _config.TeacherName;
		CourseName = _config.CourseName;
		BindTcpToSelectedAddress = _config.BindTcpToAdvertiseAddress;
		_enableLoginGrouping = _config.EnableLoginGrouping;
		_disableStudentWifi = _config.DisableStudentWifi;
		_keepStudentEthernetEnabled = _config.KeepStudentEthernetEnabled;
		_showAbsentStudents = _config.ShowAbsentStudents;
		_requireMinOnlineForReport = _config.RequireMinOnlineForReport;
		_monitorStudentIdle = _config.MonitorStudentIdle;
		_notifyStudentScore = _config.NotifyStudentScore;
		_remoteControlRefreshSetting = Math.Clamp(_config.RemoteControlRefreshMs, 40, 500);
		_remoteControlQualitySetting = Math.Clamp(_config.RemoteControlQuality, 30, 90);
		_idleExcludeApps = _config.IdleExcludeApps;
		_idleOnlyApps = _config.IdleOnlyApps;
		_enableIdleActiveTimeWindow = _config.EnableIdleActiveTimeWindow;
		_idleActiveTimeRanges = _config.IdleActiveTimeRanges ?? "08:10-12:00, 13:00-16:30";
		_enableIdleBreakTimeSkip = _config.EnableIdleBreakTimeSkip;
		_idleBreakTimeRanges = _config.IdleBreakTimeRanges ?? "10:10-10:40, 15:00-15:10";
		_broadcastFocusEdgeThreshold = _config.MouseFocusEdgeThreshold;
		_showMouseFocusOverlay = _config.ShowMouseFocusOverlay;
		_enableBroadcastAttentionCheck = _config.EnableBroadcastAttentionCheck;
		_broadcastAttentionCheckMinMinutes = ((_config.BroadcastAttentionCheckMinMinutes > 0) ? _config.BroadcastAttentionCheckMinMinutes : 8);
		_broadcastAttentionCheckMaxMinutes = ((_config.BroadcastAttentionCheckMaxMinutes >= _broadcastAttentionCheckMinMinutes) ? _config.BroadcastAttentionCheckMaxMinutes : 14);
		_broadcastAttentionCheckTimeoutSeconds = ((_config.BroadcastAttentionCheckTimeoutSeconds > 0) ? _config.BroadcastAttentionCheckTimeoutSeconds : 15);
		_broadcastAttentionCheckRewardPoints = ((_config.BroadcastAttentionCheckRewardPoints > 0) ? _config.BroadcastAttentionCheckRewardPoints : 2);
		_broadcastAttentionCheckPenaltyPoints = ((_config.BroadcastAttentionCheckPenaltyPoints >= 0) ? _config.BroadcastAttentionCheckPenaltyPoints : 3);
		_enableExamAttentionCheck = _config.EnableExamAttentionCheck;
		_examAttentionCheckIdleMinutes = ((_config.ExamAttentionCheckIdleMinutes > 0) ? _config.ExamAttentionCheckIdleMinutes : 5);
		_examAttentionCheckHighTrustMinutes = ((_config.ExamAttentionCheckHighTrustMinutes > 0) ? _config.ExamAttentionCheckHighTrustMinutes : 15);
		if (_config.ExamAttentionCheckRewardPoints <= 0 && _config.ExamAttentionCheckPenaltyPoints == 2)
		{
			_config.ExamAttentionCheckPenaltyPoints = 3;
			_config.ExamAttentionCheckRewardPoints = 2;
			_config.Save();
		}
		_examAttentionCheckPenaltyPoints = ((_config.ExamAttentionCheckPenaltyPoints > 0) ? _config.ExamAttentionCheckPenaltyPoints : 3);
		_examAttentionCheckRewardPoints = ((_config.ExamAttentionCheckRewardPoints > 0) ? _config.ExamAttentionCheckRewardPoints : 2);
		_selectedThemeIndex = ThemeService.Instance.CurrentThemeIndex;
		_enableClickFrequencyDetection = _config.EnableClickFrequencyDetection;
		_clickFrequency20SecThreshold = _config.ClickFrequency20SecThreshold;
		_peakClicksPerSecondThreshold = _config.PeakClicksPerSecondThreshold;
		_clickFrequency5SecThreshold = _config.ClickFrequency5SecThreshold;
		_clickFrequencyWarningBufferSeconds = ((_config.ClickFrequencyWarningBufferSeconds >= 0) ? _config.ClickFrequencyWarningBufferSeconds : 10);
		_idleDetectMode = ((!string.IsNullOrEmpty(_config.IdleDetectMode)) ? _config.IdleDetectMode : "lenient");
		if (_idleDetectMode == "lenient")
		{
			IdleSchemeProfile idleSchemeProfile = IdleSchemeProfile.CreateLenient();
			_idlePenaltyDelayMinutes = idleSchemeProfile.IdlePenaltyDelayMinutes;
			_idlePenaltyPoints = idleSchemeProfile.IdlePenaltyPoints;
			_idlePenaltyIntervalMinutes = idleSchemeProfile.IdlePenaltyIntervalMinutes;
			_schemeBFewKeysCombineMouse = idleSchemeProfile.SchemeBFewKeysCombineMouse;
			_schemeBFewKeysMouseThreshold = idleSchemeProfile.SchemeBFewKeysMouseThreshold;
			if (_config.IdlePenaltyDelayMinutes != idleSchemeProfile.IdlePenaltyDelayMinutes)
			{
				_config.IdlePenaltyDelayMinutes = idleSchemeProfile.IdlePenaltyDelayMinutes;
				_config.Save();
			}
		}
		else if (_idleDetectMode == "strict")
		{
			IdleSchemeProfile idleSchemeProfile2 = IdleSchemeProfile.CreateStrict();
			_idlePenaltyDelayMinutes = idleSchemeProfile2.IdlePenaltyDelayMinutes;
			_idlePenaltyPoints = idleSchemeProfile2.IdlePenaltyPoints;
			_idlePenaltyIntervalMinutes = idleSchemeProfile2.IdlePenaltyIntervalMinutes;
			_schemeBFewKeysCombineMouse = idleSchemeProfile2.SchemeBFewKeysCombineMouse;
			_schemeBFewKeysMouseThreshold = idleSchemeProfile2.SchemeBFewKeysMouseThreshold;
			if (_config.IdlePenaltyDelayMinutes != idleSchemeProfile2.IdlePenaltyDelayMinutes)
			{
				_config.IdlePenaltyDelayMinutes = idleSchemeProfile2.IdlePenaltyDelayMinutes;
				_config.Save();
			}
		}
		else
		{
			_idlePenaltyDelayMinutes = ((_config.IdlePenaltyDelayMinutes > 0) ? _config.IdlePenaltyDelayMinutes : 8);
			_idlePenaltyPoints = ((_config.IdlePenaltyPoints > 0) ? _config.IdlePenaltyPoints : 5);
			_idlePenaltyIntervalMinutes = ((_config.IdlePenaltyIntervalMinutes > 0) ? _config.IdlePenaltyIntervalMinutes : 5);
			_schemeBFewKeysCombineMouse = _config.SchemeBFewKeysCombineMouse;
			_schemeBFewKeysMouseThreshold = ((_config.SchemeBFewKeysMouseThreshold > 0) ? _config.SchemeBFewKeysMouseThreshold : 5);
		}
		_isWriteDebugLog = false;
		SimpleLogger.IsDebugEnabled = false;
		_isLoggingEnabled = _config.IsLoggingEnabled;
		SimpleLogger.Enabled = _config.IsLoggingEnabled;
		_randomCallScope = _config.RandomCallScope;
		_classroomMode = _config.ClassroomMode;
		if (_classroomMode == "lenient")
		{
			_disconnectShutdownEnabled = false;
			_lenientMode = true;
			BackupForbiddenWords = ForbiddenWords;
			BackupTerminateForbiddenWords = TerminateForbiddenWords;
			ForbiddenWords = string.Empty;
			TerminateForbiddenWords = string.Empty;
			IsForbiddenWordsEnabled = false;
		}
		else
		{
			_disconnectShutdownEnabled = true;
		}
		RefreshNetworkInterfaces();
		RefreshAvailableMonitors();
		SimpleLogger.Info($"检测到 {Screen.AllScreens.Length} 个显示器");
		SimpleLogger.Info("初始化服务对象...");
		_discoveryService = new UdpDiscoveryService(_config);
		_tcpServer = new TcpTeacherServer(_config);
		_tcpServer.MaxStudents = _config.LicenseMaxStudents;
		_tcpServer.IsDebugMode = IsDebugMode;
		_broadcastService = new ScreenBroadcastService(_tcpServer);
		_tcpFallbackJpegQuality = ((_config.TcpFallbackJpegQuality > 0) ? Math.Clamp(_config.TcpFallbackJpegQuality, 30, 85) : 65);
		_broadcastService.TcpFallbackJpegQuality = _tcpFallbackJpegQuality;
		_recordingService = new ScreenRecordingService();
		_recordingService.OnRecordingStateChanged += delegate(bool state)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				IsRecordingScreen = state;
				if (!state)
				{
					RecordingDurationText = "00:00";
				}
			});
		};
		_recordingService.OnDurationTick += delegate(string recordingDurationText)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				RecordingDurationText = recordingDurationText;
			});
		};
		_recordingService.OnRecordingFinished += delegate(bool success, string mp4Path, string? err)
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				RefreshRecordingHistory();
				if (!_isDisposed && System.Windows.Application.Current != null)
				{
					if (success)
					{
						long num2 = 0L;
						try
						{
							if (!string.IsNullOrEmpty(mp4Path) && File.Exists(mp4Path))
							{
								num2 = new FileInfo(mp4Path).Length;
							}
						}
						catch
						{
						}
						double value3 = (double)num2 / 1048576.0;
						bool isLowDiskSpaceStopped = _recordingService.IsLowDiskSpaceStopped;
						bool isTimeLimitReached = _recordingService.IsTimeLimitReached;
						string title;
						string value4;
						if (isLowDiskSpaceStopped)
						{
							title = "录像已保存（磁盘空间不足）";
							value4 = "系统检测到磁盘可用空间已不足 500 MB，为防止系统故障与数据丢失，已自动停止录屏并为您保存当前高清录像：\n\n";
						}
						else if (isTimeLimitReached)
						{
							title = "录像已保存（已达时长上限）";
							value4 = "本次课堂录制已达到单次最长限制（1小时），已自动为您保存高清 MP4 录像：\n\n";
						}
						else
						{
							title = "录制完成";
							value4 = "课堂录像已保存为高清 MP4 视频：\n\n";
						}
						if (StyledMessageBox.Show($"{value4}文件路径：{mp4Path}\n文件大小：{value3:F1} MB\n\n是否立即在文件夹中查看？", title, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
						{
							try
							{
								Process.Start("explorer.exe", "/select,\"" + mp4Path + "\"");
							}
							catch
							{
							}
						}
					}
					else
					{
						string? text2 = err;
						StyledMessageBox.Show((text2 != null && text2.Contains("磁盘")) ? err : ("录屏视频保存失败：" + err + "\n\n请确保安装包附带的 FFmpeg 工具完整。"), "录屏提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					}
				}
			});
		};
		ServerIp = NetworkHelper.GetLocalIPAddress(_config.AdvertiseAddress);
		HomeworkSavePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "收集的作业");
		RefreshLicenseStatus();
		System.Windows.Application current = System.Windows.Application.Current;
		if (current != null && current.Properties.Contains("StartupScoreFile") && System.Windows.Application.Current.Properties["StartupScoreFile"] is string text && !string.IsNullOrEmpty(text) && File.Exists(text))
		{
			int value = _scoreRegistry.ImportFromFile(text);
			SimpleLogger.Info($"[启动] 载入向导积分: {text}，共 {value} 条");
		}
		else if (File.Exists(ScoreRegistry.DefaultFilePath))
		{
			int value2 = _scoreRegistry.ImportFromFile(ScoreRegistry.DefaultFilePath);
			SimpleLogger.Info($"[启动] 自动载入今日积分: {ScoreRegistry.DefaultFilePath}，共 {value2} 条");
		}
		InitializeServices();
		LoadTodayBroadcastHistory();
		LoadTodayLeaveHistory();
		LoadCachedDevices();
		InitQuizDataPersistence();
		foreach (DeviceInfo device in Devices)
		{
			string studentNumber = GetStudentNumber(device);
			if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
			{
				device.ClassroomScore = record.ClassroomScore;
			}
		}
		try
		{
			string environmentVariable = Environment.GetEnvironmentVariable("SC_PREVIEW_STUDENTS");
			if (!string.IsNullOrWhiteSpace(environmentVariable) && (environmentVariable == "1" || environmentVariable.ToLower() == "true"))
			{
				SeedPreviewDevices();
			}
		}
		catch
		{
		}
		OnForbiddenWordsChanged(ForbiddenWords);
		OnTerminateForbiddenWordsChanged(TerminateForbiddenWords);
		bool flag = default(bool);
		int num;
		if (System.Windows.Application.Current.Properties.Contains("AutoResumeClass"))
		{
			object obj2 = System.Windows.Application.Current.Properties["AutoResumeClass"];
			if (obj2 is bool)
			{
				flag = (bool)obj2;
				num = 1;
			}
			else
			{
				num = 0;
			}
		}
		else
		{
			num = 0;
		}
		if (((uint)num & (flag ? 1u : 0u)) == 0)
		{
			return;
		}
		Task.Run(async delegate
		{
			await Task.Delay(1500);
			System.Windows.Application.Current.Dispatcher.Invoke(delegate
			{
				StartClassAsync();
			});
		});
	}

	[RelayCommand]
	private void RefreshAvailableMonitors()
	{
		AvailableMonitors.Clear();
		Screen[] allScreens = Screen.AllScreens;
		for (int i = 0; i < allScreens.Length; i++)
		{
			Screen screen = allScreens[i];
			string item = ((i == 0) ? $"主显示器 ({screen.Bounds.Width}x{screen.Bounds.Height})" : $"显示器 {i + 1} ({screen.Bounds.Width}x{screen.Bounds.Height})");
			AvailableMonitors.Add(item);
		}
		if (BroadcastMonitorIndex >= AvailableMonitors.Count)
		{
			BroadcastMonitorIndex = 0;
		}
	}

	private void RefreshNetworkInterfaces()
	{
		NetworkInterfaces.Clear();
		List<NetworkInterfaceInfo> localIPv4Addresses = NetworkHelper.GetLocalIPv4Addresses();
		foreach (NetworkInterfaceInfo item in localIPv4Addresses)
		{
			NetworkInterfaces.Add(item);
		}
		if (!string.IsNullOrWhiteSpace(_config.AdvertiseAddress))
		{
			SelectedNetworkInterface = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => n.Address.ToString() == _config.AdvertiseAddress || n.InterfaceName == _config.AdvertiseAddress);
		}
		else if (!string.IsNullOrWhiteSpace(_config.AdvertiseInterfaceId))
		{
			SelectedNetworkInterface = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => n.InterfaceId == _config.AdvertiseInterfaceId);
		}
		if (SelectedNetworkInterface == null && NetworkInterfaces.Count > 0)
		{
			string autoIp = NetworkHelper.GetLocalIPAddress();
			SelectedNetworkInterface = NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual && n.Address.ToString() == autoIp) ?? NetworkInterfaces.FirstOrDefault((NetworkInterfaceInfo n) => !n.IsVirtual) ?? NetworkInterfaces.FirstOrDefault();
		}
		int num = localIPv4Addresses.Count((NetworkInterfaceInfo n) => n.IsVirtual);
		SimpleLogger.Info($"检测到 {NetworkInterfaces.Count} 个可用网络接口" + ((num > 0) ? $"（其中 {num} 个虚拟网卡）" : ""));
	}

	private void InitializeServices()
	{
		_discoveryService.Start();
		_tcpServer.OnDeviceConnected += OnDeviceConnected;
		_tcpServer.OnDeviceDisconnected += OnDeviceDisconnected;
		_tcpServer.OnExitRequest += OnExitRequestReceived;
		_tcpServer.OnHeartbeatReceived += OnHeartbeatReceived;
		_tcpServer.OnMessageReceived += OnMessageReceived;
		_tcpServer.Start();
		_heartbeatCheckTimer = new System.Threading.Timer(CheckHeartbeats, null, 5000, 5000);
		_batchQueryTimer = new System.Threading.Timer(ProcessPendingStudentIdQueries, null, 3000, 3000);
		_studentIdPeriodicRefreshTimer = new System.Threading.Timer(PeriodicStudentIdRefresh, null, TimeSpan.FromMinutes(5.0), TimeSpan.FromMinutes(5.0));
		StartMonitoring();
		FetchForbiddenWordsAsync();
		FetchIdleAppsAsync();
		StartInspectionServiceAsync();
		StatusText = "服务已启动 | IP: " + ServerIp + " ";
		_auditService.Log("系统", "服务器", $"教师端服务启动 (地址: {ServerIp}, 来源: {((_config.AdvertiseAddress != null) ? "手动" : "自动")})");
		string roomNameBySubnet = GetRoomNameBySubnet();
		if (!string.IsNullOrWhiteSpace(roomNameBySubnet) && string.IsNullOrEmpty(DetectedRoomId))
		{
			DetectedRoomId = roomNameBySubnet;
		}
		ResolveRoomNameAsync();
		TryFillTeacherNameFromRegistryAsync();
		_registryPollTimer = new System.Threading.Timer(delegate(object? _)
		{
			_ = TryFillTeacherNameFromRegistryAsync();
		}, null, TimeSpan.FromMinutes(5.0), TimeSpan.FromMinutes(5.0));
	}

	private async Task TryFillTeacherNameFromRegistryAsync()
	{
		try
		{
			string employeeId = null;
			try
			{
				using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Huawei\\Secospace Agent\\Config", writable: false);
				employeeId = registryKey?.GetValue("CurrentIBMUser") as string;
			}
			catch (Exception ex)
			{
				SimpleLogger.Info("[注册表] 读取工号失败: " + ex.Message);
				return;
			}
			if (string.IsNullOrWhiteSpace(employeeId))
			{
				return;
			}
			employeeId = employeeId.Trim();
			if (employeeId == _autoFilledFromEmployeeId)
			{
				return;
			}
			SimpleLogger.Info($"[注册表] 工号变动：{_autoFilledFromEmployeeId ?? "(空)"} → {employeeId}，查询后端姓名");
			if (string.IsNullOrWhiteSpace(_config.LicenseApiUrl))
			{
				return;
			}
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/query_teacher_name";
			string content = JsonConvert.SerializeObject(new
			{
				teacher_id = employeeId.Trim()
			});
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri)
			{
				Content = new StringContent(content, Encoding.UTF8, "application/json")
			};
			if (!string.IsNullOrWhiteSpace(_config.LicenseApiKey))
			{
				httpRequestMessage.Headers.Add("x-api-key", _config.LicenseApiKey);
			}
			object obj = JsonConvert.DeserializeObject(await (await _httpClient.SendAsync(httpRequestMessage)).Content.ReadAsStringAsync());
			string resolvedName = (string)((dynamic)obj)?.name;
			if (!string.IsNullOrWhiteSpace(resolvedName))
			{
				_autoFilledFromEmployeeId = employeeId;
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					TeacherId = employeeId;
					TeacherName = resolvedName;
					IsTeacherNameResolved = true;
					_config.TeacherId = employeeId;
					_config.TeacherName = resolvedName;
					_config.Save();
				});
				SimpleLogger.Info($"[注册表] 自动填充教师姓名: {resolvedName}（工号: {employeeId}）");
			}
			else
			{
				_autoFilledFromEmployeeId = employeeId;
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					TeacherId = employeeId;
					_config.TeacherId = employeeId;
					_config.Save();
				});
				SimpleLogger.Info($"[注册表] 工号 {employeeId} 在名单中不存在（status: {(string)((dynamic)obj)?.status}），等待工号变动");
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Info("[注册表] TryFillTeacherNameFromRegistryAsync 异常: " + ex2.Message);
		}
	}

	[RelayCommand]
	private void SaveNetworkConfig()
	{
		_config.TeacherName = TeacherName;
		_config.CourseName = CourseName;
		_config.BindTcpToAdvertiseAddress = BindTcpToSelectedAddress;
		if (SelectedNetworkInterface != null)
		{
			_config.AdvertiseAddress = SelectedNetworkInterface.Address.ToString();
			_config.AdvertiseInterfaceId = SelectedNetworkInterface.InterfaceId;
		}
		else
		{
			_config.AdvertiseAddress = null;
			_config.AdvertiseInterfaceId = null;
		}
		_config.Save();
		_auditService.Log("配置保存", "系统", $"广播地址: {_config.AdvertiseAddress ?? "自动"}, TCP绑定: {_config.BindTcpToAdvertiseAddress}");
		StatusText = "配置已保存（部分设置需要重启后生效）";
		StyledMessageBox.Show("网络配置已保存。\n绑定地址和TCP绑定选项将在下次启动时生效。");
	}

	[RelayCommand]
	private void RefreshNetworkInterfacesList()
	{
		RefreshNetworkInterfaces();
		StatusText = $"已刷新网络接口列表，共 {NetworkInterfaces.Count} 个可用接口";
	}

	private void SeedPreviewDevices()
	{
		try
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				Random random = new Random();
				for (int i = 1; i <= 6; i++)
				{
					DeviceInfo item = new DeviceInfo
					{
						ClientId = $"preview-{i}",
						MachineName = $"PC-{i:00}",
						IpAddress = $"192.168.100.{i}",
						StudentName = $"学生{i:00}",
						Status = ClientStatus.Online,
						LastHeartbeat = DateTime.Now,
						CpuUsage = random.NextDouble() * 60.0,
						MemoryUsageMB = 512 + random.Next(0, 2048),
						NetworkLatencyMs = random.Next(10, 120),
						HasPerformanceData = true,
						ClassName = CourseName
					};
					Devices.Add(item);
				}
				OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
				RefreshOverviewStats();
				OnPropertyChanged("DominantClassName");
				RefreshAttendancePresence();
			});
			_auditService.Log("系统", "预览", "已注入若干预览学生 (SC_PREVIEW_STUDENTS)");
		}
		catch
		{
		}
	}

	[RelayCommand]
	public async Task OpenStartupWizardAsync()
	{
		_ = 3;
		try
		{
			Task<string> roomTask = ResolveRoomNameAsync(allowSkipOnRecentFailure: true);
			string text = ((await Task.WhenAny(roomTask, Task.Delay(800)) != roomTask) ? string.Empty : (await roomTask));
			string roomName = text;
			StartupWizardWindow startupWizardWindow = new StartupWizardWindow(CourseName, roomName, isClassSelectionOnly: true);
			if (System.Windows.Application.Current?.MainWindow != null && System.Windows.Application.Current.MainWindow.IsVisible)
			{
				startupWizardWindow.Owner = System.Windows.Application.Current.MainWindow;
			}
			if (startupWizardWindow.ShowDialog() == true)
			{
				if (!string.IsNullOrWhiteSpace(startupWizardWindow.CourseName) && startupWizardWindow.CourseName != CourseName)
				{
					CourseName = startupWizardWindow.CourseName;
					_config.CourseName = CourseName;
				}
				if (startupWizardWindow.SelectedClassNames.Count > 0)
				{
					await AutoLoadRostersAsync(startupWizardWindow.SelectedClassNames);
				}
				else
				{
					ClearLoadedClasses();
				}
				_config.Save();
				if (IsClassInSession)
				{
					string activeClassName = ((LoadedClasses.Count > 0) ? string.Join(", ", LoadedClasses) : (SelectedAttendanceClass ?? string.Empty));
					StartClassMessage message = new StartClassMessage
					{
						CourseName = CourseName,
						ClassName = activeClassName,
						TeacherName = TeacherName,
						ClientId = "teacher-server"
					};
					await _tcpServer.BroadcastAsync(message);
					StatusText = "课堂进行中 - " + CourseName;
					_auditService.Log("修改课堂配置", "全体", "课程更新为: " + CourseName + ", 班级: " + activeClassName);
				}
				else
				{
					StatusText = "课前配置已更新 - " + CourseName;
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[课前配置] 打开或保存配置异常", ex);
		}
	}

	[RelayCommand]
	private async Task StartClassAsync()
	{
		if (_isStartingClass)
		{
			return;
		}
		_isStartingClass = true;
		try
		{
			Task<string> roomTask = ResolveRoomNameAsync(allowSkipOnRecentFailure: true);
			string text = ((await Task.WhenAny(roomTask, Task.Delay(800)) != roomTask) ? string.Empty : (await roomTask));
			string room = text;
			ScheduleMatchItem schedMatch = null;
			if (!string.IsNullOrWhiteSpace(room))
			{
				Task<ScheduleCurrentResult?> schedTask = ScheduleService.QueryCurrentScheduleAsync(room, _config);
				ScheduleCurrentResult scheduleCurrentResult = ((await Task.WhenAny(schedTask, Task.Delay(800)) != schedTask) ? null : (await schedTask));
				ScheduleCurrentResult scheduleCurrentResult2 = scheduleCurrentResult;
				if (scheduleCurrentResult2?.CurrentMatch != null)
				{
					schedMatch = scheduleCurrentResult2.CurrentMatch;
					if (!string.IsNullOrWhiteSpace(schedMatch.CourseName) && (string.IsNullOrWhiteSpace(CourseName) || CourseName == "默认课程"))
					{
						CourseName = schedMatch.CourseName;
						_config.CourseName = schedMatch.CourseName;
						_config.Save();
					}
				}
			}
			if (LoadedClasses.Count == 0)
			{
				List<string> list = OnlineDetectedClasses;
				if (schedMatch != null && !string.IsNullOrWhiteSpace(schedMatch.ClassName))
				{
					List<string> list2 = ClassMatchHelper.SplitClassNames(schedMatch.ClassName);
					for (int num = list2.Count - 1; num >= 0; num--)
					{
						string text2 = list2[num];
						if (!list.Contains<string>(text2, StringComparer.OrdinalIgnoreCase))
						{
							list.Insert(0, text2);
						}
					}
				}
				if (list.Count == 0 && _config.CachedDevices != null)
				{
					list = (from d in _config.CachedDevices
						select d.ClassName into c
						where !string.IsNullOrWhiteSpace(c)
						select c).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
				}
				ClassConfirmDialog classConfirmDialog = new ClassConfirmDialog(list, CourseName);
				if (System.Windows.Application.Current?.MainWindow != null && System.Windows.Application.Current.MainWindow.IsVisible)
				{
					classConfirmDialog.Owner = System.Windows.Application.Current.MainWindow;
				}
				classConfirmDialog.ShowDialog();
				switch (classConfirmDialog.Result)
				{
				default:
					return;
				case ClassConfirmResult.ConfirmDetected:
					if (classConfirmDialog.ConfirmedClasses.Count > 0)
					{
						await AutoLoadRostersAsync(classConfirmDialog.ConfirmedClasses);
					}
					break;
				case ClassConfirmResult.ManualSelect:
				{
					StartupWizardWindow startupWizardWindow = new StartupWizardWindow(CourseName, room, isClassSelectionOnly: true);
					if (System.Windows.Application.Current?.MainWindow != null && System.Windows.Application.Current.MainWindow.IsVisible)
					{
						startupWizardWindow.Owner = System.Windows.Application.Current.MainWindow;
					}
					if (startupWizardWindow.ShowDialog() == true)
					{
						if (!string.IsNullOrWhiteSpace(startupWizardWindow.CourseName))
						{
							CourseName = startupWizardWindow.CourseName;
							_config.CourseName = CourseName;
							_config.Save();
						}
						if (startupWizardWindow.SelectedClassNames.Count > 0)
						{
							await AutoLoadRostersAsync(startupWizardWindow.SelectedClassNames);
						}
						else
						{
							ClearLoadedClasses();
						}
						break;
					}
					return;
				}
				case ClassConfirmResult.Cancel:
					return;
				case ClassConfirmResult.DirectStart:
					break;
				}
			}
			string className = ((LoadedClasses.Count > 0) ? string.Join(", ", LoadedClasses) : (SelectedAttendanceClass ?? schedMatch?.ClassName ?? string.Empty));
			StartClassMessage message = new StartClassMessage
			{
				CourseName = CourseName,
				ClassName = className,
				TeacherName = TeacherName,
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message);
			IsClassInSession = true;
			ClassStartTime = DateTime.Now;
			_hasReachedMinOnlineThisSession = false;
			_minOnlineReachedTime = DateTime.MinValue;
			DisableClassSwitchDetectionThisSession = false;
			_lastPromptedSwitchClassName = null;
			_lastClassSwitchPromptTime = DateTime.MinValue;
			UpdateDeviceStatus(new List<string>(), ClientStatus.InClass, isStartClass: true);
			_auditService.Log("开始课堂", "全体", "课程: " + CourseName);
			StatusText = "课堂进行中 - " + CourseName;
			foreach (DeviceInfo device in Devices)
			{
				if (!device.IsVirtual)
				{
					device.IdleSeconds = 0;
					device.MouseClickCount20Sec = 0;
					device.MouseClickCount5Sec = 0;
					device.PeakClicksPerSecond = 0;
					device.MouseClickCount5Min = 0;
					device.LastClickViolationTime = DateTime.MinValue;
					device.LastClickWarningTime = DateTime.MinValue;
					device.HasClickWarning = false;
					device.ClicksAtWarning = 0;
				}
				string studentNumber = GetStudentNumber(device);
				if (!string.IsNullOrEmpty(studentNumber))
				{
					StudentScoreRecord studentScoreRecord = _scoreRegistry.InitScore(studentNumber, device.StudentName);
					studentScoreRecord.IdleContinuousStartTime = DateTime.MinValue;
					studentScoreRecord.ContinuousActiveStartTime = DateTime.MinValue;
					studentScoreRecord.LastIdleScoreDeductTime = DateTime.MinValue;
					studentScoreRecord.LastActiveRewardTime = DateTime.Now;
					studentScoreRecord.HasSentIdleWarning = false;
					studentScoreRecord.OnlineTotalSeconds = 0;
					if (!device.IsVirtual && device.Status != ClientStatus.Offline)
					{
						studentScoreRecord.FirstOnlineTime = DateTime.Now;
						studentScoreRecord.LastOnlineHeartbeatTime = DateTime.Now;
					}
					else
					{
						studentScoreRecord.FirstOnlineTime = null;
						studentScoreRecord.LastOnlineHeartbeatTime = DateTime.MinValue;
					}
					device.ClassroomScore = studentScoreRecord.ClassroomScore;
					if (!device.IsVirtual && _config.NotifyStudentScore)
					{
						_tcpServer.SendToClientAsync(device.ClientId, BuildScoreSyncMessage(studentScoreRecord));
					}
				}
				if (device.IsVirtual)
				{
					device.VirtualClassStartTime = DateTime.Now;
				}
			}
			foreach (AttendanceStudentInfo attendanceStudent in AttendanceStudents)
			{
				if (!string.IsNullOrWhiteSpace(attendanceStudent.StudentNumber))
				{
					StudentScoreRecord studentScoreRecord2 = _scoreRegistry.InitScore(attendanceStudent.StudentNumber, attendanceStudent.StudentName);
					studentScoreRecord2.IdleContinuousStartTime = DateTime.MinValue;
					studentScoreRecord2.ContinuousActiveStartTime = DateTime.MinValue;
					studentScoreRecord2.LastIdleScoreDeductTime = DateTime.MinValue;
					studentScoreRecord2.LastActiveRewardTime = DateTime.Now;
					studentScoreRecord2.HasSentIdleWarning = false;
					studentScoreRecord2.OnlineTotalSeconds = 0;
					if (attendanceStudent.IsPresent && attendanceStudent.Device != null && attendanceStudent.Device.Status != ClientStatus.Offline)
					{
						studentScoreRecord2.FirstOnlineTime = DateTime.Now;
						studentScoreRecord2.LastOnlineHeartbeatTime = DateTime.Now;
					}
					else
					{
						studentScoreRecord2.FirstOnlineTime = null;
						studentScoreRecord2.LastOnlineHeartbeatTime = DateTime.MinValue;
					}
					if (attendanceStudent.Device != null)
					{
						attendanceStudent.Device.ClassroomScore = studentScoreRecord2.ClassroomScore;
					}
				}
			}
			_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
			_violationSnapshotQuota.Clear();
			await UpdateForbiddenWordsAsync();
			_snapshotTimer?.Dispose();
			_snapshotTimer = new System.Threading.Timer(async delegate
			{
				await UploadClassSnapshotAsync();
			}, null, TimeSpan.FromMinutes(1.0), TimeSpan.FromMilliseconds(600000.0));
			_nextSnapshotTime = DateTime.Now + TimeSpan.FromMinutes(1.0);
			StartCountdownTimer();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("开始课堂失败", ex);
			StyledMessageBox.Show("开始课堂失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		finally
		{
			_isStartingClass = false;
		}
	}

	[RelayCommand]
	private async Task EndClassAsync()
	{
		_ = 2;
		try
		{
			if (IsBroadcasting)
			{
				await StopBroadcastAsync();
			}
			ResetAllIdleTracking();
			ForbiddenWordsUpdateMessage message = new ForbiddenWordsUpdateMessage
			{
				ForbiddenWords = new List<string>(),
				LenientMode = true,
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message);
			EndClassMessage message2 = new EndClassMessage
			{
				ClientId = "teacher-server"
			};
			await _tcpServer.BroadcastAsync(message2);
			IsClassInSession = false;
			DisableClassSwitchDetectionThisSession = false;
			_lastPromptedSwitchClassName = null;
			_lastClassSwitchPromptTime = DateTime.MinValue;
			IsAllLocked = false;
			IsAllBlackScreen = false;
			IsAllSilenced = false;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				foreach (DeviceInfo device in Devices)
				{
					device.ControlledStatusBeforeOffline = ClientStatus.Online;
				}
			});
			if (IsFallbackActive)
			{
				IsFallbackActive = false;
				if (_inspectionService != null)
				{
					_inspectionService.SendStrictFallbackStatusAsync(active: false);
				}
			}
			UpdateDeviceStatus(new List<string>(), ClientStatus.Online);
			ClassStartTime = DateTime.MinValue;
			_auditService.Log("结束课堂", "全体", "");
			StatusText = "课堂已结束（违禁词已清空）";
			CloseAllQuizzesAsync();
			_snapshotTimer?.Dispose();
			_snapshotTimer = null;
			StopCountdownTimer();
			UploadClassSnapshotAsync();
			_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
			_violationSnapshotQuota.Clear();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("结束课堂失败", ex);
			StyledMessageBox.Show("结束课堂失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task AddScoreAsync()
	{
		if (SelectedDevice == null)
		{
			StyledMessageBox.Show("请先选中一名学生", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		ScoreInputDialog dlg = new ScoreInputDialog("加分", SelectedDevice.StudentName ?? SelectedDevice.MachineName, isAddition: true)
		{
			Owner = System.Windows.Application.Current.MainWindow
		};
		if (dlg.ShowDialog() == true)
		{
			await AdjustScoreAsync(SelectedDevice, dlg.Score, dlg.Reason);
			_auditService.Log("手动加分", SelectedDevice.StudentName, $"+{dlg.Score}，原因: {dlg.Reason}，当前 {SelectedDevice.ClassroomScore}");
		}
	}

	[RelayCommand]
	private async Task DeductScoreAsync()
	{
		if (SelectedDevice == null)
		{
			StyledMessageBox.Show("请先选中一名学生", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		ScoreInputDialog dlg = new ScoreInputDialog("扣分", SelectedDevice.StudentName ?? SelectedDevice.MachineName, isAddition: false)
		{
			Owner = System.Windows.Application.Current.MainWindow
		};
		if (dlg.ShowDialog() == true)
		{
			await AdjustScoreAsync(SelectedDevice, -dlg.Score, dlg.Reason);
			_auditService.Log("手动扣分", SelectedDevice.StudentName, $"-{dlg.Score}，原因: {dlg.Reason}，当前 {SelectedDevice.ClassroomScore}");
		}
	}

	public async Task AdjustScoreForDeviceAsync(DeviceInfo device, int delta, string reason)
	{
		await AdjustScoreAsync(device, delta, reason);
		_auditService.Log((delta > 0) ? "手动加分" : "手动扣分", device.StudentName, $"{((delta > 0) ? "+" : "")}{delta}，原因: {reason}，当前 {device.ClassroomScore}");
	}

	[RelayCommand]
	private void ImportScoreData()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "积分数据|*.json",
			Title = "导入积分数据"
		};
		if (openFileDialog.ShowDialog() != true)
		{
			return;
		}
		int num = _scoreRegistry.ImportFromFile(openFileDialog.FileName);
		if (num < 0)
		{
			StyledMessageBox.Show("导入失败，文件格式不正确", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return;
		}
		foreach (DeviceInfo device in Devices)
		{
			string studentNumber = GetStudentNumber(device);
			if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
			{
				device.ClassroomScore = record.ClassroomScore;
			}
		}
		_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
		StyledMessageBox.Show($"成功导入 {num} 条积分记录", "导入成功");
	}

	[RelayCommand]
	public async Task ClearAllHandRaisesAsync()
	{
		foreach (DeviceInfo device in Devices)
		{
			if (device.IsHandRaised)
			{
				device.IsHandRaised = false;
				device.HandRaiseQuestion = string.Empty;
				try
				{
					await _tcpServer.SendToClientAsync(device.ClientId, new HandRaiseAckMessage
					{
						Acknowledged = true,
						ClientId = "teacher-server"
					});
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("清除学生 " + device.ClientId + " 举手状态发送 Ack 失败: " + ex.Message);
				}
			}
		}
		foreach (HandRaiseRecord item in HandRaiseHistory.Where((HandRaiseRecord r) => !r.IsHandled))
		{
			item.IsHandled = true;
			item.HandledTime = DateTime.Now;
		}
		NotifyHandRaisedChanged();
	}

	[RelayCommand]
	public void ClearAllViolations()
	{
		foreach (DeviceInfo device in Devices)
		{
			device.HasViolation = false;
			device.ViolationText = string.Empty;
		}
	}

	[RelayCommand]
	private async Task SubmitSuggestionAsync()
	{
		if (string.IsNullOrWhiteSpace(SuggestionText))
		{
			StyledMessageBox.Show("请输入建议内容", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		IsSuggestionSubmitting = true;
		try
		{
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/submit_suggestion";
			string content = JsonConvert.SerializeObject(new
			{
				license_key = _config.LicenseKey,
				school_name = _config.LicenseSchoolName,
				teacher_name = _config.TeacherName,
				content = SuggestionText.Trim()
			});
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri)
			{
				Content = new StringContent(content, Encoding.UTF8, "application/json")
			};
			httpRequestMessage.Headers.Add("x-api-key", _config.LicenseApiKey);
			HttpResponseMessage resp = await _httpClient.SendAsync(httpRequestMessage);
			string text = await resp.Content.ReadAsStringAsync();
			if (resp.IsSuccessStatusCode)
			{
				SuggestionText = string.Empty;
				StyledMessageBox.Show("建议已提交，感谢您的反馈！", "提交成功");
			}
			else
			{
				StyledMessageBox.Show("提交失败: " + text, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
		catch (Exception ex)
		{
			StyledMessageBox.Show("提交异常: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		finally
		{
			IsSuggestionSubmitting = false;
		}
	}

	[RelayCommand]
	private async Task SendNoticeAsync()
	{
		if (string.IsNullOrWhiteSpace(NoticeContent))
		{
			StyledMessageBox.Show("请输入通知内容", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			List<string> targetIds = GetSelectedClientIds();
			NoticeMessage message = new NoticeMessage
			{
				Title = (string.IsNullOrWhiteSpace(NoticeTitle) ? "课堂通知" : NoticeTitle),
				Content = NoticeContent,
				TargetClientIds = targetIds,
				ClientId = "teacher-server",
				DismissDelay = NoticeDismissDelay
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			_auditService.Log("发送通知", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), NoticeContent);
			NoticeTitle = string.Empty;
			NoticeContent = string.Empty;
			NoticeDismissDelay = 60;
			StatusText = "通知发送成功";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送通知失败", ex);
			StyledMessageBox.Show("发送通知失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public void Dispose()
	{
		_isDisposed = true;
		_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
		_config.CachedDevices.Clear();
		foreach (DeviceInfo device in Devices)
		{
			_config.CachedDevices.Add(new CachedDevice
			{
				ClientId = device.ClientId,
				StudentId = device.StudentId,
				StudentName = device.StudentName,
				MachineName = device.MachineName,
				IpAddress = device.IpAddress,
				MacAddress = device.MacAddress,
				RegistryStudentNumber = (device.RegistryStudentNumber ?? string.Empty)
			});
		}
		_config.Save();
		_heartbeatCheckTimer?.Dispose();
		_screenMonitorTimer?.Dispose();
		_batchQueryTimer?.Dispose();
		_studentIdPeriodicRefreshTimer?.Dispose();
		_registryPollTimer?.Dispose();
		_inspectionService?.Dispose();
		_recordingService.Dispose();
		_broadcastService.Dispose();
		_tcpServer.Dispose();
		_discoveryService.Dispose();
		_httpClient.Dispose();
		SimpleLogger.Info("教师端ViewModel已释放");
	}

	private void CacheDeviceInfo(DeviceInfo device)
	{
		try
		{
			if (!string.IsNullOrEmpty(device.MacAddress))
			{
				_config.CachedDevices.RemoveAll((CachedDevice c) => !string.IsNullOrEmpty(c.MacAddress) && c.MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase) && c.ClientId != device.ClientId);
			}
			CachedDevice cachedDevice = _config.CachedDevices.FirstOrDefault((CachedDevice c) => c.ClientId == device.ClientId);
			if (cachedDevice != null)
			{
				cachedDevice.StudentId = device.StudentId;
				cachedDevice.StudentName = device.StudentName;
				cachedDevice.MachineName = device.MachineName;
				cachedDevice.IpAddress = device.IpAddress;
				cachedDevice.MacAddress = device.MacAddress;
				cachedDevice.RegistryStudentNumber = device.RegistryStudentNumber ?? string.Empty;
			}
			else
			{
				_config.CachedDevices.Add(new CachedDevice
				{
					ClientId = device.ClientId,
					StudentId = device.StudentId,
					StudentName = device.StudentName,
					MachineName = device.MachineName,
					IpAddress = device.IpAddress,
					MacAddress = device.MacAddress,
					RegistryStudentNumber = (device.RegistryStudentNumber ?? string.Empty)
				});
			}
			_config.Save();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("缓存设备信息失败", ex);
		}
	}

	private void LoadTodayBroadcastHistory()
	{
		List<ChatHistoryEntry> list = _chatHistoryService.LoadTodayHistory();
		if (list.Count == 0)
		{
			return;
		}
		foreach (ChatHistoryEntry item in list)
		{
			ChatItems.Add(new ChatItem
			{
				SenderName = item.SenderName,
				SenderClientId = (item.IsTeacher ? "teacher-server" : string.Empty),
				Content = item.Content,
				Time = new DateTime(item.TimeTicks, DateTimeKind.Utc).ToLocalTime(),
				IsTeacher = item.IsTeacher,
				IsPrivate = false
			});
		}
	}

	private void LoadTodayLeaveHistory()
	{
		List<LeaveRecord> list = _leaveHistoryService.LoadTodayLeave();
		if (list.Count == 0)
		{
			return;
		}
		foreach (LeaveRecord r in list.OrderBy((LeaveRecord x) => x.TimeTicks))
		{
			DateTime dateTime = ((r.LeaveEndTimeTicks > 0) ? new DateTime(r.LeaveEndTimeTicks, DateTimeKind.Utc).ToLocalTime() : DateTime.MinValue);
			bool num = r.LeaveStatus == "Approved" && dateTime > DateTime.Now;
			ChatItem item = new ChatItem
			{
				SenderName = r.SenderName,
				SenderClientId = r.ClientId,
				Content = r.Content + ((r.LeaveStatus == "Approved") ? " → ✅" : ((r.LeaveStatus == "Rejected") ? " → ❌" : string.Empty)),
				Time = new DateTime(r.TimeTicks, DateTimeKind.Utc).ToLocalTime(),
				IsTeacher = false,
				IsLeaveRequest = true,
				LeaveRequestId = r.RequestId,
				LeaveTypeText = r.LeaveTypeText,
				LeaveDurationMinutes = r.LeaveDurationMinutes,
				LeaveStatus = r.LeaveStatus
			};
			LeaveItems.Insert(0, item);
			if (!num)
			{
				continue;
			}
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == r.ClientId);
			if (deviceInfo == null)
			{
				continue;
			}
			deviceInfo.IsOnLeave = true;
			deviceInfo.LeaveEndTime = dateTime;
			TimeSpan timeSpan = dateTime - DateTime.Now;
			if (timeSpan > TimeSpan.Zero)
			{
				DeviceInfo capturedDevice = deviceInfo;
				string capturedName = r.SenderName;
				Task.Delay(timeSpan).ContinueWith(delegate
				{
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						if (capturedDevice.IsOnLeave && capturedDevice.LeaveEndTime <= DateTime.Now)
						{
							capturedDevice.IsOnLeave = false;
							SimpleLogger.Info("[恢复] 学生 " + capturedName + " 请假到期");
						}
					});
				});
			}
			else
			{
				deviceInfo.IsOnLeave = false;
			}
		}
		RefreshApprovedLeaves();
	}

	private void LoadCachedDevices()
	{
		if (_config.CachedDevices.Count == 0)
		{
			return;
		}
		foreach (CachedDevice cached in _config.CachedDevices)
		{
			if (!Devices.Any((DeviceInfo d) => d.ClientId == cached.ClientId))
			{
				string studentId = ((!string.IsNullOrEmpty(cached.RegistryStudentNumber)) ? cached.RegistryStudentNumber : cached.StudentId);
				bool flag = string.IsNullOrEmpty(cached.RegistryStudentNumber) && (string.IsNullOrEmpty(cached.StudentId) || cached.StudentId.StartsWith("student-"));
				string studentName = (flag ? "未设置" : (cached.StudentName ?? "未设置"));
				string className = (flag ? string.Empty : (cached.ClassName ?? string.Empty));
				DeviceInfo deviceInfo = new DeviceInfo
				{
					ClientId = cached.ClientId,
					StudentId = studentId,
					StudentName = studentName,
					MachineName = cached.MachineName,
					IpAddress = cached.IpAddress,
					MacAddress = cached.MacAddress,
					RegistryStudentNumber = (flag ? string.Empty : (cached.RegistryStudentNumber ?? string.Empty)),
					ClassName = className,
					Status = ClientStatus.Offline
				};
				if (!string.IsNullOrEmpty(cached.ThumbnailBase64))
				{
					deviceInfo.ScreenThumbnail = DecodeBase64ToBitmap(cached.ThumbnailBase64);
				}
				Devices.Add(deviceInfo);
			}
		}
		SortDevices();
		OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
		RefreshOverviewStats();
	}

	private static bool IsMacMatch(string? mac1, string? mac2)
	{
		if (string.IsNullOrWhiteSpace(mac1) || string.IsNullOrWhiteSpace(mac2))
		{
			return false;
		}
		string text = mac1.Replace("-", "").Replace(":", "").Replace(".", "")
			.Trim();
		string text2 = mac2.Replace("-", "").Replace(":", "").Replace(".", "")
			.Trim();
		if (text.Length != 12 || text2.Length != 12)
		{
			return false;
		}
		return text.Equals(text2, StringComparison.OrdinalIgnoreCase);
	}

	private static string FormatStandardMac(string? mac)
	{
		if (string.IsNullOrWhiteSpace(mac))
		{
			return string.Empty;
		}
		string text = mac.Replace("-", "").Replace(":", "").Replace(".", "")
			.Trim()
			.ToUpperInvariant();
		if (text.Length == 12)
		{
			return $"{text.Substring(0, 2)}-{text.Substring(2, 2)}-{text.Substring(4, 2)}-{text.Substring(6, 2)}-{text.Substring(8, 2)}-{text.Substring(10, 2)}";
		}
		return mac.Trim();
	}

	public async Task AutoSyncRoomSnapshotQuietlyAsync()
	{
		if (_hasSyncedRoomSnapshot)
		{
			return;
		}
		_hasSyncedRoomSnapshot = true;
		try
		{
			bool flag;
			List<CachedDevice> devices;
			string text;
			(flag, devices, text) = await LicenseService.DownloadRoomSnapshotAsync(_config);
			if (!flag || devices == null || devices.Count == 0)
			{
				SimpleLogger.Info("[开机自动同步] 从服务端同步机房设备快照跳过或暂无设备: " + text);
				return;
			}
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				List<DeviceInfo> list = Devices.Where((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
				Devices.Clear();
				foreach (CachedDevice cached in devices)
				{
					DeviceInfo deviceInfo = list.FirstOrDefault((DeviceInfo o) => (!string.IsNullOrEmpty(o.MacAddress) && !string.IsNullOrEmpty(cached.MacAddress) && IsMacMatch(o.MacAddress, cached.MacAddress)) || (!string.IsNullOrEmpty(o.MachineName) && !string.IsNullOrEmpty(cached.MachineName) && o.MachineName.Equals(cached.MachineName, StringComparison.OrdinalIgnoreCase)));
					if (deviceInfo != null)
					{
						if (string.IsNullOrEmpty(deviceInfo.MacAddress) && !string.IsNullOrEmpty(cached.MacAddress))
						{
							deviceInfo.MacAddress = FormatStandardMac(cached.MacAddress);
						}
						Devices.Add(deviceInfo);
						list.Remove(deviceInfo);
					}
					else
					{
						string studentId = ((!string.IsNullOrEmpty(cached.RegistryStudentNumber)) ? cached.RegistryStudentNumber : cached.StudentId);
						bool flag2 = string.IsNullOrEmpty(cached.RegistryStudentNumber) && (string.IsNullOrEmpty(cached.StudentId) || cached.StudentId.StartsWith("student-"));
						string studentName = (flag2 ? "未设置" : (cached.StudentName ?? "未设置"));
						string className = (flag2 ? string.Empty : (cached.ClassName ?? string.Empty));
						DeviceInfo item = new DeviceInfo
						{
							ClientId = cached.ClientId,
							StudentId = studentId,
							StudentName = studentName,
							MachineName = cached.MachineName,
							IpAddress = cached.IpAddress,
							MacAddress = FormatStandardMac(cached.MacAddress),
							RegistryStudentNumber = (flag2 ? string.Empty : (cached.RegistryStudentNumber ?? string.Empty)),
							ClassName = className,
							Status = ClientStatus.Offline
						};
						Devices.Add(item);
					}
				}
				foreach (DeviceInfo item2 in list)
				{
					Devices.Add(item2);
				}
				SortDevices();
				OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
				RefreshOverviewStats();
				SimpleLogger.Info($"[开机自动同步] 成功拉取云端标准拓扑并重建设备列表，共 {Devices.Count} 台设备（云端下发 {devices.Count} 台，无需写本地磁盘）");
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[开机自动同步] 自动同步机房设备快照异常", ex);
		}
	}

	private void OnDeviceConnected(DeviceInfo device)
	{
		bool isIncomingPlaceholder = string.IsNullOrEmpty(device.StudentId) || device.StudentId.StartsWith("student-");
		if (isIncomingPlaceholder)
		{
			device.RegistryStudentNumber = string.Empty;
			device.StudentName = "未设置";
			device.ClassName = string.Empty;
			device.AvatarImage = null;
		}
		DeviceInfo targetDev = device;
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo existing = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == device.ClientId) ?? Devices.Where((DeviceInfo d) => d.Status == ClientStatus.Offline).FirstOrDefault((DeviceInfo d) => (!string.IsNullOrEmpty(device.MacAddress) && !string.IsNullOrEmpty(d.MacAddress) && IsMacMatch(d.MacAddress, device.MacAddress)) || (!string.IsNullOrEmpty(device.MachineName) && d.MachineName == device.MachineName) || (!string.IsNullOrEmpty(device.IpAddress) && d.IpAddress == device.IpAddress));
			if (existing != null)
			{
				existing.ClientId = device.ClientId;
				if (isIncomingPlaceholder)
				{
					existing.StudentId = device.StudentId;
					existing.RegistryStudentNumber = string.Empty;
					existing.StudentName = "未设置";
					existing.ClassName = string.Empty;
					existing.AvatarImage = null;
					existing.HasViolation = false;
					existing.ViolationText = string.Empty;
					existing.LastViolationKey = string.Empty;
					existing.ViolationHistory.Clear();
				}
				else
				{
					if (!string.IsNullOrEmpty(existing.RegistryStudentNumber) && !existing.RegistryStudentNumber.Equals(device.StudentId, StringComparison.OrdinalIgnoreCase))
					{
						existing.StudentName = "未设置";
						existing.ClassName = string.Empty;
						existing.AvatarImage = null;
						existing.HasViolation = false;
						existing.ViolationText = string.Empty;
						existing.LastViolationKey = string.Empty;
						existing.ViolationHistory.Clear();
					}
					existing.StudentId = device.StudentId;
					existing.RegistryStudentNumber = device.StudentId;
					if (!string.IsNullOrEmpty(device.StudentName) && device.StudentName != "未设置")
					{
						existing.StudentName = device.StudentName;
					}
					else if (string.IsNullOrEmpty(existing.StudentName))
					{
						existing.StudentName = "未设置";
					}
				}
				existing.MachineName = device.MachineName;
				existing.IpAddress = device.IpAddress;
				existing.MacAddress = device.MacAddress;
				if (IsAllLocked)
				{
					existing.Status = ClientStatus.Locked;
				}
				else if (IsAllBlackScreen)
				{
					existing.Status = ClientStatus.BlackScreen;
				}
				else if (IsAllSilenced)
				{
					existing.Status = ClientStatus.Silenced;
				}
				else if (existing.ControlledStatusBeforeOffline == ClientStatus.Silenced || existing.ControlledStatusBeforeOffline == ClientStatus.BlackScreen || existing.ControlledStatusBeforeOffline == ClientStatus.Locked)
				{
					existing.Status = existing.ControlledStatusBeforeOffline;
				}
				else
				{
					existing.Status = device.Status;
				}
				existing.SessionToken = device.SessionToken;
				existing.ProtocolVersion = device.ProtocolVersion;
				existing.TcpStream = device.TcpStream;
				existing.TcpClient = device.TcpClient;
				existing.LastHeartbeat = device.LastHeartbeat;
				existing.WindowTitleLastChangedTime = DateTime.Now;
				existing.LastRecordedWindow = string.Empty;
				foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d != existing && d.Status == ClientStatus.Offline && ((!string.IsNullOrEmpty(device.MacAddress) && !string.IsNullOrEmpty(d.MacAddress) && IsMacMatch(d.MacAddress, device.MacAddress)) || (!string.IsNullOrEmpty(device.IpAddress) && d.IpAddress == device.IpAddress) || (!string.IsNullOrEmpty(device.MachineName) && d.MachineName == device.MachineName))).ToList())
				{
					Devices.Remove(item);
				}
				_tcpServer.ReplaceDevice(existing.ClientId, existing);
			}
			else
			{
				if (IsAllLocked)
				{
					device.Status = ClientStatus.Locked;
				}
				else if (IsAllBlackScreen)
				{
					device.Status = ClientStatus.BlackScreen;
				}
				else if (IsAllSilenced)
				{
					device.Status = ClientStatus.Silenced;
				}
				List<DeviceInfo> list = Devices.Where((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
				if (list.Count > 0 && list.All((DeviceInfo d) => d.IsSelected))
				{
					device.IsSelected = true;
				}
				Devices.Add(device);
			}
			SortDevices();
			OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
			RefreshHasSelectedStudents();
			RefreshOverviewStats();
			OnPropertyChanged("DominantClassName");
			targetDev = existing ?? device;
			string studentNumber = GetStudentNumber(targetDev);
			if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
			{
				targetDev.ClassroomScore = record.ClassroomScore;
			}
			RefreshAttendancePresence();
		});
		_auditService.Log("设备上线", targetDev.MachineName, targetDev.StudentName + " (" + targetDev.IpAddress + ")");
		string text = (targetDev.HasCustomName ? (targetDev.StudentName + " (" + targetDev.MachineName + ")") : targetDev.MachineName);
		AddNotification("设备上线", text + " 已连接", NotificationPriority.Normal, null, null, "online");
		CacheDeviceInfo(targetDev);
		if (!device.IsVirtual)
		{
			string capturedClientId = device.ClientId;
			Task.Run(async delegate
			{
				_ = 3;
				try
				{
					await Task.Delay(500);
					ScreenCaptureRequest message = new ScreenCaptureRequest
					{
						Quality = 30,
						Scale = 0.25,
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToTargetsAsync(new List<string> { capturedClientId }, message);
					SimpleLogger.Info("[Screenshot] 已向刚上线学生 " + capturedClientId + " 发送极速首帧缩略图请求");
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						if (ActiveRollCallWindow != null && ActiveRollCallWindow.IsCollecting)
						{
							ActiveRollCallWindow.ResendStartMessageIfNeeded(capturedClientId);
						}
					});
					if (device.ProtocolVersion >= 2)
					{
						await _tcpServer.SendToClientAsync(capturedClientId, new LeaveControlMessage
						{
							IsAllowed = IsLeaveRequestAllowed
						});
						SimpleLogger.Info($"[请假策略] 已向重连上线学生 {capturedClientId} 同步请假策略: {IsLeaveRequestAllowed}");
					}
					else
					{
						SimpleLogger.Info($"[协议兼容] 跳过向老版本学生端 {capturedClientId} (ProtocolVersion={device.ProtocolVersion}) 主动推送 LeaveControlMessage，避免掉线重连死循环");
					}
					bool needRequest = true;
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo x) => x.ClientId == capturedClientId);
						if (deviceInfo == null)
						{
							needRequest = false;
						}
						else
						{
							needRequest = string.IsNullOrEmpty(deviceInfo.StudentId) || deviceInfo.StudentId.StartsWith("student-");
						}
					});
					if (needRequest)
					{
						await _tcpServer.SendToClientAsync(capturedClientId, new StudentIdReportMessage
						{
							ClientId = "teacher-server",
							Token = "__REQUEST_STUDENT_ID__"
						});
						SimpleLogger.Info("[学号] 已向上线学生 " + capturedClientId + " 自动请求学号上报");
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("自动请求学生学号失败", ex);
				}
			});
		}
		if (IsBroadcasting)
		{
			string capturedDeviceId = device.ClientId;
			string capturedDeviceName = device.StudentName;
			bool capturedWindowMode = IsBroadcastWindowMode;
			BroadcastDisplayMode capturedDisplayMode = _broadcastDisplayMode;
			Task.Run(async delegate
			{
				_ = 5;
				try
				{
					if (_broadcastService.NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Unicast)
					{
						string clientIpAddress = _tcpServer.GetClientIpAddress(capturedDeviceId);
						if (!string.IsNullOrEmpty(clientIpAddress))
						{
							_broadcastService.AddUnicastTargetDirect(clientIpAddress);
						}
					}
					ScreenBroadcastStartMessage message = new ScreenBroadcastStartMessage
					{
						ClientId = "teacher-server",
						FrameRate = BroadcastFrameRate,
						Quality = 80,
						BitrateKbps = BroadcastBitrateKbps,
						TargetClientIds = new List<string> { capturedDeviceId },
						CaptureMode = (int)_broadcastService.CaptureMode,
						MulticastAddress = ((_broadcastService.NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Multicast) ? _broadcastService.TargetAddress : null),
						MulticastPort = _broadcastService.TargetPort,
						CodecType = "h264",
						EncoderType = (int)_broadcastService.EncoderType,
						EncoderPreset = (int)_broadcastService.EncoderPreset,
						Crf = _broadcastService.Crf,
						KeyframeInterval = _broadcastService.KeyframeInterval,
						NetworkMode = (int)_broadcastService.NetworkMode,
						AllowStudentRecord = AllowStudentBroadcastRecord,
						AllowStudentYield = AllowStudentBroadcastYield,
						AllowStudentWindowAdjust = AllowStudentWindowAdjust
					};
					await _tcpServer.SendToClientAsync(capturedDeviceId, message);
					_lastBroadcastStartSentTimes[capturedDeviceId] = DateTime.UtcNow;
					SimpleLogger.Info("已向重连学生 " + capturedDeviceName + " 发送广播开始消息");
					await Task.Delay(500);
					_broadcastService.ForceKeyframe();
					if (capturedWindowMode)
					{
						await Task.Delay(300);
						await _tcpServer.SendToClientAsync(capturedDeviceId, BuildBroadcastWindowModeMessage());
						SimpleLogger.Info($"已向重连学生 {capturedDeviceName} 同步窗口模式: {BroadcastLayoutMode}");
					}
					if (capturedDisplayMode != BroadcastDisplayMode.Default)
					{
						await Task.Delay(200);
						await _tcpServer.SendToClientAsync(capturedDeviceId, new BroadcastDisplayModeMessage
						{
							DisplayMode = capturedDisplayMode
						});
						SimpleLogger.Info($"已向重连学生 {capturedDeviceName} 同步显示模式: {capturedDisplayMode}");
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向重连学生发送广播状态失败: " + capturedDeviceName, ex);
				}
			});
		}
		else if (IsStudentDemoActive && device.ClientId != CurrentDemoStudentId)
		{
			string capturedDeviceId2 = device.ClientId;
			string capturedDeviceName2 = device.StudentName;
			Task.Run(async delegate
			{
				try
				{
					await _tcpServer.SendToClientAsync(capturedDeviceId2, BuildStudentDemoViewMessage());
					_lastBroadcastStartSentTimes[capturedDeviceId2] = DateTime.UtcNow;
					SimpleLogger.Info("[StudentDemo] 已向后上线/重连学生 " + capturedDeviceName2 + " 补发演示收看指令");
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[StudentDemo] 向重连学生补发演示收看指令失败: " + capturedDeviceName2, ex);
				}
			});
		}
		if (IsClassInSession)
		{
			Task.Run(async delegate
			{
				_ = 2;
				try
				{
					await Task.Delay(500);
					StartClassMessage message = new StartClassMessage
					{
						CourseName = CourseName,
						TeacherName = TeacherName,
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToClientAsync(device.ClientId, message);
					SimpleLogger.Info("已向后连接学生 " + device.StudentName + " 同步上课状态");
					if (_config.NotifyStudentScore)
					{
						string studentNumber = GetStudentNumber(device);
						if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
						{
							await _tcpServer.SendToClientAsync(device.ClientId, BuildScoreSyncMessage(record));
						}
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向后连接学生同步上课状态失败: " + device.StudentName, ex);
				}
			});
		}
		if (Groups.Count > 0)
		{
			Task.Run(async delegate
			{
				try
				{
					GroupAssignMessage message = new GroupAssignMessage
					{
						GroupName = string.Empty,
						AvailableGroups = Groups.Select((GroupInfo g) => g.GroupName).ToList(),
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToClientAsync(device.ClientId, message);
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向新学生发送分组列表失败: " + device.StudentName, ex);
				}
			});
		}
		if (IsClassInSession && !string.IsNullOrEmpty(ForbiddenWords))
		{
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					await Task.Delay(600);
					List<string> wordList = (from w in ForbiddenWords.Split(new char[4] { ';', ',', '\n', '|' }, StringSplitOptions.RemoveEmptyEntries)
						select w.Trim() into w
						where !string.IsNullOrEmpty(w)
						select w).ToList();
					List<string> forceList = (from w in TerminateForbiddenWords.Split(new char[2] { '|', '\n' }, StringSplitOptions.RemoveEmptyEntries)
						select w.Trim() into w
						where !string.IsNullOrEmpty(w)
						select w).ToList();
					ForbiddenWordsUpdateMessage message = new ForbiddenWordsUpdateMessage
					{
						ForbiddenWords = wordList,
						ForceTerminateWords = forceList,
						LenientMode = LenientMode,
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToClientAsync(device.ClientId, message);
					SimpleLogger.Info($"已向后连接学生 {device.StudentName} 同步违禁词配置 ({wordList.Count} 个词, 终止词={forceList.Count}, 宽松={LenientMode})");
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向后连接学生同步违禁词失败: " + device.StudentName, ex);
				}
			});
		}
		DeviceInfo realDevice = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == device.ClientId) ?? device;
		Task.Run(async delegate
		{
			_ = 1;
			try
			{
				await Task.Delay(800);
				if (_disconnectShutdownEnabled && realDevice.DisconnectShutdownTier < 3)
				{
					realDevice.DisconnectShutdownTier++;
				}
				await SendDisconnectShutdownConfigAsync(realDevice);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("发送掉线关机配置失败: " + device.StudentName, ex);
			}
		});
		string capturedClientId2 = device.ClientId;
		Task.Run(async delegate
		{
			_ = 2;
			try
			{
				await Task.Delay(1200);
				if (ClassroomMode == "lenient")
				{
					await _tcpServer.SendToTargetsAsync(new List<string> { capturedClientId2 }, new DisableHealthCheckMessage
					{
						TargetClientIds = new List<string> { capturedClientId2 },
						ClientId = "teacher-server"
					});
				}
				else
				{
					await _tcpServer.SendToTargetsAsync(new List<string> { capturedClientId2 }, new EnableHealthCheckMessage
					{
						TargetClientIds = new List<string> { capturedClientId2 },
						ClientId = "teacher-server"
					});
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("向后连接学生同步进程守护状态失败: " + device.StudentName, ex);
			}
		});
		string capturedClientId3 = device.ClientId;
		string capturedName = device.StudentName;
		Task.Run(async delegate
		{
			_ = 1;
			try
			{
				List<ChatHistoryEntry> entries = _chatHistoryService.GetTodayEntries();
				if (entries.Count != 0)
				{
					await Task.Delay(600);
					ChatHistorySyncMessage message = new ChatHistorySyncMessage
					{
						Entries = entries
					};
					await _tcpServer.SendToClientAsync(capturedClientId3, message);
					SimpleLogger.Info($"已向重连学生 {capturedName} 同步 {entries.Count} 条广播聊天历史");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("推送聊天历史失败: " + capturedName, ex);
			}
		});
		if (DateTime.UtcNow < _shutdownAllActiveUntil)
		{
			string capturedClientId4 = device.ClientId;
			string capturedName2 = device.StudentName;
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					await Task.Delay(600);
					ShutdownMessage message = new ShutdownMessage
					{
						DelaySeconds = 3,
						TargetClientIds = new List<string> { capturedClientId4 },
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToClientAsync(capturedClientId4, message);
					SimpleLogger.Warn("[自愈关机] 学生 " + capturedName2 + " 于全体关机保护期内重新上线，已自动补发关机指令！");
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[自愈关机] 补发关机失败: " + capturedName2, ex);
				}
			});
		}
		ClientStatus restoredStatus = ClientStatus.Online;
		bool isNetworkDisabled = false;
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == device.ClientId);
			if (deviceInfo != null)
			{
				restoredStatus = deviceInfo.Status;
				isNetworkDisabled = deviceInfo.IsNetworkDisabled;
			}
			else if (IsAllLocked)
			{
				restoredStatus = ClientStatus.Locked;
			}
			else if (IsAllBlackScreen)
			{
				restoredStatus = ClientStatus.BlackScreen;
			}
			else if (IsAllSilenced)
			{
				restoredStatus = ClientStatus.Silenced;
			}
		});
		string capturedClientId5 = device.ClientId;
		string capturedName3 = device.StudentName;
		bool disableWifi = DisableStudentWifi;
		bool keepEthernet = KeepStudentEthernetEnabled;
		Task.Run(async delegate
		{
			_ = 1;
			try
			{
				await Task.Delay(800);
				NetworkAdapterPolicyMessage message = new NetworkAdapterPolicyMessage
				{
					DisableWifi = disableWifi,
					KeepEthernetEnabled = keepEthernet,
					TargetClientIds = new List<string> { capturedClientId5 },
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToClientAsync(capturedClientId5, message);
				SimpleLogger.Info($"[策略同步] 已向重连/上线学生 {capturedName3} 同步网卡策略: DisableWifi={disableWifi}, KeepEthernet={keepEthernet}");
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[策略同步] 向 " + capturedName3 + " 同步网卡策略失败", ex);
			}
		});
		bool flag = isNetworkDisabled;
		if (!flag)
		{
			ClientStatus clientStatus = restoredStatus;
			bool flag2 = (uint)(clientStatus - 3) <= 2u;
			flag = flag2;
		}
		if (flag)
		{
			Task.Run(async delegate
			{
				_ = 4;
				try
				{
					await Task.Delay(800);
					if (isNetworkDisabled)
					{
						NetworkGatewayControlMessage message = new NetworkGatewayControlMessage
						{
							Disabled = true,
							TargetClientIds = new List<string> { capturedClientId5 },
							ClientId = "teacher-server"
						};
						await _tcpServer.SendToClientAsync(capturedClientId5, message);
						SimpleLogger.Info("[自愈拉回] 已向重连学生 " + capturedName3 + " 重新发送断网指令以强化管控状态");
					}
					if (restoredStatus == ClientStatus.Silenced)
					{
						SilenceOnMessage message2 = new SilenceOnMessage
						{
							TargetClientIds = new List<string> { capturedClientId5 },
							ClientId = "teacher-server"
						};
						await _tcpServer.SendToClientAsync(capturedClientId5, message2);
						SimpleLogger.Info("[自愈拉回] 已向重连/上线学生 " + capturedName3 + " 自动补发静默指令");
					}
					else if (restoredStatus == ClientStatus.BlackScreen)
					{
						BlackScreenMessage message3 = new BlackScreenMessage
						{
							DisplayText = "教师已开启黑屏，请认真听讲",
							TargetClientIds = new List<string> { capturedClientId5 },
							ClientId = "teacher-server"
						};
						await _tcpServer.SendToClientAsync(capturedClientId5, message3);
						SimpleLogger.Info("[自愈拉回] 已向重连/上线学生 " + capturedName3 + " 自动补发黑屏指令");
					}
					else if (restoredStatus == ClientStatus.Locked)
					{
						LockScreenMessage message4 = new LockScreenMessage
						{
							TeacherName = TeacherName,
							CourseName = CourseName,
							DisplayText = LockScreenDisplayText,
							TargetClientIds = new List<string> { capturedClientId5 },
							ClientId = "teacher-server"
						};
						await _tcpServer.SendToClientAsync(capturedClientId5, message4);
						SimpleLogger.Info("[自愈拉回] 已向重连/上线学生 " + capturedName3 + " 自动补发锁屏指令");
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向重连学生 " + capturedName3 + " 发送管控同步指令失败", ex);
				}
			});
		}
		if (IsCollectingHomework || _homeworkSubmissionDeadline > DateTime.Now)
		{
			string capturedClientId6 = device.ClientId;
			string capturedName4 = device.StudentName;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!HomeworkSubmissions.Any((HomeworkSubmissionInfo s) => s.ClientId == capturedClientId6))
				{
					DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == capturedClientId6) ?? device;
					ObservableCollection<HomeworkSubmissionInfo> homeworkSubmissions = HomeworkSubmissions;
					HomeworkSubmissionInfo homeworkSubmissionInfo = new HomeworkSubmissionInfo
					{
						ClientId = deviceInfo.ClientId
					};
					HomeworkSubmissionInfo homeworkSubmissionInfo2 = homeworkSubmissionInfo;
					homeworkSubmissionInfo2.DisplayName = HomeworkNamingMode switch
					{
						"HostNameStudentName" => string.IsNullOrEmpty(deviceInfo.MachineName) ? deviceInfo.StudentName : (string.IsNullOrEmpty(deviceInfo.StudentName) ? deviceInfo.MachineName : (deviceInfo.MachineName + "-" + deviceInfo.StudentName)), 
						"HostName" => deviceInfo.MachineName, 
						"IpAddress" => deviceInfo.IpAddress, 
						_ => deviceInfo.StudentName, 
					};
					homeworkSubmissionInfo.StudentId = deviceInfo.StudentId;
					homeworkSubmissionInfo.StudentName = deviceInfo.StudentName;
					homeworkSubmissionInfo.HostName = deviceInfo.MachineName;
					homeworkSubmissionInfo.IpAddress = deviceInfo.IpAddress;
					homeworkSubmissionInfo.IsAbsent = deviceInfo.IsVirtual;
					homeworkSubmissions.Add(homeworkSubmissionInfo);
					SortHomeworkSubmissions();
				}
			});
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					await Task.Delay(800);
					FileCollectRequestMessage message = new FileCollectRequestMessage
					{
						Title = HomeworkTitle,
						Deadline = _homeworkSubmissionDeadline,
						CollectionId = _homeworkCollectionId,
						IsSubmissionGracePeriod = !IsCollectingHomework,
						TargetClientIds = new List<string>(),
						ClientId = "teacher-server",
						CollectMode = HomeworkCollectMode,
						NamingMode = HomeworkNamingMode,
						MaxFileSizeMB = HomeworkMaxFileSizeMB
					};
					await _tcpServer.SendToClientAsync(capturedClientId6, message);
					SimpleLogger.Info("已向后连接学生 " + capturedName4 + " 补发作业收集消息: " + HomeworkTitle);
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("向后连接学生 " + capturedName4 + " 发送作业收集状态失败", ex);
				}
			});
		}
		List<ActiveQuizItem> activeQuizzesToResend = ActiveQuizzes.Where((ActiveQuizItem q) => q.IsActive && (q.TargetClientIds.Count == 0 || q.TargetClientIds.Contains(device.ClientId))).ToList();
		if (activeQuizzesToResend.Count <= 0)
		{
			return;
		}
		string quizTargetClientId = device.ClientId;
		string quizTargetName = device.StudentName;
		Task.Run(async delegate
		{
			_ = 1;
			try
			{
				await Task.Delay(1200);
				foreach (ActiveQuizItem quiz in activeQuizzesToResend)
				{
					(int, int) studentResumeProgress = GetStudentResumeProgress(quiz.QuizId, quizTargetClientId, device.StudentId, device.MachineName);
					int resumeCur = studentResumeProgress.Item1;
					int resumeScore = studentResumeProgress.Item2;
					OpenUrlMessage message = new OpenUrlMessage
					{
						QuizId = quiz.QuizId,
						Action = "open",
						HtmlContent = quiz.HtmlContent,
						Url = quiz.Url,
						WindowTitle = quiz.Title,
						AntiCheat = quiz.AntiCheat,
						IsExamMode = quiz.IsExamMode,
						EnableLeaderboard = quiz.EnableLeaderboard,
						EnableExamAttentionCheck = EnableExamAttentionCheck,
						ExamIdleMinutes = ExamAttentionCheckIdleMinutes,
						ExamHighTrustMinutes = ExamAttentionCheckHighTrustMinutes,
						ExamTimeoutSeconds = ExamAttentionCheckTimeoutSeconds,
						ExamPenaltyPoints = ExamAttentionCheckPenaltyPoints,
						ExamRewardPoints = ExamAttentionCheckRewardPoints,
						TargetClientIds = new List<string> { quizTargetClientId },
						ClientId = "teacher-server",
						ResumeCurrent = resumeCur,
						ResumeScore = resumeScore
					};
					await _tcpServer.SendToClientAsync(quizTargetClientId, message);
					if (resumeCur > 1)
					{
						SimpleLogger.Info($"[练习断点] 已向重连学生 {quizTargetName} 自动补发随堂练习断点: 恢复至第 {resumeCur} 题/关卡, 累计分={resumeScore} [{quiz.QuizId}]");
					}
					else
					{
						SimpleLogger.Info($"已向后连接学生 {quizTargetName} 自动补发随堂练习: {quiz.Title} (ID:{quiz.QuizId})");
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("向后连接学生 " + quizTargetName + " 自动补发随堂练习失败", ex);
			}
		});
	}

	private void OnDeviceDisconnected(string clientId)
	{
		CleanupHomeworkUploadsForClient(clientId);
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (IsStudentDemoActive && clientId == CurrentDemoStudentId)
			{
				SimpleLogger.Warn("[StudentDemo] 演示学生 " + clientId + " 已掉线，自动结束学生演示");
				StopStudentDemoAsync();
			}
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				if (deviceInfo.Status == ClientStatus.Silenced || deviceInfo.Status == ClientStatus.BlackScreen || deviceInfo.Status == ClientStatus.Locked)
				{
					deviceInfo.ControlledStatusBeforeOffline = deviceInfo.Status;
				}
				else
				{
					deviceInfo.ControlledStatusBeforeOffline = ClientStatus.Online;
				}
				deviceInfo.Status = ClientStatus.Offline;
				deviceInfo.IsHandRaised = false;
				deviceInfo.HandRaiseTime = null;
				deviceInfo.HandRaiseQuestion = string.Empty;
				deviceInfo.TcpStream = null;
				deviceInfo.TcpClient = null;
				deviceInfo.ScreenThumbnail = null;
				OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
				RefreshOverviewStats();
				OnPropertyChanged("DominantClassName");
				RefreshAttendancePresence();
				NotifyHandRaisedChanged();
				_auditService.Log("设备离线", deviceInfo.MachineName, deviceInfo.StudentName ?? "");
				string text = (deviceInfo.HasCustomName ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : deviceInfo.MachineName);
				AddNotification("⚠\ufe0f 设备离线", text + " 已断开");
			}
		});
	}

	private void OnExitRequestReceived(string clientId, ExitRequestMessage message)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				deviceInfo.Status = ClientStatus.ExitRequested;
				StyledMessageBox.Show("学生 " + message.StudentName + " 申请退出\n理由：" + message.Reason, "退出申请");
			}
		});
	}

	private void OnHeartbeatReceived(string clientId, HeartbeatMessage message)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo device = Devices.FirstOrDefault((DeviceInfo deviceInfo) => deviceInfo.ClientId == clientId);
			if (device != null)
			{
				device.LastHeartbeat = DateTime.Now;
				if (!IsBroadcasting && !IsStudentDemoActive && !_broadcastService.IsBroadcasting && !_tcpServer.IsBroadcasting && message.IsBroadcasting)
				{
					DateTime utcNow = DateTime.UtcNow;
					if (!_lastStopCompensationTime.TryGetValue(clientId, out var value) || (utcNow - value).TotalSeconds >= 3.0)
					{
						_lastStopCompensationTime[clientId] = utcNow;
						Task.Run(async delegate
						{
							try
							{
								SimpleLogger.Warn("[Heartbeat自愈] 检测到学生 " + clientId + " 处于残留广播状态但教师端未广播，主动补发停止信令");
								await _tcpServer.SendToClientAsync(clientId, new ScreenBroadcastStopMessage
								{
									ClientId = "teacher-server",
									TargetClientIds = new List<string> { clientId }
								});
							}
							catch
							{
							}
						});
					}
				}
				string studentNumber = GetStudentNumber(device);
				if (!string.IsNullOrEmpty(studentNumber))
				{
					StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(studentNumber, device.StudentName);
					DateTime now = DateTime.Now;
					if (!orCreate.FirstOnlineTime.HasValue)
					{
						orCreate.FirstOnlineTime = now;
					}
					if (IsClassInSession)
					{
						if (orCreate.LastOnlineHeartbeatTime != DateTime.MinValue)
						{
							int num = (int)(now - orCreate.LastOnlineHeartbeatTime).TotalSeconds;
							if (num > 0 && num <= 10)
							{
								orCreate.OnlineTotalSeconds += num;
							}
							else if (num > 10)
							{
								orCreate.OnlineTotalSeconds += 3;
							}
						}
						else
						{
							orCreate.OnlineTotalSeconds += 3;
						}
						orCreate.LastOnlineHeartbeatTime = now;
					}
				}
				if (message.IsGatewayDisabled && !device.IsNetworkDisabled)
				{
					device.IsNetworkDisabled = true;
					GatewayDisabled = true;
					SimpleLogger.Info("[Heartbeat] 从心跳恢复断网状态: " + device.StudentName);
				}
				else if (!message.IsGatewayDisabled && device.IsNetworkDisabled)
				{
					device.IsNetworkDisabled = false;
					SimpleLogger.Info("[Heartbeat] 学生端网络已恢复: " + device.StudentName);
				}
				if (message.Status == ClientStatus.HandRaised && !device.IsHandRaised)
				{
					device.IsHandRaised = true;
					device.HandRaiseQuestion = "（学生举手中）";
					string displayName = device.DisplayName;
					HandRaiseNotices.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {displayName}: 举手中（心跳同步）");
					HandRaiseRecord item = new HandRaiseRecord
					{
						ClientId = device.ClientId,
						MachineName = device.MachineName,
						StudentName = device.StudentName,
						StudentId = device.StudentId,
						DisplayName = displayName,
						Question = "（学生举手中）",
						RaiseTime = DateTime.Now,
						IsHandled = false
					};
					HandRaiseHistory.Insert(0, item);
					_auditService.Log("电子举手", device.MachineName, displayName + ": 举手中（心跳同步）");
					AddNotification("\ud83d\ude4b " + displayName + " 举手", "学生举手中（重启恢复）", NotificationPriority.High, null, null, "hand");
					SimpleLogger.Info("[Heartbeat] 从心跳恢复举手状态: " + displayName);
					NotifyHandRaisedChanged();
				}
				if (device.Status == ClientStatus.Offline)
				{
					device.Status = ((!IsClassInSession) ? ClientStatus.Online : ClientStatus.InClass);
					OnlineCount = Devices.Count((DeviceInfo deviceInfo) => !deviceInfo.IsVirtual && deviceInfo.Status != ClientStatus.Offline);
					RefreshOverviewStats();
					OnPropertyChanged("DominantClassName");
					RefreshAttendancePresence();
					SimpleLogger.Info($"[Heartbeat] 设备 {device.StudentName} 心跳恢复，状态从离线恢复为 {device.Status}");
				}
				string text = message.ForegroundWindowTitle ?? string.Empty;
				if (!string.IsNullOrEmpty(text) && text != device.LastRecordedWindow)
				{
					DateTime now2 = DateTime.Now;
					if (device.WindowTimeline.Count > 0)
					{
						List<WindowActivityRecord> windowTimeline = device.WindowTimeline;
						WindowActivityRecord windowActivityRecord = windowTimeline[windowTimeline.Count - 1];
						if (windowActivityRecord.EndTime == windowActivityRecord.StartTime)
						{
							windowActivityRecord.EndTime = now2;
						}
						if ((windowActivityRecord.EndTime - windowActivityRecord.StartTime).TotalSeconds < 60.0)
						{
							device.WindowTimeline.RemoveAt(device.WindowTimeline.Count - 1);
						}
					}
					device.WindowTimeline.Add(new WindowActivityRecord
					{
						WindowTitle = text,
						StartTime = now2,
						EndTime = now2
					});
					device.LastRecordedWindow = text;
					device.WindowTitleLastChangedTime = now2;
				}
				else if (device.WindowTimeline.Count > 0)
				{
					List<WindowActivityRecord> windowTimeline2 = device.WindowTimeline;
					windowTimeline2[windowTimeline2.Count - 1].EndTime = DateTime.Now;
				}
				device.ForegroundWindow = message.ForegroundWindowTitle ?? string.Empty;
				int num2 = (int)(DateTime.Now - device.WindowTitleLastChangedTime).TotalSeconds;
				device.IdleSeconds = ((message.IdleSeconds >= 60) ? Math.Max(message.IdleSeconds, num2) : message.IdleSeconds);
				device.WindowStaleSeconds = num2;
				device.IsWindowStaleIdle = EnableScheme6 && num2 >= WindowStaleThresholdSeconds && device.MouseCoveragePercent < WindowStaleCoverageMaxPct && device.IdleSeconds < 60;
				device.MouseClickCount5Min = message.MouseClickCount5Min;
				device.KeyPressCount5Min = message.KeyPressCount5Min;
				device.MouseClickCount20Sec = message.MouseClickCount20Sec;
				device.MouseClickCount5Sec = message.MouseClickCount5Sec;
				device.PeakClicksPerSecond = message.PeakClicksPerSecond;
				device.MouseCoveragePercent = message.MouseCoveragePercent;
				device.EventIntervalStdDev = message.EventIntervalStdDev;
				device.WindowSwitchCount5Min = message.WindowSwitchCount5Min;
				device.ClickPositionStdDev = message.ClickPositionStdDev;
				device.ForegroundProcessName = message.ForegroundProcessName;
				device.ActiveKeyCount = message.ActiveKeyCount;
				device.MouseRangeWidth = message.MouseRangeWidth;
				device.MouseRangeHeight = message.MouseRangeHeight;
				device.DominantKeyRatio = message.DominantKeyRatio;
				device.AvgKeyHoldMs = message.AvgKeyHoldMs;
				device.InjectedKeyCount5Min = message.InjectedKeyCount5Min;
				device.InjectedMouseCount5Min = message.InjectedMouseCount5Min;
				device.InjectedInputRatio = message.InjectedInputRatio;
				device.ToggleKeyRatio = message.ToggleKeyRatio;
				device.EventIntervalCV = message.EventIntervalCV;
				device.HasSuspiciousProcess = message.HasSuspiciousProcess;
				device.SuspiciousProcessName = message.SuspiciousProcessName;
				device.ActivityScore = device.CalculateActivityScore(SchemeACoverageThreshold, SchemeBRhythmThreshold, SchemeCSwitchThreshold);
				if (EnableScheme7 && device.WindowTimeline.Count >= 6)
				{
					List<WindowActivityRecord> recent = device.WindowTimeline.TakeLast(6).ToList();
					if (recent.Select((WindowActivityRecord w) => w.WindowTitle).Distinct().Count() <= 2)
					{
						List<double> list = (from v in recent.Skip(1).Select((WindowActivityRecord w, int i) => (w.StartTime - recent[i].StartTime).TotalSeconds)
							where v > 0.0
							select v).ToList();
						if (list.Count >= 3)
						{
							double mean = list.Average();
							double d = list.Select((double v) => (v - mean) * (v - mean)).Average();
							double num3 = ((mean > 0.0) ? (Math.Sqrt(d) / mean) : 1.0);
							device.IsWindowCycling = num3 < WindowCyclingCVThreshold;
						}
					}
					else
					{
						device.IsWindowCycling = false;
					}
				}
				else
				{
					device.IsWindowCycling = false;
				}
				if (EnableScheme4)
				{
					bool wasScriptSuspectedLastHeartbeat = device.WasScriptSuspectedLastHeartbeat;
					device.IsScriptSuspected = device.IsScriptDetected(InjectedInputRatioThreshold, ToggleKeyRatioThreshold, EventIntervalCVThreshold);
					device.WasScriptSuspectedLastHeartbeat = device.IsScriptSuspected;
					if (device.IsScriptSuspected && !wasScriptSuspectedLastHeartbeat && IsClassInSession && !IsInIdleBreakTime(DateTime.Now) && !string.IsNullOrEmpty(GetStudentNumber(device)))
					{
						AdjustScoreAsync(device, -SchemeIDeductPoints, $"脚本检测: 注入输入/功能键/CV 触发 (注入率{device.InjectedInputRatio:F2}, 切换键{device.ToggleKeyRatio:F2}, CV{device.EventIntervalCV:F3})");
					}
				}
				else
				{
					device.IsScriptSuspected = false;
					device.WasScriptSuspectedLastHeartbeat = false;
				}
				if (message.HasSuspiciousProcess && !string.IsNullOrEmpty(message.SuspiciousProcessName))
				{
					bool flag = true;
					if (!string.IsNullOrEmpty(ExtraSuspiciousProcesses))
					{
						ExtraSuspiciousProcesses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
						flag = true;
					}
					if (flag && IsClassInSession && _config.MonitorStudentIdle && (!device.HasViolation || !device.ViolationText.Contains("脚本进程")))
					{
						device.HasViolation = true;
						device.ViolationText = "脚本进程: " + message.SuspiciousProcessName;
						device.ViolationHistory.Add(new ViolationRecord
						{
							Time = DateTime.Now,
							MatchedWord = message.SuspiciousProcessName,
							WindowTitle = device.ForegroundWindow,
							Action = "检测到已知挂机脚本进程"
						});
						AddAttentionEvent(device);
					}
				}
				if (EnableClickFrequencyDetection && IsClassInSession && !IsInIdleBreakTime(DateTime.Now))
				{
					DateTime now3 = DateTime.Now;
					double totalSeconds = (now3 - device.LastClickViolationTime).TotalSeconds;
					bool flag2 = device.MouseClickCount20Sec >= ClickFrequency20SecThreshold || device.PeakClicksPerSecond >= PeakClicksPerSecondThreshold || device.MouseClickCount5Sec >= ClickFrequency5SecThreshold;
					int clickFrequencyWarningBufferSeconds = ClickFrequencyWarningBufferSeconds;
					if (clickFrequencyWarningBufferSeconds <= 0)
					{
						if (flag2 && totalSeconds >= 120.0)
						{
							device.LastClickViolationTime = now3;
							device.HasClickWarning = false;
							device.HasViolation = true;
							device.ViolationText = "点击频率异常";
							string matchedWord = ((device.PeakClicksPerSecond >= PeakClicksPerSecondThreshold) ? $"{device.PeakClicksPerSecond}次/秒" : ((device.MouseClickCount5Sec >= ClickFrequency5SecThreshold) ? $"{device.MouseClickCount5Sec}次/5秒" : $"{device.MouseClickCount20Sec}次/20秒"));
							device.ViolationHistory.Add(new ViolationRecord
							{
								Time = now3,
								MatchedWord = matchedWord,
								WindowTitle = device.ForegroundWindow,
								Action = "鼠标点击频率异常检测"
							});
							AddAttentionEvent(device);
							AdjustScoreAsync(device, -2, "鼠标点击频率异常");
							device.MouseClickCount20Sec = 0;
							device.MouseClickCount5Sec = 0;
							device.PeakClicksPerSecond = 0;
						}
						else if (!flag2 && device.HasViolation && device.ViolationText.Contains("点击频率异常"))
						{
							device.HasViolation = false;
							device.ViolationText = string.Empty;
						}
					}
					else if (device.HasClickWarning)
					{
						double totalSeconds2 = (now3 - device.LastClickWarningTime).TotalSeconds;
						if (totalSeconds2 < (double)clickFrequencyWarningBufferSeconds)
						{
							device.HasViolation = true;
							int value2 = Math.Max(1, clickFrequencyWarningBufferSeconds - (int)totalSeconds2);
							device.ViolationText = $"点击频率异常（整改缓冲中，剩{value2}秒）";
						}
						else
						{
							bool num4 = Math.Max(0, device.MouseClickCount5Min - device.ClicksAtWarning) >= ClickFrequency5SecThreshold || device.MouseClickCount5Sec >= ClickFrequency5SecThreshold;
							device.HasClickWarning = false;
							if (num4)
							{
								if (totalSeconds >= 120.0)
								{
									device.LastClickViolationTime = now3;
									device.HasViolation = true;
									device.ViolationText = $"点击频率异常（警告{clickFrequencyWarningBufferSeconds}秒后仍狂点）";
									string matchedWord2 = ((device.PeakClicksPerSecond >= PeakClicksPerSecondThreshold) ? $"{device.PeakClicksPerSecond}次/秒" : ((device.MouseClickCount5Sec >= ClickFrequency5SecThreshold) ? $"{device.MouseClickCount5Sec}次/5秒" : $"{device.MouseClickCount20Sec}次/20秒"));
									device.ViolationHistory.Add(new ViolationRecord
									{
										Time = now3,
										MatchedWord = matchedWord2,
										WindowTitle = device.ForegroundWindow,
										Action = $"鼠标点击频率异常检测（警告{clickFrequencyWarningBufferSeconds}秒后未改正）"
									});
									AddAttentionEvent(device);
									AdjustScoreAsync(device, -2, "鼠标点击频率异常");
									device.MouseClickCount20Sec = 0;
									device.MouseClickCount5Sec = 0;
									device.PeakClicksPerSecond = 0;
								}
							}
							else
							{
								if (device.HasViolation && device.ViolationText.Contains("点击频率异常"))
								{
									device.HasViolation = false;
									device.ViolationText = string.Empty;
								}
								_auditService.Log("鼠标点击恢复", device.DisplayName ?? device.MachineName, $"学生在{clickFrequencyWarningBufferSeconds}秒整改期内已停止异常点击，解除预警");
							}
						}
					}
					else if (flag2)
					{
						if (totalSeconds >= 120.0)
						{
							device.HasClickWarning = true;
							device.LastClickWarningTime = now3;
							device.ClicksAtWarning = device.MouseClickCount5Min;
							device.HasViolation = true;
							device.ViolationText = $"点击频率异常（已发送预警，{clickFrequencyWarningBufferSeconds}秒整改期）";
							int dismissDelay = Math.Clamp(clickFrequencyWarningBufferSeconds, 4, 10);
							NoticeMessage message2 = new NoticeMessage
							{
								Title = "⚠ 操作提醒",
								Content = $"检测到你的鼠标点击过于频繁，请专心听讲！若{clickFrequencyWarningBufferSeconds}秒内持续异常将扣除积分。",
								ClientId = "teacher-server",
								TargetClientIds = new List<string> { device.ClientId },
								DismissDelay = dismissDelay
							};
							_tcpServer.SendToClientAsync(device.ClientId, message2);
							_auditService.Log("鼠标点击预警", device.DisplayName ?? device.MachineName, $"检测到鼠标点击异常，已推送{clickFrequencyWarningBufferSeconds}秒限期整改提醒");
						}
						else
						{
							device.HasViolation = true;
							device.ViolationText = "点击频率异常（冷却中）";
						}
					}
					else if (device.HasViolation && device.ViolationText.Contains("点击频率异常"))
					{
						device.HasViolation = false;
						device.ViolationText = string.Empty;
					}
				}
				if (EnableScheme9 && !string.IsNullOrEmpty(device.ForegroundProcessName))
				{
					string fgName = Path.GetFileNameWithoutExtension(device.ForegroundProcessName);
					if (!string.IsNullOrEmpty(IdleOnlyApps))
					{
						string[] source = (from a in IdleOnlyApps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
							select Path.GetFileNameWithoutExtension(a)).ToArray();
						device.IdleSeconds = (source.Any((string a) => fgName.Equals(a, StringComparison.OrdinalIgnoreCase)) ? 310 : 0);
					}
					if (!string.IsNullOrEmpty(IdleExcludeApps) && (from e in IdleExcludeApps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
						select Path.GetFileNameWithoutExtension(e)).ToArray().Any((string e) => fgName.Equals(e, StringComparison.OrdinalIgnoreCase)))
					{
						device.IdleSeconds = 0;
					}
				}
				if (!string.IsNullOrEmpty(ProcessBlacklistText) && !string.IsNullOrEmpty(device.ForegroundProcessName))
				{
					string fgName2 = Path.GetFileNameWithoutExtension(device.ForegroundProcessName);
					if ((from b in ProcessBlacklistText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
						select Path.GetFileNameWithoutExtension(b)).ToArray().Any((string b) => fgName2.Equals(b, StringComparison.OrdinalIgnoreCase)) && (!device.HasViolation || !device.ViolationText.Contains("黑名单应用")))
					{
						device.HasViolation = true;
						device.ViolationText = "黑名单应用: " + device.ForegroundProcessName;
						device.ViolationHistory.Add(new ViolationRecord
						{
							Time = DateTime.Now,
							MatchedWord = device.ForegroundProcessName,
							WindowTitle = device.ForegroundWindow,
							Action = "黑名单应用检测"
						});
						AddAttentionEvent(device);
					}
				}
				if (!IsClassInSession)
				{
					if (device.IsVirtual)
					{
						device.FinalStatus = DeviceFinalStatus.Absent;
					}
					else if (device.Status == ClientStatus.Offline)
					{
						device.FinalStatus = DeviceFinalStatus.Offline;
					}
					else
					{
						device.FinalStatus = DeviceFinalStatus.Active;
					}
				}
				else
				{
					device.FinalStatus = ComputeFinalStatus(device);
				}
				bool flag3 = ActiveQuizzes.Any((ActiveQuizItem q) => q.IsActive && q.IsExamMode && (q.TargetClientIds == null || q.TargetClientIds.Count == 0 || q.TargetClientIds.Contains(device.ClientId)));
				bool flag4 = IsInIdleBreakTime(DateTime.Now);
				if (flag3 || flag4)
				{
					string studentNumber2 = GetStudentNumber(device);
					if (!string.IsNullOrEmpty(studentNumber2))
					{
						StudentScoreRecord orCreate2 = _scoreRegistry.GetOrCreate(studentNumber2, device.StudentName);
						orCreate2.IdleContinuousStartTime = DateTime.MinValue;
						orCreate2.LastIdleScoreDeductTime = DateTime.MinValue;
						orCreate2.HasSentIdleWarning = false;
					}
				}
				if (IsClassInSession && IsStrictClassroomMode && _config.MonitorStudentIdle && !IsBroadcasting && !flag3 && !flag4 && device.Status != ClientStatus.Locked && device.Status != ClientStatus.BlackScreen && !device.IsOnLeave)
				{
					string studentNumber3 = GetStudentNumber(device);
					if (!string.IsNullOrEmpty(studentNumber3))
					{
						StudentScoreRecord orCreate3 = _scoreRegistry.GetOrCreate(studentNumber3, device.StudentName);
						DateTime now4 = DateTime.Now;
						if (device.IsIdleLikeStatus)
						{
							if (!PauseIdlePenaltyWhileScriptSuspected || !device.IsScriptSuspected)
							{
								if (orCreate3.IdleContinuousStartTime == DateTime.MinValue)
								{
									orCreate3.IdleContinuousStartTime = now4;
									orCreate3.LastIdleScoreDeductTime = DateTime.MinValue;
									orCreate3.HasSentIdleWarning = false;
								}
								orCreate3.IdleTotalSeconds += Math.Min(device.IdleSeconds, 30);
								orCreate3.ContinuousActiveStartTime = DateTime.MinValue;
								int val = (int)(now4 - orCreate3.IdleContinuousStartTime).TotalSeconds;
								orCreate3.IdleMaxContinuousSeconds = Math.Max(orCreate3.IdleMaxContinuousSeconds, val);
								TimeSpan timeSpan = now4 - orCreate3.IdleContinuousStartTime;
								if (timeSpan < TimeSpan.Zero || timeSpan > TimeSpan.FromHours(8.0))
								{
									orCreate3.IdleContinuousStartTime = now4;
									orCreate3.LastIdleScoreDeductTime = DateTime.MinValue;
									orCreate3.HasSentIdleWarning = false;
									timeSpan = TimeSpan.Zero;
								}
								int num5 = Math.Max(60, IdlePenaltyDelayMinutes * 60);
								int num6 = Math.Max(1, IdlePenaltyPoints);
								int num7 = Math.Max(60, IdlePenaltyIntervalMinutes * 60);
								if (IsClassInSession && !IsBroadcasting && !device.IsVirtual && device.Status != ClientStatus.Offline && !orCreate3.HasSentIdleWarning)
								{
									bool flag5 = false;
									string content = string.Empty;
									if (orCreate3.LastIdleScoreDeductTime == DateTime.MinValue)
									{
										if (timeSpan.TotalSeconds >= (double)Math.Max(30, num5 - 30))
										{
											flag5 = true;
											content = $"检测到您已连续 {num5 / 60} 分钟未操作电脑，请轻按任意键或移动鼠标；30秒后若仍无操作将扣除 {num6} 分！";
										}
									}
									else if ((now4 - orCreate3.LastIdleScoreDeductTime).TotalSeconds >= (double)Math.Max(30, num7 - 30))
									{
										flag5 = true;
										content = $"检测到您已持续 {(int)timeSpan.TotalMinutes + 1} 分钟未操作电脑，请轻按任意键或移动鼠标；30秒后若仍无操作将再次追加扣除 {num6} 分！";
									}
									if (flag5)
									{
										orCreate3.HasSentIdleWarning = true;
										device.LastIdleNotifyTime = now4;
										NoticeMessage message3 = new NoticeMessage
										{
											Title = "空闲提醒",
											Content = content,
											ClientId = "teacher-server",
											TargetClientIds = new List<string> { device.ClientId },
											DismissDelay = 30
										};
										_tcpServer.SendToClientAsync(device.ClientId, message3);
									}
								}
								int value3 = (int)timeSpan.TotalMinutes;
								if (timeSpan.TotalSeconds >= (double)num5)
								{
									if (orCreate3.LastIdleScoreDeductTime == DateTime.MinValue)
									{
										orCreate3.LastIdleScoreDeductTime = now4;
										orCreate3.HasSentIdleWarning = false;
										AdjustScoreAsync(device, -num6, $"连续空闲 {value3} 分钟");
										orCreate3.AttentionEventCount++;
									}
									else if ((now4 - orCreate3.LastIdleScoreDeductTime).TotalSeconds >= (double)num7)
									{
										orCreate3.LastIdleScoreDeductTime = now4;
										orCreate3.HasSentIdleWarning = false;
										AdjustScoreAsync(device, -num6, $"持续空闲 {value3} 分钟");
										orCreate3.AttentionEventCount++;
									}
								}
							}
						}
						else
						{
							orCreate3.IdleContinuousStartTime = DateTime.MinValue;
							orCreate3.LastIdleScoreDeductTime = DateTime.MinValue;
							orCreate3.HasSentIdleWarning = false;
							if (device.IsRewardEligibleStatus)
							{
								if (orCreate3.ContinuousActiveStartTime == DateTime.MinValue)
								{
									orCreate3.ContinuousActiveStartTime = now4;
								}
								int num8 = Math.Max(1, ActiveRewardMinutes);
								int delta = Math.Max(1, ActiveRewardPoints);
								if ((now4 - orCreate3.ContinuousActiveStartTime).TotalMinutes >= (double)num8 && orCreate3.ClassroomScore < 100)
								{
									orCreate3.ContinuousActiveStartTime = now4;
									AdjustScoreAsync(device, delta, $"连续活跃 {num8} 分钟");
								}
							}
							else
							{
								orCreate3.ContinuousActiveStartTime = DateTime.MinValue;
							}
						}
					}
				}
				if (IsClassInSession && IsStrictClassroomMode && _config.MonitorStudentIdle && !IsBroadcasting && !flag4 && device.IsIdle && !device.IsVirtual && device.Status != ClientStatus.Offline && device.IdleSeconds >= 60 && (DateTime.Now - device.LastIdleNotifyTime).TotalMinutes >= 5.0)
				{
					string studentNumber4 = GetStudentNumber(device);
					StudentScoreRecord studentScoreRecord = ((!string.IsNullOrEmpty(studentNumber4)) ? _scoreRegistry.GetOrCreate(studentNumber4, device.StudentName) : null);
					if (studentScoreRecord == null || !studentScoreRecord.HasSentIdleWarning)
					{
						device.LastIdleNotifyTime = DateTime.Now;
						NoticeMessage message4 = new NoticeMessage
						{
							Title = "空闲提醒",
							Content = "检测到您已空闲（" + device.IdleDisplayText + "），请保持活跃状态。",
							ClientId = "teacher-server",
							TargetClientIds = new List<string> { device.ClientId },
							DismissDelay = 10
						};
						_tcpServer.SendToClientAsync(device.ClientId, message4);
					}
				}
			}
		});
	}

	private void AddAttentionEvent(DeviceInfo device)
	{
		string studentNumber = GetStudentNumber(device);
		if (!string.IsNullOrEmpty(studentNumber))
		{
			_scoreRegistry.GetOrCreate(studentNumber, device.StudentName).AttentionEventCount++;
		}
	}

	private async Task AdjustScoreAsync(DeviceInfo device, int delta, string reason)
	{
		string sn = ((!string.IsNullOrEmpty(device.RegistryStudentNumber)) ? device.RegistryStudentNumber : device.StudentId);
		if (string.IsNullOrEmpty(sn))
		{
			return;
		}
		StudentScoreRecord record = _scoreRegistry.GetOrCreate(sn, device.StudentName);
		int classroomScore = record.ClassroomScore;
		if (delta != 0)
		{
			int num = (record.ClassroomScore = Math.Clamp(classroomScore + delta, 0, 100));
			if (device.IsVirtual && IsAbsentScoreReason(reason) && delta < 0)
			{
				MergeOrAddAbsentScoreHistory(record, num - classroomScore, num);
			}
			else
			{
				ScoreChangeRecord scoreChangeRecord = new ScoreChangeRecord
				{
					Time = DateTime.Now,
					Delta = delta,
					ScoreAfter = num,
					Reason = reason
				};
				record.ScoreHistory.Add(scoreChangeRecord);
				if (delta < 0 && !device.IsVirtual)
				{
					TryCaptureViolationEvidence(device, sn, reason, scoreChangeRecord);
				}
			}
		}
		SyncScoreToDevices(sn, record);
		_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
		if (device.IsVirtual)
		{
			return;
		}
		try
		{
			bool notifyUi = _config.NotifyStudentScore;
			List<ScoreHistoryEntry> historyEntries = (from h in record.ScoreHistory
				orderby h.Time
				select new ScoreHistoryEntry
				{
					Time = h.Time,
					Delta = h.Delta,
					ScoreAfter = h.ScoreAfter,
					Reason = h.Reason
				}).ToList();
			foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => !d.IsVirtual && GetStudentNumber(d) == sn))
			{
				ScoreUpdateMessage message = new ScoreUpdateMessage
				{
					ClientId = "teacher-server",
					CurrentScore = record.ClassroomScore,
					Delta = (notifyUi ? delta : 0),
					Reason = (notifyUi ? reason : string.Empty),
					History = historyEntries
				};
				await _tcpServer.SendToClientAsync(item.ClientId, message);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送积分更新失败: " + device.StudentName, ex);
		}
	}

	private static bool IsAbsentScoreReason(string? reason)
	{
		if (string.IsNullOrWhiteSpace(reason))
		{
			return false;
		}
		string text = reason.Trim();
		if (!(text == "缺席") && !text.StartsWith("缺席 ×") && !text.StartsWith("缺席×"))
		{
			return text.StartsWith("缺席*");
		}
		return true;
	}

	private static int ParseAbsentReasonCount(string? reason)
	{
		if (string.IsNullOrWhiteSpace(reason))
		{
			return 1;
		}
		string text = reason.Trim();
		if (text == "缺席")
		{
			return 1;
		}
		int num = text.IndexOfAny(new char[4] { '×', '*', 'x', 'X' });
		if (num >= 0 && num + 1 < text.Length)
		{
			string text2 = text;
			int num2 = num + 1;
			if (int.TryParse(text2.Substring(num2, text2.Length - num2).Trim(), out var result) && result > 0)
			{
				return result;
			}
		}
		return 1;
	}

	private static bool MergeOrAddAbsentScoreHistory(StudentScoreRecord record, int actualDelta, int newScore)
	{
		ScoreChangeRecord scoreChangeRecord = record.ScoreHistory.FirstOrDefault((ScoreChangeRecord h) => h.Delta <= 0 && IsAbsentScoreReason(h.Reason));
		if (scoreChangeRecord != null)
		{
			int value = ParseAbsentReasonCount(scoreChangeRecord.Reason) + 1;
			scoreChangeRecord.Delta += actualDelta;
			scoreChangeRecord.ScoreAfter = newScore;
			scoreChangeRecord.Time = DateTime.Now;
			scoreChangeRecord.Reason = $"缺席 ×{value}";
			return false;
		}
		record.ScoreHistory.Add(new ScoreChangeRecord
		{
			Time = DateTime.Now,
			Delta = actualDelta,
			ScoreAfter = newScore,
			Reason = "缺席"
		});
		return true;
	}

	private async Task DeductAbsentScoreAsync(AttendanceStudentInfo s, StudentScoreRecord record, int delta, string reason)
	{
		string studentNumber = s.StudentNumber;
		if (string.IsNullOrEmpty(studentNumber))
		{
			return;
		}
		int classroomScore = record.ClassroomScore;
		if (delta != 0)
		{
			int num = (record.ClassroomScore = Math.Clamp(classroomScore + delta, 0, 100));
			if (IsAbsentScoreReason(reason) && delta < 0)
			{
				if (MergeOrAddAbsentScoreHistory(record, num - classroomScore, num))
				{
					record.AttentionEventCount++;
				}
			}
			else
			{
				record.ScoreHistory.Add(new ScoreChangeRecord
				{
					Time = DateTime.Now,
					Delta = delta,
					ScoreAfter = num,
					Reason = reason
				});
				record.AttentionEventCount++;
			}
		}
		SyncScoreToDevices(studentNumber, record);
		if (s.Device != null)
		{
			s.Device.ClassroomScore = record.ClassroomScore;
		}
		_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
		SimpleLogger.Info($"[缺席扣分] 花名册缺席学生 {s.StudentName} ({studentNumber}) 扣除 {delta} 分，当前剩余 {record.ClassroomScore} 分");
	}

	private void TryCaptureViolationEvidence(DeviceInfo device, string sn, string reason, ScoreChangeRecord historyItem)
	{
		try
		{
			int count = _violationSnapshotQuota.AddOrUpdate(sn, 1, (string _, int old) => old + 1);
			if (count > 3)
			{
				SimpleLogger.Info("[违纪留痕] 学生 " + sn + " 本堂课留痕已达上限 3 次，跳过抓拍");
				return;
			}
			SimpleLogger.Info($"[违纪留痕] 触发学生 {sn} 留痕取证 ({count}/3), 原因: {reason}");
			System.Windows.Application.Current?.Dispatcher?.InvokeAsync((Func<Task>)async delegate
			{
				_ = 1;
				try
				{
					BitmapSource screenThumbnail = device.ScreenThumbnail;
					if (screenThumbnail == null)
					{
						SimpleLogger.Warn($"[违纪留痕] 学生 {sn} ({device.StudentName}) 内存中暂无缩略图");
					}
					else
					{
						JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
						{
							QualityLevel = 65
						};
						jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(screenThumbnail));
						using MemoryStream ms = new MemoryStream();
						jpegBitmapEncoder.Save(ms);
						string image_base = Convert.ToBase64String(ms.ToArray());
						string class_name = ((!string.IsNullOrEmpty(device.ClassName)) ? device.ClassName : SelectedAttendanceClass);
						string date = DateTime.Now.ToString("yyyy-MM-dd");
						string content = System.Text.Json.JsonSerializer.Serialize(new
						{
							class_name = class_name,
							student_number = sn,
							date = date,
							reason = reason,
							image_base64 = image_base
						});
						using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, StudentApiBase + "/violation_evidence");
						req.Content = new StringContent(content, Encoding.UTF8, "application/json");
						HttpResponseMessage httpResponseMessage = await _httpClient.SendAsync(req);
						if (httpResponseMessage.IsSuccessStatusCode)
						{
							using JsonDocument jsonDocument = JsonDocument.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
							if (jsonDocument.RootElement.TryGetProperty("url", out var value))
							{
								historyItem.EvidenceUrl = value.GetString();
								SimpleLogger.Info($"[违纪留痕] 学生 {sn} 缩略图取证成功 ({count}/3): {historyItem.EvidenceUrl}");
								_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
							}
						}
						else
						{
							SimpleLogger.Warn($"[违纪留痕] 上传返回失败: {httpResponseMessage.StatusCode}");
						}
					}
				}
				catch (Exception ex2)
				{
					SimpleLogger.Warn("[违纪留痕] 抓拍上传异常: " + ex2.Message);
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[违纪留痕] 配额检查异常: " + ex.Message);
		}
	}

	private static string GetStudentNumber(DeviceInfo device)
	{
		if (string.IsNullOrEmpty(device.RegistryStudentNumber))
		{
			return device.StudentId;
		}
		return device.RegistryStudentNumber;
	}

	private DeviceFinalStatus ComputeFinalStatus(DeviceInfo device)
	{
		if (device.IsVirtual)
		{
			return DeviceFinalStatus.Absent;
		}
		if (device.Status == ClientStatus.Offline)
		{
			return DeviceFinalStatus.Offline;
		}
		if (device.IsScriptSuspected)
		{
			return DeviceFinalStatus.ScriptHangSuspected;
		}
		if (device.ClickPositionStdDev >= 0.0 && device.ClickPositionStdDev < 20.0 && device.MouseClickCount5Min >= 10)
		{
			return DeviceFinalStatus.AutoClickSuspected;
		}
		if (device.EventIntervalStdDev >= 0.0 && device.EventIntervalStdDev < 50.0 && device.MouseClickCount5Min + device.KeyPressCount5Min >= 20)
		{
			return DeviceFinalStatus.ScriptOperationSuspected;
		}
		if (device.ActiveKeyCount > 0 && device.ActiveKeyCount < 3 && device.KeyPressCount5Min > 20)
		{
			return DeviceFinalStatus.ScriptKeySuspected;
		}
		if (device.IsScreenFreezeIdle)
		{
			return DeviceFinalStatus.ScreenFrozen;
		}
		if (device.IsWindowCycling)
		{
			return DeviceFinalStatus.WindowCycling;
		}
		if (device.IsWindowStaleIdle)
		{
			return DeviceFinalStatus.ReadingWithoutMouse;
		}
		bool num = EnableScheme1 && device.IsSchemeATriggered(SchemeAMouseRangeThreshold);
		bool flag = EnableScheme2 && device.IsSchemeBTriggered(SchemeBFewKeysThreshold, SchemeBSameKeyRatio, SchemeBLongHoldMs, SchemeBFewKeysCombineMouse, SchemeBFewKeysMouseThreshold);
		bool flag2 = EnableScheme3 && device.IsSchemeCTriggered(SchemeCSwitchMinThreshold);
		bool flag3 = num || flag || flag2;
		if (device.IdleSeconds < 60 && device.ActivityScore >= 30)
		{
			if (flag3)
			{
				return DeviceFinalStatus.HangSuspected;
			}
			return DeviceFinalStatus.Active;
		}
		if (device.IdleSeconds >= 300)
		{
			return DeviceFinalStatus.Away;
		}
		if (device.IdleSeconds >= 60 && device.MouseClickCount5Min < 5 && device.KeyPressCount5Min < 10)
		{
			return DeviceFinalStatus.HangSuspected;
		}
		if (device.ActivityScore < 15)
		{
			return DeviceFinalStatus.HangSuspected;
		}
		if (device.IdleSeconds >= 60)
		{
			return DeviceFinalStatus.Idle;
		}
		if (flag3)
		{
			return DeviceFinalStatus.HangSuspected;
		}
		return DeviceFinalStatus.Active;
	}

	private void SyncScoreToDevices(string studentNumber, StudentScoreRecord record)
	{
		foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => GetStudentNumber(d) == studentNumber))
		{
			item.ClassroomScore = record.ClassroomScore;
		}
	}

	private ScoreUpdateMessage BuildScoreSyncMessage(StudentScoreRecord record)
	{
		return new ScoreUpdateMessage
		{
			ClientId = "teacher-server",
			CurrentScore = record.ClassroomScore,
			Delta = 0,
			Reason = "",
			History = (from h in record.ScoreHistory
				orderby h.Time
				select new ScoreHistoryEntry
				{
					Time = h.Time,
					Delta = h.Delta,
					ScoreAfter = h.ScoreAfter,
					Reason = h.Reason
				}).ToList()
		};
	}

	public (DateTime IdleContinuousStart, DateTime LastIdleDeduct, DateTime SchemeILastDeduct) GetDeviceScoreTimers(DeviceInfo device)
	{
		string studentNumber = GetStudentNumber(device);
		if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
		{
			return (IdleContinuousStart: record.IdleContinuousStartTime, LastIdleDeduct: record.LastIdleScoreDeductTime, SchemeILastDeduct: record.SchemeILastDeductTime);
		}
		return (IdleContinuousStart: DateTime.MinValue, LastIdleDeduct: DateTime.MinValue, SchemeILastDeduct: DateTime.MinValue);
	}

	public DateTime GetLastForbiddenWordDeductTime(DeviceInfo device)
	{
		string studentNumber = GetStudentNumber(device);
		if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
		{
			return record.LastForbiddenWordScoreDeductTime;
		}
		return DateTime.MinValue;
	}

	public List<ScoreChangeRecord> GetScoreHistory(DeviceInfo device)
	{
		string studentNumber = GetStudentNumber(device);
		if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
		{
			return record.ScoreHistory;
		}
		return new List<ScoreChangeRecord>();
	}

	private void OnMessageReceived(string clientId, BaseMessage message)
	{
		switch (message.Type)
		{
		case CommandType.ScreenCaptureResponse:
			if (message is ScreenCaptureResponse screenCaptureResponse)
			{
				SimpleLogger.Debug($"[Screenshot] 收到学生截图响应 clientId={clientId}, imageSize={screenCaptureResponse.ImageData?.Length ?? 0}");
				HandleScreenCapture(clientId, screenCaptureResponse);
			}
			break;
		case CommandType.HandRaise:
			if (message is HandRaiseMessage message7)
			{
				HandleHandRaise(clientId, message7);
			}
			break;
		case CommandType.FileSubmit:
			if (message is FileSubmitMessage message6)
			{
				HandleFileSubmit(clientId, message6);
			}
			break;
		case CommandType.FileSubmitStart:
			if (message is FileSubmitStartMessage message5)
			{
				HandleFileSubmitStart(clientId, message5);
			}
			break;
		case CommandType.FileSubmitChunk:
			if (message is FileSubmitChunkMessage chunk)
			{
				HandleFileSubmitChunk(clientId, chunk);
			}
			break;
		case CommandType.FileChunkAck:
			if (message is FileChunkAckMessage fileChunkAckMessage)
			{
				DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
				SimpleLogger.Info($"文件分块确认: {deviceInfo?.StudentName ?? clientId}, TransferId={fileChunkAckMessage.TransferId}, Success={fileChunkAckMessage.Success}");
			}
			break;
		case CommandType.ChatMessage:
			if (message is ChatMessageModel chat)
			{
				HandleChatMessage(clientId, chat);
			}
			break;
		case CommandType.PrivateChatMessage:
			if (message is PrivateChatMessage message3)
			{
				HandlePrivateChat(clientId, message3);
			}
			break;
		case CommandType.PerformanceReport:
			if (message is PerformanceReportMessage report)
			{
				HandlePerformanceReport(clientId, report);
			}
			break;
		case CommandType.ForbiddenWordViolation:
			if (message is ForbiddenWordViolationMessage violation)
			{
				HandleForbiddenWordViolation(clientId, violation);
			}
			break;
		case CommandType.GroupAssign:
			if (message is GroupJoinRequestMessage request3)
			{
				HandleGroupJoinRequest(clientId, request3);
			}
			break;
		case CommandType.BehaviorLog:
			if (message is BehaviorLogMessage log)
			{
				HandleBehaviorLog(clientId, log);
			}
			break;
		case CommandType.BroadcastQualityRequest:
			if (message is BroadcastQualityRequestMessage request2)
			{
				HandleBroadcastQualityRequest(clientId, request2);
			}
			break;
		case CommandType.ScreenBroadcastKeyframeRequest:
			if (IsBroadcasting)
			{
				string text2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.StudentName ?? clientId;
				DateTime utcNow = DateTime.UtcNow;
				if ((utcNow - _lastRemoteKeyframeRequestTime).TotalMilliseconds >= 4000.0)
				{
					_lastRemoteKeyframeRequestTime = utcNow;
					SimpleLogger.Debug("[广播] 收到学生 " + text2 + " 丢包关键帧自愈请求，已触发发送关键帧 (I-Frame)");
					_broadcastService.ForceKeyframe();
				}
				else
				{
					SimpleLogger.Debug("[广播] 收到学生 " + text2 + " 丢包自愈请求，4秒内已响应过，防抖忽略");
				}
			}
			break;
		case CommandType.ScreenBroadcastTcpFallbackRequest:
			if (message is ScreenBroadcastTcpFallbackRequestMessage screenBroadcastTcpFallbackRequestMessage)
			{
				string text = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.StudentName ?? clientId;
				if (screenBroadcastTcpFallbackRequestMessage.Enable)
				{
					SimpleLogger.Warn($"[广播] 收到学生 {text} 切换 TCP 单播推流请求 (原因: {screenBroadcastTcpFallbackRequestMessage.Reason})");
					_broadcastService.AddTcpFallbackClient(clientId);
				}
				else
				{
					SimpleLogger.Debug("[广播] 收到学生 " + text + " 关闭 TCP 单播推流请求");
					_broadcastService.RemoveTcpFallbackClient(clientId);
				}
			}
			break;
		case CommandType.BroadcastStatusQuery:
			HandleBroadcastStatusQuery(clientId);
			break;
		case CommandType.ClassStatusQuery:
			HandleClassStatusQuery(clientId);
			break;
		case CommandType.OpenAppAck:
		{
			if (!(message is OpenAppAckMessage openAppAckMessage))
			{
				break;
			}
			DeviceInfo deviceInfo4 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo4 != null)
			{
				if (string.IsNullOrEmpty(openAppAckMessage.StudentName))
				{
					openAppAckMessage.StudentName = deviceInfo4.StudentName;
				}
				if (string.IsNullOrEmpty(openAppAckMessage.MachineName))
				{
					openAppAckMessage.MachineName = deviceInfo4.MachineName;
				}
				if (string.IsNullOrEmpty(openAppAckMessage.IpAddress))
				{
					openAppAckMessage.IpAddress = deviceInfo4.IpAddress;
				}
			}
			SimpleLogger.Info($"[远程程序] 收到打开程序反馈: {openAppAckMessage.StudentName} ({openAppAckMessage.IpAddress}) 结果={openAppAckMessage.Success}, 信息={openAppAckMessage.Message}");
			this.OnOpenAppAckReceived?.Invoke(openAppAckMessage);
			break;
		}
		case CommandType.CloseAppAck:
		{
			if (!(message is CloseAppAckMessage closeAppAckMessage))
			{
				break;
			}
			DeviceInfo deviceInfo2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo2 != null)
			{
				if (string.IsNullOrEmpty(closeAppAckMessage.StudentName))
				{
					closeAppAckMessage.StudentName = deviceInfo2.StudentName;
				}
				if (string.IsNullOrEmpty(closeAppAckMessage.MachineName))
				{
					closeAppAckMessage.MachineName = deviceInfo2.MachineName;
				}
				if (string.IsNullOrEmpty(closeAppAckMessage.IpAddress))
				{
					closeAppAckMessage.IpAddress = deviceInfo2.IpAddress;
				}
			}
			SimpleLogger.Info($"[远程程序] 收到关闭程序反馈: {closeAppAckMessage.StudentName} ({closeAppAckMessage.IpAddress}) 结果={closeAppAckMessage.Success}, 信息={closeAppAckMessage.Message}");
			this.OnCloseAppAckReceived?.Invoke(closeAppAckMessage);
			break;
		}
		case CommandType.StudentIdReport:
			if (message is StudentIdReportMessage message2)
			{
				HandleStudentIdReport(clientId, message2);
			}
			break;
		case CommandType.RollCallCollectSubmit:
		{
			RollCallCollectSubmitMessage submitMsg = message as RollCallCollectSubmitMessage;
			if (submitMsg == null || ActiveRollCallWindow == null)
			{
				break;
			}
			System.Windows.Application.Current.Dispatcher.Invoke(delegate
			{
				DeviceInfo deviceInfo5 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
				if (deviceInfo5 != null)
				{
					ActiveRollCallWindow.HandleStudentSubmit(deviceInfo5.RegistryStudentNumber, deviceInfo5.StudentName, clientId, submitMsg.RollCallNumber);
				}
			});
			break;
		}
		case CommandType.IdleChallengeResponse:
			if (message is IdleChallengeResponseMessage response2)
			{
				HandleIdleChallengeResponse(clientId, response2);
			}
			break;
		case CommandType.AttentionCheckResponse:
			if (message is AttentionCheckResponseMessage response)
			{
				HandleAttentionCheckResponse(clientId, response);
			}
			break;
		case CommandType.DebugLog:
			if (message is DebugLogMessage msg6)
			{
				HandleStudentDebugLog(clientId, msg6);
			}
			break;
		case CommandType.BroadcastDisplayMode:
			if (message is BroadcastDisplayModeMessage broadcastDisplayModeMessage)
			{
				SimpleLogger.Debug($"学生 {clientId} 请求显示模式 {broadcastDisplayModeMessage.DisplayMode}（已忽略，仅教师端可变更）");
			}
			break;
		case CommandType.DiagnosticResponse:
			if (message is DiagnosticResponseMessage resp)
			{
				HandleDiagnosticResponse(clientId, resp);
			}
			break;
		case CommandType.NetworkGatewayControl:
		{
			if (!(message is NetworkGatewayControlMessage networkGatewayControlMessage))
			{
				break;
			}
			DeviceInfo deviceInfo3 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo3 != null && networkGatewayControlMessage.Disabled)
			{
				if (deviceInfo3.IsNetworkDisabled)
				{
					deviceInfo3.SavedGateways = networkGatewayControlMessage.BackupRecords;
					SimpleLogger.Info($"[断网管控] 收到学生 {deviceInfo3.StudentName} ({clientId}) 确认断网并上报备份，共 {networkGatewayControlMessage.BackupRecords?.Count ?? 0} 条记录");
				}
				else
				{
					SimpleLogger.Warn($"[断网管控] 学生 {deviceInfo3.StudentName} ({clientId}) 处于断网状态但教师端未管控。正在强制下发恢复指令。");
					NetworkGatewayControlMessage message4 = new NetworkGatewayControlMessage
					{
						Disabled = false,
						TargetClientIds = new List<string> { clientId },
						ClientId = "teacher-server",
						BackupRecords = networkGatewayControlMessage.BackupRecords
					};
					_tcpServer.SendToClientAsync(clientId, message4);
				}
			}
			break;
		}
		case CommandType.LeaveRequest:
			if (message is LeaveRequestMessage request)
			{
				HandleLeaveRequest(clientId, request);
			}
			break;
		case CommandType.P2PChunkMap:
			if (message is P2PChunkMapMessage msg5)
			{
				HandleP2PChunkMap(clientId, msg5);
			}
			break;
		case CommandType.P2PChunkComplete:
			if (message is P2PChunkCompleteMessage msg4)
			{
				HandleP2PChunkComplete(clientId, msg4);
			}
			break;
		case CommandType.P2PTransferReport:
			if (message is P2PTransferReportMessage msg3)
			{
				HandleP2PTransferReport(clientId, msg3);
			}
			break;
		case CommandType.QueryStudentHistoryScore:
			if (message is QueryStudentHistoryScoreMessage qMsg)
			{
				HandleQueryStudentHistoryScoreAsync(clientId, qMsg);
			}
			break;
		case CommandType.QuizSubmissionCheck:
			if (message is QuizSubmissionCheckMessage checkMsg)
			{
				HandleQuizSubmissionCheck(clientId, checkMsg);
			}
			break;
		case CommandType.QuizProgressReport:
			if (message is QuizProgressReportMessage msg2)
			{
				HandleQuizProgressReport(clientId, msg2);
			}
			break;
		case CommandType.QuizFinalResult:
			if (message is QuizFinalResultMessage msg)
			{
				HandleQuizFinalResult(clientId, msg);
			}
			break;
		}
	}

	private void HandleQuizSubmissionCheck(string clientId, QuizSubmissionCheckMessage checkMsg)
	{
		if (checkMsg == null)
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			QuizSubmissionItem quizSubmissionItem = QuizSubmissions.FirstOrDefault((QuizSubmissionItem s) => (s.ClientId == clientId || (!string.IsNullOrEmpty(checkMsg.StudentId) && s.StudentId == checkMsg.StudentId)) && (string.IsNullOrEmpty(checkMsg.QuizId) || s.QuizId == checkMsg.QuizId));
			int verifiedScore;
			bool isFinished;
			bool flag = TryGetVerifiedStudentQuizScore(checkMsg.QuizId, clientId, checkMsg.StudentId, checkMsg.MachineName, out verifiedScore, out isFinished);
			int num = (flag ? verifiedScore : checkMsg.Score);
			ActiveQuizItem activeQuizItem = ActiveQuizzes.FirstOrDefault((ActiveQuizItem q) => q.QuizId == checkMsg.QuizId);
			bool flag2 = (activeQuizItem?.AutoApproveEnabled ?? false) && flag && verifiedScore >= activeQuizItem.AutoApproveScoreThreshold;
			QuizSubmissionStatus status = (flag2 ? QuizSubmissionStatus.Approved : QuizSubmissionStatus.Pending);
			QuizSubmissionItem quizSubmissionItem2;
			if (quizSubmissionItem != null)
			{
				quizSubmissionItem2 = quizSubmissionItem;
				quizSubmissionItem2.ClientId = clientId;
				quizSubmissionItem2.Status = status;
				quizSubmissionItem2.IsAutoApproved = flag2;
				quizSubmissionItem2.IsSelected = false;
				quizSubmissionItem2.SubmitTime = DateTime.Now;
				if (!string.IsNullOrWhiteSpace(checkMsg.StudentName))
				{
					quizSubmissionItem2.StudentName = checkMsg.StudentName;
				}
				if (!string.IsNullOrWhiteSpace(checkMsg.WindowTitle))
				{
					quizSubmissionItem2.WindowTitle = checkMsg.WindowTitle;
				}
				if (!string.IsNullOrWhiteSpace(checkMsg.MachineName))
				{
					quizSubmissionItem2.MachineName = checkMsg.MachineName;
				}
				quizSubmissionItem2.RejectReason = string.Empty;
				quizSubmissionItem2.Score = num;
				if (checkMsg.SnapshotJpeg != null && checkMsg.SnapshotJpeg.Length != 0)
				{
					quizSubmissionItem2.SnapshotJpeg = checkMsg.SnapshotJpeg;
				}
				int num2 = QuizSubmissions.IndexOf(quizSubmissionItem);
				if (num2 > 0)
				{
					QuizSubmissions.Move(num2, 0);
				}
				else if (num2 == 0)
				{
					QuizSubmissions[0] = quizSubmissionItem2;
				}
			}
			else
			{
				quizSubmissionItem2 = new QuizSubmissionItem
				{
					ClientId = clientId,
					StudentId = checkMsg.StudentId,
					StudentName = (string.IsNullOrWhiteSpace(checkMsg.StudentName) ? "未知学生" : checkMsg.StudentName),
					MachineName = checkMsg.MachineName,
					QuizId = checkMsg.QuizId,
					WindowTitle = (string.IsNullOrWhiteSpace(checkMsg.WindowTitle) ? "随堂练习/考试" : checkMsg.WindowTitle),
					SubmitTime = ((checkMsg.SubmitTime == default(DateTime)) ? DateTime.Now : checkMsg.SubmitTime),
					Status = status,
					IsAutoApproved = flag2,
					Score = num,
					SnapshotJpeg = checkMsg.SnapshotJpeg
				};
				QuizSubmissions.Insert(0, quizSubmissionItem2);
			}
			if (flag2)
			{
				ApproveQuizCheckAsync(quizSubmissionItem2, "approve_normal", isAuto: true);
				StatusText = $"学生「{quizSubmissionItem2.StudentName}」经看板核验达标({verifiedScore}≥{activeQuizItem?.AutoApproveScoreThreshold}分)，已自动放行";
				SimpleLogger.Info($"[交卷检查] 学生 {checkMsg.StudentName} ({clientId}) 经看板核验达标 ({verifiedScore}>={activeQuizItem?.AutoApproveScoreThreshold}, finished={isFinished})，触发自动放行");
			}
			else
			{
				StatusText = "收到学生「" + checkMsg.StudentName + "」的交卷检查申请" + ((num >= 0) ? $" (得分: {num}分)" : "");
				SimpleLogger.Info($"[交卷检查] 收到学生 {checkMsg.StudentName} ({clientId}) 交卷检查申请 [{checkMsg.QuizId}]，看板记录={flag}，得分={num}");
			}
			SaveQuizSubmissionsToFile();
		});
	}

	private async Task HandleQueryStudentHistoryScoreAsync(string clientId, QueryStudentHistoryScoreMessage qMsg)
	{
		try
		{
			DeviceInfo dev = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string actualSn = ((!string.IsNullOrEmpty(dev?.RegistryStudentNumber)) ? dev.RegistryStudentNumber : ((!string.IsNullOrEmpty(dev?.StudentId)) ? dev.StudentId : qMsg.StudentNumber));
			string currentCourse = (string.IsNullOrWhiteSpace(CourseName) ? "当前课程" : CourseName);
			StudentHistoryScoreResponseMessage response = new StudentHistoryScoreResponseMessage
			{
				StudentNumber = actualSn,
				StudentName = (dev?.StudentName ?? string.Empty),
				CurrentCourseName = currentCourse,
				Success = true
			};
			if (!string.IsNullOrEmpty(actualSn) && _scoreRegistry.TryGet(actualSn, out StudentScoreRecord record) && record != null)
			{
				List<string> details = (from h in record.ScoreHistory
					orderby h.Time descending
					select $"{h.Time:HH:mm:ss}  {((h.Delta >= 0) ? "+" : "")}{h.Delta}分  {h.Reason}  (变动后:{h.ScoreAfter}分)").ToList();
				response.Records.Add(new StudentScoreHistoryRecordItem
				{
					CourseName = currentCourse,
					Week = "今日实时课堂",
					RecordDate = DateTime.Now.ToString("yyyy-MM-dd"),
					Period = currentCourse,
					ClassName = (dev?.ClassName ?? string.Empty),
					Score = record.ClassroomScore,
					AttendanceStatus = "正常",
					HomeworkStatus = "进行中",
					Details = details
				});
			}
			string value = ((!string.IsNullOrWhiteSpace(_config.LicenseApiUrl)) ? _config.LicenseApiUrl.TrimEnd('/') : ("http://" + ServerHostConfigHelper.GetEffectiveServerHost()));
			try
			{
				using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(3.0));
				string value2 = ((!string.IsNullOrWhiteSpace(TeacherId)) ? ("&teacher_id=" + Uri.EscapeDataString(TeacherId)) : ((!string.IsNullOrWhiteSpace(_config.TeacherId)) ? ("&teacher_id=" + Uri.EscapeDataString(_config.TeacherId)) : ""));
				int value3 = Math.Max(30, qMsg.Weeks);
				string requestUri = $"{value}/studentInfo/class_records/student?student_number={Uri.EscapeDataString(actualSn)}&limit={value3}{value2}";
				HttpResponseMessage httpResponseMessage = await _httpClient.GetAsync(requestUri, cts.Token);
				if (httpResponseMessage.IsSuccessStatusCode && JObject.Parse(await httpResponseMessage.Content.ReadAsStringAsync())["records"] is JArray jArray)
				{
					foreach (JToken item in jArray)
					{
						string week = ((string?)item["week"]) ?? string.Empty;
						string text = ((string?)item["updated_at"]) ?? string.Empty;
						if (text.Length >= 10)
						{
							text = text.Substring(0, 10);
						}
						int score = ((int?)item["score"]) ?? 100;
						string className = ((string?)item["class_name"]) ?? string.Empty;
						string text2 = ((string?)item["course_name"]) ?? string.Empty;
						if (string.IsNullOrWhiteSpace(text2))
						{
							text2 = currentCourse;
						}
						string text3 = ((string?)item["detail"]) ?? string.Empty;
						List<string> list = new List<string>();
						string attendanceStatus = "正常";
						string homeworkStatus = "已结束";
						if (!string.IsNullOrEmpty(text3))
						{
							try
							{
								JObject jObject = JObject.Parse(text3);
								attendanceStatus = ((string?)jObject["attendance_status"]) ?? "正常";
								homeworkStatus = ((string?)jObject["homework_status"]) ?? "已结束";
								if (jObject["violations"] is JArray jArray2)
								{
									foreach (JToken item2 in jArray2)
									{
										list.Add(item2.ToString());
									}
								}
							}
							catch
							{
								list.Add(text3);
							}
						}
						response.Records.Add(new StudentScoreHistoryRecordItem
						{
							CourseName = text2,
							Week = week,
							RecordDate = text,
							Period = text2,
							ClassName = className,
							Score = score,
							AttendanceStatus = attendanceStatus,
							HomeworkStatus = homeworkStatus,
							Details = list
						});
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[历史得分] 从 LocalServer 查询历史记录失败 (可降级): " + ex.Message);
			}
			await _tcpServer.SendToClientAsync(clientId, response);
			SimpleLogger.Info($"[历史得分] 已向学生 {dev?.StudentName ?? actualSn} ({clientId}) 回传历史得分记录 {response.Records.Count} 条");
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("[历史得分] 处理学生查询历史得分异常: " + ex2.Message, ex2);
		}
	}

	private void HandleStudentDebugLog(string clientId, DebugLogMessage msg)
	{
		if (!IsDebugMode)
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string value = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.StudentName ?? clientId;
			string item = $"[{msg.Timestamp:HH:mm:ss.fff}][{value}][{msg.Level}][{msg.Source}] {msg.Content}";
			StudentDebugLogs.Insert(0, item);
			if (StudentDebugLogs.Count > 500)
			{
				StudentDebugLogs.RemoveAt(StudentDebugLogs.Count - 1);
			}
		});
	}

	private void HandleIdleChallengeResponse(string clientId, IdleChallengeResponseMessage response)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				if (response.TimedOut)
				{
					deviceInfo.ChallengeResult = "超时";
					SimpleLogger.Warn($"验证码超时: {deviceInfo.StudentName}({clientId})");
				}
				else if (response.Answer == deviceInfo.PendingChallengeAnswer)
				{
					deviceInfo.ChallengeResult = "正确";
					SimpleLogger.Info($"验证码正确: {deviceInfo.StudentName}({clientId})");
				}
				else
				{
					deviceInfo.ChallengeResult = "错误";
					SimpleLogger.Warn($"验证码错误: {deviceInfo.StudentName}({clientId}) 答案={response.Answer} 期望={deviceInfo.PendingChallengeAnswer}");
				}
			}
		});
	}

	private void HandleScreenCapture(string clientId, ScreenCaptureResponse response)
	{
		if (string.IsNullOrEmpty(response.ImageData))
		{
			SimpleLogger.Warn("[Screenshot] ImageData为空 clientId=" + clientId);
			return;
		}
		Task.Run(delegate
		{
			try
			{
				byte[] imageBytes = Convert.FromBase64String(response.ImageData);
				BitmapImage bitmap = new BitmapImage();
				using (MemoryStream streamSource = new MemoryStream(imageBytes))
				{
					bitmap.BeginInit();
					bitmap.CacheOption = BitmapCacheOption.OnLoad;
					bitmap.StreamSource = streamSource;
					bitmap.EndInit();
					bitmap.Freeze();
				}
				string hash = null;
				if (EnableScheme8)
				{
					hash = Convert.ToHexString(MD5.HashData(imageBytes));
				}
				System.Windows.Application.Current?.Dispatcher.InvokeAsync(delegate
				{
					DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId) ?? ((!string.IsNullOrEmpty(response.ClientId)) ? Devices.FirstOrDefault((DeviceInfo d) => d.StudentId == response.ClientId || d.RegistryStudentNumber == response.ClientId) : null);
					if (deviceInfo == null)
					{
						SimpleLogger.Warn($"[Screenshot] 设备未找到 clientId={clientId}, responseId={response.ClientId}, Devices中共{Devices.Count}台");
					}
					else
					{
						deviceInfo.ScreenThumbnail = bitmap;
						deviceInfo.LastScreenCapture = response.CaptureTime;
						SimpleLogger.Debug($"[Screenshot] 已更新 {deviceInfo.StudentName}({clientId}) 缩略图, {imageBytes.Length} bytes");
						if (EnableScheme8 && hash != null)
						{
							if (hash == deviceInfo.LastThumbnailHash)
							{
								deviceInfo.ConsecutiveSameFrames++;
								if (deviceInfo.FreezeStartTime == DateTime.MinValue)
								{
									deviceInfo.FreezeStartTime = DateTime.UtcNow;
								}
								deviceInfo.ScreenFrozenSeconds = (int)(DateTime.UtcNow - deviceInfo.FreezeStartTime).TotalSeconds;
							}
							else
							{
								deviceInfo.LastThumbnailHash = hash;
								deviceInfo.ConsecutiveSameFrames = 0;
								deviceInfo.ScreenFrozenSeconds = 0;
								deviceInfo.FreezeStartTime = DateTime.MinValue;
							}
							deviceInfo.IsScreenFreezeIdle = deviceInfo.ScreenFrozenSeconds >= ScreenFreezeThresholdSeconds;
						}
						else
						{
							deviceInfo.ScreenFrozenSeconds = 0;
							deviceInfo.IsScreenFreezeIdle = false;
						}
					}
				});
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("解析屏幕截图失败: " + clientId, ex);
			}
		});
	}

	private void HandleHandRaise(string clientId, HandRaiseMessage message)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				deviceInfo.IsHandRaised = true;
				deviceInfo.HandRaiseQuestion = message.Question;
				string displayName = deviceInfo.DisplayName;
				HandRaiseNotices.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {displayName}: {message.Question}");
				HandRaiseRecord item = new HandRaiseRecord
				{
					ClientId = deviceInfo.ClientId,
					MachineName = deviceInfo.MachineName,
					StudentName = deviceInfo.StudentName,
					StudentId = deviceInfo.StudentId,
					DisplayName = displayName,
					Question = message.Question,
					RaiseTime = DateTime.Now,
					IsHandled = false
				};
				HandRaiseHistory.Insert(0, item);
				while (HandRaiseHistory.Count > 200)
				{
					HandRaiseHistory.RemoveAt(HandRaiseHistory.Count - 1);
				}
				_auditService.Log("电子举手", deviceInfo.MachineName, displayName + ": " + message.Question);
				string text = (deviceInfo.HasCustomName ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : deviceInfo.MachineName);
				AddNotification("\ud83d\ude4b " + text + " 举手", message.Question, NotificationPriority.High, null, null, "hand");
				NotifyHandRaisedChanged();
			}
		});
	}

	public async Task ClearHandRaiseAsync(DeviceInfo device)
	{
		device.IsHandRaised = false;
		device.HandRaiseQuestion = string.Empty;
		try
		{
			await _tcpServer.SendToClientAsync(device.ClientId, new HandRaiseAckMessage
			{
				Acknowledged = true,
				ClientId = "teacher-server"
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("发送清除学生 " + device.ClientId + " 举手状态 Ack 失败: " + ex.Message);
		}
		foreach (HandRaiseRecord item in HandRaiseHistory.Where((HandRaiseRecord r) => r.ClientId == device.ClientId && !r.IsHandled))
		{
			item.IsHandled = true;
			item.HandledTime = DateTime.Now;
		}
		NotifyHandRaisedChanged();
	}

	[RelayCommand]
	private async Task ClearStudentHandRaiseAsync(DeviceInfo device)
	{
		if (device != null)
		{
			await ClearHandRaiseAsync(device);
		}
	}

	public void ClearViolation(DeviceInfo device)
	{
		if (device != null)
		{
			device.HasViolation = false;
			device.ViolationText = string.Empty;
			device.LastViolationKey = string.Empty;
			device.ViolationHistory.Clear();
			_auditService?.Log("清除违纪", device.DisplayName, "清除当前违纪状态及历史记录");
			SimpleLogger.Info("[违纪管理] 已清除 " + device.DisplayName + " 的违纪状态及历史流水");
		}
	}

	public void MarkDeviceViolation(DeviceInfo device, string violationType, string contextSource = "机位图标记")
	{
		if (device != null)
		{
			ViolationRecord item = new ViolationRecord
			{
				Time = DateTime.Now,
				MatchedWord = violationType,
				WindowTitle = contextSource,
				Action = "登记违纪"
			};
			device.ViolationHistory.Add(item);
			device.HasViolation = true;
			device.ViolationText = violationType;
			_auditService?.Log("登记违纪", device.DisplayName, "类型: " + violationType + ", 来源: " + contextSource);
			StatusText = "已标记 " + device.DisplayName + "：" + violationType;
			SimpleLogger.Info($"[违纪标记] {device.DisplayName} 被标记违纪: {violationType} ({contextSource})");
		}
	}

	private bool IsHomeworkCollectionActive(string collectionId)
	{
		if (_homeworkSubmissionDeadline > DateTime.Now && !string.IsNullOrEmpty(_homeworkCollectionId))
		{
			return string.Equals(collectionId, _homeworkCollectionId, StringComparison.Ordinal);
		}
		return false;
	}

	private void SendFileSubmitAck(string clientId, bool success, string msgText, string transferId = "", string fileName = "")
	{
		_tcpServer.SendToClientAsync(clientId, new FileSubmitAckMessage
		{
			Success = success,
			Message = msgText,
			TransferId = transferId,
			FileName = fileName,
			ClientId = "teacher-server"
		});
	}

	private (string FilePath, string DisplayName) ResolveHomeworkTargetPath(string clientId, string studentId, string studentName, string hostName, string ipAddress, string fileName, bool isFolderItem, string relativePath)
	{
		string text = HomeworkSavePath;
		if (!Directory.Exists(text))
		{
			Directory.CreateDirectory(text);
		}
		string text2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.ClassName;
		if (string.IsNullOrEmpty(text2))
		{
			text2 = AttendanceStudents.FirstOrDefault((AttendanceStudentInfo a) => (!string.IsNullOrEmpty(studentId) && a.StudentNumber == studentId) || (!string.IsNullOrEmpty(studentName) && a.StudentName == studentName))?.ClassName;
		}
		if (!string.IsNullOrEmpty(text2) && LoadedClasses.Count > 1)
		{
			string path = string.Join("_", text2.Split(Path.GetInvalidFileNameChars()));
			string text3 = Path.Combine(text, path);
			if (!Directory.Exists(text3))
			{
				Directory.CreateDirectory(text3);
			}
			text = text3;
		}
		string text4 = string.Join("_", (HomeworkNamingMode switch
		{
			"HostNameStudentName" => string.IsNullOrEmpty(hostName) ? studentName : (string.IsNullOrEmpty(studentName) ? hostName : (hostName + "-" + studentName)), 
			"HostName" => string.IsNullOrEmpty(hostName) ? studentName : hostName, 
			"IpAddress" => string.IsNullOrEmpty(ipAddress) ? studentName : ipAddress, 
			_ => studentName, 
		}).Split(Path.GetInvalidFileNameChars()));
		if (string.IsNullOrWhiteSpace(text4))
		{
			text4 = clientId;
		}
		string text5 = Path.GetFileName(fileName);
		if (string.IsNullOrWhiteSpace(text5))
		{
			text5 = "homework.bin";
		}
		string text6;
		if (HomeworkCollectMode == "SingleFile" && !isFolderItem)
		{
			string extension = Path.GetExtension(text5);
			text6 = Path.Combine(text, text4 + extension);
		}
		else
		{
			string text7 = Path.Combine(text, text4);
			if (!Directory.Exists(text7))
			{
				Directory.CreateDirectory(text7);
			}
			if (isFolderItem && !string.IsNullOrEmpty(relativePath))
			{
				string path2 = string.Join("_", relativePath.Split(Path.GetInvalidPathChars()));
				string fullPath = Path.GetFullPath(Path.Combine(text7, path2));
				string value = Path.GetFullPath(text7) + Path.DirectorySeparatorChar;
				text6 = (fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? fullPath : Path.Combine(text7, text5));
				string directoryName = Path.GetDirectoryName(text6);
				if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
			}
			else
			{
				text6 = Path.Combine(text7, text5);
			}
		}
		return (FilePath: text6, DisplayName: text4);
	}

	private void CompleteHomeworkSubmission(string clientId, string displayName, string fileName, long fileSize, string transferId)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string value = ((fileSize >= 1048576) ? $"{(double)fileSize / 1024.0 / 1024.0:F1}MB" : $"{fileSize / 1024}KB");
			CollectedFiles.Add($"{displayName} - {fileName} ({value})");
			_auditService.Log("收到作业", displayName, fileName);
			HomeworkSubmissionInfo homeworkSubmissionInfo = HomeworkSubmissions.FirstOrDefault((HomeworkSubmissionInfo s) => s.ClientId == clientId);
			if (homeworkSubmissionInfo != null)
			{
				homeworkSubmissionInfo.HasSubmitted = true;
				homeworkSubmissionInfo.FileCount++;
				homeworkSubmissionInfo.TotalSize += fileSize;
				homeworkSubmissionInfo.LastSubmitTime = DateTime.Now;
				OnPropertyChanged("HomeworkSubmissions");
			}
			int value2 = HomeworkSubmissions.Count((HomeworkSubmissionInfo s) => s.HasSubmitted);
			StatusText = $"收到作业: {displayName} - {fileName} ({value2}/{HomeworkSubmissions.Count})";
		});
		SendFileSubmitAck(clientId, success: true, "作业提交成功", transferId, fileName);
	}

	private void HandleFileSubmit(string clientId, FileSubmitMessage message)
	{
		try
		{
			if (!IsHomeworkCollectionActive(message.CollectionId))
			{
				SendFileSubmitAck(clientId, success: false, "当前作业收集已结束或已被新作业覆盖", message.TransferId, message.FileName);
			}
			else if (HomeworkMaxFileSizeMB > 0 && message.FileSize > (long)HomeworkMaxFileSizeMB * 1024L * 1024)
			{
				SendFileSubmitAck(clientId, success: false, $"文件大小超过教师端限制（{HomeworkMaxFileSizeMB} MB）", message.TransferId, message.FileName);
			}
			else
			{
				(string FilePath, string DisplayName) tuple = ResolveHomeworkTargetPath(clientId, message.StudentId, message.StudentName, message.HostName, message.IpAddress, message.FileName, message.IsFolderItem, message.RelativePath);
				string item = tuple.FilePath;
				string item2 = tuple.DisplayName;
				byte[] bytes = Convert.FromBase64String(message.FileData);
				File.WriteAllBytes(item, bytes);
				CompleteHomeworkSubmission(clientId, item2, message.FileName, message.FileSize, message.TransferId);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("保存作业文件失败: " + clientId, ex);
			SendFileSubmitAck(clientId, success: false, "保存失败: " + ex.Message, message.TransferId, message.FileName);
		}
	}

	private void HandleFileSubmitStart(string clientId, FileSubmitStartMessage message)
	{
		string text = null;
		FileStream fileStream = null;
		try
		{
			if (!IsHomeworkCollectionActive(message.CollectionId))
			{
				SendFileSubmitAck(clientId, success: false, "当前作业收集已结束或已被新作业覆盖", message.TransferId, message.FileName);
				return;
			}
			if (string.IsNullOrWhiteSpace(message.TransferId) || message.FileSize <= 0 || message.TotalChunks <= 0 || message.ChunkSize <= 0 || message.ChunkSize > 5242880)
			{
				SendFileSubmitAck(clientId, success: false, "无效的分块上传参数", message.TransferId, message.FileName);
				return;
			}
			int num = (int)Math.Ceiling((double)message.FileSize / (double)message.ChunkSize);
			if (message.TotalChunks != num)
			{
				SendFileSubmitAck(clientId, success: false, "分块数量校验失败", message.TransferId, message.FileName);
				return;
			}
			if (HomeworkMaxFileSizeMB > 0 && message.FileSize > (long)HomeworkMaxFileSizeMB * 1024L * 1024)
			{
				SendFileSubmitAck(clientId, success: false, $"文件大小超过教师端限制（{HomeworkMaxFileSizeMB} MB）", message.TransferId, message.FileName);
				return;
			}
			(string FilePath, string DisplayName) tuple = ResolveHomeworkTargetPath(clientId, message.StudentId, message.StudentName, message.HostName, message.IpAddress, message.FileName, message.IsFolderItem, message.RelativePath);
			string item = tuple.FilePath;
			string item2 = tuple.DisplayName;
			string text2 = string.Join("_", message.TransferId.Split(Path.GetInvalidFileNameChars()));
			text = item + "." + text2 + ".tmp";
			fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None, 262144, useAsync: false);
			fileStream.SetLength(message.FileSize);
			HomeworkUploadSession value = new HomeworkUploadSession
			{
				ClientId = clientId,
				TransferId = message.TransferId,
				DisplayName = item2,
				FileName = message.FileName,
				FileSize = message.FileSize,
				TotalChunks = message.TotalChunks,
				ChunkSize = message.ChunkSize,
				FinalPath = item,
				TempPath = text,
				Stream = fileStream
			};
			string key = clientId + ":" + message.TransferId;
			if (_activeHomeworkUploads.TryRemove(key, out HomeworkUploadSession value2))
			{
				DisposeHomeworkSession(value2, deleteTemp: true);
			}
			_activeHomeworkUploads[key] = value;
			SimpleLogger.Info($"[作业分块] 开始接收: {item2} - {message.FileName} ({(double)message.FileSize / 1024.0 / 1024.0:F1}MB, {message.TotalChunks} 块)");
		}
		catch (Exception ex)
		{
			try
			{
				fileStream?.Dispose();
			}
			catch
			{
			}
			if (!string.IsNullOrEmpty(text))
			{
				try
				{
					if (File.Exists(text))
					{
						File.Delete(text);
					}
				}
				catch
				{
				}
			}
			SimpleLogger.Error("初始化作业分块接收失败: " + clientId, ex);
			SendFileSubmitAck(clientId, success: false, "保存失败: " + ex.Message, message.TransferId, message.FileName);
		}
	}

	private void HandleFileSubmitChunk(string clientId, FileSubmitChunkMessage chunk)
	{
		string key = clientId + ":" + chunk.TransferId;
		if (!_activeHomeworkUploads.TryGetValue(key, out HomeworkUploadSession value))
		{
			return;
		}
		HomeworkUploadSession value2;
		try
		{
			bool flag = false;
			lock (value.SyncLock)
			{
				if (value.IsCompleted)
				{
					return;
				}
				byte[] rawPayload = chunk.RawPayload;
				if (rawPayload == null || rawPayload.Length == 0 || chunk.ChunkIndex < 0 || chunk.ChunkIndex >= value.TotalChunks || chunk.TotalChunks != value.TotalChunks)
				{
					throw new InvalidOperationException("收到无效的作业分块数据");
				}
				long num = (long)chunk.ChunkIndex * (long)value.ChunkSize;
				if (num + rawPayload.Length > value.FileSize)
				{
					throw new InvalidOperationException("作业分块偏移超出声明的文件大小");
				}
				value.Stream.Seek(num, SeekOrigin.Begin);
				value.Stream.Write(rawPayload, 0, rawPayload.Length);
				value.ReceivedChunks.Add(chunk.ChunkIndex);
				if (value.ReceivedChunks.Count >= value.TotalChunks)
				{
					value.IsCompleted = true;
					flag = true;
				}
			}
			if (flag)
			{
				_activeHomeworkUploads.TryRemove(key, out value2);
				value.Stream.Flush();
				value.Stream.Dispose();
				File.Move(value.TempPath, value.FinalPath, overwrite: true);
				SimpleLogger.Info($"[作业分块] 接收完成: {value.DisplayName} - {value.FileName} ({(double)value.FileSize / 1024.0 / 1024.0:F1}MB)");
				CompleteHomeworkSubmission(clientId, value.DisplayName, value.FileName, value.FileSize, value.TransferId);
			}
		}
		catch (Exception ex)
		{
			_activeHomeworkUploads.TryRemove(key, out value2);
			DisposeHomeworkSession(value, deleteTemp: true);
			SimpleLogger.Error($"写入作业分块失败: {clientId} ({value.FileName})", ex);
			SendFileSubmitAck(clientId, success: false, "保存失败: " + ex.Message, value.TransferId, value.FileName);
		}
	}

	private void CleanupHomeworkUploadsForClient(string clientId)
	{
		string value = clientId + ":";
		foreach (string key in _activeHomeworkUploads.Keys)
		{
			if (key.StartsWith(value, StringComparison.Ordinal) && _activeHomeworkUploads.TryRemove(key, out HomeworkUploadSession value2))
			{
				DisposeHomeworkSession(value2, deleteTemp: true);
			}
		}
	}

	private static void DisposeHomeworkSession(HomeworkUploadSession session, bool deleteTemp)
	{
		lock (session.SyncLock)
		{
			try
			{
				session.Stream.Dispose();
			}
			catch
			{
			}
			if (!deleteTemp)
			{
				return;
			}
			try
			{
				if (File.Exists(session.TempPath))
				{
					File.Delete(session.TempPath);
				}
			}
			catch
			{
			}
		}
	}

	private void HandleChatMessage(string clientId, ChatMessageModel chat)
	{
		_chatHistoryService.Append(chat.SenderName, chat.Content, isTeacher: false);
		System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string text = ((!string.IsNullOrEmpty(chat.SenderName) && !(chat.SenderName == "未设置")) ? chat.SenderName : (deviceInfo?.MachineName ?? chat.SenderName));
			ChatMessages.Add($"[{DateTime.Now:HH:mm:ss}] {text}: {chat.Content}");
			ChatItems.Add(new ChatItem
			{
				SenderName = text,
				SenderClientId = clientId,
				Content = chat.Content,
				ImageData = chat.ImageData,
				Time = DateTime.Now,
				IsTeacher = chat.IsTeacher,
				IsPrivate = false
			});
			if (!IsRightPanelChat || IsPrivateChatMode)
			{
				int unreadBroadcastCount = UnreadBroadcastCount;
				UnreadBroadcastCount = unreadBroadcastCount + 1;
			}
			else
			{
				UnreadBroadcastCount = 0;
			}
			UpdateUnreadProperties();
			this.NewIncomingMessage?.Invoke();
			string text2 = ((deviceInfo != null && deviceInfo.HasCustomName) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : (deviceInfo?.MachineName ?? text));
			AddNotification("\ud83d\udcac " + text2, chat.Content, NotificationPriority.Normal, null, null, "chat");
			UpdateChatSession(clientId, text, deviceInfo?.MachineName ?? string.Empty, chat.Content, isActivelyViewing: true);
		});
		if (!IsClassroomChatMode)
		{
			_tcpServer.BroadcastAsync(chat);
		}
	}

	private void HandlePrivateChat(string clientId, PrivateChatMessage message)
	{
		System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string text = ((!string.IsNullOrEmpty(message.SenderName) && !(message.SenderName == "未设置")) ? message.SenderName : (deviceInfo?.MachineName ?? message.SenderName));
			ChatItem item = new ChatItem
			{
				SenderName = text,
				SenderClientId = clientId,
				Content = message.Content,
				ImageData = message.ImageData,
				Time = DateTime.Now,
				IsTeacher = message.IsTeacher,
				IsPrivate = true,
				TargetClientId = message.TargetClientId
			};
			ChatItems.Add(item);
			bool isActivelyViewing = IsRightPanelChat && IsPrivateChatMode && ChatTargetDevice?.ClientId == clientId;
			this.NewIncomingMessage?.Invoke();
			UpdateChatSession(clientId, text, deviceInfo?.MachineName ?? string.Empty, message.Content, isActivelyViewing);
			UpdateUnreadProperties();
			ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == clientId)?.Messages.Add(item);
			ChatMessages.Add($"[{DateTime.Now:HH:mm:ss}] [私聊] {text}: {message.Content}");
			string capturedClientId = clientId;
			string text2 = ((deviceInfo != null && deviceInfo.HasCustomName) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : (deviceInfo?.MachineName ?? text));
			AddNotification("\ud83d\udcac " + text2 + " 的私聊", message.Content, NotificationPriority.Normal, null, delegate
			{
				ChatSession chatSession = ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == capturedClientId);
				if (chatSession != null)
				{
					OpenSessionCommand.Execute(chatSession);
				}
			}, "chat");
		});
	}

	private void HandleLeaveRequest(string clientId, LeaveRequestMessage request)
	{
		System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string text = ((!string.IsNullOrWhiteSpace(deviceInfo?.DisplayName)) ? deviceInfo.DisplayName : null) ?? ((!string.IsNullOrWhiteSpace(request.StudentName) && request.StudentName != "未设置") ? request.StudentName : null) ?? "未知学生";
			string text2 = request.LeaveType switch
			{
				LeaveType.Restroom => "\ud83d\udebb 上洗手间", 
				LeaveType.AssistTeacher => "\ud83d\udccb 协助老师", 
				LeaveType.TeacherLeave => "\ud83c\udfe5 身体不适", 
				_ => "请假", 
			};
			string text3 = $"{text2}，{request.DurationMinutes}分钟";
			if (!string.IsNullOrWhiteSpace(request.Reason))
			{
				text3 = text3 + "，理由: " + request.Reason;
			}
			ChatItem item = new ChatItem
			{
				SenderName = text,
				SenderClientId = clientId,
				Content = text3,
				Time = DateTime.Now,
				IsTeacher = false,
				IsLeaveRequest = true,
				LeaveRequestId = request.RequestId,
				LeaveTypeText = text2,
				LeaveDurationMinutes = request.DurationMinutes
			};
			ChatItems.Add(item);
			LeaveItems.Insert(0, item);
			_leaveHistoryService.Append(new LeaveRecord
			{
				RequestId = request.RequestId,
				ClientId = clientId,
				SenderName = text,
				Content = text3,
				LeaveTypeText = text2,
				LeaveDurationMinutes = request.DurationMinutes,
				LeaveStatus = string.Empty,
				TimeTicks = DateTime.UtcNow.Ticks
			});
			ChatMessages.Add($"[{DateTime.Now:HH:mm:ss}] [请假] {text}: {text3}");
			string text4 = ((deviceInfo != null && deviceInfo.HasCustomName) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : (deviceInfo?.MachineName ?? text));
			AddNotification("\ud83d\ude4b " + text4 + " 请假申请", text3, NotificationPriority.High, null, delegate
			{
				IsExtPanelOpen = true;
				ExtPanelTab = "leave";
				UnreadLeaveCount = 0;
				this.RequestActivateWindow?.Invoke();
			}, "leave");
			int unreadLeaveCount = UnreadLeaveCount;
			UnreadLeaveCount = unreadLeaveCount + 1;
			RefreshApprovedLeaves();
			_auditService.Log("请假申请", text, text3);
		});
	}

	[RelayCommand]
	private async Task ApproveLeaveAsync(ChatItem item)
	{
		if (item == null || item.LeaveStatus == "Approved")
		{
			return;
		}
		string clientId = item.SenderClientId;
		LeaveResponseMessage message = new LeaveResponseMessage
		{
			ClientId = "teacher-server",
			RequestId = item.LeaveRequestId,
			Approved = true,
			ApprovedMinutes = item.LeaveDurationMinutes
		};
		try
		{
			await _tcpServer.SendToClientAsync(clientId, message);
			item.LeaveStatus = "Approved";
			item.Content += " → ✅";
			DateTime leaveEndTime = DateTime.Now.AddMinutes(item.LeaveDurationMinutes);
			_leaveHistoryService.UpdateStatus(item.LeaveRequestId, "Approved", leaveEndTime.ToUniversalTime().Ticks);
			DeviceInfo device = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (device != null)
			{
				device.IsOnLeave = true;
				device.LeaveEndTime = leaveEndTime;
			}
			string name = item.SenderName;
			_auditService.Log("请假批准", name, $"{item.LeaveTypeText}，{item.LeaveDurationMinutes}分钟");
			StatusText = "已批准 " + name + " 的请假申请";
			UnreadLeaveCount = Math.Max(0, UnreadLeaveCount - 1);
			RefreshApprovedLeaves();
			Task.Delay(TimeSpan.FromMinutes(item.LeaveDurationMinutes)).ContinueWith(delegate
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					if (device != null && device.IsOnLeave && device.LeaveEndTime <= DateTime.Now)
					{
						device.IsOnLeave = false;
						SimpleLogger.Info("学生 " + name + " 请假到期，已自动恢复空闲检测");
					}
				});
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送请假批准失败: " + clientId, ex);
		}
	}

	[RelayCommand]
	private async Task RejectLeaveAsync(ChatItem item)
	{
		if (item == null || item.LeaveStatus == "Rejected")
		{
			return;
		}
		string clientId = item.SenderClientId;
		LeaveResponseMessage message = new LeaveResponseMessage
		{
			ClientId = "teacher-server",
			RequestId = item.LeaveRequestId,
			Approved = false
		};
		try
		{
			await _tcpServer.SendToClientAsync(clientId, message);
			item.LeaveStatus = "Rejected";
			item.Content += " → ❌";
			_leaveHistoryService.UpdateStatus(item.LeaveRequestId, "Rejected", 0L);
			_auditService.Log("请假拒绝", item.SenderName, item.LeaveTypeText);
			StatusText = "已拒绝 " + item.SenderName + " 的请假申请";
			UnreadLeaveCount = Math.Max(0, UnreadLeaveCount - 1);
			RefreshApprovedLeaves();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送请假拒绝失败: " + clientId, ex);
		}
	}

	public void AssignLeaveForStudent(string clientId, string studentName, string leaveTypeText, int durationMinutes, string reason)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke((Func<Task>)async delegate
		{
			string text = "assigned-" + Guid.NewGuid().ToString("N").Substring(0, 12);
			string text2 = $"[教师代假] {leaveTypeText}，{durationMinutes}分钟";
			if (!string.IsNullOrWhiteSpace(reason))
			{
				text2 = text2 + "，理由: " + reason;
			}
			ChatItem item = new ChatItem
			{
				SenderName = studentName,
				SenderClientId = clientId,
				Content = text2,
				Time = DateTime.Now,
				IsTeacher = false,
				IsLeaveRequest = true,
				LeaveRequestId = text,
				LeaveTypeText = leaveTypeText,
				LeaveDurationMinutes = durationMinutes,
				LeaveStatus = "Approved"
			};
			ChatItems.Add(item);
			LeaveItems.Insert(0, item);
			DateTime leaveEndTime = DateTime.Now.AddMinutes(durationMinutes);
			_leaveHistoryService.Append(new LeaveRecord
			{
				RequestId = text,
				ClientId = clientId,
				SenderName = studentName,
				Content = text2,
				LeaveTypeText = leaveTypeText,
				LeaveDurationMinutes = durationMinutes,
				LeaveStatus = "Approved",
				TimeTicks = DateTime.UtcNow.Ticks,
				LeaveEndTimeTicks = leaveEndTime.ToUniversalTime().Ticks
			});
			DeviceInfo device = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (device != null)
			{
				device.IsOnLeave = true;
				device.LeaveEndTime = leaveEndTime;
			}
			if (device != null && !device.IsVirtual && device.Status != ClientStatus.Offline)
			{
				LeaveResponseMessage message = new LeaveResponseMessage
				{
					ClientId = "teacher-server",
					RequestId = text,
					Approved = true,
					ApprovedMinutes = durationMinutes
				};
				try
				{
					await _tcpServer.SendToClientAsync(clientId, message);
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("代请假发送通知失败: " + clientId, ex);
				}
			}
			_auditService.Log("教师代假", studentName, $"{leaveTypeText}，{durationMinutes}分钟");
			StatusText = $"已代 {studentName} 请假 {durationMinutes} 分钟";
			RefreshApprovedLeaves();
			Task.Delay(TimeSpan.FromMinutes(durationMinutes)).ContinueWith(delegate
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					if (device != null && device.IsOnLeave && device.LeaveEndTime <= DateTime.Now)
					{
						device.IsOnLeave = false;
						SimpleLogger.Info("学生 " + studentName + " 请假到期，已自动恢复空闲检测");
					}
				});
			});
		});
	}

	private void RefreshApprovedLeaves()
	{
		ApprovedLeaveItems.Clear();
		foreach (ChatItem item in LeaveItems.Where((ChatItem l) => l.LeaveStatus == "Approved"))
		{
			ApprovedLeaveItems.Add(item);
		}
		OnPropertyChanged("PendingLeaveCount");
		OnPropertyChanged("UnreadAssistTotal");
		OnPropertyChanged("UnreadPrivateAssistTotal");
	}

	private void HandlePerformanceReport(string clientId, PerformanceReportMessage report)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			if (deviceInfo != null)
			{
				deviceInfo.CpuUsage = report.CpuUsage;
				deviceInfo.MemoryUsageMB = report.MemoryUsageMB;
				deviceInfo.NetworkLatencyMs = (int)report.NetworkLatencyMs;
				deviceInfo.HasPerformanceData = true;
				OnPropertyChanged("PerformanceSummary");
				_auditService.Log("性能报告", deviceInfo.MachineName, $"CPU: {report.CpuUsage:F1}%, 内存: {report.MemoryUsageMB:F0}MB, 延迟: {report.NetworkLatencyMs}ms");
				if (report.IsLagging)
				{
					string text = (deviceInfo.HasCustomName ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : deviceInfo.MachineName);
					string text2 = "⚠\ufe0f " + text + " 性能异常";
					string message = $"CPU: {report.CpuUsage:F1}% 内存: {report.MemoryUsageMB:F0}MB";
					AddNotification(text2, message, NotificationPriority.High, text2);
				}
			}
		});
	}

	private void HandleForbiddenWordViolation(string clientId, ForbiddenWordViolationMessage violation)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string text = ((!string.IsNullOrWhiteSpace(deviceInfo?.DisplayName)) ? deviceInfo.DisplayName : null) ?? clientId;
			string key = violation.ViolatingWindowTitle + "|" + violation.MatchedWord;
			if (deviceInfo != null)
			{
				DateTime nowTime = DateTime.Now;
				foreach (string item in (from kv in deviceInfo.ViolationCleanCache
					where (nowTime - kv.Value).TotalSeconds >= 60.0
					select kv.Key).ToList())
				{
					deviceInfo.ViolationCleanCache.Remove(item);
				}
				if (deviceInfo.ViolationCleanCache.TryGetValue(key, out var value) && (nowTime - value).TotalSeconds < 60.0)
				{
					return;
				}
				deviceInfo.ViolationCleanCache[key] = nowTime;
				deviceInfo.HasViolation = true;
				deviceInfo.ViolationText = violation.MatchedWord + ": " + violation.ViolatingWindowTitle;
				deviceInfo.ViolationHistory.Add(new ViolationRecord
				{
					Time = DateTime.Now,
					MatchedWord = violation.MatchedWord,
					WindowTitle = violation.ViolatingWindowTitle,
					Action = violation.ActionTaken
				});
				AddAttentionEvent(deviceInfo);
			}
			_auditService.Log("违禁词触发", text, $"窗口: {violation.ViolatingWindowTitle}, 匹配: {violation.MatchedWord}, 动作: {violation.ActionTaken}");
			if (deviceInfo != null && IsClassInSession)
			{
				deviceInfo.ViolationCountInWindow++;
				DateTime now = DateTime.Now;
				if ((now - deviceInfo.ViolationWindowStart).TotalMinutes >= 5.0)
				{
					deviceInfo.ViolationWindowStart = now;
					deviceInfo.ViolationCountInWindow = 1;
				}
				if (deviceInfo.ViolationCountInWindow >= 5)
				{
					string studentNumber = GetStudentNumber(deviceInfo);
					if (!string.IsNullOrEmpty(studentNumber))
					{
						StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(studentNumber, deviceInfo.StudentName);
						if ((now - orCreate.LastForbiddenWordScoreDeductTime).TotalSeconds >= 300.0)
						{
							orCreate.LastForbiddenWordScoreDeductTime = now;
							string text2 = ((!string.IsNullOrWhiteSpace(violation.MatchedWord)) ? violation.MatchedWord.Trim() : "");
							string reason = ((!string.IsNullOrEmpty(text2)) ? ("违禁词累计触发: " + text2) : "违禁词累计触发");
							AdjustScoreAsync(deviceInfo, -5, reason);
						}
					}
					deviceInfo.ViolationWindowStart = now;
					deviceInfo.ViolationCountInWindow = 0;
				}
			}
			string text3 = ((deviceInfo != null && deviceInfo.HasCustomName) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : (deviceInfo?.MachineName ?? text));
			AddNotification("⚠\ufe0f " + text3 + " 违禁词触发", $"最新: {violation.MatchedWord}（{violation.ViolatingWindowTitle}）", NotificationPriority.Low, "forbidden|" + clientId, null, "alert", clientId);
		});
	}

	private void HandleBehaviorLog(string clientId, BehaviorLogMessage log)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
			string text = ((!string.IsNullOrWhiteSpace(deviceInfo?.DisplayName)) ? deviceInfo.DisplayName : null) ?? ((!string.IsNullOrWhiteSpace(log.StudentName) && log.StudentName != "未设置") ? log.StudentName : null) ?? deviceInfo?.MachineName ?? "未知学生";
			_auditService.Log("[行为] " + log.Action, text, log.Detail);
			string text2 = ((deviceInfo != null && deviceInfo.HasCustomName) ? (deviceInfo.StudentName + " (" + deviceInfo.MachineName + ")") : (deviceInfo?.MachineName ?? text));
			if (log.Severity == "Critical")
			{
				AddNotification("\ud83d\udea8 " + text2 + " " + log.Action, log.Detail, NotificationPriority.High);
			}
			else if (log.Severity == "Warning")
			{
				AddNotification("⚠\ufe0f " + text2 + " " + log.Action, log.Detail);
			}
		});
	}

	private void HandleBroadcastQualityRequest(string clientId, BroadcastQualityRequestMessage request)
	{
		if (!IsBroadcasting)
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string text = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.StudentName ?? clientId;
			int num = Math.Clamp((int)(request.RequestedScale * (double)_broadcastService.BitrateKbps), 1000, 20000);
			BroadcastBitrateKbps = num;
			StatusText = $"学生 {text} 请求调整广播: 码率={num}kbps";
			_auditService.Log("广播参数调整", text, $"码率={num}kbps");
			SimpleLogger.Info($"广播参数已调整: Bitrate={num}kbps (来自 {text})");
			_broadcastService.ForceKeyframe();
		});
	}

	private void HandleBroadcastStatusQuery(string clientId)
	{
		Task.Run(async delegate
		{
			_ = 9;
			try
			{
				bool flag = !IsBroadcasting && IsStudentDemoActive && clientId != CurrentDemoStudentId;
				BroadcastStatusResponseMessage message = new BroadcastStatusResponseMessage
				{
					ClientId = "teacher-server",
					IsBroadcasting = (IsBroadcasting || flag),
					IsStudentDemo = flag,
					PresenterStudentName = (flag ? _currentDemoPresenterName : string.Empty)
				};
				await _tcpServer.SendToClientAsync(clientId, message);
				if (IsBroadcasting)
				{
					if (_lastBroadcastStartSentTimes.TryGetValue(clientId, out var value) && (DateTime.UtcNow - value).TotalSeconds < 3.0)
					{
						SimpleLogger.Debug("[广播] 学生 " + clientId + " 刚刚已接收广播开始指令，跳过状态查询中的重复 Start 下发");
					}
					else
					{
						_lastBroadcastStartSentTimes[clientId] = DateTime.UtcNow;
						if (_broadcastService.NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Unicast)
						{
							string clientIpAddress = _tcpServer.GetClientIpAddress(clientId);
							if (!string.IsNullOrEmpty(clientIpAddress))
							{
								_broadcastService.AddUnicastTargetDirect(clientIpAddress);
							}
						}
						ScreenBroadcastStartMessage message2 = new ScreenBroadcastStartMessage
						{
							ClientId = "teacher-server",
							FrameRate = BroadcastFrameRate,
							Quality = 80,
							BitrateKbps = BroadcastBitrateKbps,
							TargetClientIds = new List<string> { clientId },
							CaptureMode = (int)_broadcastService.CaptureMode,
							MulticastAddress = ((_broadcastService.NetworkMode == ScreenBroadcastSDK.SB_NetworkMode.Multicast) ? _broadcastService.TargetAddress : null),
							MulticastPort = _broadcastService.TargetPort,
							CodecType = "h264",
							EncoderType = (int)_broadcastService.EncoderType,
							EncoderPreset = (int)_broadcastService.EncoderPreset,
							Crf = _broadcastService.Crf,
							KeyframeInterval = _broadcastService.KeyframeInterval,
							NetworkMode = (int)_broadcastService.NetworkMode,
							AllowStudentRecord = AllowStudentBroadcastRecord,
							AllowStudentYield = AllowStudentBroadcastYield,
							AllowStudentWindowAdjust = AllowStudentWindowAdjust
						};
						await _tcpServer.SendToClientAsync(clientId, message2);
						await Task.Delay(400);
						_broadcastService.ForceKeyframe();
						if (IsBroadcastWindowMode)
						{
							await Task.Delay(200);
							await _tcpServer.SendToClientAsync(clientId, BuildBroadcastWindowModeMessage());
						}
						if (_broadcastDisplayMode != BroadcastDisplayMode.Default)
						{
							await Task.Delay(200);
							await _tcpServer.SendToClientAsync(clientId, new BroadcastDisplayModeMessage
							{
								DisplayMode = _broadcastDisplayMode
							});
						}
						await Task.Delay(100);
						await _tcpServer.SendToClientAsync(clientId, new BroadcastFixedSizeMessage
						{
							IsFixedSize = _isBroadcastFixedSize
						});
					}
				}
				else if (IsStudentDemoActive && clientId != CurrentDemoStudentId)
				{
					if (_lastBroadcastStartSentTimes.TryGetValue(clientId, out var value2) && (DateTime.UtcNow - value2).TotalSeconds < 3.0)
					{
						SimpleLogger.Debug("[StudentDemo] 学生 " + clientId + " 刚刚已接收演示收看指令，跳过状态查询中的重复 Start 下发");
					}
					else
					{
						_lastBroadcastStartSentTimes[clientId] = DateTime.UtcNow;
						await _tcpServer.SendToClientAsync(clientId, BuildStudentDemoViewMessage());
						SimpleLogger.Info("[StudentDemo] 已在状态查询中向学生 " + clientId + " 下发演示收看指令");
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("响应广播状态查询失败: " + clientId, ex);
			}
		});
	}

	private void HandleClassStatusQuery(string clientId)
	{
		Task.Run(async delegate
		{
			try
			{
				string text = ((LoadedClasses.Count > 0) ? string.Join(", ", LoadedClasses) : (SelectedAttendanceClass ?? string.Empty));
				ClassStatusResponseMessage message = new ClassStatusResponseMessage
				{
					ClientId = "teacher-server",
					IsInClass = IsClassInSession,
					CourseName = (IsClassInSession ? CourseName : string.Empty),
					ClassName = (IsClassInSession ? text : string.Empty),
					TeacherName = (IsClassInSession ? TeacherName : string.Empty)
				};
				await _tcpServer.SendToClientAsync(clientId, message);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("响应课堂状态查询失败: " + clientId, ex);
			}
		});
	}

	private void RequestStudentAvatar(DeviceInfo device)
	{
		if (device == null)
		{
			return;
		}
		if (string.IsNullOrEmpty(device.StudentId))
		{
			SimpleLogger.Warn($"[头像服务] 请求学生头像被跳过：设备 {device.MachineName} (ClientId: {device.ClientId}) 的学号 (StudentId) 为空");
			return;
		}
		SimpleLogger.Debug($"[头像服务] 触发异步请求学生头像：学号={device.StudentId}，姓名={device.StudentName} (设备: {device.MachineName})");
		Task.Run(async delegate
		{
			try
			{
				BitmapImage img = await _studentPhotoService.GetStudentPhotoAsync(device.StudentId);
				if (img != null)
				{
					SimpleLogger.Debug($"[头像服务] 成功拉取学生 {device.StudentId} ({device.StudentName}) 的头像，开始更新到 UI");
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						device.AvatarImage = img;
					});
				}
				else
				{
					SimpleLogger.Warn($"[头像服务] 拉取学生 {device.StudentId} ({device.StudentName}) 的头像返回了 null");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[头像服务] 异步加载一卡通照片异常 (" + device.StudentId + ")", ex);
			}
		});
	}

	[RelayCommand]
	private void LoginZhxg()
	{
		SimpleLogger.Info("[登录学工] 触发登录命令");
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			ZhxgLoginWindow zhxgLoginWindow = new ZhxgLoginWindow
			{
				Owner = System.Windows.Application.Current.MainWindow
			};
			bool? value = zhxgLoginWindow.ShowDialog();
			SimpleLogger.Info($"[登录学工] 登录窗口已关闭。ShowDialog 返回值: {value}，拦截到的 SessionCookie 是否为空: {string.IsNullOrEmpty(zhxgLoginWindow.SessionCookie)}");
			if (value == true && !string.IsNullOrEmpty(zhxgLoginWindow.SessionCookie))
			{
				SimpleLogger.Info("[登录学工] 拦截到有效的 SessionCookie，准备更新会话凭证并尝试拉取照片");
				_studentPhotoService.UpdateSession(zhxgLoginWindow.SessionCookie);
				IsZhxgLoggedIn = true;
				StatusText = "学工系统登录成功，凭证已就绪";
				SimpleLogger.Info($"[登录学工] 当前是否处于一卡通照片墙模式: {ShowAvatarInsteadOfScreen}，在线设备数量: {Devices.Count}");
				if (ShowAvatarInsteadOfScreen)
				{
					foreach (DeviceInfo device in Devices)
					{
						if (device.AvatarImage == null && !string.IsNullOrEmpty(device.StudentId))
						{
							RequestStudentAvatar(device);
						}
					}
				}
			}
		});
	}

	private void HandleStudentIdReport(string clientId, StudentIdReportMessage message)
	{
		string registryId = message.RegistryStudentId?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(registryId))
		{
			return;
		}
		DeviceInfo device = null;
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			device = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
		});
		if (device == null)
		{
			return;
		}
		if (device.RegistryStudentNumber == registryId && !string.IsNullOrEmpty(device.StudentName) && device.StudentName != "未设置")
		{
			Task.Run(async delegate
			{
				_ = 1;
				try
				{
					NameAssignmentMessage message2 = new NameAssignmentMessage
					{
						ClientId = "teacher-server",
						AssignedName = device.StudentName,
						ClassName = device.ClassName,
						StudentNumber = registryId
					};
					await _tcpServer.SendToClientAsync(clientId, message2);
					SimpleLogger.Info("[学号上报] 学生端 " + clientId + " 已经是最新学号且有姓名，重新下发姓名分配以同步界面: " + device.StudentName);
					if (IsClassInSession && _config.NotifyStudentScore && _scoreRegistry.TryGet(registryId, out StudentScoreRecord record2) && record2 != null)
					{
						await _tcpServer.SendToClientAsync(clientId, BuildScoreSyncMessage(record2));
						SimpleLogger.Info($"[学号上报] 重新同步积分历史到学生端: {device.StudentName}, 当前分数: {record2.ClassroomScore}");
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("重新同步学生端信息/积分历史失败: " + clientId, ex);
				}
			});
			return;
		}
		if (device.RegistryStudentNumber != registryId)
		{
			string studentNumber = GetStudentNumber(device);
			device.RegistryStudentNumber = registryId;
			device.StudentId = registryId;
			device.StudentNumberQueryFailed = false;
			SimpleLogger.Info("学生 " + clientId + " 上报学号变更: " + registryId);
			_auditService.Log("学号上报", device.MachineName, "学号: " + registryId);
			if (!string.IsNullOrEmpty(studentNumber) && !string.Equals(studentNumber, registryId, StringComparison.OrdinalIgnoreCase) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
			{
				StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(registryId, device.StudentName);
				if (orCreate.ScoreHistory.Count == 0 && record.ScoreHistory.Count > 0)
				{
					orCreate.ClassroomScore = record.ClassroomScore;
					orCreate.ScoreHistory = new List<ScoreChangeRecord>(record.ScoreHistory);
					orCreate.AttentionEventCount = record.AttentionEventCount;
					orCreate.IdleMaxContinuousSeconds = record.IdleMaxContinuousSeconds;
					device.ClassroomScore = orCreate.ClassroomScore;
					_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
					SimpleLogger.Info($"[积分迁移] 将占位学号 {studentNumber} 的积分({record.ClassroomScore}分)迁移到真实学号 {registryId}");
				}
			}
		}
		_pendingStudentIdQueries[clientId] = registryId;
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.IsVirtual && d.RegistryStudentNumber == registryId);
			StudentScoreRecord record3;
			if (deviceInfo != null)
			{
				if (_scoreRegistry.TryGet(registryId, out StudentScoreRecord record2) && record2 != null)
				{
					device.ClassroomScore = record2.ClassroomScore;
					if (IsClassInSession && _config.NotifyStudentScore)
					{
						_tcpServer.SendToClientAsync(device.ClientId, BuildScoreSyncMessage(record2));
					}
				}
				Devices.Remove(deviceInfo);
				SimpleLogger.Info("虚拟设备迁移: " + registryId + " → 真实设备 " + clientId);
			}
			else if (_scoreRegistry.TryGet(registryId, out record3) && record3 != null)
			{
				device.ClassroomScore = record3.ClassroomScore;
				if (IsClassInSession && _config.NotifyStudentScore)
				{
					_tcpServer.SendToClientAsync(device.ClientId, BuildScoreSyncMessage(record3));
				}
			}
			OnPropertyChanged("DominantClassName");
		});
		if (device != null)
		{
			RequestStudentAvatar(device);
		}
	}

	private void ProcessPendingStudentIdQueries(object? state)
	{
		if (_pendingStudentIdQueries.IsEmpty)
		{
			return;
		}
		Dictionary<string, string> batch = new Dictionary<string, string>();
		foreach (KeyValuePair<string, string> pendingStudentIdQuery in _pendingStudentIdQueries)
		{
			if (_pendingStudentIdQueries.TryRemove(pendingStudentIdQuery.Key, out string value))
			{
				batch[pendingStudentIdQuery.Key] = value;
			}
		}
		if (batch.Count != 0)
		{
			Task.Run(() => ExecuteBatchQuery(batch));
		}
	}

	private void PeriodicStudentIdRefresh(object? state)
	{
		List<(string ClientId, string StudentNumber)> needRetry = new List<(string, string)>();
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			foreach (DeviceInfo device in Devices)
			{
				if (!string.IsNullOrEmpty(device.RegistryStudentNumber) && (string.IsNullOrEmpty(device.StudentName) || device.StudentName == "未设置" || device.StudentNumberQueryFailed))
				{
					device.StudentNumberQueryFailed = false;
					needRetry.Add((device.ClientId, device.RegistryStudentNumber));
				}
			}
		});
		foreach (var (key, value) in needRetry)
		{
			_pendingStudentIdQueries[key] = value;
		}
		if (needRetry.Count > 0)
		{
			SimpleLogger.Debug($"5分钟刷新：重新加入 {needRetry.Count} 个待查学号");
		}
	}

	[RelayCommand]
	private void RefreshAllStudentIds()
	{
		if (IsRefreshingStudentIds)
		{
			return;
		}
		List<string> targetClientIds = new List<string>();
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			foreach (DeviceInfo device in Devices)
			{
				if (device.Status != ClientStatus.Offline && !device.IsVirtual)
				{
					targetClientIds.Add(device.ClientId);
				}
			}
		});
		if (targetClientIds.Count == 0)
		{
			StatusText = "没有在线学生端可请求学号";
			return;
		}
		StatusText = $"正在向 {targetClientIds.Count} 个学生端请求学号...";
		IsRefreshingStudentIds = true;
		Task.Run(async delegate
		{
			try
			{
				await Task.WhenAll(targetClientIds.Select((string clientId) => _tcpServer.SendToClientAsync(clientId, new StudentIdReportMessage
				{
					ClientId = "teacher-server",
					Token = "__REQUEST_STUDENT_ID__"
				})));
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					StatusText = $"已向 {targetClientIds.Count} 个学生端发送学号请求，等待回报...";
				});
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Exception ex3 = ex2;
				SimpleLogger.Error("请求学生端学号失败", ex3);
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					StatusText = "请求学生端学号失败：" + ex3.Message;
				});
			}
			finally
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(() => IsRefreshingStudentIds = false);
			}
		});
	}

	private async Task ExecuteBatchQuery(Dictionary<string, string> batch)
	{
		try
		{
			List<string> studentNumbers = batch.Values.Distinct().ToList();
			List<StudentQueryResult> list = await BatchQueryStudentNamesAsync(studentNumbers);
			if (list == null)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusText = "学号查询失败：未获取到结果");
				return;
			}
			Dictionary<string, StudentQueryResult> resultMap = list.Where((StudentQueryResult r) => !r.NotFound && !string.IsNullOrEmpty(r.StudentNumber)).ToDictionary((StudentQueryResult r) => r.StudentNumber, (StudentQueryResult r) => r);
			int successCount = 0;
			int failCount = 0;
			List<string> failedNumbers = new List<string>();
			List<Task> tasks = new List<Task>();
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				OnPropertyChanged("DominantClassName");
				foreach (KeyValuePair<string, string> item in batch)
				{
					item.Deconstruct(out var key, out var value);
					string clientId = key;
					string text = value;
					DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
					if (deviceInfo != null)
					{
						if (resultMap.TryGetValue(text, out var value2))
						{
							deviceInfo.StudentName = value2.StudentName;
							deviceInfo.ClassName = value2.ClassName;
							deviceInfo.StudentNumberQueryFailed = false;
							successCount++;
							NameAssignmentMessage message = new NameAssignmentMessage
							{
								ClientId = "teacher-server",
								AssignedName = value2.StudentName,
								ClassName = value2.ClassName,
								StudentNumber = text
							};
							tasks.Add(_tcpServer.SendToClientAsync(clientId, message));
							SimpleLogger.Info($"下发姓名: {value2.StudentName} / {value2.ClassName} → {clientId}");
							_auditService.Log("姓名下发", deviceInfo.MachineName, value2.StudentName + " / " + value2.ClassName);
						}
						else
						{
							deviceInfo.StudentNumberQueryFailed = true;
							failCount++;
							failedNumbers.Add(text);
							SimpleLogger.Warn("学号 " + text + " 未找到，标记不再查询");
						}
					}
				}
				OnPropertyChanged("DominantClassName");
				TryAutoFillAttendanceClassSearch();
			});
			await Task.WhenAll(tasks);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (failCount == 0)
				{
					StatusText = $"✅ 学号查询完成：成功匹配 {successCount} 个";
				}
				else
				{
					StatusText = $"学号查询完成：成功 {successCount} 个，未找到 {failCount} 个";
					StyledMessageBox.ShowToast($"以下 {failCount} 个学号未找到：\n{string.Join("、", failedNumbers)}", 5000);
				}
			});
			System.Windows.Application.Current?.Dispatcher.Invoke(RefreshAttendancePresence);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			SimpleLogger.Error("执行批量学号查询失败", ex3);
			System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusText = "学号查询失败：" + ex3.Message);
		}
		finally
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(() => IsRefreshingStudentIds = false);
		}
	}

	private async Task<List<StudentQueryResult>?> BatchQueryStudentNamesAsync(List<string> studentNumbers)
	{
		_ = 1;
		try
		{
			string requestUri = StudentApiBase + "/students/batch";
			StringContent content = new StringContent(JsonConvert.SerializeObject(new
			{
				student_numbers = studentNumbers
			}), Encoding.UTF8, "application/json");
			HttpResponseMessage obj = await _httpClient.PostAsync(requestUri, content);
			obj.EnsureSuccessStatusCode();
			if (!(JObject.Parse(await obj.Content.ReadAsStringAsync())["students"] is JArray source))
			{
				return null;
			}
			return source.Select((JToken item) => new StudentQueryResult
			{
				StudentNumber = (((string?)item["student_number"]) ?? string.Empty),
				StudentName = (((string?)item["student_name"]) ?? string.Empty),
				ClassName = (((string?)item["class_name"]) ?? string.Empty),
				NotFound = ((bool?)item["not_found"] == true)
			}).ToList();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("批量学号 API 调用失败", ex);
			return null;
		}
	}

	[RelayCommand]
	private async Task SearchClasses()
	{
		if (AttendanceClassSearch.Length < 1)
		{
			return;
		}
		try
		{
			string requestUri = StudentApiBase + "/classes?prefix=" + Uri.EscapeDataString(AttendanceClassSearch);
			if (!(JObject.Parse(await _httpClient.GetStringAsync(requestUri))["classes"] is JArray jArray))
			{
				return;
			}
			HashSet<string> splitClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (JToken item in jArray)
			{
				string text = item?.ToString();
				if (string.IsNullOrWhiteSpace(text))
				{
					continue;
				}
				string[] array = text.Split(new char[4] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
				for (int i = 0; i < array.Length; i++)
				{
					string text2 = array[i].Trim();
					if (!string.IsNullOrEmpty(text2))
					{
						splitClasses.Add(text2);
					}
				}
			}
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				MatchingClasses.Clear();
				SelectedAttendanceClass = string.Empty;
				foreach (string item2 in splitClasses.OrderBy((string c) => c))
				{
					MatchingClasses.Add(item2);
				}
				if (MatchingClasses.Count == 1)
				{
					SelectedAttendanceClass = MatchingClasses[0];
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("搜索班级失败", ex);
		}
	}

	[RelayCommand]
	private async Task LoadClassAttendance(string? className = null)
	{
		string text = className ?? SelectedAttendanceClass;
		SimpleLogger.Info($"[花名册] 开始加载，targetClass='{text}', SelectedAttendanceClass='{SelectedAttendanceClass}'");
		if (string.IsNullOrEmpty(text))
		{
			SimpleLogger.Warn("[花名册] 班级名为空，已跳过。");
		}
		else if (StyledMessageBox.Show("此操作会将加载出的花名册中新学生的分数初始化为 100 分（已有积分的学生保持不变）。\n点击「开始上课」之后才开始扣分。\n\n请确认是否加载？", "确认加载花名册", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
		{
			string[] targetClasses = text.Split(new char[3] { ',', '，', '+' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			await LoadClassesAttendanceCoreAsync(targetClasses, isAppend: false);
		}
	}

	public void SetStudentAttendanceStatus(AttendanceStudentInfo student, AttendanceStatus newStatus)
	{
		if (student == null || student.Status == newStatus)
		{
			return;
		}
		if (newStatus == AttendanceStatus.EliteClass || newStatus == AttendanceStatus.ProjectClass || newStatus == AttendanceStatus.LongTermOfficialLeave)
		{
			string value = newStatus switch
			{
				AttendanceStatus.EliteClass => "精英班", 
				AttendanceStatus.ProjectClass => "项目班", 
				AttendanceStatus.LongTermOfficialLeave => "长期公假", 
				_ => "长期不在班", 
			};
			if (StyledMessageBox.Show($"确认要将【{student.StudentName}】标记为【{value}】吗？\n\n\ud83d\udccc 提示：该状态将保存至服务器，在后续所有课程中均长期生效（不计入日常考勤）。", "确认长期不在班", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
			{
				return;
			}
		}
		else if (newStatus == AttendanceStatus.Normal && (student.Status == AttendanceStatus.EliteClass || student.Status == AttendanceStatus.ProjectClass || student.Status == AttendanceStatus.LongTermOfficialLeave))
		{
			string value2 = student.Status switch
			{
				AttendanceStatus.EliteClass => "精英班", 
				AttendanceStatus.ProjectClass => "项目班", 
				AttendanceStatus.LongTermOfficialLeave => "长期公假", 
				_ => "长期不在班", 
			};
			if (StyledMessageBox.Show($"确认将【{student.StudentName}】从【{value2}】恢复为【正常在读】吗？\n\n\ud83d\udccc 提示：该状态将同步更新至服务器，后续课程该学生将正常计入考勤与点名。", "确认恢复在籍", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
			{
				return;
			}
		}
		else
		{
			switch (newStatus)
			{
			case AttendanceStatus.Withdrawn:
			case AttendanceStatus.OnLeave:
			{
				string text = ((newStatus == AttendanceStatus.Withdrawn) ? "退学" : "休学");
				if (!VerifyTeacherIdentity("标记【" + student.StudentName + "】为" + text))
				{
					return;
				}
				break;
			}
			case AttendanceStatus.Normal:
				if ((student.Status == AttendanceStatus.Withdrawn || student.Status == AttendanceStatus.OnLeave) && !VerifyTeacherIdentity("恢复【" + student.StudentName + "】为在读"))
				{
					return;
				}
				break;
			}
		}
		student.Status = newStatus;
		RebuildAttendanceSections();
		if (newStatus == AttendanceStatus.Withdrawn || newStatus == AttendanceStatus.OnLeave || newStatus == AttendanceStatus.EliteClass || newStatus == AttendanceStatus.ProjectClass || newStatus == AttendanceStatus.LongTermOfficialLeave || newStatus == AttendanceStatus.Normal)
		{
			SaveStudentStatusAsync(student.StudentNumber, newStatus);
			StyledMessageBox.ShowToast($"已更新【{student.StudentName}】为{student.StatusLabel}并同步保存");
		}
		ActiveRollCallWindow?.Dispatcher.InvokeAsync(delegate
		{
			ActiveRollCallWindow.NotifyStudentStatusChanged(student);
		});
		if (ShowAbsentStudents)
		{
			SyncAbsentVirtualDevices();
		}
		SimpleLogger.Info($"[考勤] 更改学生【{student.StudentName}】({student.StudentNumber}) 状态为: {student.StatusLabel}");
	}

	[RelayCommand]
	public void MarkStudentWithdrawn(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.Withdrawn);
	}

	[RelayCommand]
	public void MarkStudentOnLeave(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.OnLeave);
	}

	[RelayCommand]
	public void MarkStudentExcused(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.Excused);
	}

	[RelayCommand]
	public void MarkStudentSickLeave(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.SickLeave);
	}

	[RelayCommand]
	public void MarkStudentPersonalLeave(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.PersonalLeave);
	}

	[RelayCommand]
	public void MarkStudentOfficialLeave(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.OfficialLeave);
	}

	[RelayCommand]
	public void MarkStudentEliteClass(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.EliteClass);
	}

	[RelayCommand]
	public void MarkStudentProjectClass(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.ProjectClass);
	}

	[RelayCommand]
	public void MarkStudentLongTermOfficialLeave(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.LongTermOfficialLeave);
	}

	[RelayCommand]
	public void RestoreAttendanceStudent(AttendanceStudentInfo student)
	{
		SetStudentAttendanceStatus(student, AttendanceStatus.Normal);
	}

	[RelayCommand]
	public void CopyStudentName(AttendanceStudentInfo student)
	{
		if (student == null)
		{
			return;
		}
		string text = student.StudentName?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		try
		{
			System.Windows.Clipboard.SetDataObject(text, copy: true);
			StatusText = "已复制学生姓名：" + text;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("复制姓名失败: " + ex.Message);
		}
	}

	[RelayCommand]
	public void CopyStudentNumber(AttendanceStudentInfo student)
	{
		if (student == null)
		{
			return;
		}
		string text = student.StudentNumber?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		try
		{
			System.Windows.Clipboard.SetDataObject(text, copy: true);
			StatusText = "已复制学号：" + text;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("复制学号失败: " + ex.Message);
		}
	}

	private bool VerifyTeacherIdentity(string actionName)
	{
		string text = null;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Huawei\\Secospace Agent\\Config", writable: false);
			text = registryKey?.GetValue("CurrentIBMUser") as string;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("验证身份读取教师工号异常", ex);
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			System.Windows.MessageBox.Show("未检测到教师有效认证状态，操作已被拒绝。\n请先登录教师上网账号后再试。", "验证失败", MessageBoxButton.OK, MessageBoxImage.Hand);
			return false;
		}
		Window window = System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault((Window w) => w.IsActive) ?? System.Windows.Application.Current?.MainWindow;
		bool result = false;
		InputDialog inputDialog = new InputDialog("身份验证", "此操作建议由班主任来执行。\n确认要进行【" + actionName + "】操作吗？\n\n请输入您的上网工号进行确认：");
		if (window != null)
		{
			inputDialog.Owner = window;
		}
		if (inputDialog.ShowDialog() == true)
		{
			if (string.Equals(inputDialog.InputText?.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase))
			{
				result = true;
			}
			else
			{
				System.Windows.MessageBox.Show("工号校验不匹配，操作已被拒绝！", "验证失败", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
		return result;
	}

	[RelayCommand]
	private void ToggleHiddenStudents()
	{
		IsHiddenStudentsExpanded = !IsHiddenStudentsExpanded;
	}

	private void RebuildAttendanceSections()
	{
		OnlineAttendanceStudents.Clear();
		OfflineAttendanceStudents.Clear();
		ExcusedAttendanceStudents.Clear();
		HiddenAttendanceStudents.Clear();
		foreach (AttendanceStudentInfo item in AttendanceStudents.OrderBy((AttendanceStudentInfo x) => x.StudentNumber))
		{
			if (item.IsExcused)
			{
				ExcusedAttendanceStudents.Add(item);
			}
			else if (item.IsHidden)
			{
				HiddenAttendanceStudents.Add(item);
			}
			else if (item.IsPresent)
			{
				OnlineAttendanceStudents.Add(item);
			}
			else
			{
				OfflineAttendanceStudents.Add(item);
			}
		}
	}

	private async Task SaveStudentStatusAsync(string studentNumber, AttendanceStatus status)
	{
		if (string.IsNullOrEmpty(studentNumber))
		{
			return;
		}
		string statusStr = status switch
		{
			AttendanceStatus.Withdrawn => "withdrawn", 
			AttendanceStatus.OnLeave => "on_leave", 
			AttendanceStatus.SickLeave => "sick_leave", 
			AttendanceStatus.PersonalLeave => "personal_leave", 
			AttendanceStatus.OfficialLeave => "official_leave", 
			AttendanceStatus.EliteClass => "elite_class", 
			AttendanceStatus.ProjectClass => "project_class", 
			AttendanceStatus.LongTermOfficialLeave => "long_term_official_leave", 
			AttendanceStatus.Excused => "leave", 
			_ => "normal", 
		};
		try
		{
			StringContent content = new StringContent(JsonConvert.SerializeObject(new
			{
				status = statusStr
			}), Encoding.UTF8, "application/json");
			HttpResponseMessage response = await _httpClient.PutAsync(StudentApiBase + "/students/" + studentNumber + "/status", content);
			if (!response.IsSuccessStatusCode)
			{
				string value = await response.Content.ReadAsStringAsync();
				SimpleLogger.Error($"[考勤] 持久化状态失败: {studentNumber} -> {statusStr}, StatusCode={response.StatusCode}, Response={value}");
			}
			else
			{
				SimpleLogger.Info("[考勤] 状态已持久化: " + studentNumber + " -> " + statusStr);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[考勤] 持久化状态遭遇异常: " + studentNumber, ex);
		}
	}

	private void CheckHeartbeats(object? state)
	{
		TimeSpan timeout = TimeSpan.FromSeconds(_config.HeartbeatTimeoutSeconds);
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			RefreshIdleTimeScheduleBadge();
			bool flag = IsClassInSession && _config.MonitorStudentIdle && !IsInIdleBreakTime(DateTime.Now) && CheckOrUpdateMinOnlineGate(GetRealOnlineStudentCount());
			if (flag)
			{
				if (ClassStartTime == DateTime.MinValue)
				{
					ClassStartTime = DateTime.Now;
				}
				DateTime dateTime = ClassStartTime;
				if (RequireMinOnlineForReport && _minOnlineReachedTime > dateTime)
				{
					dateTime = _minOnlineReachedTime;
				}
				double totalSeconds = (DateTime.Now - dateTime).TotalSeconds;
				int num = Math.Max(60, IdlePenaltyDelayMinutes * 60);
				int num2 = Math.Max(1, IdlePenaltyPoints);
				int num3 = Math.Max(60, IdlePenaltyIntervalMinutes * 60);
				if (totalSeconds >= (double)num)
				{
					DateTime now = DateTime.Now;
					foreach (AttendanceStudentInfo item in AttendanceStudents.Where((AttendanceStudentInfo a) => !a.IsPresent && !a.IsExcused && !a.IsHidden && a.Status == AttendanceStatus.Normal && !string.IsNullOrWhiteSpace(a.StudentNumber)).ToList())
					{
						StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(item.StudentNumber, item.StudentName);
						bool flag2 = false;
						if (orCreate.LastIdleScoreDeductTime == DateTime.MinValue)
						{
							flag2 = true;
						}
						else if ((now - orCreate.LastIdleScoreDeductTime).TotalSeconds >= (double)num3)
						{
							flag2 = true;
						}
						if (flag2)
						{
							orCreate.LastIdleScoreDeductTime = now;
							DeductAbsentScoreAsync(item, orCreate, -num2, "缺席");
						}
					}
				}
			}
			int num4 = 0;
			foreach (DeviceInfo item2 in Devices.ToList())
			{
				if (item2.IsVirtual)
				{
					if (AttendanceStudents.Count == 0 && flag)
					{
						DateTime dateTime2 = ((item2.VirtualClassStartTime != DateTime.MinValue) ? item2.VirtualClassStartTime : ClassStartTime);
						if (RequireMinOnlineForReport && _minOnlineReachedTime > dateTime2)
						{
							dateTime2 = _minOnlineReachedTime;
						}
						if (dateTime2 != DateTime.MinValue)
						{
							double totalSeconds2 = (DateTime.Now - dateTime2).TotalSeconds;
							int num5 = Math.Max(60, IdlePenaltyDelayMinutes * 60);
							int num6 = Math.Max(1, IdlePenaltyPoints);
							int num7 = Math.Max(60, IdlePenaltyIntervalMinutes * 60);
							string registryStudentNumber = item2.RegistryStudentNumber;
							if (totalSeconds2 >= (double)num5 && !string.IsNullOrEmpty(registryStudentNumber))
							{
								StudentScoreRecord orCreate2 = _scoreRegistry.GetOrCreate(registryStudentNumber, item2.StudentName);
								bool flag3 = !orCreate2.ScoreHistory.Any((ScoreChangeRecord h) => h.Delta <= 0 && IsAbsentScoreReason(h.Reason));
								if (orCreate2.LastIdleScoreDeductTime == DateTime.MinValue)
								{
									orCreate2.LastIdleScoreDeductTime = DateTime.Now;
									AdjustScoreAsync(item2, -num6, "缺席");
									if (flag3)
									{
										orCreate2.AttentionEventCount++;
									}
								}
								else if ((DateTime.Now - orCreate2.LastIdleScoreDeductTime).TotalSeconds >= (double)num7)
								{
									orCreate2.LastIdleScoreDeductTime = DateTime.Now;
									AdjustScoreAsync(item2, -num6, "缺席");
									if (flag3)
									{
										orCreate2.AttentionEventCount++;
									}
								}
							}
						}
					}
				}
				else
				{
					if (DateTime.Now - item2.LastHeartbeat > timeout)
					{
						if (item2.Status != ClientStatus.Offline)
						{
							if (item2.Status == ClientStatus.Silenced || item2.Status == ClientStatus.BlackScreen || item2.Status == ClientStatus.Locked)
							{
								item2.ControlledStatusBeforeOffline = item2.Status;
							}
							else
							{
								item2.ControlledStatusBeforeOffline = ClientStatus.Online;
							}
							item2.Status = ClientStatus.Offline;
							item2.IsHandRaised = false;
							item2.HandRaiseTime = null;
							item2.HandRaiseQuestion = string.Empty;
							_auditService.Log("设备离线", item2.MachineName, item2.StudentName + " 心跳超时");
							AddNotification("⚠\ufe0f 设备离线", item2.StudentName + " (" + item2.MachineName + ") 心跳超时已断开");
						}
						num4++;
					}
					if (IsDebugMode)
					{
						item2.RefreshConnectionDebugText();
					}
				}
			}
			if (num4 > 0)
			{
				NotifyHandRaisedChanged();
			}
		});
	}

	[RelayCommand]
	private void RandomCall()
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			RandomCallWindow randomCallWindow = new RandomCallWindow(this);
			Window window = System.Windows.Application.Current?.MainWindow;
			if (window != null && window.IsLoaded && window.IsVisible)
			{
				randomCallWindow.Owner = window;
			}
			randomCallWindow.ShowDialog();
		});
	}

	public void OnRandomCallCandidateSelected(RandomCallCandidate candidate, int scope)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string value = (candidate.IsOnline ? "" : (candidate.IsExcused ? " [请假]" : " [⚠\ufe0f未到课]"));
			RandomCallResult = $"{candidate.StudentName} ({candidate.StudentNumber}){value}";
		});
		if (candidate.IsOnline && candidate.Device != null && !candidate.Device.IsVirtual)
		{
			RandomCallMessage message = new RandomCallMessage
			{
				TargetStudentId = candidate.StudentNumber,
				TargetStudentName = candidate.StudentName,
				ClientId = "teacher-server"
			};
			_tcpServer.BroadcastAsync(message);
		}
		string text = scope switch
		{
			1 => "在读全班", 
			2 => "在读未请假", 
			_ => "仅在线学生", 
		};
		_auditService.Log("随机点名", candidate.MachineName, candidate.StudentName + " (" + text + ")");
		StatusText = $"随机点名: {candidate.StudentName} ({text})";
		if (candidate.Device == null)
		{
			return;
		}
		DeviceInfo dev = candidate.Device;
		Task.Run(async delegate
		{
			await Task.Delay(5000);
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				dev.IsRandomCallHighlighted = false;
			});
		});
	}

	public List<RandomCallCandidate> BuildRandomCallCandidates(int scope)
	{
		List<RandomCallCandidate> list = new List<RandomCallCandidate>();
		if (AttendanceStudents.Count > 0)
		{
			foreach (AttendanceStudentInfo attendanceStudent in AttendanceStudents)
			{
				if (!attendanceStudent.IsHidden)
				{
					bool flag = attendanceStudent.HasRealDevice && attendanceStudent.Device != null && attendanceStudent.Device.Status != ClientStatus.Offline;
					switch (scope)
					{
					case 0:
						if (!flag)
						{
							continue;
						}
						break;
					case 2:
						if (attendanceStudent.IsExcused)
						{
							continue;
						}
						break;
					}
					list.Add(new RandomCallCandidate
					{
						StudentName = attendanceStudent.StudentName,
						StudentNumber = attendanceStudent.StudentNumber,
						ClassName = attendanceStudent.ClassName,
						MachineName = ((attendanceStudent.HasRealDevice && attendanceStudent.Device != null) ? attendanceStudent.Device.MachineName : "未分配机器"),
						SeatNumberText = ((attendanceStudent.HasRealDevice && attendanceStudent.Device != null) ? attendanceStudent.Device.MachineName : ""),
						IsOnline = flag,
						IsExcused = attendanceStudent.IsExcused,
						StatusLabel = attendanceStudent.StatusLabel,
						AttendanceInfo = attendanceStudent,
						Device = (attendanceStudent.HasRealDevice ? attendanceStudent.Device : null)
					});
				}
			}
			return list;
		}
		foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => !d.IsVirtual))
		{
			bool flag2 = item.Status != ClientStatus.Offline;
			bool isOnLeave = item.IsOnLeave;
			switch (scope)
			{
			case 0:
				if (!flag2)
				{
					continue;
				}
				break;
			case 2:
				if (isOnLeave)
				{
					continue;
				}
				break;
			}
			list.Add(new RandomCallCandidate
			{
				StudentName = (string.IsNullOrWhiteSpace(item.StudentName) ? item.MachineName : item.StudentName),
				StudentNumber = ((!string.IsNullOrWhiteSpace(item.RegistryStudentNumber)) ? item.RegistryStudentNumber : item.StudentId),
				ClassName = "",
				MachineName = item.MachineName,
				SeatNumberText = item.MachineName,
				IsOnline = flag2,
				IsExcused = isOnLeave,
				StatusLabel = (isOnLeave ? "请假" : (flag2 ? "在线" : "离线")),
				AttendanceInfo = null,
				Device = item
			});
		}
		return list;
	}

	public async Task ApplyRandomCallScoreDeltaAsync(RandomCallCandidate candidate, int delta, string reason)
	{
		if (candidate.Device != null)
		{
			await AdjustScoreAsync(candidate.Device, delta, reason);
		}
		else if (!string.IsNullOrEmpty(candidate.StudentNumber))
		{
			StudentScoreRecord orCreate = _scoreRegistry.GetOrCreate(candidate.StudentNumber, candidate.StudentName);
			int scoreAfter = (orCreate.ClassroomScore = Math.Clamp(orCreate.ClassroomScore + delta, 0, 100));
			orCreate.ScoreHistory.Add(new ScoreChangeRecord
			{
				Time = DateTime.Now,
				Delta = delta,
				ScoreAfter = scoreAfter,
				Reason = reason
			});
			SyncScoreToDevices(candidate.StudentNumber, orCreate);
			_scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
		}
		_auditService.Log((delta >= 0) ? "随机点名加分" : "随机点名旷课扣分", candidate.MachineName, $"{candidate.StudentName} ({delta:+0;-0}分, {reason})");
		StatusText = $"已为 {candidate.StudentName} 登记: {reason} ({delta:+0;-0}分)";
	}

	[RelayCommand]
	private async Task SendChatAsync()
	{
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
			if (IsPrivateChatMode && ChatTargetDevice != null)
			{
				PrivateChatMessage message = new PrivateChatMessage
				{
					SenderName = TeacherName,
					SenderId = "teacher-server",
					TargetClientId = ChatTargetDevice.ClientId,
					Content = content,
					ImageData = imageData,
					IsTeacher = true,
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToClientAsync(ChatTargetDevice.ClientId, message);
				ChatItem item = new ChatItem
				{
					SenderName = TeacherName,
					SenderClientId = "teacher-server",
					Content = content,
					ImageData = imageData,
					Time = DateTime.Now,
					IsTeacher = true,
					IsPrivate = true,
					TargetClientId = ChatTargetDevice.ClientId
				};
				ChatItems.Add(item);
				UpdateChatSession(ChatTargetDevice.ClientId, ChatTargetDevice.StudentName, ChatTargetDevice.MachineName, content);
				ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == ChatTargetDevice.ClientId)?.Messages.Add(item);
				ChatMessages.Add($"[{DateTime.Now:HH:mm:ss}] [私聊→{ChatTargetDevice.StudentName}] {TeacherName}: {content}");
			}
			else
			{
				ChatMessageModel message2 = new ChatMessageModel
				{
					SenderName = TeacherName,
					Content = content,
					ImageData = imageData,
					IsTeacher = true,
					ClientId = "teacher-server"
				};
				await _tcpServer.BroadcastAsync(message2);
				_chatHistoryService.Append(TeacherName, content, isTeacher: true);
				ChatItem item2 = new ChatItem
				{
					SenderName = TeacherName,
					SenderClientId = "teacher-server",
					Content = content,
					ImageData = imageData,
					Time = DateTime.Now,
					IsTeacher = true,
					IsPrivate = false
				};
				ChatItems.Add(item2);
				ChatMessages.Add($"[{DateTime.Now:HH:mm:ss}] [教师] {TeacherName}: {content}");
			}
			ChatInput = string.Empty;
			ClearPendingChatImage();
			this.RequestScrollToBottom?.Invoke();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("发送消息失败", ex);
		}
	}

	[RelayCommand]
	private void ToggleChatMode()
	{
		IsPrivateChatMode = !IsPrivateChatMode;
		if (!IsRightPanelChat)
		{
			return;
		}
		if (!IsPrivateChatMode)
		{
			UnreadBroadcastCount = 0;
		}
		else if (ChatTargetDevice != null)
		{
			ChatSession chatSession = ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == ChatTargetDevice.ClientId);
			if (chatSession != null)
			{
				chatSession.UnreadCount = 0;
			}
		}
		UpdateUnreadProperties();
	}

	[RelayCommand]
	private async Task SendChatImageAsync()
	{
		_ = 2;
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
					mainWindow.WindowState = WindowState.Minimized;
				}
			});
			await Task.Delay(400);
			Screen primaryScreen = Screen.PrimaryScreen;
			if (primaryScreen == null)
			{
				return;
			}
			Bitmap fullshot = new Bitmap(primaryScreen.Bounds.Width, primaryScreen.Bounds.Height, PixelFormat.Format32bppArgb);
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
				if (mainWindow != null)
				{
					mainWindow.WindowState = WindowState.Normal;
				}
			});
			fullshot.Dispose();
			if (string.IsNullOrEmpty(imageData))
			{
				return;
			}
			if (IsPrivateChatMode && ChatTargetDevice != null)
			{
				PrivateChatMessage message = new PrivateChatMessage
				{
					SenderName = TeacherName,
					SenderId = "teacher-server",
					TargetClientId = ChatTargetDevice.ClientId,
					Content = "[图片]",
					ImageData = imageData,
					IsTeacher = true,
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToClientAsync(ChatTargetDevice.ClientId, message);
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					ChatItem item = new ChatItem
					{
						SenderName = TeacherName,
						SenderClientId = "teacher-server",
						Content = "[图片]",
						ImageData = imageData,
						Time = DateTime.Now,
						IsTeacher = true,
						IsPrivate = true,
						TargetClientId = ChatTargetDevice.ClientId
					};
					ChatItems.Add(item);
					UpdateChatSession(ChatTargetDevice.ClientId, ChatTargetDevice.StudentName, ChatTargetDevice.MachineName, "[图片]");
					ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == ChatTargetDevice.ClientId)?.Messages.Add(item);
					this.RequestScrollToBottom?.Invoke();
				});
			}
			else
			{
				ChatMessageModel message2 = new ChatMessageModel
				{
					SenderName = TeacherName,
					Content = "[图片]",
					ImageData = imageData,
					IsTeacher = true,
					ClientId = "teacher-server"
				};
				await _tcpServer.BroadcastAsync(message2);
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					ChatItem item = new ChatItem
					{
						SenderName = TeacherName,
						SenderClientId = "teacher-server",
						Content = "[图片]",
						ImageData = imageData,
						Time = DateTime.Now,
						IsTeacher = true,
						IsPrivate = false
					};
					ChatItems.Add(item);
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
	private async Task CreateGroupAsync()
	{
		if (string.IsNullOrWhiteSpace(NewGroupName))
		{
			StyledMessageBox.Show("请输入分组名称", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		List<string> selectedIds = GetSelectedClientIds();
		GroupInfo group = new GroupInfo
		{
			GroupName = NewGroupName
		};
		foreach (string item in selectedIds)
		{
			group.MemberClientIds.Add(item);
		}
		Groups.Add(group);
		GroupCreateMessage message = new GroupCreateMessage
		{
			GroupName = NewGroupName,
			MemberClientIds = selectedIds,
			ClientId = "teacher-server"
		};
		await _tcpServer.BroadcastAsync(message);
		_auditService.Log("创建分组", NewGroupName, $"成员: {selectedIds.Count} 人");
		NewGroupName = string.Empty;
		StatusText = "分组 '" + group.GroupName + "' 已创建";
		await BroadcastGroupListAsync();
	}

	[RelayCommand]
	private async Task DeleteGroupAsync()
	{
		if (SelectedGroup == null)
		{
			StyledMessageBox.Show("请选择要删除的分组", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		GroupDeleteMessage message = new GroupDeleteMessage
		{
			GroupName = SelectedGroup.GroupName,
			ClientId = "teacher-server"
		};
		await _tcpServer.BroadcastAsync(message);
		_auditService.Log("删除分组", SelectedGroup.GroupName, "");
		Groups.Remove(SelectedGroup);
		SelectedGroup = null;
		StatusText = "分组已删除";
	}

	private void HandleGroupJoinRequest(string clientId, GroupJoinRequestMessage request)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			GroupInfo groupInfo = Groups.FirstOrDefault((GroupInfo g) => g.GroupName == request.GroupName);
			if (groupInfo != null && !groupInfo.MemberClientIds.Contains(clientId))
			{
				groupInfo.MemberClientIds.Add(clientId);
				OnPropertyChanged("MemberCount");
				if (SelectedGroup == groupInfo)
				{
					RefreshSelectedGroupMembers();
				}
				DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId);
				if (deviceInfo != null)
				{
					deviceInfo.GroupName = request.GroupName;
				}
				GroupAssignMessage message = new GroupAssignMessage
				{
					GroupName = request.GroupName,
					AvailableGroups = Groups.Select((GroupInfo g) => g.GroupName).ToList(),
					ClientId = "teacher-server"
				};
				_tcpServer.SendToClientAsync(clientId, message);
				_auditService.Log("加入分组", request.StudentName, "分组: " + request.GroupName);
				StatusText = request.StudentName + " 已加入分组 " + request.GroupName;
			}
		});
	}

	[RelayCommand]
	private async Task BroadcastGroupListAsync()
	{
		GroupAssignMessage message = new GroupAssignMessage
		{
			GroupName = string.Empty,
			AvailableGroups = Groups.Select((GroupInfo g) => g.GroupName).ToList(),
			ClientId = "teacher-server"
		};
		await _tcpServer.BroadcastAsync(message);
		StatusText = "已广播分组列表";
	}

	[RelayCommand]
	private async Task UpdateForbiddenWordsAsync()
	{
		_isSyncingForbiddenWordsFromTags = true;
		try
		{
			ForbiddenWords = string.Join("|", ForbiddenWordsTags);
			TerminateForbiddenWords = string.Join("|", TerminateForbiddenWordsTags);
		}
		finally
		{
			_isSyncingForbiddenWordsFromTags = false;
		}
		List<string> wordList = ForbiddenWordsTags.ToList();
		List<string> forceList = TerminateForbiddenWordsTags.ToList();
		ForbiddenWordsUpdateMessage message = new ForbiddenWordsUpdateMessage
		{
			ForbiddenWords = wordList,
			ForceTerminateWords = forceList,
			LenientMode = LenientMode,
			ClientId = "teacher-server"
		};
		await _tcpServer.BroadcastAsync(message);
		_auditService.Log("更新违禁词", "全体", $"词汇数: {wordList.Count}, 终止词: {forceList.Count}, 宽松: {LenientMode}");
		StatusText = $"违禁词列表已下发 ({wordList.Count} 个词, 终止词 {forceList.Count} 个)";
	}

	public async Task FetchForbiddenWordsAsync()
	{
		if (!LicenseService.IsOnlineMode(_config))
		{
			return;
		}
		try
		{
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/forbidden_words";
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri)
			{
				Content = new StringContent("{}", Encoding.UTF8, "application/json")
			};
			httpRequestMessage.Headers.Add("x-api-key", _config.LicenseApiKey);
			HttpResponseMessage httpResponseMessage = await _forbiddenWordHttp.SendAsync(httpRequestMessage);
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				return;
			}
			JObject jObject = JObject.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
			List<string> list = new List<string>();
			if (jObject["words"] is JArray source)
			{
				list = (from x in source
					select x.ToString().Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
					where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
					select w).ToList();
			}
			else
			{
				string text = jObject["words"]?.ToString() ?? "";
				if (!string.IsNullOrWhiteSpace(text))
				{
					list = (from w in text.Split(new char[4] { '|', ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
						select w.Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
						where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
						select w).ToList();
				}
			}
			if (list.Count > 0)
			{
				string text2 = string.Join("|", list);
				if (ClassroomMode == "lenient" || !IsForbiddenWordsEnabled)
				{
					BackupForbiddenWords = text2;
					SimpleLogger.Info($"已从后端同步违禁词至备份库(当前为宽松/禁用状态)，总计 {list.Count} 个");
				}
				else
				{
					ForbiddenWords = text2;
					SimpleLogger.Info($"已从后端同步违禁词，总计 {list.Count} 个（使用远端列表）");
				}
			}
			List<string> list2 = new List<string>();
			if (jObject["terminate_words"] is JArray source2)
			{
				list2 = (from x in source2
					select x.ToString().Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
					where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
					select w).ToList();
			}
			else
			{
				string text3 = jObject["terminate_words"]?.ToString() ?? "";
				if (!string.IsNullOrWhiteSpace(text3))
				{
					list2 = (from w in text3.Split(new char[4] { '|', ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
						select w.Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
						where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
						select w).ToList();
				}
			}
			if (list2.Count > 0)
			{
				string text4 = string.Join("|", list2);
				if (ClassroomMode == "lenient" || !IsForbiddenWordsEnabled)
				{
					BackupTerminateForbiddenWords = text4;
					SimpleLogger.Info($"已从后端同步终止违禁词至备份库(当前为宽松/禁用状态)，总计 {list2.Count} 个");
				}
				else
				{
					TerminateForbiddenWords = text4;
					SimpleLogger.Info($"已从后端同步终止违禁词，总计 {list2.Count} 个");
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[远端同步] 获取远程违禁词跳过或未连接: " + ex.Message + "（已使用本地内置配置）");
		}
	}

	public async Task SubmitForbiddenWordAsync(string word)
	{
		if (!LicenseService.IsOnlineMode(_config))
		{
			return;
		}
		try
		{
			JObject jObject = new JObject
			{
				["words"] = new JArray(word),
				["teacher_name"] = _config.TeacherName,
				["school_name"] = _config.LicenseSchoolName,
				["license_key"] = _config.LicenseKey
			};
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/submit_forbidden_words";
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri)
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			httpRequestMessage.Headers.Add("x-api-key", _config.LicenseApiKey);
			await _forbiddenWordHttp.SendAsync(httpRequestMessage);
			SimpleLogger.Info("违禁词 \"" + word + "\" 已提交后端审核");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[远端同步] 提交违禁词到后端未连接: " + ex.Message);
		}
	}

	public async Task FetchIdleAppsAsync()
	{
		if (!LicenseService.IsOnlineMode(_config))
		{
			return;
		}
		try
		{
			JObject jObject = new JObject { ["license_key"] = _config.LicenseKey ?? "" };
			string requestUri = _config.LicenseApiUrl.TrimEnd('/') + "/idle_apps";
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri)
			{
				Content = new StringContent(jObject.ToString(), Encoding.UTF8, "application/json")
			};
			httpRequestMessage.Headers.Add("x-api-key", _config.LicenseApiKey);
			HttpResponseMessage httpResponseMessage = await _forbiddenWordHttp.SendAsync(httpRequestMessage);
			if (httpResponseMessage.IsSuccessStatusCode)
			{
				JObject jObject2 = JObject.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
				string text = jObject2["exclude_apps"]?.ToString() ?? "";
				string text2 = jObject2["only_apps"]?.ToString() ?? "";
				if (string.IsNullOrWhiteSpace(IdleExcludeApps) && !string.IsNullOrWhiteSpace(text))
				{
					IdleExcludeApps = text;
				}
				if (string.IsNullOrWhiteSpace(IdleOnlyApps) && !string.IsNullOrWhiteSpace(text2))
				{
					IdleOnlyApps = text2;
				}
				SimpleLogger.Info("空闲检测名单就绪(本地优先): 白名单=" + IdleExcludeApps + ", 黑名单=" + IdleOnlyApps);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[远端同步] 获取远程空闲检测名单跳过或未连接: " + ex.Message + "（已使用本地内置配置）");
		}
	}

	private async Task StartInspectionServiceAsync()
	{
		try
		{
			_inspectionService = new InspectionNoticeService(ServerIp + "_" + _config.TcpPort, ServerIp, _config.LicenseApiUrl);
			_inspectionService.MachineId = LicenseService.GetMachineId();
			_inspectionService.GetOnlineStudentCount = () => OnlineCount;
			_inspectionService.GetCurrentClassName = () => DominantClassName;
			_inspectionService.ConnectionChanged += delegate(bool connected)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(() => InspectionConnected = connected);
			};
			_inspectionService.RoomIdDetected += delegate(string roomId)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(() => DetectedRoomId = roomId);
				if (!string.IsNullOrEmpty(roomId))
				{
					_auditService.Log("机房识别", ServerIp, "自动识别机房号: " + roomId);
				}
				else
				{
					_auditService.Log("机房识别", ServerIp, "未能识别机房号（无匹配IP段）");
				}
			};
			_inspectionService.NoticeReceived += delegate(InspectionNoticeMessage notice)
			{
				if (IsMuteInspectionNotice)
				{
					SimpleLogger.Info("[巡课提醒] 当前已静音免打扰，忽略来自 " + notice.SenderIp + " 的提醒通知");
				}
				else if (!IsTeacherNameResolved)
				{
					SimpleLogger.Info("[巡课提醒] 教师工号未通过校验，忽略来自 " + notice.SenderIp + " 的提醒通知");
				}
				else
				{
					_auditService.LogInspection(notice.RoomId, notice.SenderIp);
					string title = "❗ 提醒 【" + notice.RoomId + "】";
					string message = "来自 " + notice.SenderIp + "，请注意！";
					AddNotification(title, message, NotificationPriority.High, "inspection|" + notice.RoomId + "|" + notice.SentAt);
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						new InspectionAlertWindow(notice).Show();
					});
				}
			};
			_inspectionService.NoticeCancelled += delegate(InspectionNoticeCancelMessage cancelMsg)
			{
				_auditService.Log("接收撤销", cancelMsg.SenderId, "机房=" + cancelMsg.RoomId + " 的提醒已被对方撤销");
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					foreach (InspectionAlertWindow item in (from w in System.Windows.Application.Current.Windows.OfType<InspectionAlertWindow>()
						where w.RoomId == cancelMsg.RoomId && w.SenderId == cancelMsg.SenderId
						select w).ToList())
					{
						item.Close();
					}
					NotificationItem notificationItem = Notifications.FirstOrDefault((NotificationItem n) => n.DedupKey.StartsWith("inspection|" + cancelMsg.RoomId + "|"));
					if (notificationItem != null)
					{
						notificationItem.Title = "\ud83d\udeab 【" + cancelMsg.RoomId + "】已撤销提醒";
						notificationItem.Message = "来自 " + notificationItem.Message.Replace("来自 ", "").Replace("，请注意！", "") + " 的提醒已撤销。";
						notificationItem.IsRead = true;
					}
				});
			};
			await _inspectionService.StartAsync();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("启动巡课提醒服务失败", ex);
		}
	}

	[RelayCommand]
	private async Task SendInspectionNoticeAsync()
	{
		if (_inspectionService == null)
		{
			StyledMessageBox.Show("提醒服务未就绪，请稍候再试。");
			return;
		}
		InspectionConfirmDialog dlg = new InspectionConfirmDialog(_inspectionService.DetectedRoomId);
		if (dlg.ShowDialog() != true)
		{
			return;
		}
		var (flag, message) = await _inspectionService.SendNoticeAsync(dlg.RoomId);
		if (!flag)
		{
			StyledMessageBox.Show(message, "发送失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		_auditService.Log("提醒", "本机", "已发送提醒 机房=" + dlg.RoomId);
		StatusText = "提醒已发送（机房: " + dlg.RoomId + "）";
		_lastSentNoticeTime = DateTime.UtcNow;
		LastSentNoticeRoomId = dlg.RoomId;
		AddNotification("\ud83d\udd14 提醒已发送", "如果发送有误，可在 5 分钟内右键左侧提醒按钮选择【撤销提醒】进行撤销。");
		DateTime currentSentTime = _lastSentNoticeTime;
		Task.Run(async delegate
		{
			await Task.Delay(TimeSpan.FromMinutes(5.0));
			if (LastSentNoticeRoomId == dlg.RoomId && _lastSentNoticeTime == currentSentTime)
			{
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					LastSentNoticeRoomId = string.Empty;
				});
			}
		});
	}

	[RelayCommand]
	private async Task CancelInspectionNoticeAsync()
	{
		if (_inspectionService == null || string.IsNullOrEmpty(LastSentNoticeRoomId))
		{
			return;
		}
		string roomId = LastSentNoticeRoomId;
		if (await _inspectionService.CancelNoticeAsync(roomId))
		{
			_auditService.Log("撤销提醒", "本机", "已撤销发送的提醒 机房=" + roomId);
			StatusText = "提醒已撤销（机房: " + roomId + "）";
			string selfTeacherId = ServerIp + "_" + _config.TcpPort;
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				foreach (InspectionAlertWindow item in (from w in System.Windows.Application.Current.Windows.OfType<InspectionAlertWindow>()
					where w.RoomId == roomId && w.SenderId == selfTeacherId
					select w).ToList())
				{
					item.Close();
				}
				NotificationItem notificationItem = Notifications.FirstOrDefault((NotificationItem n) => n.DedupKey.StartsWith("inspection|" + roomId + "|"));
				if (notificationItem != null)
				{
					notificationItem.Title = "\ud83d\udeab 【" + roomId + "】已撤销提醒";
					notificationItem.Message = "您发出的巡课提醒已撤销。";
					notificationItem.IsRead = true;
				}
			});
			LastSentNoticeRoomId = string.Empty;
		}
		else
		{
			StyledMessageBox.Show("撤销失败，请重试。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	[RelayCommand]
	private async Task RequestPerformanceAsync()
	{
		try
		{
			List<string> selectedClientIds = GetSelectedClientIds();
			PerformanceRequestMessage message = new PerformanceRequestMessage
			{
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToTargetsAsync(selectedClientIds, message);
			StatusText = "已请求性能报告";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("请求性能报告失败", ex);
		}
	}

	private void AddNotification(string title, string message, NotificationPriority priority = NotificationPriority.Normal, string? customDedupKey = null, Action? onToastClicked = null, string category = "alert", string? senderClientId = null)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string dedupKey = customDedupKey ?? (title + "|" + message);
			NotificationItem notificationItem = Notifications.FirstOrDefault((NotificationItem n) => n.DedupKey == dedupKey);
			if (notificationItem != null)
			{
				notificationItem.Time = DateTime.Now;
				notificationItem.Message = message;
				notificationItem.DuplicateCount++;
				notificationItem.IsRead = false;
				if (!string.IsNullOrEmpty(senderClientId))
				{
					notificationItem.SenderClientId = senderClientId;
				}
				OnPropertyChanged("TimeText");
				Notifications.Remove(notificationItem);
				Notifications.Insert(0, notificationItem);
			}
			else
			{
				DateTime now = DateTime.Now;
				NotificationItem item = new NotificationItem
				{
					Title = title,
					Message = message,
					Priority = priority,
					Time = now,
					FirstTime = now,
					DuplicateCount = 1,
					DedupKey = dedupKey,
					Category = category,
					SenderClientId = (senderClientId ?? string.Empty)
				};
				Notifications.Insert(0, item);
			}
			while (Notifications.Count > 200)
			{
				Notifications.RemoveAt(Notifications.Count - 1);
			}
			OnPropertyChanged("AlertNotifications");
			UnreadNotificationCount = Notifications.Count((NotificationItem n) => !n.IsRead);
			HasUnreadNotifications = UnreadNotificationCount > 0;
			if (priority == NotificationPriority.High && IsNotificationSoundEnabled)
			{
				SystemSounds.Asterisk.Play();
			}
			bool flag = category == "chat" || title.Contains("私聊") || title.StartsWith("\ud83d\udcac") || title.StartsWith("\ud83d\udcac");
			if (((category == "hand" || category == "leave" || title.Contains("举手") || title.Contains("请假") || title.StartsWith("\ud83d\ude4b") || title.StartsWith("\ud83d\ude4b")) ? IsHandRaiseToastEnabled : (flag ? IsChatToastEnabled : IsOtherToastEnabled)) && (DateTime.Now - _lastToastTime).TotalSeconds >= 3.0)
			{
				_lastToastTime = DateTime.Now;
				try
				{
					ToastNotificationWindow toastNotificationWindow = new ToastNotificationWindow(Notifications[0]);
					if (onToastClicked != null)
					{
						toastNotificationWindow.OnClicked = onToastClicked;
					}
					toastNotificationWindow.Show();
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("显示Toast通知窗口失败", ex);
				}
			}
		});
	}

	[RelayCommand]
	private void ShowNotifications()
	{
		foreach (NotificationItem notification in Notifications)
		{
			notification.IsRead = true;
		}
		UnreadNotificationCount = 0;
		HasUnreadNotifications = false;
	}

	[RelayCommand]
	private void ExportViolationReport()
	{
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).ToList();
		if (list.Count == 0)
		{
			StyledMessageBox.Show("当前没有在线学生");
			return;
		}
		ExportConfigWindow exportConfigWindow = new ExportConfigWindow
		{
			Owner = System.Windows.Application.Current.MainWindow
		};
		if (exportConfigWindow.ShowDialog() != true)
		{
			return;
		}
		if (exportConfigWindow.OnlyViolationStudents)
		{
			list = list.Where((DeviceInfo d) => d.ViolationHistory.Count > 0).ToList();
		}
		List<DeviceInfo> targets = list.OrderBy((DeviceInfo d) => d.StudentId).ToList();
		string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
		string exportFormat = exportConfigWindow.ExportFormat;
		if (!(exportFormat == "xlsx"))
		{
			if (exportFormat == "txt")
			{
				ExportAsTxt(targets, exportConfigWindow, ts);
			}
			else
			{
				ExportAsHtml(targets, exportConfigWindow, ts);
			}
		}
		else
		{
			ExportAsXlsx(targets, exportConfigWindow, ts);
		}
	}

	private void ExportAsTxt(List<DeviceInfo> targets, ExportConfigWindow cfg, string ts)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("全部学生课堂报告");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
		handler.AppendLiteral("导出时间: ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
		handler.AppendLiteral("学生数: ");
		handler.AppendFormatted(targets.Count);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder.AppendLine(new string('=', 60));
		int num = 0;
		foreach (DeviceInfo target in targets)
		{
			stringBuilder.AppendLine();
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(23, 5, stringBuilder2);
			handler.AppendLiteral("▶ ");
			handler.AppendFormatted(target.StudentName);
			handler.AppendLiteral(" (");
			handler.AppendFormatted(target.MachineName);
			handler.AppendLiteral(")  学号: ");
			handler.AppendFormatted(target.StudentId);
			handler.AppendLiteral("  IP: ");
			handler.AppendFormatted(target.IpAddress);
			handler.AppendLiteral("  分组: ");
			handler.AppendFormatted(target.GroupName);
			stringBuilder5.AppendLine(ref handler);
			stringBuilder.AppendLine(new string('-', 50));
			if (cfg.IncludeActivityStatus)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
				handler.AppendLiteral("  【活跃状态】");
				handler.AppendFormatted(target.IdleDisplayText);
				stringBuilder6.AppendLine(ref handler);
				string studentNumber = GetStudentNumber(target);
				if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null && record.IdleTotalSeconds > 0)
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder7 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
					handler.AppendLiteral("  【累计空闲时长】");
					handler.AppendFormatted(record.IdleTotalSeconds / 60);
					handler.AppendLiteral(" 分钟");
					stringBuilder7.AppendLine(ref handler);
				}
			}
			if (cfg.IncludeScore)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder8 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
				handler.AppendLiteral("  【课堂表现分】");
				handler.AppendFormatted(target.ClassroomScore);
				handler.AppendLiteral(" 分");
				stringBuilder8.AppendLine(ref handler);
			}
			if (cfg.IncludeViolations)
			{
				stringBuilder.AppendLine("  【违纪记录】");
				if (target.ViolationHistory.Count == 0)
				{
					stringBuilder.AppendLine("    (无违纪记录)");
				}
				else
				{
					num++;
					foreach (ViolationRecord item in target.ViolationHistory.OrderByDescending((ViolationRecord x) => x.Time))
					{
						stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder9 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(24, 4, stringBuilder2);
						handler.AppendLiteral("    [");
						handler.AppendFormatted(item.Time, "HH:mm:ss");
						handler.AppendLiteral("] 关键词: ");
						handler.AppendFormatted(item.MatchedWord);
						handler.AppendLiteral("  窗口: ");
						handler.AppendFormatted(item.WindowTitle);
						handler.AppendLiteral("  处理: ");
						handler.AppendFormatted(item.Action);
						stringBuilder9.AppendLine(ref handler);
					}
				}
			}
			else if (target.ViolationHistory.Count > 0)
			{
				num++;
			}
			if (cfg.IncludeWindowTimeline)
			{
				stringBuilder.AppendLine("  【窗口活动时间线】");
				if (target.WindowTimeline.Count == 0)
				{
					stringBuilder.AppendLine("    (无活动记录)");
				}
				else
				{
					foreach (WindowActivityRecord item2 in target.WindowTimeline.OrderByDescending((WindowActivityRecord x) => x.StartTime))
					{
						stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder10 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(10, 3, stringBuilder2);
						handler.AppendLiteral("    [");
						handler.AppendFormatted(item2.TimeRange);
						handler.AppendLiteral("] (");
						handler.AppendFormatted(item2.Duration);
						handler.AppendLiteral(") ");
						handler.AppendFormatted(item2.WindowTitle);
						stringBuilder10.AppendLine(ref handler);
					}
				}
			}
			if (cfg.IncludePerformance && target.HasPerformanceData)
			{
				stringBuilder.AppendLine("  【当前性能】");
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder11 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(4, 1, stringBuilder2);
				handler.AppendLiteral("    ");
				handler.AppendFormatted(target.PerformanceSummary);
				stringBuilder11.AppendLine(ref handler);
			}
			List<ScoreChangeRecord> scoreHistory = GetScoreHistory(target);
			if (!cfg.IncludeScore || scoreHistory.Count <= 0)
			{
				continue;
			}
			stringBuilder.AppendLine("  【积分变动】");
			foreach (ScoreChangeRecord item3 in scoreHistory.OrderByDescending((ScoreChangeRecord x) => x.Time))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder12 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(13, 5, stringBuilder2);
				handler.AppendLiteral("    [");
				handler.AppendFormatted(item3.Time, "HH:mm:ss");
				handler.AppendLiteral("] ");
				handler.AppendFormatted((item3.Delta >= 0) ? "+" : "");
				handler.AppendFormatted(item3.Delta);
				handler.AppendLiteral("  →");
				handler.AppendFormatted(item3.ScoreAfter);
				handler.AppendLiteral("分  ");
				handler.AppendFormatted(item3.Reason);
				stringBuilder12.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine(new string('=', 60));
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder13 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(22, 2, stringBuilder2);
		handler.AppendLiteral("统计: 共 ");
		handler.AppendFormatted(targets.Count);
		handler.AppendLiteral(" 名学生, 其中 ");
		handler.AppendFormatted(num);
		handler.AppendLiteral(" 名有违纪记录");
		stringBuilder13.AppendLine(ref handler);
		SaveAndNotify(stringBuilder.ToString(), "课堂报告_" + ts + ".txt", "文本文件|*.txt", targets.Count, num);
	}

	private void ExportAsHtml(List<DeviceInfo> targets, ExportConfigWindow cfg, string ts)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'/>");
		stringBuilder.AppendLine("<title>课堂报告</title><style>");
		stringBuilder.AppendLine("body{font-family:'Microsoft YaHei',sans-serif;max-width:960px;margin:20px auto;color:#333}");
		stringBuilder.AppendLine("h1{text-align:center;color:#1a5276}h2{color:#2c3e50;border-bottom:2px solid #3498db;padding-bottom:4px}");
		stringBuilder.AppendLine("table{width:100%;border-collapse:collapse;margin:8px 0 16px}");
		stringBuilder.AppendLine("th,td{border:1px solid #ddd;padding:6px 10px;text-align:left}th{background:#3498db;color:#fff}");
		stringBuilder.AppendLine("tr:nth-child(even){background:#f2f8fd}.info{color:#666;font-size:0.9em}");
		stringBuilder.AppendLine(".badge{display:inline-block;padding:2px 8px;border-radius:10px;font-size:0.85em;font-weight:bold}");
		stringBuilder.AppendLine(".score-high{background:#d4efdf;color:#1e8449}.score-mid{background:#fdebd0;color:#d68910}.score-low{background:#fadbd8;color:#c0392b}");
		stringBuilder.AppendLine(".section{background:#f9f9f9;border:1px solid #e0e0e0;border-radius:6px;padding:12px;margin-bottom:20px}");
		stringBuilder.AppendLine("details{margin-bottom:16px}details>summary{cursor:pointer;font-size:1.1em;font-weight:bold;color:#2c3e50;padding:8px 12px;background:#eaf2f8;border-radius:6px;border:1px solid #d0dce6}");
		stringBuilder.AppendLine("details>summary:hover{background:#d4e6f1}details[open]>summary{border-bottom-left-radius:0;border-bottom-right-radius:0}");
		stringBuilder.AppendLine("details>.section{border-top-left-radius:0;border-top-right-radius:0;margin-top:0;border-top:none}");
		stringBuilder.AppendLine("</style></head><body>");
		stringBuilder.AppendLine("<h1>\ud83d\udccb 课堂报告</h1>");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(46, 2, stringBuilder2);
		handler.AppendLiteral("<p class='info'>导出时间: ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
		handler.AppendLiteral(" &nbsp;|&nbsp; 学生数: ");
		handler.AppendFormatted(targets.Count);
		handler.AppendLiteral("</p>");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder.AppendLine("<h2>总览</h2><table><tr><th>姓名</th><th>学号</th><th>分组</th>");
		if (cfg.IncludeScore)
		{
			stringBuilder.Append("<th>积分</th>");
		}
		if (cfg.IncludeActivityStatus)
		{
			stringBuilder.Append("<th>活跃状态</th><th>累计空闲</th>");
		}
		stringBuilder.Append("<th>违纪次数</th>");
		stringBuilder.AppendLine("</tr>");
		foreach (DeviceInfo target in targets)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(31, 3, stringBuilder2);
			handler.AppendLiteral("<tr><td>");
			handler.AppendFormatted(Esc(target.StudentName));
			handler.AppendLiteral("</td><td>");
			handler.AppendFormatted(Esc(target.StudentId));
			handler.AppendLiteral("</td><td>");
			handler.AppendFormatted(Esc(target.GroupName));
			handler.AppendLiteral("</td>");
			stringBuilder4.Append(ref handler);
			if (cfg.IncludeScore)
			{
				string value = ((target.ClassroomScore >= 80) ? "score-high" : ((target.ClassroomScore >= 60) ? "score-mid" : "score-low"));
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(38, 2, stringBuilder2);
				handler.AppendLiteral("<td><span class='badge ");
				handler.AppendFormatted(value);
				handler.AppendLiteral("'>");
				handler.AppendFormatted(target.ClassroomScore);
				handler.AppendLiteral("分</span></td>");
				stringBuilder5.Append(ref handler);
			}
			if (cfg.IncludeActivityStatus)
			{
				string studentNumber = GetStudentNumber(target);
				int value2 = 0;
				if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
				{
					value2 = record.IdleTotalSeconds / 60;
				}
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(20, 2, stringBuilder2);
				handler.AppendLiteral("<td>");
				handler.AppendFormatted(Esc(target.IdleDisplayText));
				handler.AppendLiteral("</td><td>");
				handler.AppendFormatted(value2);
				handler.AppendLiteral("分钟</td>");
				stringBuilder6.Append(ref handler);
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder2);
			handler.AppendLiteral("<td>");
			handler.AppendFormatted(target.ViolationHistory.Count);
			handler.AppendLiteral("</td>");
			stringBuilder7.Append(ref handler);
			stringBuilder.AppendLine("</tr>");
		}
		stringBuilder.AppendLine("</table>");
		stringBuilder.AppendLine("<h2>学生详情</h2>");
		foreach (DeviceInfo target2 in targets)
		{
			if ((!cfg.IncludeViolations || target2.ViolationHistory.Count <= 0) && (!cfg.IncludeWindowTimeline || target2.WindowTimeline.Count <= 0) && (!cfg.IncludePerformance || !target2.HasPerformanceData) && (!cfg.IncludeScore || GetScoreHistory(target2).Count <= 0))
			{
				continue;
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(34, 2, stringBuilder2);
			handler.AppendLiteral("<details><summary>\ud83d\udcc4 ");
			handler.AppendFormatted(Esc(target2.StudentName));
			handler.AppendLiteral(" (");
			handler.AppendFormatted(Esc(target2.StudentId));
			handler.AppendLiteral(")</summary>");
			stringBuilder8.AppendLine(ref handler);
			stringBuilder.AppendLine("<div class='section'>");
			if (cfg.IncludeViolations && target2.ViolationHistory.Count > 0)
			{
				stringBuilder.AppendLine("<h3>违纪记录</h3><table><tr><th>时间</th><th>关键词</th><th>窗口</th><th>处理</th></tr>");
				foreach (ViolationRecord item in target2.ViolationHistory.OrderByDescending((ViolationRecord x) => x.Time))
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder9 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(45, 4, stringBuilder2);
					handler.AppendLiteral("<tr><td>");
					handler.AppendFormatted(item.Time, "HH:mm:ss");
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(Esc(item.MatchedWord));
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(Esc(item.WindowTitle));
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(Esc(item.Action));
					handler.AppendLiteral("</td></tr>");
					stringBuilder9.AppendLine(ref handler);
				}
				stringBuilder.AppendLine("</table>");
			}
			if (cfg.IncludeWindowTimeline && target2.WindowTimeline.Count > 0)
			{
				stringBuilder.AppendLine("<h3>窗口时间线</h3><table><tr><th>时间段</th><th>时长</th><th>窗口</th></tr>");
				foreach (WindowActivityRecord item2 in target2.WindowTimeline.OrderByDescending((WindowActivityRecord x) => x.StartTime))
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder10 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(36, 3, stringBuilder2);
					handler.AppendLiteral("<tr><td>");
					handler.AppendFormatted(Esc(item2.TimeRange));
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(Esc(item2.Duration));
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(Esc(item2.WindowTitle));
					handler.AppendLiteral("</td></tr>");
					stringBuilder10.AppendLine(ref handler);
				}
				stringBuilder.AppendLine("</table>");
			}
			if (cfg.IncludePerformance && target2.HasPerformanceData)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder11 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(18, 1, stringBuilder2);
				handler.AppendLiteral("<h3>性能</h3><p>");
				handler.AppendFormatted(Esc(target2.PerformanceSummary));
				handler.AppendLiteral("</p>");
				stringBuilder11.AppendLine(ref handler);
			}
			List<ScoreChangeRecord> scoreHistory = GetScoreHistory(target2);
			if (cfg.IncludeScore && scoreHistory.Count > 0)
			{
				stringBuilder.AppendLine("<h3>积分变动</h3><table><tr><th>时间</th><th>变动</th><th>结果</th><th>原因</th></tr>");
				foreach (ScoreChangeRecord item3 in scoreHistory.OrderByDescending((ScoreChangeRecord x) => x.Time))
				{
					string value3 = ((item3.Delta >= 0) ? "#27ae60" : "#e74c3c");
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder12 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(78, 6, stringBuilder2);
					handler.AppendLiteral("<tr><td>");
					handler.AppendFormatted(item3.Time, "HH:mm:ss");
					handler.AppendLiteral("</td><td style='color:");
					handler.AppendFormatted(value3);
					handler.AppendLiteral(";font-weight:bold'>");
					handler.AppendFormatted((item3.Delta >= 0) ? "+" : "");
					handler.AppendFormatted(item3.Delta);
					handler.AppendLiteral("</td><td>");
					handler.AppendFormatted(item3.ScoreAfter);
					handler.AppendLiteral("分</td><td>");
					handler.AppendFormatted(Esc(item3.Reason));
					handler.AppendLiteral("</td></tr>");
					stringBuilder12.AppendLine(ref handler);
				}
				stringBuilder.AppendLine("</table>");
			}
			stringBuilder.AppendLine("</div></details>");
		}
		stringBuilder.AppendLine("</body></html>");
		SaveAndNotify(stringBuilder.ToString(), "课堂报告_" + ts + ".html", "HTML 文件|*.html", targets.Count, targets.Count((DeviceInfo d) => d.ViolationHistory.Count > 0));
	}

	private void ExportAsXlsx(List<DeviceInfo> targets, ExportConfigWindow cfg, string ts)
	{
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			FileName = "课堂报告_" + ts + ".xlsx",
			Filter = "Excel 文件|*.xlsx",
			Title = "导出课堂报告"
		};
		if (saveFileDialog.ShowDialog() != true)
		{
			return;
		}
		using XLWorkbook xLWorkbook = new XLWorkbook();
		IXLWorksheet iXLWorksheet = xLWorkbook.AddWorksheet("总览");
		List<string> list = new List<string> { "姓名", "学号", "机器名", "IP", "分组" };
		if (cfg.IncludeScore)
		{
			list.Add("积分");
		}
		if (cfg.IncludeActivityStatus)
		{
			list.Add("活跃状态");
			list.Add("累计空闲(分钟)");
		}
		list.Add("违纪次数");
		for (int i = 0; i < list.Count; i++)
		{
			iXLWorksheet.Cell(1, i + 1).Value = list[i];
		}
		iXLWorksheet.Row(1).Style.Font.Bold = true;
		iXLWorksheet.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#3498db");
		iXLWorksheet.Row(1).Style.Font.FontColor = XLColor.White;
		int num = 2;
		foreach (DeviceInfo target in targets)
		{
			int column = 1;
			iXLWorksheet.Cell(num, column++).Value = target.StudentName;
			iXLWorksheet.Cell(num, column++).Value = target.StudentId;
			iXLWorksheet.Cell(num, column++).Value = target.MachineName;
			iXLWorksheet.Cell(num, column++).Value = target.IpAddress;
			iXLWorksheet.Cell(num, column++).Value = target.GroupName;
			if (cfg.IncludeScore)
			{
				iXLWorksheet.Cell(num, column++).Value = target.ClassroomScore;
			}
			if (cfg.IncludeActivityStatus)
			{
				iXLWorksheet.Cell(num, column++).Value = target.IdleDisplayText;
				string studentNumber = GetStudentNumber(target);
				int num2 = 0;
				if (!string.IsNullOrEmpty(studentNumber) && _scoreRegistry.TryGet(studentNumber, out StudentScoreRecord record) && record != null)
				{
					num2 = record.IdleTotalSeconds / 60;
				}
				iXLWorksheet.Cell(num, column++).Value = num2;
			}
			iXLWorksheet.Cell(num, column).Value = target.ViolationHistory.Count;
			num++;
		}
		iXLWorksheet.Columns().AdjustToContents();
		if (cfg.IncludeViolations)
		{
			IXLWorksheet iXLWorksheet2 = xLWorkbook.AddWorksheet("违纪记录");
			iXLWorksheet2.Cell(1, 1).Value = "姓名";
			iXLWorksheet2.Cell(1, 2).Value = "学号";
			iXLWorksheet2.Cell(1, 3).Value = "时间";
			iXLWorksheet2.Cell(1, 4).Value = "关键词";
			iXLWorksheet2.Cell(1, 5).Value = "窗口";
			iXLWorksheet2.Cell(1, 6).Value = "处理";
			iXLWorksheet2.Row(1).Style.Font.Bold = true;
			num = 2;
			foreach (DeviceInfo target2 in targets)
			{
				foreach (ViolationRecord item in target2.ViolationHistory.OrderByDescending((ViolationRecord x) => x.Time))
				{
					iXLWorksheet2.Cell(num, 1).Value = target2.StudentName;
					iXLWorksheet2.Cell(num, 2).Value = target2.StudentId;
					iXLWorksheet2.Cell(num, 3).Value = item.Time.ToString("HH:mm:ss");
					iXLWorksheet2.Cell(num, 4).Value = item.MatchedWord;
					iXLWorksheet2.Cell(num, 5).Value = item.WindowTitle;
					iXLWorksheet2.Cell(num, 6).Value = item.Action;
					num++;
				}
			}
			iXLWorksheet2.Columns().AdjustToContents();
		}
		if (cfg.IncludeWindowTimeline)
		{
			IXLWorksheet iXLWorksheet3 = xLWorkbook.AddWorksheet("窗口时间线");
			iXLWorksheet3.Cell(1, 1).Value = "姓名";
			iXLWorksheet3.Cell(1, 2).Value = "学号";
			iXLWorksheet3.Cell(1, 3).Value = "时间段";
			iXLWorksheet3.Cell(1, 4).Value = "时长";
			iXLWorksheet3.Cell(1, 5).Value = "窗口";
			iXLWorksheet3.Row(1).Style.Font.Bold = true;
			num = 2;
			foreach (DeviceInfo target3 in targets)
			{
				foreach (WindowActivityRecord item2 in target3.WindowTimeline.OrderByDescending((WindowActivityRecord x) => x.StartTime))
				{
					iXLWorksheet3.Cell(num, 1).Value = target3.StudentName;
					iXLWorksheet3.Cell(num, 2).Value = target3.StudentId;
					iXLWorksheet3.Cell(num, 3).Value = item2.TimeRange;
					iXLWorksheet3.Cell(num, 4).Value = item2.Duration;
					iXLWorksheet3.Cell(num, 5).Value = item2.WindowTitle;
					num++;
				}
			}
			iXLWorksheet3.Columns().AdjustToContents();
		}
		if (cfg.IncludeScore)
		{
			IXLWorksheet iXLWorksheet4 = xLWorkbook.AddWorksheet("积分变动");
			iXLWorksheet4.Cell(1, 1).Value = "姓名";
			iXLWorksheet4.Cell(1, 2).Value = "学号";
			iXLWorksheet4.Cell(1, 3).Value = "时间";
			iXLWorksheet4.Cell(1, 4).Value = "变动";
			iXLWorksheet4.Cell(1, 5).Value = "变动后分数";
			iXLWorksheet4.Cell(1, 6).Value = "原因";
			iXLWorksheet4.Row(1).Style.Font.Bold = true;
			num = 2;
			foreach (DeviceInfo target4 in targets)
			{
				foreach (ScoreChangeRecord item3 in from x in GetScoreHistory(target4)
					orderby x.Time descending
					select x)
				{
					iXLWorksheet4.Cell(num, 1).Value = target4.StudentName;
					iXLWorksheet4.Cell(num, 2).Value = target4.StudentId;
					iXLWorksheet4.Cell(num, 3).Value = item3.Time.ToString("HH:mm:ss");
					iXLWorksheet4.Cell(num, 4).Value = item3.Delta;
					iXLWorksheet4.Cell(num, 5).Value = item3.ScoreAfter;
					iXLWorksheet4.Cell(num, 6).Value = item3.Reason;
					num++;
				}
			}
			iXLWorksheet4.Columns().AdjustToContents();
		}
		xLWorkbook.SaveAs(saveFileDialog.FileName);
		int value = targets.Count((DeviceInfo d) => d.ViolationHistory.Count > 0);
		StyledMessageBox.Show($"报告已导出到:\n{saveFileDialog.FileName}\n共 {targets.Count} 名学生, {value} 名有违纪记录", "导出成功");
	}

	private void SaveAndNotify(string content, string fileName, string filter, int total, int violationCount)
	{
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			FileName = fileName,
			Filter = filter,
			Title = "导出课堂报告"
		};
		if (saveFileDialog.ShowDialog() == true)
		{
			File.WriteAllText(saveFileDialog.FileName, content, Encoding.UTF8);
			StyledMessageBox.Show($"报告已导出到:\n{saveFileDialog.FileName}\n共 {total} 名学生, {violationCount} 名有违纪记录", "导出成功");
		}
	}

	private static string Esc(string s)
	{
		return WebUtility.HtmlEncode(s ?? string.Empty);
	}

	[RelayCommand]
	private async Task ApproveExitAsync()
	{
		if (SelectedDevice == null)
		{
			StyledMessageBox.Show("请选择要批准退出的学生", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (SelectedDevice.Status != ClientStatus.ExitRequested)
		{
			StyledMessageBox.Show("该学生未申请退出", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			ExitApprovedMessage message = new ExitApprovedMessage
			{
				ClientId = "teacher-server"
			};
			await _tcpServer.SendToClientAsync(SelectedDevice.ClientId, message);
			_auditService.Log("批准退出", SelectedDevice.MachineName, SelectedDevice.StudentName);
			StatusText = "已批准 " + SelectedDevice.StudentName + " 退出";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("批准退出失败", ex);
			StyledMessageBox.Show("批准退出失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private async Task DenyExitAsync()
	{
		if (SelectedDevice == null)
		{
			StyledMessageBox.Show("请选择要拒绝的学生", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			ExitDeniedMessage message = new ExitDeniedMessage
			{
				ClientId = "teacher-server",
				Reason = "课堂进行中，暂时无法退出"
			};
			await _tcpServer.SendToClientAsync(SelectedDevice.ClientId, message);
			SelectedDevice.Status = ClientStatus.InClass;
			_auditService.Log("拒绝退出", SelectedDevice.MachineName, SelectedDevice.StudentName);
			StatusText = "已拒绝 " + SelectedDevice.StudentName + " 的退出申请";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("拒绝退出失败", ex);
			StyledMessageBox.Show("拒绝退出失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	public void CancelFileDistribution()
	{
		_fileDistributeCts?.Cancel();
	}

	[RelayCommand]
	private async Task DistributeFileAsync()
	{
		if (string.IsNullOrWhiteSpace(FileDistributePath) || !File.Exists(FileDistributePath))
		{
			StyledMessageBox.Show("请选择要分发的文件", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		_fileDistributeCts?.Cancel();
		_fileDistributeCts?.Dispose();
		_fileDistributeCts = new CancellationTokenSource();
		try
		{
			CancellationToken token = _fileDistributeCts.Token;
			List<string> targetIds = GetSelectedClientIds();
			string fileName = Path.GetFileName(FileDistributePath);
			long fileSize = new FileInfo(FileDistributePath).Length;
			await SendFileChunkedStreamAsync(targetIds, fileName, FileDistributePath, fileSize, null, null, token);
			_auditService.Log("文件分发", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"{fileName} ({fileSize / 1024}KB)");
			StatusText = "文件分发完成: " + fileName;
		}
		catch (OperationCanceledException)
		{
			StatusText = "文件分发已取消";
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("文件分发失败", ex2);
			StyledMessageBox.Show("文件分发失败: " + ex2.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		finally
		{
			_fileDistributeCts?.Dispose();
			_fileDistributeCts = null;
		}
	}

	public async Task DistributeMultipleFilesAsync(List<string> filePaths)
	{
		List<string> targetIds = GetSelectedClientIds();
		int success = 0;
		foreach (string filePath in filePaths)
		{
			try
			{
				if (File.Exists(filePath))
				{
					string fileName = Path.GetFileName(filePath);
					long fileSize = new FileInfo(filePath).Length;
					await SendFileChunkedStreamAsync(targetIds, fileName, filePath, fileSize);
					success++;
					_auditService.Log("文件分发", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"{fileName} ({fileSize / 1024}KB)");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("分发文件失败: " + filePath, ex);
			}
		}
		StatusText = $"文件分发完成: 成功 {success}/{filePaths.Count} 个文件";
	}

	private async Task SendFileChunkedStreamAsync(List<string> targetIds, string fileName, string filePath, long fileSize, Action<int>? progressCallback = null, Action<string>? blockProgressCallback = null, CancellationToken ct = default(CancellationToken), string? transferId = null)
	{
		if (fileSize <= 2097152)
		{
			ct.ThrowIfCancellationRequested();
			byte[] inArray = await File.ReadAllBytesAsync(filePath, ct);
			FileSubmitMessage message = new FileSubmitMessage
			{
				StudentName = "教师",
				FileName = fileName,
				FileSize = fileSize,
				FileData = Convert.ToBase64String(inArray),
				ClientId = "teacher-server",
				Type = CommandType.FilePrepare
			};
			await _tcpServer.SendToTargetsAsync(targetIds, message);
			progressCallback?.Invoke(100);
			blockProgressCallback?.Invoke("1/1 块, 100%");
			return;
		}
		if (transferId == null)
		{
			transferId = Guid.NewGuid().ToString("N").Substring(0, 16);
		}
		int totalChunks = (int)Math.Ceiling((double)fileSize / 2097152.0);
		blockProgressCallback?.Invoke($"0/{totalChunks} 块");
		using FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 2097152, useAsync: true);
		byte[] buffer = new byte[2097152];
		for (int i = 0; i < totalChunks; i++)
		{
			ct.ThrowIfCancellationRequested();
			int num = await fs.ReadAsync(buffer.AsMemory(0, 2097152), ct);
			if (num <= 0)
			{
				break;
			}
			await _tcpServer.SendBinaryFileChunkToTargetsAsync(targetIds, transferId, fileName, fileSize, i, totalChunks, buffer, 0, num, ct);
			int num2 = (i + 1) * 100 / totalChunks;
			progressCallback?.Invoke(num2);
			blockProgressCallback?.Invoke($"{i + 1}/{totalChunks} 块, {num2}%");
		}
		SimpleLogger.Info($"大文件分块发送完成: {fileName}, {totalChunks} 块, {fileSize} 字节");
	}

	public async Task DistributeFileP2PAsync(string filePath, Action<int>? progressCallback = null, Action<string>? blockProgressCallback = null, CancellationToken ct = default(CancellationToken), Action<string, string, int>? perStudentProgressCallback = null, Action<string, string, string, string, string, int>? s2sTransferCallback = null)
	{
		List<string> targetIds = GetSelectedClientIds();
		targetIds = ((targetIds.Count != 0) ? targetIds.Where((string id) => Devices.Any((DeviceInfo d) => d.ClientId == id && d.Status != ClientStatus.Offline)).ToList() : (from d in Devices
			where d.Status != ClientStatus.Offline && !d.IsVirtual
			select d.ClientId).ToList());
		if (targetIds.Count <= 2)
		{
			string fileName = Path.GetFileName(filePath);
			long length = new FileInfo(filePath).Length;
			await SendFileChunkedStreamAsync(targetIds, fileName, filePath, length, progressCallback, blockProgressCallback, ct);
			return;
		}
		string fileName2 = Path.GetFileName(filePath);
		long fileSize = new FileInfo(filePath).Length;
		int totalChunks = (int)Math.Ceiling((double)fileSize / 2097152.0);
		string transferId = Guid.NewGuid().ToString("N").Substring(0, 16);
		P2PDistributionTracker tracker = new P2PDistributionTracker
		{
			TransferId = transferId,
			FileName = fileName2,
			FilePath = filePath,
			FileSize = fileSize,
			TotalChunks = totalChunks,
			TargetClientIds = targetIds,
			OnPerStudentProgress = perStudentProgressCallback,
			OnS2STransferReport = s2sTransferCallback
		};
		foreach (string item2 in targetIds)
		{
			tracker.PeerChunkMap[item2] = new HashSet<int>();
		}
		_p2pTrackers[transferId] = tracker;
		int totalStudents = targetIds.Count;
		foreach (string item3 in targetIds)
		{
			_relayCompletionTcs[item3] = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		}
		object sync = new object();
		Queue<string> pending = new Queue<string>(targetIds);
		Queue<string> idlePeerSources = new Queue<string>();
		Dictionary<string, string> targetToSource = new Dictionary<string, string>();
		Dictionary<string, DateTime> relayStartTimes = new Dictionary<string, DateTime>();
		List<Task> teacherSendTasks = new List<Task>();
		HashSet<string> remaining = new HashSet<string>(targetIds);
		SemaphoreSlim teacherSlots = new SemaphoreSlim(2, 2);
		try
		{
			_ = 1;
			try
			{
				await RelayCoordinatorLoop();
			}
			finally
			{
				foreach (string item4 in targetIds)
				{
					_relayCompletionTcs.TryRemove(item4, out TaskCompletionSource<bool> _);
					_relayEarlyFail.TryRemove(item4, out var _);
					_relayLastProgressTime.TryRemove(item4, out var _);
				}
				progressCallback?.Invoke(100);
				tracker.CompletedAt = DateTime.Now;
				_p2pTrackers.TryRemove(transferId, out P2PDistributionTracker _);
				_p2pTrackerHistory.Add(tracker);
				SimpleLogger.Info($"[Relay] 分发完成: {fileName2} ({tracker.CompletedPeers.Count}/{totalStudents})");
			}
		}
		finally
		{
			if (teacherSlots != null)
			{
				((IDisposable)teacherSlots).Dispose();
			}
		}
		void Dispatch()
		{
			List<string> list = new List<string>();
			while (true)
			{
				string target = null;
				string text = null;
				bool flag = false;
				lock (sync)
				{
					if (pending.Count == 0)
					{
						{
							foreach (string item5 in list)
							{
								idlePeerSources.Enqueue(item5);
							}
							break;
						}
					}
					while (idlePeerSources.Count > 0)
					{
						string cand = idlePeerSources.Dequeue();
						if (Devices.Any((DeviceInfo d) => d.ClientId == cand && d.Status != ClientStatus.Offline))
						{
							if (tracker.PeerPorts.GetValueOrDefault(cand, 0) > 0)
							{
								text = cand;
								break;
							}
							list.Add(cand);
						}
					}
					if (text != null)
					{
						target = pending.Dequeue();
					}
					else
					{
						if (!teacherSlots.Wait(0))
						{
							{
								foreach (string item6 in list)
								{
									idlePeerSources.Enqueue(item6);
								}
								break;
							}
						}
						flag = true;
						target = pending.Dequeue();
					}
				}
				if (flag)
				{
					StartTeacherSend(target);
				}
				else
				{
					StartPeerRelay(text, target);
				}
			}
		}
		async Task RelayCoordinatorLoop()
		{
			Dispatch();
			while (true)
			{
				lock (sync)
				{
					if (remaining.Count == 0)
					{
						break;
					}
				}
				if (ct.IsCancellationRequested)
				{
					break;
				}
				await Task.Delay(150, ct);
				List<string> list;
				lock (sync)
				{
					list = remaining.Where((string id) => _relayCompletionTcs[id].Task.IsCompletedSuccessfully).ToList();
				}
				foreach (string completedId in list)
				{
					string value5 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == completedId)?.DisplayName ?? completedId;
					lock (sync)
					{
						remaining.Remove(completedId);
						relayStartTimes.Remove(completedId);
						if (targetToSource.TryGetValue(completedId, out string src))
						{
							targetToSource.Remove(completedId);
							if (src != "teacher-server" && Devices.Any((DeviceInfo d) => d.ClientId == src && d.Status != ClientStatus.Offline))
							{
								idlePeerSources.Enqueue(src);
							}
						}
						idlePeerSources.Enqueue(completedId);
					}
					int count = tracker.CompletedPeers.Count;
					progressCallback?.Invoke(count * 100 / totalStudents);
					blockProgressCallback?.Invoke($"完成 {count}/{totalStudents}：{value5}");
				}
				List<string> list2;
				lock (sync)
				{
					list2 = (from kvp in relayStartTimes
						where remaining.Contains(kvp.Key) && !_relayCompletionTcs[kvp.Key].Task.IsCompletedSuccessfully && (_relayEarlyFail.ContainsKey(kvp.Key) || (DateTime.Now - kvp.Value).TotalMinutes > 20.0 || ((!_relayLastProgressTime.TryGetValue(kvp.Key, out var value8)) ? ((DateTime.Now - kvp.Value).TotalMinutes > 3.0) : ((DateTime.Now - value8).TotalMinutes > 3.0)))
						select kvp.Key).ToList();
				}
				foreach (string toId in list2)
				{
					string text = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == toId)?.DisplayName ?? toId;
					_relayEarlyFail.TryRemove(toId, out var _);
					_relayLastProgressTime.TryRemove(toId, out var _);
					lock (sync)
					{
						relayStartTimes.Remove(toId);
						if (targetToSource.TryGetValue(toId, out string src2))
						{
							targetToSource.Remove(toId);
							if (src2 != "teacher-server" && Devices.Any((DeviceInfo d) => d.ClientId == src2 && d.Status != ClientStatus.Offline))
							{
								idlePeerSources.Enqueue(src2);
							}
						}
						if (remaining.Contains(toId) && !pending.Contains(toId))
						{
							pending.Enqueue(toId);
						}
					}
					SimpleLogger.Warn("[Relay] " + text + " 接力超时/失败，退回队列重新分配");
				}
				Dispatch();
			}
			if (teacherSendTasks.Count > 0)
			{
				try
				{
					await Task.WhenAll(teacherSendTasks);
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex2)
				{
					SimpleLogger.Warn("[Relay] 教师直发任务异常: " + ex2.Message);
				}
			}
		}
		void StartPeerRelay(string sourceId, string target)
		{
			string text = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == sourceId)?.DisplayName ?? sourceId;
			string text2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == target)?.DisplayName ?? target;
			int valueOrDefault = tracker.PeerPorts.GetValueOrDefault(sourceId, 0);
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == sourceId);
			if (deviceInfo == null || valueOrDefault <= 0)
			{
				SimpleLogger.Warn($"[Relay] {text} 无 P2P 端口，{text2} 退回队列");
				lock (sync)
				{
					pending.Enqueue(target);
					return;
				}
			}
			SimpleLogger.Debug($"[Relay] {text} → {text2}（源IP={deviceInfo.IpAddress} 端口={valueOrDefault}）");
			blockProgressCallback?.Invoke(text + " → " + text2);
			s2sTransferCallback?.Invoke(sourceId, text, target, text2, fileName2, 0);
			lock (sync)
			{
				targetToSource[target] = sourceId;
				relayStartTimes[target] = DateTime.Now;
			}
			P2PChunkRequestMessage message = new P2PChunkRequestMessage
			{
				ClientId = "teacher-server",
				TransferId = transferId,
				FileName = fileName2,
				FileSize = fileSize,
				TotalChunks = totalChunks,
				RequestedChunks = Enumerable.Range(0, totalChunks).ToList(),
				SourcePeer = new PeerTarget
				{
					ClientId = sourceId,
					IpAddress = deviceInfo.IpAddress,
					Port = valueOrDefault
				}
			};
			_tcpServer.SendToClientAsync(target, message, ct);
		}
		void StartTeacherSend(string target)
		{
			string disp = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == target)?.DisplayName ?? target;
			SimpleLogger.Debug("[Relay] 教师 → " + disp);
			blockProgressCallback?.Invoke("教师 → " + disp);
			lock (sync)
			{
				relayStartTimes[target] = DateTime.Now;
			}
			Task item = Task.Run(async delegate
			{
				try
				{
					await SendFileChunkedStreamAsync(new List<string> { target }, fileName2, filePath, fileSize, delegate(int p)
					{
						perStudentProgressCallback?.Invoke(target, disp, p);
					}, null, ct, transferId);
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex2)
				{
					SimpleLogger.Warn("[Relay] 教师直发 " + disp + " 异常: " + ex2.Message);
				}
				finally
				{
					teacherSlots.Release();
				}
			}, ct);
			teacherSendTasks.Add(item);
		}
	}

	private async Task BackfillChunksAsync(P2PDistributionTracker tracker, string clientId, List<int> chunkIndices, CancellationToken ct)
	{
		try
		{
			using FileStream fs = new FileStream(tracker.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 2097152, useAsync: true);
			await BackfillChunksWithStreamAsync(tracker, clientId, chunkIndices, fs, ct);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("教师批量补发失败: client=" + clientId + ", " + ex.Message);
		}
	}

	private async Task BackfillChunksWithStreamAsync(P2PDistributionTracker tracker, string clientId, List<int> chunkIndices, FileStream fs, CancellationToken ct)
	{
		byte[] buffer = new byte[2097152];
		foreach (int chunkIndex in chunkIndices)
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				long offset = (long)chunkIndex * 2097152L;
				fs.Seek(offset, SeekOrigin.Begin);
				int num = await fs.ReadAsync(buffer.AsMemory(0, 2097152), ct);
				if (num > 0)
				{
					await _tcpServer.SendBinaryFileChunkToTargetsAsync(new List<string> { clientId }, tracker.TransferId, tracker.FileName, tracker.FileSize, chunkIndex, tracker.TotalChunks, buffer, 0, num, ct);
					tracker.PeerChunkMap.GetValueOrDefault(clientId)?.Add(chunkIndex);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn($"教师补发分块失败: chunk={chunkIndex}, client={clientId}, {ex.Message}");
			}
		}
	}

	private void HandleP2PChunkMap(string clientId, P2PChunkMapMessage msg)
	{
		if (!_p2pTrackers.TryGetValue(msg.TransferId, out P2PDistributionTracker value))
		{
			return;
		}
		if (!value.PeerChunkMap.ContainsKey(clientId))
		{
			value.PeerChunkMap[clientId] = new HashSet<int>();
		}
		foreach (int ownedChunk in msg.OwnedChunks)
		{
			value.PeerChunkMap[clientId].Add(ownedChunk);
		}
		if (msg.P2PListenPort > 0)
		{
			value.PeerPorts[clientId] = msg.P2PListenPort;
		}
		if (value.PeerChunkMap[clientId].Count >= value.TotalChunks)
		{
			value.CompletedPeers.TryAdd(clientId, value: true);
		}
		if (value.OnPerStudentProgress != null && value.TotalChunks > 0)
		{
			int arg = value.PeerChunkMap[clientId].Count * 100 / value.TotalChunks;
			string arg2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.DisplayName ?? clientId;
			value.OnPerStudentProgress(clientId, arg2, arg);
		}
	}

	private void HandleP2PChunkComplete(string clientId, P2PChunkCompleteMessage msg)
	{
		if (!_p2pTrackers.TryGetValue(msg.TransferId, out P2PDistributionTracker value))
		{
			return;
		}
		value.CompletedPeers.TryAdd(clientId, value: true);
		if (!value.PeerChunkMap.ContainsKey(clientId))
		{
			value.PeerChunkMap[clientId] = new HashSet<int>();
		}
		for (int i = 0; i < value.TotalChunks; i++)
		{
			value.PeerChunkMap[clientId].Add(i);
		}
		SimpleLogger.Debug($"P2P分发: {clientId} 已完成 {msg.FileName} ({value.CompletedPeers.Count}/{value.TargetClientIds.Count})");
		if (value.OnPerStudentProgress != null)
		{
			string arg = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId)?.DisplayName ?? clientId;
			value.OnPerStudentProgress(clientId, arg, 100);
		}
		if (_relayCompletionTcs.TryGetValue(clientId, out TaskCompletionSource<bool> value2))
		{
			value2.TrySetResult(result: true);
		}
	}

	private void HandleP2PTransferReport(string receiverClientId, P2PTransferReportMessage msg)
	{
		if (!_p2pTrackers.TryGetValue(msg.TransferId, out P2PDistributionTracker value))
		{
			return;
		}
		if (msg.ChunksFetched == 0 && msg.TotalOwned == 0)
		{
			string value2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == receiverClientId)?.DisplayName ?? receiverClientId;
			string value3 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == msg.SourceClientId)?.DisplayName ?? msg.SourceClientId;
			SimpleLogger.Warn($"[Relay] {value2} P2P接力彻底失败（来自 {value3}），标记快速补发");
			_relayEarlyFail[receiverClientId] = true;
			return;
		}
		_relayLastProgressTime[receiverClientId] = DateTime.Now;
		value.S2STransferMap.GetOrAdd(receiverClientId, (string _) => new ConcurrentDictionary<string, int>()).AddOrUpdate(msg.SourceClientId, msg.ChunksFetched, (string _, int old) => old + msg.ChunksFetched);
		if (value.OnS2STransferReport != null)
		{
			string arg = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == msg.SourceClientId)?.DisplayName ?? msg.SourceClientId;
			string arg2 = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == receiverClientId)?.DisplayName ?? receiverClientId;
			int arg3 = ((msg.TotalChunks > 0) ? (msg.TotalOwned * 100 / msg.TotalChunks) : 0);
			value.OnS2STransferReport(msg.SourceClientId, arg, receiverClientId, arg2, msg.FileName, arg3);
		}
	}

	public async Task DistributeFileWithProgressAsync(string filePath, Action<int> progressCallback, Action<string>? blockProgressCallback = null, CancellationToken ct = default(CancellationToken), Action<string, string, int>? perStudentProgressCallback = null, Action<string, string, string, string, string, int>? s2sTransferCallback = null)
	{
		List<string> targetIds = GetSelectedClientIds();
		if (targetIds.Count > 0)
		{
			targetIds = targetIds.Where((string id) => Devices.Any((DeviceInfo d) => d.ClientId == id && d.Status != ClientStatus.Offline)).ToList();
		}
		string fileName = Path.GetFileName(filePath);
		long fileSize = new FileInfo(filePath).Length;
		int num = ((targetIds.Count > 0) ? targetIds.Count : Devices.Count((DeviceInfo d) => d.Status != ClientStatus.Offline && !d.IsVirtual));
		if (fileSize <= 2097152 || num <= 2)
		{
			await SendFileChunkedStreamAsync(targetIds, fileName, filePath, fileSize, progressCallback, blockProgressCallback, ct);
		}
		else
		{
			await DistributeFileP2PAsync(filePath, progressCallback, blockProgressCallback, ct, perStudentProgressCallback, s2sTransferCallback);
		}
		_auditService.Log("文件分发", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"{fileName} ({fileSize / 1024}KB)");
		StatusText = "文件分发完成: " + fileName;
	}

	[RelayCommand]
	private async Task CollectHomeworkAsync()
	{
		if (string.IsNullOrWhiteSpace(HomeworkTitle))
		{
			StyledMessageBox.Show("请输入作业标题", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			List<string> targetIds = new List<string>();
			FileCollectRequestMessage fileCollectRequestMessage = new FileCollectRequestMessage
			{
				Title = HomeworkTitle,
				Deadline = DateTime.Now.AddHours(2.0),
				CollectionId = Guid.NewGuid().ToString("N"),
				TargetClientIds = targetIds,
				ClientId = "teacher-server",
				CollectMode = HomeworkCollectMode,
				NamingMode = HomeworkNamingMode,
				MaxFileSizeMB = HomeworkMaxFileSizeMB
			};
			_homeworkCollectionId = fileCollectRequestMessage.CollectionId;
			_homeworkSubmissionDeadline = fileCollectRequestMessage.Deadline;
			string path = string.Join("_", HomeworkTitle.Split(Path.GetInvalidFileNameChars()));
			HomeworkSavePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "收集的作业", path);
			if (!Directory.Exists(HomeworkSavePath))
			{
				Directory.CreateDirectory(HomeworkSavePath);
			}
			HomeworkSubmissions.Clear();
			CollectedFiles.Clear();
			foreach (DeviceInfo item in (targetIds.Count > 0) ? Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList() : Devices.ToList())
			{
				ObservableCollection<HomeworkSubmissionInfo> homeworkSubmissions = HomeworkSubmissions;
				HomeworkSubmissionInfo homeworkSubmissionInfo = new HomeworkSubmissionInfo();
				homeworkSubmissionInfo.ClientId = item.ClientId;
				HomeworkSubmissionInfo homeworkSubmissionInfo2 = homeworkSubmissionInfo;
				homeworkSubmissionInfo2.DisplayName = HomeworkNamingMode switch
				{
					"HostNameStudentName" => string.IsNullOrEmpty(item.MachineName) ? item.StudentName : (string.IsNullOrEmpty(item.StudentName) ? item.MachineName : (item.MachineName + "-" + item.StudentName)), 
					"HostName" => item.MachineName, 
					"IpAddress" => item.IpAddress, 
					_ => item.StudentName, 
				};
				homeworkSubmissionInfo.StudentId = item.StudentId;
				homeworkSubmissionInfo.StudentName = item.StudentName;
				homeworkSubmissionInfo.HostName = item.MachineName;
				homeworkSubmissionInfo.IpAddress = item.IpAddress;
				homeworkSubmissionInfo.IsAbsent = item.IsVirtual;
				homeworkSubmissions.Add(homeworkSubmissionInfo);
			}
			IsCollectingHomework = true;
			SortHomeworkSubmissions();
			ActiveSidebarPanel = "homework";
			await _tcpServer.SendToTargetsAsync(targetIds, fileCollectRequestMessage);
			_auditService.Log("收集作业", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), HomeworkTitle);
			StatusText = $"已发起作业收集: {HomeworkTitle} ({HomeworkSubmissions.Count((HomeworkSubmissionInfo s) => s.HasSubmitted)}/{HomeworkSubmissions.Count})";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("收集作业失败", ex);
			StyledMessageBox.Show("收集作业失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[RelayCommand]
	private void StopCollectingHomework()
	{
		if (StyledMessageBox.Show("确定要结束当前的作业收集吗？", "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		IsCollectingHomework = false;
		_homeworkSubmissionDeadline = DateTime.Now.AddMinutes(10.0);
		int value = HomeworkSubmissions.Count((HomeworkSubmissionInfo s) => s.HasSubmitted);
		StatusText = $"作业收集已结束，保留 10 分钟补交: {HomeworkTitle} (共 {value}/{HomeworkSubmissions.Count} 人提交)";
		_tcpServer.BroadcastAsync(new FileCollectRequestMessage
		{
			Title = HomeworkTitle,
			Deadline = _homeworkSubmissionDeadline,
			CollectionId = _homeworkCollectionId,
			IsSubmissionGracePeriod = true,
			CollectMode = HomeworkCollectMode,
			NamingMode = HomeworkNamingMode,
			MaxFileSizeMB = HomeworkMaxFileSizeMB,
			ClientId = "teacher-server"
		});
		try
		{
			if (string.IsNullOrEmpty(HomeworkSavePath) || !Directory.Exists(HomeworkSavePath))
			{
				return;
			}
			Dictionary<string, string> studentClassMap = (from a in AttendanceStudents
				where !string.IsNullOrEmpty(a.StudentNumber)
				group a by a.StudentNumber).ToDictionary<IGrouping<string, AttendanceStudentInfo>, string, string>((IGrouping<string, AttendanceStudentInfo> g) => g.Key, (IGrouping<string, AttendanceStudentInfo> g) => g.First().ClassName, StringComparer.OrdinalIgnoreCase);
			List<(HomeworkSubmissionInfo, string)> list = (from x in HomeworkSubmissions.Select(delegate(HomeworkSubmissionInfo s)
				{
					string value4;
					string item2 = ((!string.IsNullOrEmpty(s.StudentId) && studentClassMap.TryGetValue(s.StudentId, out value4)) ? value4 : (Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == s.ClientId)?.ClassName ?? "未分班"));
					return (Submission: s, ClassName: item2);
				})
				orderby x.ClassName
				select x).ThenBy<(HomeworkSubmissionInfo, string), string>(((HomeworkSubmissionInfo Submission, string ClassName) x) => x.Submission.StudentId, StringComparer.OrdinalIgnoreCase).ToList();
			StringBuilder stringBuilder = new StringBuilder();
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 1, stringBuilder2);
			handler.AppendLiteral("作业: ");
			handler.AppendFormatted(HomeworkTitle);
			stringBuilder3.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
			handler.AppendLiteral("收集时间: ");
			handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
			stringBuilder4.AppendLine(ref handler);
			IEnumerable<string> values = from x in list
				group x by x.Item2 into g
				select $"{g.Key}: {g.Count(((HomeworkSubmissionInfo Submission, string ClassName) x) => x.Submission.HasSubmitted)}/{g.Count()}";
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(11, 3, stringBuilder2);
			handler.AppendLiteral("总提交情况: ");
			handler.AppendFormatted(value);
			handler.AppendLiteral("/");
			handler.AppendFormatted(HomeworkSubmissions.Count);
			handler.AppendLiteral(" (");
			handler.AppendFormatted(string.Join(", ", values));
			handler.AppendLiteral(")");
			stringBuilder5.AppendLine(ref handler);
			stringBuilder.AppendLine(new string('-', 75));
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(0, 5, stringBuilder2);
			handler.AppendFormatted<string>("班级", -18);
			handler.AppendFormatted<string>("学号", -15);
			handler.AppendFormatted<string>("姓名", -12);
			handler.AppendFormatted<string>("状态", -8);
			handler.AppendFormatted<string>("提交时间", -20);
			stringBuilder6.AppendLine(ref handler);
			stringBuilder.AppendLine(new string('-', 75));
			foreach (var item3 in list)
			{
				HomeworkSubmissionInfo item = item3.Item1;
				string value2 = (item.IsAbsent ? "缺席" : (item.HasSubmitted ? "已交" : "未交"));
				string value3 = ((item.HasSubmitted && item.LastSubmitTime.HasValue) ? item.LastSubmitTime.Value.ToString("yyyy-MM-dd HH:mm:ss") : "");
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(0, 5, stringBuilder2);
				handler.AppendFormatted<string>(item3.Item2, -18);
				handler.AppendFormatted<string>(item.StudentId, -15);
				handler.AppendFormatted<string>(item.StudentName, -12);
				handler.AppendFormatted<string>(value2, -8);
				handler.AppendFormatted<string>(value3, -20);
				stringBuilder7.AppendLine(ref handler);
			}
			string text = Path.Combine(HomeworkSavePath, "提交名单.txt");
			File.WriteAllText(text, stringBuilder.ToString(), Encoding.UTF8);
			SimpleLogger.Info("作业提交名单已导出: " + text);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("导出作业提交名单失败", ex);
		}
	}

	public void MarkIdleModeCustomIfModified()
	{
		if (!_isApplyingIdleProfile && IdleDetectMode != "custom")
		{
			IdleDetectMode = "custom";
			_config.IdleDetectMode = "custom";
			_config.Save();
			IdleSchemeSyncStatusText = "当前状态: 本地自定义方案 (已微调)";
			StatusText = "已根据当前参数微调自动切换为【\ud83d\udee0 自定义模式】";
		}
	}

	public IdleSchemeProfile ExportIdleSchemeProfile()
	{
		return new IdleSchemeProfile
		{
			MonitorStudentIdle = MonitorStudentIdle,
			IdlePenaltyDelayMinutes = IdlePenaltyDelayMinutes,
			IdlePenaltyPoints = IdlePenaltyPoints,
			IdlePenaltyIntervalMinutes = IdlePenaltyIntervalMinutes,
			ActiveRewardMinutes = ActiveRewardMinutes,
			ActiveRewardPoints = ActiveRewardPoints,
			EnableScheme1 = EnableScheme1,
			EnableScheme2 = EnableScheme2,
			EnableScheme3 = EnableScheme3,
			EnableScheme9 = EnableScheme9,
			EnableScheme10 = EnableScheme10,
			EnableSchemeABCCombined = EnableSchemeABCCombined,
			SchemeACoverageThreshold = SchemeACoverageThreshold,
			SchemeAMouseRangeThreshold = SchemeAMouseRangeThreshold,
			SchemeBRhythmThreshold = SchemeBRhythmThreshold,
			SchemeBFewKeysThreshold = SchemeBFewKeysThreshold,
			SchemeBFewKeysCombineMouse = SchemeBFewKeysCombineMouse,
			SchemeBFewKeysMouseThreshold = SchemeBFewKeysMouseThreshold,
			SchemeBSameKeyRatio = SchemeBSameKeyRatio,
			SchemeBLongHoldMs = SchemeBLongHoldMs,
			SchemeCSwitchThreshold = SchemeCSwitchThreshold,
			SchemeCSwitchMinThreshold = SchemeCSwitchMinThreshold,
			IdleExcludeApps = (IdleExcludeApps ?? string.Empty),
			IdleOnlyApps = (IdleOnlyApps ?? string.Empty),
			SchemeIDeductPoints = SchemeIDeductPoints,
			SchemeICooldownMinutes = SchemeICooldownMinutes,
			EnableImmediateDeductOnABCCombined = EnableImmediateDeductOnABCCombined,
			PauseIdlePenaltyWhileScriptSuspected = PauseIdlePenaltyWhileScriptSuspected,
			EnableClickFrequencyDetection = EnableClickFrequencyDetection,
			ClickFrequency20SecThreshold = ClickFrequency20SecThreshold,
			PeakClicksPerSecondThreshold = PeakClicksPerSecondThreshold,
			ClickFrequency5SecThreshold = ClickFrequency5SecThreshold,
			ClickFrequencyWarningBufferSeconds = ClickFrequencyWarningBufferSeconds,
			EnableIdleActiveTimeWindow = EnableIdleActiveTimeWindow,
			IdleActiveTimeRanges = (IdleActiveTimeRanges ?? string.Empty),
			EnableIdleBreakTimeSkip = EnableIdleBreakTimeSkip,
			IdleBreakTimeRanges = (IdleBreakTimeRanges ?? string.Empty),
			IdleDetectMode = IdleDetectMode
		};
	}

	public void ApplyIdleSchemeProfile(IdleSchemeProfile p, bool isFromServer = false)
	{
		_isApplyingIdleProfile = true;
		try
		{
			if (isFromServer)
			{
				IdleDetectMode = ((p.IdleDetectMode == "strict" || p.IdleDetectMode == "lenient") ? p.IdleDetectMode : "custom");
			}
			else
			{
				IdleDetectMode = ((!string.IsNullOrEmpty(p.IdleDetectMode)) ? p.IdleDetectMode : "lenient");
			}
			MonitorStudentIdle = p.MonitorStudentIdle;
			IdlePenaltyDelayMinutes = ((p.IdlePenaltyDelayMinutes > 0) ? p.IdlePenaltyDelayMinutes : 8);
			IdlePenaltyPoints = ((p.IdlePenaltyPoints > 0) ? p.IdlePenaltyPoints : 5);
			IdlePenaltyIntervalMinutes = ((p.IdlePenaltyIntervalMinutes > 0) ? p.IdlePenaltyIntervalMinutes : 5);
			ActiveRewardMinutes = ((p.ActiveRewardMinutes > 0) ? p.ActiveRewardMinutes : 5);
			ActiveRewardPoints = ((p.ActiveRewardPoints >= 0) ? p.ActiveRewardPoints : 2);
			EnableScheme1 = p.EnableScheme1;
			EnableScheme2 = p.EnableScheme2;
			EnableScheme3 = p.EnableScheme3;
			EnableScheme9 = p.EnableScheme9;
			EnableScheme10 = p.EnableScheme10;
			EnableSchemeABCCombined = p.EnableSchemeABCCombined;
			SchemeACoverageThreshold = p.SchemeACoverageThreshold;
			SchemeAMouseRangeThreshold = p.SchemeAMouseRangeThreshold;
			SchemeBRhythmThreshold = p.SchemeBRhythmThreshold;
			SchemeBFewKeysThreshold = p.SchemeBFewKeysThreshold;
			SchemeBFewKeysCombineMouse = p.SchemeBFewKeysCombineMouse;
			SchemeBFewKeysMouseThreshold = ((p.SchemeBFewKeysMouseThreshold > 0) ? p.SchemeBFewKeysMouseThreshold : 5);
			SchemeBSameKeyRatio = p.SchemeBSameKeyRatio;
			SchemeBLongHoldMs = p.SchemeBLongHoldMs;
			SchemeCSwitchThreshold = p.SchemeCSwitchThreshold;
			SchemeCSwitchMinThreshold = p.SchemeCSwitchMinThreshold;
			IdleExcludeApps = p.IdleExcludeApps ?? string.Empty;
			IdleOnlyApps = p.IdleOnlyApps ?? string.Empty;
			SchemeIDeductPoints = p.SchemeIDeductPoints;
			SchemeICooldownMinutes = p.SchemeICooldownMinutes;
			EnableImmediateDeductOnABCCombined = p.EnableImmediateDeductOnABCCombined;
			PauseIdlePenaltyWhileScriptSuspected = p.PauseIdlePenaltyWhileScriptSuspected;
			EnableClickFrequencyDetection = p.EnableClickFrequencyDetection;
			ClickFrequency20SecThreshold = ((p.ClickFrequency20SecThreshold > 0) ? p.ClickFrequency20SecThreshold : 60);
			PeakClicksPerSecondThreshold = ((p.PeakClicksPerSecondThreshold > 0) ? p.PeakClicksPerSecondThreshold : 6);
			ClickFrequency5SecThreshold = ((p.ClickFrequency5SecThreshold > 0) ? p.ClickFrequency5SecThreshold : 15);
			ClickFrequencyWarningBufferSeconds = ((p.ClickFrequencyWarningBufferSeconds >= 0) ? p.ClickFrequencyWarningBufferSeconds : 10);
			EnableIdleActiveTimeWindow = p.EnableIdleActiveTimeWindow;
			IdleActiveTimeRanges = p.IdleActiveTimeRanges ?? "08:10-12:00, 13:00-16:30";
			EnableIdleBreakTimeSkip = p.EnableIdleBreakTimeSkip;
			IdleBreakTimeRanges = p.IdleBreakTimeRanges ?? "10:10-10:40, 15:00-15:10";
			_config.IdleDetectMode = IdleDetectMode;
			_config.Save();
		}
		finally
		{
			_isApplyingIdleProfile = false;
		}
	}

	public static (int validCount, List<string> invalidSegments) ValidateIdleBreakTimeRanges(string? raw)
	{
		List<string> list = new List<string>();
		int num = 0;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return (validCount: 0, invalidSegments: list);
		}
		string[] array = raw.Split(new char[6] { ',', '，', ';', '；', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (!string.IsNullOrEmpty(text))
			{
				if (TryParseBreakTimeSegment(text, out var _, out var _))
				{
					num++;
				}
				else
				{
					list.Add(text);
				}
			}
		}
		return (validCount: num, invalidSegments: list);
	}

	private static bool TryParseBreakTimeSegment(string seg, out TimeSpan start, out TimeSpan end)
	{
		start = TimeSpan.Zero;
		end = TimeSpan.Zero;
		string[] array = seg.Trim().Replace('：', ':').Replace('~', '-')
			.Replace('～', '-')
			.Replace('至', '-')
			.Split('-', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length != 2)
		{
			return false;
		}
		if (!TryParseHourMinute(array[0].Trim(), out start) || !TryParseHourMinute(array[1].Trim(), out end))
		{
			return false;
		}
		return start != end;
	}

	private static bool TryParseHourMinute(string token, out TimeSpan time)
	{
		time = TimeSpan.Zero;
		string[] array = token.Split(':');
		if (array.Length != 2)
		{
			return false;
		}
		if (array[0].Length < 1 || array[0].Length > 2 || array[1].Length != 2)
		{
			return false;
		}
		if (!int.TryParse(array[0], out var result) || !int.TryParse(array[1], out var result2))
		{
			return false;
		}
		if (result < 0 || result > 23 || result2 < 0 || result2 > 59)
		{
			return false;
		}
		time = new TimeSpan(result, result2, 0);
		return true;
	}

	private static bool IsTimeInRanges(DateTime now, string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return false;
		}
		TimeSpan timeOfDay = now.TimeOfDay;
		string[] array = raw.Split(new char[6] { ',', '，', ';', '；', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			if (!TryParseBreakTimeSegment(array[i], out var start, out var end))
			{
				continue;
			}
			if (start < end)
			{
				if (timeOfDay >= start && timeOfDay < end)
				{
					return true;
				}
			}
			else if (start > end && (timeOfDay >= start || timeOfDay < end))
			{
				return true;
			}
		}
		return false;
	}

	public void RefreshIdleTimeScheduleBadge()
	{
		if (!MonitorStudentIdle)
		{
			IsIdleTimeExemptActive = false;
			return;
		}
		DateTime now = DateTime.Now;
		if (EnableIdleBreakTimeSkip && IsTimeInRanges(now, IdleBreakTimeRanges))
		{
			IsIdleTimeExemptActive = true;
			IdleTimeExemptBadgeText = "☕ 课间免检中";
			IdleTimeExemptBadgeToolTip = "当前处于课间免检时段（" + IdleBreakTimeRanges + "），已自动暂停空闲/缺席扣分并清零连续空闲计时。";
		}
		else if (EnableIdleActiveTimeWindow && ValidateIdleBreakTimeRanges(IdleActiveTimeRanges).validCount > 0 && !IsTimeInRanges(now, IdleActiveTimeRanges))
		{
			IsIdleTimeExemptActive = true;
			IdleTimeExemptBadgeText = "⏸ 非检测时段";
			IdleTimeExemptBadgeToolTip = "当前不在允许的检测时段（" + IdleActiveTimeRanges + "）内，已自动暂停空闲/缺席扣分。";
		}
		else
		{
			IsIdleTimeExemptActive = false;
		}
	}

	public bool IsInIdleBreakTime(DateTime now)
	{
		if (EnableIdleBreakTimeSkip && IsTimeInRanges(now, IdleBreakTimeRanges))
		{
			return true;
		}
		if (EnableIdleActiveTimeWindow && ValidateIdleBreakTimeRanges(IdleActiveTimeRanges).validCount > 0 && !IsTimeInRanges(now, IdleActiveTimeRanges))
		{
			return true;
		}
		return false;
	}

	private static string FormatIdleSchemeScopeLabel(string scope)
	{
		if (!(scope == "node"))
		{
			if (scope == "global")
			{
				return "服务端全局方案";
			}
			return "本地方案";
		}
		return "服务端单独方案";
	}

	public async Task SyncIdleSchemeOnStartupIfNeededAsync()
	{
		if (!LicenseService.ShouldAutoSyncIdleScheme)
		{
			return;
		}
		try
		{
			var (flag, scope, updatedAt, jObject, text) = await LicenseService.FetchIdleSchemeAsync(_config);
			if (!flag || jObject == null || scope == "none")
			{
				SimpleLogger.Info("[IdleScheme] 开机自动同步跳过: " + text);
				return;
			}
			IdleSchemeProfile profile = jObject.ToObject<IdleSchemeProfile>();
			if (profile != null)
			{
				await System.Windows.Application.Current.Dispatcher.InvokeAsync(delegate
				{
					ApplyIdleSchemeProfile(profile, isFromServer: true);
					IdleSchemeSyncStatusText = "当前状态: " + FormatIdleSchemeScopeLabel(scope) + " (开机已自动同步·自定义)";
				});
				SimpleLogger.Info("[IdleScheme] 开机自动同步成功: scope=" + scope + ", updated_at=" + updatedAt);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[IdleScheme] 开机自动同步异常: " + ex.Message);
		}
	}

	[RelayCommand]
	private async Task SyncIdleSchemeFromServerAsync()
	{
		if (IsIdleSchemeSyncBusy)
		{
			return;
		}
		IsIdleSchemeSyncBusy = true;
		try
		{
			var (flag, text, _, jObject, text2) = await LicenseService.FetchIdleSchemeAsync(_config);
			if (!flag)
			{
				System.Windows.MessageBox.Show("从服务端同步空闲方案失败：" + text2, "同步失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			if (text == "none" || jObject == null)
			{
				System.Windows.MessageBox.Show("服务端尚未配置全局方案，也未为本机配置单独方案。", "暂无服务端方案", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				return;
			}
			IdleSchemeProfile idleSchemeProfile = jObject.ToObject<IdleSchemeProfile>();
			if (idleSchemeProfile == null)
			{
				System.Windows.MessageBox.Show("服务端返回的空闲方案格式无效。", "同步失败", MessageBoxButton.OK, MessageBoxImage.Hand);
				return;
			}
			ApplyIdleSchemeProfile(idleSchemeProfile, isFromServer: true);
			string text3 = FormatIdleSchemeScopeLabel(text);
			IdleSchemeSyncStatusText = "当前状态: " + text3 + " (已同步·自定义)";
			StatusText = "已同步" + text3 + "并自动切换为【\ud83d\udee0 自定义模式】";
			System.Windows.MessageBox.Show("已成功同步并应用【" + text3 + "】！\n\n已自动为您切换为【\ud83d\udee0 自定义模式】，以保留服务端的定制参数。", "同步成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		finally
		{
			IsIdleSchemeSyncBusy = false;
		}
	}

	[RelayCommand]
	private void RestoreDefaultIdleScheme()
	{
		if (System.Windows.MessageBox.Show("确定要将当前空闲检测方案还原为软件内置的本地默认方案吗？", "还原本地方案", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			ApplyIdleSchemeProfile(IdleSchemeProfile.CreateDefault());
			IdleSchemeSyncStatusText = "当前状态: 本地默认方案（宽松日常）";
			StatusText = "已还原为本地默认空闲检测方案（宽松日常）";
		}
	}

	[RelayCommand]
	public void SwitchIdleDetectMode(string mode)
	{
		if (string.Equals(mode, "strict", StringComparison.OrdinalIgnoreCase))
		{
			ApplyIdleSchemeProfile(IdleSchemeProfile.CreateStrict());
			IdleSchemeSyncStatusText = "当前状态: 本地方案（严格实训）";
			StatusText = "已切换为【\ud83c\udfaf 严格实训模式】空闲方案";
		}
		else if (string.Equals(mode, "lenient", StringComparison.OrdinalIgnoreCase))
		{
			ApplyIdleSchemeProfile(IdleSchemeProfile.CreateLenient());
			IdleSchemeSyncStatusText = "当前状态: 本地方案（宽松日常）";
			StatusText = "已切换为【\ud83c\udf43 宽松日常模式】空闲方案";
		}
		else
		{
			IdleDetectMode = "custom";
			_config.IdleDetectMode = "custom";
			_config.Save();
			IdleSchemeSyncStatusText = "当前状态: 本地自定义方案";
			StatusText = "已切换为【\ud83d\udee0 自定义模式】空闲方案";
		}
	}

	[RelayCommand]
	private async Task UploadIdleSchemeToServerAsync(string? scope)
	{
		if (IsIdleSchemeSyncBusy)
		{
			return;
		}
		if (HasIdleActiveTimeError)
		{
			System.Windows.MessageBox.Show("检测时段格式不合规，请先修正后再上传：\n\n" + IdleActiveTimeValidationMessage, "格式校验未通过", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		if (HasIdleBreakTimeError)
		{
			System.Windows.MessageBox.Show("课间免检时段格式不合规，请先修正后再上传：\n\n" + IdleBreakTimeValidationMessage, "格式校验未通过", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		string targetScope = (string.Equals(scope, "global", StringComparison.OrdinalIgnoreCase) ? "global" : "node");
		string text = ((targetScope == "global") ? "【全校全局方案】（所有未配置单独方案的教师机都将同步此配置）" : ("【本机单独方案】（仅作用于本机 " + LicenseService.GetMachineId() + "）"));
		if (System.Windows.MessageBox.Show("确定要将当前界面中的空闲检测方案上传为 " + text + " 吗？", "上传到服务端", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		IsIdleSchemeSyncBusy = true;
		try
		{
			JObject scheme = JObject.FromObject(ExportIdleSchemeProfile());
			var (flag, _, text2) = await LicenseService.UploadIdleSchemeAsync(_config, targetScope, scheme);
			if (flag)
			{
				IdleSchemeSyncStatusText = "当前状态: 已上传为" + FormatIdleSchemeScopeLabel(targetScope);
				StatusText = "空闲方案已上传至服务端 (" + targetScope + ")";
				System.Windows.MessageBox.Show("已成功上传为" + FormatIdleSchemeScopeLabel(targetScope) + "！", "上传成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
			else
			{
				System.Windows.MessageBox.Show("上传服务端失败：" + text2, "上传失败", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
		}
		finally
		{
			IsIdleSchemeSyncBusy = false;
		}
	}

	private void UpdateLoadedClassesText()
	{
		LoadedClassesText = string.Join(", ", LoadedClasses);
		OnPropertyChanged("IsMergedClass");
		OnPropertyChanged("ClassModeBadge");
		OnPropertyChanged("ClassBreakdownText");
	}

	private void PersistLoadedClasses()
	{
		try
		{
			_config.LoadedClassNames = LoadedClasses.ToList();
			_config.Save();
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[花名册] 持久化班级列表失败: " + ex.Message);
		}
	}

	private void BindDevicesToRoster()
	{
		if (AttendanceStudents.Count == 0)
		{
			return;
		}
		List<DeviceInfo> source = Devices.Where((DeviceInfo d) => !d.IsVirtual).ToList();
		HashSet<string> claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<AttendanceStudentInfo, DeviceInfo> dictionary = new Dictionary<AttendanceStudentInfo, DeviceInfo>();
		HashSet<string> hashSet = ClassMatchHelper.FindDuplicatedNames(AttendanceStudents.Select((AttendanceStudentInfo attendanceStudentInfo) => attendanceStudentInfo.StudentName));
		foreach (AttendanceStudentInfo s in AttendanceStudents)
		{
			if (!string.IsNullOrWhiteSpace(s.StudentNumber))
			{
				DeviceInfo deviceInfo = source.FirstOrDefault((DeviceInfo d) => !claimed.Contains(d.ClientId) && (ClassMatchHelper.SafeEquals(d.RegistryStudentNumber, s.StudentNumber) || ClassMatchHelper.SafeEquals(d.StudentId, s.StudentNumber)));
				if (deviceInfo != null)
				{
					dictionary[s] = deviceInfo;
					claimed.Add(deviceInfo.ClientId);
				}
			}
		}
		foreach (AttendanceStudentInfo s2 in AttendanceStudents)
		{
			if (!dictionary.ContainsKey(s2) && !string.IsNullOrWhiteSpace(s2.StudentName))
			{
				DeviceInfo deviceInfo2 = source.FirstOrDefault((DeviceInfo d) => !claimed.Contains(d.ClientId) && ClassMatchHelper.SameClass(d.ClassName, s2.ClassName) && ClassMatchHelper.SafeEquals(d.StudentName, s2.StudentName));
				if (deviceInfo2 != null)
				{
					dictionary[s2] = deviceInfo2;
					claimed.Add(deviceInfo2.ClientId);
				}
			}
		}
		foreach (AttendanceStudentInfo s3 in AttendanceStudents)
		{
			if (!dictionary.ContainsKey(s3) && !string.IsNullOrWhiteSpace(s3.StudentName) && !hashSet.Contains(s3.StudentName.Trim()))
			{
				List<DeviceInfo> list = source.Where((DeviceInfo d) => !claimed.Contains(d.ClientId) && string.IsNullOrWhiteSpace(d.ClassName) && ClassMatchHelper.SafeEquals(d.StudentName, s3.StudentName)).ToList();
				if (list.Count == 1)
				{
					dictionary[s3] = list[0];
					claimed.Add(list[0].ClientId);
				}
			}
		}
		foreach (AttendanceStudentInfo attendanceStudent in AttendanceStudents)
		{
			if (dictionary.TryGetValue(attendanceStudent, out var value))
			{
				attendanceStudent.Device = value;
				attendanceStudent.IsPresent = value.Status != ClientStatus.Offline;
				if (string.IsNullOrWhiteSpace(value.ClassName))
				{
					value.ClassName = attendanceStudent.ClassName;
				}
				string text = ((!string.IsNullOrEmpty(attendanceStudent.StudentNumber)) ? attendanceStudent.StudentNumber : value.StudentId);
				if (!string.IsNullOrEmpty(text) && _scoreRegistry.TryGet(text, out StudentScoreRecord record) && record != null)
				{
					value.ClassroomScore = record.ClassroomScore;
				}
			}
			else
			{
				attendanceStudent.Device = null;
				attendanceStudent.IsPresent = false;
			}
		}
		SyncAbsentVirtualDevices();
		if (IsMergedClass && hashSet.Count > 0)
		{
			SimpleLogger.Info($"[合班] 花名册存在跨班重名 {hashSet.Count} 个：{string.Join("、", hashSet.Take(10))}，已启用班级隔离匹配");
		}
	}

	private DeviceInfo? FindVirtualDevice(AttendanceStudentInfo s)
	{
		string vid = ClassMatchHelper.VirtualClientId(s.ClassName, s.StudentNumber, s.StudentName);
		return Devices.FirstOrDefault((DeviceInfo d) => d.IsVirtual && string.Equals(d.ClientId, vid, StringComparison.OrdinalIgnoreCase));
	}

	public void RefreshAttendancePresence()
	{
		if (!System.Windows.Application.Current.Dispatcher.CheckAccess())
		{
			System.Windows.Application.Current.Dispatcher.Invoke(RefreshAttendancePresence);
			return;
		}
		BindDevicesToRoster();
		RebuildAttendanceSections();
		OnPropertyChanged("ClassBreakdownText");
		NotifyClassRecommendationChanged();
	}

	public Task AutoLoadRosterAsync(string className)
	{
		return LoadClassesAttendanceCoreAsync(ClassMatchHelper.SplitClassNames(className), isAppend: false);
	}

	public Task AutoLoadRostersAsync(IEnumerable<string> classNames)
	{
		return LoadClassesAttendanceCoreAsync(classNames, isAppend: false);
	}

	[RelayCommand]
	private async Task AppendClassAttendance(string? className = null)
	{
		string text = className ?? SelectedAttendanceClass;
		if (string.IsNullOrWhiteSpace(text))
		{
			StyledMessageBox.Show("请先在下拉框中选择要追加的班级。");
		}
		else
		{
			await LoadClassesAttendanceCoreAsync(ClassMatchHelper.SplitClassNames(text), isAppend: true);
		}
	}

	public async Task LoadClassesAttendanceCoreAsync(IEnumerable<string> targetClasses, bool isAppend)
	{
		List<string> classList = (from c in targetClasses.Where((string c) => !string.IsNullOrWhiteSpace(c)).SelectMany(ClassMatchHelper.SplitClassNames)
			where !string.IsNullOrWhiteSpace(c)
			select c.Trim()).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
		if (classList.Count == 0)
		{
			return;
		}
		if (isAppend)
		{
			HashSet<string> already = new HashSet<string>(LoadedClasses, StringComparer.OrdinalIgnoreCase);
			List<string> list = classList.Where((string c) => already.Contains(c)).ToList();
			classList = classList.Where((string c) => !already.Contains(c)).ToList();
			if (list.Count > 0)
			{
				SimpleLogger.Info("[花名册] 以下班级已在花名册中，跳过追加：" + string.Join(", ", list));
			}
			if (classList.Count == 0)
			{
				return;
			}
		}
		IsAttendanceLoading = true;
		try
		{
			(string ClassName, JArray Students, bool Failed)[] results = await Task.WhenAll(classList.Select(async delegate(string cls)
			{
				try
				{
					string requestUri = StudentApiBase + "/classes/" + Uri.EscapeDataString(cls) + "/students";
					SimpleLogger.Info("[花名册] 正在获取班级【" + cls + "】学生名单...");
					JObject jObject = JObject.Parse(await _httpClient.GetStringAsync(requestUri));
					return (ClassName: cls, Students: jObject["students"] as JArray, Failed: false);
				}
				catch (Exception ex2)
				{
					SimpleLogger.Error("[花名册] 班级 " + cls + " 加载失败", ex2);
					return ((string ClassName, JArray Students, bool Failed))(ClassName: cls, Students: null, Failed: true);
				}
			}));
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				if (!isAppend)
				{
					AttendanceStudents.Clear();
					LoadedClasses.Clear();
					foreach (DeviceInfo item2 in Devices.Where((DeviceInfo d) => d.IsVirtual).ToList())
					{
						Devices.Remove(item2);
					}
				}
				HashSet<string> hashSet = new HashSet<string>(AttendanceStudents.Select((AttendanceStudentInfo s) => ClassMatchHelper.StudentKey(s.ClassName, s.StudentNumber, s.StudentName)), StringComparer.OrdinalIgnoreCase);
				int num = 0;
				List<string> list2 = new List<string>();
				List<string> list3 = new List<string>();
				(string, JArray, bool)[] array = results;
				for (int num2 = 0; num2 < array.Length; num2++)
				{
					(string, JArray, bool) tuple = array[num2];
					if (tuple.Item3)
					{
						list2.Add(tuple.Item1);
					}
					else if (tuple.Item2 == null || tuple.Item2.Count == 0)
					{
						list3.Add(tuple.Item1);
						SimpleLogger.Warn("[花名册] 班级 " + tuple.Item1 + " 返回 0 人");
					}
					else
					{
						if (!LoadedClasses.Contains<string>(tuple.Item1, StringComparer.OrdinalIgnoreCase))
						{
							LoadedClasses.Add(tuple.Item1);
						}
						foreach (JToken item3 in tuple.Item2)
						{
							string text = (((string?)item3["student_number"]) ?? string.Empty).Trim();
							string studentName = (((string?)item3["student_name"]) ?? string.Empty).Trim();
							string text2 = (string?)item3["class_name"];
							if (text2 == null)
							{
								(text2, _, _) = tuple;
							}
							string className = text2.Trim();
							string item = ClassMatchHelper.StudentKey(className, text, studentName);
							if (hashSet.Add(item))
							{
								AttendanceStatus attendanceStatus;
								switch ((((string?)item3["status"]) ?? "normal").ToLowerInvariant())
								{
								case "withdrawn":
									attendanceStatus = AttendanceStatus.Withdrawn;
									break;
								case "on_leave":
									attendanceStatus = AttendanceStatus.OnLeave;
									break;
								case "sick_leave":
								case "sick":
									attendanceStatus = AttendanceStatus.SickLeave;
									break;
								case "personal":
								case "personal_leave":
									attendanceStatus = AttendanceStatus.PersonalLeave;
									break;
								case "official":
								case "official_leave":
									attendanceStatus = AttendanceStatus.OfficialLeave;
									break;
								case "elite":
								case "elite_class":
									attendanceStatus = AttendanceStatus.EliteClass;
									break;
								case "project":
								case "project_class":
									attendanceStatus = AttendanceStatus.ProjectClass;
									break;
								case "long_term_official_leave":
								case "long_official_leave":
								case "long_term_official":
									attendanceStatus = AttendanceStatus.LongTermOfficialLeave;
									break;
								case "leave":
								case "excused":
									attendanceStatus = AttendanceStatus.Excused;
									break;
								default:
									attendanceStatus = AttendanceStatus.Normal;
									break;
								}
								AttendanceStatus attendanceStatus2 = attendanceStatus;
								if (attendanceStatus2 == AttendanceStatus.Normal && !string.IsNullOrEmpty(text))
								{
									StudentScoreRecord studentScoreRecord = _scoreRegistry.InitScore(text, studentName);
									if (IsClassInSession)
									{
										studentScoreRecord.IdleContinuousStartTime = DateTime.MinValue;
										studentScoreRecord.ContinuousActiveStartTime = DateTime.MinValue;
										studentScoreRecord.LastIdleScoreDeductTime = DateTime.MinValue;
										studentScoreRecord.LastActiveRewardTime = DateTime.Now;
										studentScoreRecord.HasSentIdleWarning = false;
									}
								}
								AttendanceStudents.Add(new AttendanceStudentInfo
								{
									StudentNumber = text,
									StudentName = studentName,
									ClassName = className,
									Status = attendanceStatus2,
									IsPresent = false,
									Device = null
								});
								num++;
							}
						}
					}
				}
				if (IsClassInSession && ClassStartTime == DateTime.MinValue)
				{
					ClassStartTime = DateTime.Now;
				}
				BindDevicesToRoster();
				UpdateLoadedClassesText();
				PersistLoadedClasses();
				RebuildAttendanceSections();
				IsAttendanceSearchExpanded = false;
				NotifyClassRecommendationChanged();
				SortDevices();
				OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
				RefreshHasSelectedStudents();
				RefreshOverviewStats();
				if (list2.Count > 0 || list3.Count > 0)
				{
					StringBuilder stringBuilder = new StringBuilder();
					if (list2.Count > 0)
					{
						StringBuilder stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder3 = stringBuilder2;
						StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
						handler.AppendLiteral("加载失败：");
						handler.AppendFormatted(string.Join("、", list2));
						handler.AppendLiteral("  ");
						stringBuilder3.Append(ref handler);
					}
					if (list3.Count > 0)
					{
						StringBuilder stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder4 = stringBuilder2;
						StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
						handler.AppendLiteral("花名册为空：");
						handler.AppendFormatted(string.Join("、", list3));
						stringBuilder4.Append(ref handler);
					}
					StatusText = "⚠\ufe0f " + stringBuilder.ToString().Trim();
					StyledMessageBox.ShowToast(StatusText, 5000);
				}
				SimpleLogger.Info($"[花名册] 加载完毕：班级=[{LoadedClassesText}]，本次新增={num}，总人数={AttendanceStudents.Count}，合班={IsMergedClass}");
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[花名册] 批量加载失败: " + string.Join(", ", classList), ex);
		}
		finally
		{
			System.Windows.Application.Current?.Dispatcher.Invoke(() => IsAttendanceLoading = false);
		}
	}

	[RelayCommand]
	private void RemoveLoadedClass(string className)
	{
		if (string.IsNullOrWhiteSpace(className))
		{
			return;
		}
		string actual = LoadedClasses.FirstOrDefault((string c) => string.Equals(c, className, StringComparison.OrdinalIgnoreCase));
		if (actual == null || (LoadedClasses.Count > 1 && System.Windows.MessageBox.Show("确定要把「" + actual + "」从当前花名册中移除吗？\n该班学生的考勤记录将从本节课移出（积分记录保留）。", "移除班级", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK))
		{
			return;
		}
		LoadedClasses.Remove(actual);
		foreach (AttendanceStudentInfo item in AttendanceStudents.Where((AttendanceStudentInfo s) => ClassMatchHelper.SameClass(s.ClassName, actual)).ToList())
		{
			item.Device = null;
			AttendanceStudents.Remove(item);
		}
		foreach (DeviceInfo item2 in Devices.Where((DeviceInfo d) => d.IsVirtual && ClassMatchHelper.SameClass(d.ClassName, actual)).ToList())
		{
			Devices.Remove(item2);
		}
		BindDevicesToRoster();
		UpdateLoadedClassesText();
		PersistLoadedClasses();
		RebuildAttendanceSections();
		NotifyClassRecommendationChanged();
		if (LoadedClasses.Count == 0)
		{
			SelectedAttendanceClass = string.Empty;
			SelectedClassStatusClass = string.Empty;
			SortDevices();
			OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
			RefreshHasSelectedStudents();
			RefreshOverviewStats();
		}
		else if (!LoadedClasses.Contains<string>(SelectedAttendanceClass, StringComparer.OrdinalIgnoreCase))
		{
			SelectedAttendanceClass = LoadedClasses[0];
		}
		SimpleLogger.Info($"[花名册] 已移除班级 {actual}，剩余 {LoadedClasses.Count} 个班，{AttendanceStudents.Count} 人");
	}

	public void ClearLoadedClasses()
	{
		Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess())
		{
			dispatcher.Invoke(DoClear);
		}
		else
		{
			DoClear();
		}
		void DoClear()
		{
			LoadedClasses.Clear();
			SelectedAttendanceClass = string.Empty;
			SelectedClassStatusClass = string.Empty;
			foreach (AttendanceStudentInfo attendanceStudent in AttendanceStudents)
			{
				attendanceStudent.Device = null;
			}
			AttendanceStudents.Clear();
			foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d.IsVirtual).ToList())
			{
				Devices.Remove(item);
			}
			BindDevicesToRoster();
			_config.LoadedClassNames.Clear();
			UpdateLoadedClassesText();
			PersistLoadedClasses();
			RebuildAttendanceSections();
			NotifyClassRecommendationChanged();
			SortDevices();
			OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
			RefreshHasSelectedStudents();
			RefreshOverviewStats();
			SimpleLogger.Info("[花名册] 已清空所有已选班级，切换为未选班模式");
		}
	}

	[RelayCommand]
	private async Task AdoptAllDetectedClasses()
	{
		List<string> unloadedDetectedClasses = UnloadedDetectedClasses;
		if (unloadedDetectedClasses.Count != 0 && System.Windows.MessageBox.Show("检测到以下班级的学生已在线但未加入花名册：\n\n" + string.Join("\n", unloadedDetectedClasses) + "\n\n是否将它们追加进当前花名册（合班授课）？", "合班确认", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
		{
			await LoadClassesAttendanceCoreAsync(unloadedDetectedClasses, LoadedClasses.Count > 0);
		}
	}

	public void NotifyClassRecommendationChanged()
	{
		OnPropertyChanged("DominantClassNameRaw");
		OnPropertyChanged("DominantClassName");
		OnPropertyChanged("OnlineDetectedClasses");
		OnPropertyChanged("UnloadedDetectedClasses");
		OnPropertyChanged("HasUnloadedDetectedClasses");
		OnPropertyChanged("MultiClassRecommendationText");
		OnPropertyChanged("ClassBreakdownText");
		OnPropertyChanged("IsMixedClassDetected");
		EvaluateClassSwitchRecommendation();
	}

	[RelayCommand]
	private void MuteClassDetectionForSession()
	{
		DisableClassSwitchDetectionThisSession = true;
		HasClassSwitchRecommendation = false;
		StatusText = "已设定：本次课全程不再提示换班";
		SimpleLogger.Info("[班级检测] 教师选择本次课全程不再检测/提醒换班");
	}

	public void EvaluateClassSwitchRecommendation()
	{
		if (DisableClassSwitchDetectionThisSession)
		{
			if (HasClassSwitchRecommendation)
			{
				HasClassSwitchRecommendation = false;
			}
			return;
		}
		bool flag = false;
		if (IsClassInSession)
		{
			if (((ClassStartTime != DateTime.MinValue) ? (DateTime.Now - ClassStartTime).TotalMinutes : 999.0) < 35.0)
			{
				if (HasClassSwitchRecommendation)
				{
					HasClassSwitchRecommendation = false;
				}
				return;
			}
			flag = true;
		}
		if (IsMixedClassDetected)
		{
			if (HasClassSwitchRecommendation)
			{
				HasClassSwitchRecommendation = false;
			}
			return;
		}
		string candidateClass = UnloadedDetectedClasses.FirstOrDefault((string c) => !string.Equals(_ignoredSwitchClassName, c, StringComparison.OrdinalIgnoreCase) || (DateTime.Now - _ignoredSwitchTime).TotalMinutes >= 40.0);
		if (string.IsNullOrWhiteSpace(candidateClass))
		{
			if (HasClassSwitchRecommendation)
			{
				HasClassSwitchRecommendation = false;
			}
			return;
		}
		if (string.Equals(_ignoredSwitchClassName, candidateClass, StringComparison.OrdinalIgnoreCase))
		{
			_ignoredSwitchClassName = null;
		}
		if (string.Equals(_lastPromptedSwitchClassName, candidateClass, StringComparison.OrdinalIgnoreCase) && (DateTime.Now - _lastClassSwitchPromptTime).TotalMinutes < 10.0)
		{
			return;
		}
		int num = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline && ClassMatchHelper.SameClass(d.ClassName, candidateClass));
		if (num < 5)
		{
			if (HasClassSwitchRecommendation)
			{
				HasClassSwitchRecommendation = false;
			}
			return;
		}
		int num2 = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline && LoadedClasses.Any((string lc) => ClassMatchHelper.SameClass(d.ClassName, lc)));
		int num3 = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline && !string.IsNullOrWhiteSpace(d.ClassName));
		bool num4 = num2 == 0 || (double)num >= (double)num2 * 1.5 || (num >= 10 && num > num2);
		bool flag2 = num3 > 0 && (double)num / (double)num3 >= 0.55;
		if (num4 && flag2)
		{
			DetectedSwitchClassName = candidateClass;
			_lastPromptedSwitchClassName = candidateClass;
			_lastClassSwitchPromptTime = DateTime.Now;
			ClassSwitchRecommendationText = (flag ? $"检测到机房主要学生已变更为【{candidateClass}】（{num} 人在线，上节课可能未点击下课），是否结课并切换？" : $"检测到机房主要学生已变更为【{candidateClass}】（{num} 人在线），是否切换班级？");
			HasClassSwitchRecommendation = true;
		}
		else if (HasClassSwitchRecommendation)
		{
			if (num < 3 || num2 > num)
			{
				HasClassSwitchRecommendation = false;
				return;
			}
			ClassSwitchRecommendationText = (flag ? $"检测到机房主要学生已变更为【{candidateClass}】（{num} 人在线，上节课可能未点击下课），是否结课并切换？" : $"检测到机房主要学生已变更为【{candidateClass}】（{num} 人在线），是否切换班级？");
		}
	}

	[RelayCommand]
	private async Task SwitchToDetectedClassAsync()
	{
		string targetClass = DetectedSwitchClassName;
		if (string.IsNullOrWhiteSpace(targetClass))
		{
			return;
		}
		HasClassSwitchRecommendation = false;
		_ignoredSwitchClassName = null;
		_lastPromptedSwitchClassName = null;
		_lastClassSwitchPromptTime = DateTime.MinValue;
		try
		{
			if (IsClassInSession)
			{
				await EndClassAsync();
			}
			if (LoadedClasses.Count > 0)
			{
				await UploadClassSnapshotAsync();
			}
			await LoadClassesAttendanceCoreAsync(new string[1] { targetClass }, isAppend: false);
			SelectedAttendanceClass = targetClass;
			SelectedClassStatusClass = targetClass;
			foreach (DeviceInfo device in Devices)
			{
				ClearViolation(device);
			}
			StatusText = "已为您平滑切换为班级：" + targetClass;
			SimpleLogger.Info("[班级切换] 教师一键切换班级至: " + targetClass);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[班级切换] 切换班级失败: " + targetClass, ex);
		}
	}

	[RelayCommand]
	private async Task AppendDetectedClassAsync()
	{
		string detectedSwitchClassName = DetectedSwitchClassName;
		if (!string.IsNullOrWhiteSpace(detectedSwitchClassName))
		{
			HasClassSwitchRecommendation = false;
			await LoadClassesAttendanceCoreAsync(new string[1] { detectedSwitchClassName }, isAppend: true);
		}
	}

	[RelayCommand]
	private void IgnoreDetectedClass()
	{
		_ignoredSwitchClassName = DetectedSwitchClassName;
		_ignoredSwitchTime = DateTime.Now;
		_lastPromptedSwitchClassName = DetectedSwitchClassName;
		_lastClassSwitchPromptTime = DateTime.Now;
		HasClassSwitchRecommendation = false;
		StatusText = "已忽略本次换班提示（本节课内不再提醒）";
	}

	private async Task UploadClassSnapshotAsync(bool isManual = false)
	{
		List<string> targetClasses = new List<string>();
		int onlineCount = 0;
		bool allowUpload = true;
		await System.Windows.Application.Current.Dispatcher.InvokeAsync(delegate
		{
			onlineCount = GetRealOnlineStudentCount();
			allowUpload = isManual || CheckOrUpdateMinOnlineGate(onlineCount);
			if (LoadedClasses.Count > 0)
			{
				targetClasses = LoadedClasses.ToList();
			}
			else if (!string.IsNullOrWhiteSpace(SelectedAttendanceClass))
			{
				targetClasses = ClassMatchHelper.SplitClassNames(SelectedAttendanceClass);
			}
			else if (!string.IsNullOrWhiteSpace(SelectedClassStatusClass))
			{
				targetClasses = new List<string> { SelectedClassStatusClass };
			}
			else if (Devices.Any((DeviceInfo d) => !string.IsNullOrWhiteSpace(d.ClassName)))
			{
				string className = Devices.First((DeviceInfo d) => !string.IsNullOrWhiteSpace(d.ClassName)).ClassName;
				targetClasses = new List<string> { className };
				if (string.IsNullOrWhiteSpace(SelectedAttendanceClass))
				{
					SelectedAttendanceClass = className;
				}
			}
			else if (AttendanceStudents.Any((AttendanceStudentInfo s) => !string.IsNullOrWhiteSpace(s.ClassName)))
			{
				string className2 = AttendanceStudents.First((AttendanceStudentInfo s) => !string.IsNullOrWhiteSpace(s.ClassName)).ClassName;
				targetClasses = new List<string> { className2 };
				if (string.IsNullOrWhiteSpace(SelectedAttendanceClass))
				{
					SelectedAttendanceClass = className2;
				}
			}
		});
		if (!allowUpload)
		{
			SimpleLogger.Info($"[快照] 当前在线学生 {onlineCount} 人（未达 {10} 人门槛），跳过本次自动上报");
			_nextSnapshotTime = DateTime.Now + TimeSpan.FromMilliseconds(600000.0);
			return;
		}
		if (targetClasses.Count == 0)
		{
			SimpleLogger.Info("[快照] 未选择班级，跳过本次上传");
			_nextSnapshotTime = DateTime.Now + TimeSpan.FromMilliseconds(600000.0);
			return;
		}
		await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => IsSnapshotUploading = true);
		try
		{
			try
			{
				DateTime cnNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("China Standard Time"));
				string date = cnNow.ToString("yyyy-MM-dd");
				string period = ((cnNow.Hour < 12) ? "am" : "pm");
				SnapshotSourceData src = await CollectSnapshotSourceAsync();
				List<ClassSnapshotPartition> list = ClassSnapshotBuilder.Split(src, targetClasses);
				string text = ClassSnapshotBuilder.Validate(src, list);
				if (text != null)
				{
					SimpleLogger.Warn("[快照] " + text);
				}
				foreach (ClassSnapshotPartition part in list)
				{
					try
					{
						string content = System.Text.Json.JsonSerializer.Serialize(new
						{
							class_name = part.ClassName,
							date = date,
							period = period,
							snapshot_time = cnNow.ToString("yyyy-MM-ddTHH:mm:ss"),
							class_start_time = ((ClassStartTime != DateTime.MinValue) ? ClassStartTime.ToString("yyyy-MM-ddTHH:mm:ss") : null),
							course_name = CourseName,
							teacher_name = TeacherName,
							teacher_id = ((!string.IsNullOrWhiteSpace(TeacherId)) ? TeacherId : _config.TeacherId),
							is_merged_class = part.IsMergedClass,
							merged_with = (part.IsMergedClass ? part.MergedWith : null),
							has_roster = (part.Attendance.Count > 0),
							homework_title = HomeworkTitle,
							is_collecting_homework = IsCollectingHomework,
							homework_submissions = part.Homework,
							online_devices = part.Devices,
							audit_logs = part.AuditLogs,
							students = part.Students,
							attendance = part.Attendance,
							leave_requests = part.Leaves,
							messages = part.Messages
						});
						using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, StudentApiBase + "/class_snapshot");
						request.Content = new StringContent(content, Encoding.UTF8, "application/json");
						request.Headers.TryAddWithoutValidation("x-admin-token", "ClassRecords-Admin-2026!");
						HttpResponseMessage httpResponseMessage = await _httpClient.SendAsync(request);
						SimpleLogger.Info($"[快照] 上传完成: {part.ClassName} {date} {period}, status={httpResponseMessage.StatusCode}, 考勤={part.Attendance.Count} 设备={part.Devices.Count} 消息={part.Messages.Count}");
					}
					catch (Exception ex)
					{
						SimpleLogger.Warn("[快照] 班级 " + part.ClassName + " 上传失败: " + ex.Message);
					}
				}
				_nextSnapshotTime = DateTime.Now + TimeSpan.FromMilliseconds(600000.0);
			}
			catch (Exception ex2)
			{
				SimpleLogger.Warn("[快照] 整体上传流程异常: " + ex2.Message);
				_nextSnapshotTime = DateTime.Now + TimeSpan.FromMilliseconds(600000.0);
			}
		}
		finally
		{
			await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => IsSnapshotUploading = false);
		}
	}

	private static bool IsAutoIdleScoreReason(string reason)
	{
		if (string.IsNullOrEmpty(reason))
		{
			return false;
		}
		string[] array = new string[9] { "空闲", "挂机", "离开", "缺席", "发呆", "脚本", "冻结", "自动", "未操作" };
		foreach (string value in array)
		{
			if (reason.Contains(value))
			{
				return true;
			}
		}
		return false;
	}

	private async Task<SnapshotSourceData> CollectSnapshotSourceAsync()
	{
		List<StudentScoreRecord> scoreRecords = _scoreRegistry.GetAll();
		Dictionary<string, StudentScoreRecord> scoreMap = new Dictionary<string, StudentScoreRecord>(StringComparer.OrdinalIgnoreCase);
		foreach (StudentScoreRecord item in scoreRecords)
		{
			if (!string.IsNullOrEmpty(item.StudentNumber))
			{
				scoreMap[item.StudentNumber] = item;
			}
		}
		SnapshotSourceData src = new SnapshotSourceData();
		await System.Windows.Application.Current.Dispatcher.InvokeAsync(delegate
		{
			string value;
			src.Devices = Devices.Select(delegate(DeviceInfo d)
			{
				string text = ((!string.IsNullOrEmpty(d.RegistryStudentNumber)) ? d.RegistryStudentNumber : d.StudentId);
				scoreMap.TryGetValue(text ?? string.Empty, out StudentScoreRecord? scoreRec);
				List<ScoreChangeRecord> source = scoreRec?.ScoreHistory ?? new List<ScoreChangeRecord>();
				string active_status = ((d.Status == ClientStatus.Offline) ? "offline" : (d.IsIdle ? "away" : "active"));
				int num = d.IdleSeconds / 60;
				return new DeviceSnapshotItem
				{
					client_id = d.ClientId,
					class_name = d.ClassName,
					student_number = text,
					student_name = d.StudentName,
					host_name = d.MachineName,
					device_name = d.MachineName,
					ip_address = d.IpAddress,
					status = d.Status.ToString(),
					active_status = active_status,
					idle_seconds = d.IdleSeconds,
					idle_minutes = num,
					away_minutes = ((d.IsIdle && d.IdleSeconds >= 300) ? num : 0),
					classroom_score = d.ClassroomScore,
					has_violation = d.HasViolation,
					violation_count = d.ViolationHistory.Count,
					max_continuous_idle_minutes = ((scoreRec != null) ? ((int)Math.Round((double)scoreRec.IdleMaxContinuousSeconds / 60.0)) : 0),
					cumulative_idle_minutes = ((scoreRec != null) ? ((int)Math.Round((double)scoreRec.IdleTotalSeconds / 60.0)) : 0),
					online_minutes = ((scoreRec != null) ? ((int)Math.Round((double)scoreRec.OnlineTotalSeconds / 60.0)) : 0),
					first_online_time = scoreRec?.FirstOnlineTime?.ToString("yyyy-MM-ddTHH:mm:ss"),
					late_minutes = ((scoreRec != null && scoreRec.FirstOnlineTime.HasValue && ClassStartTime != DateTime.MinValue && scoreRec.FirstOnlineTime.Value > ClassStartTime.AddMinutes(3.0)) ? ((int)Math.Max(0.0, Math.Round((scoreRec.FirstOnlineTime.Value - ClassStartTime).TotalMinutes))) : 0),
					class_start_time = ((ClassStartTime != DateTime.MinValue) ? ClassStartTime.ToString("yyyy-MM-ddTHH:mm:ss") : null),
					attention_event_count = (scoreRec?.AttentionEventCount ?? 0),
					score_delta_total = source.Sum((ScoreChangeRecord h) => h.Delta),
					auto_idle_deduction = source.Where((ScoreChangeRecord h) => h.Delta < 0 && IsAutoIdleScoreReason(h.Reason)).Sum((ScoreChangeRecord h) => h.Delta),
					manual_deduction = source.Where((ScoreChangeRecord h) => h.Delta < 0 && !IsAutoIdleScoreReason(h.Reason)).Sum((ScoreChangeRecord h) => h.Delta),
					cpu_usage = Math.Round(d.CpuUsage, 1),
					memory_mb = Math.Round(d.MemoryUsageMB, 0),
					is_virtual = d.IsVirtual
				};
			}).ToList();
			foreach (DeviceInfo device in Devices)
			{
				if (!string.IsNullOrWhiteSpace(device.ClientId))
				{
					src.ClientClassMap[device.ClientId] = device.ClassName ?? string.Empty;
				}
			}
			src.Attendance = AttendanceStudents.Select(delegate(AttendanceStudentInfo a)
			{
				AttendanceSnapshotItem attendanceSnapshotItem = new AttendanceSnapshotItem
				{
					student_number = a.StudentNumber,
					student_name = a.StudentName,
					class_name = a.ClassName
				};
				AttendanceSnapshotItem attendanceSnapshotItem2 = attendanceSnapshotItem;
				attendanceSnapshotItem2.status = a.Status switch
				{
					AttendanceStatus.SickLeave => "sick_leave", 
					AttendanceStatus.PersonalLeave => "personal_leave", 
					AttendanceStatus.OfficialLeave => "official_leave", 
					AttendanceStatus.EliteClass => "elite_class", 
					AttendanceStatus.ProjectClass => "project_class", 
					AttendanceStatus.LongTermOfficialLeave => "long_term_official_leave", 
					AttendanceStatus.Excused => "leave", 
					AttendanceStatus.Withdrawn => "withdrawn", 
					AttendanceStatus.OnLeave => "on_leave", 
					_ => "normal", 
				};
				attendanceSnapshotItem.is_present = a.IsPresent;
				return attendanceSnapshotItem;
			}).ToList();
			Dictionary<string, string> classBySn = src.Attendance.Where((AttendanceSnapshotItem a) => !string.IsNullOrWhiteSpace(a.student_number)).GroupBy<AttendanceSnapshotItem, string>((AttendanceSnapshotItem a) => a.student_number, StringComparer.OrdinalIgnoreCase).ToDictionary<IGrouping<string, AttendanceSnapshotItem>, string, string>((IGrouping<string, AttendanceSnapshotItem> g) => g.Key, (IGrouping<string, AttendanceSnapshotItem> g) => g.First().class_name ?? string.Empty, StringComparer.OrdinalIgnoreCase);
			src.Homework = HomeworkSubmissions.Select((HomeworkSubmissionInfo s) => new HomeworkSubmissionSnapshotItem
			{
				student_number = s.StudentId,
				student_name = s.StudentName,
				host_name = s.HostName,
				ip_address = s.IpAddress,
				has_submitted = s.HasSubmitted,
				file_count = s.FileCount,
				total_size = s.TotalSize,
				last_submit_time = s.LastSubmitTime?.ToString("yyyy-MM-ddTHH:mm:ss"),
				is_absent = s.IsAbsent,
				class_name = ((!string.IsNullOrWhiteSpace(s.StudentId) && classBySn.TryGetValue(s.StudentId, out value)) ? value : null)
			}).ToList();
			src.AuditLogs = (from l in AuditLogs.Take(100)
				select new AuditLogSnapshotItem
				{
					time = l.Timestamp.ToString("yyyy-MM-ddTHH:mm:ss"),
					operation = l.Operation,
					target = l.TargetDevices,
					detail = l.Detail,
					result = l.Result
				}).ToList();
			src.Leaves = LeaveItems.Select((ChatItem l) => new LeaveSnapshotItem
			{
				student_name = l.SenderName,
				sender_client_id = l.SenderClientId,
				time = l.Time.ToString("yyyy-MM-ddTHH:mm:ss"),
				leave_type = l.LeaveTypeText,
				duration_minutes = l.LeaveDurationMinutes,
				status = (string.IsNullOrEmpty(l.LeaveStatus) ? "Pending" : l.LeaveStatus),
				content = l.Content
			}).ToList();
			src.Messages = (from c in ChatItems.Where((ChatItem c) => !c.IsLeaveRequest).Reverse().Take(200)
					.Reverse()
				select new MessageSnapshotItem
				{
					sender_name = c.SenderName,
					sender_client_id = c.SenderClientId,
					is_teacher = c.IsTeacher,
					is_private = c.IsPrivate,
					time = c.Time.ToString("yyyy-MM-ddTHH:mm:ss"),
					content = c.Content
				}).ToList();
		});
		src.Students = scoreRecords.Select(delegate(StudentScoreRecord r)
		{
			List<ScoreChangeRecord> source = r.ScoreHistory ?? new List<ScoreChangeRecord>();
			return new StudentScoreSnapshotItem
			{
				student_number = r.StudentNumber,
				student_name = r.StudentName,
				classroom_score = r.ClassroomScore,
				max_continuous_idle_minutes = (int)Math.Round((double)r.IdleMaxContinuousSeconds / 60.0),
				cumulative_idle_minutes = (int)Math.Round((double)r.IdleTotalSeconds / 60.0),
				online_minutes = (int)Math.Round((double)r.OnlineTotalSeconds / 60.0),
				first_online_time = r.FirstOnlineTime?.ToString("yyyy-MM-ddTHH:mm:ss"),
				late_minutes = ((r.FirstOnlineTime.HasValue && ClassStartTime != DateTime.MinValue && r.FirstOnlineTime.Value > ClassStartTime.AddMinutes(3.0)) ? ((int)Math.Max(0.0, Math.Round((r.FirstOnlineTime.Value - ClassStartTime).TotalMinutes))) : 0),
				class_start_time = ((ClassStartTime != DateTime.MinValue) ? ClassStartTime.ToString("yyyy-MM-ddTHH:mm:ss") : null),
				attention_event_count = r.AttentionEventCount,
				score_delta_total = source.Sum((ScoreChangeRecord h) => h.Delta),
				auto_idle_deduction = source.Where((ScoreChangeRecord h) => h.Delta < 0 && IsAutoIdleScoreReason(h.Reason)).Sum((ScoreChangeRecord h) => h.Delta),
				manual_deduction = source.Where((ScoreChangeRecord h) => h.Delta < 0 && !IsAutoIdleScoreReason(h.Reason)).Sum((ScoreChangeRecord h) => h.Delta),
				score_history = (from h in source
					orderby h.Time
					select new ScoreHistorySnapshotItem
					{
						time = h.Time.ToString("yyyy-MM-ddTHH:mm:ss"),
						delta = h.Delta,
						score_after = h.ScoreAfter,
						reason = h.Reason,
						evidence_url = h.EvidenceUrl
					}).ToList()
			};
		}).ToList();
		return src;
	}

	private async Task ExecuteRobustShutdownAsync(List<string> targetIds, int delaySeconds, string logTargetDesc)
	{
		ShutdownMessage message = new ShutdownMessage
		{
			DelaySeconds = delaySeconds,
			TargetClientIds = targetIds,
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(targetIds, message);
		SimpleLogger.Info($"[关机加固] 第 1 波关机指令已发出 ({logTargetDesc}, 倒计时 {delaySeconds}s)");
		Task.Run(async delegate
		{
			_ = 3;
			try
			{
				await Task.Delay(1500);
				ShutdownMessage message2 = new ShutdownMessage
				{
					DelaySeconds = Math.Max(0, delaySeconds - 1),
					TargetClientIds = targetIds,
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(targetIds, message2);
				SimpleLogger.Info("[关机加固] 第 2 波关机指令已补发 (" + logTargetDesc + ")");
				await Task.Delay(2000);
				List<string> remainingOnlineIds = new List<string>();
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					if (targetIds == null || targetIds.Count == 0)
					{
						remainingOnlineIds = (from d in Devices
							where !d.IsVirtual && d.Status != ClientStatus.Offline
							select d.ClientId).ToList();
					}
					else
					{
						remainingOnlineIds = (from d in Devices
							where targetIds.Contains(d.ClientId) && d.Status != ClientStatus.Offline
							select d.ClientId).ToList();
					}
				});
				if (remainingOnlineIds.Count > 0)
				{
					ShutdownMessage message3 = new ShutdownMessage
					{
						DelaySeconds = Math.Max(0, delaySeconds - 3),
						TargetClientIds = remainingOnlineIds,
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToTargetsAsync(remainingOnlineIds, message3);
					SimpleLogger.Warn($"[关机加固] 第 3 波针对 {remainingOnlineIds.Count} 台仍在线设备执行靶向补发！");
				}
				else
				{
					SimpleLogger.Info("[关机加固] 复核完毕：所有目标设备均已离线或响应关机，无需第 3 波补发");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[关机加固] 后续波次补发异常", ex);
			}
		});
	}

	private async Task ExecuteRobustRebootAsync(List<string> targetIds, int delaySeconds, string logTargetDesc)
	{
		RebootMessage message = new RebootMessage
		{
			DelaySeconds = delaySeconds,
			TargetClientIds = targetIds,
			ClientId = "teacher-server"
		};
		await _tcpServer.SendToTargetsAsync(targetIds, message);
		SimpleLogger.Info($"[重启加固] 第 1 波重启指令已发出 ({logTargetDesc}, 倒计时 {delaySeconds}s)");
		Task.Run(async delegate
		{
			_ = 3;
			try
			{
				await Task.Delay(1500);
				RebootMessage message2 = new RebootMessage
				{
					DelaySeconds = Math.Max(0, delaySeconds - 1),
					TargetClientIds = targetIds,
					ClientId = "teacher-server"
				};
				await _tcpServer.SendToTargetsAsync(targetIds, message2);
				SimpleLogger.Info("[重启加固] 第 2 波重启指令已补发 (" + logTargetDesc + ")");
				await Task.Delay(2000);
				List<string> remainingOnlineIds = new List<string>();
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					if (targetIds == null || targetIds.Count == 0)
					{
						remainingOnlineIds = (from d in Devices
							where !d.IsVirtual && d.Status != ClientStatus.Offline
							select d.ClientId).ToList();
					}
					else
					{
						remainingOnlineIds = (from d in Devices
							where targetIds.Contains(d.ClientId) && d.Status != ClientStatus.Offline
							select d.ClientId).ToList();
					}
				});
				if (remainingOnlineIds.Count > 0)
				{
					RebootMessage message3 = new RebootMessage
					{
						DelaySeconds = Math.Max(0, delaySeconds - 3),
						TargetClientIds = remainingOnlineIds,
						ClientId = "teacher-server"
					};
					await _tcpServer.SendToTargetsAsync(remainingOnlineIds, message3);
					SimpleLogger.Warn($"[重启加固] 第 3 波针对 {remainingOnlineIds.Count} 台仍在线设备执行靶向补发！");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("[重启加固] 后续波次补发异常", ex);
			}
		});
	}

	[RelayCommand]
	private async Task ShutdownAsync()
	{
		List<string> targetIds = GetSelectedClientIds();
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		int num = ((list.Count > 0) ? list.Count : ((SelectedDevice != null) ? 1 : targetIds.Count));
		if (num == 0)
		{
			return;
		}
		string text = (list.FirstOrDefault() ?? SelectedDevice)?.MachineName ?? "学生机";
		string description = ((num == 1) ? ("即将向选中的学生机【" + text + "】发送关机指令，请确保学生已保存作业。") : $"即将向选中的 {num} 台学生机发送关机指令，请确保学生已保存作业。");
		ConfirmShutdownDialog confirmShutdownDialog = new ConfirmShutdownDialog("远程关机", description, showCountdown: true, num);
		if (confirmShutdownDialog.ShowDialog() != true)
		{
			return;
		}
		ShutdownDelay = confirmShutdownDialog.CountdownSeconds;
		try
		{
			await ExecuteRobustShutdownAsync(targetIds, ShutdownDelay, $"选定关机({num}台)");
			_auditService.Log("远程关机", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"延迟 {ShutdownDelay}s (多波次加固)");
			StatusText = $"关机命令已发送（共多波次发送，倒计时 {ShutdownDelay}s）";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("远程关机失败", ex);
		}
	}

	[RelayCommand]
	private async Task RebootAsync()
	{
		List<string> targetIds = GetSelectedClientIds();
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => d.IsSelected && !d.IsVirtual && d.Status != ClientStatus.Offline).ToList();
		int num = ((list.Count > 0) ? list.Count : ((SelectedDevice != null) ? 1 : targetIds.Count));
		if (num == 0)
		{
			return;
		}
		string text = (list.FirstOrDefault() ?? SelectedDevice)?.MachineName ?? "学生机";
		string description = ((num == 1) ? ("即将向选中的学生机【" + text + "】发送重启指令，请确保学生已保存作业。") : $"即将向选中的 {num} 台学生机发送重启指令，请确保学生已保存作业。");
		ConfirmShutdownDialog confirmShutdownDialog = new ConfirmShutdownDialog("远程重启", description, showCountdown: true, num);
		if (confirmShutdownDialog.ShowDialog() != true)
		{
			return;
		}
		ShutdownDelay = confirmShutdownDialog.CountdownSeconds;
		try
		{
			await ExecuteRobustRebootAsync(targetIds, ShutdownDelay, $"选定重启({num}台)");
			_auditService.Log("远程重启", (targetIds.Count == 0) ? "全体" : string.Join(", ", targetIds), $"延迟 {ShutdownDelay}s (多波次加固)");
			StatusText = $"重启命令已发送（共多波次发送，倒计时 {ShutdownDelay}s）";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("远程重启失败", ex);
		}
	}

	[RelayCommand]
	private async Task WakeOnLanAsync()
	{
		List<DeviceInfo> offlineDevices = Devices.Where((DeviceInfo d) => d.IsSelected && d.Status == ClientStatus.Offline && !string.IsNullOrEmpty(d.MacAddress)).ToList();
		if (offlineDevices.Count == 0)
		{
			StyledMessageBox.Show("没有可唤醒的离线设备（需要有 MAC 地址记录）");
			return;
		}
		string description = ((offlineDevices.Count == 1) ? ("即将向选中的离线机位【" + offlineDevices[0].MachineName + "】发送网络唤醒（WOL）数据包。") : $"即将向选中的 {offlineDevices.Count} 台离线机位发送网络唤醒（WOL）数据包。");
		if (new ConfirmShutdownDialog("远程开机", description, showCountdown: false, offlineDevices.Count, isShutdown: false).ShowDialog() != true)
		{
			return;
		}
		int sent = 0;
		await Task.WhenAll(((IEnumerable<DeviceInfo>)offlineDevices).Select((Func<DeviceInfo, Task>)async delegate(DeviceInfo device)
		{
			try
			{
				await SendWolPacketAsync(device.MacAddress);
				Interlocked.Increment(ref sent);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("WOL发送失败: " + device.MachineName, ex);
			}
		}));
		_auditService.Log("远程开机", $"{sent}/{offlineDevices.Count} 台", "3轮脉冲双端口WOL");
		StatusText = $"已发送远程开机指令 ({sent}/{offlineDevices.Count} 台，共3轮多波次广播)";
	}

	private async Task SendWolPacketAsync(string macAddress)
	{
		string text = macAddress.Replace("-", "").Replace(":", "").Replace(".", "");
		if (text.Length != 12)
		{
			throw new ArgumentException("无效的MAC地址: " + macAddress);
		}
		byte[] array = new byte[6];
		for (int i = 0; i < 6; i++)
		{
			array[i] = Convert.ToByte(text.Substring(i * 2, 2), 16);
		}
		byte[] packet = new byte[102];
		for (int j = 0; j < 6; j++)
		{
			packet[j] = byte.MaxValue;
		}
		for (int k = 0; k < 16; k++)
		{
			Array.Copy(array, 0, packet, 6 + k * 6, 6);
		}
		NetworkInterfaceInfo selectedNetworkInterface = SelectedNetworkInterface;
		List<IPAddress> broadcastIps = new List<IPAddress>();
		if (selectedNetworkInterface?.BroadcastAddress != null)
		{
			broadcastIps.Add(selectedNetworkInterface.BroadcastAddress);
		}
		if (!broadcastIps.Contains(IPAddress.Broadcast))
		{
			broadcastIps.Add(IPAddress.Broadcast);
		}
		int[] wolPorts = new int[2] { 9, 7 };
		IPEndPoint localEP = ((selectedNetworkInterface != null && selectedNetworkInterface.Address != null && !selectedNetworkInterface.Address.Equals(IPAddress.None)) ? new IPEndPoint(selectedNetworkInterface.Address, 0) : new IPEndPoint(IPAddress.Any, 0));
		using UdpClient client = new UdpClient(localEP);
		client.EnableBroadcast = true;
		for (int wave = 1; wave <= 3; wave++)
		{
			foreach (IPAddress ip in broadcastIps)
			{
				int[] array2 = wolPorts;
				foreach (int port in array2)
				{
					try
					{
						await client.SendAsync(packet, packet.Length, new IPEndPoint(ip, port));
					}
					catch
					{
					}
				}
			}
			if (wave < 3)
			{
				await Task.Delay(200);
			}
		}
	}

	[RelayCommand]
	private async Task UploadRoomSnapshotToCloudAsync()
	{
		List<DeviceInfo> list = Devices.Where((DeviceInfo d) => !d.IsVirtual && (!string.IsNullOrEmpty(d.MacAddress) || !string.IsNullOrEmpty(d.MachineName))).ToList();
		if (list.Count == 0)
		{
			StyledMessageBox.Show("当前没有可备份的设备（至少需要有一台学生机记录）。");
			return;
		}
		PasswordDialog passwordDialog = new PasswordDialog("机房快照上传授权", $"该操作将把当前机房【{_config.ChannelId}】的 {list.Count} 台设备覆盖备份到云端作为永久开机模板。\n\n为防止机房配置被误覆盖，请输入管理员密码授权上传：");
		if (passwordDialog.ShowDialog() != true)
		{
			return;
		}
		if (passwordDialog.Password.Trim() != "Sha256HashOf")
		{
			StyledMessageBox.Show("管理员密码错误，无法上传机房快照！", "权限拒绝", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		StatusText = "正在将机房设备快照上传到云端...";
		try
		{
			List<CachedDevice> cachedList = new List<CachedDevice>();
			foreach (DeviceInfo item in list)
			{
				cachedList.Add(new CachedDevice
				{
					ClientId = item.ClientId,
					StudentId = item.StudentId,
					StudentName = item.StudentName,
					MachineName = item.MachineName,
					IpAddress = item.IpAddress,
					MacAddress = item.MacAddress,
					RegistryStudentNumber = item.RegistryStudentNumber,
					ClassName = item.ClassName,
					ThumbnailBase64 = EncodeBitmapToBase64Jpeg(item.ScreenThumbnail)
				});
			}
			var (flag, text) = await LicenseService.UploadRoomSnapshotAsync(_config, cachedList);
			if (flag)
			{
				_config.CachedDevices = cachedList;
				_config.Save();
				StyledMessageBox.Show($"\ud83c\udf89 机房设备快照备份成功！\n\n频道: {_config.ChannelId}\n设备数: {cachedList.Count} 台\n\n新安装的教师机开机后点击【☁\ufe0f 同步机房设备】即可一键拉取并支持开机。", "备份成功");
				StatusText = $"机房快照备份成功 ({cachedList.Count}台)";
			}
			else
			{
				StyledMessageBox.Show("备份失败: " + text, "错误", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				StatusText = "备份机房快照失败";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("上传机房快照失败", ex);
			StyledMessageBox.Show("上传机房快照异常: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			StatusText = "上传机房快照异常";
		}
	}

	[RelayCommand]
	private async Task SyncRoomSnapshotFromCloudAsync()
	{
		if (StyledMessageBox.Show("即将从云端拉取频道【" + _config.ChannelId + "】的机房标准设备列表。\n\n拉取成功后，所有设备将以离线状态展示在主界面（含 MAC 地址与历史缩略图），可直接勾选进行【远程开机】。\n\n是否继续？", "同步机房设备", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		StatusText = "正在从云端拉取机房设备快照...";
		try
		{
			var (flag, list, text) = await LicenseService.DownloadRoomSnapshotAsync(_config);
			if (flag)
			{
				if (list.Count == 0)
				{
					StyledMessageBox.Show("云端暂无频道【" + _config.ChannelId + "】的设备快照备份。\n\n请在机房学生机开机连入后，在托盘右键菜单中点击【备份当前机房快照到云端】先生成一份模板。", "暂无备份");
					StatusText = "云端暂无机房快照备份";
					return;
				}
				_config.CachedDevices = list;
				_config.Save();
				foreach (CachedDevice cached in list)
				{
					DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => (!string.IsNullOrEmpty(d.ClientId) && d.ClientId == cached.ClientId) || (!string.IsNullOrEmpty(d.MachineName) && d.MachineName == cached.MachineName) || (!string.IsNullOrEmpty(d.MacAddress) && d.MacAddress == cached.MacAddress));
					if (deviceInfo != null)
					{
						if (string.IsNullOrEmpty(deviceInfo.MacAddress) && !string.IsNullOrEmpty(cached.MacAddress))
						{
							deviceInfo.MacAddress = cached.MacAddress;
						}
						if (deviceInfo.ScreenThumbnail == null && !string.IsNullOrEmpty(cached.ThumbnailBase64))
						{
							deviceInfo.ScreenThumbnail = DecodeBase64ToBitmap(cached.ThumbnailBase64);
						}
						continue;
					}
					string studentId = ((!string.IsNullOrEmpty(cached.RegistryStudentNumber)) ? cached.RegistryStudentNumber : cached.StudentId);
					DeviceInfo deviceInfo2 = new DeviceInfo
					{
						ClientId = cached.ClientId,
						StudentId = studentId,
						StudentName = cached.StudentName,
						MachineName = cached.MachineName,
						IpAddress = cached.IpAddress,
						MacAddress = cached.MacAddress,
						RegistryStudentNumber = (cached.RegistryStudentNumber ?? string.Empty),
						ClassName = (cached.ClassName ?? string.Empty),
						Status = ClientStatus.Offline
					};
					if (!string.IsNullOrEmpty(cached.ThumbnailBase64))
					{
						deviceInfo2.ScreenThumbnail = DecodeBase64ToBitmap(cached.ThumbnailBase64);
					}
					Devices.Add(deviceInfo2);
				}
				SortDevices();
				OnlineCount = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
				RefreshOverviewStats();
				StyledMessageBox.Show($"\ud83c\udf89 同步成功！已从云端拉取 {list.Count} 台机房设备。\n\n现在可勾选设备并点击【远程开机】一键唤醒全部学生机！", "同步成功");
				StatusText = $"已同步 {list.Count} 台机房设备";
			}
			else
			{
				StyledMessageBox.Show("同步失败: " + text, "错误", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				StatusText = "同步机房设备失败";
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("同步机房快照异常", ex);
			StyledMessageBox.Show("同步机房快照异常: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			StatusText = "同步机房快照异常";
		}
	}

	private static string EncodeBitmapToBase64Jpeg(BitmapImage? bitmap)
	{
		if (bitmap == null)
		{
			return string.Empty;
		}
		try
		{
			JpegBitmapEncoder jpegBitmapEncoder = new JpegBitmapEncoder
			{
				QualityLevel = 50
			};
			jpegBitmapEncoder.Frames.Add(BitmapFrame.Create(bitmap));
			using MemoryStream memoryStream = new MemoryStream();
			jpegBitmapEncoder.Save(memoryStream);
			return Convert.ToBase64String(memoryStream.ToArray());
		}
		catch
		{
			return string.Empty;
		}
	}

	private static BitmapImage? DecodeBase64ToBitmap(string base64)
	{
		if (string.IsNullOrWhiteSpace(base64))
		{
			return null;
		}
		try
		{
			byte[] buffer = Convert.FromBase64String(base64);
			BitmapImage bitmapImage = new BitmapImage();
			using MemoryStream streamSource = new MemoryStream(buffer);
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.StreamSource = streamSource;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			return bitmapImage;
		}
		catch
		{
			return null;
		}
	}

	[RelayCommand]
	private void SelectAll()
	{
		foreach (DeviceInfo device in Devices)
		{
			device.IsSelected = true;
		}
		RefreshHasSelectedStudents();
	}

	[RelayCommand]
	private void DeselectAll()
	{
		foreach (DeviceInfo device in Devices)
		{
			device.IsSelected = false;
		}
		RefreshHasSelectedStudents();
	}

	[RelayCommand]
	private void ToggleScreenRecording()
	{
		if (IsRecordingScreen)
		{
			StopScreenRecording();
		}
		else
		{
			StartScreenRecording();
		}
	}

	[RelayCommand]
	private void StartScreenRecording()
	{
		if (!IsRecordingScreen)
		{
			string sessionName = ((_config.LoadedClassNames != null && _config.LoadedClassNames.Count > 0) ? (string.Join("_", _config.LoadedClassNames) + "_课堂录像") : ((string.IsNullOrWhiteSpace(_config.CourseName) || !(_config.CourseName != "默认课程")) ? "教师广播录像" : (_config.CourseName + "_课堂录像")));
			_recordingService.StartRecording(sessionName);
		}
	}

	[RelayCommand]
	private void StopScreenRecording()
	{
		if (IsRecordingScreen)
		{
			_recordingService.StopRecording();
		}
	}

	[RelayCommand]
	private void RefreshRecordingHistory()
	{
		RecordingHistory.Clear();
		foreach (RecordingFileInfo recording in ScreenRecordingService.GetRecordings())
		{
			RecordingHistory.Add(new RecordingInfo
			{
				Name = recording.Name,
				Path = recording.FilePath,
				CreatedTime = recording.CreatedTime,
				FileSizeBytes = recording.FileSizeBytes
			});
		}
	}

	[RelayCommand]
	private void OpenRecordingFolder(string? path)
	{
		string text = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "课堂录像");
		if (!Directory.Exists(text))
		{
			try
			{
				Directory.CreateDirectory(text);
			}
			catch
			{
			}
		}
		if (Directory.Exists(text))
		{
			Process.Start("explorer.exe", text);
		}
	}

	public List<string> GetSelectedClientIds()
	{
		return (from d in Devices
			where d.IsSelected
			select d.ClientId).ToList();
	}

	public void RequestClassroomModeChange(string targetMode)
	{
		if (!(ClassroomMode == targetMode))
		{
			string text = ((targetMode == "lenient") ? "⚡ 宽松考试/自由模式" : "\ud83d\udee1\ufe0f 严格授课模式");
			if (StyledMessageBox.Show((targetMode == "lenient") ? "您确定要将课堂切换为【宽松考试/自由模式】吗？\n\n\ud83d\udca1 切换后，将向所有已连接的学生机发送指令【禁用掉线自动关机】和【禁用进程防强退守护】，且违禁词与进程管控将变为【仅警告不强退】。这可防止因网络抖动意外打断考试。" : "您确定要将课堂切换为【严格授课模式】吗？\n\n\ud83d\udca1 切换后，将重新【启用掉线自动关机】和【启用进程防强退守护】，保护课堂控制不被学生破解。", "确认切换到 - " + text, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				ClassroomMode = targetMode;
			}
		}
	}

	[RelayCommand]
	private async Task ToggleFallbackAsync()
	{
		if (!IsFallbackActive)
		{
			if (StyledMessageBox.Show("【离线兜底排查说明】\n\n开启后，若有学生通过防火墙或第三方工具屏蔽教师端局域网，但其电脑处于正常联网状态，系统将判定为【恶意脱管】并在几分钟后自动重启。\n\n是否立即开启兜底强控？", "确认开启离线兜底排查", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
			{
				IsFallbackActive = true;
				if (_inspectionService != null)
				{
					await _inspectionService.SendStrictFallbackStatusAsync(active: true);
				}
				_auditService.Log("离线兜底", "全体", "开启严格离线兜底排查");
				StatusText = "已开启离线兜底排查：将自动强控并重启脱管上网学生";
			}
		}
		else
		{
			IsFallbackActive = false;
			if (_inspectionService != null)
			{
				await _inspectionService.SendStrictFallbackStatusAsync(active: false);
			}
			_auditService.Log("离线兜底", "全体", "关闭离线兜底排查");
			StatusText = "已关闭离线兜底排查";
		}
	}

	private void RemoveSilenceStatus(List<string> targetIds)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			ClientStatus status = ((!IsClassInSession) ? ClientStatus.Online : ClientStatus.InClass);
			foreach (DeviceInfo item in (targetIds == null || targetIds.Count == 0) ? Devices.ToList() : Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList())
			{
				if (item.Status == ClientStatus.Silenced)
				{
					item.Status = status;
				}
				if (item.ControlledStatusBeforeOffline == ClientStatus.Silenced)
				{
					item.ControlledStatusBeforeOffline = ClientStatus.Online;
				}
			}
			if (targetIds == null || targetIds.Count == 0)
			{
				IsAllSilenced = false;
			}
			else
			{
				IsAllSilenced = Devices.Any((DeviceInfo d) => d.Status != ClientStatus.Offline) && Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).All((DeviceInfo d) => d.Status == ClientStatus.Silenced);
			}
			RefreshOverviewStats();
			OnPropertyChanged("IsSelectedAnySilenced");
		});
	}

	private void RemoveBlackScreenStatus(List<string> targetIds)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			ClientStatus status = ((!IsClassInSession) ? ClientStatus.Online : ClientStatus.InClass);
			foreach (DeviceInfo item in (targetIds == null || targetIds.Count == 0) ? Devices.ToList() : Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList())
			{
				if (item.Status == ClientStatus.BlackScreen)
				{
					item.Status = status;
				}
				if (item.ControlledStatusBeforeOffline == ClientStatus.BlackScreen)
				{
					item.ControlledStatusBeforeOffline = ClientStatus.Online;
				}
			}
			if (targetIds == null || targetIds.Count == 0)
			{
				IsAllBlackScreen = false;
			}
			else
			{
				IsAllBlackScreen = Devices.Any((DeviceInfo d) => d.Status != ClientStatus.Offline) && Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).All((DeviceInfo d) => d.Status == ClientStatus.BlackScreen);
			}
			RefreshOverviewStats();
			OnPropertyChanged("IsSelectedAnyBlackScreen");
		});
	}

	private void UnlockDevicesStatus(List<string> targetIds)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			ClientStatus status = ((!IsClassInSession) ? ClientStatus.Online : ClientStatus.InClass);
			foreach (DeviceInfo item in (targetIds == null || targetIds.Count == 0) ? Devices.ToList() : Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList())
			{
				if (item.Status == ClientStatus.Locked || item.Status == ClientStatus.BlackScreen)
				{
					item.Status = status;
				}
				if (item.ControlledStatusBeforeOffline == ClientStatus.Locked || item.ControlledStatusBeforeOffline == ClientStatus.BlackScreen)
				{
					item.ControlledStatusBeforeOffline = ClientStatus.Online;
				}
			}
			if (targetIds == null || targetIds.Count == 0)
			{
				IsAllLocked = false;
				IsAllBlackScreen = false;
			}
			else
			{
				IsAllLocked = Devices.Any((DeviceInfo d) => d.Status != ClientStatus.Offline) && Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline).All((DeviceInfo d) => d.Status == ClientStatus.Locked);
			}
			RefreshOverviewStats();
			OnPropertyChanged("IsSelectedAnyBlackScreen");
		});
	}

	private void UpdateDeviceStatus(List<string> targetIds, ClientStatus status, bool isStartClass = false)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (targetIds == null || targetIds.Count == 0)
			{
				foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline))
				{
					if (!isStartClass || (item.Status != ClientStatus.Locked && item.Status != ClientStatus.BlackScreen && item.Status != ClientStatus.Silenced))
					{
						item.Status = status;
					}
				}
			}
			else
			{
				foreach (DeviceInfo item2 in Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)))
				{
					item2.Status = status;
				}
			}
			RefreshOverviewStats();
			OnPropertyChanged("IsSelectedAnyBlackScreen");
			OnPropertyChanged("IsSelectedAnySilenced");
		});
	}

	private void UpdateDevicesNetworkStatus(List<string> targetIds, bool isDisabled)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (targetIds == null || targetIds.Count == 0)
			{
				foreach (DeviceInfo item in Devices.Where((DeviceInfo d) => d.Status != ClientStatus.Offline))
				{
					item.IsNetworkDisabled = isDisabled;
				}
			}
			else
			{
				foreach (DeviceInfo item2 in Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)))
				{
					item2.IsNetworkDisabled = isDisabled;
				}
			}
			OnPropertyChanged("IsSelectedAnyNetworkDisabled");
		});
	}

	private void HandleDiagnosticResponse(string clientId, DiagnosticResponseMessage resp)
	{
		if (_pendingDiagnostics.TryRemove(clientId, out TaskCompletionSource<DiagnosticResponseMessage> value))
		{
			value.TrySetResult(resp);
		}
	}

	public async Task<DiagnosticResponseMessage?> RequestStudentDiagnosticAsync(string clientId)
	{
		TaskCompletionSource<DiagnosticResponseMessage> tcs = new TaskCompletionSource<DiagnosticResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pendingDiagnostics[clientId] = tcs;
		try
		{
			await _tcpServer.SendToClientAsync(clientId, new DiagnosticRequestMessage());
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(5.0));
			cts.Token.Register(delegate
			{
				tcs.TrySetCanceled();
			});
			return await tcs.Task;
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		finally
		{
			_pendingDiagnostics.TryRemove(clientId, out TaskCompletionSource<DiagnosticResponseMessage> _);
		}
	}

	public QuizBoard GetOrCreateQuizBoard(string quizId, string? title = null)
	{
		if (!_quizBoards.TryGetValue(quizId, out QuizBoard value))
		{
			value = TryLoadQuizBoardData(quizId) ?? new QuizBoard
			{
				QuizId = quizId
			};
			_quizBoards[quizId] = value;
		}
		if (!string.IsNullOrWhiteSpace(title))
		{
			value.Title = title;
		}
		else if (string.IsNullOrWhiteSpace(value.Title))
		{
			ActiveQuizItem activeQuizItem = ActiveQuizzes.FirstOrDefault((ActiveQuizItem q) => q.QuizId == quizId);
			value.Title = activeQuizItem?.Title ?? quizId;
		}
		return value;
	}

	public (int Current, int Score) GetStudentResumeProgress(string quizId, string clientId, string? studentId, string? machineName)
	{
		if (string.IsNullOrEmpty(quizId))
		{
			return (Current: 0, Score: 0);
		}
		try
		{
			QuizBoard value = null;
			lock (_quizBoards)
			{
				_quizBoards.TryGetValue(quizId, out value);
			}
			if (value == null)
			{
				value = TryLoadQuizBoardData(quizId);
			}
			if (value != null)
			{
				QuizBoardEntry quizBoardEntry = value.Entries.FirstOrDefault((QuizBoardEntry e) => (!string.IsNullOrEmpty(studentId) && e.StudentId == studentId) || (!string.IsNullOrEmpty(clientId) && e.ClientId == clientId) || (!string.IsNullOrEmpty(machineName) && string.Equals(e.MachineName, machineName, StringComparison.OrdinalIgnoreCase)));
				if (quizBoardEntry != null && quizBoardEntry.Current > 0 && !quizBoardEntry.IsFinished)
				{
					return (Current: quizBoardEntry.Current, Score: quizBoardEntry.Score);
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习断点] 查询学生恢复进度失败: " + ex.Message);
		}
		return (Current: 0, Score: 0);
	}

	public bool TryGetVerifiedStudentQuizScore(string quizId, string clientId, string? studentId, string? machineName, out int verifiedScore, out bool isFinished)
	{
		verifiedScore = -1;
		isFinished = false;
		if (string.IsNullOrEmpty(quizId))
		{
			return false;
		}
		try
		{
			QuizBoard value = null;
			lock (_quizBoards)
			{
				_quizBoards.TryGetValue(quizId, out value);
			}
			if (value == null)
			{
				value = TryLoadQuizBoardData(quizId);
			}
			if (value == null)
			{
				return false;
			}
			QuizBoardEntry quizBoardEntry = value.Entries.FirstOrDefault((QuizBoardEntry e) => (!string.IsNullOrEmpty(studentId) && e.StudentId == studentId) || (!string.IsNullOrEmpty(clientId) && e.ClientId == clientId) || (!string.IsNullOrEmpty(machineName) && string.Equals(e.MachineName, machineName, StringComparison.OrdinalIgnoreCase)));
			if (quizBoardEntry != null)
			{
				verifiedScore = quizBoardEntry.Score;
				isFinished = quizBoardEntry.IsFinished;
				return true;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[交卷核验] 查询教师端看板成绩失败: " + ex.Message);
		}
		return false;
	}

	public string ComputeQuizGrade(int score)
	{
		if (score < QuizGradeA)
		{
			if (score < QuizGradeB)
			{
				if (score < QuizGradeC)
				{
					return "D";
				}
				return "C";
			}
			return "B";
		}
		return "A";
	}

	private QuizBoardEntry GetOrCreateEntry(QuizBoard board, string clientId, string studentId, string name, string machine)
	{
		QuizBoardEntry quizBoardEntry = board.Entries.FirstOrDefault((QuizBoardEntry e) => (!string.IsNullOrEmpty(studentId) && e.StudentId == studentId) || e.ClientId == clientId);
		if (quizBoardEntry == null)
		{
			quizBoardEntry = new QuizBoardEntry
			{
				ClientId = clientId,
				StudentId = studentId
			};
			board.Entries.Add(quizBoardEntry);
		}
		quizBoardEntry.ClientId = clientId;
		if (!string.IsNullOrEmpty(studentId))
		{
			quizBoardEntry.StudentId = studentId;
		}
		if (!string.IsNullOrWhiteSpace(name))
		{
			quizBoardEntry.StudentName = name;
		}
		else if (string.IsNullOrWhiteSpace(quizBoardEntry.StudentName) || quizBoardEntry.StudentName == "未知学生")
		{
			DeviceInfo deviceInfo = Devices.FirstOrDefault((DeviceInfo d) => d.ClientId == clientId || (!string.IsNullOrEmpty(machine) && string.Equals(d.MachineName, machine, StringComparison.OrdinalIgnoreCase)));
			quizBoardEntry.StudentName = ((!string.IsNullOrWhiteSpace(deviceInfo?.StudentName)) ? deviceInfo.StudentName : ((!string.IsNullOrWhiteSpace(machine)) ? machine : "未知学生"));
		}
		if (!string.IsNullOrWhiteSpace(machine))
		{
			quizBoardEntry.MachineName = machine;
		}
		quizBoardEntry.LastReportTime = DateTime.Now;
		return quizBoardEntry;
	}

	private static void MergeRecords(QuizBoardEntry entry, List<QuizQuestionRecord>? records)
	{
		if (records == null)
		{
			return;
		}
		foreach (QuizQuestionRecord record in records)
		{
			entry.Records[record.Q] = record;
			if (record.Ms > 0 && record.Ms < 800)
			{
				entry.IsSuspicious = true;
			}
		}
		entry.AnsweredCount = entry.Records.Count;
	}

	private void RecalcQuizBoard(QuizBoard board)
	{
		List<QuizBoardEntry> list = (from e in board.Entries
			orderby e.IsFinished descending, (!e.IsFinished) ? e.AnsweredCount : e.Score descending, e.CorrectCount descending, e.ElapsedMs
			select e).ToList();
		for (int num = 0; num < list.Count; num++)
		{
			list[num].Rank = num + 1;
		}
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			int num3 = board.Entries.IndexOf(list[num2]);
			if (num3 != num2 && num3 >= 0)
			{
				board.Entries.Move(num3, num2);
			}
		}
		foreach (IGrouping<int, QuizQuestionRecord> g in (from r in board.Entries.SelectMany((QuizBoardEntry e) => e.Records.Values)
			group r by r.Q into grouping
			orderby grouping.Key
			select grouping).ToList())
		{
			QuizQuestionStat quizQuestionStat = board.QuestionStats.FirstOrDefault((QuizQuestionStat s) => s.Q == g.Key);
			if (quizQuestionStat == null)
			{
				quizQuestionStat = new QuizQuestionStat
				{
					Q = g.Key
				};
				board.QuestionStats.Add(quizQuestionStat);
			}
			quizQuestionStat.Type = g.Select((QuizQuestionRecord r) => r.Type).FirstOrDefault((string t) => !string.IsNullOrEmpty(t)) ?? string.Empty;
			quizQuestionStat.Answered = g.Count();
			quizQuestionStat.Correct = g.Count((QuizQuestionRecord r) => r.Correct);
		}
		List<QuizQuestionStat> list2 = board.QuestionStats.OrderBy((QuizQuestionStat s) => s.Q).ToList();
		for (int num4 = 0; num4 < list2.Count; num4++)
		{
			int num5 = board.QuestionStats.IndexOf(list2[num4]);
			if (num5 != num4 && num5 >= 0)
			{
				board.QuestionStats.Move(num5, num4);
			}
		}
		BroadcastLeaderboardToStudents(board);
	}

	private void BroadcastLeaderboardToStudents(QuizBoard board)
	{
		try
		{
			ActiveQuizItem activeQuizItem = ActiveQuizzes.FirstOrDefault((ActiveQuizItem q) => q.QuizId == board.QuizId);
			if (activeQuizItem == null || !activeQuizItem.IsActive || !activeQuizItem.EnableLeaderboard || (DateTime.Now - _lastLeaderboardBroadcastTime).TotalMilliseconds < 800.0)
			{
				return;
			}
			_lastLeaderboardBroadcastTime = DateTime.Now;
			QuizLeaderboardSyncMessage syncMsg = new QuizLeaderboardSyncMessage
			{
				QuizId = board.QuizId,
				TotalStudents = board.Entries.Count,
				FinishedCount = board.Entries.Count((QuizBoardEntry e) => e.IsFinished),
				TopEntries = (from e in board.Entries.Take(30)
					select new QuizLeaderboardEntryDto
					{
						Rank = e.Rank,
						StudentName = e.StudentName,
						StudentId = e.StudentId,
						Score = e.Score,
						Grade = e.Grade,
						ElapsedMs = e.ElapsedMs,
						IsFinished = e.IsFinished
					}).ToList()
			};
			List<string> targetIds = activeQuizItem.TargetClientIds;
			Task.Run(async delegate
			{
				try
				{
					await _tcpServer.SendToTargetsAsync(targetIds, syncMsg);
				}
				catch (Exception ex2)
				{
					SimpleLogger.Warn("[排行榜广播] 发送同步包失败: " + ex2.Message);
				}
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[排行榜广播] 构造同步包失败: " + ex.Message);
		}
	}

	private void HandleQuizProgressReport(string clientId, QuizProgressReportMessage msg)
	{
		if (msg == null || string.IsNullOrEmpty(msg.QuizId))
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			QuizBoard board = GetOrCreateQuizBoard(msg.QuizId);
			QuizBoardEntry orCreateEntry = GetOrCreateEntry(board, clientId, msg.StudentId, msg.StudentName, msg.MachineName);
			if (!orCreateEntry.IsFinished)
			{
				if (msg.Total > 0)
				{
					orCreateEntry.Total = msg.Total;
				}
				orCreateEntry.Current = msg.Current;
				orCreateEntry.CorrectCount = Math.Max(orCreateEntry.CorrectCount, msg.CorrectCount);
				if (msg.Score > 0)
				{
					orCreateEntry.Score = msg.Score;
				}
				else if (orCreateEntry.Score == 0 && orCreateEntry.Total > 0 && orCreateEntry.CorrectCount > 0)
				{
					orCreateEntry.Score = (int)Math.Round((double)orCreateEntry.CorrectCount / (double)orCreateEntry.Total * 100.0);
				}
				orCreateEntry.ElapsedMs = msg.ElapsedMs;
				MergeRecords(orCreateEntry, msg.Records);
				if (orCreateEntry.AnsweredCount == 0 && orCreateEntry.Current > 1)
				{
					orCreateEntry.AnsweredCount = orCreateEntry.Current - 1;
				}
				RecalcQuizBoard(board);
				Task.Run(delegate
				{
					SaveQuizBoardToFile(board);
				});
			}
		});
	}

	private void HandleQuizFinalResult(string clientId, QuizFinalResultMessage msg)
	{
		if (msg == null || string.IsNullOrEmpty(msg.QuizId))
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			QuizBoard board = GetOrCreateQuizBoard(msg.QuizId);
			QuizBoardEntry orCreateEntry = GetOrCreateEntry(board, clientId, msg.StudentId, msg.StudentName, msg.MachineName);
			if (msg.Total > 0)
			{
				orCreateEntry.Total = msg.Total;
			}
			orCreateEntry.CorrectCount = msg.CorrectCount;
			orCreateEntry.Score = msg.Score;
			orCreateEntry.ElapsedMs = msg.ElapsedMs;
			MergeRecords(orCreateEntry, msg.Records);
			orCreateEntry.IsFinished = true;
			orCreateEntry.Grade = ComputeQuizGrade(msg.Score);
			RecalcQuizBoard(board);
			Task.Run(delegate
			{
				SaveQuizBoardToFile(board);
			});
			StatusText = $"「{orCreateEntry.StudentName}」已完成练习：{orCreateEntry.Score} 分（{orCreateEntry.Grade}）";
			SimpleLogger.Info($"[练习看板] {orCreateEntry.StudentName} 完成 [{msg.QuizId}] 得分={orCreateEntry.Score} 等级={orCreateEntry.Grade}");
		});
	}

	public static string GetQuizStorageDirectory()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartClassroomTeacher", "QuizData");
		if (!Directory.Exists(text))
		{
			Directory.CreateDirectory(text);
		}
		return text;
	}

	private static string GetQuizDataFilePath(string quizId)
	{
		string text = Path.Combine(GetQuizStorageDirectory(), "boards");
		if (!Directory.Exists(text))
		{
			Directory.CreateDirectory(text);
		}
		string text2 = string.Concat(quizId.Select((char c) => (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_'));
		return Path.Combine(text, text2 + ".json");
	}

	private static void TryMigrateLegacyQuizCache()
	{
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "quiz_cache");
			if (!Directory.Exists(path))
			{
				return;
			}
			string text = Path.Combine(GetQuizStorageDirectory(), "boards");
			if (!Directory.Exists(text))
			{
				Directory.CreateDirectory(text);
			}
			string[] files = Directory.GetFiles(path, "*.json");
			foreach (string text2 in files)
			{
				string text3 = Path.Combine(text, Path.GetFileName(text2));
				if (!File.Exists(text3))
				{
					File.Copy(text2, text3, overwrite: true);
				}
			}
		}
		catch
		{
		}
	}

	public void SaveActiveQuizzesToFile()
	{
		try
		{
			lock (_quizSaveLock)
			{
				List<ActiveQuizSaveDto> value = ActiveQuizzes.Select((ActiveQuizItem q) => new ActiveQuizSaveDto
				{
					QuizId = q.QuizId,
					Title = q.Title,
					SentTime = q.SentTime,
					TargetDescription = q.TargetDescription,
					TargetClientIds = ((q.TargetClientIds != null) ? new List<string>(q.TargetClientIds) : new List<string>()),
					HtmlContent = q.HtmlContent,
					Url = q.Url,
					AntiCheat = q.AntiCheat,
					EnableLeaderboard = q.EnableLeaderboard,
					AutoApproveEnabled = q.AutoApproveEnabled,
					AutoApproveScoreThreshold = q.AutoApproveScoreThreshold,
					IsExamMode = q.IsExamMode,
					IsActive = q.IsActive
				}).ToList();
				string path = Path.Combine(GetQuizStorageDirectory(), "active_quizzes.json");
				string contents = System.Text.Json.JsonSerializer.Serialize(value, new JsonSerializerOptions
				{
					WriteIndented = true
				});
				File.WriteAllText(path, contents);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[随堂练习存档] 保存练习历史失败: " + ex.Message);
		}
	}

	public void LoadActiveQuizzesFromFile()
	{
		try
		{
			string path = Path.Combine(GetQuizStorageDirectory(), "active_quizzes.json");
			if (!File.Exists(path))
			{
				return;
			}
			string json = File.ReadAllText(path);
			List<ActiveQuizSaveDto> list = System.Text.Json.JsonSerializer.Deserialize<List<ActiveQuizSaveDto>>(json);
			if (list == null || list.Count == 0)
			{
				return;
			}
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				ActiveQuizzes.Clear();
				foreach (ActiveQuizSaveDto item in list)
				{
					ActiveQuizzes.Add(new ActiveQuizItem
					{
						QuizId = item.QuizId,
						Title = item.Title,
						SentTime = item.SentTime,
						TargetDescription = item.TargetDescription,
						TargetClientIds = (item.TargetClientIds ?? new List<string>()),
						HtmlContent = item.HtmlContent,
						Url = item.Url,
						AntiCheat = item.AntiCheat,
						EnableLeaderboard = item.EnableLeaderboard,
						AutoApproveEnabled = item.AutoApproveEnabled,
						AutoApproveScoreThreshold = ((item.AutoApproveScoreThreshold > 0) ? item.AutoApproveScoreThreshold : 100),
						IsExamMode = item.IsExamMode,
						IsActive = item.IsActive
					});
				}
			});
			SimpleLogger.Info($"[随堂练习存档] 成功从本地恢复 {list.Count} 条随堂练习下发记录");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[随堂练习存档] 载入随堂练习记录失败: " + ex.Message);
		}
	}

	public void SaveQuizSubmissionsToFile()
	{
		try
		{
			lock (_quizSaveLock)
			{
				List<QuizSubmissionSaveDto> value = QuizSubmissions.Select((QuizSubmissionItem s) => new QuizSubmissionSaveDto
				{
					ClientId = s.ClientId,
					StudentId = s.StudentId,
					StudentName = s.StudentName,
					MachineName = s.MachineName,
					QuizId = s.QuizId,
					WindowTitle = s.WindowTitle,
					SubmitTime = s.SubmitTime,
					Status = s.Status,
					RejectReason = s.RejectReason,
					Score = s.Score,
					IsAutoApproved = s.IsAutoApproved
				}).ToList();
				string path = Path.Combine(GetQuizStorageDirectory(), "submissions.json");
				string contents = System.Text.Json.JsonSerializer.Serialize(value, new JsonSerializerOptions
				{
					WriteIndented = true
				});
				File.WriteAllText(path, contents);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[交卷核验存档] 保存交卷记录失败: " + ex.Message);
		}
	}

	public void LoadQuizSubmissionsFromFile()
	{
		try
		{
			string path = Path.Combine(GetQuizStorageDirectory(), "submissions.json");
			if (!File.Exists(path))
			{
				return;
			}
			string json = File.ReadAllText(path);
			List<QuizSubmissionSaveDto> list = System.Text.Json.JsonSerializer.Deserialize<List<QuizSubmissionSaveDto>>(json);
			if (list == null || list.Count == 0)
			{
				return;
			}
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				QuizSubmissions.Clear();
				foreach (QuizSubmissionSaveDto item in list)
				{
					QuizSubmissions.Add(new QuizSubmissionItem
					{
						ClientId = item.ClientId,
						StudentId = item.StudentId,
						StudentName = item.StudentName,
						MachineName = item.MachineName,
						QuizId = item.QuizId,
						WindowTitle = item.WindowTitle,
						SubmitTime = item.SubmitTime,
						Status = item.Status,
						RejectReason = item.RejectReason,
						Score = item.Score,
						IsAutoApproved = item.IsAutoApproved
					});
				}
			});
			SimpleLogger.Info($"[交卷核验存档] 成功从本地恢复 {list.Count} 条交卷核验记录");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[交卷核验存档] 载入交卷核验记录失败: " + ex.Message);
		}
	}

	public void InitQuizDataPersistence()
	{
		try
		{
			TryMigrateLegacyQuizCache();
			LoadActiveQuizzesFromFile();
			LoadQuizSubmissionsFromFile();
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习持久化] 初始化异常: " + ex.Message);
		}
	}

	private static void SaveQuizBoardToFile(QuizBoard board)
	{
		try
		{
			string quizDataFilePath = GetQuizDataFilePath(board.QuizId);
			string contents = System.Text.Json.JsonSerializer.Serialize(new QuizBoardSaveDto
			{
				QuizId = board.QuizId,
				Title = board.Title,
				Entries = board.Entries.Select((QuizBoardEntry e) => new QuizBoardEntryDto
				{
					ClientId = e.ClientId,
					StudentId = e.StudentId,
					StudentName = e.StudentName,
					MachineName = e.MachineName,
					Current = e.Current,
					Total = e.Total,
					CorrectCount = e.CorrectCount,
					Score = e.Score,
					ElapsedMs = e.ElapsedMs,
					IsFinished = e.IsFinished,
					Grade = e.Grade,
					IsSuspicious = e.IsSuspicious,
					Rank = e.Rank,
					AnsweredCount = e.AnsweredCount,
					Records = e.Records.Values.ToList()
				}).ToList()
			}, new JsonSerializerOptions
			{
				WriteIndented = true
			});
			File.WriteAllText(quizDataFilePath, contents);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习存档] 本地持久化保存失败: " + ex.Message);
		}
	}

	private static QuizBoard? TryLoadQuizBoardData(string quizId)
	{
		try
		{
			string quizDataFilePath = GetQuizDataFilePath(quizId);
			if (!File.Exists(quizDataFilePath))
			{
				return null;
			}
			QuizBoardSaveDto quizBoardSaveDto = System.Text.Json.JsonSerializer.Deserialize<QuizBoardSaveDto>(File.ReadAllText(quizDataFilePath));
			if (quizBoardSaveDto == null)
			{
				return null;
			}
			QuizBoard quizBoard = new QuizBoard
			{
				QuizId = quizBoardSaveDto.QuizId,
				Title = quizBoardSaveDto.Title
			};
			foreach (QuizBoardEntryDto entry in quizBoardSaveDto.Entries)
			{
				QuizBoardEntry quizBoardEntry = new QuizBoardEntry
				{
					ClientId = entry.ClientId,
					StudentId = entry.StudentId,
					StudentName = entry.StudentName,
					MachineName = entry.MachineName,
					Current = entry.Current,
					Total = entry.Total,
					CorrectCount = entry.CorrectCount,
					Score = entry.Score,
					ElapsedMs = entry.ElapsedMs,
					IsFinished = entry.IsFinished,
					Grade = entry.Grade,
					IsSuspicious = entry.IsSuspicious,
					Rank = entry.Rank,
					AnsweredCount = entry.AnsweredCount
				};
				if (entry.Records != null)
				{
					foreach (QuizQuestionRecord record in entry.Records)
					{
						quizBoardEntry.Records[record.Q] = record;
					}
				}
				quizBoard.Entries.Add(quizBoardEntry);
			}
			return quizBoard;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习存档] 本地持久化读取失败: " + ex.Message);
			return null;
		}
	}

	public string? ExportQuizBoard(QuizBoard board)
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "练习成绩导出");
			try
			{
				if (!Directory.Exists(text))
				{
					Directory.CreateDirectory(text);
				}
			}
			catch
			{
				text = Path.Combine(GetQuizStorageDirectory(), "exports");
				if (!Directory.Exists(text))
				{
					Directory.CreateDirectory(text);
				}
			}
			string value = string.Concat((board.Title ?? "练习").Select((char c) => (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_'));
			string text2 = Path.Combine(text, $"练习成绩_{value}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
			using XLWorkbook xLWorkbook = new XLWorkbook();
			IXLWorksheet iXLWorksheet = xLWorkbook.Worksheets.Add("排行榜");
			string[] array = new string[11]
			{
				"名次", "姓名", "学号", "机器", "状态", "得分", "等级", "答对", "总题数", "用时",
				"可疑"
			};
			for (int num = 0; num < array.Length; num++)
			{
				iXLWorksheet.Cell(1, num + 1).Value = array[num];
			}
			int num2 = 2;
			foreach (QuizBoardEntry entry in board.Entries)
			{
				iXLWorksheet.Cell(num2, 1).Value = entry.Rank;
				iXLWorksheet.Cell(num2, 2).Value = entry.StudentName;
				iXLWorksheet.Cell(num2, 3).Value = entry.StudentId;
				iXLWorksheet.Cell(num2, 4).Value = entry.MachineName;
				iXLWorksheet.Cell(num2, 5).Value = (entry.IsFinished ? "已完成" : "未完成");
				iXLWorksheet.Cell(num2, 6).Value = entry.Score;
				iXLWorksheet.Cell(num2, 7).Value = entry.Grade;
				iXLWorksheet.Cell(num2, 8).Value = entry.CorrectCount;
				iXLWorksheet.Cell(num2, 9).Value = entry.Total;
				iXLWorksheet.Cell(num2, 10).Value = entry.ElapsedDisplay;
				iXLWorksheet.Cell(num2, 11).Value = (entry.IsSuspicious ? "是" : "");
				num2++;
			}
			iXLWorksheet.Row(1).Style.Font.Bold = true;
			iXLWorksheet.Columns().AdjustToContents();
			IXLWorksheet iXLWorksheet2 = xLWorkbook.Worksheets.Add("单题统计");
			string[] array2 = new string[5] { "题号", "题型", "作答人数", "答对人数", "正确率" };
			for (int num3 = 0; num3 < array2.Length; num3++)
			{
				iXLWorksheet2.Cell(1, num3 + 1).Value = array2[num3];
			}
			num2 = 2;
			foreach (QuizQuestionStat questionStat in board.QuestionStats)
			{
				iXLWorksheet2.Cell(num2, 1).Value = questionStat.Q;
				iXLWorksheet2.Cell(num2, 2).Value = questionStat.Type;
				iXLWorksheet2.Cell(num2, 3).Value = questionStat.Answered;
				iXLWorksheet2.Cell(num2, 4).Value = questionStat.Correct;
				iXLWorksheet2.Cell(num2, 5).Value = ((questionStat.Answered > 0) ? (questionStat.CorrectRate / 100.0) : 0.0);
				iXLWorksheet2.Cell(num2, 5).Style.NumberFormat.Format = "0%";
				num2++;
			}
			iXLWorksheet2.Row(1).Style.Font.Bold = true;
			iXLWorksheet2.Columns().AdjustToContents();
			IXLWorksheet iXLWorksheet3 = xLWorkbook.Worksheets.Add("逐题明细");
			string[] array3 = new string[7] { "姓名", "学号", "题号", "题型", "是否答对", "尝试次数", "耗时(秒)" };
			for (int num4 = 0; num4 < array3.Length; num4++)
			{
				iXLWorksheet3.Cell(1, num4 + 1).Value = array3[num4];
			}
			num2 = 2;
			foreach (QuizBoardEntry entry2 in board.Entries)
			{
				foreach (QuizQuestionRecord item in entry2.Records.Values.OrderBy((QuizQuestionRecord x) => x.Q))
				{
					iXLWorksheet3.Cell(num2, 1).Value = entry2.StudentName;
					iXLWorksheet3.Cell(num2, 2).Value = entry2.StudentId;
					iXLWorksheet3.Cell(num2, 3).Value = item.Q;
					iXLWorksheet3.Cell(num2, 4).Value = item.Type;
					iXLWorksheet3.Cell(num2, 5).Value = (item.Correct ? "对" : "错");
					iXLWorksheet3.Cell(num2, 6).Value = item.Attempts;
					iXLWorksheet3.Cell(num2, 7).Value = Math.Round((double)item.Ms / 1000.0, 1);
					num2++;
				}
			}
			iXLWorksheet3.Row(1).Style.Font.Bold = true;
			iXLWorksheet3.Columns().AdjustToContents();
			xLWorkbook.SaveAs(text2);
			return text2;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("导出练习成绩失败", ex);
			StyledMessageBox.Show("导出失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			return null;
		}
	}

	public static async Task<string> FetchQuizPromptSpecAsync(bool forceRefresh = false)
	{
		if (!forceRefresh && _currentQuizPromptSpec != null && DateTime.UtcNow - _lastPromptFetchUtc < PromptCacheTtl)
		{
			return _currentQuizPromptSpec;
		}
		try
		{
			string text = TeacherConfig.Load().LicenseApiUrl?.TrimEnd('/');
			if (!string.IsNullOrWhiteSpace(text))
			{
				using HttpClient http = LicenseService.CreateSafeHttpClient(TimeSpan.FromSeconds(3.0));
				HttpResponseMessage httpResponseMessage = await http.GetAsync(text + "/api/quiz/prompt_spec");
				if (httpResponseMessage.IsSuccessStatusCode)
				{
					JObject jObject = JObject.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
					if (jObject["status"]?.ToString() == "ok")
					{
						string text2 = jObject["prompt_spec"]?.ToString();
						if (!string.IsNullOrWhiteSpace(text2))
						{
							_currentQuizPromptSpec = text2;
							_lastPromptFetchUtc = DateTime.UtcNow;
							IsCustomPromptSpec = jObject["is_custom"] != null && (bool)jObject["is_custom"];
							return text2;
						}
					}
				}
			}
		}
		catch
		{
		}
		if (_currentQuizPromptSpec == null)
		{
			_currentQuizPromptSpec = "学生需要调动兴趣，题目类型要丰富多样，不能只有选择题，也不能只做情景题、界面熟悉题、连线题、卡片题这几种。需自行设计并实现多种题型，包括但不限于：单选、多选、判断、填空、连线、配对、排序、分类、翻牌、闪卡、抽卡、卡牌、分支剧情、案例分析、角色扮演、对话选择、客服/销售模拟、故障排查、热点点击、界面标注、菜单寻宝、路径导航、模拟操作、沙箱任务、拖拽、拼图、简答、反思日志、方案设计、作品提交、闯关、限时挑战、答题PK、打地鼠、跑酷、塔防、转盘、大富翁、宾果、盲盒、消除、找茬、迷宫、密室逃脱、侦探推理、音频听辨、视频观察、代码填空、代码纠错、逻辑推理、数独、同伴互评、投票、问卷、模拟实验等；至少实现 8—12 种，选择题占比不超过 30%，可自行扩展。得分分为A、B、C、D几个档次（A≥90，B≥75，C≥60，其余D），游戏结束后在结算页显示姓名、得分、等级和用时。可以设计一下防止学生乱选的功能，选错的可以等待30s（旧课回顾不需要等待），错了也不要直接显示答案，可以等待期间将一些概念告诉他，让他自己从中找答案。每个知识点可以单独设计一个html页面。\r\n\r\n【页面要和课堂管理软件对接，请一并遵守】\r\n这个 html 会运行在课堂管理软件内置的浏览器里，软件提供全局对象 window.ClassQuiz，用来把学生的进度和成绩上报给教师端，教师端会实时显示进度和排行榜。在普通浏览器里预览时该对象不存在，必须静默忽略，页面仍要能独立运行。请在 <script> 最开头加上这一行，之后统一用 CQ：\r\n\r\nconst CQ = window.ClassQuiz || { start(){}, progress(){}, report(){}, finish(){}, getStudent(){ return {id:'',name:''}; }, getLastProgress(){ return { current: 1, score: 0 }; }, getLeaderboard(){ return { top: [], total: 0, finished: 0 }; } };\r\n\r\n1. 姓名与断点续答（防重启/换机/刷新）：用 CQ.getStudent() 取 {id, name}，name 不为空就直接使用，不要让学生再输入姓名；游戏载入时调用 const last = CQ.getLastProgress()，如果 last.current > 1，说明是学生重启电脑或刷新后继续答题，请直接跳到第 last.current 题/关卡继续作答，并恢复已有得分 last.score；如果 last.current <= 1 则正常从第 1 题开始。\r\n2. 点击开始游戏时调用一次 CQ.start()。\r\n3. 每进入新的一题或新的一关，调用 CQ.progress(当前题号, 总题数, 可选当前累计得分)，题号从 1 开始。\r\n4. 每道题最终确定对错后，调用一次 CQ.report({ q: 题号, type: '题型英文名', correct: true或false, attempts: 本题尝试次数, ms: 本题耗时毫秒, score: 当前累计得分 })。答错重试不要重复上报，只在该题最终答对或放弃时上报一次。简答、反思日志、方案设计、作品提交这类没有标准答案的题，correct 填 true。\r\n5. 全部结束时调用一次 CQ.finish({ score: 总分0到100的整数, total: 总题数, correct: 答对题数 })。游戏结算页可通过 CQ.getLeaderboard() 获取全班实时排行榜（包含 top 列表：rank, studentName, score, grade），展示班级前几名同学，增加全班竞赛氛围。\r\n6. 以上调用都用 try/catch 包起来，出错不能影响游戏。\r\n7. 只输出一个完整的 html 文件，不要输出解释文字。";
		}
		_lastPromptFetchUtc = DateTime.UtcNow;
		return _currentQuizPromptSpec;
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnShowAvatarInsteadOfScreenChanged(bool value)
	{
		OnPropertyChanged("ThumbnailCardWidth");
		OnPropertyChanged("ThumbnailPreviewHeight");
		OnPropertyChanged("AvatarWidth");
		if (value)
		{
			SimpleLogger.Info("[名册模式] 已开启一卡通照片墙模式");
			{
				foreach (DeviceInfo device in Devices)
				{
					if (device.AvatarImage == null && !string.IsNullOrEmpty(device.StudentId))
					{
						RequestStudentAvatar(device);
					}
				}
				return;
			}
		}
		SimpleLogger.Info("[名册模式] 已切换回屏幕监控模式");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnClassroomModeChanged(string value)
	{
		if (_isInternalModeChange)
		{
			return;
		}
		if (value == "lenient")
		{
			_disconnectShutdownEnabled = false;
			LenientMode = true;
			_config.ClassroomMode = "lenient";
			_config.Save();
			BackupForbiddenWords = ForbiddenWords;
			BackupTerminateForbiddenWords = TerminateForbiddenWords;
			ForbiddenWords = string.Empty;
			TerminateForbiddenWords = string.Empty;
			IsForbiddenWordsEnabled = false;
			if (IsFallbackActive)
			{
				IsFallbackActive = false;
				if (_inspectionService != null)
				{
					_inspectionService.SendStrictFallbackStatusAsync(active: false);
				}
			}
			Task.Run(async delegate
			{
				_ = 3;
				try
				{
					List<string> targetIds = (from d in Devices
						where !d.IsVirtual && d.Status != ClientStatus.Offline
						select d.ClientId).ToList();
					if (targetIds.Count > 0)
					{
						await _tcpServer.SendToTargetsAsync(targetIds, new DisableHealthCheckMessage
						{
							TargetClientIds = targetIds,
							ClientId = "teacher-server"
						});
						await Task.Delay(200);
						await _tcpServer.SendToTargetsAsync(targetIds, new DisconnectShutdownConfigMessage
						{
							ShutdownMinutes = 0,
							WarningMinutes = 0,
							Enabled = false,
							TargetClientIds = targetIds,
							ClientId = "teacher-server"
						});
						await UpdateForbiddenWordsAsync();
					}
					_auditService.Log("切换课堂模式", "全体", "宽松考试/自由模式 (已禁用自动关机/违禁词宽松)");
					System.Windows.Application.Current?.Dispatcher.Invoke(delegate
					{
						StatusText = "已切换为宽松考试/自由模式，已下发自动关机禁用指令";
					});
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("切换宽松模式失败", ex);
				}
			});
			return;
		}
		_disconnectShutdownEnabled = true;
		_config.ClassroomMode = "strict";
		_config.Save();
		if (!IsForbiddenWordsEnabled)
		{
			ForbiddenWords = BackupForbiddenWords;
			TerminateForbiddenWords = BackupTerminateForbiddenWords;
			IsForbiddenWordsEnabled = true;
		}
		Task.Run(async delegate
		{
			_ = 3;
			try
			{
				List<string> targetIds = (from d in Devices
					where !d.IsVirtual && d.Status != ClientStatus.Offline
					select d.ClientId).ToList();
				if (targetIds.Count > 0)
				{
					await _tcpServer.SendToTargetsAsync(targetIds, new EnableHealthCheckMessage
					{
						TargetClientIds = targetIds,
						ClientId = "teacher-server"
					});
					await Task.Delay(200);
					List<DeviceInfo> list = Devices.Where((DeviceInfo d) => targetIds.Contains(d.ClientId)).ToList();
					foreach (DeviceInfo item in list)
					{
						await SendDisconnectShutdownConfigAsync(item);
					}
					await UpdateForbiddenWordsAsync();
				}
				_auditService.Log("切换课堂模式", "全体", "严格授课模式 (已启用自动关机/违禁词严格)");
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					StatusText = "已切换为严格授课模式，已重新下发自动关机保护";
				});
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("切换严格模式失败", ex);
			}
		});
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsClassInSessionChanged(bool value)
	{
		_config.WasClassInSession = value;
		_config.Save();
		NotifyClassRecommendationChanged();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnOnlineCountChanged(int value)
	{
		if (_licenseMaxStudents >= 0)
		{
			int value2 = Devices.Count((DeviceInfo d) => !d.IsVirtual && d.Status != ClientStatus.Offline);
			LicenseStudentLimit = ((_licenseMaxStudents > 0) ? $"{value2} / {_licenseMaxStudents}" : $"{value2} / 不限制");
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastFrameRateChanged(int value)
	{
		_broadcastService?.UpdateFrameRate(value);
		ActiveBroadcastPreset = "";
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastBitrateKbpsChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.BitrateKbps = value;
			_broadcastService.UpdateEncoderParams(value);
		}
		ActiveBroadcastPreset = "";
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastCrfChanged(int value)
	{
		if (_broadcastService != null && BroadcastUseCrf)
		{
			_broadcastService.Crf = value;
			_broadcastService.UpdateEncoderParams(-1, value);
		}
		ActiveBroadcastPreset = "";
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastUseCrfChanged(bool value)
	{
		int crf = (value ? BroadcastCrf : (-1));
		if (_broadcastService != null)
		{
			_broadcastService.Crf = crf;
			_broadcastService.UpdateEncoderParams(-1, crf);
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastKeyframeIntervalChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.KeyframeInterval = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastMonitorIndexChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.MonitorIndex = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastFocusWidthChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.FocusWidth = value;
		}
		if (!IsFocusPresetMatchingDimensions(value, BroadcastFocusHeight))
		{
			ActiveFocusPreset = "";
		}
		OnPropertyChanged("BroadcastFocusRangeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastFocusHeightChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.FocusHeight = value;
		}
		if (!IsFocusPresetMatchingDimensions(BroadcastFocusWidth, value))
		{
			ActiveFocusPreset = "";
		}
		OnPropertyChanged("BroadcastFocusRangeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastFocusPercentChanged(int value)
	{
		(int W, int H) tuple = ComputePresetPixels(value);
		int item = tuple.W;
		int item2 = tuple.H;
		BroadcastFocusWidth = Math.Max(200, item);
		BroadcastFocusHeight = Math.Max(150, item2);
		if (_config != null)
		{
			_config.MouseFocusPercent = value;
		}
		OnPropertyChanged("BroadcastFocusRangeText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastNetworkModeChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.NetworkMode = (ScreenBroadcastSDK.SB_NetworkMode)value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastTargetAddressChanged(string value)
	{
		if (_broadcastService != null && !string.IsNullOrWhiteSpace(value))
		{
			_broadcastService.TargetAddress = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnTcpFallbackJpegQualityChanged(int value)
	{
		int num = Math.Clamp(value, 30, 85);
		if (_broadcastService != null)
		{
			_broadcastService.TcpFallbackJpegQuality = num;
		}
		if (_config.TcpFallbackJpegQuality != num)
		{
			_config.TcpFallbackJpegQuality = num;
			_config.Save();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableBroadcastAttentionCheckChanged(bool value)
	{
		_config.EnableBroadcastAttentionCheck = value;
		_config.Save();
		if (IsBroadcasting)
		{
			if (value)
			{
				ScheduleNextAttentionCheck();
			}
			else
			{
				StopAttentionCheckTimer();
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastAttentionCheckMinMinutesChanged(int value)
	{
		_config.BroadcastAttentionCheckMinMinutes = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastAttentionCheckMaxMinutesChanged(int value)
	{
		_config.BroadcastAttentionCheckMaxMinutes = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastAttentionCheckTimeoutSecondsChanged(int value)
	{
		_config.BroadcastAttentionCheckTimeoutSeconds = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastAttentionCheckRewardPointsChanged(int value)
	{
		_config.BroadcastAttentionCheckRewardPoints = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastAttentionCheckPenaltyPointsChanged(int value)
	{
		_config.BroadcastAttentionCheckPenaltyPoints = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableExamAttentionCheckChanged(bool value)
	{
		_config.EnableExamAttentionCheck = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnExamAttentionCheckIdleMinutesChanged(int value)
	{
		_config.ExamAttentionCheckIdleMinutes = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnExamAttentionCheckHighTrustMinutesChanged(int value)
	{
		_config.ExamAttentionCheckHighTrustMinutes = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnExamAttentionCheckTimeoutSecondsChanged(int value)
	{
		_config.ExamAttentionCheckTimeoutSeconds = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnExamAttentionCheckPenaltyPointsChanged(int value)
	{
		_config.ExamAttentionCheckPenaltyPoints = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnExamAttentionCheckRewardPointsChanged(int value)
	{
		_config.ExamAttentionCheckRewardPoints = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnBroadcastFocusEdgeThresholdChanged(int value)
	{
		if (_broadcastService != null)
		{
			_broadcastService.FocusEdgeThreshold = value;
		}
		_config.MouseFocusEdgeThreshold = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnShowMouseFocusOverlayChanged(bool value)
	{
		if (_config != null)
		{
			_config.ShowMouseFocusOverlay = value;
			_config.Save();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnViewModeChanged(string value)
	{
		OnPropertyChanged("IsListView");
		OnPropertyChanged("IsThumbnailView");
		OnPropertyChanged("IsSeatMapView");
		AutoRequestPerformance = value == "list";
		if (value == "seat_map")
		{
			RefreshSeatMap();
			string roomNameBySubnet = GetRoomNameBySubnet();
			if (!string.IsNullOrWhiteSpace(roomNameBySubnet))
			{
				EnsureRemoteSeatLayoutLoadedAsync(roomNameBySubnet);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSeatMapZoomRatioChanged(double value)
	{
		OnPropertyChanged("SeatMapZoomPercentText");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsDebugModeChanged(bool value)
	{
		if (_tcpServer != null)
		{
			_tcpServer.IsDebugMode = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsWriteDebugLogChanged(bool value)
	{
		SimpleLogger.IsDebugEnabled = value;
		SimpleLogger.Info("[调试选项] 写入详细 DEBUG 日志已" + (value ? "启用" : "禁用"));
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsLoggingEnabledChanged(bool value)
	{
		SimpleLogger.Enabled = value;
		_config.IsLoggingEnabled = value;
		_config.Save();
		if (value)
		{
			SimpleLogger.Info("[调试选项] 本地运行日志记录已手动启用");
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnMonitorStudentIdleChanged(bool value)
	{
		_config.MonitorStudentIdle = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnNotifyStudentScoreChanged(bool value)
	{
		_config.NotifyStudentScore = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnRemoteControlRefreshSettingChanged(int value)
	{
		_config.RemoteControlRefreshMs = Math.Clamp(value, 40, 500);
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnRemoteControlQualitySettingChanged(int value)
	{
		_config.RemoteControlQuality = Math.Clamp(value, 30, 90);
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableScheme1Changed(bool value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableScheme2Changed(bool value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableScheme3Changed(bool value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableSchemeABCCombinedChanged(bool value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeAMouseRangeThresholdChanged(int value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeBFewKeysThresholdChanged(int value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeBFewKeysCombineMouseChanged(bool value)
	{
		_config.SchemeBFewKeysCombineMouse = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeBFewKeysMouseThresholdChanged(int value)
	{
		_config.SchemeBFewKeysMouseThreshold = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeBSameKeyRatioChanged(float value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeBLongHoldMsChanged(double value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSchemeCSwitchMinThresholdChanged(int value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleExcludeAppsChanged(string value)
	{
		_config.IdleExcludeApps = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleOnlyAppsChanged(string value)
	{
		_config.IdleOnlyApps = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdlePenaltyDelayMinutesChanged(int value)
	{
		_config.IdlePenaltyDelayMinutes = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdlePenaltyPointsChanged(int value)
	{
		_config.IdlePenaltyPoints = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdlePenaltyIntervalMinutesChanged(int value)
	{
		_config.IdlePenaltyIntervalMinutes = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableIdleActiveTimeWindowChanged(bool value)
	{
		_config.EnableIdleActiveTimeWindow = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
		OnPropertyChanged("HasIdleActiveTimeError");
		OnPropertyChanged("IdleActiveTimeValidationMessage");
		RefreshIdleTimeScheduleBadge();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleActiveTimeRangesChanged(string value)
	{
		OnPropertyChanged("HasIdleActiveTimeError");
		OnPropertyChanged("IdleActiveTimeValidationMessage");
		if (!HasIdleActiveTimeError)
		{
			_config.IdleActiveTimeRanges = value ?? string.Empty;
			_config.Save();
			MarkIdleModeCustomIfModified();
			RefreshIdleTimeScheduleBadge();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableIdleBreakTimeSkipChanged(bool value)
	{
		_config.EnableIdleBreakTimeSkip = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
		OnPropertyChanged("HasIdleBreakTimeError");
		OnPropertyChanged("IdleBreakTimeValidationMessage");
		RefreshIdleTimeScheduleBadge();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleBreakTimeRangesChanged(string value)
	{
		OnPropertyChanged("HasIdleBreakTimeError");
		OnPropertyChanged("IdleBreakTimeValidationMessage");
		if (!HasIdleBreakTimeError)
		{
			_config.IdleBreakTimeRanges = value ?? string.Empty;
			_config.Save();
			MarkIdleModeCustomIfModified();
			RefreshIdleTimeScheduleBadge();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnActiveRewardMinutesChanged(int value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnActiveRewardPointsChanged(int value)
	{
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableClickFrequencyDetectionChanged(bool value)
	{
		_config.EnableClickFrequencyDetection = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnClickFrequency20SecThresholdChanged(int value)
	{
		_config.ClickFrequency20SecThreshold = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnPeakClicksPerSecondThresholdChanged(int value)
	{
		_config.PeakClicksPerSecondThreshold = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnClickFrequency5SecThresholdChanged(int value)
	{
		_config.ClickFrequency5SecThreshold = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnClickFrequencyWarningBufferSecondsChanged(int value)
	{
		_config.ClickFrequencyWarningBufferSeconds = value;
		_config.Save();
		MarkIdleModeCustomIfModified();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIdleDetectModeChanged(string value)
	{
		_config.IdleDetectMode = value;
		_config.Save();
		OnPropertyChanged("IsIdleModeLenient");
		OnPropertyChanged("IsIdleModeStrict");
		OnPropertyChanged("IsIdleModeCustom");
		OnPropertyChanged("IdleDetectModeDisplay");
		OnPropertyChanged("IdleDetectModeDescription");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedThemeIndexChanged(int value)
	{
		ThemeService.Instance.ApplyTheme(value);
		ThemeService.Instance.SaveTheme(value);
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnStudentSortModeChanged(string value)
	{
		SortDevices();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnEnableLoginGroupingChanged(bool value)
	{
		_config.EnableLoginGrouping = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnShowAbsentStudentsChanged(bool value)
	{
		_config.ShowAbsentStudents = value;
		_config.Save();
		SyncAbsentVirtualDevices();
		SortDevices();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnRequireMinOnlineForReportChanged(bool value)
	{
		_config.RequireMinOnlineForReport = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnShowFieldPerformanceChanged(bool value)
	{
		if (value != AutoRequestPerformance)
		{
			AutoRequestPerformance = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnAutoRequestPerformanceChanged(bool value)
	{
		if (value != ShowFieldPerformance)
		{
			ShowFieldPerformance = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnThumbnailScaleChanged(double value)
	{
		OnPropertyChanged("ThumbnailCardWidth");
		OnPropertyChanged("ThumbnailPreviewHeight");
		OnPropertyChanged("AvatarWidth");
		OnPropertyChanged("AvatarYOffset");
		OnPropertyChanged("HostNameFontSize");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnAvatarYOffsetValueChanged(double value)
	{
		OnPropertyChanged("AvatarYOffset");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnThumbnailZoomLevelChanged(int value)
	{
		RecalculateThumbnailScale();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnActiveSidebarPanelChanged(string value)
	{
		OnPropertyChanged("IsSidebarMonitor");
		OnPropertyChanged("IsSidebarBroadcast");
		OnPropertyChanged("IsSidebarControl");
		OnPropertyChanged("IsSidebarHomework");
		OnPropertyChanged("IsSidebarFile");
		OnPropertyChanged("IsSidebarInteract");
		OnPropertyChanged("IsSidebarSettings");
		OnPropertyChanged("IsSidebarGroup");
		OnPropertyChanged("IsSidebarLog");
		OnPropertyChanged("IsSidebarRecording");
		OnPropertyChanged("IsSidebarSuggestion");
		OnPropertyChanged("IsSidebarClassStatus");
		OnPropertyChanged("SelectedSidebarTabIndex");
		SelectedFunctionTabIndex = SelectedSidebarTabIndex;
		if (value == "monitor" && !IsMonitoring && !IsBroadcasting && _wasMonitoringBeforeBroadcast)
		{
			_wasMonitoringBeforeBroadcast = false;
			StartMonitoring();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnActiveRightPanelChanged(string value)
	{
		OnPropertyChanged("IsRightPanelOverview");
		OnPropertyChanged("IsRightPanelChat");
		OnPropertyChanged("IsRightPanelAttend");
		OnPropertyChanged("IsRightPanelHand");
		if (!(value == "chat"))
		{
			return;
		}
		if (!IsPrivateChatMode)
		{
			UnreadBroadcastCount = 0;
		}
		else if (ChatTargetDevice != null)
		{
			ChatSession chatSession = ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == ChatTargetDevice.ClientId);
			if (chatSession != null)
			{
				chatSession.UnreadCount = 0;
			}
		}
		UpdateUnreadProperties();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHandRaiseTabModeChanged(string value)
	{
		OnPropertyChanged("IsHandRaiseTabCurrent");
		OnPropertyChanged("IsHandRaiseTabHistory");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsHomeworkListViewChanged(bool value)
	{
		OnPropertyChanged("IsHomeworkCardView");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnHomeworkSortModeChanged(string value)
	{
		SortHomeworkByMode();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnTerminateForbiddenWordsChanged(string value)
	{
		if (_isSyncingForbiddenWordsFromTags)
		{
			return;
		}
		List<string> list = (from w in (value ?? "").Split(new char[4] { '|', ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select w.Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
			where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
			select w).Distinct().ToList();
		TerminateForbiddenWordsTags.Clear();
		foreach (string item in list)
		{
			TerminateForbiddenWordsTags.Add(item);
		}
		TerminateForbiddenWordsTrashTags.Clear();
		OnPropertyChanged("HasTerminateTrash");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsPrivateChatModeChanged(bool value)
	{
		OnPropertyChanged("ChatTargetDisplay");
		_chatItemsView?.Refresh();
		this.RequestScrollToBottom?.Invoke();
		if (!IsRightPanelChat)
		{
			return;
		}
		if (value && ChatTargetDevice != null)
		{
			ChatSession chatSession = ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == ChatTargetDevice.ClientId);
			if (chatSession != null)
			{
				chatSession.UnreadCount = 0;
			}
		}
		else if (!value)
		{
			UnreadBroadcastCount = 0;
		}
		UpdateUnreadProperties();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnChatTargetDeviceChanged(DeviceInfo? value)
	{
		OnPropertyChanged("ChatTargetDisplay");
		_chatItemsView?.Refresh();
		this.RequestScrollToBottom?.Invoke();
		if (IsRightPanelChat && IsPrivateChatMode && value != null)
		{
			ChatSession chatSession = ChatSessions.FirstOrDefault((ChatSession s) => s.ClientId == value.ClientId);
			if (chatSession != null)
			{
				chatSession.UnreadCount = 0;
				UpdateUnreadProperties();
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnUnreadBroadcastCountChanged(int value)
	{
		UpdateUnreadProperties();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnPendingChatImageChanged(BitmapSource? value)
	{
		OnPropertyChanged("HasPendingChatImage");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnUnreadChatCountChanged(int value)
	{
		OnPropertyChanged("UnreadAssistTotal");
		OnPropertyChanged("UnreadPrivateAssistTotal");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnUnreadLeaveCountChanged(int value)
	{
		OnPropertyChanged("UnreadAssistTotal");
		OnPropertyChanged("UnreadPrivateAssistTotal");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsLeaveRequestAllowedChanged(bool value)
	{
		if (_tcpServer != null)
		{
			LeaveControlMessage message = new LeaveControlMessage
			{
				IsAllowed = value
			};
			List<string> list = (from d in Devices
				where !d.IsVirtual && d.Status != ClientStatus.Offline && d.ProtocolVersion >= 2
				select d.ClientId).ToList();
			if (list.Count > 0)
			{
				_tcpServer.SendToTargetsAsync(list, message);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedFunctionTabIndexChanged(int value)
	{
		OnPropertyChanged("IsTabOverview");
		OnPropertyChanged("IsTabControl");
		OnPropertyChanged("IsTabInteract");
		OnPropertyChanged("IsTabBroadcast");
		OnPropertyChanged("IsTabFile");
		OnPropertyChanged("IsTabGroup");
		OnPropertyChanged("IsTabSettings");
		OnPropertyChanged("IsTabLog");
		OnPropertyChanged("IsTabRecording");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedGroupChanged(GroupInfo? value)
	{
		RefreshSelectedGroupMembers();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnForbiddenWordsChanged(string value)
	{
		if (_isSyncingForbiddenWordsFromTags)
		{
			return;
		}
		List<string> list = (from w in (value ?? "").Split(new char[4] { '|', ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select w.Trim().Trim('[', ']', '"', '\'', ' ', '\r', '\t') into w
			where !string.IsNullOrEmpty(w) && w != "[" && w != "]"
			select w).Distinct().ToList();
		ForbiddenWordsTags.Clear();
		foreach (string item in list)
		{
			ForbiddenWordsTags.Add(item);
		}
		ForbiddenWordsTrashTags.Clear();
		OnPropertyChanged("HasForbiddenTrash");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnLenientModeChanged(bool value)
	{
		if (IsClassInSession)
		{
			UpdateForbiddenWordsAsync();
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnRandomCallScopeChanged(int value)
	{
		_config.RandomCallScope = value;
		_config.Save();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedNetworkInterfaceChanged(NetworkInterfaceInfo? value)
	{
		if (value != null)
		{
			ServerIp = value.Address.ToString();
			if (_broadcastService != null)
			{
				_broadcastService.MulticastInterface = value.Address.ToString();
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnIsSnapshotUploadingChanged(bool value)
	{
		ManualUploadSnapshotCommand.NotifyCanExecuteChanged();
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedAttendanceClassChanged(string value)
	{
		OnPropertyChanged("ClassModeBadge");
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnDisableClassSwitchDetectionThisSessionChanged(bool value)
	{
		if (value && HasClassSwitchRecommendation)
		{
			HasClassSwitchRecommendation = false;
		}
	}
}
