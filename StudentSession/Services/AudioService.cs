using System;
using System.Runtime.InteropServices;
using Shared.Utilities;

namespace StudentAgent.Services;

public static class AudioService
{
	[ComImport]
	[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
	private class MMDeviceEnumerator
	{
	}

	private enum EDataFlow
	{
		eRender,
		eCapture
	}

	private enum ERole
	{
		eConsole,
		eMultimedia,
		eCommunications
	}

	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDeviceEnumerator
	{
		int NotImpl1();

		int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppDevice);
	}

	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDevice
	{
		int Activate(ref Guid iid, int dwClsCtx, nint pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
	}

	[Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioEndpointVolume
	{
		int RegisterControlChangeNotify(nint pNotify);

		int UnregisterControlChangeNotify(nint pNotify);

		int GetChannelCount(out int pnChannelCount);

		int SetMasterVolumeLevel(float fLevelDB, Guid pguidEventContext);

		int SetMasterVolumeLevelScalar(float fLevel, Guid pguidEventContext);

		int GetMasterVolumeLevel(out float pfLevelDB);

		int GetMasterVolumeLevelScalar(out float pfLevel);

		int SetChannelVolumeLevel(int nChannel, float fLevelDB, Guid pguidEventContext);

		int SetChannelVolumeLevelScalar(int nChannel, float fLevel, Guid pguidEventContext);

		int GetChannelVolumeLevel(int nChannel, out float pfLevelDB);

		int GetChannelVolumeLevelScalar(int nChannel, out float pfLevel);

		int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, Guid pguidEventContext);

		int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
	}

	public static void SetSystemMute(bool mute)
	{
		try
		{
			((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out IMMDevice ppDevice);
			Guid iid = typeof(IAudioEndpointVolume).GUID;
			ppDevice.Activate(ref iid, 0, IntPtr.Zero, out object ppInterface);
			((IAudioEndpointVolume)ppInterface).SetMute(mute, Guid.Empty);
			SimpleLogger.Info($"系统静音设置: {mute}");
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("设置系统静音失败", ex);
		}
	}

	public static void SetSystemVolume(float level)
	{
		try
		{
			((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out IMMDevice ppDevice);
			Guid iid = typeof(IAudioEndpointVolume).GUID;
			ppDevice.Activate(ref iid, 0, IntPtr.Zero, out object ppInterface);
			((IAudioEndpointVolume)ppInterface).SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), Guid.Empty);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("设置系统音量失败", ex);
		}
	}
}
