using System;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using VMProtect;

namespace Shared.Utilities;

public static class MachineFingerprintHelper
{
	private static string? _cachedMachineId;

	private static readonly object _lock = new object();

	[BeginVirtualization]
	public static string GetMachineId()
	{
		if (!string.IsNullOrEmpty(_cachedMachineId))
		{
			return _cachedMachineId;
		}
		lock (_lock)
		{
			if (!string.IsNullOrEmpty(_cachedMachineId))
			{
				return _cachedMachineId;
			}
			_cachedMachineId = ComputeMachineIdInternal();
			return _cachedMachineId;
		}
	}

	private static string QueryWmiPropertySafe(string query, string propName)
	{
		try
		{
			ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher(query);
			try
			{
				using ManagementObjectCollection.ManagementObjectEnumerator managementObjectEnumerator = managementObjectSearcher.Get().GetEnumerator();
				if (managementObjectEnumerator.MoveNext())
				{
					ManagementBaseObject current = managementObjectEnumerator.Current;
					ManagementBaseObject managementBaseObject = current;
					try
					{
						return current[propName]?.ToString()?.Trim() ?? "";
					}
					finally
					{
						((IDisposable)managementBaseObject)?.Dispose();
					}
				}
			}
			finally
			{
				((IDisposable)managementObjectSearcher)?.Dispose();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("WMI 查询 [" + query + "] 异常: " + ex.Message);
		}
		return "";
	}

	[BeginVirtualization]
	private static string ComputeMachineIdInternal()
	{
		try
		{
			string text = QueryWmiPropertySafe("SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber");
			string text2 = QueryWmiPropertySafe("SELECT ProcessorId FROM Win32_Processor", "ProcessorId");
			string text3 = QueryWmiPropertySafe("SELECT SerialNumber FROM Win32_BIOS", "SerialNumber");
			string text4 = text + text2 + text3;
			if (string.IsNullOrWhiteSpace(text4))
			{
				text4 = Environment.MachineName?.Trim() ?? "GENERIC_HOST";
			}
			string text5 = BitConverter.ToString(SHA256.HashData(Encoding.UTF8.GetBytes(text4)), 0, 8).Replace("-", "");
			return $"{text5.Substring(0, 4)}-{text5.Substring(4, 4)}-{text5.Substring(8, 4)}-{text5.Substring(12, 4)}";
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("计算硬件指纹异常，降级使用计算机名", ex);
			string s = Environment.MachineName?.Trim() ?? "GENERIC_HOST";
			string text6 = BitConverter.ToString(SHA256.HashData(Encoding.UTF8.GetBytes(s)), 0, 8).Replace("-", "");
			return $"{text6.Substring(0, 4)}-{text6.Substring(4, 4)}-{text6.Substring(8, 4)}-{text6.Substring(12, 4)}";
		}
	}
}
