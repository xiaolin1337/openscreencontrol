using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class InputControlService : IDisposable
{
	private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

	private const uint WM_CLOSE = 16u;

	private const byte VK_ESCAPE = 27;

	private const uint KEYEVENTF_KEYUP = 2u;

	private volatile bool _isInputBlocked;

	private volatile bool _isTaskMgrDisabled;

	private volatile bool _isAccessibilityDisabled;

	private readonly TdKeybdClient _tdKeybd = new TdKeybdClient();

	private const string TaskMgrPolicyPath = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System";

	private const string TaskMgrPolicyPathLM = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System";

	private const string WinlogonPath = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon";

	private bool _isCADDisabled;

	private bool _isSasOptionsDisabled;

	private string? _savedStickyKeysFlags;

	private string? _savedToggleKeysFlags;

	private string? _savedFilterKeysFlags;

	private static readonly string[] AccessibilityProcesses = new string[3] { "ATBroker", "Narrator", "Magnify" };

	public bool IsInputBlocked => _isInputBlocked;

	public bool IsTaskMgrDisabled => _isTaskMgrDisabled;

	public bool IsAccessibilityDisabled => _isAccessibilityDisabled;

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool BlockInput([MarshalAs(UnmanagedType.Bool)] bool fBlockIt);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint hWnd, uint Msg, nint wParam, nint lParam);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

	public void EnterFullBlockMode()
	{
		DismissShellOverlays();
		BlockUserInput(block: true);
		SetTaskManagerEnabled(enabled: false);
		SetCADEnabled(enabled: false);
		SetSasScreenOptionsDisabled(disabled: true);
		DisableAccessibilityHotkeys();
		KillAccessibilityProcesses();
		_tdKeybd.BlockSas();
	}

	public void ExitFullBlockMode()
	{
		BlockUserInput(block: false);
		SetTaskManagerEnabled(enabled: true);
		SetCADEnabled(enabled: true);
		SetSasScreenOptionsDisabled(disabled: false);
		RestoreAccessibilityHotkeys();
		_tdKeybd.UnblockSas();
	}

	public void EnterWindowBroadcastMode()
	{
		BlockUserInput(block: false);
		SetTaskManagerEnabled(enabled: false);
		SetSasScreenOptionsDisabled(disabled: false);
		RestoreAccessibilityHotkeys();
	}

	public void SetInputBlocked(bool block)
	{
		BlockUserInput(block);
	}

	public void ApplyFullBlockPolicy()
	{
		DismissShellOverlays();
		SetTaskManagerEnabled(enabled: false);
		SetCADEnabled(enabled: false);
		SetSasScreenOptionsDisabled(disabled: true);
		DisableAccessibilityHotkeys();
		KillAccessibilityProcesses();
		_tdKeybd.BlockSas();
	}

	public void ApplyWindowBroadcastPolicy()
	{
		SetTaskManagerEnabled(enabled: false);
		SetSasScreenOptionsDisabled(disabled: false);
		RestoreAccessibilityHotkeys();
	}

	public void SetTaskManagerDisabled(bool disabled)
	{
		SetTaskManagerEnabled(!disabled);
	}

	public void ForceUnblockInput()
	{
		try
		{
			BlockInput(fBlockIt: false);
			_isInputBlocked = false;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InputControl] ForceUnblockInput 异常", ex);
		}
	}

	private static void DismissShellOverlays()
	{
		try
		{
			keybd_event(27, 0, 0u, UIntPtr.Zero);
			keybd_event(27, 0, 2u, UIntPtr.Zero);
			StringBuilder buf = new StringBuilder(256);
			EnumWindows(delegate(nint hWnd, nint _)
			{
				if (!IsWindowVisible(hWnd))
				{
					return true;
				}
				buf.Clear();
				GetClassName(hWnd, buf, buf.Capacity);
				if (buf.ToString() == "#32768")
				{
					PostMessage(hWnd, 16u, IntPtr.Zero, IntPtr.Zero);
				}
				return true;
			}, IntPtr.Zero);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[InputControl] DismissShellOverlays 异常: " + ex.Message);
		}
	}

	private void BlockUserInput(bool block)
	{
		if (block)
		{
			SimpleLogger.Info("[InputControl] BlockInput(true) 已被暂时注释跳过，保持鼠标正常可用");
			_isInputBlocked = false;
			return;
		}
		try
		{
			BlockInput(fBlockIt: false);
			_isInputBlocked = false;
			SimpleLogger.Info("[InputControl] BlockInput(false) 成功");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InputControl] BlockInput(false) 异常", ex);
		}
	}

	private void SetTaskManagerEnabled(bool enabled)
	{
		try
		{
			if ((enabled && !_isTaskMgrDisabled) || (!enabled && _isTaskMgrDisabled))
			{
				return;
			}
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
			if (registryKey == null)
			{
				return;
			}
			if (enabled)
			{
				registryKey.DeleteValue("DisableTaskMgr", throwOnMissingValue: false);
				try
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
					registryKey2?.DeleteValue("DisableTaskMgr", throwOnMissingValue: false);
				}
				catch
				{
				}
				_isTaskMgrDisabled = false;
				SimpleLogger.Info("[InputControl] 任务管理器已恢复");
				return;
			}
			registryKey.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
			try
			{
				using RegistryKey registryKey3 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
				registryKey3?.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
			}
			catch
			{
			}
			_isTaskMgrDisabled = true;
			SimpleLogger.Info("[InputControl] 任务管理器已禁用");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InputControl] 设置任务管理器策略失败", ex);
		}
	}

	private void SetCADEnabled(bool enabled)
	{
		_isCADDisabled = !enabled;
		SimpleLogger.Info(enabled ? "[InputControl] Ctrl+Alt+Del 已恢复" : "[InputControl] Ctrl+Alt+Del 已禁用");
	}

	private void SetSasScreenOptionsDisabled(bool disabled)
	{
		if (_isSasOptionsDisabled == disabled)
		{
			return;
		}
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
			if (registryKey == null)
			{
				return;
			}
			if (disabled)
			{
				registryKey.SetValue("DisableLockWorkstation", 1, RegistryValueKind.DWord);
				registryKey.SetValue("DisableChangePassword", 1, RegistryValueKind.DWord);
				try
				{
					using RegistryKey registryKey2 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
					registryKey2?.SetValue("HideFastUserSwitching", 1, RegistryValueKind.DWord);
				}
				catch
				{
				}
				_isSasOptionsDisabled = true;
				SimpleLogger.Info("[InputControl] CAD 屏幕选项已禁用（锁定/改密码/切换用户）");
				return;
			}
			registryKey.DeleteValue("DisableLockWorkstation", throwOnMissingValue: false);
			registryKey.DeleteValue("DisableChangePassword", throwOnMissingValue: false);
			try
			{
				using RegistryKey registryKey3 = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System");
				registryKey3?.DeleteValue("HideFastUserSwitching", throwOnMissingValue: false);
			}
			catch
			{
			}
			_isSasOptionsDisabled = false;
			SimpleLogger.Info("[InputControl] CAD 屏幕选项已恢复");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[InputControl] 设置 CAD 屏幕策略失败: " + ex.Message);
		}
	}

	private void DisableAccessibilityHotkeys()
	{
		if (_isAccessibilityDisabled)
		{
			return;
		}
		try
		{
			_savedStickyKeysFlags = SaveAndDisable("Control Panel\\Accessibility\\StickyKeys", "Flags", "506");
			_savedToggleKeysFlags = SaveAndDisable("Control Panel\\Accessibility\\ToggleKeys", "Flags", "58");
			_savedFilterKeysFlags = SaveAndDisable("Control Panel\\Accessibility\\Keyboard Response", "Flags", "122");
			_isAccessibilityDisabled = true;
			SimpleLogger.Info("[InputControl] 辅助功能热键已禁用");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InputControl] 禁用辅助功能热键失败", ex);
		}
	}

	private void RestoreAccessibilityHotkeys()
	{
		if (!_isAccessibilityDisabled)
		{
			return;
		}
		try
		{
			RestoreValue("Control Panel\\Accessibility\\StickyKeys", "Flags", _savedStickyKeysFlags);
			RestoreValue("Control Panel\\Accessibility\\ToggleKeys", "Flags", _savedToggleKeysFlags);
			RestoreValue("Control Panel\\Accessibility\\Keyboard Response", "Flags", _savedFilterKeysFlags);
			_savedStickyKeysFlags = null;
			_savedToggleKeysFlags = null;
			_savedFilterKeysFlags = null;
			_isAccessibilityDisabled = false;
			SimpleLogger.Info("[InputControl] 辅助功能热键已恢复");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[InputControl] 恢复辅助功能热键失败", ex);
		}
	}

	private static string? SaveAndDisable(string subKey, string valueName, string disabledValue)
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
		if (registryKey == null)
		{
			return null;
		}
		string result = registryKey.GetValue(valueName) as string;
		registryKey.SetValue(valueName, disabledValue, RegistryValueKind.String);
		return result;
	}

	private static void RestoreValue(string subKey, string valueName, string? savedValue)
	{
		if (savedValue == null)
		{
			return;
		}
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
		registryKey?.SetValue(valueName, savedValue, RegistryValueKind.String);
	}

	private static void KillAccessibilityProcesses()
	{
		string[] accessibilityProcesses = AccessibilityProcesses;
		foreach (string text in accessibilityProcesses)
		{
			try
			{
				Process[] processesByName = Process.GetProcessesByName(text);
				foreach (Process process in processesByName)
				{
					try
					{
						process.Kill();
						SimpleLogger.Info($"[InputControl] 已终止辅助功能进程: {text} (PID={process.Id})");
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
			catch
			{
			}
		}
	}

	public void Dispose()
	{
		if (_isInputBlocked)
		{
			BlockUserInput(block: false);
		}
		if (_isTaskMgrDisabled)
		{
			SetTaskManagerEnabled(enabled: true);
		}
		if (_isCADDisabled)
		{
			SetCADEnabled(enabled: true);
		}
		if (_isSasOptionsDisabled)
		{
			SetSasScreenOptionsDisabled(disabled: false);
		}
		if (_isAccessibilityDisabled)
		{
			RestoreAccessibilityHotkeys();
		}
		_tdKeybd.Dispose();
	}
}
