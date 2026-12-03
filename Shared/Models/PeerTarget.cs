namespace Shared.Models;

public class PeerTarget
{
	public string ClientId { get; set; } = string.Empty;

	public string IpAddress { get; set; } = string.Empty;

	public int Port { get; set; }
}
