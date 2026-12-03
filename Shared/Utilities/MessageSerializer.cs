using System;
using System.Text;
using Newtonsoft.Json;
using Shared.Models;

namespace Shared.Utilities;

public static class MessageSerializer
{
	private static readonly JsonSerializerSettings _settings = new JsonSerializerSettings
	{
		TypeNameHandling = TypeNameHandling.All,
		SerializationBinder = new SafeMessageSerializationBinder(),
		NullValueHandling = NullValueHandling.Ignore,
		DateFormatString = "yyyy-MM-dd HH:mm:ss.fff"
	};

	public static byte[] SerializeWithLengthPrefix(BaseMessage message)
	{
		string s = JsonConvert.SerializeObject(message, _settings);
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		byte[] bytes2 = BitConverter.GetBytes(bytes.Length);
		byte[] array = new byte[4 + bytes.Length];
		Buffer.BlockCopy(bytes2, 0, array, 0, 4);
		Buffer.BlockCopy(bytes, 0, array, 4, bytes.Length);
		return array;
	}

	public static string Serialize(BaseMessage message)
	{
		return JsonConvert.SerializeObject(message, _settings);
	}

	public static byte[] SerializeToBytes(BaseMessage message)
	{
		string s = Serialize(message);
		return Encoding.UTF8.GetBytes(s);
	}

	public static BaseMessage? Deserialize(string json)
	{
		try
		{
			return JsonConvert.DeserializeObject<BaseMessage>(json, _settings);
		}
		catch
		{
			return null;
		}
	}

	public static BaseMessage? Deserialize(byte[] data, int offset, int count)
	{
		try
		{
			return Deserialize(Encoding.UTF8.GetString(data, offset, count));
		}
		catch
		{
			return null;
		}
	}

	public static T? Deserialize<T>(string json) where T : BaseMessage
	{
		try
		{
			return JsonConvert.DeserializeObject<T>(json, _settings);
		}
		catch
		{
			return null;
		}
	}
}
