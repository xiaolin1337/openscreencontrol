using System;
using System.Runtime.InteropServices;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class TdKeybdClient : IDisposable
{
	private const string DevicePath = "\\\\.\\TDKeybd";

	private const uint IOCTL_TDKEYBD_CONTROL = 2228224u;

	private const uint GENERIC_READ = 2147483648u;

	private const uint GENERIC_WRITE = 1073741824u;

	private const uint FILE_SHARE_READ = 1u;

	private const uint OPEN_EXISTING = 3u;

	private static readonly nint INVALID_HANDLE_VALUE = new IntPtr(-1);

	private nint _deviceHandle = IntPtr.Zero;

	private volatile bool _disposed;

	private readonly object _lock = new object();

	public bool IsBlocking { get; private set; }

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
	private static extern nint CreateFileA(string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool DeviceIoControl(nint hDevice, uint dwIoControlCode, ref uint lpInBuffer, uint nInBufferSize, nint lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, nint lpOverlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint hObject);

	public bool BlockSas()
	{
		lock (_lock)
		{
			if (IsBlocking && _deviceHandle != IntPtr.Zero && _deviceHandle != INVALID_HANDLE_VALUE)
			{
				return true;
			}
			_deviceHandle = CreateFileA("\\\\.\\TDKeybd", 3221225472u, 1u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			if ((_deviceHandle == INVALID_HANDLE_VALUE || _deviceHandle == IntPtr.Zero) && EnsureServiceRunning())
			{
				_deviceHandle = CreateFileA("\\\\.\\TDKeybd", 3221225472u, 1u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
			}
			if (_deviceHandle == INVALID_HANDLE_VALUE || _deviceHandle == IntPtr.Zero)
			{
				int lastWin32Error = Marshal.GetLastWin32Error();
				SimpleLogger.Warn($"[TdKeybd] CreateFile(\\\\.\\TDKeybd) 失败, Win32Error={lastWin32Error}。请检查驱动是否已安装并重启系统。");
				_deviceHandle = IntPtr.Zero;
				return false;
			}
			uint lpInBuffer = 1u;
			if (!DeviceIoControl(_deviceHandle, 2228224u, ref lpInBuffer, 4u, IntPtr.Zero, 0u, out var _, IntPtr.Zero))
			{
				int lastWin32Error2 = Marshal.GetLastWin32Error();
				SimpleLogger.Warn($"[TdKeybd] DeviceIoControl(0x220000, input=1) 失败, Win32Error={lastWin32Error2}");
				CloseHandle(_deviceHandle);
				_deviceHandle = IntPtr.Zero;
				return false;
			}
			IsBlocking = true;
			SimpleLogger.Info("[TdKeybd] SAS 拦截已启用（Ctrl+Alt+Del 被内核驱动成功屏蔽）");
			return true;
		}
	}

	public void UnblockSas()
	{
		lock (_lock)
		{
			if (IsBlocking)
			{
				ReleaseSasBlock();
			}
		}
	}

	private void ReleaseSasBlock()
	{
		if (_deviceHandle != IntPtr.Zero && _deviceHandle != INVALID_HANDLE_VALUE)
		{
			try
			{
				uint lpInBuffer = 0u;
				DeviceIoControl(_deviceHandle, 2228224u, ref lpInBuffer, 4u, IntPtr.Zero, 0u, out var _, IntPtr.Zero);
			}
			catch
			{
			}
			CloseHandle(_deviceHandle);
			_deviceHandle = IntPtr.Zero;
		}
		IsBlocking = false;
		SimpleLogger.Info("[TdKeybd] SAS 拦截已解除");
	}

	private static bool EnsureServiceRunning()
	{
		if (!DriverInstaller.IsDriverRegistered("TDKeybd"))
		{
			SimpleLogger.Warn("[TdKeybd] TDKeybd 服务未注册，尝试安装...");
			if (!DriverInstaller.EnsureTdKeybdInstalled())
			{
				return false;
			}
		}
		if (DriverInstaller.IsDriverRunning("TDKeybd"))
		{
			return true;
		}
		return DriverInstaller.StartTdKeybd();
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		lock (_lock)
		{
			if (IsBlocking)
			{
				ReleaseSasBlock();
			}
		}
	}
}
