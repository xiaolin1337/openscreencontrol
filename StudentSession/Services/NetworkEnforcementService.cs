using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Shared.Utilities;

namespace StudentAgent.Services;

public class NetworkEnforcementService : IDisposable
{
	private Timer? _checkTimer;

	private bool _isRunning;

	private readonly Dictionary<string, bool> _lastAdminState = new Dictionary<string, bool>();

	private readonly HashSet<string> _failedLogOnce = new HashSet<string>();

	private readonly object _enforceLock = new object();

	private volatile bool _disableWifi = true;

	private volatile bool _keepEthernetEnabled = true;

	private long _wifiGraceUntilUtcTicks;

	public bool DisableWifi => _disableWifi;

	public bool KeepEthernetEnabled => _keepEthernetEnabled;

	public NetworkManageService? GatewayMonitor { get; set; }

	public void ApplyPolicy(bool disableWifi, bool keepEthernetEnabled)
	{
		_disableWifi = disableWifi;
		_keepEthernetEnabled = keepEthernetEnabled;
		Interlocked.Exchange(ref _wifiGraceUntilUtcTicks, 0L);
		lock (_enforceLock)
		{
			_failedLogOnce.Clear();
			_lastAdminState.Clear();
		}
		SimpleLogger.Info($"网卡策略已更新: DisableWifi={disableWifi}, KeepEthernetEnabled={keepEthernetEnabled}");
		if (_isRunning && (disableWifi || keepEthernetEnabled))
		{
			Task.Run((Action)EnforceNetwork);
		}
	}

	public void Start(bool initialDisableWifi = true, bool initialKeepEthernet = true, int wifiGraceMs = 0)
	{
		if (!_isRunning)
		{
			_disableWifi = initialDisableWifi;
			_keepEthernetEnabled = initialKeepEthernet;
			long value = ((wifiGraceMs > 0) ? DateTime.UtcNow.AddMilliseconds(wifiGraceMs).Ticks : 0);
			Interlocked.Exchange(ref _wifiGraceUntilUtcTicks, value);
			_isRunning = true;
			EnforceNetwork();
			_checkTimer = new Timer(delegate
			{
				EnforceNetwork();
			}, null, 5000, 5000);
			SimpleLogger.Info($"网络强制服务已启动: DisableWifi={initialDisableWifi}, KeepEthernet={initialKeepEthernet}, WifiGraceMs={wifiGraceMs}");
		}
	}

	public void Stop()
	{
		_isRunning = false;
		_checkTimer?.Dispose();
		_checkTimer = null;
	}

	private void EnforceNetwork()
	{
		lock (_enforceLock)
		{
			try
			{
				long num = Interlocked.Read(in _wifiGraceUntilUtcTicks);
				bool flag = _disableWifi && (num == 0L || DateTime.UtcNow.Ticks >= num);
				if (flag || _keepEthernetEnabled)
				{
					foreach (var networkInterface in GetNetworkInterfaces())
					{
						string item = networkInterface.Name;
						string item2 = networkInterface.AdminState;
						bool flag2 = IsWifiInterface(item);
						bool flag3 = !flag2 && IsEthernetInterface(item);
						bool flag4 = IsAdminEnabled(item2);
						if (flag && flag2 && flag4)
						{
							bool value;
							bool flag5 = !_lastAdminState.TryGetValue(item, out value) || value;
							if (SetAdapterAdminState(item, enable: false, "禁用WiFi网卡", !_failedLogOnce.Contains(item)))
							{
								_failedLogOnce.Remove(item);
								if (flag5)
								{
									SimpleLogger.Info("已禁用WiFi网卡: " + item);
								}
								_lastAdminState[item] = false;
							}
							else
							{
								_failedLogOnce.Add(item);
								_lastAdminState[item] = true;
							}
						}
						else if (_keepEthernetEnabled && flag3 && !flag4)
						{
							bool value2;
							bool flag6 = !_lastAdminState.TryGetValue(item, out value2) || value2;
							if (SetAdapterAdminState(item, enable: true, "启用以太网", !_failedLogOnce.Contains(item)))
							{
								bool flag7 = _failedLogOnce.Remove(item);
								if (flag6 || flag7)
								{
									SimpleLogger.Info("已启用以太网: " + item);
								}
								_lastAdminState[item] = true;
							}
							else
							{
								_failedLogOnce.Add(item);
								_lastAdminState[item] = false;
							}
						}
						else
						{
							_failedLogOnce.Remove(item);
							_lastAdminState[item] = true;
						}
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("网络强制检查异常", ex);
			}
		}
		GatewayMonitor?.EnforceNoGateway();
	}

	public void EnsureEthernetEnabled()
	{
		if (!_keepEthernetEnabled)
		{
			return;
		}
		lock (_enforceLock)
		{
			try
			{
				foreach (var (text, adminState) in GetNetworkInterfaces())
				{
					if (!IsWifiInterface(text) && IsEthernetInterface(text) && !IsAdminEnabled(adminState))
					{
						SimpleLogger.Info("检测到以太网 [" + text + "] 处于禁用状态，正在尝试恢复...");
						if (SetAdapterAdminState(text, enable: true, "启用以太网", logOnFailure: true))
						{
							_failedLogOnce.Remove(text);
							SimpleLogger.Info("已启用以太网: " + text);
							_lastAdminState[text] = true;
						}
						else
						{
							_failedLogOnce.Add(text);
							_lastAdminState[text] = false;
						}
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("以太网恢复检查异常", ex);
			}
		}
	}

	private static bool IsWifiInterface(string name)
	{
		string text = name.ToLower();
		if (!text.Contains("wi-fi") && !text.Contains("wlan") && !text.Contains("wireless"))
		{
			return text.Contains("无线");
		}
		return true;
	}

	private static bool IsEthernetInterface(string name)
	{
		string text = name.ToLower();
		if (!text.Contains("以太网") && !text.Contains("ethernet") && !text.Contains("本地连接") && !text.Contains("local area connection") && !text.StartsWith("lan") && !text.EndsWith(" lan"))
		{
			return text == "lan";
		}
		return true;
	}

	private static bool IsAdminEnabled(string adminState)
	{
		if (!adminState.StartsWith("En", StringComparison.OrdinalIgnoreCase))
		{
			return adminState.Contains("启");
		}
		return true;
	}

	private static List<(string Name, string AdminState)> GetNetworkInterfaces()
	{
		List<(string, string)> list = new List<(string, string)>();
		string text = RunNetshWithOutput("interface show interface");
		if (string.IsNullOrEmpty(text))
		{
			return list;
		}
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (!string.IsNullOrEmpty(text2) && !text2.StartsWith("Admin") && !text2.StartsWith("---"))
			{
				string[] array2 = text2.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
				if (array2.Length >= 4)
				{
					string item = array2[0];
					string item2 = string.Join(" ", array2.Skip(3));
					list.Add((item2, item));
				}
			}
		}
		return list;
	}

	private static bool SetAdapterAdminState(string name, bool enable, string actionLabel, bool logOnFailure)
	{
		try
		{
			string text = (enable ? "enable" : "disable");
			if (RunNetsh("interface set interface \"" + name + "\" admin=" + text, out string detail))
			{
				return true;
			}
			if (logOnFailure)
			{
				SimpleLogger.Warn($"{actionLabel} [{name}] 失败: {(string.IsNullOrWhiteSpace(detail) ? "未知错误（可能需要管理员权限）" : detail)}");
			}
			return false;
		}
		catch (Exception ex)
		{
			if (logOnFailure)
			{
				SimpleLogger.Error(actionLabel + " [" + name + "] 异常", ex);
			}
			return false;
		}
	}

	private static bool RunNetsh(string arguments, out string detail)
	{
		detail = string.Empty;
		using Process process = Process.Start(new ProcessStartInfo
		{
			FileName = "netsh",
			Arguments = arguments,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		});
		if (process == null)
		{
			detail = "无法启动 netsh 进程";
			return false;
		}
		Task<string> task = process.StandardOutput.ReadToEndAsync();
		Task<string> task2 = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(5000))
		{
			try
			{
				process.Kill();
			}
			catch
			{
			}
			detail = "netsh 执行超时";
			return false;
		}
		if (process.ExitCode != 0)
		{
			string result = task.GetAwaiter().GetResult();
			string result2 = task2.GetAwaiter().GetResult();
			detail = ((!string.IsNullOrWhiteSpace(result2)) ? result2.Trim() : result.Trim());
			if (string.IsNullOrEmpty(detail))
			{
				detail = $"ExitCode={process.ExitCode}";
			}
			return false;
		}
		return true;
	}

	private static string RunNetshWithOutput(string arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo
		{
			FileName = "netsh",
			Arguments = arguments,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		});
		if (process == null)
		{
			return string.Empty;
		}
		string result = process.StandardOutput.ReadToEnd();
		process.WaitForExit(5000);
		return result;
	}

	public void Dispose()
	{
		Stop();
	}
}
