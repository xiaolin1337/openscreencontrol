using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Shared.Enums;
using VMProtect;

namespace Shared.Models;

public class UninstallAuthorizeMessage : BaseMessage
{
	private const string HmacSecret = "SC-Uninstall-Auth-2026!";

	public string TeacherName { get; set; } = string.Empty;

	public int ValidMinutes { get; set; } = 30;

	public string AuthCode { get; set; } = string.Empty;

	public UninstallAuthorizeMessage()
	{
		base.Type = CommandType.UninstallAuthorize;
	}

	[BeginUltra]
	public static string GenerateAuthCode(string teacherName, int validMinutes = 30)
	{
		long value = DateTimeOffset.UtcNow.AddMinutes(validMinutes).ToUnixTimeSeconds();
		string text = $"{teacherName}|{value}";
		using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes("SC-Uninstall-Auth-2026!"));
		string text2 = BitConverter.ToString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").Substring(0, 16);
		return Convert.ToBase64String(Encoding.UTF8.GetBytes(text + "|" + text2));
	}

	[BeginUltra]
	public static bool VerifyAuthCode(string authCode)
	{
		try
		{
			string[] array = Encoding.UTF8.GetString(Convert.FromBase64String(authCode.Trim())).Split('|');
			if (array.Length != 3)
			{
				return false;
			}
			string text = array[0];
			string text2 = array[1];
			string a = array[2];
			if (!long.TryParse(text2, out var result))
			{
				return false;
			}
			string s = text + "|" + text2;
			using HMACSHA256 hMACSHA = new HMACSHA256(Encoding.UTF8.GetBytes("SC-Uninstall-Auth-2026!"));
			string b = BitConverter.ToString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 16);
			if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			return DateTimeOffset.UtcNow.ToUnixTimeSeconds() < result;
		}
		catch
		{
			return false;
		}
	}

	[BeginVirtualization]
	public static bool VerifyAuthCodeFile(string filePath)
	{
		try
		{
			if (!File.Exists(filePath))
			{
				return false;
			}
			string text = File.ReadLines(filePath).FirstOrDefault()?.Trim();
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			return VerifyAuthCode(text);
		}
		catch
		{
			return false;
		}
	}
}
