using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Models;
using StudentAgent.Services;
using StudentAgent.ViewModels;

namespace StudentAgent.Views;

public partial class HtmlQuizWindow : Window
{
	private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

	private struct KBDLLHOOKSTRUCT
	{
		public uint vkCode;

		public uint scanCode;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private static readonly Dictionary<string, HtmlQuizWindow> _activeQuizWindows = new Dictionary<string, HtmlQuizWindow>();

	private static readonly object _examSecurityLock = new object();

	private static TdKeybdClient? _sharedTdKeybd;

	private static int _examSecurityRefCount = 0;

	private static HtmlQuizWindow? _currentActiveExamWindow;

	private bool _examSecurityAcquired;

	private readonly string? _rawHtml;

	private readonly string? _targetUrl;

	private bool _antiCheat;

	private bool _isExamMode;

	private bool _isInitialized;

	private bool _allowClose;

	private bool _isShowingDialog;

	private DateTime _lastScrollTime = DateTime.MinValue;

	private DateTime _lastClickTime = DateTime.MinValue;

	private DateTime _lastTextInputTime = DateTime.MinValue;

	private DateTime _lastCompositeActivityTime = DateTime.Now;

	private int _consecutiveKeyStrokes;

	private bool _hasReportedScore;

	private readonly ObservableCollection<QuizLeaderboardEntryDto> _leaderboardEntries = new ObservableCollection<QuizLeaderboardEntryDto>();

	private DateTime _highTrustUntil = DateTime.MinValue;

	private DispatcherTimer? _examIdleWatchTimer;

	private DispatcherTimer? _attentionCountdownTimer;

	private Action<bool, int>? _attentionCallback;

	private int _attentionTotalSeconds = 30;

	private int _attentionRemainingSeconds = 30;

	private bool _isAttentionCompleted;

	private bool _isAttentionChecking;

	private static readonly Random _attentionRnd = new Random();

	private double _currentPopupOffsetX;

	private double _currentPopupOffsetY;

	private DateTime _attentionShownTime = DateTime.MinValue;

	private int _accumulatedRewardPoints;

	private int _accumulatedPenaltyPoints;

	private int _currentCheckReward = 2;

	private int _currentCheckPenalty = 3;

	private string _quizStudentId = string.Empty;

	private string _quizStudentName = string.Empty;

	private DateTime _lastQuizProgressSent = DateTime.MinValue;

	private bool _quizFinishSent;

	private QuizLeaderboardSyncMessage? _lastLeaderboardSync;

	private const int WH_KEYBOARD_LL = 13;

	private const int WM_KEYDOWN = 256;

	private const int WM_KEYUP = 257;

	private const int WM_SYSKEYDOWN = 260;

	private const int WM_SYSKEYUP = 261;

	private const uint KEYEVENTF_KEYUP = 2u;

	private nint _examHookHandle = IntPtr.Zero;

	private LowLevelKeyboardProc? _examHookProc;

	private bool _isCheckSubmitted;






























	public static HtmlQuizWindow? CurrentActiveExamWindow => _currentActiveExamWindow;

	public string QuizId { get; }

	public bool EnableExamAttentionCheck { get; set; } = true;

	public int ExamIdleMinutes { get; set; } = 5;

	public int ExamHighTrustMinutes { get; set; } = 15;

	public int ExamTimeoutSeconds { get; set; } = 30;

	public int ExamPenaltyPoints { get; set; } = 3;

	public int ExamRewardPoints { get; set; } = 2;

	public int ResumeCurrent { get; set; } = 1;

	public int ResumeScore { get; set; }

	public bool EnableLeaderboard { get; set; } = true;

	public HtmlQuizWindow(string quizId, string? htmlContent, string? targetUrl, string windowTitle = "随堂练习", bool antiCheat = true, bool isExamMode = false)
	{
		InitializeComponent();
		QuizId = (string.IsNullOrWhiteSpace(quizId) ? $"quiz_{Guid.NewGuid():N}" : quizId);
		_rawHtml = htmlContent;
		_targetUrl = targetUrl;
		_antiCheat = antiCheat || isExamMode;
		_isExamMode = isExamMode;
		WindowTitleText.Text = ((!string.IsNullOrWhiteSpace(windowTitle)) ? windowTitle : (_isExamMode ? "在线考试" : "随堂练习"));
		base.Title = WindowTitleText.Text;
		ApplyModeStyles();
		base.Deactivated += delegate
		{
			if (!_allowClose && _isExamMode && !_isShowingDialog && !_isAttentionChecking && !StudentLeaderboardWindow.IsActiveInstance && (_currentActiveExamWindow == null || _currentActiveExamWindow == this || !_currentActiveExamWindow._isExamMode || !_currentActiveExamWindow.IsLoaded))
			{
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					if (!_allowClose && _isExamMode && !_isShowingDialog && !_isAttentionChecking && !StudentLeaderboardWindow.IsActiveInstance && (_currentActiveExamWindow == null || _currentActiveExamWindow == this || !_currentActiveExamWindow._isExamMode || !_currentActiveExamWindow.IsLoaded))
					{
						base.Topmost = true;
						Activate();
						Focus();
					}
				}, DispatcherPriority.Send);
			}
		};
		base.Activated += delegate
		{
			if (_isExamMode)
			{
				ReleaseStuckModifierKeys();
			}
		};
		base.Loaded += HtmlQuizWindow_Loaded;
		base.Closed += HtmlQuizWindow_Closed;
		base.SizeChanged += delegate
		{
			RepositionAttentionPopup();
		};
		base.LocationChanged += delegate
		{
			RepositionAttentionPopup();
		};
		BtnLeaderboard.Visibility = ((!EnableLeaderboard) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void ApplyModeStyles()
	{
		if (_isExamMode)
		{
			_currentActiveExamWindow = this;
			base.WindowState = WindowState.Normal;
			base.WindowStyle = WindowStyle.None;
			base.WindowState = WindowState.Maximized;
			base.Topmost = true;
			AntiCheatBadge.Visibility = Visibility.Visible;
			AntiCheatBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FEE2E2"));
			AntiCheatBadge.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F87171"));
			AntiCheatBadgeText.Text = "\ud83d\udd12 强制全屏考试模式 (已屏蔽切屏/快捷键/Ctrl+Alt+Del)";
			AntiCheatBadgeText.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B91C1C"));
			LoadingText.Text = "\ud83d\udcdd 正在载入考试系统...";
			BottomTipText.Text = "⚠\ufe0f 强制考试中：全屏锁定，切屏及快捷键已被屏蔽，请直接在页面中答题并提交。教师统一收回后自动退出。";
			AntiCheatStatusText.Text = "已启用 全屏安全沙盒环境 (内核级按键防护)";
			BtnReload.Visibility = Visibility.Collapsed;
			InstallExamKeyboardHook();
			AcquireExamSecurity();
			if (BtnSubmitCheck != null)
			{
				BtnSubmitCheck.Visibility = Visibility.Visible;
				if (!_isCheckSubmitted)
				{
					UpdateSubmitCheckButtonVisual(isEnabled: true, "#2563EB", "#1D4ED8", "✉", "申请交卷检查");
				}
			}
			if (TeacherControlBadge != null)
			{
				TeacherControlBadge.Visibility = Visibility.Collapsed;
			}
		}
		else
		{
			base.WindowState = WindowState.Normal;
			base.WindowStyle = WindowStyle.SingleBorderWindow;
			base.Topmost = false;
			base.Width = 1024.0;
			base.Height = 720.0;
			BtnReload.Visibility = Visibility.Visible;
			LoadingText.Text = "\ud83d\udcdd 正在载入随堂练习...";
			BottomTipText.Text = "\ud83d\udca1 随堂练习中：可自由调整窗口大小答题，做题完成后请在页面中提交。";
			if (BtnSubmitCheck != null)
			{
				BtnSubmitCheck.Visibility = Visibility.Collapsed;
			}
			if (TeacherControlBadge != null)
			{
				TeacherControlBadge.Visibility = Visibility.Visible;
			}
			if (_antiCheat)
			{
				AntiCheatBadge.Visibility = Visibility.Visible;
				AntiCheatBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FEF3C7"));
				AntiCheatBadge.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FCD34D"));
				AntiCheatBadgeText.Text = "\ud83d\udee1\ufe0f 随堂做题防作弊模式 (自由窗口)";
				AntiCheatBadgeText.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B45309"));
				AntiCheatStatusText.Text = "防作弊安全模式 (标准窗口)";
			}
			else
			{
				AntiCheatBadge.Visibility = Visibility.Collapsed;
				AntiCheatStatusText.Text = "标准练习模式 (Chromium 内核)";
			}
		}
	}

	public void UpdateExamMode(bool isExamMode)
	{
		base.Dispatcher.Invoke(delegate
		{
			if (_isExamMode != isExamMode)
			{
				_isExamMode = isExamMode;
				_antiCheat = _antiCheat || _isExamMode;
				if (_isExamMode)
				{
					_currentActiveExamWindow = this;
					TopDropdownBar.SetExamMode(isExam: true);
					ApplyModeStyles();
					StartExamIdleMonitoring();
					SimpleLogger.Info("[做题窗口] 已动态切换为强制全屏考试模式 [" + QuizId + "]");
				}
				else
				{
					StopExamIdleMonitoring();
					if (_currentActiveExamWindow == this)
					{
						_currentActiveExamWindow = _activeQuizWindows.Values.LastOrDefault((HtmlQuizWindow w) => w != this && w._isExamMode && w.IsLoaded);
						if (_currentActiveExamWindow != null)
						{
							_currentActiveExamWindow.Topmost = true;
							_currentActiveExamWindow.Activate();
							_currentActiveExamWindow.Focus();
						}
					}
					UninstallExamKeyboardHook();
					ReleaseExamSecurity();
					TopDropdownBar.SetExamMode(isExam: false);
					ApplyModeStyles();
					base.Left = Math.Max(0.0, (SystemParameters.PrimaryScreenWidth - base.Width) / 2.0);
					base.Top = Math.Max(0.0, (SystemParameters.PrimaryScreenHeight - base.Height) / 2.0);
					SimpleLogger.Info("[做题窗口] 已动态切换为小屏自由模式 [" + QuizId + "]");
				}
			}
		});
	}

	public static void OpenOrActivate(OpenUrlMessage msg)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string text = (string.IsNullOrWhiteSpace(msg.QuizId) ? msg.WindowTitle : msg.QuizId);
			if (!string.IsNullOrEmpty(text) && _activeQuizWindows.TryGetValue(text, out HtmlQuizWindow value) && value.IsLoaded)
			{
				value.EnableExamAttentionCheck = msg.EnableExamAttentionCheck;
				value.ExamIdleMinutes = ((msg.ExamIdleMinutes > 0) ? msg.ExamIdleMinutes : 5);
				value.ExamHighTrustMinutes = ((msg.ExamHighTrustMinutes > 0) ? msg.ExamHighTrustMinutes : 15);
				value.ExamTimeoutSeconds = ((msg.ExamTimeoutSeconds > 0) ? msg.ExamTimeoutSeconds : 30);
				value.ExamPenaltyPoints = msg.ExamPenaltyPoints;
				value.ExamRewardPoints = msg.ExamRewardPoints;
				value.EnableLeaderboard = msg.EnableLeaderboard;
				value.BtnLeaderboard.Visibility = ((!msg.EnableLeaderboard) ? Visibility.Collapsed : Visibility.Visible);
				if (!msg.EnableLeaderboard)
				{
					StudentLeaderboardWindow.CloseIfOpen(value.QuizId);
				}
				if (msg.ResumeCurrent > 1 && value.ResumeCurrent <= 1)
				{
					value.ResumeCurrent = msg.ResumeCurrent;
					value.ResumeScore = msg.ResumeScore;
				}
				value.UpdateExamMode(msg.IsExamMode);
				if (value.WindowState == WindowState.Minimized)
				{
					value.WindowState = (msg.IsExamMode ? WindowState.Maximized : WindowState.Normal);
				}
				value.Activate();
				value.Focus();
			}
			else
			{
				HtmlQuizWindow htmlQuizWindow = new HtmlQuizWindow(text ?? string.Empty, msg.HtmlContent, msg.Url, msg.WindowTitle ?? (msg.IsExamMode ? "在线考试" : "随堂练习"), msg.AntiCheat, msg.IsExamMode)
				{
					EnableExamAttentionCheck = msg.EnableExamAttentionCheck,
					ExamIdleMinutes = ((msg.ExamIdleMinutes > 0) ? msg.ExamIdleMinutes : 5),
					ExamHighTrustMinutes = ((msg.ExamHighTrustMinutes > 0) ? msg.ExamHighTrustMinutes : 15),
					ExamTimeoutSeconds = ((msg.ExamTimeoutSeconds > 0) ? msg.ExamTimeoutSeconds : 30),
					ExamPenaltyPoints = msg.ExamPenaltyPoints,
					ExamRewardPoints = msg.ExamRewardPoints,
					EnableLeaderboard = msg.EnableLeaderboard,
					ResumeCurrent = ((msg.ResumeCurrent <= 0) ? 1 : msg.ResumeCurrent),
					ResumeScore = msg.ResumeScore
				};
				_activeQuizWindows[text ?? string.Empty] = htmlQuizWindow;
				htmlQuizWindow.Show();
				htmlQuizWindow.Activate();
			}
		});
	}

	public static void OpenOrActivate(string quizId, string? htmlContent, string? targetUrl, string windowTitle, bool antiCheat, bool isExamMode = false)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			string text = (string.IsNullOrWhiteSpace(quizId) ? windowTitle : quizId);
			if (_activeQuizWindows.TryGetValue(text, out HtmlQuizWindow value) && value.IsLoaded)
			{
				value.UpdateExamMode(isExamMode);
				if (value.WindowState == WindowState.Minimized)
				{
					value.WindowState = (isExamMode ? WindowState.Maximized : WindowState.Normal);
				}
				value.Activate();
				value.Focus();
			}
			else
			{
				HtmlQuizWindow htmlQuizWindow = new HtmlQuizWindow(text, htmlContent, targetUrl, windowTitle, antiCheat, isExamMode);
				_activeQuizWindows[text] = htmlQuizWindow;
				htmlQuizWindow.Show();
				htmlQuizWindow.Activate();
			}
		});
	}

	public static void OpenOrActivate(string quizId, string htmlContent, string windowTitle, bool antiCheat)
	{
		OpenOrActivate(quizId, htmlContent, null, windowTitle, antiCheat);
	}

	public static void CloseQuiz(string quizId)
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (string.IsNullOrWhiteSpace(quizId) || string.Equals(quizId, "all", StringComparison.OrdinalIgnoreCase))
			{
				CloseAll();
			}
			else
			{
				if (_activeQuizWindows.TryGetValue(quizId, out HtmlQuizWindow value))
				{
					_activeQuizWindows.Remove(quizId);
					try
					{
						value.ForceClose();
						SimpleLogger.Info("教师端已远程收回随堂练习/考试窗口 [" + quizId + "]");
						return;
					}
					catch
					{
						return;
					}
				}
				if (_activeQuizWindows.Count > 0)
				{
					CloseAll();
				}
			}
		});
	}

	public static void CloseAll()
	{
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			List<HtmlQuizWindow> list = _activeQuizWindows.Values.ToList();
			_activeQuizWindows.Clear();
			foreach (HtmlQuizWindow item in list)
			{
				try
				{
					item.ForceClose();
				}
				catch
				{
				}
			}
			TopDropdownBar.SetExamMode(isExam: false);
		});
	}

	public void ForceClose()
	{
		_allowClose = true;
		UninstallExamKeyboardHook();
		ReleaseExamSecurity();
		try
		{
			Close();
		}
		catch
		{
		}
	}

	private MessageBoxResult ShowExamSafeMessageBox(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
	{
		_isShowingDialog = true;
		bool topmost = base.Topmost;
		try
		{
			if (_isExamMode)
			{
				base.Topmost = false;
			}
			return System.Windows.MessageBox.Show(this, messageBoxText, caption, button, icon);
		}
		finally
		{
			_isShowingDialog = false;
			if (_isExamMode)
			{
				base.Topmost = topmost;
				Activate();
				Focus();
			}
		}
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!_allowClose)
		{
			e.Cancel = true;
			string messageBoxText = (_isExamMode ? "强制在线考试正在进行中，需等待教师端统一收回后自动退出。" : "随堂练习正在进行中，需等待教师端统一收回后自动关闭。");
			ShowExamSafeMessageBox(messageBoxText, "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		else
		{
			base.OnClosing(e);
		}
	}

	private async void HtmlQuizWindow_Loaded(object sender, RoutedEventArgs e)
	{
		if (_isExamMode)
		{
			_currentActiveExamWindow = this;
			TopDropdownBar.SetExamMode(isExam: true);
			StartExamIdleMonitoring();
		}
		WebView.PreviewKeyDown += Window_PreviewKeyDown;
		WebView.PreviewMouseWheel += WebView_PreviewMouseWheel;
		WebView.PreviewMouseDown += delegate
		{
			RecordActivity("click");
		};
		await InitializeWebViewAsync();
	}

	private void WebView_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (_isExamMode && (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || (GetAsyncKeyState(17) & 0x8000) != 0))
		{
			e.Handled = true;
		}
		else
		{
			RecordActivity("scroll");
		}
	}

	private void HtmlQuizWindow_Closed(object? sender, EventArgs e)
	{
		_activeQuizWindows.Remove(QuizId);
		StopExamIdleMonitoring();
		UninstallExamKeyboardHook();
		ReleaseExamSecurity();
		if (_currentActiveExamWindow == this)
		{
			_currentActiveExamWindow = _activeQuizWindows.Values.LastOrDefault((HtmlQuizWindow w) => w != this && w._isExamMode && w.IsLoaded);
			if (_currentActiveExamWindow != null)
			{
				_currentActiveExamWindow.Topmost = true;
				_currentActiveExamWindow.Activate();
				_currentActiveExamWindow.Focus();
			}
		}
		if (_isExamMode && !_activeQuizWindows.Values.Any((HtmlQuizWindow w) => w._isExamMode && w.IsLoaded))
		{
			TopDropdownBar.SetExamMode(isExam: false);
		}
	}

	private void AcquireExamSecurity()
	{
		if (_examSecurityAcquired)
		{
			return;
		}
		lock (_examSecurityLock)
		{
			_examSecurityRefCount++;
			if (_examSecurityRefCount == 1)
			{
				try
				{
					if (_sharedTdKeybd == null)
					{
						_sharedTdKeybd = new TdKeybdClient();
					}
					bool value = _sharedTdKeybd.BlockSas();
					SimpleLogger.Info($"[考试模式] TDKeybd 驱动拦截 Ctrl+Alt+Del 结果: {value}");
				}
				catch (Exception ex)
				{
					SimpleLogger.Error("[考试模式] 调用 TdKeybd.BlockSas 异常", ex);
				}
				SetExamSecurityPolicies(disabled: true);
			}
			_examSecurityAcquired = true;
		}
	}

	private void ReleaseExamSecurity()
	{
		if (!_examSecurityAcquired)
		{
			return;
		}
		lock (_examSecurityLock)
		{
			if (_examSecurityRefCount > 0)
			{
				_examSecurityRefCount--;
				if (_examSecurityRefCount == 0)
				{
					try
					{
						_sharedTdKeybd?.UnblockSas();
						_sharedTdKeybd?.Dispose();
						_sharedTdKeybd = null;
						SimpleLogger.Info("[考试模式] TDKeybd 驱动 SAS 拦截已解除");
					}
					catch (Exception ex)
					{
						SimpleLogger.Error("[考试模式] 解除 TdKeybd.UnblockSas 异常", ex);
					}
					SetExamSecurityPolicies(disabled: false);
				}
			}
			_examSecurityAcquired = false;
		}
	}

	private static void SetExamSecurityPolicies(bool disabled)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
			if (registryKey != null)
			{
				if (disabled)
				{
					registryKey.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
					registryKey.SetValue("DisableLockWorkstation", 1, RegistryValueKind.DWord);
					registryKey.SetValue("DisableChangePassword", 1, RegistryValueKind.DWord);
					SimpleLogger.Info("[考试模式] 安全策略生效：已禁用任务管理器、锁屏及改密码");
				}
				else
				{
					registryKey.DeleteValue("DisableTaskMgr", throwOnMissingValue: false);
					registryKey.DeleteValue("DisableLockWorkstation", throwOnMissingValue: false);
					registryKey.DeleteValue("DisableChangePassword", throwOnMissingValue: false);
					SimpleLogger.Info("[考试模式] 安全策略恢复：已解除任务管理器、锁屏及改密码限制");
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[考试模式] 设置安全策略注册表异常: " + ex.Message);
		}
	}

	private static List<QuizQuestionRecord> ParseQuizRecords(JsonElement root)
	{
		List<QuizQuestionRecord> list = new List<QuizQuestionRecord>();
		if (root.TryGetProperty("records", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (list.Count >= 200)
				{
					break;
				}
				list.Add(new QuizQuestionRecord
				{
					Q = ((item.TryGetProperty("q", out var value2) && value2.TryGetInt32(out var value3)) ? value3 : 0),
					Type = (item.TryGetProperty("type", out var value4) ? (value4.GetString() ?? string.Empty) : string.Empty),
					Correct = (item.TryGetProperty("correct", out var value5) && value5.ValueKind == JsonValueKind.True),
					Attempts = ((!item.TryGetProperty("attempts", out var value6) || !value6.TryGetInt32(out var value7)) ? 1 : Math.Max(1, value7)),
					Ms = ((item.TryGetProperty("ms", out var value8) && value8.TryGetInt64(out var value9)) ? Math.Max(0L, value9) : 0)
				});
			}
		}
		return list;
	}

	private static int GetInt(JsonElement root, string name)
	{
		if (!root.TryGetProperty(name, out var value) || !value.TryGetInt32(out var value2))
		{
			return 0;
		}
		return value2;
	}

	private static long GetLong(JsonElement root, string name)
	{
		if (!root.TryGetProperty(name, out var value) || !value.TryGetInt64(out var value2))
		{
			return 0L;
		}
		return value2;
	}

	private void HandleClassQuizMessage(JsonElement root)
	{
		try
		{
			JsonElement value;
			string text = (root.TryGetProperty("action", out value) ? value.GetString() : null);
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			MainViewModel instance = MainViewModel.Instance;
			if (instance == null)
			{
				return;
			}
			int total = Math.Clamp(GetInt(root, "total"), 0, 1000);
			int correctCount = Math.Clamp(GetInt(root, "correct"), 0, 1000);
			int num = Math.Clamp(GetInt(root, "score"), 0, 100000);
			long elapsedMs = Math.Clamp(GetLong(root, "elapsed"), 0L, 86400000L);
			List<QuizQuestionRecord> list = ParseQuizRecords(root);
			if (text == "progress")
			{
				int num2 = Math.Clamp(GetInt(root, "current"), 0, 1000);
				if (num2 <= 1)
				{
					_quizFinishSent = false;
				}
				if (num2 > 0)
				{
					ResumeCurrent = num2;
				}
				ResumeScore = num;
				_hasReportedScore = true;
				if (list.Count != 0 || !((DateTime.Now - _lastQuizProgressSent).TotalMilliseconds < 1000.0))
				{
					_lastQuizProgressSent = DateTime.Now;
					instance.SendQuizProgressReportAsync(new QuizProgressReportMessage
					{
						QuizId = QuizId,
						StudentId = _quizStudentId,
						StudentName = _quizStudentName,
						MachineName = Environment.MachineName,
						Current = num2,
						Total = total,
						CorrectCount = correctCount,
						Score = num,
						ElapsedMs = elapsedMs,
						Records = list
					});
				}
			}
			else if (text == "finish" && !_quizFinishSent)
			{
				_quizFinishSent = true;
				ResumeScore = num;
				_hasReportedScore = true;
				JsonElement value2;
				string text2 = (root.TryGetProperty("grade", out value2) ? (value2.GetString() ?? string.Empty) : string.Empty);
				if (text2.Length > 2)
				{
					text2 = text2.Substring(0, 2);
				}
				instance.SendQuizFinalResultAsync(new QuizFinalResultMessage
				{
					QuizId = QuizId,
					StudentId = _quizStudentId,
					StudentName = _quizStudentName,
					MachineName = Environment.MachineName,
					Total = total,
					CorrectCount = correctCount,
					Score = num,
					Grade = text2,
					ElapsedMs = elapsedMs,
					Records = list
				});
				SimpleLogger.Info($"[练习看板] 学生已完成练习并上报成绩 [{QuizId}] 得分={num}");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[练习看板] 处理页面上报失败: " + ex.Message);
		}
	}

	public static void HandleLeaderboardSync(QuizLeaderboardSyncMessage syncMsg)
	{
		if (syncMsg == null || string.IsNullOrEmpty(syncMsg.QuizId))
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			if (_activeQuizWindows.TryGetValue(syncMsg.QuizId, out HtmlQuizWindow value) && value.IsLoaded)
			{
				value.UpdateLeaderboardData(syncMsg);
			}
		});
	}

	private void UpdateLeaderboardData(QuizLeaderboardSyncMessage syncMsg)
	{
		_lastLeaderboardSync = syncMsg;
		if (syncMsg.FinishedCount > 0)
		{
			LeaderboardBadge.Visibility = Visibility.Visible;
			TxtLeaderboardCount.Text = syncMsg.FinishedCount.ToString();
		}
		StudentLeaderboardWindow.SyncIfOpen(syncMsg);
		try
		{
			int myRank = 0;
			int myScore = 0;
			QuizLeaderboardEntryDto quizLeaderboardEntryDto = syncMsg.TopEntries?.FirstOrDefault((QuizLeaderboardEntryDto x) => (!string.IsNullOrEmpty(_quizStudentId) && x.StudentId == _quizStudentId) || (!string.IsNullOrEmpty(_quizStudentName) && x.StudentName == _quizStudentName));
			if (quizLeaderboardEntryDto != null)
			{
				myRank = quizLeaderboardEntryDto.Rank;
				myScore = quizLeaderboardEntryDto.Score;
			}
			string text = JsonSerializer.Serialize(new
			{
				top = syncMsg.TopEntries,
				total = syncMsg.TotalStudents,
				finished = syncMsg.FinishedCount,
				myRank = myRank,
				myScore = myScore
			});
			WebView.CoreWebView2?.ExecuteScriptAsync("window.__classQuizLeaderboard = " + text + ";");
		}
		catch
		{
		}
	}

	private void ToggleLeaderboard_Click(object sender, RoutedEventArgs e)
	{
		StudentLeaderboardWindow studentLeaderboardWindow = StudentLeaderboardWindow.OpenOrActivate(QuizId, _quizStudentId, _quizStudentName, this);
		if (_lastLeaderboardSync != null)
		{
			studentLeaderboardWindow.UpdateData(_lastLeaderboardSync);
		}
	}

	private async Task InitializeWebViewAsync()
	{
		_ = 6;
		try
		{
			LoadingOverlay.Visibility = Visibility.Visible;
			string text = Path.Combine(Path.GetTempPath(), "ScreenControl_WebView2_UserData");
			if (!Directory.Exists(text))
			{
				Directory.CreateDirectory(text);
			}
			CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, text);
			await WebView.EnsureCoreWebView2Async(environment);
			if (WebView.CoreWebView2 != null)
			{
				WebView.CoreWebView2.NewWindowRequested += delegate(object? s, CoreWebView2NewWindowRequestedEventArgs args)
				{
					args.Handled = true;
					if (!string.IsNullOrWhiteSpace(args.Uri))
					{
						WebView.CoreWebView2.Navigate(args.Uri);
					}
				};
				if (_antiCheat)
				{
					WebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
					WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
					WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
					WebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
					WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
				}
				await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("\n(function() {\n    if (window.ClassQuiz) return;\n    var t0 = 0, correct = 0, total = 0, cur = 0, score = 0, pending = [], timer = null, finished = false;\n    function post(o) {\n        try { if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(JSON.stringify(o)); } catch (e) {}\n    }\n    function elapsed() { return t0 ? Date.now() - t0 : 0; }\n    function flush(force) {\n        if (timer) { clearTimeout(timer); timer = null; }\n        post({ type: 'class_quiz', action: 'progress', current: cur, total: total, correct: correct, score: score,\n               elapsed: elapsed(), records: pending.splice(0, pending.length) });\n    }\n    function schedule() { if (!timer) timer = setTimeout(function () { timer = null; flush(); }, 1500); }\n    window.ClassQuiz = {\n        isHost: true,\n        version: 1,\n        start: function () { if (!t0) t0 = Date.now(); flush(); },\n        progress: function (c, n, s) {\n            cur = c | 0; total = n | 0;\n            if (typeof s === 'number') score = s | 0;\n            else if (total > 0 && correct > 0 && !score) score = Math.round((correct / total) * 100);\n            if (!t0) t0 = Date.now(); schedule();\n        },\n        report: function (r) {\n            r = r || {};\n            if (!t0) t0 = Date.now();\n            if (r.correct === true) correct++;\n            pending.push({ q: r.q | 0, type: String(r.type || ''), correct: r.correct === true, attempts: r.attempts | 0 || 1, ms: r.ms | 0 });\n            if (typeof r.score === 'number') {\n                score = r.score | 0;\n            } else if (total > 0 && correct > 0) {\n                // 若页面未显式传 score，按已答对题数/总题数自动换算实时得分 (满分 100)\n                score = Math.round((correct / total) * 100);\n            }\n            schedule();\n        },\n        finish: function (r) {\n            if (finished) return {};\n            finished = true;\n            r = r || {};\n            if (typeof r.score === 'number') score = r.score | 0;\n            if (typeof r.total === 'number') total = r.total | 0;\n            if (typeof r.correct === 'number') correct = r.correct | 0;\n            if (timer) { clearTimeout(timer); timer = null; }\n            post({ type: 'class_quiz', action: 'finish', current: cur, total: total, correct: correct, score: score,\n                   grade: String(r.grade || ''), elapsed: elapsed(), records: pending.splice(0, pending.length) });\n            return {};\n        },\n        getStudent: function () { return window.__classQuizStudent || { id: '', name: '' }; },\n        getLastProgress: function () { return window.__classQuizResume || { current: 1, score: 0 }; },\n        getLeaderboard: function () { return window.__classQuizLeaderboard || { top: [], total: 0, finished: 0 }; }\n    };\n})();\n");
				try
				{
					StudentConfig studentConfig = StudentConfig.Load();
					_quizStudentId = studentConfig.StudentId ?? string.Empty;
					_quizStudentName = studentConfig.StudentName ?? string.Empty;
					string text2 = JsonSerializer.Serialize(new
					{
						id = _quizStudentId,
						name = _quizStudentName,
						quizId = QuizId
					});
					await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("window.__classQuizStudent = " + text2 + ";");
					string text3 = JsonSerializer.Serialize(new
					{
						current = Math.Max(1, ResumeCurrent),
						score = ResumeScore
					});
					await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("window.__classQuizResume = " + text3 + ";");
					await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("window.__classQuizLeaderboard = { top: [], total: 0, finished: 0 };");
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[练习看板] 注入学生身份或恢复进度失败: " + ex.Message);
				}
				await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("\n(function() {\n    let lastScroll = 0;\n    let lastClick = 0;\n    let lastInput = 0;\n    function postActivity(action) {\n        try {\n            if (window.chrome && window.chrome.webview) {\n                window.chrome.webview.postMessage(JSON.stringify({ type: 'exam_activity', action: action, timestamp: Date.now() }));\n            }\n        } catch(e) {}\n    }\n    window.addEventListener('scroll', function() {\n        const now = Date.now();\n        if (now - lastScroll > 1200) {\n            lastScroll = now;\n            postActivity('scroll');\n        }\n    }, { passive: true, capture: true });\n    window.addEventListener('click', function(e) {\n        const now = Date.now();\n        if (now - lastClick > 600) {\n            lastClick = now;\n            postActivity('click');\n        }\n    }, { capture: true });\n    window.addEventListener('input', function(e) {\n        const now = Date.now();\n        if (now - lastInput > 800) {\n            lastInput = now;\n            postActivity('input');\n        }\n    }, { capture: true });\n})();\n");
				WebView.CoreWebView2.WebMessageReceived += delegate(object? s, CoreWebView2WebMessageReceivedEventArgs args)
				{
					try
					{
						string text4 = args.TryGetWebMessageAsString();
						if (!string.IsNullOrEmpty(text4))
						{
							using (JsonDocument jsonDocument = JsonDocument.Parse(text4))
							{
								JsonElement rootElement = jsonDocument.RootElement;
								JsonElement value2;
								JsonElement value3;
								if (rootElement.TryGetProperty("type", out var value) && value.GetString() == "class_quiz")
								{
									HandleClassQuizMessage(rootElement);
								}
								else if (rootElement.TryGetProperty("type", out value2) && value2.GetString() == "exam_activity" && rootElement.TryGetProperty("action", out value3))
								{
									string action = value3.GetString();
									if (!string.IsNullOrEmpty(action))
									{
										base.Dispatcher.Invoke(delegate
										{
											RecordActivity(action);
										});
									}
								}
								return;
							}
						}
					}
					catch
					{
					}
				};
			}
			WebView.NavigationCompleted += delegate
			{
				LoadingOverlay.Visibility = Visibility.Collapsed;
			};
			_isInitialized = true;
			if (!string.IsNullOrWhiteSpace(_rawHtml))
			{
				WebView.NavigateToString(_rawHtml);
			}
			else if (!string.IsNullOrWhiteSpace(_targetUrl))
			{
				WebView.CoreWebView2?.Navigate(_targetUrl);
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("WebView2 初始化或加载失败", ex2);
			LoadingOverlay.Visibility = Visibility.Collapsed;
			ShowExamSafeMessageBox("初始化现代浏览器引擎异常: " + ex2.Message + "\n请确保系统已安装 Microsoft Edge WebView2 Runtime。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if ((e.Key == Key.System && e.SystemKey == Key.F4) || (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && (e.Key == Key.F4 || e.SystemKey == Key.F4)))
		{
			e.Handled = true;
		}
		else
		{
			if (!_antiCheat)
			{
				return;
			}
			if (e.Key >= Key.F1 && e.Key <= Key.F12)
			{
				e.Handled = true;
				return;
			}
			if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
			{
				if ((GetAsyncKeyState(17) & 0x8000) == 0)
				{
					ReleaseStuckModifierKeys();
				}
				else
				{
					if (e.Key != Key.C && e.Key != Key.V && e.Key != Key.X && e.Key != Key.A && e.Key != Key.Z && e.Key != Key.Y)
					{
						e.Handled = true;
						return;
					}
					if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
					{
						e.Handled = true;
						return;
					}
				}
			}
			if (e.Key != Key.LeftCtrl && e.Key != Key.RightCtrl && e.Key != Key.LeftShift && e.Key != Key.RightShift && e.Key != Key.LeftAlt && e.Key != Key.RightAlt && e.Key != Key.LWin && e.Key != Key.RWin)
			{
				RecordActivity("input");
			}
		}
	}

	private void Home_Click(object sender, RoutedEventArgs e)
	{
		if (!_isInitialized || WebView.CoreWebView2 == null)
		{
			return;
		}
		string text = ((!string.IsNullOrWhiteSpace(_targetUrl)) ? "最初的考试网页" : "最初的练习试卷");
		if (ShowExamSafeMessageBox("确定要回到" + text + "吗？\n\n注意：如果您跳转到了其他链接页面，回到初始页面可能会丢失当前未提交或未保存的内容。", "回到初始页面确认", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
		{
			LoadingOverlay.Visibility = Visibility.Visible;
			if (!string.IsNullOrWhiteSpace(_rawHtml))
			{
				WebView.NavigateToString(_rawHtml);
			}
			else if (!string.IsNullOrWhiteSpace(_targetUrl))
			{
				WebView.CoreWebView2.Navigate(_targetUrl);
			}
		}
	}

	private void Reload_Click(object sender, RoutedEventArgs e)
	{
		if (_isInitialized && WebView.CoreWebView2 != null)
		{
			LoadingOverlay.Visibility = Visibility.Visible;
			if (!string.IsNullOrWhiteSpace(_rawHtml))
			{
				WebView.NavigateToString(_rawHtml);
			}
			else if (!string.IsNullOrWhiteSpace(_targetUrl))
			{
				WebView.CoreWebView2.Navigate(_targetUrl);
			}
		}
	}

	private void ZoomIn_Click(object sender, RoutedEventArgs e)
	{
		if (_isInitialized && WebView.CoreWebView2 != null && WebView.ZoomFactor < 2.5)
		{
			WebView.ZoomFactor += 0.15;
		}
	}

	private void ZoomOut_Click(object sender, RoutedEventArgs e)
	{
		if (_isInitialized && WebView.CoreWebView2 != null && WebView.ZoomFactor > 0.6)
		{
			WebView.ZoomFactor -= 0.15;
		}
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("kernel32.dll")]
	private static extern nint GetModuleHandle(string? lpModuleName);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

	public static void ReleaseStuckModifierKeys()
	{
		try
		{
			keybd_event(17, 0, 2u, UIntPtr.Zero);
			keybd_event(162, 0, 2u, UIntPtr.Zero);
			keybd_event(163, 0, 2u, UIntPtr.Zero);
			keybd_event(18, 0, 2u, UIntPtr.Zero);
			keybd_event(164, 0, 2u, UIntPtr.Zero);
			keybd_event(165, 0, 2u, UIntPtr.Zero);
			keybd_event(16, 0, 2u, UIntPtr.Zero);
			keybd_event(160, 0, 2u, UIntPtr.Zero);
			keybd_event(161, 0, 2u, UIntPtr.Zero);
			keybd_event(91, 0, 2u, UIntPtr.Zero);
			keybd_event(92, 0, 2u, UIntPtr.Zero);
		}
		catch
		{
		}
	}

	private void InstallExamKeyboardHook()
	{
		if (_examHookHandle != IntPtr.Zero)
		{
			return;
		}
		try
		{
			using Process process = Process.GetCurrentProcess();
			using ProcessModule processModule = process.MainModule;
			_examHookProc = ExamHookCallback;
			_examHookHandle = SetWindowsHookEx(13, _examHookProc, GetModuleHandle(processModule.ModuleName), 0u);
			if (_examHookHandle != IntPtr.Zero)
			{
				SimpleLogger.Info("[考试模式] 全局底层防切屏键盘钩子已安装");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[考试模式] 安装键盘钩子失败", ex);
		}
	}

	private void UninstallExamKeyboardHook()
	{
		if (_examHookHandle != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_examHookHandle);
			_examHookHandle = IntPtr.Zero;
			_examHookProc = null;
			SimpleLogger.Info("[考试模式] 全局底层键盘钩子已卸载");
		}
	}

	private nint ExamHookCallback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && _isExamMode && !_allowClose)
		{
			int num = ((IntPtr)wParam).ToInt32();
			if (num == 257 || num == 261)
			{
				return CallNextHookEx(_examHookHandle, nCode, wParam, lParam);
			}
			int vkCode = (int)Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam).vkCode;
			bool flag = (GetAsyncKeyState(91) & 0x8000) != 0 || (GetAsyncKeyState(92) & 0x8000) != 0;
			if (vkCode == 91 || vkCode == 92 || flag)
			{
				return 1;
			}
			if ((GetAsyncKeyState(18) & 0x8000) != 0 || vkCode == 18 || vkCode == 164 || vkCode == 165)
			{
				return 1;
			}
			bool flag2 = (GetAsyncKeyState(17) & 0x8000) != 0;
			bool flag3 = (GetAsyncKeyState(16) & 0x8000) != 0;
			if (flag2 && (vkCode == 27 || (flag3 && vkCode == 27)))
			{
				return 1;
			}
			if (vkCode >= 112 && vkCode <= 123)
			{
				return 1;
			}
			switch (vkCode)
			{
			case 93:
				return 1;
			case 16:
			case 17:
			case 160:
			case 161:
			case 162:
			case 163:
				return CallNextHookEx(_examHookHandle, nCode, wParam, lParam);
			}
			if (flag2 && vkCode != 67 && vkCode != 86 && vkCode != 88 && vkCode != 65 && vkCode != 90 && vkCode != 89)
			{
				return 1;
			}
		}
		return CallNextHookEx(_examHookHandle, nCode, wParam, lParam);
	}

	private void RecordActivity(string actionType)
	{
		DateTime now = DateTime.Now;
		bool flag = false;
		switch (actionType)
		{
		case "scroll":
			_lastScrollTime = now;
			if ((now - _lastClickTime).TotalSeconds < 120.0 || (now - _lastTextInputTime).TotalSeconds < 120.0)
			{
				flag = true;
			}
			break;
		case "click":
			_lastClickTime = now;
			if ((now - _lastScrollTime).TotalSeconds < 120.0 || (now - _lastTextInputTime).TotalSeconds < 120.0)
			{
				flag = true;
			}
			break;
		case "input":
			_lastTextInputTime = now;
			_consecutiveKeyStrokes++;
			if (_consecutiveKeyStrokes >= 3 || (now - _lastClickTime).TotalSeconds < 120.0 || (now - _lastScrollTime).TotalSeconds < 120.0)
			{
				flag = true;
			}
			break;
		}
		if (flag)
		{
			_lastCompositeActivityTime = now;
		}
	}

	private void StartExamIdleMonitoring()
	{
		if (_examIdleWatchTimer == null)
		{
			_examIdleWatchTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(10.0)
			};
			_examIdleWatchTimer.Tick += ExamIdleWatchTimer_Tick;
		}
		_examIdleWatchTimer.Start();
		_lastCompositeActivityTime = DateTime.Now;
	}

	private void StopExamIdleMonitoring()
	{
		_examIdleWatchTimer?.Stop();
		_examIdleWatchTimer = null;
		DismissAttentionCheck();
	}

	private void ExamIdleWatchTimer_Tick(object? sender, EventArgs e)
	{
		if (!_isExamMode || !EnableExamAttentionCheck || _isAttentionChecking || _allowClose || _isShowingDialog)
		{
			return;
		}
		DateTime now = DateTime.Now;
		double totalSeconds = (now - _lastCompositeActivityTime).TotalSeconds;
		int num = Math.Max(2, ExamIdleMinutes) * 60;
		int num2 = Math.Max(5, ExamHighTrustMinutes) * 60;
		if (now < _highTrustUntil)
		{
			if (totalSeconds > (double)num2)
			{
				SimpleLogger.Warn($"[考场防空闲] 高信用保护期内试卷静止超 {ExamHighTrustMinutes} 分钟，触发防挂机在位核验 [{QuizId}]");
				ShowExamAttentionCheck(null, null);
			}
		}
		else if (totalSeconds >= (double)num)
		{
			SimpleLogger.Warn($"[考场防空闲] 试卷已连续 {ExamIdleMinutes} 分钟无复合答题动作，弹出考场在位确认卡片 [{QuizId}]");
			ShowExamAttentionCheck(null, null);
		}
	}

	public void ShowExamAttentionCheck(AttentionCheckMessage? remoteMsg, Action<bool, int>? onResult)
	{
		base.Dispatcher.Invoke(delegate
		{
			DismissAttentionCheck();
			_isAttentionChecking = true;
			_isAttentionCompleted = false;
			_attentionCallback = onResult;
			_attentionTotalSeconds = ((remoteMsg != null) ? Math.Max(10, remoteMsg.TimeoutSeconds) : Math.Max(10, ExamTimeoutSeconds));
			_attentionRemainingSeconds = _attentionTotalSeconds;
			_currentCheckReward = ((remoteMsg != null && remoteMsg.RewardPoints > 0) ? remoteMsg.RewardPoints : Math.Max(1, ExamRewardPoints));
			_currentCheckPenalty = ((remoteMsg != null && remoteMsg.PenaltyPoints > 0) ? remoteMsg.PenaltyPoints : Math.Max(1, ExamPenaltyPoints));
			if (remoteMsg != null)
			{
				TxtAttentionTitle.Text = (string.IsNullOrWhiteSpace(remoteMsg.Title) ? "考场专注度抽查" : remoteMsg.Title);
				TxtAttentionPrompt.Text = (string.IsNullOrWhiteSpace(remoteMsg.Prompt) ? "教师发起了考场专注度抽查，请立即点击打卡！" : remoteMsg.Prompt) + $"\n(打卡加 {_currentCheckReward} 分，超时脱岗扣 {_currentCheckPenalty} 分)";
			}
			else
			{
				TxtAttentionTitle.Text = "考场专注度打卡";
				TxtAttentionPrompt.Text = $"检测到试卷较长时间未活动，请点击下方按钮确认您正在专注答题！\n(打卡加 {_currentCheckReward} 分，超时脱岗扣 {_currentCheckPenalty} 分)";
			}
			CalculateRandomAttentionCheckOffset();
			_attentionShownTime = DateTime.Now;
			TxtAttentionBtnIcon.Text = "✨";
			TxtAttentionBtnLabel.Text = "我在认真答题";
			BtnAttentionCheckIn.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B"));
			BtnAttentionCheckIn.IsEnabled = true;
			TxtAttentionCountdown.Text = $"{_attentionRemainingSeconds} 秒";
			AttentionCheckPopup.PlacementTarget = RootGrid;
			AttentionCheckPopup.Placement = PlacementMode.Center;
			AttentionCheckPopup.IsOpen = true;
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				RepositionAttentionPopup();
				BtnAttentionCheckIn.Focus();
			}, DispatcherPriority.Input);
			_attentionCountdownTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1.0)
			};
			_attentionCountdownTimer.Tick += delegate
			{
				_attentionRemainingSeconds--;
				if (_attentionRemainingSeconds <= 0)
				{
					_attentionCountdownTimer?.Stop();
					_attentionCountdownTimer = null;
					HandleAttentionTimeout();
				}
				else
				{
					TxtAttentionCountdown.Text = $"{_attentionRemainingSeconds} 秒";
				}
			};
			_attentionCountdownTimer.Start();
		});
	}

	private void BtnAttentionCheckIn_Click(object sender, RoutedEventArgs e)
	{
		if ((DateTime.Now - _attentionShownTime).TotalMilliseconds < 400.0)
		{
			SimpleLogger.Warn($"[防作弊] 疑似按键精灵/鼠标连点器极速触发打卡 (耗时 {(DateTime.Now - _attentionShownTime).TotalMilliseconds:F0}ms)，已拦截无效点击 [{QuizId}]");
		}
		else if (!_isAttentionCompleted)
		{
			_isAttentionCompleted = true;
			_attentionCountdownTimer?.Stop();
			_attentionCountdownTimer = null;
			int num = Math.Max(1, _attentionTotalSeconds - _attentionRemainingSeconds);
			BtnAttentionCheckIn.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#10B981"));
			TxtAttentionBtnIcon.Text = "✅";
			TxtAttentionBtnLabel.Text = $"确认在位！已加 {_currentCheckReward} 分，进入保护期";
			BtnAttentionCheckIn.IsEnabled = false;
			_accumulatedRewardPoints += _currentCheckReward;
			UpdateExamScoreBadge();
			_highTrustUntil = DateTime.Now.AddMinutes(Math.Max(5, ExamHighTrustMinutes));
			_lastCompositeActivityTime = DateTime.Now;
			_consecutiveKeyStrokes = 0;
			SimpleLogger.Info($"[考场防空闲] 学生打卡确认真人在线，已获得 {ExamHighTrustMinutes} 分钟高信用专注免扰期 [{QuizId}]");
			Action<bool, int> attentionCallback = _attentionCallback;
			_attentionCallback = null;
			if (attentionCallback != null)
			{
				attentionCallback(arg1: true, num);
			}
			else
			{
				ReportLocalAttentionCheckResult(success: true, num);
			}
			DispatcherTimer hideTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(800.0)
			};
			hideTimer.Tick += delegate
			{
				hideTimer.Stop();
				DismissAttentionCheck();
			};
			hideTimer.Start();
		}
	}

	private void HandleAttentionTimeout()
	{
		if (!_isAttentionCompleted)
		{
			_isAttentionCompleted = true;
			BtnAttentionCheckIn.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
			TxtAttentionBtnIcon.Text = "❌";
			TxtAttentionBtnLabel.Text = $"确认超时 (已判定为空闲，扣 {_currentCheckPenalty} 分)";
			BtnAttentionCheckIn.IsEnabled = false;
			_accumulatedPenaltyPoints += _currentCheckPenalty;
			UpdateExamScoreBadge();
			SimpleLogger.Warn($"[考场防空闲] 学生在规定时间内未点击确认在位，判定为空闲脱岗，累计扣除 {_accumulatedPenaltyPoints} 分 [{QuizId}]");
			Action<bool, int> attentionCallback = _attentionCallback;
			_attentionCallback = null;
			if (attentionCallback != null)
			{
				attentionCallback(arg1: false, _attentionTotalSeconds);
			}
			else
			{
				ReportLocalAttentionCheckResult(success: false, _attentionTotalSeconds);
			}
			DispatcherTimer hideTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(2.0)
			};
			hideTimer.Tick += delegate
			{
				hideTimer.Stop();
				DismissAttentionCheck();
			};
			hideTimer.Start();
		}
	}

	private void ReportLocalAttentionCheckResult(bool success, int elapsed)
	{
		try
		{
			StudentConfig studentConfig = StudentConfig.Load();
			AttentionCheckResponseMessage response = new AttentionCheckResponseMessage
			{
				ClientId = studentConfig.StudentId,
				CheckId = $"exam_local_{Guid.NewGuid():N}".Substring(0, 24),
				StudentId = studentConfig.StudentId,
				StudentName = studentConfig.StudentName,
				MachineName = Environment.MachineName,
				Success = success,
				ElapsedSeconds = elapsed
			};
			MainViewModel.Instance?.SendAttentionCheckResponseAsync(response);
			SimpleLogger.Info($"[考场防挂机] 本地在位打卡结果已回传教师端积分系统: Success={success}, 耗时={elapsed}s");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[考场防挂机] 上报本地打卡结果异常", ex);
		}
	}

	private void DismissAttentionCheck()
	{
		_attentionCountdownTimer?.Stop();
		_attentionCountdownTimer = null;
		_isAttentionChecking = false;
		AttentionCheckPopup.IsOpen = false;
	}

	private void RepositionAttentionPopup()
	{
		if (AttentionCheckPopup != null && AttentionCheckPopup.IsOpen)
		{
			double currentPopupOffsetX = _currentPopupOffsetX;
			AttentionCheckPopup.HorizontalOffset = currentPopupOffsetX + 0.001;
			AttentionCheckPopup.HorizontalOffset = currentPopupOffsetX;
			AttentionCheckPopup.VerticalOffset = _currentPopupOffsetY;
		}
	}

	private void CalculateRandomAttentionCheckOffset()
	{
		double num = ((RootGrid.ActualWidth > 0.0) ? RootGrid.ActualWidth : ((base.ActualWidth > 0.0) ? base.ActualWidth : 1024.0));
		double num2 = ((RootGrid.ActualHeight > 0.0) ? RootGrid.ActualHeight : ((base.ActualHeight > 0.0) ? base.ActualHeight : 720.0));
		double num3 = Math.Max(0.0, (num - 520.0) / 2.0);
		double num4 = Math.Max(0.0, (num2 - 340.0) / 2.0);
		if (num3 > 30.0 && num4 > 30.0)
		{
			_currentPopupOffsetX = (_attentionRnd.NextDouble() * 2.0 - 1.0) * (num3 * 0.85);
			_currentPopupOffsetY = (_attentionRnd.NextDouble() * 2.0 - 1.0) * (num4 * 0.85);
		}
		else
		{
			_currentPopupOffsetX = 0.0;
			_currentPopupOffsetY = 0.0;
		}
	}

	private void UpdateExamScoreBadge()
	{
		base.Dispatcher.Invoke(delegate
		{
			if (TxtExamRewardTotal != null)
			{
				TxtExamRewardTotal.Text = $"+{_accumulatedRewardPoints}分";
			}
			if (TxtExamPenaltyTotal != null)
			{
				TxtExamPenaltyTotal.Text = $"-{_accumulatedPenaltyPoints}分";
			}
			if (ExamScoreBadge != null)
			{
				if (_accumulatedPenaltyPoints > 0)
				{
					ExamScoreBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FEF2F2"));
					ExamScoreBadge.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FECACA"));
				}
				else if (_accumulatedRewardPoints > 0)
				{
					ExamScoreBadge.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F0FDF4"));
					ExamScoreBadge.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#BBF7D0"));
				}
			}
		});
	}

	private void UpdateSubmitCheckButtonVisual(bool isEnabled, string bgHex, string borderHex, string icon, string label)
	{
		if (BtnSubmitCheck != null && TxtSubmitCheckIcon != null && TxtSubmitCheckLabel != null)
		{
			BtnSubmitCheck.IsEnabled = isEnabled;
			BtnSubmitCheck.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex));
			BtnSubmitCheck.BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(borderHex));
			TxtSubmitCheckIcon.Text = icon;
			TxtSubmitCheckIcon.Foreground = System.Windows.Media.Brushes.White;
			TxtSubmitCheckLabel.Text = label;
			TxtSubmitCheckLabel.Foreground = System.Windows.Media.Brushes.White;
		}
	}

	private void BtnSubmitCheck_Click(object sender, RoutedEventArgs e)
	{
		if (_isShowingDialog)
		{
			return;
		}
		if (!_isExamMode)
		{
			ShowExamSafeMessageBox("当前试卷已处于自由模式。答题完成后请直接在网页中提交答卷即可。", "提示", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		string messageBoxText = "您确定已经完成全部答题并提交试卷了吗？\n\n点击【确定】后将向教师端发送交卷检查申请，教师核验屏幕确认后将为您解除全屏限制。";
		if (ShowExamSafeMessageBox(messageBoxText, "申请交卷检查", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
		{
			return;
		}
		try
		{
			_isCheckSubmitted = true;
			UpdateSubmitCheckButtonVisual(isEnabled: false, "#D97706", "#B45309", "⏳", "已申请，等待教师核验...");
			BottomTipText.Text = "⏳ 已向教师端发送交卷检查申请，请保持桌面静止，等待教师核验屏幕放行...";
			byte[] array = CaptureExamSnapshot();
			int num = ((_hasReportedScore || ResumeScore > 0) ? ResumeScore : (-1));
			StudentConfig studentConfig = StudentConfig.Load();
			QuizSubmissionCheckMessage msg = new QuizSubmissionCheckMessage
			{
				QuizId = QuizId,
				WindowTitle = ((!string.IsNullOrWhiteSpace(WindowTitleText.Text)) ? WindowTitleText.Text : base.Title),
				StudentId = studentConfig.StudentId,
				StudentName = studentConfig.StudentName,
				MachineName = Environment.MachineName,
				SubmitTime = DateTime.Now,
				SnapshotJpeg = array,
				Score = num
			};
			MainViewModel.Instance?.SendQuizSubmissionCheckAsync(msg);
			SimpleLogger.Info($"[交卷检查] 学生已提交交卷申请，得分={num}，快照大小={((array != null) ? array.Length : 0)}字节 [{QuizId}]");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[交卷检查] 提交申请异常", ex);
		}
	}

	private static byte[]? CaptureExamSnapshot(int targetWidth = 960)
	{
		try
		{
			Rectangle rectangle = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
			int num = ((rectangle.Width > 0) ? rectangle.Width : 1920);
			int num2 = ((rectangle.Height > 0) ? rectangle.Height : 1080);
			int num3 = Math.Min(targetWidth, num);
			int num4 = (int)((double)num3 * (double)num2 / (double)num);
			if (num4 <= 0)
			{
				num4 = 540;
			}
			using Bitmap image = new Bitmap(num, num2, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
			using (Graphics graphics = Graphics.FromImage(image))
			{
				graphics.CopyFromScreen(rectangle.Left, rectangle.Top, 0, 0, new System.Drawing.Size(num, num2), CopyPixelOperation.SourceCopy);
			}
			using Bitmap bitmap = new Bitmap(num3, num4);
			using (Graphics graphics2 = Graphics.FromImage(bitmap))
			{
				graphics2.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics2.DrawImage(image, 0, 0, num3, num4);
			}
			using MemoryStream memoryStream = new MemoryStream();
			ImageCodecInfo imageCodecInfo = ImageCodecInfo.GetImageEncoders().FirstOrDefault((ImageCodecInfo c) => c.FormatID == ImageFormat.Jpeg.Guid);
			if (imageCodecInfo != null)
			{
				EncoderParameters encoderParameters = new EncoderParameters(1);
				encoderParameters.Param[0] = new EncoderParameter(Encoder.Quality, 75L);
				bitmap.Save(memoryStream, imageCodecInfo, encoderParameters);
			}
			else
			{
				bitmap.Save(memoryStream, ImageFormat.Jpeg);
			}
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[交卷快照] 捕获屏幕快照失败: " + ex.Message);
			return null;
		}
	}

	public static void HandleCheckControl(QuizCheckControlMessage msg)
	{
		if (msg == null)
		{
			return;
		}
		System.Windows.Application.Current?.Dispatcher.Invoke(delegate
		{
			HtmlQuizWindow htmlQuizWindow = null;
			htmlQuizWindow = ((string.IsNullOrEmpty(msg.QuizId) || !_activeQuizWindows.TryGetValue(msg.QuizId, out HtmlQuizWindow value)) ? (_currentActiveExamWindow ?? _activeQuizWindows.Values.LastOrDefault((HtmlQuizWindow w) => w.IsLoaded)) : value);
			if (htmlQuizWindow != null && htmlQuizWindow.IsLoaded)
			{
				switch (msg.Action?.ToLowerInvariant())
				{
				case "approve_normal":
					htmlQuizWindow._isCheckSubmitted = false;
					htmlQuizWindow.UpdateExamMode(isExamMode: false);
					htmlQuizWindow.BtnSubmitCheck.Visibility = Visibility.Visible;
					htmlQuizWindow.UpdateSubmitCheckButtonVisual(isEnabled: false, "#059669", "#047857", "✔", "教师已核验放行(自由模式)");
					htmlQuizWindow.BottomTipText.Text = "\ud83c\udf89 教师已核验通过并为您解除全屏限制，您现在可以自由调整窗口大小或使用电脑。";
					htmlQuizWindow.ShowExamSafeMessageBox("\ud83c\udf89 教师已核验通过，已为您解除强制全屏锁定！\n您现在可以自由使用电脑或完成其他学习任务。", "交卷核验通过", MessageBoxButton.OK, MessageBoxImage.Asterisk);
					SimpleLogger.Info("[交卷核验] 教师同意交卷放行，已降级为普通自由窗口 [" + htmlQuizWindow.QuizId + "]");
					break;
				case "approve_close":
					htmlQuizWindow._isCheckSubmitted = false;
					SimpleLogger.Info("[交卷核验] 教师同意交卷并直接收回试卷 [" + htmlQuizWindow.QuizId + "]");
					htmlQuizWindow.ForceClose();
					break;
				case "relock_exam":
					htmlQuizWindow._isCheckSubmitted = false;
					htmlQuizWindow.UpdateExamMode(isExamMode: true);
					htmlQuizWindow.UpdateSubmitCheckButtonVisual(isEnabled: true, "#2563EB", "#1D4ED8", "✉", "申请交卷检查");
					htmlQuizWindow.BottomTipText.Text = "⚠\ufe0f 强制考试中：全屏锁定，切屏及快捷键已被屏蔽，请直接在页面中答题并提交。";
					htmlQuizWindow.ShowExamSafeMessageBox("⚠\ufe0f 教师已重新锁定强制全屏考试模式，请继续保持考试状态答题！", "重新锁定考试", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					SimpleLogger.Warn("[交卷核验] 教师撤回放行，已重新进入强制全屏考试沙盒 [" + htmlQuizWindow.QuizId + "]");
					break;
				case "reject":
				{
					htmlQuizWindow._isCheckSubmitted = false;
					htmlQuizWindow.UpdateSubmitCheckButtonVisual(isEnabled: true, "#2563EB", "#1D4ED8", "✉", "重新申请交卷");
					string text = (string.IsNullOrWhiteSpace(msg.RejectReason) ? "试卷尚未完整作答，请仔细检查后再申请交卷。" : msg.RejectReason);
					htmlQuizWindow.BottomTipText.Text = "❌ 教师驳回交卷申请：" + text;
					htmlQuizWindow.ShowExamSafeMessageBox("教师驳回了交卷申请：\n\n" + text + "\n\n请认真检查试卷作答，完成后可再次点击右上角申请交卷。", "交卷申请未通过", MessageBoxButton.OK, MessageBoxImage.Exclamation);
					SimpleLogger.Warn("[交卷核验] 教师驳回了交卷申请 [" + htmlQuizWindow.QuizId + "]: " + text);
					break;
				}
				}
			}
		});
	}

}
