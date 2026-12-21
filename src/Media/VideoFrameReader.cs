using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using SharpDX.MediaFoundation;

namespace PalGIF.Media
{
	// Only the current and next samples are retained at decoder resolution.
	internal sealed class VideoFrameReader : IFramePreview
	{
		private const SourceReaderIndex Video = SourceReaderIndex.FirstVideoStream;
		// Windows codecapi.h: CODECAPI_AVDecNumWorkerThreads.
		private static readonly Guid DecoderThreads = new Guid("9561c3e8-ea9e-4435-9b1e-a93e691894d8");
		private SourceReader reader;
		private Sample current, next;
		private long nextTime, currentTime;
		private long firstTimestamp;
		private bool eof;
		private bool formatChanged;
		private int width, height, stride;
		private Rectangle displayArea;
		private readonly RotateFlipType rotation;
		private Size previewSize;
		private Queue<(long Time, Bitmap Frame)> thumbnails;

		// Compressed samples may arrive in decode order. The timeline needs presentation order.
		internal static long[] ReadFrameBoundaries(string path, long durationTicks, CancellationToken token)
		{
			MediaFactory.Startup(MediaFactory.Version, 0);
			try
			{
				var starts = new List<long>();
				using (var input = new SourceReader(path, null))
				{
					input.SetStreamSelection(SourceReaderIndex.AllStreams, false);
					input.SetStreamSelection(Video, true);
					while (true)
					{
						token.ThrowIfCancellationRequested();
						using (var sample = input.ReadSample(Video, 0, out _, out var flags, out long timestamp))
						{
							if ((flags & SourceReaderFlags.Error) != 0) throw new InvalidDataException("无法读取视频帧时间。");
							if (sample != null) starts.Add(timestamp);
							if ((flags & SourceReaderFlags.Endofstream) != 0) break;
						}
					}
				}
				if (starts.Count == 0) throw new InvalidDataException("视频中没有可选择的帧。");
				starts.Sort();
				long origin = starts[0];
				int count = 0;
				for (int i = 0; i < starts.Count; i++)
				{
					long relative = starts[i] - origin;
					if (relative >= durationTicks) break;
					if (count == 0 || relative != starts[count - 1]) starts[count++] = relative;
				}
				starts.RemoveRange(count, starts.Count - count);
				starts.Add(durationTicks);
				return starts.ToArray();
			}
			finally { MediaFactory.Shutdown(); }
		}

		internal static bool IsMemoryError(Exception error) =>
			error is OutOfMemoryException || error is SharpDX.SharpDXException dx && dx.ResultCode == SharpDX.Result.OutOfMemory;

		internal static VideoFrameReader CreatePreview(string path, Size size, RotateFlipType rotation)
		{
			VideoFrameReader video;
			// The advanced processor applies MP4 rotation before scaling to the requested size.
			try { video = new VideoFrameReader(path, 0, RotateFlipType.RotateNoneFlipNone, size); }
			catch (Exception ex) when (ex is InvalidDataException || ex is SharpDX.SharpDXException && !IsMemoryError(ex))
			{
				// Some codecs cannot negotiate scaled RGB output with the video processor.
				video = new VideoFrameReader(path, 0, rotation);
			}
			video.previewSize = size;
			video.thumbnails = new Queue<(long, Bitmap)>();
			return video;
		}

		private Size BeforeRotation(Size size) =>
			rotation == RotateFlipType.Rotate90FlipNone || rotation == RotateFlipType.Rotate270FlipNone
				? new Size(size.Height, size.Width) : size;

		internal VideoFrameReader(string path, long startMs, RotateFlipType rotation)
			: this(path, startMs, rotation, Size.Empty) { }

		private VideoFrameReader(string path, long startMs, RotateFlipType rotation, Size scaledSize)
		{
			this.rotation = rotation;
			MediaFactory.Startup(MediaFactory.Version, 0);
			try
			{
				using (var attributes = new MediaAttributes())
				{
					if (scaledSize.IsEmpty) attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1);
					else
					{
						attributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, true);
						// Resampling to the average frame rate would duplicate or drop timeline frames.
						attributes.Set(MediaAttributeKeys.XvpDisableFrc, true);
					}
					reader = new SourceReader(path, attributes);
				}
				reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
				reader.SetStreamSelection(Video, true);
				using (var rgb = new MediaType())
				{
					rgb.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
					rgb.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
					if (!scaledSize.IsEmpty)
						rgb.Set(MediaTypeAttributeKeys.FrameSize, ((long)scaledSize.Width << 32) | (uint)scaledSize.Height);
					reader.SetCurrentMediaType(Video, rgb);
				}
				LimitDecoderBuffers();
				UpdateFormat();
				// With reordered H.264 frames the first decoded sample can have a nonzero timestamp.
				ReadNext();
				if (next == null) throw new InvalidDataException("文件中没有可解码的视频帧。");
				firstTimestamp = nextTime;
				if (startMs > 0) Seek(startMs * TimeSpan.TicksPerMillisecond);
			}
			catch { Dispose(); throw; }
		}

		private void LimitDecoderBuffers()
		{
			// Software decoders can buffer several full-size frames per worker even
			// for a thumbnail. Keep frame reordering enabled for videos with B-frames.
			try
			{
				using (var source = reader.GetNativeMediaType(Video, 0))
				{
					long size = source.Get(MediaTypeAttributeKeys.FrameSize);
					if ((size >> 32) * (uint)size <= 1920 * 1080) return;
				}
				using (var extended = reader.QueryInterface<SourceReaderEx>())
				{
					extended.GetTransformForStream((int)Video, 0, out var category, out var decoder);
					using (decoder)
					{
						if (category != TransformCategoryGuids.VideoDecoder) return;
						using (var attributes = decoder.Attributes)
							attributes?.Set(DecoderThreads, 2);
					}
				}
			}
			catch (SharpDX.SharpDXException ex) when (!IsMemoryError(ex))
			{
				// Decoder attributes are optional, including on hardware decoders.
			}
		}

		private void Seek(long target)
		{
			reader.SetCurrentPosition(target);
			current?.Dispose();
			next?.Dispose();
			current = next = null;
			currentTime = target;
			eof = false;
		}

		// Preview calls are serialized by the timeline. A cancelled decode can resume
		// at the last sample it actually reached, even if it never displayed a frame.
		public Bitmap Preview(long target, CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			foreach (var item in thumbnails)
				if (item.Time == target) return (Bitmap)item.Frame.Clone();

			if (target < currentTime || target - currentTime > TimeSpan.TicksPerSecond)
				Seek(target);
			var frame = AtTicks(target, previewSize, token);
			Remember(target, (Bitmap)frame.Clone());
			return frame;
		}

		private void Remember(long time, Bitmap frame)
		{
			// At most 48 × 350 × 160 × 4 bytes, independent of video length.
			if (thumbnails.Count == 48) thumbnails.Dequeue().Frame.Dispose();
			thumbnails.Enqueue((time, frame));
		}

		private void UpdateFormat()
		{
			using (var type = reader.GetCurrentMediaType(Video))
			{
				long size = type.Get(MediaTypeAttributeKeys.FrameSize);
				width = (int)(size >> 32);
				height = (int)size;
				// H.264 buffers can include macroblock padding, e.g. 1088 rows for a 1080p picture.
				displayArea = ReadAperture(type, MediaTypeAttributeKeys.MinimumDisplayAperture)
					?? ReadAperture(type, MediaTypeAttributeKeys.GeometricAperture)
					?? new Rectangle(0, 0, width, height);
				try { stride = type.Get(MediaTypeAttributeKeys.DefaultStride); }
				catch (SharpDX.SharpDXException ex) when (ex.ResultCode == ResultCode.Attributenotfound)
				{
					// The advanced processor can omit the stride for packed RGB32.
					stride = checked(width * 4);
				}
			}
		}

		private Rectangle? ReadAperture(MediaType type, MediaAttributeKey<byte[]> key)
		{
			VideoArea area;
			try { area = type.Get<VideoArea>(key.Guid); }
			catch (SharpDX.SharpDXException ex) when (ex.ResultCode == ResultCode.Attributenotfound) { return null; }
			int x = area.OffsetX.Value, y = area.OffsetY.Value;
			int w = area.Area.Width, h = area.Area.Height;
			if (x < 0 || y < 0 || w <= 0 || h <= 0 || w > width - x || h > height - y) return null;
			return new Rectangle(x, y, w, h);
		}

		internal Bitmap At(long ms, Size size, CancellationToken token)
			=> AtTicks(ms * TimeSpan.TicksPerMillisecond, size, token);

		internal Bitmap AtTicks(long target, Size size, CancellationToken token)
		{
			while (true)
			{
				token.ThrowIfCancellationRequested();
				if (next == null && !eof)
				{
					ReadNext();
				}
				if (next == null || (current != null && nextTime - firstTimestamp > target)) break;
				current?.Dispose();
				current = next;
				currentTime = nextTime - firstTimestamp;
				next = null;
				if (formatChanged) { UpdateFormat(); formatChanged = false; }
				// The exact timeline sample is enough, especially for a one-frame poster.
				if (thumbnails != null && currentTime == target) break;
				// Keep nearby frames already crossed during a seek for stepping backwards.
				if (thumbnails != null && currentTime < target && target - currentTime <= TimeSpan.TicksPerSecond / 4
					&& BeforeRotation(size) == displayArea.Size)
					Remember(currentTime, Render(size));
			}
			if (current == null) throw new InvalidDataException("文件中没有可解码的视频帧。");
			return Render(size);
		}

		private Bitmap Render(Size size)
		{
			using (var buffer = current.ConvertToContiguousBuffer())
			{
				IntPtr data = buffer.Lock(out _, out int length);
				try
				{
					if (width <= 0 || height <= 0 || Math.Abs((long)stride) < width * 4L ||
						(height - 1L) * Math.Abs((long)stride) + width * 4L > length)
						throw new InvalidDataException("无法读取视频像素布局。");
					if (stride < 0) data = IntPtr.Add(data, checked((height - 1) * -stride));
					// Keep the decoder's pitch, but expose only visible pixels to the resampler.
					data = IntPtr.Add(data, checked(displayArea.Y * stride + displayArea.X * 4));
					using (var source = new Bitmap(displayArea.Width, displayArea.Height, stride, PixelFormat.Format32bppRgb, data))
					{
						Size unrotated = BeforeRotation(size);
						var result = new Bitmap(unrotated.Width, unrotated.Height, PixelFormat.Format32bppRgb);
						using (var g = Graphics.FromImage(result))
						using (var attributes = new ImageAttributes())
						{
							g.InterpolationMode = InterpolationMode.HighQualityBilinear;
							attributes.SetWrapMode(WrapMode.TileFlipXY);
							g.DrawImage(source, new Rectangle(Point.Empty, unrotated), 0, 0, source.Width, source.Height,
								GraphicsUnit.Pixel, attributes);
						}
						if (rotation != RotateFlipType.RotateNoneFlipNone) result.RotateFlip(rotation);
						return result;
					}
				}
				finally { buffer.Unlock(); }
			}
		}

		private void ReadNext()
		{
			do
			{
				next = reader.ReadSample(Video, 0, out _, out var flags, out nextTime);
				if ((flags & SourceReaderFlags.Error) != 0) throw new InvalidDataException("视频帧解码失败。");
				if ((flags & SourceReaderFlags.Currentmediatypechanged) != 0) formatChanged = true;
				eof = (flags & SourceReaderFlags.Endofstream) != 0;
			} while (next == null && !eof);
		}

		public void Dispose()
		{
			if (thumbnails != null)
				foreach (var item in thumbnails) item.Frame.Dispose();
			current?.Dispose();
			next?.Dispose();
			reader?.Dispose();
			MediaFactory.Shutdown();
		}
	}
}
