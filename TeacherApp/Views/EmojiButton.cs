using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Emoji.Wpf;

namespace TeacherApp.Views;

public class EmojiButton : Button
{
	private static readonly int[] EmojiCodePoints = new int[30]
	{
		128512, 128514, 129315, 128522, 128525, 129300, 128558, 128546, 128545, 128077,
		128078, 128079, 127881, 10084, 128293, 11088, 9989, 10060, 9888, 128161,
		128221, 128204, 127919, 127942, 128170, 128075, 128591, 129309, 9995, 128064
	};

	private static readonly string[] Emojis = EmojiCodePoints.Select(char.ConvertFromUtf32).ToArray();

	public static readonly DependencyProperty TargetTextBoxProperty = DependencyProperty.Register("TargetTextBox", typeof(System.Windows.Controls.TextBox), typeof(EmojiButton));

	public System.Windows.Controls.TextBox TargetTextBox
	{
		get
		{
			return (System.Windows.Controls.TextBox)GetValue(TargetTextBoxProperty);
		}
		set
		{
			SetValue(TargetTextBoxProperty, value);
		}
	}

	public EmojiButton()
	{
		base.Content = new Emoji.Wpf.TextBlock
		{
			Text = char.ConvertFromUtf32(128512),
			FontSize = 16.0
		};
		base.Width = 36.0;
		base.Height = 36.0;
		base.Cursor = Cursors.Hand;
		base.Background = Brushes.Transparent;
		base.BorderThickness = new Thickness(0.0);
		base.Click += OnClick;
	}

	private void OnClick(object sender, RoutedEventArgs e)
	{
		Popup popup = new Popup
		{
			StaysOpen = false,
			Placement = PlacementMode.Top,
			PlacementTarget = this
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Width = 240.0,
			Background = Brushes.White
		};
		Border border = new Border
		{
			Child = wrapPanel,
			BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(4.0),
			Background = Brushes.White
		};
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 8.0,
			ShadowDepth = 2.0,
			Opacity = 0.2,
			Color = Colors.Black
		};
		string[] emojis = Emojis;
		foreach (string emoji in emojis)
		{
			Button button = new Button
			{
				Content = new Emoji.Wpf.TextBlock
				{
					Text = emoji,
					FontSize = 18.0
				},
				Width = 36.0,
				Height = 36.0,
				Background = Brushes.Transparent,
				BorderThickness = new Thickness(0.0),
				Cursor = Cursors.Hand
			};
			button.Click += delegate
			{
				if (TargetTextBox != null)
				{
					int caretIndex = TargetTextBox.CaretIndex;
					TargetTextBox.Text = TargetTextBox.Text.Insert(caretIndex, emoji);
					TargetTextBox.CaretIndex = caretIndex + emoji.Length;
					TargetTextBox.Focus();
				}
				popup.IsOpen = false;
			};
			wrapPanel.Children.Add(button);
		}
		popup.Child = border;
		popup.IsOpen = true;
	}
}
