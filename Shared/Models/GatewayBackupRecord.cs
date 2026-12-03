namespace Shared.Models;

public class GatewayBackupRecord
{
	public string IfaceName { get; set; } = string.Empty;

	public bool WasDhcp { get; set; }

	public string Ip { get; set; } = string.Empty;

	public string Mask { get; set; } = string.Empty;

	public string Gateway { get; set; } = string.Empty;
}
