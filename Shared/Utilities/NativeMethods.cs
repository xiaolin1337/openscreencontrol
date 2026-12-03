using System;
using System.Runtime.InteropServices;

namespace Shared.Utilities;

public static class NativeMethods
{
	public const int HWND_BROADCAST = 65535;

	public static readonly int WM_SHOWAPP = RegisterWindowMessage("WM_SHOWAPP_CLASSROOM");

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegisterWindowMessage(string lpString);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint hwnd, int msg, nint wParam, nint lParam);

	public static void BroadcastActivateMessage()
	{
		PostMessage(65535, WM_SHOWAPP, IntPtr.Zero, IntPtr.Zero);
	}
}
