using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using SharpDX.MediaFoundation;
using Utilities = SharpDX.Utilities;

namespace PalGIF.Recording
{
	internal sealed class Mp4Recording : IDisposable
	{
		private readonly string destination;
		private readonly string stagingPath;
		private readonly bool replaceExisting;
		private readonly Size frameSize;
		private readonly int stream;
		private SinkWriter writer;
		private Sample pending;
		private bool mediaStarted;
		private bool finalized;
		// Windows codecapi.h: CODECAPI_AVEncCommonRateControlMode and AVEncCommonMeanBitRate.
		private static readonly Guid RateControlMode = new Guid("1c0608e9-370c-4710-8a58-cb6181c42423");
		private static readonly Guid MeanBitrate = new Guid("f7222374-2144-4815-b550-a37f8e12ee52");
		private static readonly Guid WorkerThreads = new Guid("b0c8bf60-16f7-4951-a30b-1db1609293d6");

		public Mp4Recording(string path, Size size, int fps, int bitrateKbps, bool overwrite = true)
		{
			this.destination = path;
			this.replaceExisting = overwrite && File.Exists(path);
			this.stagingPath = Path.Combine(Path.GetDirectoryName(path), ".palgif-" + Guid.NewGuid().ToString("N") + ".mp4");
			this.frameSize = GetEncodedSize(size);
			try
			{
				MediaFactory.Startup(MediaFactory.Version, 0);
				this.mediaStarted = true;
				using (var attributes = new MediaAttributes())
				{
					attributes.Set(SinkWriterAttributeKeys.LowLatency, true);
					this.writer = MediaFactory.CreateSinkWriterFromURL(this.stagingPath, null, attributes);
				}
				using (var output = this.VideoType(VideoFormatGuids.H264, fps))
				using (var input = this.VideoType(VideoFormatGuids.Rgb32, fps))
				using (var encoding = new MediaAttributes())
				{
					int bitsPerSecond = checked(bitrateKbps * 1000);
					output.Set(MediaTypeAttributeKeys.AvgBitrate, bitsPerSecond);
					encoding.Set(RateControlMode, 0); // eAVEncCommonRateControlMode_CBR
					encoding.Set(MeanBitrate, bitsPerSecond);
					// Limit per-thread frame buffers in the 32-bit recorder, especially at 4K.
					encoding.Set(WorkerThreads, 2);
					this.writer.AddStream(output, out this.stream);
					input.Set(MediaTypeAttributeKeys.DefaultStride, this.frameSize.Width * 4);
					this.writer.SetInputMediaType(this.stream, input, encoding);
				}
				this.writer.BeginWriting();
			}
			catch
			{
				this.Dispose();
				throw;
			}
		}

		// Even dimensions for 4:2:0, with room for the Windows encoder's minimum frame.
		internal static Size GetEncodedSize(Size size) =>
			new Size(Math.Max(48, (size.Width + 1) & ~1), Math.Max(48, (size.Height + 1) & ~1));

		private MediaType VideoType(Guid subtype, int fps)
		{
			var type = new MediaType();
			type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
			type.Set(MediaTypeAttributeKeys.Subtype, subtype);
			type.Set(MediaTypeAttributeKeys.FrameSize, ((long)this.frameSize.Width << 32) | (uint)this.frameSize.Height);
			type.Set(MediaTypeAttributeKeys.FrameRate, ((long)fps << 32) | 1);
			type.Set(MediaTypeAttributeKeys.PixelAspectRatio, (1L << 32) | 1);
			type.Set(MediaTypeAttributeKeys.InterlaceMode, (int)VideoInterlaceMode.Progressive);
			return type;
		}

		public void AddSample(Bitmap bitmap, long elapsedMilliseconds)
			=> AddSampleAtTicks(bitmap, elapsedMilliseconds * TimeSpan.TicksPerMillisecond);

		internal void AddSampleAtTicks(Bitmap bitmap, long ticks)
		{
			long start = this.pending == null ? 0 : this.WritePending(ticks);
			int pitch = this.frameSize.Width * 4;
			int length = checked(pitch * this.frameSize.Height);
			using (var buffer = MediaFactory.CreateMemoryBuffer(length))
			{
				IntPtr target = buffer.Lock(out _, out _);
				try
				{
					if (bitmap.Size != this.frameSize)
						Utilities.ClearMemory(target, 0, length);
					var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
					try
					{
						if (data.Stride == pitch && bitmap.Width == frameSize.Width)
							Utilities.CopyMemory(target, data.Scan0, pitch * bitmap.Height);
						else
							for (int y = 0; y < bitmap.Height; y++)
								Utilities.CopyMemory(IntPtr.Add(target, y * pitch), IntPtr.Add(data.Scan0, y * data.Stride), bitmap.Width * 4);
					}
					finally { bitmap.UnlockBits(data); }
				}
				finally { buffer.Unlock(); }
				buffer.CurrentLength = length;
				this.pending = MediaFactory.CreateSample();
				this.pending.AddBuffer(buffer);
				this.pending.SampleTime = start;
			}
		}

		private long WritePending(long ticks)
		{
			long end = Math.Max(ticks, this.pending.SampleTime + 1);
			this.pending.SampleDuration = end - this.pending.SampleTime;
			this.writer.WriteSample(this.stream, this.pending);
			this.pending.Dispose();
			this.pending = null;
			return end;
		}

		public void Finish(long elapsedMilliseconds)
			=> FinishAtTicks(elapsedMilliseconds * TimeSpan.TicksPerMillisecond);

		internal void FinishAtTicks(long ticks)
		{
			this.WritePending(ticks);
			this.writer.Finalize();
			this.finalized = true;
			this.writer.Dispose();
			this.writer = null;
			try
			{
				if (this.replaceExisting && File.Exists(this.destination))
					File.Replace(this.stagingPath, this.destination, null);
				else
					File.Move(this.stagingPath, this.destination);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				throw new IOException("无法写入所选位置。完整视频已保存在 " + this.stagingPath, ex);
			}
		}

		public void Dispose()
		{
			this.pending?.Dispose();
			this.pending = null;
			this.writer?.Dispose();
			this.writer = null;
			if (this.mediaStarted)
			{
				MediaFactory.Shutdown();
				this.mediaStarted = false;
			}
			if (!this.finalized && File.Exists(this.stagingPath))
				File.Delete(this.stagingPath);
		}
	}
}
