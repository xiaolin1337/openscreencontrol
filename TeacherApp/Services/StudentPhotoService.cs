using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Shared.Utilities;

namespace TeacherApp.Services;

public class StudentPhotoService
{
	private readonly string _cacheDir;

	private readonly HttpClient _httpClient;

	private string _sessionCookie = string.Empty;

	public bool HasSession => !string.IsNullOrEmpty(_sessionCookie);

	public event Action? SessionExpired;

	public StudentPhotoService()
	{
		_cacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cache", "StudentPhotos");
		try
		{
			if (!Directory.Exists(_cacheDir))
			{
				Directory.CreateDirectory(_cacheDir);
			}
		}
		catch (Exception)
		{
		}
		HttpClientHandler httpClientHandler = new HttpClientHandler
		{
			UseCookies = false,
			AllowAutoRedirect = true,
			MaxAutomaticRedirections = 5
		};
		try
		{
			httpClientHandler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
		}
		catch
		{
		}
		try
		{
			httpClientHandler.UseProxy = false;
			httpClientHandler.Proxy = null;
		}
		catch
		{
		}
		try
		{
			httpClientHandler.SslProtocols = SslProtocols.Tls | SslProtocols.Tls11 | SslProtocols.Tls12;
		}
		catch
		{
		}
		try
		{
			httpClientHandler.CheckCertificateRevocationList = false;
		}
		catch
		{
		}
		httpClientHandler.ServerCertificateCustomValidationCallback = delegate(HttpRequestMessage request, X509Certificate2? cert, X509Chain? chain, SslPolicyErrors errors)
		{
			try
			{
				if ((request?.RequestUri?.Host ?? string.Empty).EndsWith("gzittc.com", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			catch
			{
			}
			return errors == SslPolicyErrors.None;
		};
		_httpClient = new HttpClient(httpClientHandler)
		{
			Timeout = TimeSpan.FromSeconds(20.0)
		};
	}

	public void UpdateSession(string cookie)
	{
		_sessionCookie = cookie ?? string.Empty;
		SimpleLogger.Info($"[头像服务] 已更新 Session Cookie，凭证长度: {_sessionCookie.Length}，含 JSESSIONID: {_sessionCookie.Contains("JSESSIONID")}");
	}

	public void ClearSession()
	{
		_sessionCookie = string.Empty;
	}

	public async Task<BitmapImage?> GetStudentPhotoAsync(string studentId)
	{
		if (string.IsNullOrEmpty(studentId))
		{
			SimpleLogger.Warn("[头像服务] 获取学生头像失败：传入的 studentId 为空。");
			return null;
		}
		string localPath = Path.Combine(_cacheDir, studentId + ".jpg");
		try
		{
			if (File.Exists(localPath))
			{
				if (IsImageFile(localPath))
				{
					SimpleLogger.Debug("[头像服务] 学生 " + studentId + " 存在本地缓存，直接加载：" + localPath);
					return LoadLocalImageNoLock(localPath);
				}
				SimpleLogger.Warn("[头像服务] 检测到无效的缓存文件（非图片），删除后重新下载：" + localPath);
				TryDeleteFile(localPath);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[头像服务] 加载本地头像缓存失败 (" + studentId + ")", ex);
		}
		if (!HasSession)
		{
			SimpleLogger.Warn("[头像服务] 本地无缓存且未获取到学工 Session 凭证，无法从网络下载学生 " + studentId + " 的头像。");
			return null;
		}
		try
		{
			long value = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			string text = $"https://zhxg.gzittc.com/xsxx3/manage/stuPhoto/index.do?getStudentPhoto=&studentKey={studentId}&photoType=oneCard&_t={value}";
			SimpleLogger.Debug("[头像服务] 开始从网络下载学生 " + studentId + " 的头像。URL: " + text);
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, text);
			request.Version = new Version(1, 1);
			request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
			request.Headers.TryAddWithoutValidation("Cookie", _sessionCookie);
			request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
			request.Headers.TryAddWithoutValidation("Referer", "https://zhxg.gzittc.com/zhxg/index.do");
			request.Headers.Accept.ParseAdd("image/avif,image/webp,image/apng,image/svg+xml,image/*,*/*;q=0.8");
			if (SimpleLogger.IsDebugEnabled)
			{
				StringBuilder stringBuilder = new StringBuilder();
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 1, stringBuilder2);
				handler.AppendLiteral("[头像服务] 下载照片请求头 (学生: ");
				handler.AppendFormatted(studentId);
				handler.AppendLiteral("):");
				stringBuilder3.AppendLine(ref handler);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
				handler.AppendLiteral("Request URL: ");
				handler.AppendFormatted(text);
				stringBuilder4.AppendLine(ref handler);
				foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder5 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
					handler.AppendFormatted(header.Key);
					handler.AppendLiteral(": ");
					handler.AppendFormatted(string.Join(", ", header.Value));
					stringBuilder5.AppendLine(ref handler);
				}
				if (request.Content != null)
				{
					foreach (KeyValuePair<string, IEnumerable<string>> header2 in request.Content.Headers)
					{
						stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder6 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
						handler.AppendFormatted(header2.Key);
						handler.AppendLiteral(": ");
						handler.AppendFormatted(string.Join(", ", header2.Value));
						stringBuilder6.AppendLine(ref handler);
					}
				}
				SimpleLogger.Debug(stringBuilder.ToString());
			}
			HttpResponseMessage response = await _httpClient.SendAsync(request);
			if (SimpleLogger.IsDebugEnabled)
			{
				StringBuilder stringBuilder7 = new StringBuilder();
				StringBuilder stringBuilder2 = stringBuilder7;
				StringBuilder stringBuilder8 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 1, stringBuilder2);
				handler.AppendLiteral("[头像服务] 下载照片响应头 (学生: ");
				handler.AppendFormatted(studentId);
				handler.AppendLiteral("):");
				stringBuilder8.AppendLine(ref handler);
				stringBuilder2 = stringBuilder7;
				StringBuilder stringBuilder9 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 2, stringBuilder2);
				handler.AppendLiteral("Status Code: ");
				handler.AppendFormatted((int)response.StatusCode);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(response.StatusCode);
				stringBuilder9.AppendLine(ref handler);
				foreach (KeyValuePair<string, IEnumerable<string>> header3 in response.Headers)
				{
					stringBuilder2 = stringBuilder7;
					StringBuilder stringBuilder10 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
					handler.AppendFormatted(header3.Key);
					handler.AppendLiteral(": ");
					handler.AppendFormatted(string.Join(", ", header3.Value));
					stringBuilder10.AppendLine(ref handler);
				}
				if (response.Content != null)
				{
					foreach (KeyValuePair<string, IEnumerable<string>> header4 in response.Content.Headers)
					{
						stringBuilder2 = stringBuilder7;
						StringBuilder stringBuilder11 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
						handler.AppendFormatted(header4.Key);
						handler.AppendLiteral(": ");
						handler.AppendFormatted(string.Join(", ", header4.Value));
						stringBuilder11.AppendLine(ref handler);
					}
				}
				SimpleLogger.Debug(stringBuilder7.ToString());
			}
			SimpleLogger.Debug($"[头像服务] 下载响应状态码: {response.StatusCode} (学生: {studentId})");
			if (!response.IsSuccessStatusCode)
			{
				SimpleLogger.Warn($"[头像服务] 下载失败，HTTP 状态码: {response.StatusCode} (学生: {studentId})");
				return null;
			}
			byte[] array = await response.Content.ReadAsByteArrayAsync();
			string text2 = response.Content.Headers.ContentType?.MediaType;
			if (LooksLikeImage(array, text2))
			{
				SimpleLogger.Debug($"[头像服务] 成功下载学生 {studentId} 的头像，长度: {array.Length} 字节，类型: {text2}。写入本地缓存。");
				await File.WriteAllBytesAsync(localPath, array);
				return LoadLocalImageNoLock(localPath);
			}
			string value2 = SafePreview(array);
			SimpleLogger.Warn($"[头像服务] 返回内容不是图片（学生: {studentId}，类型: {text2}，长度: {((array != null) ? array.Length : 0)}）。判定为会话失效。内容预览: {value2}");
			if (LooksLikeSessionTimeout(array))
			{
				ClearSession();
				try
				{
					this.SessionExpired?.Invoke();
				}
				catch
				{
				}
			}
			return null;
		}
		catch (TaskCanceledException ex2)
		{
			SimpleLogger.Error($"[头像服务] 下载学生 {studentId} 头像超时（{_httpClient.Timeout.TotalSeconds:0}秒）。" + "浏览器能访问但本程序超时，通常是系统代理、证书吊销检查或 HTTP/2 协商导致的连接挂起，本次已禁用代理、放行内网证书并强制 HTTP/1.1；若仍超时请检查机器是否启用了需认证的代理。", ex2);
		}
		catch (HttpRequestException ex3)
		{
			SimpleLogger.Error("[头像服务] 下载学生 " + studentId + " 头像网络异常（可能是 TLS 握手或 DNS 问题）。", ex3);
		}
		catch (Exception ex4)
		{
			SimpleLogger.Error("[头像服务] 从网络下载学生头像异常 (" + studentId + ")", ex4);
		}
		return null;
	}

	private static bool IsImageFile(string path)
	{
		try
		{
			byte[] array = new byte[16];
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				if (fileStream.Read(array, 0, array.Length) < 4)
				{
					return false;
				}
			}
			return LooksLikeImage(array, null);
		}
		catch
		{
			return false;
		}
	}

	private static bool LooksLikeImage(byte[]? bytes, string? contentType)
	{
		if (bytes == null || bytes.Length < 4)
		{
			return false;
		}
		if (!string.IsNullOrEmpty(contentType))
		{
			string text = contentType.ToLowerInvariant();
			if (text.Contains("html") || text.Contains("json") || text.StartsWith("text/"))
			{
				return false;
			}
		}
		if (bytes[0] == byte.MaxValue && bytes[1] == 216 && bytes[2] == byte.MaxValue)
		{
			return true;
		}
		if (bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71)
		{
			return true;
		}
		if (bytes[0] == 71 && bytes[1] == 73 && bytes[2] == 70)
		{
			return true;
		}
		if (bytes[0] == 66 && bytes[1] == 77)
		{
			return true;
		}
		if (bytes.Length >= 12 && bytes[0] == 82 && bytes[1] == 73 && bytes[2] == 70 && bytes[3] == 70 && bytes[8] == 87 && bytes[9] == 69 && bytes[10] == 66 && bytes[11] == 80)
		{
			return true;
		}
		return false;
	}

	private static bool LooksLikeSessionTimeout(byte[]? bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return true;
		}
		try
		{
			string text = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
			return text.Contains("登录超时") || text.Contains("重新登录") || text.Contains("NHWarmingException") || text.Contains("getUserId") || text.Contains("系统发生异常") || text.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		catch
		{
			return false;
		}
	}

	private static string SafePreview(byte[]? bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return "(空)";
		}
		try
		{
			return Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 200)).Replace("\r", " ").Replace("\n", " ");
		}
		catch
		{
			return "(二进制)";
		}
	}

	private static void TryDeleteFile(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	private BitmapImage LoadLocalImageNoLock(string path)
	{
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		using (FileStream streamSource = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			bitmapImage.StreamSource = streamSource;
			bitmapImage.EndInit();
		}
		bitmapImage.Freeze();
		return bitmapImage;
	}
}
