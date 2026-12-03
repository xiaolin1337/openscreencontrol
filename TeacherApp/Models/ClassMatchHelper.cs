using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TeacherApp.Models;

public static class ClassMatchHelper
{
	public const int MergedClassOrderStride = 100;

	private static readonly Dictionary<string, string> MajorMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["云计算技术应用"] = "云计算",
		["人工智能技术应用"] = "人工智能",
		["商务软件开发与应用"] = "商务软件",
		["物联网应用技术"] = "物联网",
		["移动互联网应用技术"] = "移动互联",
		["网站开发与维护"] = "网站开发",
		["网络与信息安全"] = "网络安全",
		["计算机网络应用"] = "计网"
	};

	private static readonly Regex ClassNameRegex = new Regex("^(\\d{2})(.+?)(?:高级|预备技师|中级|初级|技师)?[（\\(](\\d+)年[）\\)](\\d+)班$", RegexOptions.Compiled);

	public static bool SafeEquals(string? a, string? b)
	{
		if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
		{
			return false;
		}
		return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
	}

	public static bool SameClass(string? a, string? b)
	{
		return SafeEquals(a, b);
	}

	public static string StudentKey(string? className, string? studentNumber, string? studentName)
	{
		if (!string.IsNullOrWhiteSpace(studentNumber))
		{
			return "SN:" + studentNumber.Trim();
		}
		return "CN:" + (className ?? string.Empty).Trim() + "|" + (studentName ?? string.Empty).Trim();
	}

	public static string VirtualClientId(string? className, string? studentNumber, string? studentName)
	{
		return "virtual-" + StudentKey(className, studentNumber, studentName).Replace(':', '_').Replace('|', '_');
	}

	public static string ToSafeFileName(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return "未分班";
		}
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		string text = string.Join("_", name.Trim().Split(invalidFileNameChars));
		if (!string.IsNullOrWhiteSpace(text))
		{
			return text;
		}
		return "未分班";
	}

	public static HashSet<string> FindDuplicatedNames(IEnumerable<string?> names)
	{
		return new HashSet<string>(from g in (from n in names
				where !string.IsNullOrWhiteSpace(n)
				select n.Trim()).GroupBy<string, string>((string n) => n, StringComparer.OrdinalIgnoreCase)
			where g.Count() > 1
			select g.Key, StringComparer.OrdinalIgnoreCase);
	}

	public static List<string> SplitClassNames(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return new List<string>();
		}
		return raw.Split(new char[6] { ',', '，', '+', '、', ';', '；' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct<string>(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static int GetClassOrderOffset(IReadOnlyList<string> classNames, string? className)
	{
		if (classNames == null || classNames.Count <= 1)
		{
			return 0;
		}
		for (int i = 0; i < classNames.Count; i++)
		{
			if (SameClass(classNames[i], className))
			{
				return i * 100;
			}
		}
		return 0;
	}

	public static int StripClassOrderOffset(int order)
	{
		if (order <= 100)
		{
			return order;
		}
		return order % 100;
	}

	public static string SimplifyClassName(string? originalName)
	{
		if (string.IsNullOrWhiteSpace(originalName))
		{
			return string.Empty;
		}
		originalName = originalName.Trim();
		Match match = ClassNameRegex.Match(originalName);
		if (!match.Success)
		{
			return originalName;
		}
		string value = match.Groups[1].Value;
		string text = match.Groups[2].Value.Trim();
		string value2 = match.Groups[3].Value;
		string value3 = match.Groups[4].Value;
		string value5;
		string value4 = (MajorMap.TryGetValue(text, out value5) ? value5 : text);
		return $"{value}{value4}{value2}-{value3}";
	}
}
