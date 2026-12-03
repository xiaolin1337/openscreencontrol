using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TeacherApp.Views;

public partial class ScreenRegionSelectorWindow : Window
{
	private enum Phase
	{
		Select,
		Annotate
	}

	private enum Tool
	{
		Pen,
		Arrow,
		Rect,
		Mosaic,
		Text
	}

	private Phase _phase;

	private Tool _currentTool;

	private System.Windows.Media.Color _currentColor = Colors.Red;

	private readonly Bitmap _screenshot;

	private double _dpiScaleX = 1.0;

	private double _dpiScaleY = 1.0;

	private bool _isDragging;

	private System.Windows.Point _selStart;

	private System.Windows.Point _selCurrent;

	private Rect _selectionRect;

	private bool _isDrawing;

	private System.Windows.Point _drawStart;

	private Polyline? _currentPolyline;

	private Canvas? _currentArrowGroup;

	private Line? _currentArrowLine;

	private Polygon? _currentArrowHead;

	private System.Windows.Shapes.Rectangle? _currentRect;

	private Canvas? _mosaicStrokeGroup;

	private System.Windows.Point _mosaicLastPatchPoint;

	private const double MosaicBrushRadius = 18.0;

	private const double MosaicBrushStep = 8.0;

	private TextBlock? _selectedText;

	private bool _isDraggingText;

	private System.Windows.Point _textDragStart;

	private System.Windows.Point _textOriginalPos;

	private TextBlock? _editingExistingText;

	private bool _committingText;

	private readonly List<UIElement> _shapeHistory = new List<UIElement>();


































	public string? ResultImageData { get; private set; }

	public ScreenRegionSelectorWindow(Bitmap screenshot)
	{
		InitializeComponent();
		_screenshot = screenshot;
		base.Loaded += OnLoaded;
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		ScreenshotImage.Source = BitmapToBitmapImage(_screenshot);
		PresentationSource presentationSource = PresentationSource.FromVisual(this);
		if (presentationSource?.CompositionTarget != null)
		{
			_dpiScaleX = presentationSource.CompositionTarget.TransformToDevice.M11;
			_dpiScaleY = presentationSource.CompositionTarget.TransformToDevice.M22;
		}
		double actualWidth = base.ActualWidth;
		double actualHeight = base.ActualHeight;
		Canvas.SetLeft(MaskTop, 0.0);
		Canvas.SetTop(MaskTop, 0.0);
		MaskTop.Width = actualWidth;
		MaskTop.Height = actualHeight;
		MaskLeft.Width = 0.0;
		MaskLeft.Height = 0.0;
		MaskRight.Width = 0.0;
		MaskRight.Height = 0.0;
		MaskBottom.Width = 0.0;
		MaskBottom.Height = 0.0;
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (TextInputBorder.Visibility == Visibility.Visible)
		{
			return;
		}
		if (e.Key == Key.Escape)
		{
			CancelAndClose();
		}
		else if (_phase == Phase.Annotate)
		{
			if (e.Key == Key.Return)
			{
				SendAndClose();
			}
			else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
			{
				Undo_Click(null, null);
			}
			else if (e.Key == Key.Delete && _selectedText != null && _currentTool == Tool.Text)
			{
				_shapeHistory.Remove(_selectedText);
				ShapeCanvas.Children.Remove(_selectedText);
				DeselectTextElement();
			}
			else if (e.Key == Key.P)
			{
				SelectTool(Tool.Pen);
			}
			else if (e.Key == Key.A)
			{
				SelectTool(Tool.Arrow);
			}
			else if (e.Key == Key.R)
			{
				SelectTool(Tool.Rect);
			}
			else if (e.Key == Key.M)
			{
				SelectTool(Tool.Mosaic);
			}
			else if (e.Key == Key.T)
			{
				SelectTool(Tool.Text);
			}
		}
	}

	private void EventLayer_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (e.RightButton == MouseButtonState.Pressed && _phase == Phase.Select)
		{
			CancelAndClose();
		}
		else
		{
			if (e.LeftButton != MouseButtonState.Pressed)
			{
				return;
			}
			System.Windows.Point position = e.GetPosition(RootGrid);
			if (_phase == Phase.Select)
			{
				_selStart = position;
				_selCurrent = position;
				_isDragging = true;
				EventLayer.CaptureMouse();
				SelectBorder.Visibility = Visibility.Visible;
				UpdateOverlay(position, position);
			}
			else if (_currentTool == Tool.Text)
			{
				if (TextInputBorder.Visibility == Visibility.Visible)
				{
					CommitText();
					return;
				}
				if (e.ClickCount == 2)
				{
					TextBlock textBlock = FindTextAt(position);
					if (textBlock != null)
					{
						e.Handled = true;
						EditExistingText(textBlock);
						return;
					}
				}
				TextBlock textBlock2 = FindTextAt(position);
				if (textBlock2 != null)
				{
					SelectTextElement(textBlock2);
					_isDraggingText = true;
					_textDragStart = position;
					_textOriginalPos = new System.Windows.Point(Canvas.GetLeft(textBlock2), Canvas.GetTop(textBlock2));
					EventLayer.CaptureMouse();
				}
				else
				{
					DeselectTextElement();
					PlaceTextInput(position);
				}
			}
			else
			{
				DeselectTextElement();
				BeginAnnotation(position);
			}
		}
	}

	private void EventLayer_MouseMove(object sender, MouseEventArgs e)
	{
		System.Windows.Point position = e.GetPosition(RootGrid);
		if (_phase == Phase.Select && _isDragging)
		{
			_selCurrent = position;
			UpdateOverlay(_selStart, _selCurrent);
			Rect rect = ToRect(_selStart, _selCurrent);
			SizeLabel.Text = $"{(int)(rect.Width * _dpiScaleX)} × {(int)(rect.Height * _dpiScaleY)}";
			Canvas.SetLeft(SizeBorder, position.X + 14.0);
			Canvas.SetTop(SizeBorder, position.Y + 14.0);
			SizeBorder.Visibility = Visibility.Visible;
		}
		else if (_phase == Phase.Annotate)
		{
			if (_isDraggingText && _selectedText != null)
			{
				double num = position.X - _textDragStart.X;
				double num2 = position.Y - _textDragStart.Y;
				Canvas.SetLeft(_selectedText, _textOriginalPos.X + num);
				Canvas.SetTop(_selectedText, _textOriginalPos.Y + num2);
				UpdateTextSelHighlight();
			}
			else if (_isDrawing)
			{
				UpdateAnnotation(position);
			}
		}
	}

	private void EventLayer_MouseUp(object sender, MouseButtonEventArgs e)
	{
		System.Windows.Point position = e.GetPosition(RootGrid);
		if (_phase == Phase.Select && _isDragging)
		{
			_isDragging = false;
			EventLayer.ReleaseMouseCapture();
			Rect selectionRect = ToRect(_selStart, position);
			if (selectionRect.Width < 5.0 || selectionRect.Height < 5.0)
			{
				CancelAndClose();
				return;
			}
			_selectionRect = selectionRect;
			SizeBorder.Visibility = Visibility.Collapsed;
			SwitchToAnnotationPhase();
		}
		else if (_phase == Phase.Annotate)
		{
			if (_isDraggingText)
			{
				_isDraggingText = false;
				EventLayer.ReleaseMouseCapture();
			}
			else if (_isDrawing)
			{
				FinishAnnotation(position);
			}
		}
	}

	private void UpdateOverlay(System.Windows.Point a, System.Windows.Point b)
	{
		Rect rect = ToRect(a, b);
		double actualWidth = base.ActualWidth;
		double actualHeight = base.ActualHeight;
		Canvas.SetLeft(SelectBorder, rect.X);
		Canvas.SetTop(SelectBorder, rect.Y);
		SelectBorder.Width = rect.Width;
		SelectBorder.Height = rect.Height;
		Canvas.SetLeft(MaskTop, 0.0);
		Canvas.SetTop(MaskTop, 0.0);
		MaskTop.Width = actualWidth;
		MaskTop.Height = rect.Y;
		Canvas.SetLeft(MaskBottom, 0.0);
		Canvas.SetTop(MaskBottom, rect.Bottom);
		MaskBottom.Width = actualWidth;
		MaskBottom.Height = Math.Max(0.0, actualHeight - rect.Bottom);
		Canvas.SetLeft(MaskLeft, 0.0);
		Canvas.SetTop(MaskLeft, rect.Y);
		MaskLeft.Width = rect.X;
		MaskLeft.Height = rect.Height;
		Canvas.SetLeft(MaskRight, rect.Right);
		Canvas.SetTop(MaskRight, rect.Y);
		MaskRight.Width = Math.Max(0.0, actualWidth - rect.Right);
		MaskRight.Height = rect.Height;
	}

	private void SwitchToAnnotationPhase()
	{
		_phase = Phase.Annotate;
		TopHint.Visibility = Visibility.Collapsed;
		ToolbarBorder.Visibility = Visibility.Visible;
		SelectTool(Tool.Pen);
		base.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PositionToolbar));
	}

	private void PositionToolbar()
	{
		ToolbarBorder.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
		double num = ToolbarBorder.DesiredSize.Width;
		double num2 = ToolbarBorder.DesiredSize.Height;
		if (num < 10.0)
		{
			num = 530.0;
		}
		if (num2 < 10.0)
		{
			num2 = 42.0;
		}
		double left = _selectionRect.Left;
		double num3 = _selectionRect.Bottom + 8.0;
		if (num3 + num2 > base.ActualHeight - 8.0)
		{
			num3 = _selectionRect.Top - num2 - 8.0;
		}
		left = Math.Max(8.0, Math.Min(left, base.ActualWidth - num - 8.0));
		Canvas.SetLeft(ToolbarBorder, left);
		Canvas.SetTop(ToolbarBorder, Math.Max(8.0, num3));
	}

	private void ToolBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: var tag } && Enum.TryParse<Tool>(tag?.ToString(), out var result))
		{
			SelectTool(result);
		}
	}

	private void SelectTool(Tool tool)
	{
		if (_currentTool == Tool.Text && tool != Tool.Text)
		{
			if (TextInputBorder.Visibility == Visibility.Visible)
			{
				CommitText();
			}
			DeselectTextElement();
		}
		_currentTool = tool;
		SolidColorBrush solidColorBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 95));
		BtnPen.Background = ((tool == Tool.Pen) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		BtnArrow.Background = ((tool == Tool.Arrow) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		BtnRect.Background = ((tool == Tool.Rect) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		BtnMosaic.Background = ((tool == Tool.Mosaic) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		BtnText.Background = ((tool == Tool.Text) ? solidColorBrush : System.Windows.Media.Brushes.Transparent);
		EventLayer.Cursor = ((tool == Tool.Text) ? Cursors.IBeam : Cursors.Cross);
	}

	private void ColorBtn_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: var tag } button)
		{
			_currentColor = tag?.ToString() switch
			{
				"Red" => Colors.Red, 
				"Blue" => System.Windows.Media.Color.FromRgb(59, 130, 246), 
				"Green" => System.Windows.Media.Color.FromRgb(34, 197, 94), 
				"Yellow" => Colors.Yellow, 
				"Black" => System.Windows.Media.Color.FromRgb(30, 41, 59), 
				_ => Colors.Red, 
			};
			Button[] array = new Button[5] { BtnColorRed, BtnColorBlue, BtnColorGreen, BtnColorYellow, BtnColorBlack };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].BorderThickness = new Thickness(0.0);
			}
			button.BorderThickness = new Thickness(2.0);
			if (_selectedText != null)
			{
				_selectedText.Foreground = new SolidColorBrush(_currentColor);
			}
		}
	}

	private void Undo_Click(object? sender, RoutedEventArgs? e)
	{
		if (_shapeHistory.Count != 0)
		{
			List<UIElement> shapeHistory = _shapeHistory;
			UIElement uIElement = shapeHistory[shapeHistory.Count - 1];
			_shapeHistory.RemoveAt(_shapeHistory.Count - 1);
			ShapeCanvas.Children.Remove(uIElement);
			if (_selectedText == uIElement)
			{
				DeselectTextElement();
			}
		}
	}

	private void Clear_Click(object sender, RoutedEventArgs e)
	{
		ShapeCanvas.Children.Clear();
		_shapeHistory.Clear();
	}

	private void Send_Click(object sender, RoutedEventArgs e)
	{
		SendAndClose();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		CancelAndClose();
	}

	private void BeginAnnotation(System.Windows.Point pos)
	{
		_isDrawing = true;
		_drawStart = pos;
		EventLayer.CaptureMouse();
		SolidColorBrush solidColorBrush = new SolidColorBrush(_currentColor);
		solidColorBrush.Freeze();
		switch (_currentTool)
		{
		case Tool.Pen:
			_currentPolyline = new Polyline
			{
				Stroke = solidColorBrush,
				StrokeThickness = 3.0,
				StrokeLineJoin = PenLineJoin.Round,
				StrokeStartLineCap = PenLineCap.Round,
				StrokeEndLineCap = PenLineCap.Round
			};
			_currentPolyline.Points.Add(pos);
			ShapeCanvas.Children.Add(_currentPolyline);
			break;
		case Tool.Arrow:
			_currentArrowGroup = new Canvas();
			_currentArrowLine = new Line
			{
				Stroke = solidColorBrush,
				StrokeThickness = 2.5,
				X1 = pos.X,
				Y1 = pos.Y,
				X2 = pos.X,
				Y2 = pos.Y
			};
			_currentArrowHead = new Polygon
			{
				Fill = solidColorBrush
			};
			_currentArrowGroup.Children.Add(_currentArrowLine);
			_currentArrowGroup.Children.Add(_currentArrowHead);
			ShapeCanvas.Children.Add(_currentArrowGroup);
			break;
		case Tool.Rect:
			_currentRect = new System.Windows.Shapes.Rectangle
			{
				Stroke = solidColorBrush,
				StrokeThickness = 2.5,
				Fill = System.Windows.Media.Brushes.Transparent
			};
			Canvas.SetLeft(_currentRect, pos.X);
			Canvas.SetTop(_currentRect, pos.Y);
			ShapeCanvas.Children.Add(_currentRect);
			break;
		case Tool.Mosaic:
			_mosaicStrokeGroup = new Canvas();
			ShapeCanvas.Children.Add(_mosaicStrokeGroup);
			_mosaicLastPatchPoint = pos;
			AddMosaicPatch(pos);
			break;
		}
	}

	private void UpdateAnnotation(System.Windows.Point pos)
	{
		switch (_currentTool)
		{
		case Tool.Pen:
			if (_currentPolyline != null)
			{
				_currentPolyline.Points.Add(pos);
			}
			break;
		case Tool.Arrow:
			if (_currentArrowLine != null && _currentArrowHead != null)
			{
				_currentArrowLine.X2 = pos.X;
				_currentArrowLine.Y2 = pos.Y;
				UpdateArrowHead(_currentArrowLine, _currentArrowHead);
			}
			break;
		case Tool.Rect:
			if (_currentRect != null)
			{
				Rect rect = ToRect(_drawStart, pos);
				Canvas.SetLeft(_currentRect, rect.X);
				Canvas.SetTop(_currentRect, rect.Y);
				_currentRect.Width = rect.Width;
				_currentRect.Height = rect.Height;
			}
			break;
		case Tool.Mosaic:
			if (_mosaicStrokeGroup != null && (pos - _mosaicLastPatchPoint).Length >= 8.0)
			{
				AddMosaicPatch(pos);
				_mosaicLastPatchPoint = pos;
			}
			break;
		}
	}

	private void FinishAnnotation(System.Windows.Point pos)
	{
		_isDrawing = false;
		EventLayer.ReleaseMouseCapture();
		UpdateAnnotation(pos);
		switch (_currentTool)
		{
		case Tool.Pen:
			if (_currentPolyline != null)
			{
				if (_currentPolyline.Points.Count > 1)
				{
					_shapeHistory.Add(_currentPolyline);
				}
				else
				{
					ShapeCanvas.Children.Remove(_currentPolyline);
				}
				_currentPolyline = null;
			}
			break;
		case Tool.Arrow:
			if (_currentArrowGroup != null)
			{
				if ((pos - _drawStart).Length > 5.0)
				{
					_shapeHistory.Add(_currentArrowGroup);
				}
				else
				{
					ShapeCanvas.Children.Remove(_currentArrowGroup);
				}
			}
			_currentArrowGroup = null;
			_currentArrowLine = null;
			_currentArrowHead = null;
			break;
		case Tool.Rect:
			if (_currentRect != null)
			{
				if (_currentRect.Width > 2.0 && _currentRect.Height > 2.0)
				{
					_shapeHistory.Add(_currentRect);
				}
				else
				{
					ShapeCanvas.Children.Remove(_currentRect);
				}
				_currentRect = null;
			}
			break;
		case Tool.Mosaic:
			if (_mosaicStrokeGroup != null)
			{
				if (_mosaicStrokeGroup.Children.Count > 0)
				{
					_shapeHistory.Add(_mosaicStrokeGroup);
				}
				else
				{
					ShapeCanvas.Children.Remove(_mosaicStrokeGroup);
				}
				_mosaicStrokeGroup = null;
			}
			break;
		}
	}

	private void AddMosaicPatch(System.Windows.Point pos)
	{
		Rect logicalRect = new Rect(pos.X - 18.0, pos.Y - 18.0, 36.0, 36.0);
		System.Windows.Controls.Image element = BuildMosaicElement(logicalRect);
		_mosaicStrokeGroup?.Children.Add(element);
	}

	private static void UpdateArrowHead(Line line, Polygon head)
	{
		double num = line.X2 - line.X1;
		double num2 = line.Y2 - line.Y1;
		double num3 = Math.Sqrt(num * num + num2 * num2);
		if (!(num3 < 2.0))
		{
			double num4 = num / num3;
			double num5 = num2 / num3;
			double num6 = (0.0 - num5) * 7.0;
			double num7 = num4 * 7.0;
			double num8 = line.X2 - num4 * 16.0;
			double num9 = line.Y2 - num5 * 16.0;
			head.Points = new PointCollection
			{
				new System.Windows.Point(line.X2, line.Y2),
				new System.Windows.Point(num8 + num6, num9 + num7),
				new System.Windows.Point(num8 - num6, num9 - num7)
			};
			line.X2 = num8;
			line.Y2 = num9;
		}
	}

	private System.Windows.Controls.Image BuildMosaicElement(Rect logicalRect)
	{
		int val = (int)(logicalRect.X * _dpiScaleX);
		int val2 = (int)(logicalRect.Y * _dpiScaleY);
		int val3 = Math.Max(1, (int)(logicalRect.Width * _dpiScaleX));
		int val4 = Math.Max(1, (int)(logicalRect.Height * _dpiScaleY));
		val = Math.Max(0, Math.Min(val, _screenshot.Width - 1));
		val2 = Math.Max(0, Math.Min(val2, _screenshot.Height - 1));
		val3 = Math.Min(val3, _screenshot.Width - val);
		val4 = Math.Min(val4, _screenshot.Height - val2);
		int width = Math.Max(1, val3 / 14);
		int height = Math.Max(1, val4 / 14);
		using Bitmap image = new Bitmap(width, height);
		using (Graphics graphics = Graphics.FromImage(image))
		{
			graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
			graphics.PixelOffsetMode = PixelOffsetMode.Half;
			graphics.DrawImage(_screenshot, new System.Drawing.Rectangle(0, 0, width, height), new System.Drawing.Rectangle(val, val2, val3, val4), GraphicsUnit.Pixel);
		}
		using Bitmap bitmap = new Bitmap(val3, val4);
		using (Graphics graphics2 = Graphics.FromImage(bitmap))
		{
			graphics2.InterpolationMode = InterpolationMode.NearestNeighbor;
			graphics2.PixelOffsetMode = PixelOffsetMode.Half;
			graphics2.DrawImage(image, new System.Drawing.Rectangle(0, 0, val3, val4), new System.Drawing.Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
		}
		System.Windows.Controls.Image obj = new System.Windows.Controls.Image
		{
			Source = BitmapToBitmapImage(bitmap),
			Width = logicalRect.Width,
			Height = logicalRect.Height,
			Stretch = Stretch.Fill
		};
		Canvas.SetLeft(obj, logicalRect.X);
		Canvas.SetTop(obj, logicalRect.Y);
		return obj;
	}

	private void PlaceTextInput(System.Windows.Point pos)
	{
		_editingExistingText = null;
		_committingText = false;
		TextInputBox.Foreground = new SolidColorBrush(_currentColor);
		TextInputBox.Text = string.Empty;
		TextInputBorder.Visibility = Visibility.Visible;
		Canvas.SetLeft(TextInputBorder, pos.X);
		Canvas.SetTop(TextInputBorder, pos.Y);
		TextInputLayer.IsHitTestVisible = true;
		TextInputBox.Focus();
	}

	private void EditExistingText(TextBlock tb)
	{
		_editingExistingText = tb;
		_committingText = false;
		tb.Visibility = Visibility.Hidden;
		_currentColor = ((tb.Foreground is SolidColorBrush solidColorBrush) ? solidColorBrush.Color : _currentColor);
		TextInputBox.Foreground = new SolidColorBrush(_currentColor);
		TextInputBox.Text = tb.Text;
		TextInputBorder.Visibility = Visibility.Visible;
		Canvas.SetLeft(TextInputBorder, Canvas.GetLeft(tb));
		Canvas.SetTop(TextInputBorder, Canvas.GetTop(tb));
		TextInputLayer.IsHitTestVisible = true;
		TextInputBox.Focus();
		TextInputBox.SelectAll();
	}

	private void TextInputBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			_committingText = true;
			TextInputBorder.Visibility = Visibility.Collapsed;
			TextInputLayer.IsHitTestVisible = false;
			e.Handled = true;
		}
		else if (e.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CommitText();
			e.Handled = true;
		}
	}

	private void TextInputBox_LostFocus(object sender, RoutedEventArgs e)
	{
		if (!_committingText)
		{
			CommitText();
		}
	}

	private void CommitText()
	{
		_committingText = true;
		TextInputBorder.Visibility = Visibility.Collapsed;
		TextInputLayer.IsHitTestVisible = false;
		string text = TextInputBox.Text.Trim();
		if (_editingExistingText != null)
		{
			TextBlock editingExistingText = _editingExistingText;
			_editingExistingText = null;
			editingExistingText.Visibility = Visibility.Visible;
			if (string.IsNullOrEmpty(text))
			{
				_shapeHistory.Remove(editingExistingText);
				ShapeCanvas.Children.Remove(editingExistingText);
				DeselectTextElement();
			}
			else
			{
				editingExistingText.Text = text;
				editingExistingText.Foreground = new SolidColorBrush(_currentColor);
				SelectTextElement(editingExistingText);
			}
		}
		else if (!string.IsNullOrEmpty(text))
		{
			TextBlock textBlock = new TextBlock
			{
				Text = text,
				Foreground = new SolidColorBrush(_currentColor),
				FontSize = 18.0,
				FontWeight = FontWeights.Bold,
				Effect = new DropShadowEffect
				{
					Color = Colors.Black,
					Opacity = 0.8,
					BlurRadius = 3.0,
					ShadowDepth = 1.0
				}
			};
			Canvas.SetLeft(textBlock, Canvas.GetLeft(TextInputBorder));
			Canvas.SetTop(textBlock, Canvas.GetTop(TextInputBorder));
			ShapeCanvas.Children.Add(textBlock);
			_shapeHistory.Add(textBlock);
			SelectTextElement(textBlock);
		}
	}

	private TextBlock? FindTextAt(System.Windows.Point pos)
	{
		foreach (TextBlock item in ShapeCanvas.Children.OfType<TextBlock>())
		{
			if (item.Visibility != Visibility.Hidden)
			{
				double left = Canvas.GetLeft(item);
				double top = Canvas.GetTop(item);
				item.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
				double width = item.DesiredSize.Width;
				double height = item.DesiredSize.Height;
				if (pos.X >= left - 4.0 && pos.X <= left + width + 4.0 && pos.Y >= top - 4.0 && pos.Y <= top + height + 4.0)
				{
					return item;
				}
			}
		}
		return null;
	}

	private void SelectTextElement(TextBlock tb)
	{
		_selectedText = tb;
		UpdateTextSelHighlight();
	}

	private void DeselectTextElement()
	{
		_selectedText = null;
		TextSelRect.Visibility = Visibility.Collapsed;
	}

	private void UpdateTextSelHighlight()
	{
		if (_selectedText == null || _selectedText.Visibility == Visibility.Hidden)
		{
			TextSelRect.Visibility = Visibility.Collapsed;
			return;
		}
		_selectedText.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
		double left = Canvas.GetLeft(_selectedText);
		double top = Canvas.GetTop(_selectedText);
		double width = _selectedText.DesiredSize.Width;
		double height = _selectedText.DesiredSize.Height;
		Canvas.SetLeft(TextSelRect, left - 3.0);
		Canvas.SetTop(TextSelRect, top - 3.0);
		TextSelRect.Width = width + 6.0;
		TextSelRect.Height = height + 6.0;
		TextSelRect.Visibility = Visibility.Visible;
	}

	private void SendAndClose()
	{
		if (TextInputBorder.Visibility == Visibility.Visible)
		{
			CommitText();
		}
		ResultImageData = RenderSelectionToBase64Jpeg();
		if (!string.IsNullOrEmpty(ResultImageData))
		{
			base.DialogResult = true;
			Close();
		}
	}

	private void CancelAndClose()
	{
		ResultImageData = null;
		base.DialogResult = false;
		Close();
	}

	private string RenderSelectionToBase64Jpeg()
	{
		double x = _selectionRect.X;
		double y = _selectionRect.Y;
		double width = _selectionRect.Width;
		double height = _selectionRect.Height;
		if (width < 1.0 || height < 1.0)
		{
			return string.Empty;
		}
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)base.ActualWidth, (int)base.ActualHeight, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(ShapeCanvas);
		Int32Rect sourceRect = new Int32Rect(Math.Max(0, (int)x), Math.Max(0, (int)y), (int)Math.Min(width, base.ActualWidth - x), (int)Math.Min(height, base.ActualHeight - y));
		if (sourceRect.Width < 1 || sourceRect.Height < 1)
		{
			return string.Empty;
		}
		CroppedBitmap source = new CroppedBitmap(renderTargetBitmap, sourceRect);
		int val = (int)(x * _dpiScaleX);
		int val2 = (int)(y * _dpiScaleY);
		int val3 = (int)(width * _dpiScaleX);
		int val4 = (int)(height * _dpiScaleY);
		val = Math.Max(0, Math.Min(val, _screenshot.Width - 1));
		val2 = Math.Max(0, Math.Min(val2, _screenshot.Height - 1));
		val3 = Math.Min(val3, _screenshot.Width - val);
		val4 = Math.Min(val4, _screenshot.Height - val2);
		if (val3 < 1 || val4 < 1)
		{
			return string.Empty;
		}
		using Bitmap image = _screenshot.Clone(new System.Drawing.Rectangle(val, val2, val3, val4), _screenshot.PixelFormat);
		using Bitmap bitmap = new Bitmap(val3, val4, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		bitmap.SetResolution(_screenshot.HorizontalResolution, _screenshot.VerticalResolution);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.DrawImage(image, 0, 0, val3, val4);
			using MemoryStream memoryStream = new MemoryStream();
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(source));
			pngBitmapEncoder.Save(memoryStream);
			memoryStream.Seek(0L, SeekOrigin.Begin);
			using Bitmap image2 = new Bitmap(memoryStream);
			graphics.DrawImage(image2, 0, 0, val3, val4);
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		ImageCodecInfo imageCodecInfo = ImageCodecInfo.GetImageEncoders().FirstOrDefault((ImageCodecInfo c) => c.FormatID == ImageFormat.Jpeg.Guid);
		if (imageCodecInfo != null)
		{
			using EncoderParameters encoderParameters = new EncoderParameters(1);
			encoderParameters.Param[0] = new EncoderParameter(Encoder.Quality, 75L);
			bitmap.Save(memoryStream2, imageCodecInfo, encoderParameters);
		}
		else
		{
			bitmap.Save(memoryStream2, ImageFormat.Jpeg);
		}
		return Convert.ToBase64String(memoryStream2.ToArray());
	}

	private static Rect ToRect(System.Windows.Point a, System.Windows.Point b)
	{
		return new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
	}

	private static BitmapImage BitmapToBitmapImage(Bitmap bmp)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bmp.Save(memoryStream, ImageFormat.Png);
		memoryStream.Seek(0L, SeekOrigin.Begin);
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.StreamSource = memoryStream;
		bitmapImage.EndInit();
		bitmapImage.Freeze();
		return bitmapImage;
	}

}
