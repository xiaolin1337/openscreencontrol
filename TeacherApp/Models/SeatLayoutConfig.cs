using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using Shared.Utilities;

namespace TeacherApp.Models;

public class SeatLayoutConfig
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static readonly object _cacheLock = new object();

	private static readonly Dictionary<string, SeatLayoutConfig> _memoryLayouts = new Dictionary<string, SeatLayoutConfig>(StringComparer.OrdinalIgnoreCase);

	private static List<SeatLayoutConfig>? _layoutCache;

	private static string _layoutCacheSignature = string.Empty;

	private static DateTime _layoutCacheCheckedAt = DateTime.MinValue;

	private static readonly TimeSpan LayoutCacheRecheckInterval = TimeSpan.FromSeconds(1.0);

	public const int MaxSeatsLimit = 100;

	public string RoomName { get; set; } = string.Empty;

	public string IpSubnet { get; set; } = string.Empty;

	public string GroupColsSetting { get; set; } = "3, 3";

	public string ColGroupsSetting { get; set; } = string.Empty;

	public string RowGroupsSetting { get; set; } = string.Empty;

	public int Rows { get; set; } = 6;

	public int Cols { get; set; } = 6;

	public List<int> AisleCols { get; set; } = new List<int> { 2 };

	public List<int> AisleRows { get; set; } = new List<int>();

	public List<SeatSlot> Slots { get; set; } = new List<SeatSlot>();

	public SeatNumberingOrder NumberingOrder { get; set; }

	public DateTime UpdatedAt { get; set; } = DateTime.Now;

	public bool MatchesIp(string? ip)
	{
		if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(IpSubnet))
		{
			return false;
		}
		string[] array = IpSubnet.Split(new char[4] { ',', ';', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text == "*" || text == ip)
			{
				return true;
			}
			if (text.EndsWith(".*"))
			{
				string value = text.Substring(0, text.Length - 1);
				if (ip.StartsWith(value))
				{
					return true;
				}
			}
			else if (text.EndsWith("."))
			{
				if (ip.StartsWith(text))
				{
					return true;
				}
			}
			else if (text.Contains("/") && IsInCidr(ip, text))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsInCidr(string ipStr, string cidr)
	{
		try
		{
			string[] array = cidr.Split('/');
			if (array.Length != 2)
			{
				return false;
			}
			IPAddress iPAddress = IPAddress.Parse(array[0]);
			int num = int.Parse(array[1]);
			IPAddress iPAddress2 = IPAddress.Parse(ipStr);
			byte[] addressBytes = iPAddress.GetAddressBytes();
			byte[] addressBytes2 = iPAddress2.GetAddressBytes();
			if (addressBytes.Length != addressBytes2.Length)
			{
				return false;
			}
			int num2 = num / 8;
			for (int i = 0; i < num2; i++)
			{
				if (addressBytes[i] != addressBytes2[i])
				{
					return false;
				}
			}
			int num3 = num % 8;
			if (num3 > 0 && num2 < addressBytes.Length)
			{
				byte b = (byte)(255 << 8 - num3);
				if ((addressBytes[num2] & b) != (addressBytes2[num2] & b))
				{
					return false;
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void InvalidateLayoutCache()
	{
		lock (_cacheLock)
		{
			_layoutCache = null;
			_layoutCacheSignature = string.Empty;
		}
	}

	private static List<SeatLayoutConfig> GetCachedLayouts()
	{
		DateTime utcNow = DateTime.UtcNow;
		if (_layoutCache != null && utcNow - _layoutCacheCheckedAt < LayoutCacheRecheckInterval)
		{
			return _layoutCache;
		}
		string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config");
		string[] array = (Directory.Exists(path) ? Directory.GetFiles(path, "seat_layout_*.json").OrderBy<string, string>((string f) => f, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>());
		string text = string.Join("|", array.Select(delegate(string f)
		{
			FileInfo fileInfo = new FileInfo(f);
			return $"{fileInfo.Name}:{fileInfo.LastWriteTimeUtc.Ticks}:{fileInfo.Length}";
		})) + $"|mem:{_memoryLayouts.Count}";
		_layoutCacheCheckedAt = utcNow;
		if (_layoutCache != null && text == _layoutCacheSignature)
		{
			return _layoutCache;
		}
		List<SeatLayoutConfig> list = new List<SeatLayoutConfig>();
		string[] array2 = array;
		foreach (string path2 in array2)
		{
			try
			{
				SeatLayoutConfig seatLayoutConfig = JsonSerializer.Deserialize<SeatLayoutConfig>(File.ReadAllText(path2), JsonOptions);
				if (seatLayoutConfig != null)
				{
					if (string.IsNullOrWhiteSpace(seatLayoutConfig.RoomName))
					{
						string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path2);
						seatLayoutConfig.RoomName = fileNameWithoutExtension.Replace("seat_layout_", "");
					}
					if (seatLayoutConfig.AisleRows == null)
					{
						seatLayoutConfig.AisleRows = new List<int>();
					}
					if (seatLayoutConfig.AisleCols == null)
					{
						seatLayoutConfig.AisleCols = new List<int>();
					}
					list.Add(seatLayoutConfig);
				}
			}
			catch
			{
			}
		}
		foreach (KeyValuePair<string, SeatLayoutConfig> kvp in _memoryLayouts)
		{
			int num2 = list.FindIndex((SeatLayoutConfig c) => string.Equals(c.RoomName, kvp.Key, StringComparison.OrdinalIgnoreCase));
			if (num2 >= 0)
			{
				list[num2] = kvp.Value.Clone();
			}
			else
			{
				list.Add(kvp.Value.Clone());
			}
		}
		_layoutCache = list;
		_layoutCacheSignature = text;
		return list;
	}

	private SeatLayoutConfig Clone()
	{
		return JsonSerializer.Deserialize<SeatLayoutConfig>(ToJson(), JsonOptions) ?? this;
	}

	public static List<SeatLayoutConfig> GetAllSavedLayouts()
	{
		lock (_cacheLock)
		{
			return (from c in GetCachedLayouts()
				select c.Clone()).ToList();
		}
	}

	public static SeatLayoutConfig? FindLayoutByIp(string ip)
	{
		lock (_cacheLock)
		{
			return GetCachedLayouts().FirstOrDefault((SeatLayoutConfig c) => c.MatchesIp(ip))?.Clone();
		}
	}

	public static string? FindRoomNameByIp(string ip)
	{
		lock (_cacheLock)
		{
			return GetCachedLayouts().FirstOrDefault((SeatLayoutConfig c) => c.MatchesIp(ip))?.RoomName;
		}
	}

	public static bool DeleteLayoutFile(string roomName)
	{
		lock (_cacheLock)
		{
			_memoryLayouts.Remove(roomName);
			InvalidateLayoutCache();
		}
		string configPath = GetConfigPath(roomName);
		if (File.Exists(configPath))
		{
			try
			{
				File.Delete(configPath);
				InvalidateLayoutCache();
				return true;
			}
			catch
			{
			}
		}
		return true;
	}

	public static string GetConfigPath(string? roomName = null)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartClassroomTeacher", "Config");
		if (!Directory.Exists(text))
		{
			try
			{
				Directory.CreateDirectory(text);
			}
			catch
			{
			}
		}
		string text2 = (string.IsNullOrWhiteSpace(roomName) ? "default" : string.Join("_", roomName.Split(Path.GetInvalidFileNameChars())));
		return Path.Combine(text, "seat_layout_" + text2 + ".json");
	}

	public static SeatLayoutConfig Load(string? roomName = null)
	{
		string text = ((!string.IsNullOrWhiteSpace(roomName)) ? roomName : "default");
		if (!string.IsNullOrWhiteSpace(roomName))
		{
			lock (_cacheLock)
			{
				if (_memoryLayouts.TryGetValue(roomName, out SeatLayoutConfig value))
				{
					SimpleLogger.Info($"[机位排布] 命中内存排布缓存: 机房【{roomName}】(规格: {value.Rows}排×{value.Cols}列, 机位数: {value.Slots.Count})");
					return value.Clone();
				}
			}
		}
		string configPath = GetConfigPath(roomName);
		if (File.Exists(configPath))
		{
			try
			{
				SeatLayoutConfig seatLayoutConfig = JsonSerializer.Deserialize<SeatLayoutConfig>(File.ReadAllText(configPath), JsonOptions);
				if (seatLayoutConfig != null)
				{
					if (string.IsNullOrWhiteSpace(seatLayoutConfig.RoomName) && !string.IsNullOrWhiteSpace(roomName))
					{
						seatLayoutConfig.RoomName = roomName;
					}
					if (seatLayoutConfig.AisleRows == null)
					{
						seatLayoutConfig.AisleRows = new List<int>();
					}
					if (seatLayoutConfig.AisleCols == null)
					{
						seatLayoutConfig.AisleCols = new List<int>();
					}
					lock (_cacheLock)
					{
						_memoryLayouts[seatLayoutConfig.RoomName] = seatLayoutConfig.Clone();
					}
					SimpleLogger.Info($"[机位排布] 成功从本地缓存读取机房【{seatLayoutConfig.RoomName}】排布 (路径: {configPath}, 规格: {seatLayoutConfig.Rows}排×{seatLayoutConfig.Cols}列)");
					return seatLayoutConfig;
				}
			}
			catch (Exception ex)
			{
				SimpleLogger.Warn("[机位排布] 读取本地 AppData 缓存异常(" + configPath + "): " + ex.Message);
			}
		}
		try
		{
			string path = Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config"), "seat_layout_" + string.Join("_", text.Split(Path.GetInvalidFileNameChars())) + ".json");
			if (File.Exists(path))
			{
				SeatLayoutConfig seatLayoutConfig2 = JsonSerializer.Deserialize<SeatLayoutConfig>(File.ReadAllText(path), JsonOptions);
				if (seatLayoutConfig2 != null)
				{
					if (string.IsNullOrWhiteSpace(seatLayoutConfig2.RoomName) && !string.IsNullOrWhiteSpace(roomName))
					{
						seatLayoutConfig2.RoomName = roomName;
					}
					SimpleLogger.Info("[机位排布] 从历史安装目录读取机房【" + text + "】排布成功");
					return seatLayoutConfig2;
				}
			}
		}
		catch
		{
		}
		SimpleLogger.Info("[机位排布] 未找到机房【" + text + "】的历史排布，生成默认网格 (6排×6列)");
		return CreateDefault(roomName);
	}

	public static SeatLayoutConfig FromJson(string json, string? roomName = null)
	{
		if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}" || json.Trim() == "[]")
		{
			return CreateDefault(roomName);
		}
		try
		{
			SeatLayoutConfig seatLayoutConfig = JsonSerializer.Deserialize<SeatLayoutConfig>(json, JsonOptions);
			if (seatLayoutConfig != null)
			{
				if (seatLayoutConfig.AisleRows == null)
				{
					seatLayoutConfig.AisleRows = new List<int>();
				}
				if (seatLayoutConfig.AisleCols == null)
				{
					seatLayoutConfig.AisleCols = new List<int>();
				}
				return seatLayoutConfig;
			}
		}
		catch
		{
		}
		return CreateDefault(roomName);
	}

	public void Save()
	{
		UpdatedAt = DateTime.Now;
		lock (_cacheLock)
		{
			if (!string.IsNullOrWhiteSpace(RoomName))
			{
				_memoryLayouts[RoomName] = Clone();
			}
			InvalidateLayoutCache();
		}
		try
		{
			string configPath = GetConfigPath(RoomName);
			string text = configPath + ".tmp";
			string contents = ToJson();
			File.WriteAllText(text, contents);
			File.Move(text, configPath, overwrite: true);
			SimpleLogger.Info("[机位排布] 机房【" + RoomName + "】排布已安全持久化到本地: " + configPath);
		}
		catch (Exception ex)
		{
			SimpleLogger.Debug("[机位排布] 写入本地 AppData 缓存异常: " + ex.Message);
		}
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, JsonOptions);
	}

	public void ApplyGroupCols(string groupPattern, SeatNumberingOrder order = SeatNumberingOrder.ByRow)
	{
		if (string.IsNullOrWhiteSpace(groupPattern))
		{
			return;
		}
		string[] array = groupPattern.Split(new char[5] { ',', ' ', '+', '，', '-' }, StringSplitOptions.RemoveEmptyEntries);
		List<int> list = new List<int>();
		string[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (int.TryParse(array2[i].Trim(), out var result) && result > 0)
			{
				list.Add(result);
			}
		}
		if (list.Count != 0)
		{
			GroupColsSetting = groupPattern;
			int num = list.Sum();
			List<int> list2 = new List<int>();
			int num2 = 0;
			for (int j = 0; j < list.Count - 1; j++)
			{
				num2 += list[j];
				list2.Add(num2 - 1);
			}
			AisleCols = list2;
			if (num != Cols)
			{
				ResizeGrid(Rows, num, order);
			}
			else
			{
				ReNumberSlots(order);
			}
		}
	}

	public void ResizeGrid(int newRows, int newCols, SeatNumberingOrder order)
	{
		if (newRows < 1)
		{
			newRows = 1;
		}
		if (newCols < 1)
		{
			newCols = 1;
		}
		if (newRows * newCols > 100)
		{
			return;
		}
		Dictionary<string, SeatSlot> dictionary = Slots.ToDictionary((SeatSlot s) => $"{s.Row}_{s.Col}");
		List<SeatSlot> list = new List<SeatSlot>();
		for (int num = 0; num < newRows; num++)
		{
			for (int num2 = 0; num2 < newCols; num2++)
			{
				string key = $"{num}_{num2}";
				if (dictionary.TryGetValue(key, out var value))
				{
					list.Add(value);
					continue;
				}
				list.Add(new SeatSlot
				{
					Row = num,
					Col = num2,
					SeatNumber = 0,
					IpAddress = string.Empty,
					MachineName = string.Empty,
					IsDisabled = false,
					Facing = 0
				});
			}
		}
		Rows = newRows;
		Cols = newCols;
		Slots = list;
		AisleRows.RemoveAll((int r) => r >= Rows);
		AisleCols.RemoveAll((int c) => c >= Cols);
		ReNumberSlots(order);
	}

	public void InsertRow(int atRow, SeatNumberingOrder order)
	{
		if ((Rows + 1) * Cols > 100)
		{
			return;
		}
		if (atRow < 0)
		{
			atRow = 0;
		}
		if (atRow > Rows)
		{
			atRow = Rows;
		}
		foreach (SeatSlot item in Slots.Where((SeatSlot s) => s.Row >= atRow))
		{
			item.Row++;
		}
		AisleRows = AisleRows.Select((int r) => (r < atRow) ? r : (r + 1)).ToList();
		for (int num = 0; num < Cols; num++)
		{
			Slots.Add(new SeatSlot
			{
				Row = atRow,
				Col = num,
				SeatNumber = 0,
				IpAddress = string.Empty,
				MachineName = string.Empty,
				IsDisabled = false,
				Facing = 0
			});
		}
		Rows++;
		ReNumberSlots(order);
	}

	public void DeleteRow(int atRow, SeatNumberingOrder order)
	{
		if (Rows <= 1 || atRow < 0 || atRow >= Rows)
		{
			return;
		}
		Slots.RemoveAll((SeatSlot s) => s.Row == atRow);
		foreach (SeatSlot item in Slots.Where((SeatSlot s) => s.Row > atRow))
		{
			item.Row--;
		}
		AisleRows.Remove(atRow);
		AisleRows = AisleRows.Select((int r) => (r <= atRow) ? r : (r - 1)).ToList();
		Rows--;
		AisleRows.RemoveAll((int r) => r >= Rows);
		ReNumberSlots(order);
	}

	public void InsertCol(int atCol, SeatNumberingOrder order)
	{
		if (Rows * (Cols + 1) > 100)
		{
			return;
		}
		if (atCol < 0)
		{
			atCol = 0;
		}
		if (atCol > Cols)
		{
			atCol = Cols;
		}
		foreach (SeatSlot item in Slots.Where((SeatSlot s) => s.Col >= atCol))
		{
			item.Col++;
		}
		AisleCols = AisleCols.Select((int c) => (c < atCol) ? c : (c + 1)).ToList();
		for (int num = 0; num < Rows; num++)
		{
			Slots.Add(new SeatSlot
			{
				Row = num,
				Col = atCol,
				SeatNumber = 0,
				IpAddress = string.Empty,
				MachineName = string.Empty,
				IsDisabled = false,
				Facing = 0
			});
		}
		Cols++;
		ReNumberSlots(order);
	}

	public void DeleteCol(int atCol, SeatNumberingOrder order)
	{
		if (Cols <= 1 || atCol < 0 || atCol >= Cols)
		{
			return;
		}
		Slots.RemoveAll((SeatSlot s) => s.Col == atCol);
		foreach (SeatSlot item in Slots.Where((SeatSlot s) => s.Col > atCol))
		{
			item.Col--;
		}
		AisleCols.Remove(atCol);
		AisleCols = AisleCols.Select((int c) => (c <= atCol) ? c : (c - 1)).ToList();
		Cols--;
		AisleCols.RemoveAll((int c) => c >= Cols);
		ReNumberSlots(order);
	}

	public static List<int> ParseGroupNumbers(string? input)
	{
		if (string.IsNullOrWhiteSpace(input))
		{
			return new List<int>();
		}
		string text = input.Trim();
		char[] array = new char[8] { ',', ' ', '，', ';', '；', '+', '-', '/' };
		if (text.IndexOfAny(array) >= 0)
		{
			List<int> list = new List<int>();
			string[] array2 = text.Split(array, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array2.Length; i++)
			{
				if (int.TryParse(array2[i].Trim(), out var result) && result > 0 && result <= 100)
				{
					list.Add(result);
				}
			}
			return list;
		}
		List<int> list2 = new List<int>();
		string text2 = text;
		foreach (char c in text2)
		{
			if (char.IsDigit(c))
			{
				int num = c - 48;
				if (num > 0)
				{
					list2.Add(num);
				}
			}
		}
		return list2;
	}

	public void ApplyColGroups(string? colGroupsStr, SeatNumberingOrder order)
	{
		List<int> list = ParseGroupNumbers(colGroupsStr);
		if (list.Count == 0)
		{
			return;
		}
		int num = list.Sum();
		if (num > 0)
		{
			List<int> list2 = new List<int>();
			int num2 = 0;
			for (int i = 0; i < list.Count - 1; i++)
			{
				num2 += list[i];
				list2.Add(num2 - 1);
			}
			AisleCols = list2;
			ColGroupsSetting = GetColGroupsString();
			ResizeGrid(Rows, num, order);
		}
	}

	public void ApplyRowGroups(string? rowGroupsStr, SeatNumberingOrder order)
	{
		List<int> list = ParseGroupNumbers(rowGroupsStr);
		if (list.Count == 0)
		{
			return;
		}
		int num = list.Sum();
		if (num > 0)
		{
			List<int> list2 = new List<int>();
			int num2 = 0;
			for (int i = 0; i < list.Count - 1; i++)
			{
				num2 += list[i];
				list2.Add(num2 - 1);
			}
			AisleRows = list2;
			RowGroupsSetting = GetRowGroupsString();
			ResizeGrid(num, Cols, order);
		}
	}

	public string GetColGroupsString()
	{
		if (Cols <= 0)
		{
			return string.Empty;
		}
		List<int> list = (from c in (AisleCols ?? new List<int>()).Where((int c) => c >= 0 && c < Cols - 1).Distinct()
			orderby c
			select c).ToList();
		if (list.Count == 0)
		{
			if (Cols >= 10)
			{
				return Cols.ToString();
			}
			return Cols.ToString();
		}
		List<int> list2 = new List<int>();
		int num = -1;
		foreach (int item in list)
		{
			list2.Add(item - num);
			num = item;
		}
		list2.Add(Cols - 1 - num);
		if (!list2.All((int s) => s < 10))
		{
			return string.Join(" ", list2);
		}
		return string.Concat(list2);
	}

	public string GetRowGroupsString()
	{
		if (Rows <= 0)
		{
			return string.Empty;
		}
		List<int> list = (from r in (AisleRows ?? new List<int>()).Where((int r) => r >= 0 && r < Rows - 1).Distinct()
			orderby r
			select r).ToList();
		if (list.Count == 0)
		{
			return Rows.ToString();
		}
		List<int> list2 = new List<int>();
		int num = -1;
		foreach (int item in list)
		{
			list2.Add(item - num);
			num = item;
		}
		list2.Add(Rows - 1 - num);
		if (!list2.All((int s) => s < 10))
		{
			return string.Join(" ", list2);
		}
		return string.Concat(list2);
	}

	public static SeatLayoutConfig CreateDefault(string? roomName = null, int rows = 6, int cols = 6)
	{
		SeatLayoutConfig seatLayoutConfig = new SeatLayoutConfig
		{
			RoomName = (roomName ?? "default"),
			Rows = rows,
			Cols = cols,
			AisleCols = new List<int> { 2 },
			AisleRows = new List<int>()
		};
		int num = 1;
		for (int i = 0; i < rows; i++)
		{
			for (int j = 0; j < cols; j++)
			{
				seatLayoutConfig.Slots.Add(new SeatSlot
				{
					Row = i,
					Col = j,
					SeatNumber = num++,
					IpAddress = string.Empty,
					MachineName = string.Empty,
					IsDisabled = false,
					Facing = 0
				});
			}
		}
		return seatLayoutConfig;
	}

	public void ReNumberSlots(SeatNumberingOrder order)
	{
		NumberingOrder = order;
		ReNumberSlots(ConvertOrderToOptions(order));
	}

	public void ReNumberSlots(SeatNumberingOptions options)
	{
		int num;
		object obj;
		if (options.TargetSlots != null)
		{
			num = ((options.TargetSlots.Count > 0) ? 1 : 0);
			if (num != 0)
			{
				obj = options.TargetSlots;
				goto IL_0025;
			}
		}
		else
		{
			num = 0;
		}
		obj = null;
		goto IL_0025;
		IL_0025:
		HashSet<SeatSlot> hashSet = (HashSet<SeatSlot>)obj;
		if (num == 0)
		{
			foreach (SeatSlot item in Slots.Where((SeatSlot s) => s.IsDisabled))
			{
				item.SeatNumber = 0;
			}
		}
		List<List<int>> list = new List<List<int>>();
		if (options.GroupByAisles && AisleCols != null && AisleCols.Count > 0)
		{
			HashSet<int> hashSet2 = new HashSet<int>(AisleCols);
			List<int> list2 = new List<int>();
			for (int num2 = 0; num2 < Cols; num2++)
			{
				list2.Add(num2);
				if (hashSet2.Contains(num2) || num2 == Cols - 1)
				{
					list.Add(list2);
					list2 = new List<int>();
				}
			}
			if (list2.Count > 0)
			{
				list.Add(list2);
			}
		}
		else
		{
			list.Add(Enumerable.Range(0, Cols).ToList());
		}
		if (options.GroupsRightToLeft)
		{
			list.Reverse();
		}
		List<List<int>> list3 = new List<List<int>>();
		if (options.GroupByAisles && AisleRows != null && AisleRows.Count > 0)
		{
			HashSet<int> hashSet3 = new HashSet<int>(AisleRows);
			List<int> list4 = new List<int>();
			for (int num3 = 0; num3 < Rows; num3++)
			{
				list4.Add(num3);
				if (hashSet3.Contains(num3) || num3 == Rows - 1)
				{
					list3.Add(list4);
					list4 = new List<int>();
				}
			}
			if (list4.Count > 0)
			{
				list3.Add(list4);
			}
		}
		else
		{
			list3.Add(Enumerable.Range(0, Rows).ToList());
		}
		if (options.BackToFront)
		{
			list3.Reverse();
		}
		int num4 = Math.Max(1, options.StartNumber);
		if (options.Axis == SeatScanAxis.ColumnFirst)
		{
			for (int num5 = 0; num5 < list3.Count; num5++)
			{
				List<int> list5 = list3[num5];
				if (list5.Count == 0)
				{
					continue;
				}
				for (int num6 = 0; num6 < list.Count; num6++)
				{
					List<int> list6 = list[num6];
					if (list6.Count == 0)
					{
						continue;
					}
					List<int> list7 = new List<int>(list6);
					if (options.RightToLeft)
					{
						list7.Reverse();
					}
					for (int num7 = 0; num7 < list7.Count; num7++)
					{
						int c = list7[num7];
						List<int> list8 = new List<int>(list5);
						if (options.IsSnake && num7 % 2 == 1)
						{
							list8.Reverse();
						}
						foreach (int r in list8)
						{
							SeatSlot seatSlot = Slots.FirstOrDefault((SeatSlot x) => x.Row == r && x.Col == c && !x.IsDisabled);
							if (seatSlot != null && (hashSet == null || hashSet.Contains(seatSlot)))
							{
								seatSlot.SeatNumber = num4++;
							}
						}
					}
				}
			}
			return;
		}
		for (int num8 = 0; num8 < list.Count; num8++)
		{
			List<int> list9 = list[num8];
			if (list9.Count == 0)
			{
				continue;
			}
			List<int> list10 = new List<int>(list9);
			if (options.RightToLeft && options.Axis != SeatScanAxis.FacingPairs)
			{
				list10.Reverse();
			}
			for (int num9 = 0; num9 < list3.Count; num9++)
			{
				List<int> list11 = list3[num9];
				if (list11.Count == 0)
				{
					continue;
				}
				switch (options.Axis)
				{
				case SeatScanAxis.DoubleColumnPairs:
				{
					for (int num10 = 0; num10 < list10.Count; num10 += 2)
					{
						for (int num11 = 0; num11 < 2 && num10 + num11 < list10.Count; num11++)
						{
							int c2 = list10[num10 + num11];
							foreach (int r2 in list11)
							{
								SeatSlot seatSlot2 = Slots.FirstOrDefault((SeatSlot x) => x.Row == r2 && x.Col == c2 && !x.IsDisabled);
								if (seatSlot2 != null && (hashSet == null || hashSet.Contains(seatSlot2)))
								{
									seatSlot2.SeatNumber = num4++;
								}
							}
						}
					}
					continue;
				}
				case SeatScanAxis.FacingPairs:
				{
					for (int num12 = 0; num12 < list11.Count; num12 += 2)
					{
						int r3 = list11[num12];
						int r4 = ((num12 + 1 < list11.Count) ? list11[num12 + 1] : (-1));
						List<int> list12 = new List<int>(list9);
						if (options.RightToLeft)
						{
							list12.Reverse();
						}
						if (r3 >= 0 && r3 < Rows)
						{
							foreach (int c3 in list12)
							{
								SeatSlot seatSlot3 = Slots.FirstOrDefault((SeatSlot x) => x.Row == r3 && x.Col == c3 && !x.IsDisabled);
								if (seatSlot3 != null && (hashSet == null || hashSet.Contains(seatSlot3)))
								{
									seatSlot3.SeatNumber = num4++;
								}
							}
						}
						if (r4 < 0 || r4 >= Rows)
						{
							continue;
						}
						foreach (int c4 in list12)
						{
							SeatSlot seatSlot4 = Slots.FirstOrDefault((SeatSlot x) => x.Row == r4 && x.Col == c4 && !x.IsDisabled);
							if (seatSlot4 != null && (hashSet == null || hashSet.Contains(seatSlot4)))
							{
								seatSlot4.SeatNumber = num4++;
							}
						}
					}
					continue;
				}
				}
				for (int num13 = 0; num13 < list11.Count; num13++)
				{
					int r5 = list11[num13];
					List<int> list13 = new List<int>(list10);
					if (options.IsSnake && num13 % 2 == 1)
					{
						list13.Reverse();
					}
					foreach (int c5 in list13)
					{
						SeatSlot seatSlot5 = Slots.FirstOrDefault((SeatSlot x) => x.Row == r5 && x.Col == c5 && !x.IsDisabled);
						if (seatSlot5 != null && (hashSet == null || hashSet.Contains(seatSlot5)))
						{
							seatSlot5.SeatNumber = num4++;
						}
					}
				}
			}
		}
	}

	public static SeatNumberingOptions ConvertOrderToOptions(SeatNumberingOrder order)
	{
		return order switch
		{
			SeatNumberingOrder.ByRowReverse => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.RowFirst,
				RightToLeft = true
			}, 
			SeatNumberingOrder.ByColumn => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.ColumnFirst,
				RightToLeft = false
			}, 
			SeatNumberingOrder.ByColumnReverse => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.ColumnFirst,
				RightToLeft = true
			}, 
			SeatNumberingOrder.ByGroupDoubleColumns => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.DoubleColumnPairs,
				RightToLeft = false
			}, 
			SeatNumberingOrder.ByGroupDoubleColumnsReverse => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.DoubleColumnPairs,
				RightToLeft = true
			}, 
			SeatNumberingOrder.ByFacingPairs => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.FacingPairs,
				RightToLeft = false
			}, 
			SeatNumberingOrder.ByFacingPairsReverse => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.FacingPairs,
				RightToLeft = true
			}, 
			SeatNumberingOrder.BySnake => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.RowFirst,
				IsSnake = true,
				RightToLeft = false
			}, 
			SeatNumberingOrder.BySnakeReverse => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.RowFirst,
				IsSnake = true,
				RightToLeft = true
			}, 
			SeatNumberingOrder.ByAisleGroupsRow => new SeatNumberingOptions
			{
				GroupByAisles = true,
				Axis = SeatScanAxis.RowFirst,
				RightToLeft = false
			}, 
			SeatNumberingOrder.ByAisleGroupsRowReverse => new SeatNumberingOptions
			{
				GroupByAisles = true,
				GroupsRightToLeft = true,
				Axis = SeatScanAxis.RowFirst,
				RightToLeft = true
			}, 
			SeatNumberingOrder.ByAisleGroupsCol => new SeatNumberingOptions
			{
				GroupByAisles = true,
				Axis = SeatScanAxis.ColumnFirst,
				RightToLeft = false
			}, 
			SeatNumberingOrder.ByAisleGroupsColReverse => new SeatNumberingOptions
			{
				GroupByAisles = true,
				GroupsRightToLeft = true,
				Axis = SeatScanAxis.ColumnFirst,
				RightToLeft = true
			}, 
			_ => new SeatNumberingOptions
			{
				Axis = SeatScanAxis.RowFirst,
				RightToLeft = false
			}, 
		};
	}

	public int GetSeatNumber(string? ip, string? machineName)
	{
		if (!string.IsNullOrWhiteSpace(ip))
		{
			SeatSlot seatSlot = Slots.FirstOrDefault((SeatSlot s) => !s.IsDisabled && string.Equals(s.IpAddress, ip, StringComparison.OrdinalIgnoreCase));
			if (seatSlot != null)
			{
				return seatSlot.SeatNumber;
			}
		}
		if (!string.IsNullOrWhiteSpace(machineName))
		{
			SeatSlot seatSlot2 = Slots.FirstOrDefault((SeatSlot s) => !s.IsDisabled && string.Equals(s.MachineName, machineName, StringComparison.OrdinalIgnoreCase));
			if (seatSlot2 != null)
			{
				return seatSlot2.SeatNumber;
			}
		}
		return int.MaxValue;
	}
}
