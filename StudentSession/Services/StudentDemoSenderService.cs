using System;
using System.Threading;
using System.Threading.Tasks;
using Shared.Interop;
using Shared.Utilities;

namespace StudentAgent.Services;

public class StudentDemoSenderService : IDisposable
{
	private static readonly Lazy<StudentDemoSenderService> _instance = new Lazy<StudentDemoSenderService>(() => new StudentDemoSenderService());

	private nint _senderHandle = IntPtr.Zero;

	private bool _isDemonstrating;

	private readonly object _lock = new object();

	private readonly SemaphoreSlim _startGate = new SemaphoreSlim(1, 1);

	private int _stopGeneration;

	public static StudentDemoSenderService Instance => _instance.Value;

	public bool IsDemonstrating => _isDemonstrating;

	public event Action<bool>? DemoStateChanged;

	public async Task<bool> StartDemoAsync(string multicastAddress, int multicastPort, int fps = 25, int bitrateKbps = 2500)
	{
		await _startGate.WaitAsync();
		try
		{
			int generation;
			lock (_lock)
			{
				if (_isDemonstrating)
				{
					return true;
				}
				generation = _stopGeneration;
			}
			if (!ScreenBroadcastSDK.IsAvailable())
			{
				SimpleLogger.Warn("[StudentDemo] ScreenBroadcastSDK 不可用，无法启动学生演示");
				return false;
			}
			ScreenBroadcastSDK.EnsureInitialized();
			nint num = await Task.Run(delegate
			{
				ScreenBroadcastSDK.SB_SenderConfig config = ScreenBroadcastSDK.SB_SenderConfig.CreateDefault();
				config.capture_mode = ScreenBroadcastSDK.SB_CaptureMode.Fullscreen;
				config.capture_params.monitor_index = 0;
				config.capture_fps = fps;
				config.bitrate_kbps = bitrateKbps;
				config.network_mode = ScreenBroadcastSDK.SB_NetworkMode.Multicast;
				config.target_address = multicastAddress;
				config.target_port = (ushort)multicastPort;
				config.multicast_iface = "";
				SimpleLogger.Info($"[StudentDemo] 初始化推流: 组播={config.target_address}:{config.target_port}, fps={fps}, bitrate={bitrateKbps}");
				return ScreenBroadcastSDK.SB_CreateSender(ref config);
			});
			if (num == IntPtr.Zero)
			{
				SimpleLogger.Warn("[StudentDemo] 创建 SB_CreateSender 失败");
				return false;
			}
			int num2 = ScreenBroadcastSDK.SB_StartBroadcast(num);
			if (num2 != 0)
			{
				SimpleLogger.Warn($"[StudentDemo] SB_StartBroadcast 失败, 错误码: {num2}");
				ScreenBroadcastSDK.SB_DestroySender(num);
				return false;
			}
			bool flag;
			lock (_lock)
			{
				flag = generation != _stopGeneration;
				if (!flag)
				{
					_senderHandle = num;
					_isDemonstrating = true;
				}
			}
			if (flag)
			{
				SimpleLogger.Info("[StudentDemo] 启动过程中收到停止请求，放弃本次推流");
				ScreenBroadcastSDK.SB_StopBroadcast(num);
				ScreenBroadcastSDK.SB_DestroySender(num);
				return false;
			}
			this.DemoStateChanged?.Invoke(obj: true);
			SimpleLogger.Info("[StudentDemo] 学生屏幕演示推流已成功启动");
			return true;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("[StudentDemo] 启动学生演示推流异常: " + ex.Message);
			StopDemo();
			return false;
		}
		finally
		{
			_startGate.Release();
		}
	}

	public void StopDemo()
	{
		nint handle;
		lock (_lock)
		{
			_stopGeneration++;
			if (!_isDemonstrating && _senderHandle == IntPtr.Zero)
			{
				return;
			}
			handle = _senderHandle;
			_senderHandle = IntPtr.Zero;
			_isDemonstrating = false;
		}
		if (handle != IntPtr.Zero)
		{
			Task.Run(delegate
			{
				try
				{
					ScreenBroadcastSDK.SB_StopBroadcast(handle);
					ScreenBroadcastSDK.SB_DestroySender(handle);
					SimpleLogger.Info("[StudentDemo] 学生演示推流已停止并释放句柄");
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[StudentDemo] 停止推流异常: " + ex.Message);
				}
			});
		}
		this.DemoStateChanged?.Invoke(obj: false);
	}

	public void Dispose()
	{
		StopDemo();
	}
}
