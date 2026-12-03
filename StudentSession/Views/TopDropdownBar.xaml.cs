using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace StudentAgent.Views;

public partial class TopDropdownBar : Window
{
	private bool _isShown;

	private bool _isBroadcastMode;

	private bool _isExamMode;

	private readonly System.Threading.Timer _hoverCheckTimer;

	private readonly System.Threading.Timer _topmostReassertTimer;

	private bool _isSuspended;

	private const int GWL_EXSTYLE = -20;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WS_EX_APPWINDOW = 262144;




	public static TopDropdownBar? Instance { get; private set; }

	public bool IsSuspended
	{
		get
		{
			return _isSuspended;
		}
		set
		{
			if (_isSuspended != value)
			{
				_isSuspended = value;
				if (_isSuspended)
				{
					SlideUp();
				}
				this.OnSuspendedChanged?.Invoke(_isSuspended);
			}
		}
	}

	public event Action? OnHandRaise;

	public event Action? OnChatOpen;

	public event Action? OnFileOpen;

	public event Action<bool>? OnSuspendedChanged;

	public TopDropdownBar()
	{
		Instance = this;
		InitializeComponent();
		base.Width = SystemParameters.PrimaryScreenWidth;
		base.Left = 0.0;
		base.Top = -44.0;
		base.MouseEnter += delegate
		{
			if (!IsSuspended && !_isBroadcastMode && !_isExamMode)
			{
				SlideDown();
			}
		};
		base.MouseLeave += delegate
		{
			SlideUp();
		};
		_hoverCheckTimer = new System.Threading.Timer(CheckMousePosition, null, 500, 200);
		_topmostReassertTimer = new System.Threading.Timer(delegate
		{
			base.Dispatcher.Invoke(delegate
			{
				if (base.IsVisible && !_isBroadcastMode && !_isExamMode)
				{
					base.Topmost = false;
					base.Topmost = true;
				}
			});
		}, null, 3000, 3000);
		base.Loaded += delegate
		{
			SlideDown();
			DispatcherTimer autoHideTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(3.0)
			};
			autoHideTimer.Tick += delegate
			{
				autoHideTimer.Stop();
				if (!base.IsMouseOver)
				{
					SlideUp();
				}
			};
			autoHideTimer.Start();
		};
		base.PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
			if (Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F10)
			{
				e.Handled = true;
				if (System.Windows.Application.Current?.MainWindow is MainWindow mainWindow)
				{
					mainWindow.TryOpenSettings();
				}
			}
		};
	}

	private void CheckMousePosition(object? state)
	{
		if (_isBroadcastMode || _isExamMode || IsSuspended)
		{
			return;
		}
		try
		{
			base.Dispatcher.Invoke(delegate
			{
				if (base.IsLoaded && PresentationSource.FromVisual(this) != null && System.Windows.Forms.Cursor.Position.Y <= 4 && !_isShown)
				{
					SlideDown();
				}
			});
		}
		catch
		{
		}
	}

	public void UpdateStatus(bool connected)
	{
		base.Dispatcher.Invoke(delegate
		{
			StatusText.Text = (connected ? "已连接" : "未连接");
			StatusText.Foreground = (connected ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(239, 68, 68)));
		});
	}

	public void UpdateStatusText(string text, bool connected)
	{
		base.Dispatcher.Invoke(delegate
		{
			StatusText.Text = text;
			StatusText.Foreground = (connected ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(239, 68, 68)));
		});
	}

	private void SlideDown()
	{
		if (!_isShown)
		{
			_isShown = true;
			DoubleAnimation animation = new DoubleAnimation(-44.0, 0.0, TimeSpan.FromMilliseconds(200.0))
			{
				EasingFunction = new QuadraticEase
				{
					EasingMode = EasingMode.EaseOut
				}
			};
			BeginAnimation(Window.TopProperty, animation);
		}
	}

	private void SlideUp()
	{
		if (_isShown)
		{
			_isShown = false;
			DoubleAnimation animation = new DoubleAnimation(0.0, -44.0, TimeSpan.FromMilliseconds(200.0))
			{
				EasingFunction = new QuadraticEase
				{
					EasingMode = EasingMode.EaseIn
				}
			};
			BeginAnimation(Window.TopProperty, animation);
		}
	}

	private void HandRaise_Click(object sender, RoutedEventArgs e)
	{
		this.OnHandRaise?.Invoke();
	}

	private void Chat_Click(object sender, RoutedEventArgs e)
	{
		this.OnChatOpen?.Invoke();
	}

	private void File_Click(object sender, RoutedEventArgs e)
	{
		this.OnFileOpen?.Invoke();
	}

	private void Hide_Click(object sender, RoutedEventArgs e)
	{
		IsSuspended = true;
	}

	public void SetBroadcastMode(bool isBroadcasting)
	{
		base.Dispatcher.Invoke(delegate
		{
			_isBroadcastMode = isBroadcasting;
			if (isBroadcasting)
			{
				SlideUp();
				Hide();
			}
			else if (!_isExamMode)
			{
				Show();
			}
		});
	}

	public static void SetExamMode(bool isExam)
	{
		Instance?.SetExamModeInternal(isExam);
	}

	public void SetExamModeInternal(bool isExam)
	{
		base.Dispatcher.Invoke(delegate
		{
			_isExamMode = isExam;
			if (isExam)
			{
				SlideUp();
				Hide();
			}
			else if (!_isBroadcastMode)
			{
				Show();
			}
		});
	}

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		nint handle = new WindowInteropHelper(this).Handle;
		if (handle != IntPtr.Zero)
		{
			int windowLong = GetWindowLong(handle, -20);
			windowLong = (windowLong | 0x80) & -262145;
			SetWindowLong(handle, -20, windowLong);
		}
	}

	protected override void OnClosed(EventArgs e)
	{
		if (Instance == this)
		{
			Instance = null;
		}
		_hoverCheckTimer.Dispose();
		_topmostReassertTimer.Dispose();
		base.OnClosed(e);
	}

}
