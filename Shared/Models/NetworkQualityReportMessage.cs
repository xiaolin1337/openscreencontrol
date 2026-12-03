using Shared.Enums;

namespace Shared.Models;

public class NetworkQualityReportMessage : BaseMessage
{
	public double LatencyMs { get; set; }

	public int PacketLossPercent { get; set; }

	public double BandwidthMbps { get; set; }

	public NetworkQualityReportMessage()
	{
		base.Type = CommandType.NetworkQualityReport;
	}
}
