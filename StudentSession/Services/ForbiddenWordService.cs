using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Views;

namespace StudentAgent.Services;

public class ForbiddenWordService : IDisposable
{
	private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private const uint SWP_NOZORDER = 4u;

	private const uint SWP_NOACTIVATE = 16u;

	private const int DWMWA_CLOAKED = 14;

	private const int SW_RESTORE = 9;

	private const int GWL_STYLE = -16;

	private const int WS_MAXIMIZE = 16777216;

	private List<string> _forbiddenWords = new List<string>();

	private List<string> _forceTerminateWords = new List<string>();

	private bool _lenientMode = true;

	private System.Threading.Timer? _checkTimer;

	private bool _isRunning;

	public string StudentName { get; set; } = string.Empty;

	public string ClientId { get; set; } = string.Empty;

	public event Action<ForbiddenWordViolationMessage>? OnViolation;

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll")]
	private static extern bool MoveWindow(nint hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int nCmdShow);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, int hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

	public void UpdateConfig(List<string> words, bool lenientMode, List<string>? forceTerminateWords = null)
	{
		_forbiddenWords = (from w in words
			select w.Trim().ToLowerInvariant() into w
			where !string.IsNullOrEmpty(w)
			select w).ToList();
		_forceTerminateWords = (from w in forceTerminateWords ?? new List<string>()
			select w.Trim().ToLowerInvariant() into w
			where !string.IsNullOrEmpty(w)
			select w).ToList();
		_lenientMode = lenientMode;
		bool flag = _forbiddenWords.Count > 0 || _forceTerminateWords.Count > 0;
		if (flag && !_isRunning)
		{
			Start();
		}
		else if (!flag && _isRunning)
		{
			Stop();
		}
		SimpleLogger.Info($"违禁词配置更新: {_forbiddenWords.Count}个词, 终止词={_forceTerminateWords.Count}个, 宽松模式={_lenientMode}");
	}

	public void Start()
	{
		if (!_isRunning)
		{
			_isRunning = true;
			_checkTimer = new System.Threading.Timer(CheckForegroundWindow, null, 1000, 2000);
			SimpleLogger.Info("违禁词检测服务已启动");
		}
	}

	public void Stop()
	{
		_isRunning = false;
		_checkTimer?.Dispose();
		_checkTimer = null;
		SimpleLogger.Info("违禁词检测服务已停止");
	}

	private void CheckForegroundWindow(object? state)
	{
		if (_forbiddenWords.Count == 0 && _forceTerminateWords.Count == 0)
		{
			return;
		}
		try
		{
			uint processId = (uint)Environment.ProcessId;
			foreach (string word in _forceTerminateWords)
			{
				if (!word.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(word);
				if (string.IsNullOrWhiteSpace(fileNameWithoutExtension))
				{
					continue;
				}
				Process[] processesByName;
				try
				{
					processesByName = Process.GetProcessesByName(fileNameWithoutExtension);
				}
				catch
				{
					continue;
				}
				Process[] array = processesByName;
				foreach (Process process in array)
				{
					if (process.Id == processId)
					{
						continue;
					}
					try
					{
						string text = string.Empty;
						try
						{
							text = process.MainWindowTitle;
						}
						catch
						{
						}
						if (string.IsNullOrWhiteSpace(text))
						{
							text = word;
						}
						process.Kill(entireProcessTree: true);
						SimpleLogger.Warn($"[终止违禁词] 命中进程名 '{word}' (PID {process.Id})，已强制终止进程树");
						this.OnViolation?.Invoke(new ForbiddenWordViolationMessage
						{
							StudentName = StudentName,
							ClientId = ClientId,
							ViolatingWindowTitle = text,
							MatchedWord = word,
							ActionTaken = "force_killed"
						});
						System.Windows.Application.Current?.Dispatcher.Invoke(delegate
						{
							new ToastNotificationWindow("违规关闭提示", "检测到运行违规程序「" + word + "」，已被强制终止！", "\ud83d\udeab", isTopRight: true, 0, 10).ShowManaged();
						});
					}
					catch (Exception ex)
					{
						SimpleLogger.Error("[终止违禁词] 终止进程 " + fileNameWithoutExtension + " 失败: " + ex.Message);
					}
					finally
					{
						process.Dispose();
					}
				}
			}
			List<(nint hwnd, string title)> windowsToCheck = new List<(nint, string)>();
			EnumWindows(delegate(nint hwnd, nint _)
			{
				if (!IsWindowVisible(hwnd))
				{
					return true;
				}
				DwmGetWindowAttribute(hwnd, 14, out var pvAttribute, 4);
				if (pvAttribute != 0)
				{
					return true;
				}
				StringBuilder stringBuilder = new StringBuilder(256);
				GetWindowText(hwnd, stringBuilder, 256);
				string text5 = stringBuilder.ToString();
				if (!string.IsNullOrEmpty(text5))
				{
					windowsToCheck.Add((hwnd, text5));
				}
				return true;
			}, IntPtr.Zero);
			foreach (var (num, text2) in windowsToCheck)
			{
				GetWindowThreadProcessId(num, out var lpdwProcessId);
				if (lpdwProcessId == processId || lpdwProcessId == 0)
				{
					continue;
				}
				string text3 = string.Empty;
				try
				{
					using Process process2 = Process.GetProcessById((int)lpdwProcessId);
					text3 = process2.ProcessName;
				}
				catch
				{
				}
				string text4 = text2.ToLowerInvariant();
				bool flag = false;
				foreach (string forceTerminateWord in _forceTerminateWords)
				{
					bool flag2 = false;
					if (forceTerminateWord.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
					{
						string fileNameWithoutExtension2 = Path.GetFileNameWithoutExtension(forceTerminateWord);
						flag2 = (!string.IsNullOrEmpty(text3) && text3.Equals(fileNameWithoutExtension2, StringComparison.OrdinalIgnoreCase)) || text4.Contains(forceTerminateWord);
					}
					else
					{
						flag2 = text4.Contains(forceTerminateWord);
					}
					if (flag2)
					{
						KillWindowProcess(num, text2, forceTerminateWord);
						this.OnViolation?.Invoke(new ForbiddenWordViolationMessage
						{
							StudentName = StudentName,
							ClientId = ClientId,
							ViolatingWindowTitle = text2,
							MatchedWord = forceTerminateWord,
							ActionTaken = "force_killed"
						});
						flag = true;
						break;
					}
				}
				if (flag)
				{
					continue;
				}
				foreach (string forbiddenWord in _forbiddenWords)
				{
					bool flag3 = false;
					if (forbiddenWord.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
					{
						string fileNameWithoutExtension3 = Path.GetFileNameWithoutExtension(forbiddenWord);
						flag3 = (!string.IsNullOrEmpty(text3) && text3.Equals(fileNameWithoutExtension3, StringComparison.OrdinalIgnoreCase)) || text4.Contains(forbiddenWord);
					}
					else
					{
						flag3 = text4.Contains(forbiddenWord);
					}
					if (flag3)
					{
						string actionTaken = HandleViolation(num, text2, forbiddenWord);
						this.OnViolation?.Invoke(new ForbiddenWordViolationMessage
						{
							StudentName = StudentName,
							ClientId = ClientId,
							ViolatingWindowTitle = text2,
							MatchedWord = forbiddenWord,
							ActionTaken = actionTaken
						});
						break;
					}
				}
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("违禁词检测异常", ex2);
		}
	}

	public static bool TryTerminateForegroundWindow(out string reason)
	{
		reason = string.Empty;
		nint foregroundWindow = GetForegroundWindow();
		if (foregroundWindow == IntPtr.Zero || !IsWindowVisible(foregroundWindow))
		{
			reason = "未找到可见的最顶层窗口";
			return false;
		}
		StringBuilder stringBuilder = new StringBuilder(256);
		GetWindowText(foregroundWindow, stringBuilder, stringBuilder.Capacity);
		string text = stringBuilder.ToString().Trim();
		if (string.IsNullOrEmpty(text))
		{
			reason = "最顶层窗口没有标题，不是可操作的界面窗口";
			return false;
		}
		GetWindowThreadProcessId(foregroundWindow, out var lpdwProcessId);
		if (lpdwProcessId == 0 || lpdwProcessId == Environment.ProcessId)
		{
			reason = "最顶层窗口属于学生端自身，未执行终止";
			return false;
		}
		try
		{
			using Process process = Process.GetProcessById((int)lpdwProcessId);
			string processName = process.ProcessName;
			process.Kill(entireProcessTree: true);
			process.WaitForExit(2000);
			SimpleLogger.Warn($"教师命令：已终止最顶层窗口 '{text}' 所属进程 {processName} (PID {lpdwProcessId})");
			reason = "已终止窗口“" + text + "”所属程序 " + processName;
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("教师命令：终止最顶层窗口失败", ex);
			reason = "终止失败：" + ex.Message;
			return false;
		}
	}

	private string HandleViolation(nint hwnd, string title, string word)
	{
		if (_lenientMode)
		{
			int num = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
			int num2 = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
			int num3 = Math.Max(480, (int)((double)num * 0.3));
			int num4 = Math.Max(320, (int)((double)num2 * 0.35));
			int num5 = Math.Max(num3 + 80, (int)((double)num * 0.35));
			int num6 = Math.Max(num4 + 60, (int)((double)num2 * 0.4));
			bool flag = (GetWindowLong(hwnd, -16) & 0x1000000) != 0;
			GetWindowRect(hwnd, out var lpRect);
			int num7 = lpRect.Right - lpRect.Left;
			int num8 = lpRect.Bottom - lpRect.Top;
			bool flag2 = lpRect.Left <= 0 && lpRect.Top <= 0 && lpRect.Right >= num && lpRect.Bottom >= num2;
			if (!flag && !flag2 && num7 <= num5 && num8 <= num6)
			{
				SimpleLogger.Info($"违禁词检测：窗口 '{title}' 匹配 '{word}'，当前已处于小窗口状态({num7}x{num8})，宽松模式放行");
				return "already_small";
			}
			if (flag || flag2)
			{
				ShowWindow(hwnd, 9);
				Thread.Sleep(150);
				GetWindowRect(hwnd, out lpRect);
			}
			int x = Math.Max(0, Math.Min(lpRect.Left, num - num3));
			int y = Math.Max(0, Math.Min(lpRect.Top, num2 - num4));
			SetWindowPos(hwnd, 0, x, y, num3, num4, 20u);
			Thread.Sleep(100);
			GetWindowRect(hwnd, out var lpRect2);
			int num9 = lpRect2.Right - lpRect2.Left;
			int num10 = lpRect2.Bottom - lpRect2.Top;
			if ((GetWindowLong(hwnd, -16) & 0x1000000) != 0 || (num9 >= (int)((double)num * 0.85) && num10 >= (int)((double)num2 * 0.85)))
			{
				GetWindowThreadProcessId(hwnd, out var lpdwProcessId);
				if (lpdwProcessId != 0)
				{
					try
					{
						Process processById = Process.GetProcessById((int)lpdwProcessId);
						processById.Kill();
						SimpleLogger.Warn($"违禁词检测：窗口 '{title}' 无法退出全屏/缩小(实际大小: {num9}x{num10})，已强制终止进程 {processById.ProcessName}");
						System.Windows.Application.Current?.Dispatcher.Invoke(delegate
						{
							new ToastNotificationWindow("违规关闭提示", "检测到窗口「" + title + "」触发违禁词，且无法限制其全屏状态，已被强制终止！", "\ud83d\udeab", isTopRight: true, 0, 10).ShowManaged();
						});
						return "killed_due_to_resize_failure";
					}
					catch (Exception ex)
					{
						SimpleLogger.Error("终止违规进程失败", ex);
						return "kill_failed: " + ex.Message;
					}
				}
			}
			SimpleLogger.Info($"违禁词检测：窗口 '{title}' 匹配 '{word}'，已缩小窗口为 {num9}x{num10}");
			return "resized";
		}
		GetWindowThreadProcessId(hwnd, out var lpdwProcessId2);
		if (lpdwProcessId2 != 0)
		{
			try
			{
				Process processById2 = Process.GetProcessById((int)lpdwProcessId2);
				processById2.Kill();
				SimpleLogger.Info($"违禁词检测：窗口 '{title}' 匹配 '{word}'，已终止进程 {processById2.ProcessName}");
				System.Windows.Application.Current?.Dispatcher.Invoke(delegate
				{
					new ToastNotificationWindow("违规关闭提示", "检测到窗口「" + title + "」触发违禁词，已被强制终止！", "\ud83d\udeab", isTopRight: true, 0, 10).ShowManaged();
				});
				return "killed";
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("终止违规进程失败", ex2);
				return "kill_failed: " + ex2.Message;
			}
		}
		return "pid_not_found";
	}

	private static void KillWindowProcess(nint hwnd, string title, string word)
	{
		GetWindowThreadProcessId(hwnd, out var lpdwProcessId);
		if (lpdwProcessId == 0)
		{
			return;
		}
		try
		{
			Process processById = Process.GetProcessById((int)lpdwProcessId);
			processById.Kill(entireProcessTree: true);
			SimpleLogger.Warn($"[终止违禁词] 窗口 '{title}' 匹配 '{word}'，已强制终止进程 {processById.ProcessName}");
			System.Windows.Application.Current?.Dispatcher.Invoke(delegate
			{
				new ToastNotificationWindow("违规关闭提示", "检测到窗口「" + title + "」触发强制违禁词，已被强制终止！", "\ud83d\udeab", isTopRight: true, 0, 10).ShowManaged();
			});
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[终止违禁词] 终止进程失败: " + ex.Message);
		}
	}

	public void Dispose()
	{
		Stop();
	}
}
