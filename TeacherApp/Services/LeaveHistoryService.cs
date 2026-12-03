using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Shared.Utilities;

namespace TeacherApp.Services;

public class LeaveHistoryService
{
	private readonly string _historyDir;

	private readonly string _todayFile;

	private readonly List<LeaveRecord> _records = new List<LeaveRecord>();

	private readonly object _lock = new object();

	public LeaveHistoryService()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		_historyDir = Path.Combine(folderPath, "SmartClassroom", "LeaveHistory");
		Directory.CreateDirectory(_historyDir);
		string text = DateTime.Today.ToString("yyyy-MM-dd");
		_todayFile = Path.Combine(_historyDir, text + ".json");
	}

	public List<LeaveRecord> LoadTodayLeave()
	{
		lock (_lock)
		{
			_records.Clear();
			if (File.Exists(_todayFile))
			{
				try
				{
					List<LeaveRecord> list = JsonSerializer.Deserialize<List<LeaveRecord>>(File.ReadAllText(_todayFile));
					if (list != null)
					{
						_records.AddRange(list);
					}
				}
				catch (Exception ex)
				{
					SimpleLogger.Warn("[LeaveHistory] 加载失败: " + ex.Message);
				}
			}
			CleanupOldFiles();
			return new List<LeaveRecord>(_records);
		}
	}

	public void Append(LeaveRecord record)
	{
		lock (_lock)
		{
			_records.Add(record);
			SaveNoLock();
		}
	}

	public void UpdateStatus(string requestId, string status, long leaveEndTimeTicks = 0L)
	{
		lock (_lock)
		{
			LeaveRecord leaveRecord = _records.FirstOrDefault((LeaveRecord x) => x.RequestId == requestId);
			if (leaveRecord != null)
			{
				leaveRecord.LeaveStatus = status;
				if (leaveEndTimeTicks > 0)
				{
					leaveRecord.LeaveEndTimeTicks = leaveEndTimeTicks;
				}
				SaveNoLock();
			}
		}
	}

	private void SaveNoLock()
	{
		try
		{
			string contents = JsonSerializer.Serialize(_records, new JsonSerializerOptions
			{
				WriteIndented = false
			});
			File.WriteAllText(_todayFile, contents);
		}
		catch (Exception ex)
		{
			SimpleLogger.Warn("[LeaveHistory] 保存失败: " + ex.Message);
		}
	}

	private void CleanupOldFiles()
	{
		try
		{
			string strB = DateTime.Today.ToString("yyyy-MM-dd");
			string[] files = Directory.GetFiles(_historyDir, "*.json");
			foreach (string path in files)
			{
				if (string.Compare(Path.GetFileNameWithoutExtension(path), strB, StringComparison.Ordinal) < 0)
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
