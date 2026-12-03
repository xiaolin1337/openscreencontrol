using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace StudentAgent.Views;

internal class BroadcastRenderHost : HwndHost
{
	private const int WS_CHILD = 1073741824;

	private const int WS_VISIBLE = 268435456;

	private const int WS_CLIPCHILDREN = 33554432;

	public nint ChildHwnd { get; private set; }

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint CreateWindowEx(int dwExStyle, string lpClassName, string lpWindowName, int dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool DestroyWindow(nint hWnd);

	protected override HandleRef BuildWindowCore(HandleRef hwndParent)
	{
		int num = (int)base.ActualWidth;
		int num2 = (int)base.ActualHeight;
		if (num <= 0)
		{
			num = 1920;
		}
		if (num2 <= 0)
		{
			num2 = 1080;
		}
		ChildHwnd = CreateWindowEx(0, "STATIC", "", 1375731712, 0, 0, num, num2, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
		return new HandleRef(this, ChildHwnd);
	}

	protected override void DestroyWindowCore(HandleRef hwnd)
	{
		if (hwnd.Handle != IntPtr.Zero)
		{
			DestroyWindow(hwnd.Handle);
		}
		ChildHwnd = IntPtr.Zero;
	}
}
