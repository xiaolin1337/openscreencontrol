using System.Collections.Generic;

namespace TeacherApp.Models;

public class SeatLayoutTemplate
{
	public string Name { get; set; } = string.Empty;

	public string Category { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public int Rows { get; set; } = 6;

	public int Cols { get; set; } = 8;

	public List<int> AisleCols { get; set; } = new List<int>();

	public List<int> AisleRows { get; set; } = new List<int>();

	public bool IsFacingPairs { get; set; }

	public SeatNumberingOrder DefaultOrder { get; set; }

	public static List<SeatLayoutTemplate> BuiltInTemplates => new List<SeatLayoutTemplate>
	{
		new SeatLayoutTemplate
		{
			Name = "【典型】三大岛双列分组 · 十字走道 (4排6列 24座)",
			Category = "岛屿分组",
			Description = "3大纵组（每组2列）+ 中间宽横走道（分前后两区），形成 6 个独立双机小岛 [PC PC]",
			Rows = 4,
			Cols = 6,
			AisleCols = new List<int> { 1, 3 },
			AisleRows = new List<int> { 1 },
			DefaultOrder = SeatNumberingOrder.ByGroupDoubleColumns
		},
		new SeatLayoutTemplate
		{
			Name = "【典型】横向大桌面对面对排 · 宽横走道 (4排6列 24座)",
			Category = "面对面对排",
			Description = "两排面对面合拼大长桌（前排面向讲台、后排面对面），中间贯穿一条宽阔横走道",
			Rows = 4,
			Cols = 6,
			AisleRows = new List<int> { 1 },
			IsFacingPairs = true,
			DefaultOrder = SeatNumberingOrder.ByFacingPairs
		},
		new SeatLayoutTemplate
		{
			Name = "【典型】横向大桌面对面对排 · 宽横走道 (4排8列 32座)",
			Category = "面对面对排",
			Description = "两排面对面共用大长桌，中间宽横走廊，每排8台，前后两区共32座",
			Rows = 4,
			Cols = 8,
			AisleRows = new List<int> { 1 },
			IsFacingPairs = true,
			DefaultOrder = SeatNumberingOrder.ByFacingPairs
		},
		new SeatLayoutTemplate
		{
			Name = "【典型】中央大道左右对称 (5排6列 30座)",
			Category = "中央走廊",
			Description = "中央贯通宽阔走道，左边3列、右边3列，所有电脑统一面向讲台",
			Rows = 5,
			Cols = 6,
			AisleCols = new List<int> { 2 },
			DefaultOrder = SeatNumberingOrder.ByColumn
		},
		new SeatLayoutTemplate
		{
			Name = "【典型】中央大道左右对称 (6排6列 36座)",
			Category = "中央走廊",
			Description = "中央贯通走道，左边3列、右边3列，每列6台，共36座",
			Rows = 6,
			Cols = 6,
			AisleCols = new List<int> { 2 },
			DefaultOrder = SeatNumberingOrder.ByColumn
		},
		new SeatLayoutTemplate
		{
			Name = "两列一组 · 3组对排 (6排6列 36座)",
			Category = "两列对排",
			Description = "3大组，每组2列×6行=12台，共36台电脑，中间2条过道",
			Rows = 6,
			Cols = 6,
			AisleCols = new List<int> { 1, 3 },
			DefaultOrder = SeatNumberingOrder.ByGroupDoubleColumns
		},
		new SeatLayoutTemplate
		{
			Name = "两列一组 · 4组对排 (6排8列 48座)",
			Category = "两列对排",
			Description = "4大组，每组2列×6行=12台，共48台电脑，3条过道",
			Rows = 6,
			Cols = 8,
			AisleCols = new List<int> { 1, 3, 5 },
			DefaultOrder = SeatNumberingOrder.ByGroupDoubleColumns
		},
		new SeatLayoutTemplate
		{
			Name = "经典三区 (2+4+2列，6排8列 48座)",
			Category = "经典综合",
			Description = "左2列 + 走道 + 中间4列对排 + 走道 + 右2列，48座",
			Rows = 6,
			Cols = 8,
			AisleCols = new List<int> { 1, 5 },
			DefaultOrder = SeatNumberingOrder.ByRow
		},
		new SeatLayoutTemplate
		{
			Name = "标准矩阵 (6排 × 8列 48座)",
			Category = "标准矩阵",
			Description = "中间一条走道，左4列右4列，共48台电脑",
			Rows = 6,
			Cols = 8,
			AisleCols = new List<int> { 3 },
			DefaultOrder = SeatNumberingOrder.ByRow
		},
		new SeatLayoutTemplate
		{
			Name = "大机房三区 (6排 × 10列 60座)",
			Category = "标准矩阵",
			Description = "左3列 + 走道 + 中4列 + 走道 + 右3列，共60台电脑",
			Rows = 6,
			Cols = 10,
			AisleCols = new List<int> { 2, 6 },
			DefaultOrder = SeatNumberingOrder.ByRow
		}
	};

	public SeatLayoutConfig GenerateConfig(string? roomName = null)
	{
		SeatLayoutConfig seatLayoutConfig = new SeatLayoutConfig
		{
			RoomName = (roomName ?? "default"),
			Rows = Rows,
			Cols = Cols,
			AisleCols = new List<int>(AisleCols),
			AisleRows = new List<int>(AisleRows)
		};
		for (int i = 0; i < Rows; i++)
		{
			int facing = ((IsFacingPairs && i % 2 == 1) ? 1 : 0);
			for (int j = 0; j < Cols; j++)
			{
				seatLayoutConfig.Slots.Add(new SeatSlot
				{
					Row = i,
					Col = j,
					SeatNumber = 0,
					IpAddress = string.Empty,
					MachineName = string.Empty,
					IsDisabled = false,
					Facing = facing
				});
			}
		}
		seatLayoutConfig.NumberingOrder = DefaultOrder;
		seatLayoutConfig.ColGroupsSetting = seatLayoutConfig.GetColGroupsString();
		seatLayoutConfig.RowGroupsSetting = seatLayoutConfig.GetRowGroupsString();
		seatLayoutConfig.ReNumberSlots(DefaultOrder);
		return seatLayoutConfig;
	}
}
