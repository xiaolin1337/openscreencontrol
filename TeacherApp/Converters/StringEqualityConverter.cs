using System;
using System.Globalization;
using System.Windows.Data;

namespace TeacherApp.Converters;

public class StringEqualityConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		return value is string text && parameter is string text2 && text == text2;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		bool flag = default(bool);
		int num;
		if (value is bool)
		{
			flag = (bool)value;
			num = 1;
		}
		else
		{
			num = 0;
		}
		if (((uint)num & (flag ? 1u : 0u)) != 0 && parameter is string result)
		{
			return result;
		}
		return Binding.DoNothing;
	}
}
