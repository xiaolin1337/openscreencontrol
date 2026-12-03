using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Shared.Utilities;
using TeacherApp.Models;
using TeacherApp.Services;
using TeacherApp.ViewModels;
using TeacherApp.Views;

namespace TeacherApp;

public partial class App : Application
{
	private static Mutex? _mutex;

	private static bool _switchTokenVerified;

	private static string _switchTokenMode = "";


	public static bool IsEmergencySession { get; private set; }

	protected override void OnStartup(StartupEventArgs e)
	{
		InitializeWebBrowserEnvironment();
		if (!IsAuthorizedToRun(e.Args))
		{
			MessageBox.Show("当前电脑为学生机。\n\n为保障课堂教学秩序，学生机禁止直接启动教师端。\n如需在当前机器使用教师端，请在联系管理员", "智慧课堂 — 权限拦截", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			Shutdown();
			return;
		}
		int num = Array.FindIndex(e.Args, (string a) => string.Equals(a, "--report-node", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--register-node", StringComparison.OrdinalIgnoreCase));
		if (num >= 0)
		{
			string roomName = ((num + 1 < e.Args.Length) ? e.Args[num + 1] : "");
			TeacherConfig cfg = TeacherConfig.Load();
			(bool, bool, string) result = Task.Run(() => LicenseService.ReportTeacherNodeAsync(cfg, roomName)).GetAwaiter().GetResult();
			MessageBox.Show(result.Item3, "教师机硬件码资产上报", MessageBoxButton.OK, result.Item1 ? MessageBoxImage.Asterisk : MessageBoxImage.Exclamation);
			Shutdown();
			return;
		}
		if (e.Args.Any((string a) => string.Equals(a, "--setup-auth", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--license-setup", StringComparison.OrdinalIgnoreCase)))
		{
			base.OnStartup(e);
			SimpleLogger.Initialize(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs"), "teacher");
			SimpleLogger.Info("以安装向导授权模式启动 LicenseDialog");
			new LicenseDialog().ShowDialog();
			Shutdown();
			return;
		}
		_mutex = new Mutex(initiallyOwned: true, "Global\\TeacherApp_SingleInstance", out var createdNew);
		if (!createdNew)
		{
			NativeMethods.BroadcastActivateMessage();
			Shutdown();
			return;
		}
		base.OnStartup(e);
		EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnComboBoxPreviewMouseWheel));
		TeacherConfig teacherConfig = TeacherConfig.Load();
		SimpleLogger.Enabled = teacherConfig.IsLoggingEnabled;
		SimpleLogger.Initialize(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs"), "teacher");
		SimpleLogger.Info("教师端启动");
		base.DispatcherUnhandledException += App_DispatcherUnhandledException;
		AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
		bool switchTokenVerified = _switchTokenVerified;
		string switchTokenMode = _switchTokenMode;
		StartupAccessResult startupAccessResult = LicenseService.EvaluateStartupAccess(teacherConfig, switchTokenVerified, switchTokenMode);
		IsEmergencySession = startupAccessResult.IsEmergencySession;
		if (startupAccessResult.DirectShutdown)
		{
			if (!string.IsNullOrEmpty(startupAccessResult.DirectShutdownMessage))
			{
				MessageBox.Show(startupAccessResult.DirectShutdownMessage, "服务器明确拒绝", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			}
			Shutdown();
			return;
		}
		if (startupAccessResult.NeedLicenseDialog)
		{
			SimpleLogger.Info("授权验证未通过，弹出授权管理窗口");
			LicenseDialog licenseDialog = new LicenseDialog();
			if (licenseDialog.ShowDialog() != true || !licenseDialog.IsActivated)
			{
				SimpleLogger.Info("用户未完成授权，退出应用");
				Shutdown();
				return;
			}
		}
		if (!IsEmergencySession)
		{
			try
			{
				MachineRoleHelper.AuthorizeCurrentMachineAsTeacher(GetEffectiveLocalIp(teacherConfig));
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("固化 Teacher 角色异常: " + ex.Message);
			}
		}
		if (teacherConfig.WasClassInSession && teacherConfig.LoadedClassNames.Count > 0)
		{
			SimpleLogger.Info("检测到上次退出时正在上课，且班级为 [" + string.Join(" + ", teacherConfig.LoadedClassNames) + "]，跳过配置向导并准备自动恢复上课...");
			base.Properties["AutoResumeClass"] = true;
			base.Properties["StartupClasses"] = teacherConfig.LoadedClassNames.ToList();
			SimpleLogger.Info("[恢复] 将自动重新加载班级：" + string.Join(" + ", teacherConfig.LoadedClassNames));
			if (LicenseService.ShouldAutoSyncSnapshot)
			{
				base.Properties["SyncCloudSnapshot"] = true;
			}
		}
		else
		{
			StartupWizardWindow startupWizardWindow = new StartupWizardWindow();
			if (startupWizardWindow.ShowDialog() != true)
			{
				SimpleLogger.Info("用户关闭课前配置向导，退出应用");
				Shutdown();
				return;
			}
			if (!string.IsNullOrWhiteSpace(startupWizardWindow.CourseName))
			{
				base.Properties["StartupCourseName"] = startupWizardWindow.CourseName;
			}
			if (!string.IsNullOrWhiteSpace(startupWizardWindow.ResolvedRoomName))
			{
				base.Properties["StartupRoomName"] = startupWizardWindow.ResolvedRoomName;
			}
			if (!string.IsNullOrEmpty(startupWizardWindow.SelectedScoreFilePath))
			{
				base.Properties["StartupScoreFile"] = startupWizardWindow.SelectedScoreFilePath;
			}
			if (startupWizardWindow.SelectedClassNames.Count > 0)
			{
				base.Properties["StartupClasses"] = startupWizardWindow.SelectedClassNames.ToList();
			}
			base.Properties["SyncCloudSnapshot"] = startupWizardWindow.ShouldSyncCloudSnapshot;
		}
		try
		{
			Process[] processesByName = Process.GetProcessesByName("StudentSession");
			if (processesByName.Length != 0)
			{
				Process[] array = processesByName;
				foreach (Process process in array)
				{
					try
					{
						process.Kill();
						process.WaitForExit(1000);
					}
					catch
					{
					}
					finally
					{
						process.Dispose();
					}
				}
			}
		}
		catch
		{
		}
		base.ShutdownMode = ShutdownMode.OnMainWindowClose;
		MainWindow mainWindow;
		try
		{
			mainWindow = (MainWindow)(base.MainWindow = new MainWindow());
			mainWindow.Show();
		}
		catch (Exception ex2)
		{
			SimpleLogger.Error("主窗口初始化失败: " + ex2.Message, ex2);
			MessageBox.Show("主窗口启动失败，请查看 Logs 目录中的日志文件。\n\n" + ex2.Message, "启动错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			Shutdown();
			return;
		}
		if (!(mainWindow.DataContext is MainViewModel mainViewModel))
		{
			return;
		}
		if (base.Properties.Contains("StartupCourseName") && base.Properties["StartupCourseName"] is string text && !string.IsNullOrWhiteSpace(text))
		{
			mainViewModel.CourseName = text;
		}
		if (base.Properties.Contains("StartupRoomName") && base.Properties["StartupRoomName"] is string text2 && !string.IsNullOrWhiteSpace(text2))
		{
			mainViewModel.DetectedRoomId = text2;
		}
		if (base.Properties.Contains("SyncCloudSnapshot"))
		{
			object obj3 = base.Properties["SyncCloudSnapshot"];
			if (obj3 is bool && (bool)obj3)
			{
				mainViewModel.AutoSyncRoomSnapshotQuietlyAsync();
			}
		}
		if (LicenseService.ShouldAutoSyncIdleScheme)
		{
			mainViewModel.SyncIdleSchemeOnStartupIfNeededAsync();
		}
		if (base.Properties.Contains("StartupClasses") && base.Properties["StartupClasses"] is List<string> { Count: >0 } list)
		{
			mainViewModel.AutoLoadRostersAsync(list);
		}
		else if (base.Properties.Contains("StartupClass") && base.Properties["StartupClass"] is string className)
		{
			mainViewModel.AutoLoadRosterAsync(className);
		}
	}

	private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
	{
		SimpleLogger.Error("WPF未处理异常: " + e.Exception.Message + "\n" + e.Exception.StackTrace);
		Console.WriteLine("WPF未处理异常: " + e.Exception.Message + "\n" + e.Exception.StackTrace);
		if (e.Exception.InnerException != null)
		{
			SimpleLogger.Error("Inner Exception: " + e.Exception.InnerException.Message);
			Console.WriteLine("Inner Exception: " + e.Exception.InnerException.Message);
		}
		e.Handled = true;
	}

	private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
	{
		if (e.ExceptionObject is Exception ex)
		{
			SimpleLogger.Error("全局未处理异常: " + ex.Message + "\n" + ex.StackTrace);
			Console.WriteLine("全局未处理异常: " + ex.Message + "\n" + ex.StackTrace);
		}
	}

	protected override void OnExit(ExitEventArgs e)
	{
		LicenseService.StopHeartbeat();
		SimpleLogger.Info("教师端退出");
		if (IsEmergencySession)
		{
			try
			{
				MachineRoleHelper.SetRole("Student");
				string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
				string text = Path.Combine(baseDirectory, "..", "Student", "StudentSession.exe");
				if (!File.Exists(text))
				{
					text = Path.Combine(baseDirectory, "StudentSession.exe");
				}
				if (File.Exists(text))
				{
					Process.Start(new ProcessStartInfo(text)
					{
						UseShellExecute = true,
						WorkingDirectory = Path.GetDirectoryName(text)
					});
					SimpleLogger.Info("[应急模式] 教师端退出，已自动拉起学生端并恢复受控监管");
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[应急模式] 退出时拉起学生端异常: " + ex.Message);
			}
		}
		base.OnExit(e);
	}

	private static void InitializeWebBrowserEnvironment()
	{
		try
		{
			ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
			ServicePointManager.CheckCertificateRevocationList = false;
			ServicePointManager.ServerCertificateValidationCallback = (object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors sslPolicyErrors) => true;
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings", writable: true))
			{
				registryKey?.SetValue("SecureProtocols", 10880, RegistryValueKind.DWord);
			}
			string fileName = Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
			string[] appNames = new string[7] { fileName, "TeacherApp.exe", "TeacherApp.vshost.exe", "Teacher.exe", "TeacherC.exe", "dotnet.exe", "devenv.exe" };
			string regPath = "Software\\Microsoft\\Internet Explorer\\Main\\FeatureControl\\FEATURE_AUTOCOMPLETE_CONTROL";
			SetRegistryValues("Software\\Microsoft\\Internet Explorer\\Main\\FeatureControl\\FEATURE_BROWSER_EMULATION", appNames, 11001);
			SetRegistryValues(regPath, appNames, 0);
			using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Internet Explorer\\Main");
			if (registryKey2 != null)
			{
				registryKey2.SetValue("FormSuggest PW Ask", "no", RegistryValueKind.String);
				registryKey2.SetValue("FormSuggest Passwords", "no", RegistryValueKind.String);
				registryKey2.SetValue("Use FormSuggest", "no", RegistryValueKind.String);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("初始化内置浏览器环境注册表失败: " + ex.Message);
		}
	}

	private static void SetRegistryValues(string regPath, string[] appNames, int value)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey(regPath, writable: true);
			if (registryKey != null)
			{
				string[] array = appNames;
				foreach (string text in array)
				{
					if (!string.IsNullOrEmpty(text))
					{
						registryKey.SetValue(text, value, RegistryValueKind.DWord);
					}
				}
				return;
			}
			using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey(regPath);
			if (registryKey2 == null)
			{
				return;
			}
			foreach (string text2 in appNames)
			{
				if (!string.IsNullOrEmpty(text2))
				{
					registryKey2.SetValue(text2, value, RegistryValueKind.DWord);
				}
			}
		}
		catch
		{
		}
	}

	private static void OnComboBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (sender is ComboBox { IsDropDownOpen: false } comboBox)
		{
			e.Handled = true;
			if ((comboBox.Parent ?? VisualTreeHelper.GetParent(comboBox)) is UIElement uIElement)
			{
				MouseWheelEventArgs e2 = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
				{
					RoutedEvent = UIElement.MouseWheelEvent,
					Source = sender
				};
				uIElement.RaiseEvent(e2);
			}
		}
	}

	private static bool IsAuthorizedToRun(string[] args)
	{
		int num = Array.FindIndex(args, (string a) => string.Equals(a, "--switch-token", StringComparison.OrdinalIgnoreCase));
		if (num >= 0 && num + 1 < args.Length)
		{
			if (SwitchTokenHelper.ValidateSwitchToken(args[num + 1].Trim('"'), out string mode, out string error))
			{
				_switchTokenVerified = true;
				_switchTokenMode = mode;
				return true;
			}
			SimpleLogger.Warn("[安全拦截] IsAuthorizedToRun 动态 Token 验签失败: " + error);
			return false;
		}
		if (args.Any((string a) => string.Equals(a, "--setup-auth", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--license-setup", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--report-node", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--register-node", StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		try
		{
			TeacherConfig teacherConfig = TeacherConfig.Load();
			bool flag = false;
			if (teacherConfig.VerifyMachineSignature())
			{
				flag = true;
			}
			if (!flag && ClusterConfigHelper.IsCurrentMachineTeacher())
			{
				flag = true;
			}
			if (!flag && MachineRoleHelper.IsCurrentMachineAuthorizedHardware())
			{
				flag = true;
			}
			if (flag)
			{
				MachineRoleHelper.AuthorizeCurrentMachineAsTeacher(GetEffectiveLocalIp(teacherConfig));
				return true;
			}
		}
		catch
		{
		}
		try
		{
			if (string.Equals(MachineRoleHelper.EnsureMachineRoleInitialized(), "Teacher", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("获取机器角色权限失败: " + ex.Message);
		}
		return false;
	}

	private static string? GetEffectiveLocalIp(TeacherConfig? config = null)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(config?.AdvertiseAddress))
			{
				return config.AdvertiseAddress;
			}
			return NetworkHelper.GetLocalIPv4Addresses(excludeVirtual: true).FirstOrDefault()?.Address.ToString() ?? NetworkHelper.GetLocalIPv4Addresses().FirstOrDefault()?.Address.ToString() ?? NetworkHelper.GetLocalIPAddress();
		}
		catch
		{
			return null;
		}
	}

}
