using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Shared.Models;
using Shared.Utilities;

namespace StudentAgent.Services;

public class PerformanceMonitorService : IDisposable
{
	private PerformanceCounter? _cpuCounter;

	private Process _currentProcess;

	public PerformanceMonitorService()
	{
		_currentProcess = Process.GetCurrentProcess();
		Task.Run(delegate
		{
			try
			{
				_cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
				_cpuCounter.NextValue();
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("初始化CPU计数器失败", ex);
			}
		});
	}

	public PerformanceReportMessage CollectPerformance(string studentName, string clientId)
	{
		double num = 0.0;
		try
		{
			num = _cpuCounter?.NextValue() ?? 0f;
		}
		catch
		{
		}
		double num2 = (double)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576.0;
		_currentProcess.Refresh();
		_ = (double)_currentProcess.WorkingSet64 / 1048576.0;
		double value = num2;
		double value2 = 0.0;
		try
		{
			value2 = (double)Process.GetProcesses().Sum(delegate(Process p)
			{
				try
				{
					return p.WorkingSet64;
				}
				catch
				{
					return 0L;
				}
			}) / 1048576.0;
		}
		catch
		{
		}
		return new PerformanceReportMessage
		{
			StudentName = studentName,
			ClientId = clientId,
			CpuUsage = Math.Round(num, 1),
			MemoryUsageMB = Math.Round(value2, 0),
			TotalMemoryMB = Math.Round(value, 0),
			IsLagging = (num > 80.0)
		};
	}

	public void Dispose()
	{
		_cpuCounter?.Dispose();
	}
}
