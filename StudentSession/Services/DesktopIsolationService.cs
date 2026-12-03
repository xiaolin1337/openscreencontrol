using System;
using System.Runtime.InteropServices;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class DesktopIsolationService : IDisposable
{
	private const uint DESKTOP_CREATEWINDOW = 2u;

	private const uint DESKTOP_WRITEOBJECTS = 128u;

	private const uint DESKTOP_SWITCHDESKTOP = 256u;

	private const uint DESKTOP_READOBJECTS = 1u;

	private const uint DESKTOP_ENUMERATE = 64u;

	private const uint GENERIC_ALL = 268435456u;

	private nint _isolatedDesktop = IntPtr.Zero;

	private nint _originalDesktop = IntPtr.Zero;

	private volatile bool _isIsolated;

	private readonly object _lock = new object();

	private const string IsolatedDesktopName = "ScBroadcastDesktop";

	public bool IsIsolated => _isIsolated;

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint CreateDesktop(string lpszDesktop, nint lpszDevice, nint pDevmode, uint dwFlags, uint dwDesiredAccess, nint lpsa);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SwitchDesktop(nint hDesktop);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetThreadDesktop(nint hDesktop);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint GetThreadDesktop(uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseDesktop(nint hDesktop);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	public bool SwitchToIsolatedDesktop()
	{
		lock (_lock)
		{
			if (_isIsolated)
			{
				return true;
			}
			try
			{
				_originalDesktop = GetThreadDesktop(GetCurrentThreadId());
				if (_originalDesktop == IntPtr.Zero)
				{
					SimpleLogger.Warn("[DesktopIsolation] Failed to get original desktop");
					return false;
				}
				_isolatedDesktop = CreateDesktop("ScBroadcastDesktop", IntPtr.Zero, IntPtr.Zero, 0u, 268435456u, IntPtr.Zero);
				if (_isolatedDesktop == IntPtr.Zero)
				{
					SimpleLogger.Warn($"[DesktopIsolation] CreateDesktop failed: {Marshal.GetLastWin32Error()}");
					return false;
				}
				if (!SetThreadDesktop(_isolatedDesktop))
				{
					SimpleLogger.Warn($"[DesktopIsolation] SetThreadDesktop failed: {Marshal.GetLastWin32Error()}");
					CloseDesktop(_isolatedDesktop);
					_isolatedDesktop = IntPtr.Zero;
					return false;
				}
				if (!SwitchDesktop(_isolatedDesktop))
				{
					SimpleLogger.Warn($"[DesktopIsolation] SwitchDesktop failed: {Marshal.GetLastWin32Error()}");
					SetThreadDesktop(_originalDesktop);
					CloseDesktop(_isolatedDesktop);
					_isolatedDesktop = IntPtr.Zero;
					return false;
				}
				_isIsolated = true;
				SimpleLogger.Info("[DesktopIsolation] Switched to isolated desktop");
				return true;
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DesktopIsolation] Exception: " + ex.Message);
				return false;
			}
		}
	}

	public bool SwitchToDefaultDesktop()
	{
		lock (_lock)
		{
			if (!_isIsolated)
			{
				return true;
			}
			try
			{
				bool result = true;
				if (_originalDesktop != IntPtr.Zero)
				{
					if (!SwitchDesktop(_originalDesktop))
					{
						SimpleLogger.Warn($"[DesktopIsolation] SwitchDesktop(default) failed: {Marshal.GetLastWin32Error()}");
						nint num = OpenDesktop("Default", 0u, fInherit: false, 268435456u);
						if (num != IntPtr.Zero)
						{
							SwitchDesktop(num);
							SetThreadDesktop(num);
							CloseDesktop(num);
						}
						result = false;
					}
					if (!SetThreadDesktop(_originalDesktop))
					{
						SimpleLogger.Warn($"[DesktopIsolation] SetThreadDesktop(default) failed: {Marshal.GetLastWin32Error()}");
						result = false;
					}
				}
				if (_isolatedDesktop != IntPtr.Zero)
				{
					CloseDesktop(_isolatedDesktop);
					_isolatedDesktop = IntPtr.Zero;
				}
				_isIsolated = false;
				_originalDesktop = IntPtr.Zero;
				SimpleLogger.Info("[DesktopIsolation] Returned to default desktop");
				return result;
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DesktopIsolation] Exception during restore: " + ex.Message);
				_isIsolated = false;
				return false;
			}
		}
	}

	public void RunOnIsolatedDesktop(Action action)
	{
		if (_isIsolated)
		{
			action();
			return;
		}
		nint threadDesktop = GetThreadDesktop(GetCurrentThreadId());
		try
		{
			if (_isolatedDesktop != IntPtr.Zero)
			{
				SetThreadDesktop(_isolatedDesktop);
			}
			action();
		}
		finally
		{
			if (threadDesktop != IntPtr.Zero)
			{
				SetThreadDesktop(threadDesktop);
			}
		}
	}

	public void Dispose()
	{
		SwitchToDefaultDesktop();
	}
}
