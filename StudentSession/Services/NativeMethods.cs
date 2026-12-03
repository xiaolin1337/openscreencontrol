using System.Runtime.InteropServices;
using System.Text;

namespace StudentAgent.Services;

internal static class NativeMethods
{
	public struct LASTINPUTINFO
	{
		public uint cbSize;

		public uint dwTime;
	}

	[DllImport("user32.dll")]
	public static extern nint GetForegroundWindow();

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	public static extern int GetWindowText(nint hWnd, StringBuilder text, int count);

	[DllImport("user32.dll")]
	public static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll")]
	public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
}
