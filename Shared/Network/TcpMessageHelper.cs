using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shared.Models;
using Shared.Utilities;

namespace Shared.Network;

public static class TcpMessageHelper
{
	private const byte BinaryFrameMarker = byte.MaxValue;

	private const byte BinaryFileChunkMarker = 254;

	private const byte BinaryHomeworkChunkMarker = 253;

	private const int BinaryHomeworkHeaderSize = 25;

	private const int BinaryHeaderSize = 12;

	public static async Task SendMessageAsync(NetworkStream stream, BaseMessage message, CancellationToken ct = default(CancellationToken))
	{
		byte[] array = MessageSerializer.SerializeWithLengthPrefix(message);
		await stream.WriteAsync(array, 0, array.Length, ct);
		await stream.FlushAsync(ct);
	}

	public static async Task SendBinaryFileChunkAsync(NetworkStream stream, string transferId, string fileName, long fileSize, int chunkIndex, int totalChunks, byte[] fileData, int fileOffset, int fileLength, CancellationToken ct = default(CancellationToken))
	{
		byte[] bytes = Encoding.UTF8.GetBytes(fileName);
		int num = 35 + bytes.Length;
		int num2 = num + fileLength;
		byte[] array = new byte[4 + num2];
		BitConverter.TryWriteBytes(array.AsSpan(0, 4), num2);
		array[4] = 254;
		Buffer.BlockCopy(Encoding.ASCII.GetBytes(transferId.PadRight(16).Substring(0, 16)), 0, array, 5, 16);
		BitConverter.TryWriteBytes(array.AsSpan(21, 4), chunkIndex);
		BitConverter.TryWriteBytes(array.AsSpan(25, 4), totalChunks);
		BitConverter.TryWriteBytes(array.AsSpan(29, 8), fileSize);
		BitConverter.TryWriteBytes(array.AsSpan(37, 2), (ushort)bytes.Length);
		Buffer.BlockCopy(bytes, 0, array, 39, bytes.Length);
		Buffer.BlockCopy(fileData, fileOffset, array, 4 + num, fileLength);
		await stream.WriteAsync(array, 0, array.Length, ct);
	}

	public static async Task SendBinaryHomeworkChunkAsync(NetworkStream stream, string transferId, int chunkIndex, int totalChunks, byte[] chunkData, int offset, int length, CancellationToken ct = default(CancellationToken))
	{
		int num = 25 + length;
		byte[] array = new byte[4 + num];
		BitConverter.TryWriteBytes(array.AsSpan(0, 4), num);
		array[4] = 253;
		Buffer.BlockCopy(Encoding.ASCII.GetBytes(transferId.PadRight(16).Substring(0, 16)), 0, array, 5, 16);
		BitConverter.TryWriteBytes(array.AsSpan(21, 4), chunkIndex);
		BitConverter.TryWriteBytes(array.AsSpan(25, 4), totalChunks);
		if (length > 0)
		{
			Buffer.BlockCopy(chunkData, offset, array, 29, length);
		}
		await stream.WriteAsync(array, 0, array.Length, ct);
		await stream.FlushAsync(ct);
	}

	public static async Task SendBinaryFrameAsync(NetworkStream stream, string codecType, bool isKeyFrame, bool isCompressed, int frameIndex, int screenWidth, int screenHeight, byte[] frameData, int frameOffset, int frameLength, CancellationToken ct = default(CancellationToken))
	{
		int num = 12 + frameLength;
		byte[] array = new byte[4 + num];
		BitConverter.TryWriteBytes(array.AsSpan(0, 4), num);
		array[4] = byte.MaxValue;
		array[5] = ((codecType == "h264") ? ((byte)1) : ((byte)0));
		byte b = 0;
		if (isKeyFrame)
		{
			b |= 1;
		}
		if (isCompressed)
		{
			b |= 2;
		}
		array[6] = b;
		array[7] = 0;
		BitConverter.TryWriteBytes(array.AsSpan(8, 4), frameIndex);
		BitConverter.TryWriteBytes(array.AsSpan(12, 2), (ushort)screenWidth);
		BitConverter.TryWriteBytes(array.AsSpan(14, 2), (ushort)screenHeight);
		Buffer.BlockCopy(frameData, frameOffset, array, 16, frameLength);
		await stream.WriteAsync(array, 0, array.Length, ct);
	}

	public static async Task<BaseMessage?> ReceiveMessageAsync(NetworkStream stream, CancellationToken ct = default(CancellationToken))
	{
		byte[] lengthBuffer = new byte[4];
		int num;
		for (int bytesRead = 0; bytesRead < 4; bytesRead += num)
		{
			num = await stream.ReadAsync(lengthBuffer, bytesRead, 4 - bytesRead, ct);
			if (num == 0)
			{
				return null;
			}
		}
		int messageLength = BitConverter.ToInt32(lengthBuffer, 0);
		if (messageLength <= 0 || messageLength > 5242880)
		{
			throw new InvalidOperationException($"Invalid message length: {messageLength}");
		}
		byte[] messageBuffer = new byte[messageLength];
		int num2;
		for (int bytesRead = 0; bytesRead < messageLength; bytesRead += num2)
		{
			num2 = await stream.ReadAsync(messageBuffer, bytesRead, messageLength - bytesRead, ct);
			if (num2 == 0)
			{
				return null;
			}
		}
		if (messageLength >= 25 && messageBuffer[0] == 253)
		{
			return ParseBinaryHomeworkChunk(messageBuffer, messageLength);
		}
		if (messageLength >= 39 && messageBuffer[0] == 254)
		{
			return ParseBinaryFileChunk(messageBuffer, messageLength);
		}
		if (messageLength >= 12 && messageBuffer[0] == byte.MaxValue)
		{
			return ParseBinaryFrame(messageBuffer, messageLength);
		}
		return MessageSerializer.Deserialize(messageBuffer, 0, messageLength);
	}

	private static FileSubmitChunkMessage ParseBinaryHomeworkChunk(byte[] data, int length)
	{
		string transferId = Encoding.ASCII.GetString(data, 1, 16).TrimEnd();
		int chunkIndex = BitConverter.ToInt32(data, 17);
		int totalChunks = BitConverter.ToInt32(data, 21);
		int num = length - 25;
		byte[] array = new byte[num];
		if (num > 0)
		{
			Buffer.BlockCopy(data, 25, array, 0, num);
		}
		return new FileSubmitChunkMessage
		{
			TransferId = transferId,
			ChunkIndex = chunkIndex,
			TotalChunks = totalChunks,
			RawPayload = array
		};
	}

	private static FileChunkMessage ParseBinaryFileChunk(byte[] data, int length)
	{
		string transferId = Encoding.ASCII.GetString(data, 1, 16).TrimEnd();
		int chunkIndex = BitConverter.ToInt32(data, 17);
		int totalChunks = BitConverter.ToInt32(data, 21);
		long fileSize = BitConverter.ToInt64(data, 25);
		ushort num = BitConverter.ToUInt16(data, 33);
		string fileName = Encoding.UTF8.GetString(data, 35, num);
		int num2 = 35 + num;
		int num3 = length - num2;
		byte[] array = new byte[num3];
		if (num3 > 0)
		{
			Buffer.BlockCopy(data, num2, array, 0, num3);
		}
		return new FileChunkMessage
		{
			ClientId = "teacher-server",
			TransferId = transferId,
			FileName = fileName,
			FileSize = fileSize,
			ChunkIndex = chunkIndex,
			TotalChunks = totalChunks,
			RawPayload = array
		};
	}

	private static ScreenBroadcastFrameMessage ParseBinaryFrame(byte[] data, int length)
	{
		byte b = data[1];
		byte b2 = data[2];
		int frameIndex = BitConverter.ToInt32(data, 4);
		int screenWidth = BitConverter.ToUInt16(data, 8);
		int screenHeight = BitConverter.ToUInt16(data, 10);
		int num = length - 12;
		byte[] array = new byte[num];
		Buffer.BlockCopy(data, 12, array, 0, num);
		return new ScreenBroadcastFrameMessage
		{
			ClientId = "teacher-server",
			FrameIndex = frameIndex,
			ScreenWidth = screenWidth,
			ScreenHeight = screenHeight,
			CodecType = ((b == 1) ? "h264" : "jpeg"),
			IsKeyFrame = ((b2 & 1) != 0),
			IsCompressed = ((b2 & 2) != 0),
			BinaryFrameData = array
		};
	}

	public static bool IsNormalDisconnectionException(Exception ex)
	{
		if (ex is OperationCanceledException || ex is ObjectDisposedException)
		{
			return true;
		}
		SocketException ex2 = ex as SocketException;
		if (ex2 == null && ex is IOException ex3)
		{
			ex2 = ex3.InnerException as SocketException;
		}
		if (ex2 != null)
		{
			switch (ex2.SocketErrorCode)
			{
			case SocketError.NetworkDown:
			case SocketError.NetworkUnreachable:
			case SocketError.NetworkReset:
			case SocketError.ConnectionAborted:
			case SocketError.ConnectionReset:
			case SocketError.Shutdown:
			case SocketError.TimedOut:
			case SocketError.ConnectionRefused:
			case SocketError.HostDown:
			case SocketError.HostUnreachable:
				return true;
			}
		}
		string message = ex.Message;
		if (message.Contains("远程主机强迫关闭") || message.Contains("连接被拒绝") || message.Contains("连接已关闭") || message.Contains("套接字已关闭") || message.Contains("Aborted") || message.Contains("Reset"))
		{
			return true;
		}
		return false;
	}
}
