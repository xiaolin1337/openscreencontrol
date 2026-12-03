using Shared.Enums;

namespace Shared.Models;

public class NoticeAckMessage : BaseMessage
{
	public bool Received { get; set; }

	public NoticeAckMessage()
	{
		base.Type = CommandType.SendNoticeAck;
	}
}
