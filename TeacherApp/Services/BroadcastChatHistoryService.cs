using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Shared.Models;
using Shared.Utilities;

namespace TeacherApp.Services;

public class BroadcastChatHistoryService
{
	private readonly string _historyDir;

	private readonly string _todayFile;

	private readonly string _today;

	private readonly List<ChatHistoryEntry> _entries = new List<ChatHistoryEntry>();

	private readonly object _lock = new object();

	public BroadcastChatHistoryService()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		_historyDir = Path.Combine(folderPath, "SmartClassroom", "ChatHistory");
		Directory.CreateDirectory(_historyDir);
		_today = DateTime.Today.ToString("yyyy-MM-dd");
		_todayFile = Path.Combine(_historyDir, _today + ".json");
	}

	public List<ChatHistoryEntry> LoadTodayHistory()
	{
		lock (_lock)
		{
			_entries.Clear();
			if (File.Exists(_todayFile))
			{
				try
				{
					List<ChatHistoryEntry> list = JsonSerializer.Deserialize<List<ChatHistoryEntry>>(File.ReadAllText(_todayFile));
					if (list != null)
					{
						_entries.AddRange(list);
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[ChatHistory] 加载历史失败: " + ex.Message);
				}
			}
			CleanupOldFiles();
			return new List<ChatHistoryEntry>(_entries);
		}
	}

	public void Append(string senderName, string content, bool isTeacher)
	{
		ChatHistoryEntry item = new ChatHistoryEntry
		{
			SenderName = senderName,
			Content = content,
			IsTeacher = isTeacher,
			TimeTicks = DateTime.UtcNow.Ticks
		};
		lock (_lock)
		{
			_entries.Add(item);
			SaveNoLock();
		}
	}

	public List<ChatHistoryEntry> GetTodayEntries()
	{
		lock (_lock)
		{
			return new List<ChatHistoryEntry>(_entries);
		}
	}

	private void SaveNoLock()
	{
		try
		{
			string contents = JsonSerializer.Serialize(_entries, new JsonSerializerOptions
			{
				WriteIndented = false
			});
			File.WriteAllText(_todayFile, contents);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[ChatHistory] 保存失败: " + ex.Message);
		}
	}

	private void CleanupOldFiles()
	{
		try
		{
			string[] files = Directory.GetFiles(_historyDir, "*.json");
			foreach (string path in files)
			{
				if (Path.GetFileNameWithoutExtension(path) != _today)
				{
					File.Delete(path);
				}
			}
		}
		catch
		{
		}
	}
}
