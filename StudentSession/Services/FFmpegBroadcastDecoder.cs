using System;
using System.Runtime.InteropServices;
using Sdcb.FFmpeg.Raw;
using Shared.Utilities;

namespace StudentAgent.Services;

public sealed class FFmpegBroadcastDecoder : IDisposable
{
	private unsafe AVCodecContext* _ctx;

	private unsafe AVFrame* _decodedFrame;

	private unsafe AVPacket* _pkt;

	private unsafe SwsContext* _swsCtx;

	private int _lastWidth;

	private int _lastHeight;

	private byte[]? _bgraBuffer;

	private GCHandle _bgraPinned;

	private bool _disposed;

	public unsafe bool IsInitialized => _ctx != null;

	public unsafe bool Initialize()
	{
		AVCodec* ptr = ffmpeg.avcodec_find_decoder(AVCodecID.H264);
		if (ptr == null)
		{
			SimpleLogger.Error("FFmpeg: 找不到 H.264 解码器");
			return false;
		}
		_ctx = ffmpeg.avcodec_alloc_context3(ptr);
		if (_ctx == null)
		{
			return false;
		}
		_ctx->thread_count = Math.Min(Environment.ProcessorCount, 4);
		_ctx->thread_type = 1;
		int num = ffmpeg.avcodec_open2(_ctx, ptr, null);
		if (num < 0)
		{
			ffmpeg.avcodec_free_context(ref _ctx);
			SimpleLogger.Error($"FFmpeg: 解码器打开失败 (error {num})");
			return false;
		}
		_decodedFrame = ffmpeg.av_frame_alloc();
		_pkt = ffmpeg.av_packet_alloc();
		SimpleLogger.Info("FFmpeg H.264 解码器初始化成功");
		return true;
	}

	public unsafe bool DecodeFrame(nint nalData, int nalSize, out nint bgraPtr, out int bgraSize, out int width, out int height)
	{
		bgraPtr = IntPtr.Zero;
		bgraSize = 0;
		width = 0;
		height = 0;
		if (_ctx == null || _decodedFrame == null || _pkt == null)
		{
			return false;
		}
		_pkt->data = (byte*)nalData;
		_pkt->size = nalSize;
		if (ffmpeg.avcodec_send_packet(_ctx, _pkt) < 0)
		{
			return false;
		}
		if (ffmpeg.avcodec_receive_frame(_ctx, _decodedFrame) < 0)
		{
			return false;
		}
		int width2 = _decodedFrame->width;
		int height2 = _decodedFrame->height;
		if (width2 <= 0 || height2 <= 0)
		{
			return false;
		}
		if (_swsCtx == null || width2 != _lastWidth || height2 != _lastHeight)
		{
			if (_swsCtx != null)
			{
				ffmpeg.sws_freeContext(_swsCtx);
			}
			_swsCtx = ffmpeg.sws_getContext(width2, height2, (AVPixelFormat)_decodedFrame->format, width2, height2, AVPixelFormat.Bgra, 1, null, null, null);
			if (_swsCtx == null)
			{
				return false;
			}
			_lastWidth = width2;
			_lastHeight = height2;
		}
		int num = width2 * height2 * 4;
		EnsureBuffer(num);
		byte*[] srcSlice = _decodedFrame->data.ToRawArray();
		int[] srcStride = _decodedFrame->linesize.ToArray();
		byte*[] dst = new byte*[1] { (byte*)_bgraPinned.AddrOfPinnedObject() };
		int[] dstStride = new int[1] { width2 * 4 };
		ffmpeg.sws_scale(_swsCtx, srcSlice, srcStride, 0, height2, dst, dstStride);
		bgraPtr = _bgraPinned.AddrOfPinnedObject();
		bgraSize = num;
		width = width2;
		height = height2;
		return true;
	}

	private void EnsureBuffer(int requiredSize)
	{
		if (_bgraBuffer == null || _bgraBuffer.Length < requiredSize)
		{
			if (_bgraPinned.IsAllocated)
			{
				_bgraPinned.Free();
			}
			_bgraBuffer = new byte[requiredSize];
			_bgraPinned = GCHandle.Alloc(_bgraBuffer, GCHandleType.Pinned);
		}
	}

	public void FreeBuffer(nint _)
	{
	}

	public unsafe void Flush()
	{
		if (_ctx != null)
		{
			ffmpeg.avcodec_flush_buffers(_ctx);
		}
	}

	private unsafe void Cleanup()
	{
		if (_bgraPinned.IsAllocated)
		{
			_bgraPinned.Free();
		}
		_bgraBuffer = null;
		if (_pkt != null)
		{
			ffmpeg.av_packet_free(ref _pkt);
		}
		if (_decodedFrame != null)
		{
			ffmpeg.av_frame_free(ref _decodedFrame);
		}
		if (_ctx != null)
		{
			ffmpeg.avcodec_free_context(ref _ctx);
		}
		if (_swsCtx != null)
		{
			ffmpeg.sws_freeContext(_swsCtx);
			_swsCtx = null;
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			Cleanup();
		}
	}
}
