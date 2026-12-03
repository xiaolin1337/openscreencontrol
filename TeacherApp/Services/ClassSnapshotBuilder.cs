using System;
using System.Collections.Generic;
using System.Linq;
using TeacherApp.Models;

namespace TeacherApp.Services;

public static class ClassSnapshotBuilder
{
	public static List<ClassSnapshotPartition> Split(SnapshotSourceData src, IReadOnlyList<string> targetClasses)
	{
		List<ClassSnapshotPartition> list = new List<ClassSnapshotPartition>();
		if (src == null || targetClasses == null || targetClasses.Count == 0)
		{
			return list;
		}
		bool flag = targetClasses.Count > 1;
		Dictionary<string, string> classBySn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (AttendanceSnapshotItem item in src.Attendance)
		{
			if (!string.IsNullOrWhiteSpace(item.student_number) && !string.IsNullOrWhiteSpace(item.class_name))
			{
				classBySn[item.student_number.Trim()] = item.class_name.Trim();
			}
		}
		Dictionary<string, string> clientClass = new Dictionary<string, string>(src.ClientClassMap, StringComparer.OrdinalIgnoreCase);
		foreach (DeviceSnapshotItem device in src.Devices)
		{
			if (!string.IsNullOrWhiteSpace(device.client_id))
			{
				string value = ResolveDeviceClass(device);
				if (!clientClass.ContainsKey(device.client_id) || string.IsNullOrWhiteSpace(clientClass[device.client_id]))
				{
					clientClass[device.client_id] = value;
				}
			}
		}
		foreach (string clsName in targetClasses)
		{
			List<AttendanceSnapshotItem> list2 = src.Attendance.Where((AttendanceSnapshotItem a) => ClassMatchHelper.SameClass(a.class_name, clsName)).ToList();
			HashSet<string> snSet = new HashSet<string>(from a in list2
				select a.student_number into s
				where !string.IsNullOrWhiteSpace(s)
				select s.Trim(), StringComparer.OrdinalIgnoreCase);
			List<DeviceSnapshotItem> devices = src.Devices.Where((DeviceSnapshotItem d) => ClassMatchHelper.SameClass(ResolveDeviceClass(d), clsName)).ToList();
			List<HomeworkSubmissionSnapshotItem> homework = src.Homework.Where((HomeworkSubmissionSnapshotItem h) => (!string.IsNullOrWhiteSpace(h.student_number) && snSet.Contains(h.student_number.Trim())) || ClassMatchHelper.SameClass(h.class_name, clsName)).ToList();
			List<StudentScoreSnapshotItem> students = ((snSet.Count > 0) ? src.Students.Where((StudentScoreSnapshotItem s) => !string.IsNullOrWhiteSpace(s.student_number) && snSet.Contains(s.student_number.Trim())).ToList() : ((!flag) ? src.Students : new List<StudentScoreSnapshotItem>()));
			List<AuditLogSnapshotItem> auditLogs = src.AuditLogs.Where((AuditLogSnapshotItem l) => BelongsTo(l.client_id, clsName)).ToList();
			List<LeaveSnapshotItem> leaves = src.Leaves.Where((LeaveSnapshotItem l) => BelongsTo(l.sender_client_id, clsName)).ToList();
			List<MessageSnapshotItem> messages = src.Messages.Where((MessageSnapshotItem m) => BelongsTo(m.sender_client_id, clsName)).ToList();
			list.Add(new ClassSnapshotPartition
			{
				ClassName = clsName,
				IsMergedClass = flag,
				MergedWith = (flag ? targetClasses.Where((string c) => !ClassMatchHelper.SameClass(c, clsName)).ToList() : new List<string>()),
				Attendance = list2,
				Devices = devices,
				Homework = homework,
				AuditLogs = auditLogs,
				Leaves = leaves,
				Messages = messages,
				Students = students
			});
		}
		return list;
		bool BelongsTo(string? clientId, string b)
		{
			if (string.IsNullOrWhiteSpace(clientId))
			{
				return true;
			}
			if (!clientClass.TryGetValue(clientId, out string value2) || string.IsNullOrWhiteSpace(value2))
			{
				return true;
			}
			return ClassMatchHelper.SameClass(value2, b);
		}
		string ResolveDeviceClass(DeviceSnapshotItem d)
		{
			if (!string.IsNullOrWhiteSpace(d.class_name))
			{
				return d.class_name.Trim();
			}
			if (!string.IsNullOrWhiteSpace(d.student_number) && classBySn.TryGetValue(d.student_number.Trim(), out string value2))
			{
				return value2;
			}
			return targetClasses[0];
		}
	}

	public static string? Validate(SnapshotSourceData src, List<ClassSnapshotPartition> parts)
	{
		if (parts.Count <= 1)
		{
			return null;
		}
		int num = parts.Sum((ClassSnapshotPartition p) => p.Devices.Count);
		if (num != src.Devices.Count)
		{
			return $"设备归属校验不通过：原始 {src.Devices.Count} 台，切分后合计 {num} 台";
		}
		return null;
	}
}
