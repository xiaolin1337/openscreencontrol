using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class NetworkControlService : IDisposable
{
	private readonly KernelDriverClient _driverClient;

	private Timer? _refreshTimer;

	private volatile bool _enabled;

	private volatile bool _isWhitelistMode;

	private List<string> _appNames = new List<string>();

	private readonly object _lock = new object();

	private readonly int _selfPid;

	public bool IsEnabled => _enabled;

	public NetworkControlService(KernelDriverClient driverClient)
	{
		_driverClient = driverClient;
		_selfPid = Environment.ProcessId;
	}

	public void ApplyConfig(bool enabled, bool isWhitelistMode, List<string> appNames)
	{
		lock (_lock)
		{
			_enabled = enabled;
			_isWhitelistMode = isWhitelistMode;
			_appNames = (from n in appNames
				select n.Trim() into n
				where n.Length > 0
				select n).ToList();
		}
		if (!enabled)
		{
			_refreshTimer?.Dispose();
			_refreshTimer = null;
			DisableNetworkControl();
			SimpleLogger.Info("[NetworkControl] 网络管控已关闭");
			return;
		}
		RefreshAndApply();
		_refreshTimer?.Dispose();
		_refreshTimer = new Timer(delegate
		{
			RefreshAndApply();
		}, null, 5000, 5000);
		SimpleLogger.Info($"[NetworkControl] 网络管控已启用: mode={(_isWhitelistMode ? "白名单" : "黑名单")}, apps=[{string.Join(",", _appNames)}]");
	}

	private void DisableNetworkControl()
	{
		try
		{
			_driverClient.ClearNetLists();
			_driverClient.SetNetFilterMode(0);
			SimpleLogger.Info("[NetworkControl] WFP 驱动已重置为 DISABLED 模式");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[NetworkControl] 关闭驱动模式失败: " + ex.Message);
		}
	}

	private void RefreshAndApply()
	{
		try
		{
			List<string> list;
			bool isWhitelistMode;
			lock (_lock)
			{
				if (!_enabled)
				{
					return;
				}
				list = new List<string>(_appNames);
				isWhitelistMode = _isWhitelistMode;
			}
			HashSet<int> hashSet = new HashSet<int>();
			foreach (string item in list)
			{
				string text;
				if (!item.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					text = item;
				}
				else
				{
					string text2 = item;
					text = text2.Substring(0, text2.Length - 4);
				}
				string processName = text;
				try
				{
					Process[] processesByName = Process.GetProcessesByName(processName);
					foreach (Process process in processesByName)
					{
						using (process)
						{
							hashSet.Add(process.Id);
						}
					}
				}
				catch
				{
				}
			}
			ApplyKernelDriver(isWhitelistMode, hashSet);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[NetworkControl] 刷新管控策略失败", ex);
		}
	}

	private void ApplyKernelDriver(bool isWhitelist, HashSet<int> matchedPids)
	{
		try
		{
			_driverClient.ClearNetLists();
			_driverClient.AddNetAllowedProcess(_selfPid);
			if (isWhitelist)
			{
				foreach (int matchedPid in matchedPids)
				{
					_driverClient.AddNetAllowedProcess(matchedPid);
				}
				_driverClient.SetNetFilterMode(1);
				SimpleLogger.Info($"[NetworkControl][WFP] 白名单模式: 放行 {matchedPids.Count} 个应用 PID");
				return;
			}
			foreach (int matchedPid2 in matchedPids)
			{
				_driverClient.AddNetBlockedProcess(matchedPid2);
			}
			_driverClient.SetNetFilterMode(3);
			SimpleLogger.Info($"[NetworkControl][WFP] 黑名单模式: 阻断 {matchedPids.Count} 个应用 PID");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[NetworkControl] WFP 驱动操作失败: " + ex.Message);
		}
	}

	public void RestoreFilterMode()
	{
		if (_enabled)
		{
			RefreshAndApply();
		}
	}

	public void Dispose()
	{
		_refreshTimer?.Dispose();
		_refreshTimer = null;
		try
		{
			DisableNetworkControl();
		}
		catch
		{
		}
	}
}
