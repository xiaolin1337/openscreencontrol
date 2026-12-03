namespace TeacherApp.Models;

public class WindowItem
{
	public nint Handle { get; }

	public string Title { get; }

	public string ProcessName { get; }

	public WindowItem(nint handle, string title, string processName = "")
	{
		Handle = handle;
		Title = title;
		ProcessName = processName;
	}

	public override string ToString()
	{
		return Title;
	}
}
