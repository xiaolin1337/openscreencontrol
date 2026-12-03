using Shared.Enums;

namespace Shared.Models;

public class StudentDemoStartMessage : BaseMessage
{
	public string PresenterStudentId { get; set; } = "";

	public string PresenterStudentName { get; set; } = "";

	public string MulticastAddress { get; set; } = "239.0.0.1";

	public int MulticastPort { get; set; } = 19800;

	public int FrameRate { get; set; } = 25;

	public int BitrateKbps { get; set; } = 2500;

	public StudentDemoStartMessage()
	{
		base.Type = CommandType.StudentDemoStart;
	}
}
