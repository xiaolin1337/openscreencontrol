using System;
using System.Collections.Generic;
using System.Text;

namespace TeacherApp.Services;

public static class PinyinHelper
{
	private static readonly Encoding? _gb2312;

	private static readonly Dictionary<char, char> SurnameSpecialMap;

	private static readonly Dictionary<string, char> CompoundSurnameMap;

	private static readonly int[] Boundary;

	private static readonly char[] Letters;

	static PinyinHelper()
	{
		SurnameSpecialMap = new Dictionary<char, char>
		{
			{ '曾', 'Z' },
			{ '查', 'Z' },
			{ '翟', 'Z' },
			{ '重', 'C' },
			{ '单', 'S' },
			{ '解', 'X' },
			{ '仇', 'Q' },
			{ '朴', 'P' },
			{ '区', 'O' },
			{ '乐', 'Y' },
			{ '盖', 'G' },
			{ '繁', 'P' },
			{ '缪', 'M' },
			{ '尉', 'Y' },
			{ '折', 'S' },
			{ '宓', 'F' },
			{ '冼', 'X' },
			{ '过', 'G' },
			{ '召', 'S' },
			{ '能', 'N' },
			{ '黑', 'H' },
			{ '费', 'F' },
			{ '任', 'R' },
			{ '邬', 'W' },
			{ '覃', 'Q' },
			{ '谌', 'S' },
			{ '郇', 'X' },
			{ '柏', 'B' }
		};
		CompoundSurnameMap = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase)
		{
			{ "欧阳", 'O' },
			{ "诸葛", 'Z' },
			{ "东方", 'D' },
			{ "司马", 'S' },
			{ "上官", 'S' },
			{ "令狐", 'L' },
			{ "西门", 'X' },
			{ "皇甫", 'H' },
			{ "宇文", 'Y' },
			{ "尉迟", 'Y' },
			{ "公孙", 'G' },
			{ "慕容", 'M' },
			{ "夏侯", 'X' },
			{ "拓跋", 'T' },
			{ "万俟", 'M' },
			{ "司徒", 'S' },
			{ "司空", 'S' },
			{ "澹台", 'T' },
			{ "端木", 'D' }
		};
		Boundary = new int[24]
		{
			45217, 45253, 45761, 46318, 46826, 47010, 47297, 47614, 48119, 49062,
			49324, 49896, 50371, 50614, 50622, 50906, 51387, 51446, 52218, 52698,
			52980, 53689, 54481, 55290
		};
		Letters = new char[23]
		{
			'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'J', 'K',
			'L', 'M', 'N', 'O', 'P', 'Q', 'R', 'S', 'T', 'W',
			'X', 'Y', 'Z'
		};
		try
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			_gb2312 = Encoding.GetEncoding("GB2312");
		}
		catch
		{
			_gb2312 = null;
		}
	}

	public static char GetFirstLetter(string? name)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(name))
			{
				return '#';
			}
			name = name.Trim();
			if (name.Length >= 2)
			{
				string key = name.Substring(0, 2);
				if (CompoundSurnameMap.TryGetValue(key, out var value))
				{
					return value;
				}
			}
			char c = name[0];
			if (SurnameSpecialMap.TryGetValue(c, out var value2))
			{
				return value2;
			}
			return GetCharPinyinInitial(c);
		}
		catch
		{
			return '#';
		}
	}

	public static string GetInitials(string? text)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				return string.Empty;
			}
			StringBuilder stringBuilder = new StringBuilder(text.Length);
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (i == 0 && text.Length >= 2)
				{
					string key = text.Substring(0, 2);
					if (CompoundSurnameMap.TryGetValue(key, out var value))
					{
						stringBuilder.Append(value);
						continue;
					}
				}
				if (i == 0 && SurnameSpecialMap.TryGetValue(c, out var value2))
				{
					stringBuilder.Append(value2);
				}
				else
				{
					stringBuilder.Append(GetCharPinyinInitial(c));
				}
			}
			return stringBuilder.ToString();
		}
		catch
		{
			return string.Empty;
		}
	}

	public static char GetCharPinyinInitial(char c)
	{
		if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
		{
			return char.ToUpperInvariant(c);
		}
		if (c >= '0' && c <= '9')
		{
			return c;
		}
		if (c < '一' || c > '龥')
		{
			return '#';
		}
		if (_gb2312 != null)
		{
			try
			{
				byte[] bytes = _gb2312.GetBytes(new char[1] { c });
				if (bytes.Length == 2)
				{
					int num = (bytes[0] << 8) + bytes[1];
					for (int i = 0; i < Letters.Length; i++)
					{
						if (num >= Boundary[i] && num < Boundary[i + 1])
						{
							return Letters[i];
						}
					}
				}
			}
			catch
			{
			}
		}
		return FallbackCharInitial(c);
	}

	private static char FallbackCharInitial(char c)
	{
		switch (c)
		{
		case '博':
		case '斌':
		case '柏':
		case '贲':
		case '邴':
			return 'B';
		case '丞':
		case '宸':
		case '岑':
		case '晁':
		case '晨':
		case '琛':
		case '璨':
		case '褚':
		case '诚':
		case '辰':
		case '铖':
			return 'C';
		case '窦':
		case '笪':
		case '铎':
			return 'D';
		case '斐':
		case '酆':
			return 'F';
		case '缑':
		case '郜':
			return 'G';
		case '扈':
		case '昊':
		case '晗':
		case '桦':
		case '浩':
		case '涵':
		case '瀚':
		case '璜':
		case '皓':
		case '盍':
		case '航':
		case '豪':
			return 'H';
		case '佳':
		case '俊':
		case '嘉':
		case '嵇':
		case '暨':
		case '杰':
		case '瑾':
		case '璟':
		case '郏':
		case '锦':
		case '靖':
			return 'J';
		case '凯':
		case '夔':
		case '恺':
		case '柯':
		case '蒯':
		case '铠':
		case '锴':
		case '阚':
		case '鲲':
			return 'K';
		case '朗':
		case '林':
		case '栎':
		case '栾':
		case '璐':
		case '磊':
		case '蔺':
		case '郦':
		case '闾':
		case '霖':
		case '麟':
			return 'L';
		case '旻':
		case '梦':
		case '沐':
		case '淼':
		case '铭':
		case '闵':
			return 'M';
		case '乜':
		case '佴':
		case '宁':
		case '楠':
			return 'N';
		case '沛':
		case '濮':
		case '璞':
		case '逄':
		case '鹏':
			return 'P';
		case '亓':
		case '琦':
		case '琪':
		case '璩':
		case '瞿':
		case '芊':
		case '裘':
		case '谦':
		case '谯':
		case '阙':
		case '麒':
			return 'Q';
		case '然':
		case '瑞':
		case '瑢':
		case '睿':
		case '芮':
			return 'R';
		case '佘':
		case '俟':
		case '厍':
		case '姝':
		case '思':
		case '晟':
		case '殳':
		case '烁':
		case '舒':
		case '莘':
		case '铄':
		case '驷':
			return 'S';
		case '佟':
		case '婷':
		case '彤':
		case '涛':
		case '滕':
		case '澹':
		case '邰':
		case '钭':
			return 'T';
		case '伟':
		case '文':
		case '炜':
		case '琬':
		case '邬':
		case '隗':
		case '雯':
			return 'W';
		case '奚':
		case '昕':
		case '歆':
		case '煊':
		case '瑄':
		case '璇':
		case '胥':
		case '茜':
		case '荀':
		case '萱':
		case '轩':
		case '郗':
		case '郤':
		case '鑫':
			return 'X';
		case '奕':
		case '妍':
		case '妤':
		case '宇':
		case '庾':
		case '彧':
		case '怡':
		case '於':
		case '晏':
		case '毅':
		case '洋':
		case '焱':
		case '煜':
		case '玥':
		case '琰':
		case '瑛':
		case '瑜':
		case '羽':
		case '羿':
		case '翊':
		case '芸':
		case '逸':
		case '鄢':
		case '钰':
		case '闫':
		case '鬱':
			return 'Y';
		case '仉':
		case '卓':
		case '哲':
		case '喆':
		case '子':
		case '昝':
		case '梓':
		case '泽':
		case '璋':
		case '瓒':
		case '竺':
		case '臧':
		case '訾':
		case '铮':
		case '颛':
			return 'Z';
		default:
			return '#';
		}
	}

	public static bool Matches(string? studentName, string? pinyinInitials, string? studentNumber, string? rollCallOrder, string? keyword)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(keyword))
			{
				return true;
			}
			keyword = keyword.Trim();
			if (!string.IsNullOrEmpty(studentName) && studentName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
			if (!string.IsNullOrEmpty(pinyinInitials) && pinyinInitials.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
			if (!string.IsNullOrEmpty(studentNumber) && studentNumber.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
			if (!string.IsNullOrEmpty(rollCallOrder) && (rollCallOrder == keyword || rollCallOrder.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
			return false;
		}
		catch
		{
			return true;
		}
	}
}
