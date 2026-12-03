using System;
using System.Runtime.InteropServices;
using Sdcb.FFmpeg.Raw;
using Shared.Utilities;

namespace TeacherApp.Services;

public sealed class FFmpegBroadcastEncoder : IDisposable
{
	private unsafe AVCodecContext* _ctx;

	private unsafe AVFrame* _yuvFrame;

	private unsafe AVPacket* _pkt;

	private unsafe SwsContext* _swsCtx;

	private int _width;

	private int _height;

	private long _pts;

	private bool _forceKeyFrame;

	private bool _disposed;

	public string EncoderName { get; private set; } = "";

	public bool IsHardwareAccelerated { get; private set; }

	public unsafe bool IsInitialized => _ctx != null;

	public bool Initialize(int width, int height, int fps, int bitrateKbps)
	{
		_width = width;
		_height = height;
		string[] array = new string[4] { "h264_nvenc", "h264_qsv", "h264_amf", "libx264" };
		foreach (string name in array)
		{
			if (TryInitEncoder(name, width, height, fps, bitrateKbps))
			{
				SimpleLogger.Info($"FFmpeg H.264 编码器初始化成功: {EncoderName} ({width}x{height} @ {bitrateKbps}kbps)");
				return true;
			}
		}
		SimpleLogger.Error("所有 FFmpeg H.264 编码器均初始化失败");
		return false;
	}

	private unsafe bool TryInitEncoder(string name, int width, int height, int fps, int bitrateKbps)
	{
		AVCodec* ptr = ffmpeg.avcodec_find_encoder_by_name(name);
		if (ptr == null)
		{
			return false;
		}
		AVCodecContext* avctx = ffmpeg.avcodec_alloc_context3(ptr);
		if (avctx == null)
		{
			return false;
		}
		avctx->width = width;
		avctx->height = height;
		avctx->time_base = new AVRational
		{
			Num = 1,
			Den = fps
		};
		avctx->framerate = new AVRational
		{
			Num = fps,
			Den = 1
		};
		avctx->gop_size = fps;
		avctx->max_b_frames = 0;
		avctx->pix_fmt = AVPixelFormat.Yuv420p;
		avctx->bit_rate = (long)bitrateKbps * 1000L;
		avctx->thread_count = Math.Min(Environment.ProcessorCount, 4);
		AVDictionary* opts = null;
		try
		{
			SetEncoderOptions(name, ref opts);
			int num = ffmpeg.avcodec_open2(avctx, ptr, &opts);
			ffmpeg.av_dict_free(ref opts);
			if (num < 0)
			{
				ffmpeg.avcodec_free_context(ref avctx);
				return false;
			}
		}
		catch
		{
			if (opts != null)
			{
				ffmpeg.av_dict_free(ref opts);
			}
			ffmpeg.avcodec_free_context(ref avctx);
			return false;
		}
		AVFrame* frame = ffmpeg.av_frame_alloc();
		frame->format = 0;
		frame->width = width;
		frame->height = height;
		if (ffmpeg.av_frame_get_buffer(frame, 0) < 0)
		{
			ffmpeg.av_frame_free(ref frame);
			ffmpeg.avcodec_free_context(ref avctx);
			return false;
		}
		SwsContext* ptr2 = ffmpeg.sws_getContext(width, height, AVPixelFormat.Bgra, width, height, AVPixelFormat.Yuv420p, 1, null, null, null);
		if (ptr2 == null)
		{
			ffmpeg.av_frame_free(ref frame);
			ffmpeg.avcodec_free_context(ref avctx);
			return false;
		}
		AVPacket* pkt = ffmpeg.av_packet_alloc();
		Cleanup();
		_ctx = avctx;
		_yuvFrame = frame;
		_pkt = pkt;
		_swsCtx = ptr2;
		_pts = 0L;
		_forceKeyFrame = false;
		EncoderName = name;
		IsHardwareAccelerated = name != "libx264";
		return true;
	}

	private unsafe static void SetEncoderOptions(string encoderName, ref AVDictionary* opts)
	{
		switch (encoderName)
		{
		case "libx264":
			ffmpeg.av_dict_set(ref opts, "preset", "ultrafast", 0);
			ffmpeg.av_dict_set(ref opts, "tune", "zerolatency", 0);
			break;
		case "h264_nvenc":
			ffmpeg.av_dict_set(ref opts, "preset", "p1", 0);
			ffmpeg.av_dict_set(ref opts, "tune", "ull", 0);
			ffmpeg.av_dict_set(ref opts, "zerolatency", "1", 0);
			ffmpeg.av_dict_set(ref opts, "rc", "cbr", 0);
			break;
		case "h264_qsv":
			ffmpeg.av_dict_set(ref opts, "preset", "veryfast", 0);
			break;
		case "h264_amf":
			ffmpeg.av_dict_set(ref opts, "usage", "ultralowlatency", 0);
			ffmpeg.av_dict_set(ref opts, "quality", "speed", 0);
			break;
		}
	}

	public unsafe (byte[]? nalData, bool isKeyFrame) EncodeFrame(nint bgraData, int bgraSize, int actualSrcStride = 0)
	{
		if (_ctx == null || _yuvFrame == null || _swsCtx == null || _pkt == null)
		{
			return (nalData: null, isKeyFrame: false);
		}
		ffmpeg.av_frame_make_writable(_yuvFrame);
		int num = ((actualSrcStride > 0) ? actualSrcStride : (_width * 4));
		byte*[] srcSlice = new byte*[1] { (byte*)bgraData };
		int[] srcStride = new int[1] { num };
		byte*[] dst = _yuvFrame->data.ToRawArray();
		int[] dstStride = _yuvFrame->linesize.ToArray();
		ffmpeg.sws_scale(_swsCtx, srcSlice, srcStride, 0, _height, dst, dstStride);
		_yuvFrame->pts = _pts++;
		if (_forceKeyFrame)
		{
			_yuvFrame->pict_type = AVPictureType.I;
			_forceKeyFrame = false;
		}
		else
		{
			_yuvFrame->pict_type = AVPictureType.None;
		}
		if (ffmpeg.avcodec_send_frame(_ctx, _yuvFrame) < 0)
		{
			return (nalData: null, isKeyFrame: false);
		}
		if (ffmpeg.avcodec_receive_packet(_ctx, _pkt) < 0)
		{
			return (nalData: null, isKeyFrame: false);
		}
		byte[] array = new byte[_pkt->size];
		Marshal.Copy((nint)_pkt->data, array, 0, _pkt->size);
		bool item = ((ulong)_pkt->flags & 1uL) != 0;
		ffmpeg.av_packet_unref(_pkt);
		return (nalData: array, isKeyFrame: item);
	}

	public void ForceKeyFrame()
	{
		_forceKeyFrame = true;
	}

	public unsafe void SetBitrate(int bitrateKbps)
	{
		if (_ctx != null)
		{
			_ctx->bit_rate = (long)bitrateKbps * 1000L;
		}
	}

	public bool Reinitialize(int newWidth, int newHeight, int fps, int bitrateKbps)
	{
		Cleanup();
		_disposed = false;
		bool num = Initialize(newWidth, newHeight, fps, bitrateKbps);
		if (num)
		{
			ForceKeyFrame();
		}
		return num;
	}

	private unsafe void Cleanup()
	{
		if (_pkt != null)
		{
			ffmpeg.av_packet_free(ref _pkt);
		}
		if (_yuvFrame != null)
		{
			ffmpeg.av_frame_free(ref _yuvFrame);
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
