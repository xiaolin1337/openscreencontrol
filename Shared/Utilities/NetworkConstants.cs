namespace Shared.Utilities;

public static class NetworkConstants
{
	public const int DiscoveryPort = 52000;

	public const string DiscoveryMulticastAddress = "224.52.52.1";

	public const string LegacyDiscoveryMulticastAddress = "239.255.52.1";

	public const string ScreenBroadcastMulticastAddress = "225.42.42.1";

	public const int TeacherTcpPort = 52001;

	public const int HeartbeatIntervalMs = 3000;

	public const int HeartbeatTimeoutMs = 15000;

	public const int DiscoveryIntervalMs = 5000;

	public const int MaxMessageSize = 5242880;

	public const int TcpBufferSize = 8192;

	public const int CommandTimeoutMs = 10000;
}
