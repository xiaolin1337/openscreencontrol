using Shared.Enums;

namespace Shared.Models;

public class AttentionCheckMessage : BaseMessage
{
	public string CheckId { get; set; } = string.Empty;

	public int TimeoutSeconds { get; set; } = 15;

	public int RewardPoints { get; set; } = 1;

	public int PenaltyPoints { get; set; } = 1;

	public string Title { get; set; } = "听课防挂机抽查";

	public string Prompt { get; set; } = "教师发起了听课抽查，请立即点击打卡加分！";

	public AttentionCheckMessage()
	{
		base.Type = CommandType.AttentionCheck;
	}
}
