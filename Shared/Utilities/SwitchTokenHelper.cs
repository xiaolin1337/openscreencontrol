using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using VMProtect;

namespace Shared.Utilities;

public static class SwitchTokenHelper
{
	public const string ModeAuthorized = "authorized";

	public const string ModeEmergency = "emergency";

	private static readonly byte[] SecretSalt = Encoding.UTF8.GetBytes("SmartClassroom-SwitchToken-Salt-98e3b2f1");

	private static readonly ConcurrentDictionary<string, long> UsedNonces = new ConcurrentDictionary<string, long>();

	[BeginUltra]
	public static string GenerateSwitchToken(string mode)
	{
		string machineId = MachineFingerprintHelper.GetMachineId();
		long value = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		string value2 = Guid.NewGuid().ToString("N");
		string text = $"{value}|{mode}|{machineId}|{value2}";
		using HMACSHA256 hMACSHA = new HMACSHA256(DeriveKey(machineId));
		string text2 = Convert.ToHexString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(text)));
		string s = text + "|" + text2;
		return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
	}

	[BeginUltra]
	public static bool ValidateSwitchToken(string? token, out string mode, out string error)
	{
		mode = string.Empty;
		error = string.Empty;
		if (string.IsNullOrWhiteSpace(token))
		{
			error = "凭据为空";
			return false;
		}
		try
		{
			byte[] bytes = Convert.FromBase64String(token.Trim());
			string[] array = Encoding.UTF8.GetString(bytes).Split('|');
			if (array.Length != 5)
			{
				error = "凭据格式损坏";
				return false;
			}
			if (!long.TryParse(array[0], out var result))
			{
				error = "时间戳无效";
				return false;
			}
			string text = array[1];
			string text2 = array[2];
			string text3 = array[3];
			string s = array[4];
			if (text != "authorized" && text != "emergency")
			{
				error = "未知的运行模式";
				return false;
			}
			string machineId = MachineFingerprintHelper.GetMachineId();
			if (!string.Equals(text2, machineId, StringComparison.OrdinalIgnoreCase))
			{
				error = "凭据硬件指纹与本机不匹配";
				return false;
			}
			string s2 = $"{result}|{text}|{text2}|{text3}";
			using (HMACSHA256 hMACSHA = new HMACSHA256(DeriveKey(machineId)))
			{
				string s3 = Convert.ToHexString(hMACSHA.ComputeHash(Encoding.UTF8.GetBytes(s2)));
				if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(s3), Encoding.UTF8.GetBytes(s)))
				{
					error = "凭据数字签名验签失败";
					return false;
				}
			}
			long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			long num2 = num - result;
			if (num2 < -5 || num2 > 30)
			{
				error = $"凭据已过期（时差: {num2}s，允许窗口: 30s）";
				return false;
			}
			CleanExpiredNonces(num);
			if (UsedNonces.TryGetValue(text3, out var value))
			{
				if (value != result)
				{
					error = "凭据 Nonce 冲突，拒绝消费";
					return false;
				}
			}
			else
			{
				UsedNonces.TryAdd(text3, result);
			}
			mode = text;
			return true;
		}
		catch (Exception ex)
		{
			error = "凭据解析异常: " + ex.Message;
			return false;
		}
	}

	[BeginUltra]
	private static byte[] DeriveKey(string machineId)
	{
		using SHA256 sHA = SHA256.Create();
		byte[] bytes = Encoding.UTF8.GetBytes(machineId);
		byte[] array = new byte[bytes.Length + SecretSalt.Length];
		Buffer.BlockCopy(bytes, 0, array, 0, bytes.Length);
		Buffer.BlockCopy(SecretSalt, 0, array, bytes.Length, SecretSalt.Length);
		return sHA.ComputeHash(array);
	}

	private static void CleanExpiredNonces(long now)
	{
		if (UsedNonces.Count <= 100)
		{
			return;
		}
		foreach (KeyValuePair<string, long> usedNonce in UsedNonces)
		{
			if (now - usedNonce.Value > 60)
			{
				UsedNonces.TryRemove(usedNonce.Key, out var _);
			}
		}
	}
}
