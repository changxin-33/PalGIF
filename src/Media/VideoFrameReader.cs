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
	// Keeps only the current and next decoded samples, even for long source videos.
	internal sealed class VideoFrameReader : IDisposable
	{
		private const SourceReaderIndex Video = SourceReaderIndex.FirstVideoStream;
		private SourceReader reader;
		private Sample current, next;
		private long nextTime;
		private long firstTimestamp;
		private bool eof;
		private bool formatChanged;
		private int width, height, stride;
		private readonly RotateFlipType rotation;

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

		internal VideoFrameReader(string path, long startMs, RotateFlipType rotation)
		{
			this.rotation = rotation;
			MediaFactory.Startup(MediaFactory.Version, 0);
			try
			{
				using (var attributes = new MediaAttributes())
				{
					attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1);
					reader = new SourceReader(path, attributes);
				}
				reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
				reader.SetStreamSelection(Video, true);
				using (var rgb = new MediaType())
				{
					rgb.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
					rgb.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
					reader.SetCurrentMediaType(Video, rgb);
				}
				UpdateFormat();
				// With reordered H.264 frames the first decoded sample can have a nonzero timestamp.
				ReadNext();
				if (next == null) throw new InvalidDataException("文件中没有可解码的视频帧。");
				firstTimestamp = nextTime;
				if (startMs > 0)
				{
					reader.SetCurrentPosition(startMs * TimeSpan.TicksPerMillisecond);
					next.Dispose();
					next = null;
					eof = false;
				}
			}
			catch { Dispose(); throw; }
		}

		private void UpdateFormat()
		{
			using (var type = reader.GetCurrentMediaType(Video))
			{
				long size = type.Get(MediaTypeAttributeKeys.FrameSize);
				width = (int)(size >> 32);
				height = (int)size;
				stride = type.Get(MediaTypeAttributeKeys.DefaultStride);
			}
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
				next = null;
				if (formatChanged) { UpdateFormat(); formatChanged = false; }
			}
			if (current == null) throw new InvalidDataException("文件中没有可解码的视频帧。");
			using (var buffer = current.ConvertToContiguousBuffer())
			{
				IntPtr data = buffer.Lock(out _, out int length);
				try
				{
					if (width <= 0 || height <= 0 || Math.Abs((long)stride) < width * 4L ||
						(height - 1L) * Math.Abs((long)stride) + width * 4L > length)
						throw new InvalidDataException("无法读取视频像素布局。");
					if (stride < 0) data = IntPtr.Add(data, checked((height - 1) * -stride));
					using (var source = new Bitmap(width, height, stride, PixelFormat.Format32bppRgb, data))
					{
						bool quarterTurn = rotation == RotateFlipType.Rotate90FlipNone || rotation == RotateFlipType.Rotate270FlipNone;
						Size unrotated = quarterTurn ? new Size(size.Height, size.Width) : size;
						var result = new Bitmap(unrotated.Width, unrotated.Height, PixelFormat.Format32bppRgb);
						using (var g = Graphics.FromImage(result))
						{
							g.InterpolationMode = InterpolationMode.HighQualityBilinear;
							g.DrawImage(source, new Rectangle(Point.Empty, unrotated));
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
			current?.Dispose();
			next?.Dispose();
			reader?.Dispose();
			MediaFactory.Shutdown();
		}
	}
}
