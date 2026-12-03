using System;
using Newtonsoft.Json.Serialization;
using Shared.Models;

namespace Shared.Utilities;

public class SafeMessageSerializationBinder : DefaultSerializationBinder
{
	public override Type BindToType(string? assemblyName, string typeName)
	{
		if (typeName.StartsWith("Shared.Models.") || typeName.StartsWith("Shared.Enums.") || (assemblyName != null && assemblyName.StartsWith("Shared")))
		{
			return base.BindToType(assemblyName, typeName);
		}
		if (!typeName.StartsWith("System.Collections.Generic."))
		{
			switch (typeName)
			{
			case "System.String":
			case "System.Int32":
			case "System.Int64":
			case "System.Boolean":
			case "System.Double":
			case "System.DateTime":
			case "System.Byte[]":
				break;
			default:
				SimpleLogger.Warn($"[安全拦截] 拦截未授权反序列化类型: {typeName} (Assembly: {assemblyName})");
				return typeof(BaseMessage);
			}
		}
		return base.BindToType(assemblyName, typeName);
	}
}
