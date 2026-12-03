using System;
using System.Collections.Generic;
using System.IO;

namespace Shared.Utilities;

public static class SimpleLogger
{
	private static readonly object _lock = new object();

	private static string _logDirectory = string.Empty;

	private static string _prefix = "app";

	private static readonly HashSet<string> _sensitiveWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "10.104.4.252" };

	public static bool Enabled { get; set; } = false;

	public static bool IsDebugEnabled { get; set; } = false;

	public static Action<string, string>? LogHook { get; set; }

	public static void Initialize(string logDirectory, string prefix)
	{
		_logDirectory = logDirectory;
		_prefix = prefix;
		try
		{
			if (!Directory.Exists(_logDirectory))
			{
				Directory.CreateDirectory(_logDirectory);
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[SimpleLogger] Failed to create log directory '" + _logDirectory + "': " + ex.Message);
		}
	}

	public static void Info(string message)
	{
		WriteLog("INFO", message);
	}

	public static void Warn(string message)
	{
		WriteLog("WARN", message);
	}

	public static void Error(string message, Exception? ex = null)
	{
		string message2 = ((ex != null) ? $"{message} | Exception: {ex}" : message);
		WriteLog("ERROR", message2);
	}

	public static void Debug(string message)
	{
		if (IsDebugEnabled)
		{
			WriteLog("DEBUG", message);
		}
	}

	public static void RegisterSensitiveWord(string word)
	{
		if (!string.IsNullOrWhiteSpace(word))
		{
			lock (_lock)
			{
				_sensitiveWords.Add(word.Trim());
			}
		}
	}

	private static string Sanitize(string message)
	{
		if (string.IsNullOrEmpty(message))
		{
			return message;
		}
		if (!string.IsNullOrEmpty("10.104.4.252") && message.Contains("10.104.4.252", StringComparison.OrdinalIgnoreCase))
		{
			message = message.Replace("10.104.4.252", "*.*.*.*", StringComparison.OrdinalIgnoreCase);
		}
		lock (_lock)
		{
			foreach (string sensitiveWord in _sensitiveWords)
			{
				if (message.Contains(sensitiveWord, StringComparison.OrdinalIgnoreCase))
				{
					message = message.Replace(sensitiveWord, "*.*.*.*", StringComparison.OrdinalIgnoreCase);
				}
			}
			return message;
		}
	}

	private static void WriteLog(string level, string message)
	{
		if (!Enabled)
		{
			return;
		}
		try
		{
			message = Sanitize(message);
			string value = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
			string text = $"[{value}] [{level}] {message}";
			LogHook?.Invoke(level, message);
			Console.WriteLine(text);
			if (!string.IsNullOrEmpty(_logDirectory))
			{
				lock (_lock)
				{
					string path = $"{_prefix}_{DateTime.Now:yyyyMMdd}.log";
					File.AppendAllText(Path.Combine(_logDirectory, path), text + Environment.NewLine);
					return;
				}
			}
		}
		catch
		{
		}
	}
}
