using System;
using System.Linq;
using System.Windows;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class ThemeService
{
	private static ThemeService? _instance;

	private readonly string[] _themeNames = new string[4] { "暗蓝", "暗绿", "浅色", "午夜紫" };

	private readonly string[] _themePaths = new string[4] { "Styles/Themes/DarkBlueTheme.xaml", "Styles/Themes/DarkGreenTheme.xaml", "Styles/Themes/LightTheme.xaml", "Styles/Themes/MidnightPurpleTheme.xaml" };

	private int _currentThemeIndex = -1;

	private ResourceDictionary? _currentThemeDictionary;

	public static ThemeService Instance => _instance ?? (_instance = new ThemeService());

	public string[] ThemeNames => _themeNames;

	public int CurrentThemeIndex => _currentThemeIndex;

	public event Action<int>? ThemeChanged;

	public void ApplyTheme(int index)
	{
		if (index < 0 || index >= _themePaths.Length)
		{
			return;
		}
		Application current = Application.Current;
		if (current == null)
		{
			return;
		}
		if (_currentThemeDictionary != null)
		{
			current.Resources.MergedDictionaries.Remove(_currentThemeDictionary);
		}
		else
		{
			foreach (ResourceDictionary item in current.Resources.MergedDictionaries.Where((ResourceDictionary d) => d.Source != null && d.Source.OriginalString.Contains("Theme")).ToList())
			{
				current.Resources.MergedDictionaries.Remove(item);
			}
		}
		ResourceDictionary resourceDictionary = new ResourceDictionary
		{
			Source = new Uri(_themePaths[index], UriKind.Relative)
		};
		current.Resources.MergedDictionaries.Insert(0, resourceDictionary);
		_currentThemeDictionary = resourceDictionary;
		_currentThemeIndex = index;
		this.ThemeChanged?.Invoke(index);
	}

	public void LoadSavedTheme()
	{
		TeacherConfig teacherConfig = TeacherConfig.Load();
		ApplyTheme(teacherConfig.ThemeIndex);
	}

	public void SaveTheme(int index)
	{
		TeacherConfig teacherConfig = TeacherConfig.Load();
		teacherConfig.ThemeIndex = index;
		teacherConfig.Save();
	}
}
