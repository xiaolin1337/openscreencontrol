using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace TeacherApp.Views;

public partial class StyledMessageBox : Window
{









	public MessageBoxResult Result { get; private set; }

	public string InputText { get; private set; } = "";

	private StyledMessageBox()
	{
		InitializeComponent();
		base.KeyDown += delegate(object s, KeyEventArgs e)
		{
			if (e.Key == Key.Escape)
			{
				Result = MessageBoxResult.Cancel;
				Close();
			}
			else if (e.Key == Key.Return)
			{
				Result = MessageBoxResult.OK;
				InputText = InputBox.Text;
				Close();
			}
		};
	}

	private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ClickCount == 1)
		{
			DragMove();
		}
	}

	public static MessageBoxResult Show(string message, string title = "提示", MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.Asterisk)
	{
		StyledMessageBox styledMessageBox = new StyledMessageBox();
		styledMessageBox.TitleText.Text = title;
		styledMessageBox.MessageText.Text = message;
		TextBlock iconText = styledMessageBox.IconText;
		iconText.Text = icon switch
		{
			MessageBoxImage.Hand => "❌", 
			MessageBoxImage.Exclamation => "⚠\ufe0f", 
			MessageBoxImage.Question => "❓", 
			_ => "ℹ\ufe0f", 
		};
		Style style = ((icon == MessageBoxImage.Hand || icon == MessageBoxImage.Exclamation) ? ((Style)styledMessageBox.FindResource("DangerButton")) : ((Style)styledMessageBox.FindResource("PrimaryButton")));
		Style style2 = (Style)styledMessageBox.FindResource("SecondaryButton");
		switch (buttons)
		{
		case MessageBoxButton.OK:
			AddButton(styledMessageBox, "确定", MessageBoxResult.OK, style, isDefault: true);
			break;
		case MessageBoxButton.OKCancel:
			AddButton(styledMessageBox, "取消", MessageBoxResult.Cancel, style2, isDefault: false);
			AddButton(styledMessageBox, "确定", MessageBoxResult.OK, style, isDefault: true);
			break;
		case MessageBoxButton.YesNo:
			AddButton(styledMessageBox, "否", MessageBoxResult.No, style2, isDefault: false);
			AddButton(styledMessageBox, "是", MessageBoxResult.Yes, style, isDefault: true);
			break;
		case MessageBoxButton.YesNoCancel:
			AddButton(styledMessageBox, "取消", MessageBoxResult.Cancel, style2, isDefault: false);
			AddButton(styledMessageBox, "否", MessageBoxResult.No, style2, isDefault: false);
			AddButton(styledMessageBox, "是", MessageBoxResult.Yes, style, isDefault: true);
			break;
		}
		Application current = Application.Current;
		if (current != null && current.MainWindow?.IsVisible == true)
		{
			styledMessageBox.Owner = Application.Current.MainWindow;
		}
		styledMessageBox.ShowDialog();
		return styledMessageBox.Result;
	}

	public static (MessageBoxResult Result, string Text) ShowInput(string message, string title = "输入", string defaultValue = "")
	{
		StyledMessageBox dlg = new StyledMessageBox();
		dlg.TitleText.Text = title;
		dlg.MessageText.Text = message;
		dlg.IconText.Text = "✏\ufe0f";
		dlg.InputBox.Visibility = Visibility.Visible;
		dlg.InputBox.Text = defaultValue;
		Style style = (Style)dlg.FindResource("PrimaryButton");
		Style style2 = (Style)dlg.FindResource("SecondaryButton");
		AddButton(dlg, "取消", MessageBoxResult.Cancel, style2, isDefault: false);
		AddButton(dlg, "确定", MessageBoxResult.OK, style, isDefault: true);
		Application current = Application.Current;
		if (current != null && current.MainWindow?.IsVisible == true)
		{
			dlg.Owner = Application.Current.MainWindow;
		}
		dlg.Loaded += delegate
		{
			dlg.InputBox.Focus();
			dlg.InputBox.SelectAll();
		};
		dlg.ShowDialog();
		dlg.InputText = dlg.InputBox.Text;
		return (Result: dlg.Result, Text: (dlg.Result == MessageBoxResult.OK) ? dlg.InputBox.Text : "");
	}

	public static bool ShowProgress(string message, string title, Func<IProgress<int>, CancellationToken, Task> work)
	{
		StyledMessageBox dlg = new StyledMessageBox();
		dlg.TitleText.Text = title;
		dlg.MessageText.Text = message;
		dlg.IconText.Text = "⏳";
		dlg.ProgressPanel.Visibility = Visibility.Visible;
		CancellationTokenSource cts = new CancellationTokenSource();
		Style style = (Style)dlg.FindResource("SecondaryButton");
		AddButton(dlg, "取消", MessageBoxResult.Cancel, style, isDefault: false);
		bool completed = false;
		Progress<int> progress = new Progress<int>(delegate(int value)
		{
			dlg.ProgressBarCtrl.Value = value;
			dlg.ProgressText.Text = $"{value}%";
			if (value >= 100)
			{
				completed = true;
				dlg.Dispatcher.InvokeAsync(delegate
				{
					dlg.Close();
				});
			}
		});
		dlg.Closing += delegate
		{
			if (!completed)
			{
				cts.Cancel();
			}
		};
		Application current = Application.Current;
		if (current != null && current.MainWindow?.IsVisible == true)
		{
			dlg.Owner = Application.Current.MainWindow;
		}
		Task.Run(async delegate
		{
			try
			{
				await work(progress, cts.Token);
			}
			catch (OperationCanceledException)
			{
			}
			catch
			{
			}
		});
		dlg.ShowDialog();
		return completed;
	}

	public static void ShowToast(string message, int durationMs = 3000)
	{
		Window toast = new Window
		{
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			Topmost = true,
			SizeToContent = SizeToContent.WidthAndHeight,
			ResizeMode = ResizeMode.NoResize
		};
		Border border = new Border
		{
			Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B")),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(16.0, 10.0, 16.0, 10.0),
			Margin = new Thickness(8.0),
			MinWidth = 200.0,
			MaxWidth = 400.0
		};
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 12.0,
			ShadowDepth = 2.0,
			Opacity = 0.25,
			Color = Colors.Black
		};
		TextBlock child = new TextBlock
		{
			Text = message,
			Foreground = Brushes.White,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap
		};
		border.Child = child;
		toast.Content = border;
		toast.Loaded += delegate
		{
			Rect workArea = SystemParameters.WorkArea;
			toast.Left = workArea.Right - toast.ActualWidth - 16.0;
			toast.Top = workArea.Bottom - toast.ActualHeight - 16.0;
		};
		toast.Show();
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(durationMs)
		};
		timer.Tick += delegate
		{
			timer.Stop();
			toast.Close();
		};
		timer.Start();
	}

	public static string? ShowOptions(string message, string title, string iconText, params (string Text, string ActionKey, bool IsPrimary, bool IsDefault, bool IsCancel)[] buttons)
	{
		StyledMessageBox dlg = new StyledMessageBox();
		dlg.TitleText.Text = title;
		dlg.MessageText.Text = message;
		dlg.IconText.Text = (string.IsNullOrEmpty(iconText) ? "❓" : iconText);
		Style style = (Style)dlg.FindResource("PrimaryButton");
		Style style2 = (Style)dlg.FindResource("SecondaryButton");
		string selectedKey = null;
		for (int i = 0; i < buttons.Length; i++)
		{
			(string Text, string ActionKey, bool IsPrimary, bool IsDefault, bool IsCancel) tuple = buttons[i];
			string item = tuple.Text;
			string item2 = tuple.ActionKey;
			bool item3 = tuple.IsPrimary;
			bool item4 = tuple.IsDefault;
			bool item5 = tuple.IsCancel;
			Button button = new Button
			{
				Content = item,
				Style = (item3 ? style : style2),
				IsDefault = item4,
				IsCancel = item5,
				MinWidth = 84.0,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			string currentKey = item2;
			button.Click += delegate
			{
				selectedKey = currentKey;
				dlg.Close();
			};
			dlg.ButtonPanel.Children.Add(button);
		}
		Application current = Application.Current;
		if (current != null && current.MainWindow?.IsVisible == true)
		{
			dlg.Owner = Application.Current.MainWindow;
		}
		dlg.ShowDialog();
		return selectedKey;
	}

	private static void AddButton(StyledMessageBox dlg, string text, MessageBoxResult result, Style style, bool isDefault)
	{
		Button button = new Button
		{
			Content = text,
			Style = style,
			IsDefault = isDefault,
			MinWidth = 72.0,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		button.Click += delegate
		{
			dlg.Result = result;
			dlg.InputText = dlg.InputBox.Text;
			dlg.Close();
		};
		dlg.ButtonPanel.Children.Add(button);
	}

}
