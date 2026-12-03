using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class KernelDriverClient : IDisposable
{
	private const uint GENERIC_READ = 2147483648u;

	private const uint GENERIC_WRITE = 1073741824u;

	private const uint FILE_SHARE_READ = 1u;

	private const uint FILE_SHARE_WRITE = 2u;

	private const uint OPEN_EXISTING = 3u;

	private const uint FILE_ATTRIBUTE_NORMAL = 128u;

	private const uint IOCTL_SCKBD_SET_BLOCK_ALL = 184557568u;

	private const uint IOCTL_SCKBD_SET_BLOCK_KEYS = 184557572u;

	private const uint IOCTL_SCKBD_GET_STATUS = 184557576u;

	private const uint IOCTL_SCPROC_PROTECT_PID = 2147557376u;

	private const uint IOCTL_SCPROC_UNPROTECT_PID = 2147557380u;

	private const uint IOCTL_SCPROC_GET_STATUS = 2147557384u;

	private const uint IOCTL_SCNET_SET_MODE = 2147622912u;

	private const uint IOCTL_SCNET_ADD_ALLOWED_PID = 2147622916u;

	private const uint IOCTL_SCNET_REMOVE_ALLOWED_PID = 2147622920u;

	private const uint IOCTL_SCNET_GET_STATUS = 2147622924u;

	private const uint IOCTL_SCNET_ADD_BLOCKED_PID = 2147622928u;

	private const uint IOCTL_SCNET_REMOVE_BLOCKED_PID = 2147622932u;

	private const uint IOCTL_SCNET_CLEAR_LISTS = 2147622936u;

	private const string KBD_DEVICE_PATH = "\\\\.\\ScKbdFilter";

	private const string PROC_DEVICE_PATH = "\\\\.\\ScProcProtect";

	private const string NET_DEVICE_PATH = "\\\\.\\ScNetFilter";

	private SafeFileHandle? _kbdHandle;

	private SafeFileHandle? _procHandle;

	private SafeFileHandle? _netHandle;

	private readonly object _lock = new object();

	public bool IsKbdDriverAvailable => TryOpenDevice("\\\\.\\ScKbdFilter");

	public bool IsProcDriverAvailable => TryOpenDevice("\\\\.\\ScProcProtect");

	public bool IsNetDriverAvailable => false;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, nint lpInBuffer, uint nInBufferSize, nint lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, nint lpOverlapped);

	private bool TryOpenDevice(string path)
	{
		try
		{
			using SafeFileHandle safeFileHandle = CreateFile(path, 3221225472u, 3u, IntPtr.Zero, 3u, 128u, IntPtr.Zero);
			return safeFileHandle != null && !safeFileHandle.IsInvalid;
		}
		catch
		{
			return false;
		}
	}

	private SafeFileHandle GetOrOpenHandle(ref SafeFileHandle? cached, string path)
	{
		if (cached != null && !cached.IsInvalid && !cached.IsClosed)
		{
			return cached;
		}
		lock (_lock)
		{
			if (cached != null && !cached.IsInvalid && !cached.IsClosed)
			{
				return cached;
			}
			cached = CreateFile(path, 3221225472u, 3u, IntPtr.Zero, 3u, 128u, IntPtr.Zero);
			if (cached.IsInvalid)
			{
				int lastWin32Error = Marshal.GetLastWin32Error();
				SimpleLogger.Warn($"[KernelDriverClient] Failed to open {path}, error={lastWin32Error}");
				throw new InvalidOperationException($"Cannot open driver device {path} (error {lastWin32Error})");
			}
			return cached;
		}
	}

	private bool SendIoctl(SafeFileHandle handle, uint code, nint inBuf, uint inSize)
	{
		uint lpBytesReturned;
		bool num = DeviceIoControl(handle, code, inBuf, inSize, IntPtr.Zero, 0u, out lpBytesReturned, IntPtr.Zero);
		if (!num)
		{
			SimpleLogger.Warn($"[KernelDriverClient] IOCTL 0x{code:X8} failed, error={Marshal.GetLastWin32Error()}");
		}
		return num;
	}

	private bool QueryIoctl(SafeFileHandle handle, uint code, nint outBuf, uint outSize, out uint bytesReturned)
	{
		bool num = DeviceIoControl(handle, code, IntPtr.Zero, 0u, outBuf, outSize, out bytesReturned, IntPtr.Zero);
		if (!num)
		{
			SimpleLogger.Warn($"[KernelDriverClient] IOCTL 0x{code:X8} query failed, error={Marshal.GetLastWin32Error()}");
		}
		return num;
	}

	public bool SetBlockAllKeys(bool block)
	{
		return false;
	}

	public (bool isActive, bool blockAll, bool hasConnectData) GetKbdStatus()
	{
		try
		{
			SafeFileHandle orOpenHandle = GetOrOpenHandle(ref _kbdHandle, "\\\\.\\ScKbdFilter");
			int num = 16;
			nint num2 = Marshal.AllocHGlobal(num);
			try
			{
				Marshal.WriteInt64(num2, 0L);
				Marshal.WriteInt64(num2 + 8, 0L);
				if (QueryIoctl(orOpenHandle, 184557576u, num2, (uint)num, out var _))
				{
					bool item = Marshal.ReadInt32(num2, 0) != 0;
					bool item2 = Marshal.ReadInt32(num2, 4) != 0;
					bool item3 = Marshal.ReadInt32(num2, 12) != 0;
					return (isActive: item, blockAll: item2, hasConnectData: item3);
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num2);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[KernelDriverClient] GetKbdStatus failed: " + ex.Message);
		}
		return (isActive: false, blockAll: false, hasConnectData: false);
	}

	public bool SetBlockedKeys(ushort[] makeCodes)
	{
		try
		{
			SafeFileHandle orOpenHandle = GetOrOpenHandle(ref _kbdHandle, "\\\\.\\ScKbdFilter");
			int num = Math.Min(makeCodes.Length, 64);
			int num2 = 4 + num * 2;
			nint num3 = Marshal.AllocHGlobal(num2);
			try
			{
				Marshal.WriteInt32(num3, num);
				for (int i = 0; i < num; i++)
				{
					Marshal.WriteInt16(num3 + 4 + i * 2, (short)makeCodes[i]);
				}
				return SendIoctl(orOpenHandle, 184557572u, num3, (uint)num2);
			}
			finally
			{
				Marshal.FreeHGlobal(num3);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[KernelDriverClient] SetBlockedKeys failed: " + ex.Message);
			return false;
		}
	}

	public bool ProtectProcess(int processId)
	{
		try
		{
			SafeFileHandle orOpenHandle = GetOrOpenHandle(ref _procHandle, "\\\\.\\ScProcProtect");
			int num = 4;
			nint num2 = Marshal.AllocHGlobal(num);
			try
			{
				Marshal.WriteInt32(num2, processId);
				return SendIoctl(orOpenHandle, 2147557376u, num2, (uint)num);
			}
			finally
			{
				Marshal.FreeHGlobal(num2);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn($"[KernelDriverClient] ProtectProcess({processId}) failed: {ex.Message}");
			return false;
		}
	}

	public bool UnprotectProcess(int processId)
	{
		try
		{
			SafeFileHandle orOpenHandle = GetOrOpenHandle(ref _procHandle, "\\\\.\\ScProcProtect");
			int num = 4;
			nint num2 = Marshal.AllocHGlobal(num);
			try
			{
				Marshal.WriteInt32(num2, processId);
				return SendIoctl(orOpenHandle, 2147557380u, num2, (uint)num);
			}
			finally
			{
				Marshal.FreeHGlobal(num2);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn($"[KernelDriverClient] UnprotectProcess({processId}) failed: {ex.Message}");
			return false;
		}
	}

	public bool SetNetFilterMode(int mode)
	{
		return false;
	}

	public bool AddNetAllowedProcess(int processId)
	{
		return false;
	}

	public bool RemoveNetAllowedProcess(int processId)
	{
		return false;
	}

	public bool AddNetBlockedProcess(int processId)
	{
		return false;
	}

	public bool RemoveNetBlockedProcess(int processId)
	{
		return false;
	}

	public bool ClearNetLists()
	{
		return false;
	}

	public void Dispose()
	{
		_kbdHandle?.Dispose();
		_procHandle?.Dispose();
		_netHandle?.Dispose();
		_kbdHandle = null;
		_procHandle = null;
		_netHandle = null;
	}

	public (bool kbd, bool procObActive, bool net, bool kbdBlockAll, int procProtectedCount, int procBlockedCount, int netMode) GetDriverDiagnostics()
	{
		bool item = false;
		bool flag = false;
		bool item2 = false;
		bool item3 = false;
		int item4 = 0;
		int item5 = 0;
		int item6 = -1;
		uint bytesReturned;
		try
		{
			SafeFileHandle orOpenHandle = GetOrOpenHandle(ref _kbdHandle, "\\\\.\\ScKbdFilter");
			nint num = Marshal.AllocHGlobal(12);
			try
			{
				if (QueryIoctl(orOpenHandle, 184557576u, num, 12u, out bytesReturned))
				{
					int value = Marshal.ReadInt32(num, 0);
					int num2 = Marshal.ReadInt32(num, 4);
					item3 = num2 != 0;
					SimpleLogger.Info($"[DriverDiag] ScKbdFilter: active={value}, blockAll={num2}");
					item = true;
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[DriverDiag] ScKbdFilter: " + ex.Message);
		}
		try
		{
			SafeFileHandle orOpenHandle2 = GetOrOpenHandle(ref _procHandle, "\\\\.\\ScProcProtect");
			nint num3 = Marshal.AllocHGlobal(76);
			try
			{
				if (QueryIoctl(orOpenHandle2, 2147557384u, num3, 76u, out bytesReturned))
				{
					int num4 = Marshal.ReadInt32(num3, 0);
					int num5 = Marshal.ReadInt32(num3, 4);
					int num6 = Marshal.ReadInt32(num3, 72);
					flag = num4 != 0;
					item4 = num5;
					item5 = num6;
					SimpleLogger.Info($"[DriverDiag] ScProcProtect: ObCallbacks={flag}, protectedPids={num5}, blockedAttempts={num6}");
					if (!flag)
					{
						SimpleLogger.Warn("[DriverDiag] ScProcProtect: ObRegisterCallbacks 未注册！进程保护不生效！");
					}
				}
			}
			finally
			{
				Marshal.FreeHGlobal(num3);
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[DriverDiag] ScProcProtect: " + ex2.Message);
		}
		return (kbd: item, procObActive: flag, net: item2, kbdBlockAll: item3, procProtectedCount: item4, procBlockedCount: item5, netMode: item6);
	}
}
