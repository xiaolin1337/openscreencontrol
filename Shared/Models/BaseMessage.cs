using System;
using Shared.Enums;

namespace Shared.Models;

public class BaseMessage
{
	public string MessageId { get; set; } = Guid.NewGuid().ToString();

	public DateTime Timestamp { get; set; } = DateTime.Now;

	public string ClientId { get; set; } = string.Empty;

	public CommandType Type { get; set; }

	public string Token { get; set; } = string.Empty;
}
