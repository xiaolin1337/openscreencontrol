using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Serilog;
using Shared.Utilities;
using StudentGuardian;

internal class Program
{
	private static void Main(string[] args)
	{
		string text = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
		if (args.Any((string a) => string.Equals(a, "--health-check", StringComparison.OrdinalIgnoreCase)))
		{
			Environment.ExitCode = HealthCheckRunner.Run();
			return;
		}
		if (args.Any(delegate(string a)
		{
			switch (a)
			{
			case "-v":
			case "--version":
			case "/v":
				return true;
			default:
				return false;
			}
		}))
		{
			AttachConsole(uint.MaxValue);
			Console.WriteLine("WinSvcAssist v" + text);
			try
			{
				File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "version.txt"), $"WinSvcAssist v{text}\nBuild: {File.GetLastWriteTime(Environment.ProcessPath):yyyy-MM-dd HH:mm:ss}");
				return;
			}
			catch
			{
				return;
			}
		}
		Log.Logger = new LoggerConfiguration().CreateLogger();
		SimpleLogger.Enabled = false;
		bool createdNew = false;
		for (int num = 0; num < 5; num++)
		{
			Mutex mutex = new Mutex(initiallyOwned: true, "Global\\WinSvcAssist_SingleInstance", out createdNew);
			if (createdNew)
			{
				break;
			}
			mutex.Dispose();
			try
			{
				int processId = Environment.ProcessId;
				Process[] processesByName = Process.GetProcessesByName("WinSvcAssist");
				bool flag = false;
				Process[] array = processesByName;
				foreach (Process obj2 in array)
				{
					if (obj2.Id != processId)
					{
						flag = true;
					}
					obj2.Dispose();
				}
				if (!flag)
				{
					Thread.Sleep(200);
					continue;
				}
			}
			catch
			{
				Thread.Sleep(200);
				continue;
			}
			break;
		}
		if (!createdNew)
		{
			Log.Warning("检测到另一个 WinSvcAssist 实例已在运行，当前实例退出");
			Log.CloseAndFlush();
			Environment.Exit(1067);
			return;
		}
		try
		{
			HostApplicationBuilder hostApplicationBuilder = Host.CreateApplicationBuilder(args);
			hostApplicationBuilder.Services.AddWindowsService(delegate(WindowsServiceLifetimeOptions options)
			{
				options.ServiceName = "WinSvcAssist";
			});
			hostApplicationBuilder.Logging.ClearProviders();
			hostApplicationBuilder.Services.RemoveAll<ILoggerProvider>();
			hostApplicationBuilder.Logging.AddSerilog(Log.Logger);
			hostApplicationBuilder.Services.AddSingleton((IServiceProvider sp) => GuardianConfig.Load());
			hostApplicationBuilder.Services.AddHostedService<GuardianWorker>();
			IHost host = hostApplicationBuilder.Build();
			foreach (IHostLifetime service in host.Services.GetServices<IHostLifetime>())
			{
				if (service is WindowsServiceLifetime windowsServiceLifetime)
				{
					windowsServiceLifetime.AutoLog = false;
				}
			}
			host.Run();
		}
		catch (Exception exception)
		{
			Log.Fatal(exception, "守护进程启动失败");
		}
		finally
		{
			Log.CloseAndFlush();
		}
		[DllImport("kernel32.dll", EntryPoint = "AttachConsole")]
		static extern bool AttachConsole(uint dwProcessId);
	}
}
