using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Threading.Tasks;

using PalGIF.Interop;

namespace PalGIF.Recording
{
	// One bitmap can be encoded while the other is filled. If encoding falls behind,
	// wait for a free bitmap and sample the current screen, never replay missed ticks.
	internal sealed class ScreenCapture : IDisposable
	{
		private sealed class Frame
		{
			internal Bitmap Bitmap;
			internal long Timestamp;
		}

		private readonly Rectangle region;
		private readonly Size outputSize, previewSize;
		private readonly bool includeCursor;
		private readonly Frame[] frames = { new Frame(), new Frame() };
		private readonly BlockingCollection<Frame> free = new BlockingCollection<Frame>(2);
		private readonly BlockingCollection<Frame> ready = new BlockingCollection<Frame>(2);
		private readonly CancellationTokenSource stop = new CancellationTokenSource();
		private readonly Stopwatch clock = new Stopwatch();
		private Bitmap preview, sparePreview;
		private int count;
		private volatile int fps;
		internal volatile bool PreviewEnabled;
		internal int Count => Volatile.Read(ref count);
		internal long ElapsedMilliseconds { get { lock (clock) return clock.ElapsedMilliseconds; } }
		internal int FrameRate { set => fps = value; }

		internal ScreenCapture(Rectangle region, Size outputSize, int fps, bool includeCursor, Size previewBounds)
		{
			this.region = region;
			this.outputSize = outputSize;
			this.fps = fps;
			this.includeCursor = includeCursor;
			double scale = Math.Min(1, Math.Min((double)previewBounds.Width / outputSize.Width,
				(double)previewBounds.Height / outputSize.Height));
			previewSize = new Size(Math.Max(1, (int)Math.Round(outputSize.Width * scale)),
				Math.Max(1, (int)Math.Round(outputSize.Height * scale)));
		}

		internal void Stop()
		{
			stop.Cancel();
			lock (clock) clock.Stop();
		}

		internal Bitmap TakePreview() => Interlocked.Exchange(ref preview, null);
		internal void RecyclePreview(Bitmap old) => Interlocked.Exchange(ref sparePreview, old)?.Dispose();

		internal void Encode(Action<Bitmap, long> add)
		{
			var producer = Task.Factory.StartNew(Capture, CancellationToken.None,
				TaskCreationOptions.LongRunning, TaskScheduler.Default);
			try
			{
				foreach (var frame in ready.GetConsumingEnumerable())
				{
					add(frame.Bitmap, frame.Timestamp);
					free.Add(frame);
				}
			}
			finally
			{
				// Wake the producer even when the encoder failed with both buffers occupied.
				stop.Cancel();
				producer.GetAwaiter().GetResult();
			}
		}

		private void Capture()
		{
			try
			{
				foreach (var frame in frames)
				{
					frame.Bitmap = CreateBitmap(outputSize);
					free.Add(frame);
				}
				using (var source = region.Size == outputSize ? null : CreateBitmap(region.Size))
				{
					long nextPreview = 0;
					double nextFrame = 0;
					lock (clock)
						if (!stop.IsCancellationRequested) clock.Start();
					do
					{
						// Even an immediate stop needs one valid frame.
						var frame = free.Take(count == 0 ? CancellationToken.None : stop.Token);
						long timestamp = ElapsedMilliseconds;
						var screen = source ?? frame.Bitmap;
						using (var graphics = Graphics.FromImage(screen))
						{
							graphics.CopyFromScreen(region.Location, Point.Empty, region.Size);
							if (includeCursor) NativeMethods.DrawScreenCursor(graphics, region.Location);
						}
						if (source != null) Scale(source, frame.Bitmap);
						if (PreviewEnabled && timestamp >= nextPreview && Volatile.Read(ref preview) == null)
						{
							var small = Interlocked.Exchange(ref sparePreview, null) ?? CreateBitmap(previewSize);
							try { Scale(frame.Bitmap, small); }
							catch { small.Dispose(); throw; }
							Interlocked.Exchange(ref preview, small);
							nextPreview = timestamp + 80;
						}
						frame.Timestamp = timestamp;
						Interlocked.Increment(ref count);
						ready.Add(frame);

						double period = 1000d / fps;
						nextFrame += period;
						if (nextFrame <= timestamp) nextFrame = timestamp + period;
						int wait = (int)Math.Ceiling(nextFrame - ElapsedMilliseconds);
						if (wait > 0 && stop.Token.WaitHandle.WaitOne(wait)) break;
					} while (!stop.IsCancellationRequested);
				}
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
			finally
			{
				lock (clock) clock.Stop();
				ready.CompleteAdding();
			}
		}

		private static Bitmap CreateBitmap(Size size) => new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);

		private static void Scale(Bitmap source, Bitmap target)
		{
			using (var g = Graphics.FromImage(target))
				g.DrawImage(source, new Rectangle(Point.Empty, target.Size),
					new Rectangle(Point.Empty, source.Size), GraphicsUnit.Pixel);
		}

		public void Dispose()
		{
			foreach (var frame in frames) frame.Bitmap?.Dispose();
			TakePreview()?.Dispose();
			sparePreview?.Dispose();
			ready.Dispose();
			free.Dispose();
			stop.Dispose();
		}
	}
}
