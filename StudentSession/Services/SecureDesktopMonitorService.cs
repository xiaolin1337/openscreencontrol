using System;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Shared.Utilities;

namespace StudentAgent.Services;

public class SecureDesktopMonitorService : IDisposable
{
	private delegate void WinEventProc(nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

	private const uint EVENT_SYSTEM_DESKTOPSWITCH = 32u;

	private const uint WINEVENT_OUTOFCONTEXT = 0u;

	private const uint WINEVENT_SKIPOWNPROCESS = 2u;

	private const uint DESKTOP_SWITCHDESKTOP = 256u;

	private nint _hook = IntPtr.Zero;

	private WinEventProc? _proc;

	private readonly Dispatcher _dispatcher;

	public bool IsBlockingActive { get; set; }

	public event Action? SecureDesktopDetected;

	[DllImport("user32.dll")]
	private static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint hmodWinEventProc, WinEventProc lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWinEvent(nint hWinEventHook);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint OpenDesktop(string lpszDesktop, uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SwitchDesktop(nint hDesktop);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseDesktop(nint hDesktop);

	public SecureDesktopMonitorService(Dispatcher dispatcher)
	{
		_dispatcher = dispatcher;
	}

	public void Start()
	{
		if (_hook != IntPtr.Zero)
		{
			return;
		}
		_proc = OnWinEvent;
		_dispatcher.BeginInvoke((Action)delegate
		{
			_hook = SetWinEventHook(32u, 32u, IntPtr.Zero, _proc, 0u, 0u, 2u);
			if (_hook != IntPtr.Zero)
			{
				SimpleLogger.Info("[SAS] 安全桌面监控钩子已安装");
			}
			else
			{
				SimpleLogger.Warn("[SAS] 安全桌面监控钩子安装失败");
			}
		});
	}

	public void Stop()
	{
		if (_hook != IntPtr.Zero)
		{
			nint h = _hook;
			_hook = IntPtr.Zero;
			_dispatcher.BeginInvoke((Func<bool>)(() => UnhookWinEvent(h)));
			SimpleLogger.Info("[SAS] 安全桌面监控钩子已卸载");
		}
	}

	private void OnWinEvent(nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
	{
		if (!IsBlockingActive)
		{
			return;
		}
		SimpleLogger.Warn("[SAS] 广播期间检测到桌面切换（可能是 Ctrl+Alt+Del 或 Win+L）");
		try
		{
			SystemSounds.Beep.Play();
		}
		catch
		{
		}
		Task.Run(delegate
		{
			try
			{
				GuardianNotifier.SendIpcCommandSafe("DISMISS_SAS");
			}
			catch
			{
			}
		});
		Task.Run((Action)TrySwitchBackToUserDesktop);
		this.SecureDesktopDetected?.Invoke();
	}

	private static void TrySwitchBackToUserDesktop()
	{
		for (int i = 0; i < 15; i++)
		{
			try
			{
				nint num = OpenDesktop("Default", 0u, fInherit: false, 256u);
				if (num != IntPtr.Zero)
				{
					bool flag = SwitchDesktop(num);
					CloseDesktop(num);
					if (flag)
					{
						SimpleLogger.Info($"[SAS] 已强制切回用户桌面 (第{i + 1}次尝试)");
						return;
					}
					int lastWin32Error = Marshal.GetLastWin32Error();
					if (i == 0)
					{
						SimpleLogger.Warn($"[SAS] SwitchDesktop 失败 (Win32Error={lastWin32Error})，将重试…");
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn($"[SAS] 切回用户桌面异常 (第{i + 1}次): {ex.Message}");
			}
			Thread.Sleep(80);
		}
		SimpleLogger.Warn("[SAS] SwitchDesktop 全部重试均失败");
	}

	public void Dispose()
	{
		Stop();
	}
}
