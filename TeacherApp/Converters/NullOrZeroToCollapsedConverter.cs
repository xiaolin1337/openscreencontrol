using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TeacherApp.Converters;

[ValueConversion(typeof(object), typeof(Visibility))]
public class NullOrZeroToCollapsedConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		if (value is string value2)
		{
			return string.IsNullOrEmpty(value2) ? Visibility.Collapsed : Visibility.Visible;
		}
		if (value is int)
		{
			return ((int)value == 0) ? Visibility.Collapsed : Visibility.Visible;
		}
		return (value == null) ? Visibility.Collapsed : Visibility.Visible;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotSupportedException();
	}
}
