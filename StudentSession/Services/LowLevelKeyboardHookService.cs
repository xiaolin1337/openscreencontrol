using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Shared.Utilities;

namespace StudentAgent.Services;

public class LowLevelKeyboardHookService : IDisposable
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

	private const int WH_KEYBOARD_LL = 13;

	private const int WM_KEYDOWN = 256;

	private const int WM_KEYUP = 257;

	private const int WM_SYSKEYDOWN = 260;

	private const int WM_SYSKEYUP = 261;

	private const int VK_TAB = 9;

	private const int VK_ESCAPE = 27;

	private const int VK_LWIN = 91;

	private const int VK_RWIN = 92;

	private const int VK_F4 = 115;

	private const int VK_DELETE = 46;

	private const int VK_MENU = 18;

	private const int VK_OEM_PERIOD = 190;

	private const int VK_DECIMAL = 110;

	private nint _hookHandle = IntPtr.Zero;

	private LowLevelKeyboardProc? _hookProc;

	private volatile bool _isActive;

	private Timer? _watchdogTimer;

	private readonly Dispatcher? _dispatcher = Dispatcher.FromThread(Thread.CurrentThread) ?? Application.Current?.Dispatcher;

	public bool IsEnabled
	{
		get
		{
			if (_isActive)
			{
				return _hookHandle != IntPtr.Zero;
			}
			return false;
		}
	}

	public bool BlockAllKeys { get; set; }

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

	private void InstallHook()
	{
		using Process process = Process.GetCurrentProcess();
		using ProcessModule processModule = process.MainModule;
		_hookHandle = SetWindowsHookEx(13, _hookProc, GetModuleHandle(processModule.ModuleName), 0u);
		if (_hookHandle == IntPtr.Zero)
		{
			SimpleLogger.Error("安装键盘钩子失败");
		}
		else
		{
			SimpleLogger.Info("低级键盘钩子已安装");
		}
	}

	public void Enable()
	{
		if (_hookHandle != IntPtr.Zero)
		{
			return;
		}
		_isActive = true;
		_hookProc = HookCallback;
		InstallHook();
		_watchdogTimer?.Dispose();
		_watchdogTimer = new Timer(delegate
		{
			if (_isActive)
			{
				Dispatcher dispatcher = _dispatcher ?? Application.Current?.Dispatcher;
				if (dispatcher != null && !dispatcher.HasShutdownStarted)
				{
					dispatcher.InvokeAsync(delegate
					{
						if (_isActive)
						{
							if (_hookHandle != IntPtr.Zero)
							{
								UnhookWindowsHookEx(_hookHandle);
								_hookHandle = IntPtr.Zero;
							}
							InstallHook();
						}
					});
				}
			}
		}, null, 30000, 30000);
	}

	public void Disable()
	{
		_isActive = false;
		_watchdogTimer?.Dispose();
		_watchdogTimer = null;
		if (_hookHandle != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_hookHandle);
			_hookHandle = IntPtr.Zero;
			SimpleLogger.Info("低级键盘钩子已卸载");
		}
	}

	private nint HookCallback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && _isActive)
		{
			int num = (int)wParam;
			if (num == 256 || num == 260 || num == 257 || num == 261)
			{
				if (BlockAllKeys)
				{
					return 1;
				}
				bool flag = num == 256 || num == 260;
				int vkCode = (int)Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam).vkCode;
				bool flag2 = (GetAsyncKeyState(91) & 0x8000) != 0 || (GetAsyncKeyState(92) & 0x8000) != 0;
				bool flag3 = (GetAsyncKeyState(17) & 0x8000) != 0;
				bool flag4 = (GetAsyncKeyState(16) & 0x8000) != 0;
				bool flag5 = (GetAsyncKeyState(18) & 0x8000) != 0;
				if (flag3 && flag5 && (vkCode == 190 || vkCode == 110))
				{
					if (flag)
					{
						SimpleLogger.Info("[键盘拦截] 阻止 Ctrl+Alt+Period");
					}
					return 1;
				}
				if (flag)
				{
					if (flag5 && vkCode == 9)
					{
						SimpleLogger.Info("[键盘拦截] 阻止 Alt+Tab");
						return 1;
					}
					if (flag5 && vkCode == 115)
					{
						SimpleLogger.Info("[键盘拦截] 阻止 Alt+F4");
						return 1;
					}
					if (vkCode == 91 || vkCode == 92)
					{
						return 1;
					}
					if (flag2)
					{
						SimpleLogger.Info($"[键盘拦截] 阻止 Win+0x{vkCode:X2}");
						return 1;
					}
					if (flag3 && flag4 && vkCode == 27)
					{
						SimpleLogger.Info("[键盘拦截] 阻止 Ctrl+Shift+Esc");
						return 1;
					}
				}
			}
		}
		return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
	}

	public void Dispose()
	{
		Disable();
	}
}
