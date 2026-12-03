using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;

namespace TeacherApp.Models;

public class BroadcastAppGroup
{
	public string Name { get; init; } = string.Empty;

	public string Icon { get; init; } = "\ud83d\udcc4";

	public string[] ProcessNames { get; init; } = Array.Empty<string>();

	public string[] Keywords { get; init; } = Array.Empty<string>();

	public ObservableCollection<WindowItem> Windows { get; } = new ObservableCollection<WindowItem>();

	public bool HasWindows => Windows.Count > 0;

	public bool Matches(string windowTitle, string processName = "")
	{
		if (!string.IsNullOrWhiteSpace(processName) && ProcessNames.Length != 0)
		{
			string cleanProc = processName.Trim();
			if (cleanProc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				string text = cleanProc;
				cleanProc = text.Substring(0, text.Length - 4);
			}
			if (ProcessNames.Any(delegate(string p)
			{
				string text3 = p.Trim();
				if (text3.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					string text4 = text3;
					text3 = text4.Substring(0, text4.Length - 4);
				}
				return string.Equals(text3, cleanProc, StringComparison.OrdinalIgnoreCase);
			}))
			{
				return true;
			}
		}
		if (!string.IsNullOrWhiteSpace(windowTitle) && Keywords.Length != 0)
		{
			string text2 = Regex.Replace(windowTitle, "[\\u200B-\\u200D\\uFEFF]", "");
			string lower = text2.ToLowerInvariant();
			return Keywords.Any((string k) => lower.Contains(k.ToLowerInvariant()));
		}
		return false;
	}
}
