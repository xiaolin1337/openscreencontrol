namespace TeacherApp.Services;

public class InspectionNoticeMessage
{
	public string RoomId { get; set; } = string.Empty;

	public string SenderId { get; set; } = string.Empty;

	public string SenderIp { get; set; } = string.Empty;

	public string SentAt { get; set; } = string.Empty;

	public int DismissAfter { get; set; } = 600;
}
