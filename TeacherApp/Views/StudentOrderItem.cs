using CommunityToolkit.Mvvm.ComponentModel;

namespace TeacherApp.Views;

public class StudentOrderItem : ObservableObject
{
	private int _order;

	public string StudentNumber { get; set; } = string.Empty;

	public string StudentName { get; set; } = string.Empty;

	public int Order
	{
		get
		{
			return _order;
		}
		set
		{
			SetProperty(ref _order, value, "Order");
		}
	}
}
