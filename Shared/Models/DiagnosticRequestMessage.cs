using Shared.Enums;

namespace Shared.Models;

public class DiagnosticRequestMessage : BaseMessage
{
	public DiagnosticRequestMessage()
	{
		base.Type = CommandType.DiagnosticRequest;
	}
}
