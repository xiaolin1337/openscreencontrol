using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Shared.Utilities;

namespace TeacherApp.Models;

public class RollCallOrderRegistry
{
	private static readonly Lazy<RollCallOrderRegistry> _instance = new Lazy<RollCallOrderRegistry>(() => new RollCallOrderRegistry());

	private RollCallOrderRegistryData _data = new RollCallOrderRegistryData();

	private readonly object _lock = new object();

	public static RollCallOrderRegistry Instance => _instance.Value;

	private string FilePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "custom_roll_call_orders_v2.json");

	private string LegacyFilePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "custom_roll_call_orders.json");

	public string ActiveVersionId
	{
		get
		{
			lock (_lock)
			{
				return _data.ActiveVersionId;
			}
		}
	}

	private RollCallOrderRegistry()
	{
		Load();
	}

	public List<RollCallVersion> GetVersions()
	{
		lock (_lock)
		{
			return new List<RollCallVersion>(_data.Versions);
		}
	}

	private static Dictionary<string, int> Normalize(Dictionary<string, int>? src)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		if (src == null)
		{
			return dictionary;
		}
		foreach (KeyValuePair<string, int> item in src)
		{
			if (!string.IsNullOrWhiteSpace(item.Key))
			{
				dictionary[item.Key.Trim()] = item.Value;
			}
		}
		return dictionary;
	}

	public void Load()
	{
		lock (_lock)
		{
			try
			{
				if (File.Exists(FilePath))
				{
					string value = File.ReadAllText(FilePath, Encoding.UTF8);
					_data = JsonConvert.DeserializeObject<RollCallOrderRegistryData>(value) ?? new RollCallOrderRegistryData();
				}
				else
				{
					_data = new RollCallOrderRegistryData();
					Dictionary<string, int> dictionary = new Dictionary<string, int>();
					if (File.Exists(LegacyFilePath))
					{
						try
						{
							dictionary = JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(LegacyFilePath, Encoding.UTF8)) ?? new Dictionary<string, int>();
						}
						catch (Exception ex)
						{
							SimpleLogger.Error("加载老版本点名数据失败，将创建新的默认数据", ex);
						}
					}
					_data.Versions.Add(new RollCallVersion
					{
						Id = "default",
						Name = "默认名单",
						IsSystem = true,
						IsSynced = false,
						Orders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
					});
					if (dictionary.Count > 0)
					{
						RollCallVersion rollCallVersion = new RollCallVersion
						{
							Id = "ver_legacy_imported",
							Name = "历史自定义名单",
							IsSystem = false,
							IsSynced = false,
							Orders = Normalize(dictionary)
						};
						_data.Versions.Add(rollCallVersion);
						_data.ActiveVersionId = rollCallVersion.Id;
					}
					else
					{
						_data.ActiveVersionId = "default";
					}
					Save();
				}
				RollCallOrderRegistryData data = _data;
				if (data.Versions == null)
				{
					List<RollCallVersion> list = (data.Versions = new List<RollCallVersion>());
				}
				foreach (RollCallVersion version in _data.Versions)
				{
					version.Orders = Normalize(version.Orders);
				}
				if (!_data.Versions.Exists((RollCallVersion v) => v.Id == "default"))
				{
					_data.Versions.Insert(0, new RollCallVersion
					{
						Id = "default",
						Name = "默认名单",
						IsSystem = true,
						IsSynced = false,
						Orders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
					});
				}
				if (string.IsNullOrEmpty(_data.ActiveVersionId) || !_data.Versions.Exists((RollCallVersion v) => v.Id == _data.ActiveVersionId))
				{
					_data.ActiveVersionId = "default";
				}
			}
			catch (Exception ex2)
			{
				SimpleLogger.Error("加载点名序号失败", ex2);
			}
		}
	}

	public void Save()
	{
		lock (_lock)
		{
			try
			{
				string directoryName = Path.GetDirectoryName(FilePath);
				if (directoryName != null && !Directory.Exists(directoryName))
				{
					Directory.CreateDirectory(directoryName);
				}
				string contents = JsonConvert.SerializeObject(_data, Formatting.Indented);
				File.WriteAllText(FilePath, contents, Encoding.UTF8);
			}
			catch (Exception ex)
			{
				SimpleLogger.Error("保存点名序号失败", ex);
			}
		}
	}

	public int GetOrder(string studentNumber, int defaultOrder)
	{
		if (string.IsNullOrWhiteSpace(studentNumber))
		{
			return defaultOrder;
		}
		lock (_lock)
		{
			if (_data.ActiveVersionId == "default")
			{
				return defaultOrder;
			}
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == _data.ActiveVersionId);
			if (rollCallVersion != null && rollCallVersion.Orders.TryGetValue(studentNumber.Trim(), out var value))
			{
				return value;
			}
			return defaultOrder;
		}
	}

	public void SetOrder(string studentNumber, int order)
	{
		if (string.IsNullOrWhiteSpace(studentNumber))
		{
			return;
		}
		lock (_lock)
		{
			if (!(_data.ActiveVersionId == "default"))
			{
				RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == _data.ActiveVersionId);
				if (rollCallVersion != null)
				{
					rollCallVersion.Orders[studentNumber.Trim()] = order;
					rollCallVersion.IsSynced = false;
				}
			}
		}
	}

	public bool ReplaceOrders(string versionId, Dictionary<string, int> orders)
	{
		lock (_lock)
		{
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == versionId);
			if (rollCallVersion == null || rollCallVersion.IsSystem)
			{
				return false;
			}
			rollCallVersion.Orders = Normalize(orders);
			rollCallVersion.IsSynced = false;
			Save();
			return true;
		}
	}

	public List<int> FindDuplicateOrders(string versionId, ISet<string>? validStudentNumbers = null)
	{
		lock (_lock)
		{
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == versionId);
			if (rollCallVersion == null)
			{
				return new List<int>();
			}
			return (from kv in rollCallVersion.Orders
				where validStudentNumbers == null || validStudentNumbers.Contains(kv.Key)
				group kv by kv.Value into g
				where g.Count() > 1
				select g.Key into n
				orderby n
				select n).ToList();
		}
	}

	public void SelectVersion(string id)
	{
		lock (_lock)
		{
			if (_data.Versions.Exists((RollCallVersion v) => v.Id == id))
			{
				_data.ActiveVersionId = id;
				Save();
			}
		}
	}

	public RollCallVersion CreateVersion(string name, Dictionary<string, int> orders, bool isSynced = false)
	{
		lock (_lock)
		{
			string text = "ver_" + DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
			RollCallVersion rollCallVersion = new RollCallVersion
			{
				Id = text,
				Name = name,
				IsSystem = false,
				IsSynced = isSynced,
				Orders = Normalize(orders)
			};
			_data.Versions.Add(rollCallVersion);
			_data.ActiveVersionId = text;
			Save();
			return rollCallVersion;
		}
	}

	public void ImportCloudVersion(string id, string name, Dictionary<string, int> orders, bool mergeOrders = false)
	{
		lock (_lock)
		{
			Dictionary<string, int> dictionary = Normalize(orders);
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == id);
			if (rollCallVersion != null)
			{
				rollCallVersion.Name = name;
				if (mergeOrders)
				{
					foreach (KeyValuePair<string, int> item in dictionary)
					{
						rollCallVersion.Orders[item.Key] = item.Value;
					}
				}
				else
				{
					rollCallVersion.Orders = dictionary;
				}
				rollCallVersion.IsSynced = true;
			}
			else
			{
				_data.Versions.Add(new RollCallVersion
				{
					Id = id,
					Name = name,
					IsSystem = false,
					IsSynced = true,
					Orders = dictionary
				});
			}
			Save();
		}
	}

	public bool RenameVersion(string id, string newName)
	{
		lock (_lock)
		{
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == id);
			if (rollCallVersion == null)
			{
				return false;
			}
			rollCallVersion.Name = newName;
			rollCallVersion.IsSynced = false;
			Save();
			return true;
		}
	}

	public bool DeleteVersion(string id)
	{
		lock (_lock)
		{
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == id);
			if (rollCallVersion == null || rollCallVersion.IsSystem)
			{
				return false;
			}
			_data.Versions.Remove(rollCallVersion);
			if (_data.ActiveVersionId == id)
			{
				_data.ActiveVersionId = "default";
			}
			Save();
			return true;
		}
	}

	public void MarkAsSynced(string id, bool synced)
	{
		lock (_lock)
		{
			RollCallVersion rollCallVersion = _data.Versions.Find((RollCallVersion v) => v.Id == id);
			if (rollCallVersion != null)
			{
				rollCallVersion.IsSynced = synced;
				Save();
			}
		}
	}
}
