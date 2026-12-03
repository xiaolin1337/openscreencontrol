using Shared.Enums;

namespace Shared.Models;

public class RandomCallMessage : BaseMessage
{
	public string TargetStudentId { get; set; } = string.Empty;

	public string TargetStudentName { get; set; } = string.Empty;

	public RandomCallMessage()
	{
		base.Type = CommandType.RandomCall;
	}
}
