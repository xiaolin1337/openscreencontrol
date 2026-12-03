using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Shared.Utilities;

namespace Shared.Interop;

public static class ScreenBroadcastSDK
{
	public enum SB_CaptureMode
	{
		Fullscreen,
		Window,
		MouseFocus
	}

	public enum SB_EncoderType
	{
		X264,
		NVENC,
		QSV,
		AMF
	}

	public enum SB_EncoderPreset
	{
		Ultrafast,
		Superfast,
		Veryfast,
		Fast,
		Medium
	}

	public enum SB_NetworkMode
	{
		Unicast,
		Multicast
	}

	public enum SB_LogLevel
	{
		Trace,
		Debug,
		Info,
		Warn,
		Error
	}

	public struct SB_CaptureModeParams
	{
		public int monitor_index;

		public nint target_hwnd;

		public int focus_width;

		public int focus_height;

		public int focus_edge_threshold;

		public int is_locked;
	}

	public struct SB_SenderConfig
	{
		public SB_CaptureMode capture_mode;

		public SB_CaptureModeParams capture_params;

		public int capture_fps;

		public SB_EncoderType encoder_type;

		public SB_EncoderPreset encoder_preset;

		public int encode_width;

		public int encode_height;

		public int bitrate_kbps;

		public int crf;

		public int keyframe_interval;

		public int threads;

		public SB_NetworkMode network_mode;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string target_address;

		public ushort target_port;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string multicast_iface;

		public int send_buffer_size;

		public int crop_x;

		public int crop_y;

		public int crop_w;

		public int crop_h;

		public static SB_SenderConfig CreateDefault()
		{
			return new SB_SenderConfig
			{
				capture_mode = SB_CaptureMode.Fullscreen,
				capture_params = 
				{
					monitor_index = 0,
					focus_width = 800,
					focus_height = 600
				},
				capture_fps = 30,
				encoder_type = SB_EncoderType.X264,
				encoder_preset = SB_EncoderPreset.Veryfast,
				bitrate_kbps = 6000,
				crf = -1,
				keyframe_interval = 60,
				network_mode = SB_NetworkMode.Unicast,
				target_port = 19800,
				send_buffer_size = 4194304
			};
		}
	}

	public struct SB_ReceiverConfig
	{
		public SB_NetworkMode network_mode;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string source_address;

		public ushort listen_port;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string bind_address;

		public int recv_buffer_size;

		public nint render_hwnd;

		public int render_flags;

		public static SB_ReceiverConfig CreateDefault()
		{
			return new SB_ReceiverConfig
			{
				network_mode = SB_NetworkMode.Unicast,
				listen_port = 19800,
				recv_buffer_size = 16777216,
				render_hwnd = IntPtr.Zero
			};
		}
	}

	public struct SB_SenderStats
	{
		public double capture_fps;

		public double capture_time_ms;

		public int capture_width;

		public int capture_height;

		public double encode_fps;

		public double encode_time_ms;

		public long encode_bitrate_kbps;

		public long encoded_frames;

		public long dropped_frames;

		public double send_bitrate_kbps;

		public long sent_packets;

		public long sent_bytes;

		public SB_CaptureMode current_mode;

		public int is_running;
	}

	public struct SB_ReceiverStats
	{
		public double recv_bitrate_kbps;

		public long recv_packets;

		public long recv_bytes;

		public long lost_packets;

		public double jitter_ms;

		public double decode_fps;

		public double decode_time_ms;

		public long decoded_frames;

		public long dropped_frames;

		public int frame_width;

		public int frame_height;

		public double render_fps;

		public double render_time_ms;

		public double e2e_latency_ms;

		public int is_running;
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void SB_FrameCallback(nint data, int width, int height, int stride, ulong timestamp_us, nint user_data);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void SB_LogCallback(SB_LogLevel level, [MarshalAs(UnmanagedType.LPUTF8Str)] string message, nint user_data);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void SB_WindowEnumCallback(nint hwnd, [MarshalAs(UnmanagedType.LPUTF8Str)] string title, [MarshalAs(UnmanagedType.LPUTF8Str)] string class_name, int x, int y, int width, int height, nint user_data);

	private const string DllName = "ScreenBroadcastSDK.dll";

	private static bool _sdkInitialized;

	private static readonly object _initLock = new object();

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_Initialize();

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern void SB_Shutdown();

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern void SB_SetLogCallback(SB_LogCallback callback, nint user_data);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern void SB_SetLogLevel(SB_LogLevel level);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "SB_GetVersion")]
	private static extern nint SB_GetVersionPtr();

	public static string SB_GetVersion()
	{
		return Marshal.PtrToStringUTF8(SB_GetVersionPtr()) ?? "";
	}

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern nint SB_CreateSender(ref SB_SenderConfig config);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_StartBroadcast(nint sender);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_StopBroadcast(nint sender);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_SetCaptureMode(nint sender, SB_CaptureMode mode, ref SB_CaptureModeParams modeParams);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_UpdateEncoderParams(nint sender, int bitrate_kbps, int crf, int fps);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_ForceKeyframe(nint sender);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_SetUnicastTargets(nint sender, [MarshalAs(UnmanagedType.LPUTF8Str)] string ipListCsv, ushort port);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_AddUnicastTarget(nint sender, [MarshalAs(UnmanagedType.LPUTF8Str)] string ip, ushort port);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_RemoveUnicastTarget(nint sender, [MarshalAs(UnmanagedType.LPUTF8Str)] string ip);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_GetSenderStats(nint sender, ref SB_SenderStats stats);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern void SB_DestroySender(nint sender);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_EnumMonitors();

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_GetMonitorInfo(int index, [MarshalAs(UnmanagedType.LPStr)] StringBuilder name, int name_len, out int x, out int y, out int width, out int height);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_EnumWindows(SB_WindowEnumCallback callback, nint user_data);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern nint SB_CreateReceiver(ref SB_ReceiverConfig config);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_SetFrameCallback(nint receiver, SB_FrameCallback callback, nint user_data);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_StartReceive(nint receiver);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_StopReceive(nint receiver);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_RequestKeyframe(nint receiver);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern int SB_GetReceiverStats(nint receiver, ref SB_ReceiverStats stats);

	[DllImport("ScreenBroadcastSDK.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern void SB_DestroyReceiver(nint receiver);

	public static void EnsureInitialized()
	{
		if (_sdkInitialized)
		{
			return;
		}
		lock (_initLock)
		{
			if (!_sdkInitialized)
			{
				string text = Path.Combine(AppContext.BaseDirectory, "ScreenBroadcastSDK.dll");
				if (!File.Exists(text))
				{
					throw new DllNotFoundException("找不到 ScreenBroadcastSDK.dll，路径: " + text);
				}
				int num = SB_Initialize();
				if (num != 0)
				{
					throw new InvalidOperationException($"SB_Initialize 失败，返回码 {num}");
				}
				_sdkInitialized = true;
			}
		}
	}

	public static bool IsAvailable()
	{
		try
		{
			string text = SB_GetVersion();
			SimpleLogger.Info("ScreenBroadcastSDK v" + text + " loaded");
			return true;
		}
		catch (DllNotFoundException ex)
		{
			string baseDirectory = AppContext.BaseDirectory;
			string[] array = new string[6] { "ScreenBroadcastSDK.dll", "SDL2.dll", "avcodec-62.dll", "avutil-60.dll", "swscale-9.dll", "swresample-6.dll" };
			foreach (string text2 in array)
			{
				if (!File.Exists(Path.Combine(baseDirectory, text2)))
				{
					SimpleLogger.Warn("SDK 依赖缺失: " + text2);
				}
			}
			SimpleLogger.Warn("SDK DLL 加载失败: " + ex.Message);
			return false;
		}
		catch (EntryPointNotFoundException ex2)
		{
			SimpleLogger.Warn("SDK 入口点未找到: " + ex2.Message);
			return false;
		}
		catch (BadImageFormatException ex3)
		{
			SimpleLogger.Warn("SDK 位数不匹配(x86/x64)，无法加载: " + ex3.Message);
			return false;
		}
		catch (Exception ex4)
		{
			SimpleLogger.Warn("SDK 检测失败: " + ex4.Message);
			return false;
		}
	}
}
