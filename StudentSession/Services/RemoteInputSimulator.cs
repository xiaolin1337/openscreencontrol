using System;
using System.Runtime.InteropServices;
using Shared.Models;
using Shared.Utilities;

namespace StudentAgent.Services;

public static class RemoteInputSimulator
{
	private struct INPUT
	{
		public uint type;

		public INPUTUNION u;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct INPUTUNION
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;
	}

	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public int mouseData;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private const int SM_CXSCREEN = 0;

	private const int SM_CYSCREEN = 1;

	private const uint INPUT_MOUSE = 0u;

	private const uint INPUT_KEYBOARD = 1u;

	private const uint MOUSEEVENTF_MOVE = 1u;

	private const uint MOUSEEVENTF_LEFTDOWN = 2u;

	private const uint MOUSEEVENTF_LEFTUP = 4u;

	private const uint MOUSEEVENTF_RIGHTDOWN = 8u;

	private const uint MOUSEEVENTF_RIGHTUP = 16u;

	private const uint MOUSEEVENTF_MIDDLEDOWN = 32u;

	private const uint MOUSEEVENTF_MIDDLEUP = 64u;

	private const uint MOUSEEVENTF_WHEEL = 2048u;

	private const uint MOUSEEVENTF_ABSOLUTE = 32768u;

	private const uint KEYEVENTF_EXTENDEDKEY = 1u;

	private const uint KEYEVENTF_KEYUP = 2u;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int X, int Y);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll")]
	private static extern uint MapVirtualKey(uint uCode, uint uMapType);

	public static void HandleInput(RemoteControlInputMessage msg)
	{
		try
		{
			switch (msg.InputType)
			{
			case RemoteInputType.MouseMove:
				SimulateMouseMove(msg.RelativeX, msg.RelativeY);
				break;
			case RemoteInputType.MouseDown:
				SimulateMouseMove(msg.RelativeX, msg.RelativeY);
				SimulateMouseButton(msg.MouseButton, down: true);
				break;
			case RemoteInputType.MouseUp:
				SimulateMouseMove(msg.RelativeX, msg.RelativeY);
				SimulateMouseButton(msg.MouseButton, down: false);
				break;
			case RemoteInputType.MouseWheel:
				SimulateMouseMove(msg.RelativeX, msg.RelativeY);
				SimulateMouseWheel(msg.WheelDelta);
				break;
			case RemoteInputType.KeyDown:
				SimulateKey((ushort)msg.VirtualKeyCode, keyUp: false);
				break;
			case RemoteInputType.KeyUp:
				SimulateKey((ushort)msg.VirtualKeyCode, keyUp: true);
				break;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("远程输入模拟失败", ex);
		}
	}

	private static void SimulateMouseMove(double relativeX, double relativeY)
	{
		int systemMetrics = GetSystemMetrics(0);
		int systemMetrics2 = GetSystemMetrics(1);
		int x = (int)(relativeX * (double)systemMetrics);
		int y = (int)(relativeY * (double)systemMetrics2);
		SetCursorPos(x, y);
	}

	private static void SimulateMouseButton(int button, bool down)
	{
		uint dwFlags = button switch
		{
			1 => down ? 8u : 16u, 
			2 => down ? 32u : 64u, 
			_ => down ? 2u : 4u, 
		};
		INPUT iNPUT = new INPUT
		{
			type = 0u,
			u = new INPUTUNION
			{
				mi = new MOUSEINPUT
				{
					dwFlags = dwFlags
				}
			}
		};
		SendInput(1u, new INPUT[1] { iNPUT }, Marshal.SizeOf<INPUT>());
	}

	private static void SimulateMouseWheel(int delta)
	{
		INPUT iNPUT = new INPUT
		{
			type = 0u,
			u = new INPUTUNION
			{
				mi = new MOUSEINPUT
				{
					dwFlags = 2048u,
					mouseData = delta
				}
			}
		};
		SendInput(1u, new INPUT[1] { iNPUT }, Marshal.SizeOf<INPUT>());
	}

	private static bool IsExtendedKey(ushort vk)
	{
		if ((vk < 33 || vk > 40) && vk != 45 && vk != 46 && vk != 91 && vk != 92 && vk != 93 && vk != 111 && vk != 144 && vk != 163)
		{
			return vk == 165;
		}
		return true;
	}

	private static void SimulateKey(ushort vk, bool keyUp)
	{
		uint num = (keyUp ? 2u : 0u);
		if (IsExtendedKey(vk))
		{
			num |= 1;
		}
		ushort wScan = (ushort)MapVirtualKey(vk, 0u);
		INPUT iNPUT = new INPUT
		{
			type = 1u,
			u = new INPUTUNION
			{
				ki = new KEYBDINPUT
				{
					wVk = vk,
					wScan = wScan,
					dwFlags = num
				}
			}
		};
		SendInput(1u, new INPUT[1] { iNPUT }, Marshal.SizeOf<INPUT>());
	}
}
