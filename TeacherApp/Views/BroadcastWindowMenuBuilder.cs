using System;
using System.Windows;
using System.Windows.Controls;
using TeacherApp.Models;
using TeacherApp.ViewModels;

namespace TeacherApp.Views;

internal static class BroadcastWindowMenuBuilder
{
	public static void PopulateWindowSelectionItems(MainViewModel vm, ItemCollection items, Action<WindowItem?> onSelect)
	{
		MenuItem menuItem = new MenuItem
		{
			Header = "\ud83d\udda5\ufe0f  全屏广播（默认）",
			FontWeight = FontWeights.SemiBold,
			IsCheckable = true,
			IsChecked = (vm.SelectedBroadcastWindow == null || vm.SelectedBroadcastWindow.Handle == IntPtr.Zero)
		};
		menuItem.Click += delegate
		{
			onSelect(null);
		};
		items.Add(menuItem);
		items.Add(new Separator());
		foreach (BroadcastAppGroup pinnedGroup in vm.PinnedGroups)
		{
			if (pinnedGroup.Windows.Count == 0)
			{
				items.Add(new MenuItem
				{
					Header = pinnedGroup.Icon + "  " + pinnedGroup.Name + "（未运行）",
					IsEnabled = false
				});
				continue;
			}
			if (pinnedGroup.Windows.Count == 1)
			{
				WindowItem win = pinnedGroup.Windows[0];
				MenuItem menuItem2 = new MenuItem
				{
					Header = pinnedGroup.Icon + "  " + TruncateTitle(win.Title, 36),
					IsCheckable = true,
					IsChecked = (vm.SelectedBroadcastWindow?.Handle == win.Handle)
				};
				menuItem2.Click += delegate
				{
					onSelect(win);
				};
				items.Add(menuItem2);
				continue;
			}
			MenuItem menuItem3 = new MenuItem
			{
				Header = $"{pinnedGroup.Icon}  {pinnedGroup.Name}（{pinnedGroup.Windows.Count} 个窗口）"
			};
			foreach (WindowItem win2 in pinnedGroup.Windows)
			{
				MenuItem menuItem4 = new MenuItem
				{
					Header = TruncateTitle(win2.Title, 40),
					IsCheckable = true,
					IsChecked = (vm.SelectedBroadcastWindow?.Handle == win2.Handle)
				};
				menuItem4.Click += delegate
				{
					onSelect(win2);
				};
				menuItem3.Items.Add(menuItem4);
			}
			items.Add(menuItem3);
		}
		if (vm.OtherBroadcastWindows.Count <= 0)
		{
			return;
		}
		items.Add(new Separator());
		MenuItem menuItem5 = new MenuItem
		{
			Header = $"▷  其他（{vm.OtherBroadcastWindows.Count} 个）"
		};
		foreach (WindowItem win3 in vm.OtherBroadcastWindows)
		{
			MenuItem menuItem6 = new MenuItem
			{
				Header = TruncateTitle(win3.Title, 40),
				IsCheckable = true,
				IsChecked = (vm.SelectedBroadcastWindow?.Handle == win3.Handle)
			};
			menuItem6.Click += delegate
			{
				onSelect(win3);
			};
			menuItem5.Items.Add(menuItem6);
		}
		items.Add(menuItem5);
	}

	public static string TruncateTitle(string title, int maxLen)
	{
		if (title.Length <= maxLen)
		{
			return title;
		}
		return title.Substring(0, maxLen) + "…";
	}
}
