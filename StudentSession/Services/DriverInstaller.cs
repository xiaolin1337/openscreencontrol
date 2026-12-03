using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.Win32;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class DriverInstaller
{
	private struct SP_DEVINFO_DATA
	{
		public uint cbSize;

		public Guid ClassGuid;

		public uint DevInst;

		public nint Reserved;
	}

	private struct SP_CLASSINSTALL_HEADER
	{
		public uint cbSize;

		public uint InstallFunction;
	}

	private struct SP_PROPCHANGE_PARAMS
	{
		public SP_CLASSINSTALL_HEADER ClassInstallHeader;

		public uint StateChange;

		public uint Scope;

		public uint HwProfile;
	}

	private static readonly string DriversSourceDir = Path.Combine(AppContext.BaseDirectory, "Drivers");

	private static readonly string SystemDriversDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers");

	private static readonly (string ServiceName, string FileName, string DisplayName)[] Drivers = Array.Empty<(string, string, string)>();

	private const string TdKeybdServiceName = "TDKeybd";

	private const string TdKeybdSourceFile = "TDKeybd_x64.sys";

	private const string TdKeybdDestFile = "TDKeybd.sys";

	private const string TdKeybdDisplayName = "TDKeybd";

	private const string TdKeybdLoadGroup = "Extended Base";

	private const string KeyboardClassGuid = "{4D36E96B-E325-11CE-BFC1-08002BE10318}";

	private const string KbdFilterName = "ScKbdFilter";

	private static readonly nint InvalidHandleValue = new IntPtr(-1);

	private const uint DIGCF_PRESENT = 2u;

	private const uint DIF_PROPERTYCHANGE = 18u;

	private const uint DICS_PROPCHANGE = 3u;

	private const uint DICS_FLAG_GLOBAL = 1u;

	public static (bool allOk, bool needsReboot) EnsureDriversInstalled()
	{
		if (!Directory.Exists(DriversSourceDir))
		{
			SimpleLogger.Warn("[DriverInstaller] Drivers directory not found: " + DriversSourceDir);
			return (allOk: false, needsReboot: false);
		}
		bool flag = InstallTestCertificate();
		bool item = true;
		bool flag2 = false;
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			var (text, text2, displayName) = drivers[i];
			try
			{
				string text3 = Path.Combine(DriversSourceDir, text2);
				if (!File.Exists(text3))
				{
					SimpleLogger.Warn("[DriverInstaller] Driver file not found: " + text3);
					item = false;
					continue;
				}
				string text4 = Path.Combine(SystemDriversDir, text2);
				if (!File.Exists(text4) || !FilesAreEqual(text3, text4))
				{
					if (IsServiceRunning(text))
					{
						StopService(text);
					}
					File.Copy(text3, text4, overwrite: true);
					SimpleLogger.Info("[DriverInstaller] Copied " + text2 + " to " + SystemDriversDir);
				}
				if (!IsServiceRegistered(text))
				{
					RegisterKernelService(text, text4, displayName);
					SimpleLogger.Info("[DriverInstaller] Registered service: " + text);
					flag2 = true;
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] Failed to install " + text2 + ": " + ex.Message);
				item = false;
			}
		}
		bool flag3 = flag2 || flag;
		bool flag4 = EnsureSystemStartType();
		flag3 = flag3 || flag4;
		EnsureTdKeybdInstalled();
		return (allOk: item, needsReboot: flag3);
	}

	private static bool EnsureSystemStartType()
	{
		bool result = false;
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			string item = drivers[i].Item1;
			try
			{
				if (!IsServiceRegistered(item))
				{
					continue;
				}
				string name = "SYSTEM\\CurrentControlSet\\Services\\" + item;
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name);
				if (registryKey != null)
				{
					int num = (int)(registryKey.GetValue("Start", 2) ?? ((object)2));
					if (num != 1)
					{
						RunSc("config " + item + " start= system", out string _);
						SimpleLogger.Info($"[DriverInstaller] {item} start type upgraded: {num} → system (1)");
						result = true;
					}
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] EnsureSystemStartType(" + item + ") failed: " + ex.Message);
			}
		}
		return result;
	}

	public static void StartDrivers(KernelDriverClient? kernelClient = null)
	{
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			string item = drivers[i].Item1;
			try
			{
				if (IsServiceRegistered(item) && !IsServiceRunning(item))
				{
					StartService(item);
					SimpleLogger.Info("[DriverInstaller] Started: " + item);
				}
				if (!(item == "ScKbdFilter"))
				{
					continue;
				}
				if (IsServiceRunning(item))
				{
					bool num = RegisterKbdLowerFilter();
					SimpleLogger.Info("[DriverInstaller] ScKbdFilter LowerFilter registered (driver running)");
					bool flag = num;
					if (!flag && kernelClient != null)
					{
						try
						{
							if (!kernelClient.GetKbdStatus().hasConnectData)
							{
								SimpleLogger.Warn("[DriverInstaller] ScKbdFilter running but HasConnectData=0 — KEYBOARD_CONNECT hook missing, restarting keyboard devices");
								flag = true;
							}
							else
							{
								SimpleLogger.Info("[DriverInstaller] ScKbdFilter KEYBOARD_CONNECT hook active (HasConnectData=1)");
							}
						}
						catch
						{
						}
					}
					if (!flag)
					{
						continue;
					}
					RestartKeyboardDevicesForFilter();
					if (kernelClient == null)
					{
						continue;
					}
					bool flag2 = false;
					for (int j = 0; j < 30; j++)
					{
						Thread.Sleep(100);
						try
						{
							if (kernelClient.GetKbdStatus().hasConnectData)
							{
								SimpleLogger.Info($"[DriverInstaller] ScKbdFilter KEYBOARD_CONNECT hook activated after {(j + 1) * 100}ms");
								flag2 = true;
								break;
							}
						}
						catch
						{
						}
					}
					if (!flag2)
					{
						SimpleLogger.Warn("[DriverInstaller] ScKbdFilter KEYBOARD_CONNECT hook still inactive after 3s — VM synthetic keyboard may not pass KEYBOARD_CONNECT; SAS kernel blocking unavailable");
					}
					continue;
				}
				UnregisterKbdLowerFilter();
				SimpleLogger.Warn("[DriverInstaller] ScKbdFilter not running — LowerFilter removed to protect keyboard");
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] Failed to start " + item + ": " + ex.Message);
				if (item == "ScKbdFilter")
				{
					UnregisterKbdLowerFilter();
					SimpleLogger.Warn("[DriverInstaller] ScKbdFilter start failed — LowerFilter removed to protect keyboard");
				}
			}
		}
	}

	public static void StopDrivers()
	{
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			string item = drivers[i].Item1;
			try
			{
				if (IsServiceRunning(item))
				{
					StopService(item);
					SimpleLogger.Info("[DriverInstaller] Stopped: " + item);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] Failed to stop " + item + ": " + ex.Message);
			}
		}
	}

	public static void UninstallDrivers()
	{
		UnregisterKbdLowerFilter();
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			var (text, path, _) = drivers[i];
			try
			{
				if (IsServiceRunning(text))
				{
					StopService(text);
				}
				if (IsServiceRegistered(text))
				{
					DeleteService(text);
				}
				string path2 = Path.Combine(SystemDriversDir, path);
				if (File.Exists(path2))
				{
					File.Delete(path2);
				}
				SimpleLogger.Info("[DriverInstaller] Uninstalled: " + text);
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] Failed to uninstall " + text + ": " + ex.Message);
			}
		}
		UninstallTdKeybd();
	}

	public static bool AreDriversAvailable()
	{
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			if (!IsServiceRegistered(drivers[i].Item1))
			{
				return false;
			}
		}
		return true;
	}

	public static bool IsDriverRegistered(string serviceName)
	{
		return IsServiceRegistered(serviceName);
	}

	public static bool IsDriverRunning(string serviceName)
	{
		return IsServiceRunning(serviceName);
	}

	private static bool InstallTestCertificate()
	{
		bool result = false;
		try
		{
			if (!Directory.Exists(DriversSourceDir))
			{
				return false;
			}
			string[] files = Directory.GetFiles(DriversSourceDir, "*.cer");
			foreach (string text in files)
			{
				try
				{
					X509Certificate2 certificate = new X509Certificate2(text);
					using X509Store x509Store = new X509Store(StoreName.TrustedPublisher, StoreLocation.LocalMachine);
					x509Store.Open(OpenFlags.ReadOnly);
					bool num = x509Store.Certificates.Contains(certificate);
					x509Store.Close();
					if (num)
					{
						continue;
					}
					using X509Store x509Store2 = new X509Store(StoreName.TrustedPublisher, StoreLocation.LocalMachine);
					x509Store2.Open(OpenFlags.ReadWrite);
					x509Store2.Add(certificate);
					x509Store2.Close();
					using X509Store x509Store3 = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
					x509Store3.Open(OpenFlags.ReadWrite);
					x509Store3.Add(certificate);
					x509Store3.Close();
					SimpleLogger.Info("[DriverInstaller] Test certificate installed: " + Path.GetFileName(text));
					result = true;
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[DriverInstaller] Failed to install cert " + Path.GetFileName(text) + ": " + ex.Message);
				}
			}
		}
		catch (Exception ex2)
		{
			SimpleLogger.Warn("[DriverInstaller] InstallTestCertificate failed: " + ex2.Message);
		}
		return result;
	}

	public static bool EnsureTdKeybdInstalled()
	{
		try
		{
			if (IsServiceRunning("TDKeybd"))
			{
				return true;
			}
			string text = Path.Combine(SystemDriversDir, "TDKeybd.sys");
			if (!File.Exists(text))
			{
				string text2 = Path.Combine(AppContext.BaseDirectory, "Runtime", "TDKeybd_x64.sys");
				if (!File.Exists(text2))
				{
					DirectoryInfo parent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
					if (parent != null)
					{
						text2 = Path.Combine(parent.FullName, "Runtime", "TDKeybd_x64.sys");
					}
				}
				if (!File.Exists(text2))
				{
					SimpleLogger.Warn("[TDKeybd] 驱动文件缺失，安装包可能不完整: " + text2);
					return false;
				}
				if (IsServiceRunning("TDKeybd"))
				{
					StopService("TDKeybd");
				}
				File.Copy(text2, text, overwrite: true);
				SimpleLogger.Info("[TDKeybd] 兜底复制: TDKeybd_x64.sys → " + text);
			}
			if (!IsServiceRegistered("TDKeybd"))
			{
				string output;
				int num = RunSc($"create {"TDKeybd"} type= kernel start= system binPath= \"{text}\" DisplayName= \"{"TDKeybd"}\" group= \"{"Extended Base"}\"", out output);
				if (num != 0)
				{
					SimpleLogger.Warn($"[TDKeybd] sc create 兜底失败 ({num}): {output}");
					return false;
				}
				SimpleLogger.Info("[TDKeybd] 兜底注册服务 (group=Extended Base)");
			}
			else
			{
				RunSc("config TDKeybd group= \"Extended Base\"", out string _);
			}
			RegisterTdKeybdKbdFilter();
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] EnsureTdKeybdInstalled 兜底失败: " + ex.Message);
			return false;
		}
	}

	public static bool StartTdKeybd()
	{
		try
		{
			if (IsServiceRunning("TDKeybd"))
			{
				SimpleLogger.Info("[TDKeybd] 服务已在运行");
				return true;
			}
			RegisterTdKeybdKbdFilter();
			SimpleLogger.Warn("[TDKeybd] 服务尚未运行，TDKeybd 需要重启计算机后随系统引导生效");
			return false;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] StartTdKeybd 失败: " + ex.Message);
			return false;
		}
	}

	public static void StopTdKeybd()
	{
		try
		{
			if (IsServiceRunning("TDKeybd"))
			{
				StopService("TDKeybd");
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] 停止失败: " + ex.Message);
		}
	}

	public static void UninstallTdKeybd()
	{
		try
		{
			UnregisterTdKeybdKbdFilter();
			RestartKeyboardDevicesForFilter();
			StopTdKeybd();
			if (IsServiceRegistered("TDKeybd"))
			{
				DeleteService("TDKeybd");
			}
			string path = Path.Combine(SystemDriversDir, "TDKeybd.sys");
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			SimpleLogger.Info("[TDKeybd] 服务已卸载");
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] 卸载失败: " + ex.Message);
		}
	}

	private static bool RegisterKbdLowerFilter()
	{
		try
		{
			string name = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4D36E96B-E325-11CE-BFC1-08002BE10318}";
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name, writable: true);
			if (registryKey == null)
			{
				SimpleLogger.Warn("[DriverInstaller] Keyboard class registry key not found");
				return false;
			}
			if (registryKey.GetValue("UpperFilters") is string[] array && Array.Exists(array, (string s) => s.Equals("ScKbdFilter", StringComparison.OrdinalIgnoreCase)))
			{
				string[] array2 = array.Where((string s) => !s.Equals("ScKbdFilter", StringComparison.OrdinalIgnoreCase)).ToArray();
				if (array2.Length != 0)
				{
					registryKey.SetValue("UpperFilters", array2, RegistryValueKind.MultiString);
				}
				else
				{
					registryKey.DeleteValue("UpperFilters", throwOnMissingValue: false);
				}
				SimpleLogger.Info("[DriverInstaller] Removed ScKbdFilter from UpperFilters (stale entry)");
			}
			string[] array3 = registryKey.GetValue("LowerFilters") as string[];
			if (array3 != null && Array.Exists(array3, (string s) => s.Equals("ScKbdFilter", StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			string[] value = ((array3 != null) ? new string[1] { "ScKbdFilter" }.Concat(array3).ToArray() : new string[1] { "ScKbdFilter" });
			registryKey.SetValue("LowerFilters", value, RegistryValueKind.MultiString);
			SimpleLogger.Info("[DriverInstaller] ScKbdFilter added to keyboard LowerFilters");
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[DriverInstaller] Failed to register keyboard LowerFilter: " + ex.Message);
			return false;
		}
	}

	private static void UnregisterKbdLowerFilter()
	{
		try
		{
			string name = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4D36E96B-E325-11CE-BFC1-08002BE10318}";
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name, writable: true);
			if (registryKey == null)
			{
				return;
			}
			string[] array = new string[2] { "LowerFilters", "UpperFilters" };
			foreach (string text in array)
			{
				if (!(registryKey.GetValue(text) is string[] array2))
				{
					continue;
				}
				string[] array3 = array2.Where((string s) => !s.Equals("ScKbdFilter", StringComparison.OrdinalIgnoreCase)).ToArray();
				if (array3.Length != array2.Length)
				{
					if (array3.Length != 0)
					{
						registryKey.SetValue(text, array3, RegistryValueKind.MultiString);
					}
					else
					{
						registryKey.DeleteValue(text, throwOnMissingValue: false);
					}
					SimpleLogger.Info("[DriverInstaller] ScKbdFilter removed from keyboard " + text);
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[DriverInstaller] Failed to unregister keyboard LowerFilter: " + ex.Message);
		}
	}

	private static bool RegisterTdKeybdKbdFilter()
	{
		try
		{
			string name = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4D36E96B-E325-11CE-BFC1-08002BE10318}";
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name, writable: true);
			if (registryKey == null)
			{
				SimpleLogger.Warn("[TDKeybd] 键盘设备类注册表项不存在");
				return false;
			}
			bool result = false;
			if (registryKey.GetValue("LowerFilters") is string[] array && Array.Exists(array, (string s) => s.Equals("TDKeybd", StringComparison.OrdinalIgnoreCase)))
			{
				string[] array2 = array.Where((string s) => !s.Equals("TDKeybd", StringComparison.OrdinalIgnoreCase)).ToArray();
				if (array2.Length != 0)
				{
					registryKey.SetValue("LowerFilters", array2, RegistryValueKind.MultiString);
				}
				else
				{
					registryKey.DeleteValue("LowerFilters", throwOnMissingValue: false);
				}
				SimpleLogger.Info("[TDKeybd] 已从 LowerFilters 清理 TDKeybd（防止双端死锁）");
			}
			string[] array3 = registryKey.GetValue("UpperFilters") as string[];
			if (array3 == null || !Array.Exists(array3, (string s) => s.Equals("TDKeybd", StringComparison.OrdinalIgnoreCase)))
			{
				string[] value = ((array3 != null) ? array3.Append("TDKeybd").ToArray() : new string[1] { "TDKeybd" });
				registryKey.SetValue("UpperFilters", value, RegistryValueKind.MultiString);
				SimpleLogger.Info("[TDKeybd] TDKeybd 已加入键盘 UpperFilters");
				result = true;
			}
			return result;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] RegisterTdKeybdKbdFilter 失败: " + ex.Message);
			return false;
		}
	}

	private static void UnregisterTdKeybdKbdFilter()
	{
		try
		{
			string name = "SYSTEM\\CurrentControlSet\\Control\\Class\\{4D36E96B-E325-11CE-BFC1-08002BE10318}";
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name, writable: true);
			if (registryKey == null)
			{
				return;
			}
			string[] array = new string[2] { "LowerFilters", "UpperFilters" };
			foreach (string text in array)
			{
				if (!(registryKey.GetValue(text) is string[] array2))
				{
					continue;
				}
				string[] array3 = array2.Where((string s) => !s.Equals("TDKeybd", StringComparison.OrdinalIgnoreCase)).ToArray();
				if (array3.Length != array2.Length)
				{
					if (array3.Length != 0)
					{
						registryKey.SetValue(text, array3, RegistryValueKind.MultiString);
					}
					else
					{
						registryKey.DeleteValue(text, throwOnMissingValue: false);
					}
					SimpleLogger.Info("[TDKeybd] TDKeybd 已从 " + text + " 中移除");
				}
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[TDKeybd] UnregisterTdKeybdKbdFilter 失败: " + ex.Message);
		}
	}

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint SetupDiGetClassDevsW(ref Guid ClassGuid, string? Enumerator, nint hwndParent, uint Flags);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiEnumDeviceInfo(nint DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiSetClassInstallParamsW(nint DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_PROPCHANGE_PARAMS ClassInstallParams, uint ClassInstallParamsSize);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiCallClassInstaller(uint InstallFunction, nint DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiDestroyDeviceInfoList(nint DeviceInfoSet);

	private static void RestartKeyboardDevicesForFilter()
	{
		try
		{
			Guid ClassGuid = new Guid("{4D36E96B-E325-11CE-BFC1-08002BE10318}");
			nint num = SetupDiGetClassDevsW(ref ClassGuid, null, IntPtr.Zero, 2u);
			if (num == InvalidHandleValue)
			{
				SimpleLogger.Warn("[DriverInstaller] SetupDiGetClassDevs failed — keyboard re-enum skipped");
				return;
			}
			try
			{
				int num2 = 0;
				SP_DEVINFO_DATA DeviceInfoData = default(SP_DEVINFO_DATA);
				DeviceInfoData.cbSize = (uint)Marshal.SizeOf(DeviceInfoData);
				for (uint num3 = 0u; SetupDiEnumDeviceInfo(num, num3, ref DeviceInfoData); num3++)
				{
					SP_PROPCHANGE_PARAMS ClassInstallParams = default(SP_PROPCHANGE_PARAMS);
					ClassInstallParams.ClassInstallHeader.cbSize = (uint)Marshal.SizeOf(ClassInstallParams.ClassInstallHeader);
					ClassInstallParams.ClassInstallHeader.InstallFunction = 18u;
					ClassInstallParams.StateChange = 3u;
					ClassInstallParams.Scope = 1u;
					ClassInstallParams.HwProfile = 0u;
					if (SetupDiSetClassInstallParamsW(num, ref DeviceInfoData, ref ClassInstallParams, (uint)Marshal.SizeOf(ClassInstallParams)))
					{
						SetupDiCallClassInstaller(18u, num, ref DeviceInfoData);
						num2++;
					}
				}
				SimpleLogger.Info($"[DriverInstaller] Restarted {num2} keyboard device(s) — ScKbdFilter UpperFilter now active");
			}
			finally
			{
				SetupDiDestroyDeviceInfoList(num);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[DriverInstaller] RestartKeyboardDevicesForFilter failed: " + ex.Message);
		}
	}

	public static bool EnsureTestSigningEnabled()
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("bcdedit", "/enum {current}")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			string text = process.StandardOutput.ReadToEnd();
			process.WaitForExit(5000);
			if (text.IndexOf("testsigning", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("Yes", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				SimpleLogger.Info("[DriverInstaller] Test signing already enabled.");
				return true;
			}
			using Process process2 = Process.Start(new ProcessStartInfo("bcdedit", "/set testsigning on")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			process2.WaitForExit(5000);
			if (process2.ExitCode == 0)
			{
				SimpleLogger.Info("[DriverInstaller] Test signing enabled — reboot required for drivers to load.");
			}
			else
			{
				SimpleLogger.Warn($"[DriverInstaller] bcdedit /set testsigning on failed (exit={process2.ExitCode})");
			}
			return false;
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[DriverInstaller] EnsureTestSigningEnabled failed: " + ex.Message);
			return false;
		}
	}

	private static bool IsServiceRegistered(string serviceName)
	{
		string output;
		return RunSc("query " + serviceName, out output) == 0;
	}

	private static bool IsServiceRunning(string serviceName)
	{
		if (RunSc("query " + serviceName, out string output) != 0)
		{
			return false;
		}
		return output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
	}

	private static void RegisterKernelService(string serviceName, string sysPath, string displayName)
	{
		string output;
		int num = RunSc($"create {serviceName} type= kernel start= system binPath= \"{sysPath}\" DisplayName= \"{displayName}\"", out output);
		if (num != 0)
		{
			throw new InvalidOperationException($"sc create failed ({num}): {output}");
		}
		RunSc("failure " + serviceName + " reset= 86400 actions= restart/0/restart/0/restart/0", out string _);
	}

	public static void UpgradeToSystemStart()
	{
		(string, string, string)[] drivers = Drivers;
		for (int i = 0; i < drivers.Length; i++)
		{
			string item = drivers[i].Item1;
			try
			{
				if (IsServiceRegistered(item))
				{
					RunSc("config " + item + " start= system", out string _);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[DriverInstaller] Failed to upgrade " + item + " to system-start: " + ex.Message);
			}
		}
	}

	[Obsolete("Use UpgradeToSystemStart() instead.")]
	public static void UpgradeToAutoStart()
	{
		UpgradeToSystemStart();
	}

	private static void StartService(string serviceName)
	{
		string output;
		int num = RunSc("start " + serviceName, out output);
		object obj;
		switch (num)
		{
		default:
			obj = "";
			break;
		case 577:
			obj = " [驱动未签名!请用0.build_drivers.bat重新编译]";
			break;
		case 0:
		case 1056:
			return;
		}
		string value = (string)obj;
		throw new InvalidOperationException($"sc start {serviceName} failed (exit={num}): {output.Trim()}{value}");
	}

	private static void StopService(string serviceName)
	{
		string output;
		int num = RunSc("stop " + serviceName, out output);
		if (num != 0 && num != 1062)
		{
			SimpleLogger.Warn($"[DriverInstaller] sc stop {serviceName} returned {num}: {output}");
		}
	}

	private static void DeleteService(string serviceName)
	{
		string output;
		int num = RunSc("delete " + serviceName, out output);
		if (num != 0 && num != 1060)
		{
			SimpleLogger.Warn($"[DriverInstaller] sc delete {serviceName} returned {num}: {output}");
		}
	}

	private static int RunSc(string arguments, out string output)
	{
		try
		{
			using Process process = new Process
			{
				StartInfo = new ProcessStartInfo
				{
					FileName = "sc.exe",
					Arguments = arguments,
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					CreateNoWindow = true
				}
			};
			process.Start();
			output = process.StandardOutput.ReadToEnd();
			process.WaitForExit(10000);
			return process.ExitCode;
		}
		catch (Exception ex)
		{
			output = ex.Message;
			return -1;
		}
	}

	private static bool FilesAreEqual(string path1, string path2)
	{
		FileInfo fileInfo = new FileInfo(path1);
		FileInfo fileInfo2 = new FileInfo(path2);
		if (fileInfo.Length != fileInfo2.Length)
		{
			return false;
		}
		if (fileInfo.Length < 1048576)
		{
			byte[] array = File.ReadAllBytes(path1);
			return MemoryExtensions.SequenceEqual(other: File.ReadAllBytes(path2), span: array.AsSpan());
		}
		return false;
	}
}
