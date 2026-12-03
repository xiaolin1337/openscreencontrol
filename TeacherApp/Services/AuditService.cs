using System;
using System.Collections.ObjectModel;
using System.Windows;
using Shared.Utilities;
using TeacherApp.Models;

namespace TeacherApp.Services;

public class AuditService
{
	private readonly ObservableCollection<AuditLogEntry> _logs = new ObservableCollection<AuditLogEntry>();

	public ObservableCollection<AuditLogEntry> Logs => _logs;

	public int UnreadInspectionCount { get; private set; }

	public event Action<int>? UnreadInspectionCountChanged;

	public void Log(string operation, string targetDevices, string detail, string result = "成功")
	{
		AuditLogEntry entry = new AuditLogEntry
		{
			Timestamp = DateTime.Now,
			Operation = operation,
			TargetDevices = targetDevices,
			Detail = detail,
			Result = result
		};
		AddEntry(entry);
		SimpleLogger.Info($"[审计] {operation} | 目标: {targetDevices} | 详情: {detail} | 结果: {result}");
	}

	public void LogInspection(string roomId, string senderIp)
	{
		AuditLogEntry entry = new AuditLogEntry
		{
			Timestamp = DateTime.Now,
			Operation = "提醒",
			TargetDevices = senderIp,
			Detail = "【" + roomId + "】！",
			Result = "已收到",
			IsUnread = true,
			Category = "inspection"
		};
		AddEntry(entry);
		UnreadInspectionCount++;
		this.UnreadInspectionCountChanged?.Invoke(UnreadInspectionCount);
		SimpleLogger.Info("[审计] 提醒 | 机房=" + roomId + " | 来源=" + senderIp);
	}

	public void MarkInspectionsRead()
	{
		bool flag = false;
		foreach (AuditLogEntry log in _logs)
		{
			if (log.IsUnread && log.Category == "inspection")
			{
				log.IsUnread = false;
				flag = true;
			}
		}
		if (flag)
		{
			UnreadInspectionCount = 0;
			this.UnreadInspectionCountChanged?.Invoke(0);
		}
	}

	private void AddEntry(AuditLogEntry entry)
	{
		Application.Current?.Dispatcher.Invoke(delegate
		{
			_logs.Insert(0, entry);
			if (_logs.Count > 500)
			{
				_logs.RemoveAt(_logs.Count - 1);
			}
		});
	}
}
