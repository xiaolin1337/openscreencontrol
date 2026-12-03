using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Models;
using StudentAgent.Services;
using StudentAgent.ViewModels;
using StudentAgent.Views;
using VMProtect;

namespace StudentAgent;

public partial class App : Application
{
	private static Mutex? _mutex;

	private static Timer? _guardianCheckTimer;


	protected override void OnStartup(StartupEventArgs e)
	{
		if (e.Args.Length >= 1 && e.Args[0] == "--uninstall-auth")
		{
			UninstallAuthWindow uninstallAuthWindow = new UninstallAuthWindow((e.Args.Length >= 2) ? e.Args[1] : null);
			bool? flag = uninstallAuthWindow.ShowDialog();
			Environment.Exit((!uninstallAuthWindow.IsAuthorized && flag != true) ? 1 : 0);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--authorize-by-password")
		{
			string text = e.Args[1];
			string path = e.Args[2];
			string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
			string text2 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
			string text3 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Sha256HashOf"))).ToLowerInvariant();
			if (text2 == text3 || text == "Sha256HashOf")
			{
				try
				{
					string text4 = UninstallAuthorizeMessage.GenerateAuthCode("Admin-Local");
					File.WriteAllText(Path.Combine(baseDirectory, ".uninstall_authorized"), text4 + "\n", Encoding.UTF8);
					string text5 = Directory.GetParent(baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
					if (text5 != null && Directory.Exists(text5))
					{
						try
						{
							File.WriteAllText(Path.Combine(text5, ".uninstall_authorized"), text4 + "\n", Encoding.UTF8);
						}
						catch
						{
						}
					}
					File.WriteAllText(path, "VERIFIED");
					Environment.Exit(0);
					return;
				}
				catch
				{
				}
			}
			Environment.Exit(1);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--verify-uninstall")
		{
			string baseDirectory2 = AppDomain.CurrentDomain.BaseDirectory;
			string text6 = Path.Combine(baseDirectory2, ".uninstall_authorized");
			if (!File.Exists(text6))
			{
				string text7 = Directory.GetParent(baseDirectory2.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
				if (text7 != null && File.Exists(Path.Combine(text7, ".uninstall_authorized")))
				{
					text6 = Path.Combine(text7, ".uninstall_authorized");
				}
			}
			string path2 = e.Args[1];
			bool flag2 = UninstallAuthorizeMessage.VerifyAuthCodeFile(text6);
			if (flag2)
			{
				try
				{
					File.WriteAllText(path2, "VERIFIED");
				}
				catch
				{
				}
			}
			Environment.Exit((!flag2) ? 1 : 0);
			return;
		}
		if (TryRerouteToTeacherApp())
		{
			Shutdown();
			return;
		}
		if (Process.GetCurrentProcess().SessionId == 0)
		{
			SimpleLogger.Warn("[App] 检测到在 Session 0 隔离会话中启动，WPF 界面程序无法正常渲染与截屏，安全退出。");
			Shutdown();
			return;
		}
		_mutex = new Mutex(initiallyOwned: true, "Local\\StudentSession_SingleInstance", out var createdNew);
		if (!createdNew)
		{
			Shared.Utilities.NativeMethods.BroadcastActivateMessage();
			Shutdown();
			return;
		}
		base.OnStartup(e);
		EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnComboBoxPreviewMouseWheel));
		base.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs ex)
		{
			LogCrash("WPF线程未处理异常", ex.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ex)
		{
			if (ex.ExceptionObject is Exception ex2)
			{
				LogCrash("全局未处理异常", ex2);
			}
		};
		TaskScheduler.UnobservedTaskException += delegate(object? s, UnobservedTaskExceptionEventArgs ex)
		{
			LogCrash("Task未观察异常", ex.Exception);
			ex.SetObserved();
		};
		SimpleLogger.Initialize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl", "Logs"), "student");
		try
		{
			if (StudentConfig.Load().EnableDebugLog)
			{
				SimpleLogger.Enabled = true;
				SimpleLogger.IsDebugEnabled = true;
			}
			else
			{
				SimpleLogger.Enabled = false;
			}
		}
		catch
		{
			SimpleLogger.Enabled = false;
		}
		SimpleLogger.Info("学生端启动");
		if (CheckRestartBomb(null))
		{
			string path3 = Path.Combine(Path.GetTempPath(), "a7f3d205.tmp");
			bool flag3 = false;
			if (File.Exists(path3))
			{
				try
				{
					if (long.TryParse(File.ReadAllText(path3).Trim(), out var result))
					{
						flag3 = new DateTime(result, DateTimeKind.Local) > DateTime.Now;
					}
				}
				catch
				{
				}
				if (!flag3)
				{
					try
					{
						File.Delete(path3);
					}
					catch
					{
					}
				}
			}
			if (flag3)
			{
				SimpleLogger.Warn("[RestartBomb] 严格管控期间检测到频繁重启，立即执行安全关机");
				Process.Start("shutdown", "/s /t 3 /c \"系统保护：检测到异常操作，系统将在3秒后关机\"");
				Shutdown();
				return;
			}
			SimpleLogger.Warn("[RestartBomb] 宽松模式下检测到频繁重启，已忽略关机");
		}
		ProtectProcessFromTermination();
		Task.Run(delegate
		{
			try
			{
				GuardianNotifier.EnsureGuardianRunning();
				GuardianNotifier.NotifyResumeGuarding();
				_guardianCheckTimer = new Timer(delegate
				{
					GuardianNotifier.EnsureGuardianRunning();
				}, null, 3000, 3000);
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("后台守护初始化异常: " + ex.Message);
			}
			EnsureBroadcastFirewallRule();
		});
	}

	protected override void OnExit(ExitEventArgs e)
	{
		_guardianCheckTimer?.Dispose();
		_guardianCheckTimer = null;
		GuardianNotifier.StopHeartbeat();
		SimpleLogger.Info("学生端退出");
		base.OnExit(e);
	}

	private static void LogCrash(string label, Exception ex)
	{
		try
		{
			SimpleLogger.Error($"{label}: {ex.Message}\n{ex.StackTrace}");
			if (ex.InnerException != null)
			{
				SimpleLogger.Error("Inner: " + ex.InnerException.Message + "\n" + ex.InnerException.StackTrace);
			}
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenControl", "Logs");
			Directory.CreateDirectory(text);
			string path = Path.Combine(text, $"crash_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
			string contents = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {label}\n{ex}\n";
			File.WriteAllText(path, contents);
			string text2 = $"[CRASH] {label}: {ex.Message}\n{ex.StackTrace}";
			if (ex.InnerException != null)
			{
				text2 = text2 + "\nInner: " + ex.InnerException.Message + "\n" + ex.InnerException.StackTrace;
			}
			MainViewModel.Instance?.SendDebugLog(text2, "ERROR", "CRASH");
			Thread.Sleep(500);
		}
		catch
		{
		}
	}

	private static bool CheckRestartBomb(string _)
	{
		string path = Path.Combine(Path.GetTempPath(), "a7f3d203.tmp");
		try
		{
			long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			long num2 = num - 600;
			List<long> list = new List<long>();
			if (File.Exists(path))
			{
				try
				{
					string s = File.ReadAllText(path).Trim();
					string[] array = Encoding.UTF8.GetString(Convert.FromBase64String(s)).Split('\n');
					for (int i = 0; i < array.Length; i++)
					{
						if (long.TryParse(array[i].Trim(), out var result) && result > num2)
						{
							list.Add(result);
						}
					}
				}
				catch
				{
				}
			}
			list.Add(num);
			string s2 = string.Join("\n", list);
			File.WriteAllText(path, Convert.ToBase64String(Encoding.UTF8.GetBytes(s2)));
			return list.Count > 5;
		}
		catch
		{
			return false;
		}
	}

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string StringSecurityDescriptor, uint StringSDRevision, out nint SecurityDescriptor, out uint SecurityDescriptorSize);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetSecurityDescriptorDacl(nint pSecurityDescriptor, out bool bDaclPresent, out nint pDacl, out bool bDaclDefaulted);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern uint SetSecurityInfo(nint handle, int ObjectType, uint SecurityInfo, nint psidOwner, nint psidGroup, nint pDacl, nint pSacl);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint hMem);

	[BeginMutation]
	private static void ProtectProcessFromTermination()
	{
		try
		{
			if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(D;;0x0803;;;BA)(D;;0x0803;;;IU)(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;IU)", 1u, out var SecurityDescriptor, out var _))
			{
				return;
			}
			try
			{
				if (GetSecurityDescriptorDacl(SecurityDescriptor, out var bDaclPresent, out var pDacl, out var _) && bDaclPresent)
				{
					SetSecurityInfo(Process.GetCurrentProcess().Handle, 6, 4u, IntPtr.Zero, IntPtr.Zero, pDacl, IntPtr.Zero);
					SimpleLogger.Info("进程DACL保护已启用");
				}
			}
			finally
			{
				LocalFree(SecurityDescriptor);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("设置进程DACL保护失败", ex);
		}
	}

	private static void EnsureBroadcastFirewallRule()
	{
		try
		{
			if (RunNetsh("advfirewall firewall show rule name=\"SmartClassroom-BroadcastReceive-UDP19800\"").Contains("SmartClassroom-BroadcastReceive-UDP19800"))
			{
				SimpleLogger.Info("[Firewall] 广播接收防火墙规则已存在，跳过");
				return;
			}
			string text = RunNetsh("advfirewall firewall add rule name=\"SmartClassroom-BroadcastReceive-UDP19800\" dir=in action=allow protocol=UDP localport=19800 description=\"SmartClassroom screen broadcast receiver (multicast UDP 19800)\"");
			if (text.Contains("确定") || text.Contains("Ok") || text.Contains("ok"))
			{
				SimpleLogger.Info("[Firewall] 已添加广播接收防火墙规则 (UDP 19800 入站)");
			}
			else
			{
				SimpleLogger.Warn("[Firewall] 添加规则返回: " + text.Trim());
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[Firewall] 设置防火墙规则失败（可能需要管理员权限）: " + ex.Message);
		}
	}

	private static string RunNetsh(string args)
	{
		using Process process = Process.Start(new ProcessStartInfo("netsh", args)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		});
		string result = process.StandardOutput.ReadToEnd();
		process.WaitForExit(5000);
		return result;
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

	private static bool TryRerouteToTeacherApp()
	{
		try
		{
			if (string.Equals(MachineRoleHelper.EnsureMachineRoleInitialized(), "Teacher", StringComparison.OrdinalIgnoreCase))
			{
				SimpleLogger.Info("[角色分流] 注册表角色确认该电脑为教师机，正在拉起教师端...");
				string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
				string text = Path.Combine(baseDirectory, "..", "Teacher", "TeacherApp.exe");
				if (!File.Exists(text))
				{
					text = Path.Combine(baseDirectory, "TeacherApp.exe");
				}
				if (File.Exists(text))
				{
					Process[] processesByName = Process.GetProcessesByName("TeacherApp");
					bool flag = processesByName.Length != 0;
					Process[] array = processesByName;
					for (int i = 0; i < array.Length; i++)
					{
						array[i].Dispose();
					}
					if (!flag)
					{
						try
						{
							Process.Start(new ProcessStartInfo(text)
							{
								UseShellExecute = true,
								WorkingDirectory = Path.GetDirectoryName(text)
							});
						}
						catch (Exception ex)
						{
							SimpleLogger.Warn("[角色分流] 启动教师端被取消或未提权: " + ex.Message);
						}
					}
					else
					{
						SimpleLogger.Info("[角色分流] 教师端已在运行中，学生端直接退出自身");
					}
				}
				return true;
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[角色分流] 判定异常: " + ex2.Message);
		}
		return false;
	}

}
