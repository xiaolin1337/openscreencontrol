using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Shared.Utilities;

public static class ArpHelper
{
	[DllImport("iphlpapi.dll", ExactSpelling = true)]
	private static extern int SendARP(int destIp, int srcIp, byte[] macAddr, ref uint physicalAddrLen);

	public static string? GetMacFromIp(string ipAddress)
	{
		if (string.IsNullOrWhiteSpace(ipAddress))
		{
			return null;
		}
		if (!IPAddress.TryParse(ipAddress.Trim(), out IPAddress address) || address.AddressFamily != AddressFamily.InterNetwork)
		{
			return null;
		}
		try
		{
			int destIp = BitConverter.ToInt32(address.GetAddressBytes(), 0);
			byte[] array = new byte[6];
			uint physicalAddrLen = (uint)array.Length;
			if (SendARP(destIp, 0, array, ref physicalAddrLen) == 0 && physicalAddrLen == 6)
			{
				return BitConverter.ToString(array, 0, 6).ToUpperInvariant();
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("ARP 探测失败 IP=" + ipAddress + ": " + ex.Message);
		}
		return null;
	}

	public static string? NormalizeMac(string? rawMac)
	{
		if (string.IsNullOrWhiteSpace(rawMac))
		{
			return null;
		}
		string text = Regex.Replace(rawMac.Trim(), "[^0-9A-Fa-f]", "").ToUpperInvariant();
		if (text.Length != 12)
		{
			return null;
		}
		return $"{text.Substring(0, 2)}-{text.Substring(2, 2)}-{text.Substring(4, 2)}-{text.Substring(6, 2)}-{text.Substring(8, 2)}-{text.Substring(10, 2)}";
	}
}
