using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Shared.Utilities;

namespace TeacherApp.Models;

public class ScoreRegistry
{
	private readonly Dictionary<string, StudentScoreRecord> _records = new Dictionary<string, StudentScoreRecord>();

	private readonly object _lock = new object();

	public static string DataDirectory => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");

	public static string TodayFilePath
	{
		get
		{
			string dataDirectory = DataDirectory;
			Directory.CreateDirectory(dataDirectory);
			return Path.Combine(dataDirectory, $"{DateTime.Now:yyyy-MM-dd}.json");
		}
	}

	public static string DefaultFilePath => TodayFilePath;

	public StudentScoreRecord GetOrCreate(string studentNumber, string studentName = "")
	{
		lock (_lock)
		{
			if (_records.TryGetValue(studentNumber, out StudentScoreRecord value))
			{
				if (!string.IsNullOrEmpty(studentName) && value.StudentName != studentName)
				{
					value.StudentName = studentName;
				}
				return value;
			}
			value = new StudentScoreRecord
			{
				StudentNumber = studentNumber,
				StudentName = studentName,
				ClassroomScore = 100
			};
			_records[studentNumber] = value;
			return value;
		}
	}

	public bool TryGet(string studentNumber, out StudentScoreRecord? record)
	{
		lock (_lock)
		{
			return _records.TryGetValue(studentNumber, out record);
		}
	}

	public List<StudentScoreRecord> GetAll()
	{
		lock (_lock)
		{
			return _records.Values.ToList();
		}
	}

	public void Clear()
	{
		lock (_lock)
		{
			_records.Clear();
		}
	}

	public StudentScoreRecord InitScore(string studentNumber, string studentName)
	{
		lock (_lock)
		{
			if (_records.TryGetValue(studentNumber, out StudentScoreRecord value))
			{
				if (!string.IsNullOrEmpty(studentName))
				{
					value.StudentName = studentName;
				}
				return value;
			}
			StudentScoreRecord studentScoreRecord = new StudentScoreRecord
			{
				StudentNumber = studentNumber,
				StudentName = studentName,
				ClassroomScore = 100
			};
			_records[studentNumber] = studentScoreRecord;
			return studentScoreRecord;
		}
	}

	public void SaveToFile(string path)
	{
		try
		{
			string contents = JsonConvert.SerializeObject(new ScoreDataFile
			{
				SaveTime = DateTime.Now,
				Records = GetAll()
			}, Formatting.Indented);
			File.WriteAllText(path, contents, Encoding.UTF8);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("保存积分数据失败", ex);
		}
	}

	public int ImportFromFile(string path)
	{
		try
		{
			ScoreDataFile scoreDataFile = JsonConvert.DeserializeObject<ScoreDataFile>(File.ReadAllText(path, Encoding.UTF8));
			if (scoreDataFile?.Records == null)
			{
				return 0;
			}
			int num = 0;
			lock (_lock)
			{
				foreach (StudentScoreRecord record in scoreDataFile.Records)
				{
					if (!string.IsNullOrEmpty(record.StudentNumber))
					{
						_records[record.StudentNumber] = record;
						num++;
					}
				}
			}
			return num;
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("导入积分数据失败", ex);
			return -1;
		}
	}

	public static List<string> FindCurrentMonthFiles()
	{
		string dataDirectory = DataDirectory;
		if (!Directory.Exists(dataDirectory))
		{
			return new List<string>();
		}
		string text = DateTime.Now.ToString("yyyy-MM");
		return (from f in Directory.GetFiles(dataDirectory, text + "-*.json")
			orderby f descending
			select f).ToList();
	}
}
