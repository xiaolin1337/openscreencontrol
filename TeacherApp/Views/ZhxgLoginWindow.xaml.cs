using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Navigation;
using Shared.Utilities;

namespace TeacherApp.Views;

public partial class ZhxgLoginWindow : Window
{
	private const int INTERNET_COOKIE_HTTPONLY = 8192;

	private const string ZhxgCanonicalUrl = "https://zhxg.gzittc.com/zhxg/index.do";

	private const string CasLoginUrl = "https://cas.gzittc.com/lyuapServer/login?service=http%3A%2F%2Fzhxg.gzittc.com%2Fzhxg%2Findex.do";

	private bool _captured;





	public string SessionCookie { get; private set; } = string.Empty;

	[DllImport("wininet.dll", CharSet = CharSet.Auto, SetLastError = true)]
	private static extern bool InternetGetCookieEx(string pchURL, string pchCookieName, StringBuilder pchCookieData, ref uint pcchCookieData, int dwFlags, nint lpReserved);

	public ZhxgLoginWindow()
	{
		InitializeComponent();
		SuppressCookieCaching();
		Browser.Navigating += Browser_Navigating;
		Browser.Navigate("https://cas.gzittc.com/lyuapServer/login?service=http%3A%2F%2Fzhxg.gzittc.com%2Fzhxg%2Findex.do");
		LoadingOverlay.Visibility = Visibility.Visible;
	}

	private void Browser_Navigating(object sender, NavigatingCancelEventArgs e)
	{
		SetSilent(Browser, silent: true);
		string text = e.Uri?.ToString() ?? "";
		SimpleLogger.Debug("[学工登录] 浏览器正在导航: " + text);
	}

	private void Browser_Navigated(object sender, NavigationEventArgs e)
	{
		LoadingOverlay.Visibility = Visibility.Collapsed;
		SetSilent(Browser, silent: true);
		InjectDisableAlertScript();
		string text = e.Uri?.ToString() ?? "";
		SimpleLogger.Debug("[学工登录] 浏览器已导航到: " + text);
	}

	private void Browser_LoadCompleted(object sender, NavigationEventArgs e)
	{
		LoadingOverlay.Visibility = Visibility.Collapsed;
		InjectDisableAlertScript();
		string text = e.Uri?.ToString() ?? "";
		SimpleLogger.Debug("[学工登录] 页面加载完成: " + text);
		if (_captured || !text.Contains("zhxg.gzittc.com"))
		{
			return;
		}
		if (text.IndexOf("ticket=", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			SimpleLogger.Debug("[学工登录] 当前为 CAS ticket 校验中转页，等待授权完成后的干净页面再抓取 Cookie。");
		}
		else
		{
			if (!text.Contains("/zhxg/index.do") && !text.Contains("/main") && !text.Contains("/stuPhoto") && !text.Contains("/xsxx"))
			{
				return;
			}
			string cookie = GetCookie("https://zhxg.gzittc.com/zhxg/index.do");
			SimpleLogger.Debug($"[学工登录] 在授权页 {text} 读取 Cookie，长度: {cookie?.Length ?? 0}，含 JSESSIONID: {cookie?.Contains("JSESSIONID") ?? false}");
			if (string.IsNullOrEmpty(cookie) || !cookie.Contains("JSESSIONID"))
			{
				return;
			}
			_captured = true;
			SessionCookie = cookie;
			SimpleLogger.Info("[学工登录] 成功拦截到授权后的 JSESSIONID，自动关闭窗口并导入凭证。");
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				try
				{
					base.DialogResult = true;
				}
				catch
				{
				}
				Close();
			});
		}
	}

	private void Import_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			string cookie = GetCookie("https://zhxg.gzittc.com/zhxg/index.do");
			SimpleLogger.Info($"[学工登录] 手动导入。读取 Cookie 长度: {cookie?.Length ?? 0}，是否含 JSESSIONID: {cookie?.Contains("JSESSIONID") ?? false}");
			if (string.IsNullOrEmpty(cookie) || !cookie.Contains("JSESSIONID"))
			{
				MessageBox.Show("未检测到登录成功的 Session 凭证 (JSESSIONID)。请确保已在下方网页中完成登录，并已跳转回学工系统首页后再点击导入。", "提示", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
			_captured = true;
			SessionCookie = cookie;
			base.DialogResult = true;
			Close();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[学工登录] 手动导入失败", ex);
			MessageBox.Show("提取登录凭证失败: " + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
		Close();
	}

	private void SetSilent(WebBrowser browser, bool silent)
	{
		if (browser == null)
		{
			return;
		}
		try
		{
			object obj = browser.GetType().InvokeMember("ActiveXInstance", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.GetProperty, null, browser, new object[0]);
			obj?.GetType().InvokeMember("Silent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.SetProperty, null, obj, new object[1] { silent });
		}
		catch
		{
		}
	}

	private static string GetCookie(string url)
	{
		uint pcchCookieData = 4096u;
		StringBuilder stringBuilder = new StringBuilder((int)pcchCookieData);
		if (!InternetGetCookieEx(url, null, stringBuilder, ref pcchCookieData, 8192, IntPtr.Zero))
		{
			if (pcchCookieData == 0)
			{
				return string.Empty;
			}
			stringBuilder = new StringBuilder((int)pcchCookieData);
			if (!InternetGetCookieEx(url, null, stringBuilder, ref pcchCookieData, 8192, IntPtr.Zero))
			{
				return string.Empty;
			}
		}
		return stringBuilder.ToString();
	}

	private static void SuppressCookieCaching()
	{
	}

	private void InjectDisableAlertScript()
	{
		string text = "\nwindow.alert = function() { };\nwindow.confirm = function() { return true; };\n(function() {\n    try {\n        var inputs = document.getElementsByTagName('input');\n        for (var i = 0; i < inputs.length; i++) {\n            if (inputs[i].type === 'password' || inputs[i].type === 'text') {\n                inputs[i].setAttribute('autocomplete', 'new-password');\n            }\n        }\n        var forms = document.getElementsByTagName('form');\n        for (var j = 0; j < forms.length; j++) {\n            forms[j].setAttribute('autocomplete', 'off');\n        }\n    } catch(e) {}\n})();";
		try
		{
			dynamic document = Browser.Document;
			if (document != null)
			{
				dynamic val = document.parentWindow;
				if (val != null)
				{
					val.execScript(text, "javascript");
				}
			}
		}
		catch
		{
			try
			{
				dynamic document2 = Browser.Document;
				if (document2 != null)
				{
					dynamic val2 = document2.getElementsByTagName("head")[0];
					dynamic val3 = document2.createElement("script");
					val3.text = text;
					val2.appendChild(val3);
				}
			}
			catch
			{
			}
		}
	}

}
