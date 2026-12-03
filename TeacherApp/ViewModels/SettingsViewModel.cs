using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel.__Internals;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using TeacherApp.Models;
using TeacherApp.Services;
using TeacherApp.Views;

namespace TeacherApp.ViewModels;

public class SettingsViewModel : ObservableObject
{
	private readonly TeacherConfig _config;

	[ObservableProperty]
	private int _selectedThemeIndex;

	[ObservableProperty]
	private string[] _themeNames;

	[ObservableProperty]
	private bool _monitorStudentIdle;

	[ObservableProperty]
	private bool _notifyStudentScore;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? saveSettingsCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	private RelayCommand? importScoreDataCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public int SelectedThemeIndex
	{
		get
		{
			return _selectedThemeIndex;
		}
		set
		{
			if (!EqualityComparer<int>.Default.Equals(_selectedThemeIndex, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.SelectedThemeIndex);
				_selectedThemeIndex = value;
				OnSelectedThemeIndexChanged(value);
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.SelectedThemeIndex);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public string[] ThemeNames
	{
		get
		{
			return _themeNames;
		}
		[MemberNotNull("_themeNames")]
		set
		{
			if (!EqualityComparer<string[]>.Default.Equals(_themeNames, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.ThemeNames);
				_themeNames = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.ThemeNames);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool MonitorStudentIdle
	{
		get
		{
			return _monitorStudentIdle;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_monitorStudentIdle, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.MonitorStudentIdle);
				_monitorStudentIdle = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.MonitorStudentIdle);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public bool NotifyStudentScore
	{
		get
		{
			return _notifyStudentScore;
		}
		set
		{
			if (!EqualityComparer<bool>.Default.Equals(_notifyStudentScore, value))
			{
				OnPropertyChanging(__KnownINotifyPropertyChangingArgs.NotifyStudentScore);
				_notifyStudentScore = value;
				OnPropertyChanged(__KnownINotifyPropertyChangedArgs.NotifyStudentScore);
			}
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand SaveSettingsCommand => saveSettingsCommand ?? (saveSettingsCommand = new RelayCommand(SaveSettings));

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.2.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ImportScoreDataCommand => importScoreDataCommand ?? (importScoreDataCommand = new RelayCommand(ImportScoreData));

	public SettingsViewModel()
	{
		_config = TeacherConfig.Load();
		_themeNames = ThemeService.Instance.ThemeNames;
		_selectedThemeIndex = ThemeService.Instance.CurrentThemeIndex;
		_monitorStudentIdle = _config.MonitorStudentIdle;
		_notifyStudentScore = _config.NotifyStudentScore;
	}

	[RelayCommand]
	private void SaveSettings()
	{
		ThemeService.Instance.SaveTheme(SelectedThemeIndex);
		_config.MonitorStudentIdle = MonitorStudentIdle;
		_config.NotifyStudentScore = NotifyStudentScore;
		_config.ThemeIndex = SelectedThemeIndex;
		_config.Save();
		StyledMessageBox.Show("设置已保存");
	}

	[RelayCommand]
	private void ImportScoreData()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "导入积分数据",
			Filter = "JSON 文件|*.json",
			DefaultExt = ".json"
		};
		if (openFileDialog.ShowDialog() != true)
		{
			return;
		}
		try
		{
			ScoreRegistry scoreRegistry = new ScoreRegistry();
			int value = scoreRegistry.ImportFromFile(openFileDialog.FileName);
			scoreRegistry.SaveToFile(ScoreRegistry.DefaultFilePath);
			StyledMessageBox.Show($"成功导入 {value} 条积分记录，将在下次上课时生效", "导入成功");
		}
		catch (Exception ex)
		{
			StyledMessageBox.Show("导入失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.ObservablePropertyGenerator", "8.2.0.0")]
	private void OnSelectedThemeIndexChanged(int value)
	{
		ThemeService.Instance.ApplyTheme(value);
	}
}
