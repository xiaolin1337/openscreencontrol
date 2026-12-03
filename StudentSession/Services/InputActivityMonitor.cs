using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Shared.Utilities;

namespace StudentAgent.Services;

public class InputActivityMonitor : IDisposable
{
	private delegate nint HookProc(int nCode, nint wParam, nint lParam);

	private struct MSLLHOOKSTRUCT
	{
		public int X;

		public int Y;

		public uint mouseData;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct KBDLLHOOKSTRUCT
	{
		public uint vkCode;

		public uint scanCode;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private const int WindowSeconds = 300;

	private DateTime _lastWarningTime = DateTime.MinValue;

	private nint _mouseHook;

	private nint _keyboardHook;

	private readonly HookProc _mouseProc;

	private readonly HookProc _keyboardProc;

	private readonly Queue<DateTime> _mouseClicks = new Queue<DateTime>();

	private readonly Queue<DateTime> _mouseClicksLast5Sec = new Queue<DateTime>();

	private readonly Queue<DateTime> _keyPresses = new Queue<DateTime>();

	private readonly object _lock = new object();

	private readonly Queue<(DateTime Time, int X, int Y)> _mousePositions = new Queue<(DateTime, int, int)>();

	private const int WM_MOUSEMOVE = 512;

	private DateTime _lastMoveRecord = DateTime.MinValue;

	private const int MoveSampleIntervalMs = 200;

	private readonly Queue<double> _eventIntervals = new Queue<double>();

	private DateTime _lastEventTime = DateTime.MinValue;

	private const int MaxIntervals = 60;

	private readonly Queue<(DateTime Time, int X, int Y)> _clickPositions = new Queue<(DateTime, int, int)>();

	private readonly Queue<(DateTime Time, int Vk)> _keyHistory = new Queue<(DateTime, int)>();

	private readonly Dictionary<int, int> _keyFrequencies = new Dictionary<int, int>();

	private const uint LLKHF_INJECTED = 16u;

	private const uint LLMHF_INJECTED = 1u;

	private readonly Queue<DateTime> _injectedKeyEvents = new Queue<DateTime>();

	private readonly Queue<DateTime> _injectedMouseEvents = new Queue<DateTime>();

	private readonly Queue<DateTime> _toggleKeyEvents = new Queue<DateTime>();

	private static readonly HashSet<uint> s_toggleVkCodes = new HashSet<uint> { 145u, 20u, 144u, 45u };

	private int _mouseMinX = int.MaxValue;

	private int _mouseMaxX = int.MinValue;

	private int _mouseMinY = int.MaxValue;

	private int _mouseMaxY = int.MinValue;

	private DateTime _mouseBoundWindowStart = DateTime.UtcNow;

	private readonly Dictionary<int, DateTime> _keyDownTimes = new Dictionary<int, DateTime>();

	private readonly List<double> _keyHoldDurations = new List<double>();

	private const int MaxHoldSamples = 60;

	private const int WH_MOUSE_LL = 14;

	private const int WH_KEYBOARD_LL = 13;

	private const int WM_LBUTTONDOWN = 513;

	private const int WM_RBUTTONDOWN = 516;

	private const int WM_MBUTTONDOWN = 519;

	private const int WM_KEYDOWN = 256;

	private const int WM_KEYUP = 257;

	public bool EnableClickFrequencyDetection { get; set; } = true;

	public int PeakClicksThreshold { get; set; } = 6;

	public int PeakClicks5SecThreshold { get; set; } = 15;

	public event Action? PeakClicksWarningTriggered;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("kernel32.dll")]
	private static extern nint GetModuleHandle(string? lpModuleName);

	public InputActivityMonitor()
	{
		_mouseProc = MouseHookCallback;
		_keyboardProc = KeyboardHookCallback;
	}

	public void Start()
	{
		if (_mouseHook != IntPtr.Zero || _keyboardHook != IntPtr.Zero)
		{
			SimpleLogger.Info("InputActivityMonitor 已在运行，跳过重复挂钩");
			return;
		}
		nint moduleHandle = GetModuleHandle(null);
		_mouseHook = SetWindowsHookEx(14, _mouseProc, moduleHandle, 0u);
		_keyboardHook = SetWindowsHookEx(13, _keyboardProc, moduleHandle, 0u);
		SimpleLogger.Info("InputActivityMonitor 已启动");
	}

	private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0)
		{
			int num = ((IntPtr)wParam).ToInt32();
			if (num == 513 || num == 516 || num == 519 || num == 512)
			{
				DateTime utcNow = DateTime.UtcNow;
				if (num == 512 && (utcNow - _lastMoveRecord).TotalMilliseconds < 200.0)
				{
					return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
				}
				MSLLHOOKSTRUCT mSLLHOOKSTRUCT = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
				bool flag = (mSLLHOOKSTRUCT.flags & 1) != 0;
				switch (num)
				{
				case 513:
				case 516:
				case 519:
					lock (_lock)
					{
						if (!flag)
						{
							_mouseClicks.Enqueue(utcNow);
							PurgeOld(_mouseClicks);
							if (EnableClickFrequencyDetection)
							{
								_mouseClicksLast5Sec.Enqueue(utcNow);
								DateTime dateTime = utcNow.AddSeconds(-5.0);
								while (_mouseClicksLast5Sec.Count > 0 && _mouseClicksLast5Sec.Peek() < dateTime)
								{
									_mouseClicksLast5Sec.Dequeue();
								}
								int count = _mouseClicksLast5Sec.Count;
								DateTime oneSecondAgo = utcNow.AddSeconds(-1.0);
								if ((_mouseClicksLast5Sec.Count((DateTime t) => t >= oneSecondAgo) >= PeakClicksThreshold || count >= PeakClicks5SecThreshold) && (utcNow - _lastWarningTime).TotalSeconds >= 30.0)
								{
									_lastWarningTime = utcNow;
									Task.Run(delegate
									{
										this.PeakClicksWarningTriggered?.Invoke();
									});
								}
							}
							_clickPositions.Enqueue((utcNow, mSLLHOOKSTRUCT.X, mSLLHOOKSTRUCT.Y));
						}
						RecordEventInterval(utcNow);
						if (flag)
						{
							_injectedMouseEvents.Enqueue(utcNow);
						}
					}
					break;
				case 512:
					_lastMoveRecord = utcNow;
					lock (_lock)
					{
						_mousePositions.Enqueue((utcNow, mSLLHOOKSTRUCT.X, mSLLHOOKSTRUCT.Y));
						if ((utcNow - _mouseBoundWindowStart).TotalSeconds > 300.0)
						{
							_mouseMinX = (_mouseMaxX = mSLLHOOKSTRUCT.X);
							_mouseMinY = (_mouseMaxY = mSLLHOOKSTRUCT.Y);
							_mouseBoundWindowStart = utcNow;
							break;
						}
						if (mSLLHOOKSTRUCT.X < _mouseMinX)
						{
							_mouseMinX = mSLLHOOKSTRUCT.X;
						}
						if (mSLLHOOKSTRUCT.X > _mouseMaxX)
						{
							_mouseMaxX = mSLLHOOKSTRUCT.X;
						}
						if (mSLLHOOKSTRUCT.Y < _mouseMinY)
						{
							_mouseMinY = mSLLHOOKSTRUCT.Y;
						}
						if (mSLLHOOKSTRUCT.Y > _mouseMaxY)
						{
							_mouseMaxY = mSLLHOOKSTRUCT.Y;
						}
					}
					break;
				}
			}
		}
		return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
	}

	private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0)
		{
			int num = ((IntPtr)wParam).ToInt32();
			if (num == 256 || num == 257)
			{
				KBDLLHOOKSTRUCT kBDLLHOOKSTRUCT = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
				DateTime utcNow = DateTime.UtcNow;
				int vkCode = (int)kBDLLHOOKSTRUCT.vkCode;
				bool flag = (kBDLLHOOKSTRUCT.flags & 0x10) != 0;
				switch (num)
				{
				case 256:
					lock (_lock)
					{
						if (!flag)
						{
							_keyPresses.Enqueue(utcNow);
							PurgeOld(_keyPresses);
							_keyHistory.Enqueue((utcNow, vkCode));
							_keyFrequencies[vkCode] = _keyFrequencies.GetValueOrDefault(vkCode) + 1;
							PurgeOldKeys(utcNow);
							_keyDownTimes[vkCode] = utcNow;
						}
						RecordEventInterval(utcNow);
						if (flag)
						{
							_injectedKeyEvents.Enqueue(utcNow);
						}
						if (s_toggleVkCodes.Contains(kBDLLHOOKSTRUCT.vkCode))
						{
							_toggleKeyEvents.Enqueue(utcNow);
						}
					}
					break;
				case 257:
					lock (_lock)
					{
						if (flag || !_keyDownTimes.TryGetValue(vkCode, out var value))
						{
							break;
						}
						_keyDownTimes.Remove(vkCode);
						double totalMilliseconds = (utcNow - value).TotalMilliseconds;
						if (totalMilliseconds >= 1.0 && totalMilliseconds <= 30000.0)
						{
							_keyHoldDurations.Add(totalMilliseconds);
							if (_keyHoldDurations.Count > 60)
							{
								_keyHoldDurations.RemoveAt(0);
							}
						}
					}
					break;
				}
			}
		}
		return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
	}

	private void RecordEventInterval(DateTime now)
	{
		if (_lastEventTime != DateTime.MinValue)
		{
			double totalMilliseconds = (now - _lastEventTime).TotalMilliseconds;
			_eventIntervals.Enqueue(totalMilliseconds);
			while (_eventIntervals.Count > 60)
			{
				_eventIntervals.Dequeue();
			}
		}
		_lastEventTime = now;
	}

	private void PurgeOldKeys(DateTime now)
	{
		DateTime dateTime = now.AddSeconds(-300.0);
		while (_keyHistory.Count > 0 && _keyHistory.Peek().Time < dateTime)
		{
			(DateTime, int) tuple = _keyHistory.Dequeue();
			if (_keyFrequencies.TryGetValue(tuple.Item2, out var value))
			{
				if (value <= 1)
				{
					_keyFrequencies.Remove(tuple.Item2);
				}
				else
				{
					_keyFrequencies[tuple.Item2] = value - 1;
				}
			}
		}
	}

	public int GetMouseClickCount()
	{
		lock (_lock)
		{
			PurgeOld(_mouseClicks);
			return _mouseClicks.Count;
		}
	}

	public int GetMouseClickCountWithin(int seconds)
	{
		if (seconds <= 0)
		{
			return 0;
		}
		lock (_lock)
		{
			PurgeOld(_mouseClicks);
			DateTime cutoff = DateTime.UtcNow.AddSeconds(-seconds);
			return _mouseClicks.Count((DateTime t) => t >= cutoff);
		}
	}

	public int GetPeakClicksPerSecond()
	{
		List<DateTime> list;
		lock (_lock)
		{
			PurgeOld(_mouseClicks);
			DateTime cutoff = DateTime.UtcNow.AddSeconds(-30.0);
			list = _mouseClicks.Where((DateTime t) => t >= cutoff).ToList();
		}
		if (list.Count == 0)
		{
			return 0;
		}
		int num = 0;
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			int num3 = 0;
			DateTime dateTime = list[num2].AddSeconds(1.0);
			for (int num4 = num2; num4 < list.Count && list[num4] < dateTime; num4++)
			{
				num3++;
			}
			if (num3 > num)
			{
				num = num3;
			}
		}
		return num;
	}

	public int GetKeyPressCount()
	{
		lock (_lock)
		{
			PurgeOld(_keyPresses);
			return _keyPresses.Count;
		}
	}

	public int GetMouseCoveragePercent()
	{
		List<(DateTime, int, int)> list;
		lock (_lock)
		{
			PurgeOldPositions(_mousePositions);
			if (_mousePositions.Count < 5)
			{
				return 0;
			}
			list = _mousePositions.ToList();
		}
		int num = 1920;
		int num2 = 1080;
		try
		{
			num = Screen.PrimaryScreen?.Bounds.Width ?? 1920;
			num2 = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
		}
		catch
		{
		}
		HashSet<int> hashSet = new HashSet<int>();
		int num3 = Math.Max(1, num / 10);
		int num4 = Math.Max(1, num2 / 10);
		foreach (var item in list)
		{
			int num5 = Math.Clamp(item.Item2 / num3, 0, 9);
			int num6 = Math.Clamp(item.Item3 / num4, 0, 9);
			hashSet.Add(num6 * 10 + num5);
		}
		return hashSet.Count * 100 / 100;
	}

	public double GetEventIntervalStdDev()
	{
		double[] array;
		lock (_lock)
		{
			if (_eventIntervals.Count < 10)
			{
				return -1.0;
			}
			array = _eventIntervals.ToArray();
		}
		double mean = array.Average();
		return Math.Sqrt(array.Sum((double v) => (v - mean) * (v - mean)) / (double)array.Length);
	}

	public double GetClickPositionStdDev()
	{
		List<(DateTime, int, int)> source;
		lock (_lock)
		{
			PurgeOldPositions(_clickPositions);
			if (_clickPositions.Count < 5)
			{
				return -1.0;
			}
			source = _clickPositions.ToList();
		}
		double[] array = source.Select<(DateTime, int, int), double>(((DateTime Time, int X, int Y) p) => p.X).ToArray();
		double[] array2 = source.Select<(DateTime, int, int), double>(((DateTime Time, int X, int Y) p) => p.Y).ToArray();
		double meanX = array.Average();
		double meanY = array2.Average();
		return Math.Sqrt(array.Zip(array2, (double x, double y) => (x - meanX) * (x - meanX) + (y - meanY) * (y - meanY)).Average());
	}

	public int GetActiveKeyCount()
	{
		lock (_lock)
		{
			PurgeOldKeys(DateTime.UtcNow);
			return _keyFrequencies.Count;
		}
	}

	public int GetTotalKeyPresses()
	{
		lock (_lock)
		{
			PurgeOldKeys(DateTime.UtcNow);
			return _keyFrequencies.Values.Sum();
		}
	}

	public int GetMouseRangeWidth()
	{
		lock (_lock)
		{
			if (_mouseMaxX == int.MinValue || _mouseMinX == int.MaxValue)
			{
				return 0;
			}
			return Math.Max(0, _mouseMaxX - _mouseMinX);
		}
	}

	public int GetMouseRangeHeight()
	{
		lock (_lock)
		{
			if (_mouseMaxY == int.MinValue || _mouseMinY == int.MaxValue)
			{
				return 0;
			}
			return Math.Max(0, _mouseMaxY - _mouseMinY);
		}
	}

	public float GetDominantKeyRatio()
	{
		lock (_lock)
		{
			PurgeOldKeys(DateTime.UtcNow);
			int num = _keyFrequencies.Values.Sum();
			if (num < 5)
			{
				return -1f;
			}
			return (float)_keyFrequencies.Values.Max() / (float)num;
		}
	}

	public double GetAvgKeyHoldMs()
	{
		double[] source;
		lock (_lock)
		{
			if (_keyHoldDurations.Count < 5)
			{
				return -1.0;
			}
			source = _keyHoldDurations.ToArray();
		}
		return source.Average();
	}

	public int GetInjectedKeyCount()
	{
		lock (_lock)
		{
			PurgeOld(_injectedKeyEvents);
			return _injectedKeyEvents.Count;
		}
	}

	public int GetInjectedMouseCount()
	{
		lock (_lock)
		{
			PurgeOld(_injectedMouseEvents);
			return _injectedMouseEvents.Count;
		}
	}

	public float GetInjectedInputRatio()
	{
		lock (_lock)
		{
			PurgeOld(_injectedKeyEvents);
			PurgeOld(_injectedMouseEvents);
			PurgeOld(_mouseClicks);
			PurgeOld(_keyPresses);
			int num = _injectedKeyEvents.Count + _injectedMouseEvents.Count;
			int num2 = _keyPresses.Count + _mouseClicks.Count;
			if (num2 < 5)
			{
				return -1f;
			}
			return (float)num / (float)num2;
		}
	}

	public float GetToggleKeyRatio()
	{
		lock (_lock)
		{
			PurgeOld(_toggleKeyEvents);
			PurgeOld(_keyPresses);
			int count = _keyPresses.Count;
			if (count < 5)
			{
				return -1f;
			}
			return (float)_toggleKeyEvents.Count / (float)count;
		}
	}

	public double GetEventIntervalCV()
	{
		double[] array;
		lock (_lock)
		{
			if (_eventIntervals.Count < 10)
			{
				return -1.0;
			}
			array = _eventIntervals.ToArray();
		}
		double mean = array.Average();
		if (mean <= 0.0)
		{
			return -1.0;
		}
		return Math.Sqrt(array.Sum((double v) => (v - mean) * (v - mean)) / (double)array.Length) / mean;
	}

	private static void PurgeOld(Queue<DateTime> queue)
	{
		DateTime dateTime = DateTime.UtcNow.AddSeconds(-300.0);
		while (queue.Count > 0 && queue.Peek() < dateTime)
		{
			queue.Dequeue();
		}
	}

	private static void PurgeOldPositions<T>(Queue<(DateTime Time, T, T)> queue) where T : struct
	{
		DateTime dateTime = DateTime.UtcNow.AddSeconds(-300.0);
		while (queue.Count > 0 && queue.Peek().Time < dateTime)
		{
			queue.Dequeue();
		}
	}

	public void ClearInjectedCounters()
	{
		lock (_lock)
		{
			_injectedKeyEvents.Clear();
			_injectedMouseEvents.Clear();
			_toggleKeyEvents.Clear();
		}
	}

	public void ResetMouseClicks()
	{
		lock (_lock)
		{
			_mouseClicks.Clear();
			_mouseClicksLast5Sec.Clear();
			_clickPositions.Clear();
		}
		SimpleLogger.Info("InputActivityMonitor 已重置鼠标点击计数器");
	}

	public void ResetActivityCounters()
	{
		lock (_lock)
		{
			_mouseClicks.Clear();
			_mouseClicksLast5Sec.Clear();
			_clickPositions.Clear();
			_keyPresses.Clear();
			_keyHistory.Clear();
			_keyFrequencies.Clear();
			_eventIntervals.Clear();
			_injectedKeyEvents.Clear();
			_injectedMouseEvents.Clear();
			_toggleKeyEvents.Clear();
			_mousePositions.Clear();
			_keyDownTimes.Clear();
			_keyHoldDurations.Clear();
			_lastEventTime = DateTime.MinValue;
			_lastMoveRecord = DateTime.MinValue;
			_mouseMinX = int.MaxValue;
			_mouseMaxX = int.MinValue;
			_mouseMinY = int.MaxValue;
			_mouseMaxY = int.MinValue;
			_mouseBoundWindowStart = DateTime.UtcNow;
		}
		SimpleLogger.Info("InputActivityMonitor 已重置所有活动计数器");
	}

	public void Dispose()
	{
		if (_mouseHook != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_mouseHook);
			_mouseHook = IntPtr.Zero;
		}
		if (_keyboardHook != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_keyboardHook);
			_keyboardHook = IntPtr.Zero;
		}
	}
}
