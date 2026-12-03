using System.Net;

namespace Shared.Utilities;

public class NetworkInterfaceInfo
{
	public string InterfaceId { get; set; } = string.Empty;

	public string InterfaceName { get; set; } = string.Empty;

	public string InterfaceType { get; set; } = string.Empty;

	public IPAddress Address { get; set; } = IPAddress.None;

	public IPAddress? Netmask { get; set; }

	public int PrefixLength { get; set; }

	public bool IsVirtual { get; set; }

	public bool HasGateway
	{
		get
		{
			if (GatewayAddress != null && !GatewayAddress.Equals(IPAddress.Any))
			{
				return !GatewayAddress.Equals(IPAddress.None);
			}
			return false;
		}
	}

	public IPAddress? GatewayAddress { get; set; }

	public bool MatchesTeacherSubnet { get; set; }

	public IPAddress? BroadcastAddress => NetworkHelper.GetSubnetBroadcastAddress(Address, Netmask);

	public string DisplayText
	{
		get
		{
			if (!IsVirtual)
			{
				if (!MatchesTeacherSubnet)
				{
					if (!HasGateway)
					{
						return $"{InterfaceName} ({InterfaceType}) - {Address}/{PrefixLength}";
					}
					return $"{InterfaceName} ({InterfaceType}) - {Address}/{PrefixLength} [主网卡: 网关 {GatewayAddress}]";
				}
				return $"{InterfaceName} ({InterfaceType}) - {Address}/{PrefixLength} [推荐: 匹配教师端网段]";
			}
			return $"[虚拟网卡] {InterfaceName} ({InterfaceType}) - {Address}/{PrefixLength}";
		}
	}

	public string ShortDisplayText
	{
		get
		{
			if (!IsVirtual)
			{
				if (!MatchesTeacherSubnet)
				{
					if (!HasGateway)
					{
						return $"{InterfaceName} - {Address}";
					}
					return $"{InterfaceName} - {Address} (含网关)";
				}
				return $"{InterfaceName} - {Address} (教师网段)";
			}
			return $"[虚拟] {InterfaceName} - {Address}";
		}
	}

	public override string ToString()
	{
		return DisplayText;
	}
}
