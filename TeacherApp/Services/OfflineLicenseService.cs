using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using VMProtect;

namespace TeacherApp.Services;

public static class OfflineLicenseService
{
	public const string LicensePrefix = "SC-LIC1.";

	private const string PublicKeyPem = "-----BEGIN PUBLIC KEY-----\r\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAwgwbrXj01RsiLtBKdL5/\r\nxdH+DV387bm/kSzY4045oFgU/9THOBf5pz6VmunEXiAtZu5tksw4JeLM1XuvE5Xs\r\nsmWz2VVULL/RYuOieIC5378mrK82BSb+LVvm1SK2yhMPEgmqD2lgQjpPfmNk2AtD\r\n1HLDSexRPk02syF0MrUgDT5BnIUga8ExycnXQIbkmJGUwXyCqjgZxr+d+FoMnMVH\r\nru/sm1atvr66Aq30KSKdI0wavsNSEQsgZIRRx6Le7wGW/8anjUibjMLv+VYSTUtF\r\nYT97Hc7+/igZ6oKATt3CsDPZeOmbY8o+Viu7FMcBisZl0RDbD8oQ+BztiBqedfHx\r\n8QIDAQAB\r\n-----END PUBLIC KEY-----";

	public static bool IsOfflineLicenseFormat(string? code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return false;
		}
		return code.Trim().StartsWith("SC-LIC1.", StringComparison.OrdinalIgnoreCase);
	}

	[BeginUltra]
	public static (bool isValid, string error, OfflineLicensePayload? payload) VerifyLicense(string licenseCode, string currentMachineId)
	{
		if (string.IsNullOrWhiteSpace(licenseCode))
		{
			return (isValid: false, error: "授权码不能为空", payload: null);
		}
		string text = licenseCode.Trim();
		if (!text.StartsWith("SC-LIC1.", StringComparison.OrdinalIgnoreCase))
		{
			return (isValid: false, error: "非离线专属授权码格式", payload: null);
		}
		string[] array = text.Split('.');
		if (array.Length != 3)
		{
			return (isValid: false, error: "授权码数据格式不完整", payload: null);
		}
		byte[] array2;
		byte[] signature;
		try
		{
			array2 = DecodeBase64Url(array[1]);
			signature = DecodeBase64Url(array[2]);
		}
		catch (Exception ex)
		{
			return (isValid: false, error: "授权码解码失败: " + ex.Message, payload: null);
		}
		try
		{
			using RSA rSA = RSA.Create();
			rSA.ImportFromPem("-----BEGIN PUBLIC KEY-----\r\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAwgwbrXj01RsiLtBKdL5/\r\nxdH+DV387bm/kSzY4045oFgU/9THOBf5pz6VmunEXiAtZu5tksw4JeLM1XuvE5Xs\r\nsmWz2VVULL/RYuOieIC5378mrK82BSb+LVvm1SK2yhMPEgmqD2lgQjpPfmNk2AtD\r\n1HLDSexRPk02syF0MrUgDT5BnIUga8ExycnXQIbkmJGUwXyCqjgZxr+d+FoMnMVH\r\nru/sm1atvr66Aq30KSKdI0wavsNSEQsgZIRRx6Le7wGW/8anjUibjMLv+VYSTUtF\r\nYT97Hc7+/igZ6oKATt3CsDPZeOmbY8o+Viu7FMcBisZl0RDbD8oQ+BztiBqedfHx\r\n8QIDAQAB\r\n-----END PUBLIC KEY-----");
			if (!rSA.VerifyData(array2, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
			{
				return (isValid: false, error: "授权码数字签名无效（可能已被篡改或复制不完整）", payload: null);
			}
		}
		catch (Exception ex2)
		{
			return (isValid: false, error: "验签引擎异常: " + ex2.Message, payload: null);
		}
		OfflineLicensePayload offlineLicensePayload;
		try
		{
			offlineLicensePayload = JsonConvert.DeserializeObject<OfflineLicensePayload>(Encoding.UTF8.GetString(array2));
			if (offlineLicensePayload == null)
			{
				return (isValid: false, error: "无法解析授权载荷内容", payload: null);
			}
		}
		catch (Exception ex3)
		{
			return (isValid: false, error: "解析授权载荷失败: " + ex3.Message, payload: null);
		}
		string text2 = (offlineLicensePayload.Mid ?? string.Empty).Trim().ToUpperInvariant();
		string text3 = (currentMachineId ?? string.Empty).Trim().ToUpperInvariant();
		if (!string.Equals(text2, text3, StringComparison.OrdinalIgnoreCase))
		{
			return (isValid: false, error: "授权码与本机硬件不匹配！\n授权目标机器: " + text2 + "\n当前本机硬件: " + text3, payload: offlineLicensePayload);
		}
		if (!string.IsNullOrWhiteSpace(offlineLicensePayload.Exp) && DateTime.TryParse(offlineLicensePayload.Exp, null, DateTimeStyles.RoundtripKind, out var result) && DateTime.UtcNow > result.ToUniversalTime())
		{
			return (isValid: false, error: $"该授权码已于 {result.ToLocalTime():yyyy-MM-dd HH:mm} 过期", payload: offlineLicensePayload);
		}
		return (isValid: true, error: string.Empty, payload: offlineLicensePayload);
	}

	[BeginMutation]
	private static byte[] DecodeBase64Url(string input)
	{
		string text = input.Replace('-', '+').Replace('_', '/');
		switch (text.Length % 4)
		{
		case 2:
			text += "==";
			break;
		case 3:
			text += "=";
			break;
		}
		return Convert.FromBase64String(text);
	}
}
