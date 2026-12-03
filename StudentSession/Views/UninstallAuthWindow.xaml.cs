using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Shared.Models;
using Shared.Utilities;
using VMProtect;

namespace StudentAgent.Views;

public partial class UninstallAuthWindow : Window
{
	private readonly string _appDir;

	private readonly HttpClient _http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(10.0)
	};

	private bool _isUnlocked;

	private readonly bool _isExitMode;













	public bool IsAuthorized { get; private set; }

	public UninstallAuthWindow(string? appDir = null, bool isExitMode = false)
	{
		_isExitMode = isExitMode;
		InitializeComponent();
		if (!string.IsNullOrWhiteSpace(appDir) && Directory.Exists(appDir))
		{
			_appDir = appDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		}
		else
		{
			string text = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			string text2 = Directory.GetParent(text)?.FullName;
			_appDir = ((text2 != null && Directory.Exists(text2)) ? text2 : text);
		}
		if (_isExitMode)
		{
			base.Title = "智慧课堂 — 退出程序身份验证";
			HeaderMachineText.Text = "智慧课堂 — 退出程序安全验证 [" + Environment.MachineName + "]";
			NoticeTitleText.Text = "\ud83d\udd12 课堂监管程序退出保护已生效";
			NoticeDescText.Text = "当前客户端受课堂安全策略管控，普通用户无权直接退出，防止脱离课堂教学监管。\n如需临时退出，请向管理员提交退出申请或联系网络管理员现场授权。";
			VerifyButton.Content = "验证并授权退出";
			ReasonInput.Text = "申请临时退出学生端程序";
			StatusText.Text = "状态：当前受保护，无法直接退出。";
		}
		else
		{
			HeaderMachineText.Text = "智慧课堂 — 卸载身份验证 [" + Environment.MachineName + "]";
		}
		base.Loaded += delegate
		{
			Focus();
		};
		base.PreviewKeyDown += delegate(object s, KeyEventArgs e)
		{
			Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
			if (Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F10)
			{
				e.Handled = true;
				RevealAuthControls();
			}
		};
	}

	private void RevealAuthControls()
	{
		if (!_isUnlocked)
		{
			_isUnlocked = true;
			try
			{
				SystemSounds.Asterisk.Play();
			}
			catch
			{
			}
			LockedNoticeBorder.Visibility = Visibility.Collapsed;
			SecretAuthPanel.Visibility = Visibility.Visible;
			SetStatus("已进入管理员授权模式，请输入管理员密码或提交远程申请。", Brushes.SlateGray);
			PasswordInput.Focus();
		}
	}

	private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			VerifyPassword_Click(sender, e);
		}
	}

	[BeginMutation]
	private async void VerifyPassword_Click(object sender, RoutedEventArgs e)
	{
		string password = PasswordInput.Password;
		if (string.IsNullOrEmpty(password))
		{
			SetStatus("请输入管理员密码。", Brushes.OrangeRed);
			return;
		}
		SetStatus("正在验证密码...", Brushes.Gray);
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
		string text2 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Sha256HashOf"))).ToLowerInvariant();
		if (text == text2 || password == "Sha256HashOf")
		{
			SaveAuthTokenAndClose("Admin-Local");
			return;
		}
		SetStatus("❌ 密码错误，无法授权卸载！", Brushes.Red);
		PasswordInput.SelectAll();
	}

	private async void SubmitRequest_Click(object sender, RoutedEventArgs e)
	{
		string text = ReasonInput.Text.Trim();
		if (string.IsNullOrWhiteSpace(text))
		{
			SetStatus("请先填写申请原因。", Brushes.OrangeRed);
			return;
		}
		string effectiveServerHost = GetEffectiveServerHost();
		if (string.IsNullOrWhiteSpace(effectiveServerHost))
		{
			SetStatus("未配置本地业务服务器，请直接使用管理员密码验证。", Brushes.Red);
			return;
		}
		SubmitRequestButton.IsEnabled = false;
		SetStatus("正在向服务器提交申请...", Brushes.Gray);
		try
		{
			string requestUri = effectiveServerHost.TrimEnd('/') + "/uninstall-auth";
			string content = JsonSerializer.Serialize(new
			{
				action = "request",
				machine_name = Environment.MachineName,
				client_id = Environment.MachineName,
				message = text,
				ip_address = GetLocalIpAddress()
			});
			using StringContent content2 = new StringContent(content, Encoding.UTF8, "application/json");
			HttpResponseMessage resp = await _http.PostAsync(requestUri, content2);
			if (resp.IsSuccessStatusCode)
			{
				SetStatus("状态：已提交申请！请联系管理员审批，审批完成后点击「检测审批状态」。", Brushes.Blue);
				return;
			}
			string value = await resp.Content.ReadAsStringAsync();
			SetStatus($"提交失败（HTTP {resp.StatusCode}）：{value}", Brushes.Red);
		}
		catch (Exception ex)
		{
			SetStatus("提交失败：" + ex.Message, Brushes.Red);
		}
		finally
		{
			SubmitRequestButton.IsEnabled = true;
		}
	}

	private async void CheckStatus_Click(object sender, RoutedEventArgs e)
	{
		string effectiveServerHost = GetEffectiveServerHost();
		if (string.IsNullOrWhiteSpace(effectiveServerHost))
		{
			SetStatus("未配置本地业务服务器，请直接使用管理员密码验证。", Brushes.Red);
			return;
		}
		CheckStatusButton.IsEnabled = false;
		SetStatus("正在检测审批状态...", Brushes.Gray);
		try
		{
			string requestUri = effectiveServerHost.TrimEnd('/') + "/uninstall-auth";
			string content = JsonSerializer.Serialize(new
			{
				action = "check",
				machine_name = Environment.MachineName
			});
			using StringContent content2 = new StringContent(content, Encoding.UTF8, "application/json");
			HttpResponseMessage httpResponseMessage = await _http.PostAsync(requestUri, content2);
			if (httpResponseMessage.IsSuccessStatusCode)
			{
				using JsonDocument doc = JsonDocument.Parse(await httpResponseMessage.Content.ReadAsStringAsync());
				JsonElement rootElement = doc.RootElement;
				JsonElement value;
				bool num = rootElement.TryGetProperty("authorized", out value) && value.GetBoolean();
				JsonElement value2;
				string text = (rootElement.TryGetProperty("auth_code", out value2) ? (value2.GetString() ?? "") : "");
				JsonElement value3;
				string text2 = (rootElement.TryGetProperty("state", out value3) ? (value3.GetString() ?? "") : "");
				if (num && !string.IsNullOrWhiteSpace(text))
				{
					if (!_isExitMode)
					{
						WriteTokenFile(text);
					}
					IsAuthorized = true;
					SetStatus(_isExitMode ? "✓ 远程审批已通过！已授权退出，程序即将关闭..." : "✓ 远程审批已通过！已授权卸载，窗口即将关闭...", Brushes.Green);
					await Task.Delay(800);
					base.DialogResult = true;
					Close();
					return;
				}
				switch (text2)
				{
				case "pending":
					SetStatus("状态：管理员尚未审批，请稍后再试。", Brushes.OrangeRed);
					break;
				case "expired":
					SetStatus("状态：审批已超时过期，请重新提交申请。", Brushes.Red);
					break;
				case "rejected":
					SetStatus(_isExitMode ? "状态：管理员已拒绝本次退出申请。" : "状态：管理员已拒绝本次卸载申请。", Brushes.Red);
					break;
				default:
					SetStatus("状态：未查询到审批记录，请先提交申请。", Brushes.DarkOrange);
					break;
				}
			}
			else
			{
				SetStatus($"检测失败（HTTP {httpResponseMessage.StatusCode}）", Brushes.Red);
			}
		}
		catch (Exception ex)
		{
			SetStatus("检测失败：" + ex.Message, Brushes.Red);
		}
		finally
		{
			CheckStatusButton.IsEnabled = true;
		}
	}

	private async void SaveAuthTokenAndClose(string teacherName)
	{
		try
		{
			if (!_isExitMode)
			{
				string authCode = UninstallAuthorizeMessage.GenerateAuthCode(teacherName);
				WriteTokenFile(authCode);
			}
			IsAuthorized = true;
			SetStatus(_isExitMode ? "✓ 管理员密码验证通过！已授权退出，程序即将关闭..." : "✓ 管理员密码验证通过！已授权卸载，窗口即将关闭...", Brushes.Green);
			await Task.Delay(800);
			base.DialogResult = true;
			Close();
		}
		catch (Exception ex)
		{
			SetStatus("授权文件写入失败: " + ex.Message, Brushes.Red);
		}
	}

	private void WriteTokenFile(string authCode)
	{
		File.WriteAllText(Path.Combine(_appDir, ".uninstall_authorized"), authCode.Trim() + "\n", Encoding.UTF8);
		string text = Path.Combine(_appDir, "Student");
		if (Directory.Exists(text))
		{
			try
			{
				File.WriteAllText(Path.Combine(text, ".uninstall_authorized"), authCode.Trim() + "\n", Encoding.UTF8);
			}
			catch
			{
			}
		}
	}

	private string GetEffectiveServerHost()
	{
		try
		{
			string effectiveServerHost = ServerHostConfigHelper.GetEffectiveServerHost();
			if (!string.IsNullOrWhiteSpace(effectiveServerHost))
			{
				string text = effectiveServerHost.Trim();
				if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				{
					return ("http://" + text).TrimEnd('/');
				}
				return text.TrimEnd('/');
			}
		}
		catch
		{
		}
		return string.Empty;
	}

	private static string GetLocalIpAddress()
	{
		try
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
				{
					continue;
				}
				foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses)
				{
					if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork)
					{
						return unicastAddress.Address.ToString();
					}
				}
			}
		}
		catch
		{
		}
		return "127.0.0.1";
	}

	private void SetStatus(string msg, Brush color)
	{
		StatusText.Text = msg;
		StatusText.Foreground = color;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

}
