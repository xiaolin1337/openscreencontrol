using Shared.Enums;

namespace Shared.Models;

public class PerformanceReportMessage : BaseMessage
{
	public string StudentName { get; set; } = string.Empty;

	public double CpuUsage { get; set; }

	public double MemoryUsageMB { get; set; }

	public double TotalMemoryMB { get; set; }

	public double NetworkLatencyMs { get; set; }

	public int PacketLossPercent { get; set; }

	public bool IsLagging { get; set; }

	public string ActiveProcesses { get; set; } = string.Empty;

	public PerformanceReportMessage()
	{
		base.Type = CommandType.PerformanceReport;
	}
}
