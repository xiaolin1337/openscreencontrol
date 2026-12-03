using Shared.Enums;

namespace Shared.Models;

public class StatusReportMessage : BaseMessage
{
	public ClientStatus Status { get; set; }

	public string ForegroundWindow { get; set; } = string.Empty;

	public string MachineName { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public StatusReportMessage()
	{
		base.Type = CommandType.StatusReport;
	}
}
