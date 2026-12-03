using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Shared.Utilities;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

public partial class ScreenPenWindow : Window
{
	private bool _isHighlighter;

	private bool _isEraser;

	private bool _isWhiteboard;

	private bool _isRealtime;

	private bool _isMapWhiteboard;

	private bool _isSelectMode;

	private bool _isTextTool;

	private bool _isStepTool;

	private bool _isRectTool;

	private bool _isArrowTool;

	private bool _isDrawingShape;

	private System.Windows.Point _shapeStartPoint;

	private Rect? _draggedElementStartRect;

	private System.Windows.Shapes.Rectangle? _activeRectangle;

	private Canvas? _activeArrowGroup;

	private Line? _activeArrowLine;

	private Polygon? _activeArrowHead;

	private int _currentStepNumber = 1;

	private double _currentFontSize = 32.0;

	private double _currentStrokeWidth = 4.0;

	private double _savedPenStrokeWidth = 4.0;

	private double _savedHighlighterStrokeWidth = 20.0;

	private System.Windows.Media.Color _savedPenColor = Colors.Red;

	private int _placedIconCount;

	private readonly MainViewModel? _viewModel;

	private ImageSource? _screenshotImage;

	private ImageBrush? _screenshotBrush;

	private readonly Stack<object> _undoStack = new Stack<object>();

	private bool _isCropping;

	private System.Windows.Point _cropStartPoint;

	private bool _isInCropBoardMode;

	private FrameworkElement? _cropFocusCard;

	private CroppedBitmap? _currentCropBitmap;

	private StrokeCollection? _savedPreCropStrokes;

	private List<UIElement>? _savedPreCropChildren;

	private System.Windows.Media.Brush? _savedPreCropBackground;

	private bool _savedPreCropIsSelectMode;

	private DispatcherTimer? _toastTimer;

	private BitmapSource? _cropBaseBitmap;

	private Border? _sourceSnapIcon;

	private System.Windows.Media.Brush? _sourceSnapOrigBrush;

	private Thickness _sourceSnapOrigThickness;

	private Effect? _sourceSnapOrigEffect;

	private Border? _targetSnapIcon;

	private System.Windows.Media.Brush? _targetSnapOrigBrush;

	private Thickness _targetSnapOrigThickness;

	private Effect? _targetSnapOrigEffect;

	private System.Windows.Point _lastArrowStart;

	private System.Windows.Point _lastArrowEnd;

	private bool _hasLastArrowCoords;

	private FrameworkElement? _draggedElement;

	private System.Windows.Point _dragStartPoint;

	private double _elementStartLeft;

	private double _elementStartTop;

	private bool _isCardDragging;

	private System.Windows.Point _cardDragStartMouse;

	private System.Windows.Point _cardStartOffset;

	private readonly Dictionary<string, System.Windows.Input.Cursor> _cursorCache = new Dictionary<string, System.Windows.Input.Cursor>();

	private Action? _commitActiveEditAction;














































	public static ScreenPenWindow? ActiveInstance { get; private set; }

	public static void Launch(MainViewModel? viewModel)
	{
		if (ActiveInstance != null && ActiveInstance.IsLoaded)
		{
			if (ActiveInstance.WindowState == WindowState.Minimized)
			{
				ActiveInstance.WindowState = WindowState.Normal;
			}
			ActiveInstance.Activate();
			return;
		}
		FloatingToolWindow floating = null;
		foreach (Window window in System.Windows.Application.Current.Windows)
		{
			if (window is FloatingToolWindow { IsVisible: not false } floatingToolWindow)
			{
				floating = floatingToolWindow;
				floating.Hide();
				break;
			}
		}
		try
		{
			ImageSource screenshot = null;
			Screen primaryScreen = Screen.PrimaryScreen;
			if (primaryScreen != null)
			{
				using Bitmap bitmap = new Bitmap(primaryScreen.Bounds.Width, primaryScreen.Bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
				using (Graphics graphics = Graphics.FromImage(bitmap))
				{
					graphics.CopyFromScreen(primaryScreen.Bounds.Location, System.Drawing.Point.Empty, primaryScreen.Bounds.Size);
				}
				using MemoryStream memoryStream = new MemoryStream();
				bitmap.Save(memoryStream, ImageFormat.Png);
				memoryStream.Position = 0L;
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.StreamSource = memoryStream;
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				screenshot = bitmapImage;
			}
			ScreenPenWindow screenPenWindow = new ScreenPenWindow(viewModel, screenshot);
			if (floating != null)
			{
				screenPenWindow.Closed += delegate
				{
					floating.Show();
				};
			}
			screenPenWindow.Show();
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("启动屏幕画笔异常", ex);
			ScreenPenWindow screenPenWindow2 = new ScreenPenWindow(viewModel, null);
			if (floating != null)
			{
				screenPenWindow2.Closed += delegate
				{
					floating.Show();
				};
			}
			screenPenWindow2.Show();
		}
	}

	public ScreenPenWindow()
	{
		InitializeComponent();
		ActiveInstance = this;
		base.Closed += delegate
		{
			if (ActiveInstance == this)
			{
				ActiveInstance = null;
			}
		};
		DrawCanvas.DefaultDrawingAttributes = new DrawingAttributes
		{
			Color = Colors.Red,
			Width = 4.0,
			Height = 4.0,
			StylusTip = StylusTip.Ellipse,
			IsHighlighter = false
		};
		DrawCanvas.UseCustomCursor = true;
		UpdateCursor();
		DrawCanvas.StrokeCollected += DrawCanvas_StrokeCollected;
		UpdateToolUI();
	}

	public ScreenPenWindow(MainViewModel? viewModel, ImageSource? screenshot)
		: this()
	{
		_viewModel = viewModel;
		if (screenshot != null)
		{
			_screenshotImage = screenshot;
			_screenshotBrush = new ImageBrush(screenshot);
			DrawCanvas.Background = _screenshotBrush;
		}
	}

	private void UpdateCursor()
	{
		if (_isSelectMode)
		{
			DrawCanvas.Cursor = ((_isRealtime && !_isInCropBoardMode) ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand);
			return;
		}
		if (_isTextTool)
		{
			DrawCanvas.Cursor = System.Windows.Input.Cursors.IBeam;
			return;
		}
		if (_isStepTool)
		{
			DrawCanvas.Cursor = System.Windows.Input.Cursors.Hand;
			return;
		}
		if (_isRectTool || _isArrowTool)
		{
			DrawCanvas.Cursor = System.Windows.Input.Cursors.Cross;
			return;
		}
		System.Windows.Media.Color color = DrawCanvas.DefaultDrawingAttributes.Color;
		string key = (_isEraser ? "eraser" : (_isHighlighter ? $"hl:{color}" : $"pen:{color}"));
		if (!_cursorCache.TryGetValue(key, out System.Windows.Input.Cursor value))
		{
			value = (_isEraser ? ToolCursors.CreateEraser() : (_isHighlighter ? ToolCursors.CreateHighlighter(color) : ToolCursors.CreatePen(color)));
			_cursorCache[key] = value;
		}
		DrawCanvas.Cursor = value;
	}

	private void ResetSpecialToolsState()
	{
		_isTextTool = false;
		_isStepTool = false;
		_isRectTool = false;
		_isArrowTool = false;
		_isSelectMode = false;
		ClearAllSnapHighlights();
		DrawCanvas.IsHitTestVisible = true;
		if (_isInCropBoardMode)
		{
			DrawCanvas.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F8FAFC"));
		}
		else if (_isRealtime)
		{
			DrawCanvas.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
		}
		DrawCanvas.EditingMode = ((!_isEraser) ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.EraseByStroke);
		UpdateCursor();
		UpdateToolUI();
	}

	private void UpdateToolUI()
	{
		if (PenBtn == null || HighlighterBtn == null || EraserBtn == null || TextToolBtn == null || StepToolBtn == null || RectToolBtn == null || ArrowToolBtn == null)
		{
			return;
		}
		if (ThicknessGroup != null)
		{
			ThicknessGroup.Visibility = ((_isTextTool || _isStepTool || _isEraser || _isSelectMode) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (FontSizeGroup != null)
		{
			FontSizeGroup.Visibility = ((!_isTextTool && !_isStepTool) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (ColorRedRing != null && ColorGreenRing != null && ColorBlueRing != null && ColorYellowRing != null && ColorWhiteRing != null)
		{
			System.Windows.Media.Color color = DrawCanvas.DefaultDrawingAttributes.Color;
			SolidColorBrush solidColorBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8"));
			solidColorBrush.Freeze();
			ColorRedRing.BorderBrush = ((color == Colors.Red) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
			ColorGreenRing.BorderBrush = ((color == Colors.LimeGreen) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
			ColorBlueRing.BorderBrush = ((color == Colors.DodgerBlue) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
			ColorYellowRing.BorderBrush = ((color == Colors.Yellow) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
			ColorWhiteRing.BorderBrush = ((color == Colors.White) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		}
		if (ThinBtn != null && MediumBtn != null && ThickBtn != null)
		{
			ThinBtn.Foreground = System.Windows.Media.Brushes.White;
			MediumBtn.Foreground = System.Windows.Media.Brushes.White;
			ThickBtn.Foreground = System.Windows.Media.Brushes.White;
			SolidColorBrush foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#60A5FA"));
			if (_isHighlighter)
			{
				if (_currentStrokeWidth <= 14.0)
				{
					ThinBtn.Foreground = foreground;
				}
				else if (_currentStrokeWidth >= 26.0)
				{
					ThickBtn.Foreground = foreground;
				}
				else
				{
					MediumBtn.Foreground = foreground;
				}
			}
			else if (_currentStrokeWidth <= 2.5)
			{
				ThinBtn.Foreground = foreground;
			}
			else if (_currentStrokeWidth >= 6.0)
			{
				ThickBtn.Foreground = foreground;
			}
			else
			{
				MediumBtn.Foreground = foreground;
			}
		}
		if (SelectToolBtn != null)
		{
			SelectToolBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		PenBtn.Foreground = System.Windows.Media.Brushes.White;
		HighlighterBtn.Foreground = System.Windows.Media.Brushes.White;
		EraserBtn.Foreground = System.Windows.Media.Brushes.White;
		TextToolBtn.Foreground = System.Windows.Media.Brushes.White;
		StepToolBtn.Foreground = System.Windows.Media.Brushes.White;
		RectToolBtn.Foreground = System.Windows.Media.Brushes.White;
		ArrowToolBtn.Foreground = System.Windows.Media.Brushes.White;
		if (SelectToolBtn != null)
		{
			SelectToolBtn.IsEnabled = true;
			SelectToolBtn.Opacity = 1.0;
			SelectToolBtn.ToolTip = (_isRealtime ? "穿透移动模式 (鼠标直接操作桌面)" : "选择并拖动图元/图标 (不画线)");
		}
		bool flag = !_isRealtime || _isInCropBoardMode;
		if (TextToolBtn != null)
		{
			TextToolBtn.IsEnabled = flag;
			TextToolBtn.Opacity = (flag ? 1.0 : 0.35);
			TextToolBtn.ToolTip = (flag ? "文本输入框" : "实时模式下不可用");
		}
		if (StepToolBtn != null)
		{
			StepToolBtn.IsEnabled = flag;
			StepToolBtn.Opacity = (flag ? 1.0 : 0.35);
			StepToolBtn.ToolTip = (flag ? "点击添加自增步骤序号标记" : "实时模式下不可用");
		}
		if (RectToolBtn != null)
		{
			RectToolBtn.IsEnabled = flag;
			RectToolBtn.Opacity = (flag ? 1.0 : 0.35);
			RectToolBtn.ToolTip = (flag ? "矩形框" : "实时模式下不可用");
		}
		if (ArrowToolBtn != null)
		{
			ArrowToolBtn.IsEnabled = flag;
			ArrowToolBtn.Opacity = (flag ? 1.0 : 0.35);
			ArrowToolBtn.ToolTip = (flag ? "指向箭头" : "实时模式下不可用");
		}
		if (IconToolBtn != null)
		{
			IconToolBtn.IsEnabled = flag;
			IconToolBtn.Opacity = (flag ? 1.0 : 0.35);
			IconToolBtn.ToolTip = (flag ? "电脑/服务器等常用教学图标贴纸" : "实时模式下不可用");
		}
		if (FontSmallBtn != null && FontMediumBtn != null && FontLargeBtn != null)
		{
			FontSmallBtn.Foreground = System.Windows.Media.Brushes.White;
			FontMediumBtn.Foreground = System.Windows.Media.Brushes.White;
			FontLargeBtn.Foreground = System.Windows.Media.Brushes.White;
			if (_currentFontSize <= 24.0)
			{
				FontSmallBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#60A5FA"));
			}
			else if (_currentFontSize >= 40.0)
			{
				FontLargeBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#60A5FA"));
			}
			else
			{
				FontMediumBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#60A5FA"));
			}
		}
		SolidColorBrush foreground2 = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#60A5FA"));
		if (_isSelectMode)
		{
			if (SelectToolBtn != null)
			{
				SelectToolBtn.Foreground = foreground2;
			}
		}
		else if (_isTextTool)
		{
			if (TextToolBtn != null)
			{
				TextToolBtn.Foreground = foreground2;
			}
		}
		else if (_isStepTool)
		{
			if (StepToolBtn != null)
			{
				StepToolBtn.Foreground = foreground2;
			}
		}
		else if (_isRectTool)
		{
			if (RectToolBtn != null)
			{
				RectToolBtn.Foreground = foreground2;
			}
		}
		else if (_isArrowTool)
		{
			if (ArrowToolBtn != null)
			{
				ArrowToolBtn.Foreground = foreground2;
			}
		}
		else if (_isEraser)
		{
			if (EraserBtn != null)
			{
				EraserBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F87171"));
			}
		}
		else if (_isHighlighter)
		{
			HighlighterBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FACC15"));
		}
		else
		{
			PenBtn.Foreground = foreground2;
		}
	}

	private void FontSizeBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: string tag } && double.TryParse(tag, out var result))
		{
			_currentFontSize = result;
			UpdateToolUI();
		}
	}

	private void SelectTool_Click(object sender, RoutedEventArgs e)
	{
		if (_isSelectMode)
		{
			ResetSpecialToolsState();
		}
		else
		{
			SwitchToSelectMode();
		}
	}

	private void SwitchToSelectMode()
	{
		ExitHighlighterMode();
		_isTextTool = false;
		_isStepTool = false;
		_isRectTool = false;
		_isArrowTool = false;
		_isEraser = false;
		_isSelectMode = true;
		DrawCanvas.EditingMode = InkCanvasEditingMode.None;
		if (_isRealtime && !_isInCropBoardMode)
		{
			DrawCanvas.IsHitTestVisible = false;
			DrawCanvas.Background = System.Windows.Media.Brushes.Transparent;
			DrawCanvas.Cursor = System.Windows.Input.Cursors.Arrow;
		}
		else
		{
			DrawCanvas.IsHitTestVisible = true;
			DrawCanvas.Cursor = System.Windows.Input.Cursors.Hand;
		}
		UpdateToolUI();
	}

	private void MapWhiteboard_Click(object sender, RoutedEventArgs e)
	{
		if (_isInCropBoardMode)
		{
			ExitCropBoardMode(restoreCanvas: false);
		}
		_isMapWhiteboard = true;
		_isWhiteboard = false;
		_isRealtime = false;
		if (MapLayer != null)
		{
			MapLayer.Visibility = Visibility.Visible;
		}
		ResetSpecialToolsState();
		DrawCanvas.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
		if (MapWhiteboardBtn != null)
		{
			MapWhiteboardBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
		}
		if (WhiteboardBtn != null)
		{
			WhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		if (RealtimeBtn != null)
		{
			RealtimeBtn.Foreground = System.Windows.Media.Brushes.White;
		}
	}

	private void Whiteboard_Click(object sender, RoutedEventArgs e)
	{
		if (_isInCropBoardMode)
		{
			ExitCropBoardMode(restoreCanvas: false);
		}
		_isWhiteboard = true;
		_isRealtime = false;
		_isMapWhiteboard = false;
		DrawCanvas.IsHitTestVisible = true;
		if (MapLayer != null)
		{
			MapLayer.Visibility = Visibility.Collapsed;
		}
		ResetSpecialToolsState();
		DrawCanvas.Background = System.Windows.Media.Brushes.White;
		WhiteboardBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
		RealtimeBtn.Foreground = System.Windows.Media.Brushes.White;
		if (MapWhiteboardBtn != null)
		{
			MapWhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		}
	}

	private async void Realtime_Click(object sender, RoutedEventArgs e)
	{
		if (_isInCropBoardMode)
		{
			ExitCropBoardMode(restoreCanvas: false);
		}
		if (_isRealtime)
		{
			await SwitchToFreezeModeAsync();
			return;
		}
		_isRealtime = true;
		_isWhiteboard = false;
		_isMapWhiteboard = false;
		if (MapLayer != null)
		{
			MapLayer.Visibility = Visibility.Collapsed;
		}
		RealtimeBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
		RealtimeBtn.ToolTip = "实时模式进行中 (点击可取消并冻结当前桌面)";
		WhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		if (MapWhiteboardBtn != null)
		{
			MapWhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		SwitchToSelectMode();
	}

	private async Task SwitchToFreezeModeAsync()
	{
		_isRealtime = false;
		_isWhiteboard = false;
		_isMapWhiteboard = false;
		if (RealtimeBtn != null)
		{
			RealtimeBtn.Foreground = System.Windows.Media.Brushes.White;
			RealtimeBtn.ToolTip = "实时标注 (动态透传)";
		}
		if (WhiteboardBtn != null)
		{
			WhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		if (MapWhiteboardBtn != null)
		{
			MapWhiteboardBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		if (MapLayer != null)
		{
			MapLayer.Visibility = Visibility.Collapsed;
		}
		Visibility oldVis = base.Visibility;
		base.Visibility = Visibility.Hidden;
		await base.Dispatcher.InvokeAsync(delegate
		{
		}, DispatcherPriority.ApplicationIdle);
		await Task.Delay(50);
		BitmapSource latestScreenshot = CaptureCurrentScreen();
		base.Visibility = oldVis;
		Activate();
		base.Topmost = true;
		Focus();
		await base.Dispatcher.InvokeAsync(delegate
		{
		}, DispatcherPriority.Render);
		if (latestScreenshot != null)
		{
			_screenshotImage = latestScreenshot;
			_screenshotBrush = new ImageBrush(latestScreenshot);
			DrawCanvas.Background = _screenshotBrush;
		}
		else if (_screenshotBrush != null)
		{
			DrawCanvas.Background = _screenshotBrush;
		}
		ResetSpecialToolsState();
		Pen_Click(this, new RoutedEventArgs());
		ShowToast("已取消实时，切换为桌面冻结模式", "❄\ufe0f");
	}

	private void ExitHighlighterMode()
	{
		if (_isHighlighter)
		{
			_isHighlighter = false;
			double num = (_currentStrokeWidth = ((_savedPenStrokeWidth > 0.0) ? _savedPenStrokeWidth : 4.0));
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			drawingAttributes.IsHighlighter = false;
			drawingAttributes.Width = num;
			drawingAttributes.Height = num;
			drawingAttributes.Color = _savedPenColor;
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		}
	}

	private void Pen_Click(object sender, RoutedEventArgs e)
	{
		ResetSpecialToolsState();
		ExitHighlighterMode();
		_isEraser = false;
		DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
		DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
		drawingAttributes.IsHighlighter = false;
		drawingAttributes.Color = _savedPenColor;
		drawingAttributes.Width = _savedPenStrokeWidth;
		drawingAttributes.Height = _savedPenStrokeWidth;
		_currentStrokeWidth = _savedPenStrokeWidth;
		DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		UpdateCursor();
		UpdateToolUI();
	}

	private void ColorBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: string tag })
		{
			if (_isEraser)
			{
				_isEraser = false;
				DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
			}
			System.Windows.Media.Color color = tag switch
			{
				"Red" => Colors.Red, 
				"Green" => Colors.LimeGreen, 
				"Blue" => Colors.DodgerBlue, 
				"White" => Colors.White, 
				"Yellow" => Colors.Yellow, 
				_ => Colors.Red, 
			};
			if (!_isHighlighter)
			{
				_savedPenColor = color;
			}
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			drawingAttributes.Color = color;
			drawingAttributes.IsHighlighter = _isHighlighter;
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
			UpdateCursor();
			UpdateToolUI();
		}
	}

	private void SizeBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: string tag } && double.TryParse(tag, out var result))
		{
			if (_isEraser)
			{
				_isEraser = false;
				DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
			}
			double num = (_currentStrokeWidth = (_isHighlighter ? (_savedHighlighterStrokeWidth = ((result <= 2.0) ? 12 : ((result >= 8.0) ? 32 : 20))) : (_savedPenStrokeWidth = result)));
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			drawingAttributes.Width = num;
			drawingAttributes.Height = num;
			drawingAttributes.IsHighlighter = _isHighlighter;
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
			UpdateCursor();
			UpdateToolUI();
		}
	}

	private void Highlighter_Click(object sender, RoutedEventArgs e)
	{
		ResetSpecialToolsState();
		if (_isHighlighter)
		{
			ExitHighlighterMode();
		}
		else
		{
			_savedPenStrokeWidth = _currentStrokeWidth;
			if (DrawCanvas.DefaultDrawingAttributes.Color != Colors.Yellow)
			{
				_savedPenColor = DrawCanvas.DefaultDrawingAttributes.Color;
			}
			_isHighlighter = true;
			_isEraser = false;
			DrawCanvas.EditingMode = InkCanvasEditingMode.Ink;
			double num = (_currentStrokeWidth = ((_savedHighlighterStrokeWidth > 0.0) ? _savedHighlighterStrokeWidth : 20.0));
			DrawingAttributes drawingAttributes = DrawCanvas.DefaultDrawingAttributes.Clone();
			drawingAttributes.IsHighlighter = true;
			drawingAttributes.Width = num;
			drawingAttributes.Height = num;
			drawingAttributes.Color = Colors.Yellow;
			DrawCanvas.DefaultDrawingAttributes = drawingAttributes;
		}
		UpdateCursor();
		UpdateToolUI();
	}

	private void Eraser_Click(object sender, RoutedEventArgs e)
	{
		ResetSpecialToolsState();
		ExitHighlighterMode();
		_isEraser = true;
		DrawCanvas.EditingMode = InkCanvasEditingMode.EraseByStroke;
		UpdateCursor();
		UpdateToolUI();
	}

	private void TextTool_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRealtime || _isInCropBoardMode)
		{
			if (_isTextTool)
			{
				ResetSpecialToolsState();
			}
			else
			{
				ExitHighlighterMode();
				_isSelectMode = false;
				_isHighlighter = false;
				_isEraser = false;
				_isStepTool = false;
				_isRectTool = false;
				_isArrowTool = false;
				_isTextTool = true;
				DrawCanvas.EditingMode = InkCanvasEditingMode.None;
				UpdateCursor();
			}
			UpdateToolUI();
		}
	}

	private void StepTool_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRealtime || _isInCropBoardMode)
		{
			if (_isStepTool)
			{
				ResetSpecialToolsState();
			}
			else
			{
				ExitHighlighterMode();
				_isSelectMode = false;
				_isHighlighter = false;
				_isEraser = false;
				_isTextTool = false;
				_isRectTool = false;
				_isArrowTool = false;
				_isStepTool = true;
				DrawCanvas.EditingMode = InkCanvasEditingMode.None;
				UpdateCursor();
			}
			UpdateToolUI();
		}
	}

	private void RectTool_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRealtime || _isInCropBoardMode)
		{
			if (_isRectTool)
			{
				ResetSpecialToolsState();
			}
			else
			{
				ExitHighlighterMode();
				_isSelectMode = false;
				_isHighlighter = false;
				_isEraser = false;
				_isTextTool = false;
				_isStepTool = false;
				_isArrowTool = false;
				_isRectTool = true;
				DrawCanvas.EditingMode = InkCanvasEditingMode.None;
				UpdateCursor();
			}
			UpdateToolUI();
		}
	}

	private void ArrowTool_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRealtime || _isInCropBoardMode)
		{
			if (_isArrowTool)
			{
				ResetSpecialToolsState();
			}
			else
			{
				ExitHighlighterMode();
				_isSelectMode = false;
				_isHighlighter = false;
				_isEraser = false;
				_isTextTool = false;
				_isStepTool = false;
				_isRectTool = false;
				_isArrowTool = true;
				DrawCanvas.EditingMode = InkCanvasEditingMode.None;
				UpdateCursor();
			}
			UpdateToolUI();
		}
	}

	private void DrawCanvas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource is DependencyObject dependencyObject)
		{
			DependencyObject dependencyObject2 = dependencyObject;
			while (dependencyObject2 != null && dependencyObject2 != DrawCanvas)
			{
				if (dependencyObject2 is System.Windows.Controls.TextBox)
				{
					return;
				}
				dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
			}
		}
		if (_commitActiveEditAction != null)
		{
			Action? commitActiveEditAction = _commitActiveEditAction;
			_commitActiveEditAction = null;
			commitActiveEditAction();
		}
		if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
		{
			Keyboard.ClearFocus();
		}
		if (!_isEraser && !_isRectTool && !_isArrowTool && !_isTextTool && !_isStepTool)
		{
			FrameworkElement frameworkElement = null;
			if (e.OriginalSource is DependencyObject dependencyObject3)
			{
				DependencyObject dependencyObject4 = dependencyObject3;
				while (dependencyObject4 != null && dependencyObject4 != DrawCanvas)
				{
					if (dependencyObject4 is FrameworkElement frameworkElement2 && DrawCanvas.Children.Contains(frameworkElement2) && !(frameworkElement2 is System.Windows.Shapes.Rectangle) && !(frameworkElement2 is Canvas))
					{
						frameworkElement = frameworkElement2;
						break;
					}
					dependencyObject4 = VisualTreeHelper.GetParent(dependencyObject4);
				}
			}
			if (frameworkElement != null)
			{
				if (e.OriginalSource is DependencyObject dependencyObject5)
				{
					DependencyObject dependencyObject6 = dependencyObject5;
					while (dependencyObject6 != null && dependencyObject6 != frameworkElement)
					{
						if (dependencyObject6 is System.Windows.Controls.Primitives.ButtonBase)
						{
							return;
						}
						dependencyObject6 = VisualTreeHelper.GetParent(dependencyObject6);
					}
				}
				_draggedElement = frameworkElement;
				_dragStartPoint = e.GetPosition(this);
				double left = InkCanvas.GetLeft(frameworkElement);
				double top = InkCanvas.GetTop(frameworkElement);
				_elementStartLeft = (double.IsNaN(left) ? 0.0 : left);
				_elementStartTop = (double.IsNaN(top) ? 0.0 : top);
				DrawCanvas.CaptureMouse();
				e.Handled = true;
				return;
			}
		}
		if (e.ClickCount == 2)
		{
			DependencyObject dependencyObject7 = e.OriginalSource as DependencyObject;
			TextBlock textBlock = null;
			StackPanel stackPanel = null;
			while (dependencyObject7 != null && dependencyObject7 != DrawCanvas)
			{
				if (dependencyObject7 is TextBlock textBlock2 && textBlock2.Parent == DrawCanvas)
				{
					textBlock = textBlock2;
					break;
				}
				if (dependencyObject7 is StackPanel stackPanel2 && stackPanel2.Parent == DrawCanvas)
				{
					stackPanel = stackPanel2;
					break;
				}
				dependencyObject7 = VisualTreeHelper.GetParent(dependencyObject7);
			}
			if (textBlock != null)
			{
				e.Handled = true;
				EditExistingTextBox(textBlock);
				return;
			}
			if (stackPanel != null)
			{
				e.Handled = true;
				EditExistingStepTag(stackPanel);
				return;
			}
		}
		if (_isRectTool || _isArrowTool)
		{
			System.Windows.Point pt = (_shapeStartPoint = e.GetPosition(DrawCanvas));
			_isDrawingShape = true;
			SolidColorBrush solidColorBrush = new SolidColorBrush(DrawCanvas.DefaultDrawingAttributes.Color);
			solidColorBrush.Freeze();
			if (_isRectTool)
			{
				_activeRectangle = new System.Windows.Shapes.Rectangle
				{
					Stroke = solidColorBrush,
					StrokeThickness = _currentStrokeWidth,
					Fill = System.Windows.Media.Brushes.Transparent,
					Width = 0.0,
					Height = 0.0
				};
				InkCanvas.SetLeft(_activeRectangle, pt.X);
				InkCanvas.SetTop(_activeRectangle, pt.Y);
				DrawCanvas.Children.Add(_activeRectangle);
			}
			else
			{
				Border border = FindTeachingIconAtPoint(pt);
				if (border != null)
				{
					HighlightIcon(border, isSource: true);
				}
				else
				{
					ResetIconHighlight(isSource: true);
				}
				ResetIconHighlight(isSource: false);
				_activeArrowGroup = new Canvas();
				_activeArrowLine = new Line
				{
					Stroke = solidColorBrush,
					StrokeThickness = _currentStrokeWidth,
					StrokeStartLineCap = PenLineCap.Round,
					StrokeEndLineCap = PenLineCap.Round,
					X1 = pt.X,
					Y1 = pt.Y,
					X2 = pt.X,
					Y2 = pt.Y
				};
				_activeArrowHead = new Polygon
				{
					Fill = solidColorBrush
				};
				_activeArrowGroup.Children.Add(_activeArrowLine);
				_activeArrowGroup.Children.Add(_activeArrowHead);
				DrawCanvas.Children.Add(_activeArrowGroup);
			}
			DrawCanvas.CaptureMouse();
			e.Handled = true;
			return;
		}
		if (_isEraser)
		{
			System.Windows.Point position = e.GetPosition(DrawCanvas);
			if (EraseCustomElementAtPoint(position))
			{
				e.Handled = true;
				return;
			}
		}
		if (_isTextTool || _isStepTool || DrawCanvas.EditingMode == InkCanvasEditingMode.None)
		{
			System.Windows.Point position2 = e.GetPosition(DrawCanvas);
			FrameworkElement frameworkElement3 = null;
			foreach (object child in DrawCanvas.Children)
			{
				if (child is FrameworkElement { Visibility: Visibility.Visible } frameworkElement4)
				{
					double num = InkCanvas.GetLeft(frameworkElement4);
					double num2 = InkCanvas.GetTop(frameworkElement4);
					if (double.IsNaN(num))
					{
						num = 0.0;
					}
					if (double.IsNaN(num2))
					{
						num2 = 0.0;
					}
					double num3 = ((frameworkElement4.ActualWidth > 0.0) ? frameworkElement4.ActualWidth : frameworkElement4.Width);
					double num4 = ((frameworkElement4.ActualHeight > 0.0) ? frameworkElement4.ActualHeight : frameworkElement4.MinHeight);
					if (double.IsNaN(num3) || num3 <= 0.0)
					{
						num3 = 200.0;
					}
					if (double.IsNaN(num4) || num4 <= 0.0)
					{
						num4 = 32.0;
					}
					Rect rect = new Rect(num, num2, num3, num4);
					if (frameworkElement4.Tag is Rect rect2)
					{
						rect = rect2;
					}
					if (rect.Contains(position2))
					{
						frameworkElement3 = frameworkElement4;
						break;
					}
				}
			}
			if (frameworkElement3 != null)
			{
				_draggedElement = frameworkElement3;
				_dragStartPoint = e.GetPosition(this);
				double left2 = InkCanvas.GetLeft(frameworkElement3);
				double top2 = InkCanvas.GetTop(frameworkElement3);
				_elementStartLeft = (double.IsNaN(left2) ? 0.0 : left2);
				_elementStartTop = (double.IsNaN(top2) ? 0.0 : top2);
				_draggedElementStartRect = frameworkElement3.Tag as Rect?;
				DrawCanvas.CaptureMouse();
				e.Handled = true;
				return;
			}
		}
		if (_isTextTool)
		{
			if (!(e.Source is System.Windows.Controls.TextBox) && !(e.Source is TextBlock))
			{
				System.Windows.Point position3 = e.GetPosition(DrawCanvas);
				e.Handled = true;
				CreateTextBox(position3);
			}
		}
		else if (_isStepTool)
		{
			if (!(e.Source is System.Windows.Controls.TextBox) && !(e.Source is TextBlock) && !(e.Source is Ellipse))
			{
				System.Windows.Point position4 = e.GetPosition(DrawCanvas);
				e.Handled = true;
				CreateStepTag(position4);
			}
		}
		else
		{
			if (DrawCanvas.EditingMode != InkCanvasEditingMode.None)
			{
				return;
			}
			System.Windows.Point position5 = e.GetPosition(DrawCanvas);
			FrameworkElement frameworkElement5 = null;
			foreach (object child2 in DrawCanvas.Children)
			{
				if (child2 is FrameworkElement frameworkElement6)
				{
					double num5 = InkCanvas.GetLeft(frameworkElement6);
					double num6 = InkCanvas.GetTop(frameworkElement6);
					if (double.IsNaN(num5))
					{
						num5 = 0.0;
					}
					if (double.IsNaN(num6))
					{
						num6 = 0.0;
					}
					double num7 = ((frameworkElement6.ActualWidth > 0.0) ? frameworkElement6.ActualWidth : frameworkElement6.Width);
					double num8 = ((frameworkElement6.ActualHeight > 0.0) ? frameworkElement6.ActualHeight : frameworkElement6.MinHeight);
					if (double.IsNaN(num7) || num7 <= 0.0)
					{
						num7 = 200.0;
					}
					if (double.IsNaN(num8) || num8 <= 0.0)
					{
						num8 = 32.0;
					}
					Rect rect3 = new Rect(num5, num6, num7, num8);
					if (frameworkElement6.Tag is Rect rect4)
					{
						rect3 = rect4;
					}
					if (rect3.Contains(position5))
					{
						frameworkElement5 = frameworkElement6;
						break;
					}
				}
			}
			if (frameworkElement5 != null)
			{
				_draggedElement = frameworkElement5;
				_dragStartPoint = e.GetPosition(this);
				double left3 = InkCanvas.GetLeft(frameworkElement5);
				double top3 = InkCanvas.GetTop(frameworkElement5);
				_elementStartLeft = (double.IsNaN(left3) ? 0.0 : left3);
				_elementStartTop = (double.IsNaN(top3) ? 0.0 : top3);
				_draggedElementStartRect = frameworkElement5.Tag as Rect?;
				DrawCanvas.CaptureMouse();
				e.Handled = true;
			}
		}
	}

	private void EditExistingTextBox(TextBlock textBlock)
	{
		string text = textBlock.Text;
		double fontSize = textBlock.FontSize;
		System.Windows.Media.Brush foreground = textBlock.Foreground;
		double width = textBlock.Width;
		double left = InkCanvas.GetLeft(textBlock);
		double top = InkCanvas.GetTop(textBlock);
		textBlock.Visibility = Visibility.Collapsed;
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Width = ((width > 0.0) ? width : 200.0),
			MinHeight = 32.0,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = foreground,
			BorderThickness = new Thickness(1.5),
			FontSize = fontSize,
			Foreground = foreground,
			Padding = new Thickness(4.0),
			Text = text,
			Tag = textBlock
		};
		InkCanvas.SetLeft(tb, left);
		InkCanvas.SetTop(tb, top);
		DrawCanvas.Children.Add(tb);
		tb.Loaded += delegate
		{
			tb.Focus();
			Keyboard.Focus(tb);
			tb.SelectAll();
		};
		bool finished = false;
		Action commit = delegate
		{
			if (!finished)
			{
				finished = true;
				_commitActiveEditAction = null;
				string text2 = tb.Text.Trim();
				DrawCanvas.Children.Remove(tb);
				if (string.IsNullOrEmpty(text2))
				{
					DrawCanvas.Children.Remove(textBlock);
					RemoveFromUndoStack(textBlock);
				}
				else
				{
					textBlock.Text = text2;
					textBlock.Visibility = Visibility.Visible;
				}
			}
		};
		Action cancel = delegate
		{
			if (!finished)
			{
				finished = true;
				_commitActiveEditAction = null;
				DrawCanvas.Children.Remove(tb);
				textBlock.Visibility = Visibility.Visible;
			}
		};
		_commitActiveEditAction = delegate
		{
			commit();
		};
		tb.PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs ev)
		{
			ev.Handled = true;
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.LostFocus += delegate
		{
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs ev)
		{
			if (ev.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
			{
				if (_commitActiveEditAction != null)
				{
					Action? commitActiveEditAction = _commitActiveEditAction;
					_commitActiveEditAction = null;
					commitActiveEditAction();
				}
				ev.Handled = true;
			}
			else if (ev.Key == Key.Escape)
			{
				_commitActiveEditAction = null;
				cancel();
				ev.Handled = true;
			}
		};
	}

	private void EditExistingStepTag(StackPanel container)
	{
		TextBlock origTextBlock = null;
		if (container.Children.Count >= 2 && container.Children[1] is TextBlock textBlock)
		{
			origTextBlock = textBlock;
		}
		string text = origTextBlock?.Text ?? "";
		double fontSize = origTextBlock?.FontSize ?? _currentFontSize;
		System.Windows.Media.Brush foreground = origTextBlock?.Foreground ?? ((container.Children[0] is Grid grid && grid.Children[0] is Ellipse ellipse) ? ellipse.Fill : new SolidColorBrush(DrawCanvas.DefaultDrawingAttributes.Color));
		if (origTextBlock != null)
		{
			origTextBlock.Visibility = Visibility.Collapsed;
		}
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Width = 150.0,
			MinHeight = 24.0,
			AcceptsReturn = false,
			TextWrapping = TextWrapping.Wrap,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = foreground,
			BorderThickness = new Thickness(1.5),
			FontSize = fontSize,
			Foreground = foreground,
			Padding = new Thickness(3.0, 1.0, 3.0, 1.0),
			VerticalAlignment = VerticalAlignment.Center,
			Text = text
		};
		container.Children.Add(tb);
		tb.Loaded += delegate
		{
			tb.Focus();
			Keyboard.Focus(tb);
			tb.SelectAll();
		};
		bool finished = false;
		Action commit = delegate
		{
			if (!finished)
			{
				finished = true;
				_commitActiveEditAction = null;
				string text2 = tb.Text.Trim();
				container.Children.Remove(tb);
				if (string.IsNullOrEmpty(text2))
				{
					if (origTextBlock != null)
					{
						container.Children.Remove(origTextBlock);
					}
				}
				else if (origTextBlock != null)
				{
					origTextBlock.Text = text2;
					origTextBlock.Visibility = Visibility.Visible;
				}
				else
				{
					TextBlock element = new TextBlock
					{
						Text = text2,
						FontSize = fontSize,
						FontWeight = FontWeights.Bold,
						Foreground = foreground,
						VerticalAlignment = VerticalAlignment.Center,
						TextWrapping = TextWrapping.Wrap,
						Width = 150.0,
						Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0))
					};
					container.Children.Add(element);
				}
			}
		};
		Action cancel = delegate
		{
			if (!finished)
			{
				finished = true;
				_commitActiveEditAction = null;
				container.Children.Remove(tb);
				if (origTextBlock != null)
				{
					origTextBlock.Visibility = Visibility.Visible;
				}
			}
		};
		_commitActiveEditAction = delegate
		{
			commit();
		};
		tb.PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs ev)
		{
			ev.Handled = true;
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.LostFocus += delegate
		{
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs ev)
		{
			if (ev.Key == Key.Return)
			{
				if (_commitActiveEditAction != null)
				{
					Action? commitActiveEditAction = _commitActiveEditAction;
					_commitActiveEditAction = null;
					commitActiveEditAction();
				}
				ev.Handled = true;
			}
			else if (ev.Key == Key.Escape)
			{
				_commitActiveEditAction = null;
				cancel();
				ev.Handled = true;
			}
		};
	}

	private void CreateTextBox(System.Windows.Point position)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(DrawCanvas.DefaultDrawingAttributes.Color);
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Width = Math.Max(240.0, _currentFontSize * 8.0),
			MinHeight = Math.Max(42.0, _currentFontSize * 1.4),
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = solidColorBrush,
			BorderThickness = new Thickness(1.5),
			FontSize = _currentFontSize,
			Foreground = solidColorBrush,
			Padding = new Thickness(4.0)
		};
		InkCanvas.SetLeft(tb, position.X);
		InkCanvas.SetTop(tb, position.Y);
		DrawCanvas.Children.Add(tb);
		tb.Loaded += delegate
		{
			tb.Focus();
			Keyboard.Focus(tb);
		};
		_commitActiveEditAction = delegate
		{
			FinishTextBoxEdit(tb);
		};
		tb.PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.LostFocus += delegate
		{
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			if (e.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
			{
				if (_commitActiveEditAction != null)
				{
					Action? commitActiveEditAction = _commitActiveEditAction;
					_commitActiveEditAction = null;
					commitActiveEditAction();
				}
			}
			else if (e.Key == Key.Escape)
			{
				_commitActiveEditAction = null;
				CancelTextBoxEdit(tb);
			}
		};
	}

	private void FinishTextBoxEdit(System.Windows.Controls.TextBox tb)
	{
		_commitActiveEditAction = null;
		if (tb.Parent != null)
		{
			string text = tb.Text.Trim();
			if (string.IsNullOrEmpty(text))
			{
				DrawCanvas.Children.Remove(tb);
				return;
			}
			TextBlock textBlock = new TextBlock
			{
				Text = text,
				FontSize = _currentFontSize,
				Foreground = new SolidColorBrush(DrawCanvas.DefaultDrawingAttributes.Color),
				TextWrapping = TextWrapping.Wrap,
				Width = tb.Width,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0))
			};
			double left = InkCanvas.GetLeft(tb);
			double top = InkCanvas.GetTop(tb);
			InkCanvas.SetLeft(textBlock, left);
			InkCanvas.SetTop(textBlock, top);
			DrawCanvas.Children.Remove(tb);
			DrawCanvas.Children.Add(textBlock);
			_undoStack.Push(textBlock);
		}
	}

	private void CancelTextBoxEdit(System.Windows.Controls.TextBox tb)
	{
		_commitActiveEditAction = null;
		DrawCanvas.Children.Remove(tb);
	}

	private void CreateStepTag(System.Windows.Point position)
	{
		System.Windows.Media.Color color = DrawCanvas.DefaultDrawingAttributes.Color;
		SolidColorBrush themeBrush = new SolidColorBrush(color);
		StackPanel container = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Background = System.Windows.Media.Brushes.Transparent
		};
		Grid grid = new Grid
		{
			Width = 24.0,
			Height = 24.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		Ellipse element = new Ellipse
		{
			Fill = themeBrush,
			Width = 24.0,
			Height = 24.0
		};
		SolidColorBrush foreground = ((color == Colors.Yellow || color == Colors.White) ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White);
		TextBlock element2 = new TextBlock
		{
			Text = _currentStepNumber.ToString(),
			FontSize = 12.0,
			FontWeight = FontWeights.Bold,
			Foreground = foreground,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(element);
		grid.Children.Add(element2);
		container.Children.Add(grid);
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Width = 150.0,
			MinHeight = 24.0,
			AcceptsReturn = false,
			TextWrapping = TextWrapping.Wrap,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = themeBrush,
			BorderThickness = new Thickness(1.5),
			FontSize = _currentFontSize,
			Foreground = themeBrush,
			Padding = new Thickness(3.0, 1.0, 3.0, 1.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		container.Children.Add(tb);
		InkCanvas.SetLeft(container, position.X);
		InkCanvas.SetTop(container, position.Y);
		DrawCanvas.Children.Add(container);
		tb.Loaded += delegate
		{
			tb.Focus();
			Keyboard.Focus(tb);
		};
		int stepNum = _currentStepNumber;
		_currentStepNumber++;
		_commitActiveEditAction = delegate
		{
			FinishStepEdit(container, tb, themeBrush, stepNum);
		};
		tb.PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.LostFocus += delegate
		{
			if (_commitActiveEditAction != null)
			{
				Action? commitActiveEditAction = _commitActiveEditAction;
				_commitActiveEditAction = null;
				commitActiveEditAction();
			}
		};
		tb.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			if (e.Key == Key.Return)
			{
				if (_commitActiveEditAction != null)
				{
					Action? commitActiveEditAction = _commitActiveEditAction;
					_commitActiveEditAction = null;
					commitActiveEditAction();
				}
			}
			else if (e.Key == Key.Escape)
			{
				_commitActiveEditAction = null;
				CancelStepEdit(container, stepNum);
			}
		};
	}

	private void FinishStepEdit(StackPanel container, System.Windows.Controls.TextBox tb, System.Windows.Media.Brush themeBrush, int stepNum)
	{
		_commitActiveEditAction = null;
		if (container.Parent == null || container.Children.Count < 2 || container.Children[1] != tb)
		{
			return;
		}
		string text = tb.Text.Trim();
		container.Children.Remove(tb);
		if (!string.IsNullOrEmpty(text))
		{
			TextBlock element = new TextBlock
			{
				Text = text,
				FontSize = _currentFontSize,
				FontWeight = FontWeights.Bold,
				Foreground = themeBrush,
				VerticalAlignment = VerticalAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Width = 150.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0))
			};
			container.Children.Add(element);
			_undoStack.Push(container);
		}
		else
		{
			DrawCanvas.Children.Remove(container);
			if (_currentStepNumber == stepNum + 1)
			{
				_currentStepNumber = stepNum;
			}
		}
	}

	private void CancelStepEdit(StackPanel container, int stepNum)
	{
		_commitActiveEditAction = null;
		DrawCanvas.Children.Remove(container);
		if (_currentStepNumber == stepNum + 1)
		{
			_currentStepNumber = stepNum;
		}
	}

	private void RemoveFromUndoStack(object obj)
	{
		List<object> list = new List<object>();
		while (_undoStack.Count > 0)
		{
			object obj2 = _undoStack.Pop();
			if (obj2 != obj)
			{
				list.Add(obj2);
			}
		}
		for (int num = list.Count - 1; num >= 0; num--)
		{
			_undoStack.Push(list[num]);
		}
	}

	private void DrawCanvas_StrokeCollected(object sender, InkCanvasStrokeCollectedEventArgs e)
	{
		_undoStack.Push(e.Stroke);
	}

	private void Undo_Click(object sender, RoutedEventArgs e)
	{
		if (_undoStack.Count <= 0)
		{
			return;
		}
		object obj = _undoStack.Pop();
		if (obj is Stroke item)
		{
			DrawCanvas.Strokes.Remove(item);
		}
		else if (obj is UIElement uIElement)
		{
			DrawCanvas.Children.Remove(uIElement);
			if (uIElement is StackPanel stackPanel && stackPanel.Children.Count >= 1 && stackPanel.Children[0] is Grid grid && grid.Children.Count >= 2 && grid.Children[1] is TextBlock textBlock && int.TryParse(textBlock.Text, out var result) && _currentStepNumber == result + 1)
			{
				_currentStepNumber = result;
			}
		}
	}

	private void Clear_Click(object sender, RoutedEventArgs e)
	{
		DrawCanvas.Strokes.Clear();
		if (_isInCropBoardMode && _cropFocusCard != null)
		{
			DrawCanvas.Children.Clear();
			DrawCanvas.Children.Add(_cropFocusCard);
		}
		else
		{
			DrawCanvas.Children.Clear();
		}
		_undoStack.Clear();
		_currentStepNumber = 1;
	}

	private async void SendToStudents_Click(object sender, RoutedEventArgs e)
	{
		if (_viewModel == null)
		{
			System.Windows.MessageBox.Show("无法访问教师端服务，发送失败。", "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
		else
		{
			if (System.Windows.MessageBox.Show("确认将当前屏幕和标注作为图片发送给所有在线学生吗？", "发送确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
			{
				return;
			}
			await base.Dispatcher.InvokeAsync(delegate
			{
			}, DispatcherPriority.ApplicationIdle);
			await Task.Delay(100);
			try
			{
				BitmapSource bitmapSource = await CaptureCompositeBitmapAsync();
				if (bitmapSource != null)
				{
					PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
					pngBitmapEncoder.Frames.Add(BitmapFrame.Create(bitmapSource));
					byte[] inArray;
					using (MemoryStream memoryStream = new MemoryStream())
					{
						pngBitmapEncoder.Save(memoryStream);
						inArray = memoryStream.ToArray();
					}
					string base64Image = Convert.ToBase64String(inArray);
					await _viewModel.BroadcastScreenDrawImageAsync(base64Image);
					System.Windows.MessageBox.Show("已成功将图片广播给所有学生并记录到消息历史！", "发送完成", MessageBoxButton.OK, MessageBoxImage.Asterisk);
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("画笔画面广播异常", ex);
				System.Windows.MessageBox.Show("发送广播失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
		}
	}

	private async Task<BitmapSource?> CaptureCompositeBitmapAsync()
	{
		int num = (int)DrawCanvas.ActualWidth;
		int num2 = (int)DrawCanvas.ActualHeight;
		if (num <= 0 || num2 <= 0)
		{
			return null;
		}
		if (_isInCropBoardMode)
		{
			return RenderCropBoardComposite(num, num2);
		}
		if (_isRealtime)
		{
			return await CaptureRealtimeWithAnnotationsAsync(num, num2);
		}
		if (_isMapWhiteboard)
		{
			return RenderMapWhiteboard(num, num2);
		}
		return RenderInkCanvas(num, num2);
	}

	private async void SaveToLocal_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			BitmapSource bitmapSource = await CaptureCompositeBitmapAsync();
			if (bitmapSource == null)
			{
				return;
			}
			Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
			{
				Title = "保存画笔批注与截图",
				Filter = "PNG 图片 (*.png)|*.png|JPEG 图片 (*.jpg;*.jpeg)|*.jpg;*.jpeg|BMP 图片 (*.bmp)|*.bmp",
				FileName = $"屏幕批注_{DateTime.Now:yyyyMMdd_HHmmss}.png",
				DefaultExt = ".png",
				InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
			};
			if (saveFileDialog.ShowDialog(this) == true)
			{
				BitmapEncoder bitmapEncoder;
				switch (System.IO.Path.GetExtension(saveFileDialog.FileName).ToLowerInvariant())
				{
				case ".jpg":
				case ".jpeg":
					bitmapEncoder = new JpegBitmapEncoder();
					break;
				case ".bmp":
					bitmapEncoder = new BmpBitmapEncoder();
					break;
				default:
					bitmapEncoder = new PngBitmapEncoder();
					break;
				}
				BitmapEncoder bitmapEncoder2 = bitmapEncoder;
				bitmapEncoder2.Frames.Add(BitmapFrame.Create(bitmapSource));
				using (FileStream stream = new FileStream(saveFileDialog.FileName, FileMode.Create, FileAccess.Write))
				{
					bitmapEncoder2.Save(stream);
				}
				System.Windows.MessageBox.Show("已成功保存至：\n" + saveFileDialog.FileName, "保存成功", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("画笔画面保存到本地异常", ex);
			System.Windows.MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private async Task<BitmapSource> CaptureRealtimeWithAnnotationsAsync(int width, int height)
	{
		System.Windows.Media.Brush oldBackground = DrawCanvas.Background;
		Visibility oldVisibility = base.Visibility;
		try
		{
			base.Visibility = Visibility.Hidden;
			await base.Dispatcher.InvokeAsync(delegate
			{
			}, DispatcherPriority.ApplicationIdle);
			await Task.Delay(150);
			BitmapSource screenBitmap = CaptureCurrentScreen();
			base.Visibility = Visibility.Visible;
			await base.Dispatcher.InvokeAsync(delegate
			{
			}, DispatcherPriority.Render);
			DrawCanvas.Background = System.Windows.Media.Brushes.Transparent;
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(DrawCanvas);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawImage(screenBitmap, new Rect(0.0, 0.0, width, height));
				drawingContext.DrawImage(renderTargetBitmap, new Rect(0.0, 0.0, width, height));
			}
			RenderTargetBitmap renderTargetBitmap2 = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap2.Render(drawingVisual);
			renderTargetBitmap2.Freeze();
			return renderTargetBitmap2;
		}
		finally
		{
			DrawCanvas.Background = oldBackground;
			base.Visibility = oldVisibility;
		}
	}

	private BitmapSource CaptureCurrentScreen()
	{
		System.Drawing.Rectangle bounds = Screen.PrimaryScreen.Bounds;
		using Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
		}
		nint hbitmap = bitmap.GetHbitmap();
		try
		{
			BitmapSource bitmapSource = Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
			bitmapSource.Freeze();
			return bitmapSource;
		}
		finally
		{
			DeleteObject(hbitmap);
		}
	}

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private BitmapSource RenderInkCanvas(int width, int height)
	{
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(DrawCanvas);
		return renderTargetBitmap;
	}

	private BitmapSource RenderCropBoardComposite(int width, int height)
	{
		if (DrawCanvas.Strokes.Count == 0 && _currentCropBitmap != null)
		{
			return _currentCropBitmap;
		}
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(DrawCanvas);
		Rect rect = Rect.Empty;
		if (_cropFocusCard != null)
		{
			double num = InkCanvas.GetLeft(_cropFocusCard);
			double num2 = InkCanvas.GetTop(_cropFocusCard);
			if (double.IsNaN(num))
			{
				num = 0.0;
			}
			if (double.IsNaN(num2))
			{
				num2 = 0.0;
			}
			double num3 = ((_cropFocusCard.ActualWidth > 0.0) ? _cropFocusCard.ActualWidth : _cropFocusCard.Width);
			double num4 = ((_cropFocusCard.ActualHeight > 0.0) ? _cropFocusCard.ActualHeight : _cropFocusCard.Height);
			if (num3 > 0.0 && num4 > 0.0)
			{
				rect = new Rect(num, num2, num3, num4);
			}
		}
		if (DrawCanvas.Strokes.Count > 0)
		{
			Rect bounds = DrawCanvas.Strokes.GetBounds();
			rect = (rect.IsEmpty ? bounds : Rect.Union(rect, bounds));
		}
		if (rect.IsEmpty || rect.Width <= 0.0 || rect.Height <= 0.0)
		{
			return (BitmapSource)(((object)_currentCropBitmap) ?? ((object)renderTargetBitmap));
		}
		rect.Inflate(12.0, 12.0);
		rect.Intersect(new Rect(0.0, 0.0, width, height));
		int num5 = Math.Max(0, (int)rect.X);
		int num6 = Math.Max(0, (int)rect.Y);
		int num7 = Math.Min(width - num5, (int)Math.Ceiling(rect.Width));
		int num8 = Math.Min(height - num6, (int)Math.Ceiling(rect.Height));
		if (num7 <= 0 || num8 <= 0)
		{
			return (BitmapSource)(((object)_currentCropBitmap) ?? ((object)renderTargetBitmap));
		}
		return new CroppedBitmap(renderTargetBitmap, new Int32Rect(num5, num6, num7, num8));
	}

	private BitmapSource RenderMapWhiteboard(int width, int height)
	{
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
		if (MapLayer != null && MapLayer.Visibility == Visibility.Visible)
		{
			renderTargetBitmap.Render(MapLayer);
		}
		renderTargetBitmap.Render(DrawCanvas);
		renderTargetBitmap.Freeze();
		return renderTargetBitmap;
	}

	private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (Keyboard.FocusedElement is System.Windows.Controls.TextBox || e.OriginalSource is System.Windows.Controls.TextBox)
		{
			return;
		}
		if (e.Key == Key.Escape)
		{
			e.Handled = true;
			if (CropOverlayGrid != null && CropOverlayGrid.Visibility == Visibility.Visible)
			{
				CancelCropMode();
			}
			else if (_isInCropBoardMode)
			{
				ExitCropBoardMode();
			}
			else
			{
				Close();
			}
		}
		else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
		{
			e.Handled = true;
			Undo_Click(this, new RoutedEventArgs());
		}
		else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
		{
			e.Handled = true;
			SaveToLocal_Click(this, new RoutedEventArgs());
		}
	}

	private void ToolCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource is DependencyObject dependencyObject)
		{
			DependencyObject dependencyObject2 = dependencyObject;
			while (dependencyObject2 != null && dependencyObject2 != ToolCard)
			{
				if (dependencyObject2 is System.Windows.Controls.Primitives.ButtonBase)
				{
					return;
				}
				dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
			}
		}
		_isCardDragging = true;
		_cardDragStartMouse = e.GetPosition(this);
		_cardStartOffset = new System.Windows.Point(CardTransform.X, CardTransform.Y);
		ToolCard.CaptureMouse();
		e.Handled = true;
	}

	private void ToolCard_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (_isCardDragging)
		{
			Vector vector = e.GetPosition(this) - _cardDragStartMouse;
			CardTransform.X = _cardStartOffset.X + vector.X;
			CardTransform.Y = _cardStartOffset.Y + vector.Y;
			e.Handled = true;
		}
	}

	private void ToolCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (_isCardDragging)
		{
			_isCardDragging = false;
			ToolCard.ReleaseMouseCapture();
			e.Handled = true;
		}
	}

	private void DrawCanvas_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (_commitActiveEditAction != null)
		{
			Action? commitActiveEditAction = _commitActiveEditAction;
			_commitActiveEditAction = null;
			commitActiveEditAction();
		}
		if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
		{
			Keyboard.ClearFocus();
		}
		else
		{
			SwitchToSelectMode();
		}
		e.Handled = true;
	}

	private void DrawCanvas_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (_isEraser && e.LeftButton == MouseButtonState.Pressed)
		{
			System.Windows.Point position = e.GetPosition(DrawCanvas);
			EraseCustomElementAtPoint(position);
		}
		if (_isArrowTool && !_isDrawingShape && e.LeftButton == MouseButtonState.Released)
		{
			System.Windows.Point position2 = e.GetPosition(DrawCanvas);
			Border border = FindTeachingIconAtPoint(position2);
			if (border != null)
			{
				HighlightIcon(border, isSource: true);
			}
			else
			{
				ResetIconHighlight(isSource: true);
			}
		}
		if (_isDrawingShape && e.LeftButton == MouseButtonState.Pressed)
		{
			System.Windows.Point position3 = e.GetPosition(DrawCanvas);
			if (_isRectTool && _activeRectangle != null)
			{
				double length = Math.Min(_shapeStartPoint.X, position3.X);
				double length2 = Math.Min(_shapeStartPoint.Y, position3.Y);
				double width = Math.Abs(_shapeStartPoint.X - position3.X);
				double height = Math.Abs(_shapeStartPoint.Y - position3.Y);
				InkCanvas.SetLeft(_activeRectangle, length);
				InkCanvas.SetTop(_activeRectangle, length2);
				_activeRectangle.Width = width;
				_activeRectangle.Height = height;
				e.Handled = true;
			}
			else
			{
				if (!_isArrowTool || _activeArrowLine == null || _activeArrowHead == null)
				{
					return;
				}
				if (_sourceSnapIcon == null && (position3 - _shapeStartPoint).Length <= 25.0)
				{
					Border border2 = FindTeachingIconAtPoint(_shapeStartPoint);
					if (border2 != null)
					{
						HighlightIcon(border2, isSource: true);
					}
				}
				Border border3 = FindTeachingIconAtPoint(position3);
				if (border3 != null && border3 != _sourceSnapIcon)
				{
					HighlightIcon(border3, isSource: false);
				}
				else
				{
					ResetIconHighlight(isSource: false);
				}
				System.Windows.Point point = _shapeStartPoint;
				System.Windows.Point point2 = position3;
				if (_sourceSnapIcon != null)
				{
					Rect iconBounds = GetIconBounds(_sourceSnapIcon);
					System.Windows.Point target = ((_targetSnapIcon != null) ? new System.Windows.Point(GetIconBounds(_targetSnapIcon).X + GetIconBounds(_targetSnapIcon).Width / 2.0, GetIconBounds(_targetSnapIcon).Y + GetIconBounds(_targetSnapIcon).Height / 2.0) : position3);
					point = GetRectEdgeIntersection(iconBounds, target);
				}
				if (_targetSnapIcon != null && _targetSnapIcon != _sourceSnapIcon)
				{
					System.Windows.Point rectEdgeIntersection = GetRectEdgeIntersection(GetIconBounds(_targetSnapIcon), point);
					double num = Math.Sqrt(Math.Pow(point.X - rectEdgeIntersection.X, 2.0) + Math.Pow(point.Y - rectEdgeIntersection.Y, 2.0));
					point2 = ((double.IsNaN(num) || !(num >= 24.0)) ? position3 : rectEdgeIntersection);
				}
				double num2 = Math.Sqrt(Math.Pow(point.X - point2.X, 2.0) + Math.Pow(point.Y - point2.Y, 2.0));
				if (double.IsNaN(num2) || num2 < 6.0)
				{
					point2 = position3;
				}
				UpdateArrowGeometry(_activeArrowLine, _activeArrowHead, point, point2);
				_lastArrowStart = point;
				_lastArrowEnd = point2;
				_hasLastArrowCoords = true;
				e.Handled = true;
			}
		}
		else if (_draggedElement != null && e.LeftButton == MouseButtonState.Pressed)
		{
			System.Windows.Point position4 = e.GetPosition(this);
			double num3 = position4.X - _dragStartPoint.X;
			double num4 = position4.Y - _dragStartPoint.Y;
			double value = _elementStartLeft + num3;
			double value2 = _elementStartTop + num4;
			double num5 = ((_draggedElement.ActualWidth > 0.0) ? _draggedElement.ActualWidth : ((_draggedElement.Width > 0.0) ? _draggedElement.Width : 40.0));
			double num6 = ((_draggedElement.ActualHeight > 0.0) ? _draggedElement.ActualHeight : ((_draggedElement.Height > 0.0) ? _draggedElement.Height : 40.0));
			double max = Math.Max(0.0, DrawCanvas.ActualWidth - num5);
			double max2 = Math.Max(0.0, DrawCanvas.ActualHeight - num6);
			value = Math.Clamp(value, 0.0, max);
			value2 = Math.Clamp(value2, 0.0, max2);
			InkCanvas.SetLeft(_draggedElement, value);
			InkCanvas.SetTop(_draggedElement, value2);
			Rect? draggedElementStartRect = _draggedElementStartRect;
			if (draggedElementStartRect.HasValue)
			{
				Rect valueOrDefault = draggedElementStartRect.GetValueOrDefault();
				_draggedElement.Tag = new Rect(valueOrDefault.X + num3, valueOrDefault.Y + num4, valueOrDefault.Width, valueOrDefault.Height);
			}
			e.Handled = true;
		}
	}

	private void DrawCanvas_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (_isDrawingShape)
		{
			_isDrawingShape = false;
			DrawCanvas.ReleaseMouseCapture();
			System.Windows.Point position = e.GetPosition(DrawCanvas);
			if (_isRectTool && _activeRectangle != null)
			{
				if (_activeRectangle.Width < 2.0 || _activeRectangle.Height < 2.0)
				{
					DrawCanvas.Children.Remove(_activeRectangle);
				}
				else
				{
					double num = InkCanvas.GetLeft(_activeRectangle);
					double num2 = InkCanvas.GetTop(_activeRectangle);
					if (double.IsNaN(num))
					{
						num = 0.0;
					}
					if (double.IsNaN(num2))
					{
						num2 = 0.0;
					}
					_activeRectangle.Tag = new Rect(num, num2, _activeRectangle.Width, _activeRectangle.Height);
					_undoStack.Push(_activeRectangle);
				}
			}
			else if (_isArrowTool && _activeArrowGroup != null && _activeArrowLine != null && _activeArrowHead != null)
			{
				System.Windows.Point startPt;
				System.Windows.Point endPt;
				if (_hasLastArrowCoords)
				{
					startPt = _lastArrowStart;
					endPt = _lastArrowEnd;
				}
				else
				{
					startPt = _shapeStartPoint;
					endPt = position;
				}
				double num3 = Math.Sqrt(Math.Pow(_shapeStartPoint.X - position.X, 2.0) + Math.Pow(_shapeStartPoint.Y - position.Y, 2.0));
				double num4 = Math.Sqrt(Math.Pow(startPt.X - endPt.X, 2.0) + Math.Pow(startPt.Y - endPt.Y, 2.0));
				if (num3 > 30.0 && (double.IsNaN(num4) || num4 < 16.0))
				{
					startPt = _shapeStartPoint;
					endPt = position;
					num4 = num3;
				}
				if (double.IsNaN(num4) || num4 < 4.0)
				{
					DrawCanvas.Children.Remove(_activeArrowGroup);
				}
				else
				{
					UpdateArrowGeometry(_activeArrowLine, _activeArrowHead, startPt, endPt);
					double num5 = Math.Min(startPt.X, endPt.X);
					double num6 = Math.Min(startPt.Y, endPt.Y);
					double num7 = Math.Max(startPt.X, endPt.X);
					double num8 = Math.Max(startPt.Y, endPt.Y);
					Rect rect = new Rect(num5 - 10.0, num6 - 10.0, num7 - num5 + 20.0, num8 - num6 + 20.0);
					_activeArrowGroup.Tag = rect;
					_undoStack.Push(_activeArrowGroup);
				}
				_hasLastArrowCoords = false;
				ClearAllSnapHighlights();
			}
			_activeRectangle = null;
			_activeArrowGroup = null;
			_activeArrowLine = null;
			_activeArrowHead = null;
			e.Handled = true;
		}
		else if (_draggedElement != null)
		{
			DrawCanvas.ReleaseMouseCapture();
			_draggedElement = null;
			_draggedElementStartRect = null;
			e.Handled = true;
		}
	}

	private static void UpdateArrowGeometry(Line line, Polygon head, System.Windows.Point startPt, System.Windows.Point endPt)
	{
		double num = endPt.X - startPt.X;
		double num2 = endPt.Y - startPt.Y;
		double num3 = Math.Sqrt(num * num + num2 * num2);
		if (num3 < 1.0)
		{
			line.X1 = startPt.X;
			line.Y1 = startPt.Y;
			line.X2 = endPt.X;
			line.Y2 = endPt.Y;
			head.Points = new PointCollection();
			return;
		}
		double num4 = num / num3;
		double num5 = num2 / num3;
		double num6 = 0.0 - num5;
		double num7 = num4;
		double num8 = Math.Min(16.0, num3 * 0.6);
		double num9 = Math.Max(4.0, num8 * 0.45);
		double num10 = endPt.X - num4 * num8;
		double num11 = endPt.Y - num5 * num8;
		head.Points = new PointCollection
		{
			new System.Windows.Point(endPt.X, endPt.Y),
			new System.Windows.Point(num10 + num6 * num9, num11 + num7 * num9),
			new System.Windows.Point(num10 - num6 * num9, num11 - num7 * num9)
		};
		line.X1 = startPt.X;
		line.Y1 = startPt.Y;
		line.X2 = num10;
		line.Y2 = num11;
	}

	private Border? FindTeachingIconAtPoint(System.Windows.Point pt, bool extendHitArea = true)
	{
		double num = (extendHitArea ? 8.0 : 0.0);
		for (int num2 = DrawCanvas.Children.Count - 1; num2 >= 0; num2--)
		{
			if (DrawCanvas.Children[num2] is Border { Visibility: Visibility.Visible } border && (border.Uid == "TeachingIcon" || (border.Tag is string text && text == "TeachingIcon")))
			{
				Rect iconBounds = GetIconBounds(border);
				if (new Rect(iconBounds.X - num, iconBounds.Y - num, iconBounds.Width + num * 2.0, iconBounds.Height + num * 2.0).Contains(pt))
				{
					return border;
				}
			}
		}
		return null;
	}

	private Rect GetIconBounds(FrameworkElement fe)
	{
		double num = InkCanvas.GetLeft(fe);
		double num2 = InkCanvas.GetTop(fe);
		double num3 = ((fe.ActualWidth > 0.0) ? fe.ActualWidth : fe.Width);
		double num4 = ((fe.ActualHeight > 0.0) ? fe.ActualHeight : fe.Height);
		if (double.IsNaN(num3) || num3 <= 0.0)
		{
			num3 = 90.0;
		}
		if (double.IsNaN(num4) || num4 <= 0.0)
		{
			num4 = 80.0;
		}
		if (double.IsNaN(num) || double.IsNaN(num2))
		{
			try
			{
				System.Windows.Point point = fe.TranslatePoint(new System.Windows.Point(0.0, 0.0), DrawCanvas);
				if (!double.IsNaN(point.X) && !double.IsNaN(point.Y))
				{
					num = point.X;
					num2 = point.Y;
				}
			}
			catch
			{
			}
		}
		if (double.IsNaN(num))
		{
			num = 0.0;
		}
		if (double.IsNaN(num2))
		{
			num2 = 0.0;
		}
		return new Rect(num, num2, num3, num4);
	}

	private static System.Windows.Point GetRectEdgeIntersection(Rect rect, System.Windows.Point target)
	{
		System.Windows.Point result = new System.Windows.Point(rect.X + rect.Width / 2.0, rect.Y + rect.Height / 2.0);
		double num = target.X - result.X;
		double num2 = target.Y - result.Y;
		if (Math.Abs(num) < 0.001 && Math.Abs(num2) < 0.001)
		{
			return result;
		}
		double num3 = rect.Width / 2.0;
		double num4 = rect.Height / 2.0;
		double val = num3 / Math.Abs(num);
		double val2 = num4 / Math.Abs(num2);
		double num5 = Math.Min(val, val2);
		return new System.Windows.Point(result.X + num * num5, result.Y + num2 * num5);
	}

	private void HighlightIcon(Border b, bool isSource)
	{
		if (isSource)
		{
			if (_sourceSnapIcon == b)
			{
				return;
			}
			ResetIconHighlight(isSource: true);
			_sourceSnapIcon = b;
			_sourceSnapOrigBrush = b.BorderBrush;
			_sourceSnapOrigThickness = b.BorderThickness;
			_sourceSnapOrigEffect = b.Effect;
		}
		else
		{
			if (_targetSnapIcon == b)
			{
				return;
			}
			ResetIconHighlight(isSource: false);
			_targetSnapIcon = b;
			_targetSnapOrigBrush = b.BorderBrush;
			_targetSnapOrigThickness = b.BorderThickness;
			_targetSnapOrigEffect = b.Effect;
		}
		b.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
		b.BorderThickness = new Thickness(2.5);
		b.Effect = new DropShadowEffect
		{
			BlurRadius = 24.0,
			ShadowDepth = 0.0,
			Color = System.Windows.Media.Color.FromRgb(56, 189, 248),
			Opacity = 0.95
		};
	}

	private void ResetIconHighlight(bool isSource)
	{
		if (isSource && _sourceSnapIcon != null)
		{
			_sourceSnapIcon.BorderBrush = _sourceSnapOrigBrush;
			_sourceSnapIcon.BorderThickness = _sourceSnapOrigThickness;
			_sourceSnapIcon.Effect = _sourceSnapOrigEffect;
			_sourceSnapIcon = null;
			_sourceSnapOrigBrush = null;
			_sourceSnapOrigEffect = null;
		}
		else if (!isSource && _targetSnapIcon != null)
		{
			_targetSnapIcon.BorderBrush = _targetSnapOrigBrush;
			_targetSnapIcon.BorderThickness = _targetSnapOrigThickness;
			_targetSnapIcon.Effect = _targetSnapOrigEffect;
			_targetSnapIcon = null;
			_targetSnapOrigBrush = null;
			_targetSnapOrigEffect = null;
		}
	}

	private void ClearAllSnapHighlights()
	{
		ResetIconHighlight(isSource: true);
		ResetIconHighlight(isSource: false);
	}

	private static double GetDistanceToLineSegment(System.Windows.Point p, System.Windows.Point a, System.Windows.Point b)
	{
		double num = Math.Pow(a.X - b.X, 2.0) + Math.Pow(a.Y - b.Y, 2.0);
		if (num == 0.0)
		{
			return Math.Sqrt(Math.Pow(p.X - a.X, 2.0) + Math.Pow(p.Y - a.Y, 2.0));
		}
		double value = ((p.X - a.X) * (b.X - a.X) + (p.Y - a.Y) * (b.Y - a.Y)) / num;
		value = Math.Clamp(value, 0.0, 1.0);
		double num2 = a.X + value * (b.X - a.X);
		double num3 = a.Y + value * (b.Y - a.Y);
		return Math.Sqrt(Math.Pow(p.X - num2, 2.0) + Math.Pow(p.Y - num3, 2.0));
	}

	private bool EraseCustomElementAtPoint(System.Windows.Point clickPos)
	{
		FrameworkElement frameworkElement = null;
		foreach (object child in DrawCanvas.Children)
		{
			if (!(child is FrameworkElement frameworkElement2))
			{
				continue;
			}
			double num = InkCanvas.GetLeft(frameworkElement2);
			double num2 = InkCanvas.GetTop(frameworkElement2);
			if (double.IsNaN(num))
			{
				num = 0.0;
			}
			if (double.IsNaN(num2))
			{
				num2 = 0.0;
			}
			double num3 = ((frameworkElement2.ActualWidth > 0.0) ? frameworkElement2.ActualWidth : frameworkElement2.Width);
			double num4 = ((frameworkElement2.ActualHeight > 0.0) ? frameworkElement2.ActualHeight : frameworkElement2.MinHeight);
			if (double.IsNaN(num3) || num3 <= 0.0)
			{
				num3 = 200.0;
			}
			if (double.IsNaN(num4) || num4 <= 0.0)
			{
				num4 = 32.0;
			}
			Rect rect = new Rect(num, num2, num3, num4);
			if (frameworkElement2.Tag is Rect rect2)
			{
				rect = rect2;
			}
			if (frameworkElement2 is System.Windows.Shapes.Rectangle)
			{
				double num5 = 8.0;
				bool flag = false;
				if (clickPos.X >= rect.Left - num5 && clickPos.X <= rect.Right + num5 && clickPos.Y >= rect.Top - num5 && clickPos.Y <= rect.Bottom + num5 && (Math.Abs(clickPos.X - rect.Left) <= num5 || Math.Abs(clickPos.X - rect.Right) <= num5 || Math.Abs(clickPos.Y - rect.Top) <= num5 || Math.Abs(clickPos.Y - rect.Bottom) <= num5))
				{
					flag = true;
				}
				if (flag)
				{
					frameworkElement = frameworkElement2;
					break;
				}
			}
			else if (frameworkElement2 is Canvas canvas && canvas.Children.Count >= 2 && canvas.Children[0] is Line line)
			{
				if (GetDistanceToLineSegment(a: new System.Windows.Point(line.X1 + num, line.Y1 + num2), b: new System.Windows.Point(line.X2 + num, line.Y2 + num2), p: clickPos) <= 12.0)
				{
					frameworkElement = frameworkElement2;
					break;
				}
			}
			else if (rect.Contains(clickPos))
			{
				frameworkElement = frameworkElement2;
				break;
			}
		}
		if (frameworkElement != null)
		{
			DrawCanvas.Children.Remove(frameworkElement);
			RemoveFromUndoStack(frameworkElement);
			return true;
		}
		return false;
	}

	private void IconTool_Click(object sender, RoutedEventArgs e)
	{
		if (!_isRealtime || _isInCropBoardMode)
		{
			IconPickerPopup.IsOpen = !IconPickerPopup.IsOpen;
		}
	}

	private void InsertIcon_Click(object sender, RoutedEventArgs e)
	{
		if (sender is System.Windows.Controls.Button { Tag: string tag })
		{
			IconPickerPopup.IsOpen = false;
			if (tag == "ChinaMap")
			{
				MapWhiteboard_Click(this, new RoutedEventArgs());
				return;
			}
			FrameworkElement frameworkElement = CreateVibrantTeachingElement(tag);
			double num = ((DrawCanvas.ActualWidth > 0.0) ? DrawCanvas.ActualWidth : 1200.0);
			double num2 = ((DrawCanvas.ActualHeight > 0.0) ? DrawCanvas.ActualHeight : 800.0);
			int num3 = _placedIconCount % 4;
			int num4 = _placedIconCount / 4 % 3;
			double length = Math.Max(80.0, num / 2.0 - 270.0 + (double)(num3 * 180));
			double length2 = Math.Max(120.0, num2 / 2.0 - 80.0 + (double)(num4 * 130));
			_placedIconCount++;
			InkCanvas.SetLeft(frameworkElement, length);
			InkCanvas.SetTop(frameworkElement, length2);
			DrawCanvas.Children.Add(frameworkElement);
			_undoStack.Push(frameworkElement);
			SwitchToSelectMode();
		}
	}

	private unsafe FrameworkElement CreateVibrantTeachingElement(string iconType)
	{
		object obj = iconType switch
		{
			"Laptop" => (System.Windows.Media.Color.FromRgb(2, 132, 199), System.Windows.Media.Color.FromRgb(56, 189, 248), "#38BDF8", "电脑主机", "PC Host"), 
			"Desktop" => (System.Windows.Media.Color.FromRgb(99, 102, 241), System.Windows.Media.Color.FromRgb(129, 140, 248), "#818CF8", "工作站", "Desktop"), 
			"Server" => (System.Windows.Media.Color.FromRgb(5, 150, 105), System.Windows.Media.Color.FromRgb(52, 211, 153), "#34D399", "机柜服务器", "Server"), 
			"Router" => (System.Windows.Media.Color.FromRgb(234, 88, 12), System.Windows.Media.Color.FromRgb(251, 146, 60), "#FB923C", "交换/路由", "Router"), 
			"Database" => (System.Windows.Media.Color.FromRgb(217, 119, 6), System.Windows.Media.Color.FromRgb(251, 191, 36), "#FBBF24", "数据库", "Database"), 
			"Cloud" => (System.Windows.Media.Color.FromRgb(2, 132, 199), System.Windows.Media.Color.FromRgb(96, 165, 250), "#60A5FA", "公网 / 云端", "Cloud Net"), 
			"Firewall" => (System.Windows.Media.Color.FromRgb(220, 38, 38), System.Windows.Media.Color.FromRgb(248, 113, 113), "#F87171", "网络防火墙", "Firewall"), 
			"Mobile" => (System.Windows.Media.Color.FromRgb(147, 51, 234), System.Windows.Media.Color.FromRgb(192, 132, 252), "#C084FC", "移动终端", "Mobile"), 
			"Internet" => (System.Windows.Media.Color.FromRgb(29, 78, 216), System.Windows.Media.Color.FromRgb(96, 165, 250), "#60A5FA", "因特网", "Internet"), 
			"Code" => (System.Windows.Media.Color.FromRgb(15, 118, 110), System.Windows.Media.Color.FromRgb(45, 212, 191), "#2DD4BF", "脚本代码", "Code"), 
			"Star" => (System.Windows.Media.Color.FromRgb(217, 119, 6), System.Windows.Media.Color.FromRgb(253, 224, 71), "#FDE047", "核心考点", "Key Point"), 
			"Idea" => (System.Windows.Media.Color.FromRgb(202, 138, 4), System.Windows.Media.Color.FromRgb(250, 204, 21), "#FACC15", "核心思路", "Key Idea"), 
			"Question" => (System.Windows.Media.Color.FromRgb(124, 58, 237), System.Windows.Media.Color.FromRgb(167, 139, 250), "#A78BFA", "思考讨论", "Question"), 
			"Check" => (System.Windows.Media.Color.FromRgb(21, 128, 61), System.Windows.Media.Color.FromRgb(74, 222, 128), "#4ADE80", "连通 / 成功", "Success"), 
			"Cross" => (System.Windows.Media.Color.FromRgb(190, 18, 60), System.Windows.Media.Color.FromRgb(251, 113, 133), "#FB7185", "阻断 / 错误", "Blocked"), 
			_ => (System.Windows.Media.Color.FromRgb(71, 85, 105), System.Windows.Media.Color.FromRgb(148, 163, 184), "#94A3B8", "教学图元", "Note"), 
		};
		System.Windows.Media.Color item = ((ValueTuple<System.Windows.Media.Color, System.Windows.Media.Color, string, string, string>*)(&obj))->Item1;
		System.Windows.Media.Color item2 = ((ValueTuple<System.Windows.Media.Color, System.Windows.Media.Color, string, string, string>*)(&obj))->Item2;
		string item3 = ((ValueTuple<System.Windows.Media.Color, System.Windows.Media.Color, string, string, string>*)(&obj))->Item3;
		string item4 = ((ValueTuple<System.Windows.Media.Color, System.Windows.Media.Color, string, string, string>*)(&obj))->Item4;
		string item5 = ((ValueTuple<System.Windows.Media.Color, System.Windows.Media.Color, string, string, string>*)(&obj))->Item5;
		Border obj2 = new Border
		{
			Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(238, 15, 23, 42)),
			BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(item3)),
			BorderThickness = new Thickness(1.5),
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Cursor = System.Windows.Input.Cursors.SizeAll,
			Uid = "TeachingIcon",
			Tag = "TeachingIcon",
			Effect = new DropShadowEffect
			{
				BlurRadius = 16.0,
				ShadowDepth = 3.0,
				Direction = 270.0,
				Color = Colors.Black,
				Opacity = 0.55
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Border border = new Border
		{
			Width = 46.0,
			Height = 46.0,
			CornerRadius = new CornerRadius(12.0),
			Background = new LinearGradientBrush(item, item2, new System.Windows.Point(0.0, 0.0), new System.Windows.Point(1.0, 1.0)),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 8.0,
			ShadowDepth = 2.0,
			Direction = 270.0,
			Color = item,
			Opacity = 0.4
		};
		border.Child = CreateIconVisual(iconType);
		stackPanel.Children.Add(border);
		TextBlock element = new TextBlock
		{
			Text = item4,
			FontSize = 11.0,
			FontWeight = FontWeights.Bold,
			Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(item3)),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		stackPanel.Children.Add(element);
		TextBlock element2 = new TextBlock
		{
			Text = item5,
			FontSize = 9.0,
			Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#94A3B8")),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(element2);
		obj2.Child = stackPanel;
		return obj2;
	}

	private UIElement CreateIconVisual(string iconType)
	{
		switch (iconType)
		{
		case "Laptop":
		{
			Canvas obj3 = new Canvas
			{
				Width = 30.0,
				Height = 24.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border2 = new Border
			{
				Width = 24.0,
				Height = 16.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
				BorderBrush = System.Windows.Media.Brushes.White,
				BorderThickness = new Thickness(1.5),
				CornerRadius = new CornerRadius(2.0)
			};
			border2.Child = new Border
			{
				Margin = new Thickness(1.0),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
			};
			Canvas.SetLeft(border2, 3.0);
			Canvas.SetTop(border2, 1.0);
			obj3.Children.Add(border2);
			Polygon element7 = new Polygon
			{
				Points = new PointCollection
				{
					new System.Windows.Point(0.0, 18.0),
					new System.Windows.Point(30.0, 18.0),
					new System.Windows.Point(27.0, 22.0),
					new System.Windows.Point(3.0, 22.0)
				},
				Fill = System.Windows.Media.Brushes.White
			};
			obj3.Children.Add(element7);
			return obj3;
		}
		case "Desktop":
		{
			Canvas obj4 = new Canvas
			{
				Width = 32.0,
				Height = 24.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border border5 = new Border
			{
				Width = 20.0,
				Height = 14.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
				BorderBrush = System.Windows.Media.Brushes.White,
				BorderThickness = new Thickness(1.5),
				CornerRadius = new CornerRadius(2.0)
			};
			border5.Child = new Border
			{
				Margin = new Thickness(1.0),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(129, 140, 248))
			};
			Canvas.SetLeft(border5, 1.0);
			Canvas.SetTop(border5, 1.0);
			obj4.Children.Add(border5);
			Polygon element11 = new Polygon
			{
				Points = new PointCollection
				{
					new System.Windows.Point(8.0, 15.0),
					new System.Windows.Point(14.0, 15.0),
					new System.Windows.Point(16.0, 20.0),
					new System.Windows.Point(6.0, 20.0)
				},
				Fill = System.Windows.Media.Brushes.White
			};
			obj4.Children.Add(element11);
			Border border6 = new Border
			{
				Width = 8.0,
				Height = 20.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 41, 59)),
				BorderBrush = System.Windows.Media.Brushes.White,
				BorderThickness = new Thickness(1.2),
				CornerRadius = new CornerRadius(2.0)
			};
			StackPanel stackPanel5 = new StackPanel
			{
				Margin = new Thickness(1.0, 2.0, 1.0, 0.0)
			};
			stackPanel5.Children.Add(new Border
			{
				Height = 2.0,
				Background = System.Windows.Media.Brushes.White,
				Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
			});
			stackPanel5.Children.Add(new Ellipse
			{
				Width = 3.0,
				Height = 3.0,
				Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128))
			});
			border6.Child = stackPanel5;
			Canvas.SetLeft(border6, 23.0);
			Canvas.SetTop(border6, 1.0);
			obj4.Children.Add(border6);
			return obj4;
		}
		case "Server":
		{
			StackPanel stackPanel2 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			for (int j = 0; j < 3; j++)
			{
				Border border3 = new Border
				{
					Width = 30.0,
					Height = 7.0,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
					BorderBrush = System.Windows.Media.Brushes.White,
					BorderThickness = new Thickness(1.0),
					CornerRadius = new CornerRadius(1.5),
					Margin = new Thickness(0.0, 1.0, 0.0, 1.0),
					Padding = new Thickness(3.0, 0.0, 3.0, 0.0)
				};
				Grid grid2 = new Grid();
				grid2.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				});
				grid2.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				Border element8 = new Border
				{
					Height = 1.5,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
					VerticalAlignment = VerticalAlignment.Center
				};
				Grid.SetColumn(element8, 0);
				grid2.Children.Add(element8);
				StackPanel stackPanel3 = new StackPanel
				{
					Orientation = System.Windows.Controls.Orientation.Horizontal,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(3.0, 0.0, 0.0, 0.0)
				};
				stackPanel3.Children.Add(new Ellipse
				{
					Width = 3.0,
					Height = 3.0,
					Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128)),
					Margin = new Thickness(0.0, 0.0, 2.0, 0.0)
				});
				stackPanel3.Children.Add(new Ellipse
				{
					Width = 3.0,
					Height = 3.0,
					Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 204, 21))
				});
				Grid.SetColumn(stackPanel3, 1);
				grid2.Children.Add(stackPanel3);
				border3.Child = grid2;
				stackPanel2.Children.Add(border3);
			}
			return stackPanel2;
		}
		case "Router":
		{
			Canvas canvas = new Canvas
			{
				Width = 32.0,
				Height = 24.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Line element9 = new Line
			{
				X1 = 7.0,
				Y1 = 2.0,
				X2 = 7.0,
				Y2 = 12.0,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 2.0
			};
			Line element10 = new Line
			{
				X1 = 25.0,
				Y1 = 2.0,
				X2 = 25.0,
				Y2 = 12.0,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 2.0
			};
			canvas.Children.Add(element9);
			canvas.Children.Add(element10);
			Border border4 = new Border
			{
				Width = 30.0,
				Height = 12.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
				BorderBrush = System.Windows.Media.Brushes.White,
				BorderThickness = new Thickness(1.5),
				CornerRadius = new CornerRadius(3.0)
			};
			StackPanel stackPanel4 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			for (int k = 0; k < 4; k++)
			{
				stackPanel4.Children.Add(new Ellipse
				{
					Width = 3.0,
					Height = 3.0,
					Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128)),
					Margin = new Thickness(1.5, 0.0, 1.5, 0.0)
				});
			}
			border4.Child = stackPanel4;
			Canvas.SetLeft(border4, 1.0);
			Canvas.SetTop(border4, 11.0);
			canvas.Children.Add(border4);
			return canvas;
		}
		case "Database":
		{
			StackPanel stackPanel = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			for (int i = 0; i < 3; i++)
			{
				Border border = new Border
				{
					Width = 26.0,
					Height = 7.0,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
					BorderBrush = System.Windows.Media.Brushes.White,
					BorderThickness = new Thickness(1.2),
					CornerRadius = new CornerRadius(3.0),
					Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
				};
				border.Child = new Ellipse
				{
					Width = 3.0,
					Height = 3.0,
					Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 204, 21)),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
					Margin = new Thickness(0.0, 0.0, 3.0, 0.0)
				};
				stackPanel.Children.Add(border);
			}
			return stackPanel;
		}
		case "Cloud":
			return new System.Windows.Shapes.Path
			{
				Width = 28.0,
				Height = 20.0,
				Stretch = Stretch.Uniform,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 19.35,10.04 C 18.67,6.59 15.64,4 12,4 C 9.11,4 6.6,5.64 5.35,8.04 C 2.34,8.36 0,10.91 0,14 C 0,17.31 2.69,20 6,20 L 19,20 C 21.76,20 24,17.76 24,15 C 24,12.36 21.95,10.22 19.35,10.04 Z")
			};
		case "Firewall":
			return new System.Windows.Shapes.Path
			{
				Width = 24.0,
				Height = 26.0,
				Stretch = Stretch.Uniform,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 12,1 L 22,5 L 22,12 C 22,18 12,23 12,23 C 12,23 2,18 2,12 L 2,5 Z")
			};
		case "Mobile":
		{
			Border obj2 = new Border
			{
				Width = 16.0,
				Height = 26.0,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
				BorderBrush = System.Windows.Media.Brushes.White,
				BorderThickness = new Thickness(1.5),
				CornerRadius = new CornerRadius(3.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid grid = new Grid
			{
				RowDefinitions = 
				{
					new RowDefinition
					{
						Height = new GridLength(3.0)
					},
					new RowDefinition
					{
						Height = new GridLength(1.0, GridUnitType.Star)
					},
					new RowDefinition
					{
						Height = new GridLength(3.0)
					}
				}
			};
			Border element4 = new Border
			{
				Width = 6.0,
				Height = 1.0,
				Background = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			Grid.SetRow(element4, 0);
			grid.Children.Add(element4);
			Border element5 = new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(192, 132, 252)),
				Margin = new Thickness(1.0)
			};
			Grid.SetRow(element5, 1);
			grid.Children.Add(element5);
			Ellipse element6 = new Ellipse
			{
				Width = 2.5,
				Height = 2.5,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			};
			Grid.SetRow(element6, 2);
			grid.Children.Add(element6);
			obj2.Child = grid;
			return obj2;
		}
		case "Internet":
		{
			Canvas obj = new Canvas
			{
				Width = 26.0,
				Height = 26.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			Ellipse element = new Ellipse
			{
				Width = 24.0,
				Height = 24.0,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 1.5
			};
			Canvas.SetLeft(element, 1.0);
			Canvas.SetTop(element, 1.0);
			obj.Children.Add(element);
			Line element2 = new Line
			{
				X1 = 1.0,
				Y1 = 13.0,
				X2 = 25.0,
				Y2 = 13.0,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 1.2
			};
			obj.Children.Add(element2);
			Ellipse element3 = new Ellipse
			{
				Width = 12.0,
				Height = 24.0,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 1.2
			};
			Canvas.SetLeft(element3, 7.0);
			Canvas.SetTop(element3, 1.0);
			obj.Children.Add(element3);
			return obj;
		}
		case "Code":
			return new TextBlock
			{
				Text = "</>",
				FontSize = 17.0,
				FontWeight = FontWeights.ExtraBold,
				Foreground = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
		case "Star":
			return new System.Windows.Shapes.Path
			{
				Width = 24.0,
				Height = 24.0,
				Stretch = Stretch.Uniform,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 12,1.5 L 15.3,8.2 L 22.7,9.3 L 17.3,14.5 L 18.6,21.9 L 12,18.4 L 5.4,21.9 L 6.7,14.5 L 1.3,9.3 L 8.7,8.2 Z")
			};
		case "Idea":
			return new System.Windows.Shapes.Path
			{
				Width = 20.0,
				Height = 24.0,
				Stretch = Stretch.Uniform,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 9,21 C 9,21.55 9.45,22 10,22 L 14,22 C 14.55,22 15,21.55 15,21 L 15,20 L 9,20 Z M 12,2 C 7.58,2 4,5.58 4,10 C 4,12.72 5.36,15.12 7.45,16.59 C 8.24,17.15 8.75,18.01 8.87,18.98 L 15.13,18.98 C 15.25,18.01 15.76,17.15 16.55,16.59 C 18.64,15.12 20,12.72 20,10 C 20,5.58 16.42,2 12,2 Z")
			};
		case "Question":
			return new TextBlock
			{
				Text = "?",
				FontSize = 26.0,
				FontWeight = FontWeights.ExtraBold,
				Foreground = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
		case "Check":
			return new System.Windows.Shapes.Path
			{
				Width = 24.0,
				Height = 24.0,
				Stretch = Stretch.Uniform,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 3.5,
				StrokeEndLineCap = PenLineCap.Round,
				StrokeStartLineCap = PenLineCap.Round,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 4,12 L 10,18 L 22,6")
			};
		case "Cross":
			return new System.Windows.Shapes.Path
			{
				Width = 20.0,
				Height = 20.0,
				Stretch = Stretch.Uniform,
				Stroke = System.Windows.Media.Brushes.White,
				StrokeThickness = 3.5,
				StrokeEndLineCap = PenLineCap.Round,
				StrokeStartLineCap = PenLineCap.Round,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Data = Geometry.Parse("M 4,4 L 18,18 M 18,4 L 4,18")
			};
		default:
			return new Ellipse
			{
				Width = 16.0,
				Height = 16.0,
				Fill = System.Windows.Media.Brushes.White,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
	}

	private void CropTool_Click(object sender, RoutedEventArgs e)
	{
		if (_isInCropBoardMode)
		{
			ExitCropBoardMode();
		}
		else
		{
			StartCropMode();
		}
	}

	private async void StartCropMode()
	{
		ResetSpecialToolsState();
		if (ToolCard != null)
		{
			ToolCard.Visibility = Visibility.Collapsed;
		}
		if (_isRealtime || !(_screenshotImage is BitmapSource cropBaseBitmap))
		{
			await PrepareRealtimeCropBitmapAsync();
			return;
		}
		_cropBaseBitmap = cropBaseBitmap;
		ActivateCropOverlay();
	}

	private async Task PrepareRealtimeCropBitmapAsync()
	{
		Visibility oldVis = base.Visibility;
		base.Visibility = Visibility.Hidden;
		await base.Dispatcher.InvokeAsync(delegate
		{
		}, DispatcherPriority.ApplicationIdle);
		await Task.Delay(60);
		_cropBaseBitmap = CaptureCurrentScreen();
		base.Visibility = oldVis;
		Activate();
		base.Topmost = true;
		Focus();
		await base.Dispatcher.InvokeAsync(delegate
		{
		}, DispatcherPriority.Render);
		ActivateCropOverlay();
	}

	private void ActivateCropOverlay()
	{
		if (CropSelectionBox != null)
		{
			CropSelectionBox.Visibility = Visibility.Collapsed;
			CropSelectionBox.Width = 0.0;
			CropSelectionBox.Height = 0.0;
		}
		if (CropOverlayGrid != null)
		{
			CropOverlayGrid.Visibility = Visibility.Visible;
		}
		_isCropping = false;
	}

	private void CancelCropMode()
	{
		_isCropping = false;
		_cropBaseBitmap = null;
		if (CropOverlayGrid != null)
		{
			CropOverlayGrid.ReleaseMouseCapture();
			CropOverlayGrid.Visibility = Visibility.Collapsed;
		}
		if (CropSelectionBox != null)
		{
			CropSelectionBox.Visibility = Visibility.Collapsed;
		}
		if (ToolCard != null)
		{
			ToolCard.Visibility = Visibility.Visible;
		}
		ShowToast("已取消局部截取");
	}

	private void CropOverlay_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ChangedButton == MouseButton.Left)
		{
			_cropStartPoint = e.GetPosition(CropOverlayCanvas);
			_isCropping = true;
			if (CropSelectionBox != null)
			{
				Canvas.SetLeft(CropSelectionBox, _cropStartPoint.X);
				Canvas.SetTop(CropSelectionBox, _cropStartPoint.Y);
				CropSelectionBox.Width = 0.0;
				CropSelectionBox.Height = 0.0;
				CropSelectionBox.Visibility = Visibility.Visible;
			}
			CropOverlayGrid?.CaptureMouse();
			e.Handled = true;
		}
	}

	private void CropOverlay_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		if (_isCropping && CropSelectionBox != null)
		{
			System.Windows.Point position = e.GetPosition(CropOverlayCanvas);
			double length = Math.Min(_cropStartPoint.X, position.X);
			double length2 = Math.Min(_cropStartPoint.Y, position.Y);
			double num = Math.Abs(_cropStartPoint.X - position.X);
			double num2 = Math.Abs(_cropStartPoint.Y - position.Y);
			Canvas.SetLeft(CropSelectionBox, length);
			Canvas.SetTop(CropSelectionBox, length2);
			CropSelectionBox.Width = num;
			CropSelectionBox.Height = num2;
			if (CropSizeText != null)
			{
				CropSizeText.Text = $"{(int)num} × {(int)num2}";
			}
			e.Handled = true;
		}
	}

	private void CropOverlay_MouseUp(object sender, MouseButtonEventArgs e)
	{
		if (!_isCropping)
		{
			return;
		}
		_isCropping = false;
		CropOverlayGrid?.ReleaseMouseCapture();
		if (CropOverlayGrid != null)
		{
			CropOverlayGrid.Visibility = Visibility.Collapsed;
		}
		if (CropSelectionBox != null)
		{
			CropSelectionBox.Visibility = Visibility.Collapsed;
		}
		if (ToolCard != null)
		{
			ToolCard.Visibility = Visibility.Visible;
		}
		System.Windows.Point position = e.GetPosition(CropOverlayCanvas);
		double x = Math.Min(_cropStartPoint.X, position.X);
		double y = Math.Min(_cropStartPoint.Y, position.Y);
		double num = Math.Abs(_cropStartPoint.X - position.X);
		double num2 = Math.Abs(_cropStartPoint.Y - position.Y);
		if (num < 15.0 || num2 < 15.0)
		{
			_cropBaseBitmap = null;
			ShowToast("框选区域过小，已取消截取");
			return;
		}
		Rect cropRect = new Rect(x, y, num, num2);
		CroppedBitmap croppedBitmap = CropScreenBitmap(cropRect);
		_cropBaseBitmap = null;
		if (croppedBitmap == null)
		{
			ShowToast("截取失败，无法获取画面位图", "⚠\ufe0f");
			return;
		}
		try
		{
			System.Windows.Clipboard.SetImage(croppedBitmap);
		}
		catch
		{
		}
		EnterCropBoardMode(croppedBitmap, cropRect);
	}

	private CroppedBitmap? CropScreenBitmap(Rect cropRect)
	{
		try
		{
			BitmapSource bitmapSource = _cropBaseBitmap;
			if (bitmapSource == null)
			{
				bitmapSource = ((_isRealtime || !(_screenshotImage is BitmapSource bitmapSource2)) ? CaptureCurrentScreen() : bitmapSource2);
			}
			if (bitmapSource == null)
			{
				return null;
			}
			double num = ((DrawCanvas.ActualWidth > 0.0) ? DrawCanvas.ActualWidth : base.ActualWidth);
			double num2 = ((DrawCanvas.ActualHeight > 0.0) ? DrawCanvas.ActualHeight : base.ActualHeight);
			if (num <= 0.0)
			{
				num = SystemParameters.PrimaryScreenWidth;
			}
			if (num2 <= 0.0)
			{
				num2 = SystemParameters.PrimaryScreenHeight;
			}
			double num3 = (double)bitmapSource.PixelWidth / Math.Max(1.0, num);
			double num4 = (double)bitmapSource.PixelHeight / Math.Max(1.0, num2);
			int value = (int)Math.Round(cropRect.X * num3);
			int value2 = (int)Math.Round(cropRect.Y * num4);
			int value3 = (int)Math.Round(cropRect.Width * num3);
			int value4 = (int)Math.Round(cropRect.Height * num4);
			value = Math.Clamp(value, 0, Math.Max(0, bitmapSource.PixelWidth - 1));
			value2 = Math.Clamp(value2, 0, Math.Max(0, bitmapSource.PixelHeight - 1));
			value3 = Math.Clamp(value3, 1, bitmapSource.PixelWidth - value);
			value4 = Math.Clamp(value4, 1, bitmapSource.PixelHeight - value2);
			CroppedBitmap croppedBitmap = new CroppedBitmap(bitmapSource, new Int32Rect(value, value2, value3, value4));
			croppedBitmap.Freeze();
			return croppedBitmap;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("裁剪屏幕位图异常", ex);
			return null;
		}
	}

	private void EnterCropBoardMode(CroppedBitmap cropped, Rect cropRect)
	{
		_savedPreCropStrokes = DrawCanvas.Strokes.Clone();
		_savedPreCropChildren = DrawCanvas.Children.Cast<UIElement>().ToList();
		_savedPreCropBackground = DrawCanvas.Background;
		_savedPreCropIsSelectMode = _isSelectMode;
		_isInCropBoardMode = true;
		_currentCropBitmap = cropped;
		DrawCanvas.Strokes.Clear();
		DrawCanvas.Children.Clear();
		_undoStack.Clear();
		if (MapLayer != null)
		{
			MapLayer.Visibility = Visibility.Collapsed;
		}
		DrawCanvas.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F8FAFC"));
		double num = ((DrawCanvas.ActualWidth > 0.0) ? DrawCanvas.ActualWidth : base.ActualWidth);
		double num2 = ((DrawCanvas.ActualHeight > 0.0) ? DrawCanvas.ActualHeight : base.ActualHeight);
		if (num <= 0.0)
		{
			num = SystemParameters.PrimaryScreenWidth;
		}
		if (num2 <= 0.0)
		{
			num2 = SystemParameters.PrimaryScreenHeight;
		}
		double num3 = num * 0.65;
		double num4 = num2 * 0.7;
		double num5 = cropRect.Width;
		double num6 = cropRect.Height;
		if (num5 > num3 || num6 > num4)
		{
			double num7 = Math.Min(num3 / num5, num4 / num6);
			num5 *= num7;
			num6 *= num7;
		}
		double num8 = Math.Clamp(cropRect.X, 10.0, Math.Max(10.0, num - num5 - 10.0));
		double num9 = Math.Clamp(cropRect.Y, 10.0, Math.Max(10.0, num2 - num6 - 10.0));
		Border border = new Border
		{
			Width = num5,
			Height = num6,
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CBD5E1")),
			BorderThickness = new Thickness(1.5),
			CornerRadius = new CornerRadius(8.0),
			SnapsToDevicePixels = true,
			Effect = new DropShadowEffect
			{
				BlurRadius = 24.0,
				ShadowDepth = 4.0,
				Direction = 270.0,
				Color = Colors.Black,
				Opacity = 0.2
			}
		};
		Grid grid = new Grid();
		System.Windows.Controls.Image element = new System.Windows.Controls.Image
		{
			Source = cropped,
			Stretch = Stretch.Uniform,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(6.0, 6.0, 0.0, 0.0)
		};
		Border border2 = new Border
		{
			Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#0284C7")),
			CornerRadius = new CornerRadius(4.0),
			Padding = new Thickness(6.0, 2.0, 6.0, 2.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		};
		border2.Child = new TextBlock
		{
			Text = "\ud83d\udccc 题目特写 (按住可拖动)",
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 10.0,
			FontWeight = FontWeights.SemiBold
		};
		stackPanel.Children.Add(border2);
		System.Windows.Controls.Button copyBtn = new System.Windows.Controls.Button
		{
			Content = "\ud83d\udccb 复制",
			FontSize = 10.0,
			Height = 20.0,
			Padding = new Thickness(6.0, 0.0, 6.0, 0.0),
			Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#334155")),
			Foreground = System.Windows.Media.Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = System.Windows.Input.Cursors.Hand,
			ToolTip = "复制题目截图到剪贴板"
		};
		copyBtn.Click += async delegate
		{
			try
			{
				System.Windows.Clipboard.SetImage(cropped);
				copyBtn.Content = "✓";
				copyBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
				await Task.Delay(1500);
				copyBtn.Content = "\ud83d\udccb 复制";
				copyBtn.Foreground = System.Windows.Media.Brushes.White;
			}
			catch
			{
			}
		};
		stackPanel.Children.Add(copyBtn);
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "\ud83d\udce4 发送",
			FontSize = 10.0,
			Height = 20.0,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(6.0, 0.0, 6.0, 0.0),
			Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#059669")),
			Foreground = System.Windows.Media.Brushes.White,
			BorderThickness = new Thickness(0.0),
			Cursor = System.Windows.Input.Cursors.Hand,
			ToolTip = "将此题目及批注发送给所有在线学生"
		};
		button.Click += delegate(object s, RoutedEventArgs ev)
		{
			SendToStudents_Click(s, ev);
		};
		stackPanel.Children.Add(button);
		grid.Children.Add(stackPanel);
		border.Child = grid;
		InkCanvas.SetLeft(border, num8);
		InkCanvas.SetTop(border, num9);
		border.Tag = new Rect(num8, num9, num5, num6);
		DrawCanvas.Children.Add(border);
		_cropFocusCard = border;
		if (CropToolBtn != null)
		{
			CropToolBtn.Content = "↩ 全屏";
			CropToolBtn.ToolTip = "退出特写板书，恢复全屏 (Esc)";
			CropToolBtn.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
		}
		SwitchToSelectMode();
	}

	private void ExitCropBoardMode(bool restoreCanvas = true)
	{
		if (!_isInCropBoardMode)
		{
			return;
		}
		_isInCropBoardMode = false;
		_cropFocusCard = null;
		_currentCropBitmap = null;
		DrawCanvas.Children.Clear();
		DrawCanvas.Strokes.Clear();
		_undoStack.Clear();
		if (restoreCanvas)
		{
			if (_savedPreCropStrokes != null)
			{
				DrawCanvas.Strokes.Add(_savedPreCropStrokes);
				_savedPreCropStrokes = null;
			}
			if (_savedPreCropChildren != null)
			{
				foreach (UIElement savedPreCropChild in _savedPreCropChildren)
				{
					DrawCanvas.Children.Add(savedPreCropChild);
				}
				_savedPreCropChildren = null;
			}
			if (_savedPreCropBackground != null)
			{
				DrawCanvas.Background = _savedPreCropBackground;
				_savedPreCropBackground = null;
			}
			else
			{
				DrawCanvas.Background = (System.Windows.Media.Brush)(((object)_screenshotBrush) ?? ((object)new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0))));
			}
		}
		if (CropToolBtn != null)
		{
			CropToolBtn.Content = "✂\ufe0f 截取";
			CropToolBtn.ToolTip = "局部截取题目或屏幕区域并进入特写板书";
			CropToolBtn.Foreground = System.Windows.Media.Brushes.White;
		}
		if (_savedPreCropIsSelectMode && _isRealtime)
		{
			SwitchToSelectMode();
		}
		else
		{
			Pen_Click(this, new RoutedEventArgs());
		}
	}

	private void ShowToast(string message, string icon = "\ud83d\udca1", int durationMs = 2500)
	{
		if (ToastCard != null && ToastText != null && ToastIcon != null)
		{
			ToastText.Text = message;
			ToastIcon.Text = icon;
			ToastCard.Visibility = Visibility.Visible;
			_toastTimer?.Stop();
			_toastTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(durationMs)
			};
			_toastTimer.Tick += delegate
			{
				_toastTimer.Stop();
				ToastCard.Visibility = Visibility.Collapsed;
			};
			_toastTimer.Start();
		}
	}

}
