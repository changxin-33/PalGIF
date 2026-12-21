using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PalGIF.Media
{
	// GDI+ retains the composited GIF canvas between forward frame selections.
	internal sealed class GifPreviewReader : IFramePreview
	{
		private readonly MediaDocument document;
		private readonly Size size;
		private readonly Stream stream;
		private readonly Image image;
		private readonly GifFrameIndex frameIndex;
		private readonly int count, capacity;
		private readonly object gate = new object();
		private readonly Dictionary<int, Bitmap> cache = new Dictionary<int, Bitmap>();
		private readonly Queue<int> order = new Queue<int>();
		private int position;
		private volatile int prefetchUntil;
		private bool warming, disposed;

		internal GifPreviewReader(MediaDocument document, Size size, int count, CancellationToken token)
		{
			this.document = document;
			this.size = size;
			this.count = count;
			// Bound both pixel memory and the number of native bitmap handles.
			capacity = Math.Min(384, 48 * 1024 * 1024 / (size.Width * size.Height * 4));
			stream = new BufferedStream(document.Source.OpenRead(), 64 * 1024);
			try
			{
				frameIndex = GifFrameIndex.TryCreate(stream, document.Size, count, token);
				if (frameIndex == null) image = Image.FromStream(stream);
			}
			catch
			{
				stream.Dispose();
				throw;
			}
		}

		public Bitmap Preview(long ticks, CancellationToken token)
		{
			int target = document.GifIndex(ticks / TimeSpan.TicksPerMillisecond);
			// Give an interactive seek priority over speculative decoding.
			prefetchUntil = -1;
			lock (gate)
			{
				token.ThrowIfCancellationRequested();
				if (disposed) throw new ObjectDisposedException(nameof(GifPreviewReader));
				if (frameIndex == null && !cache.ContainsKey(target))
				{
					// Break long seeks into cancellable steps. Keep the last few frames
					// for the common case of nudging backwards after a jump.
					if (target < position) Select(0);
					while (target - position > 4)
					{
						token.ThrowIfCancellationRequested();
						Select(Math.Min(position + 8, target - 4));
					}
					while (position + 1 < target)
					{
						token.ThrowIfCancellationRequested();
						Advance();
					}
				}
				token.ThrowIfCancellationRequested();
				var frame = Remember(target);
				prefetchUntil = count <= capacity ? count - 1 : Math.Min(count - 1, target + 12);
				if (frameIndex == null && !warming && CanPrefetch())
				{
					warming = true;
					Task.Run(Prefetch);
				}
				// The PictureBox owns and disposes its own copy.
				return (Bitmap)frame.Clone();
			}
		}

		private void Select(int index)
		{
			image.SelectActiveFrame(FrameDimension.Time, index);
			position = index;
		}

		private Bitmap Remember(int number)
		{
			if (cache.TryGetValue(number, out var cached)) return cached;
			var frame = frameIndex != null ? frameIndex.Decode(stream, number, size)
				: MediaDocument.GifFrame(image, number, size, false);
			position = number;
			if (cache.Count == capacity)
			{
				int oldest = order.Dequeue();
				cache[oldest].Dispose();
				cache.Remove(oldest);
			}
			cache.Add(number, frame);
			order.Enqueue(number);
			return frame;
		}

		private void Advance()
		{
			if (cache.ContainsKey(position + 1)) Select(position + 1);
			else Remember(position + 1);
		}

		private bool CanPrefetch() => !disposed && prefetchUntil >= 0 && cache.Count < count
			&& (position < prefetchUntil || count <= capacity);

		private void Prefetch()
		{
			while (true)
			{
				lock (gate)
				{
					if (!CanPrefetch()) { warming = false; return; }
					try
					{
						// When the whole animation fits, fill any gaps left by a jump.
						if (position == count - 1)
						{
							if (cache.ContainsKey(0)) Select(0);
							else Remember(0);
						}
						else Advance();
					}
					catch (Exception)
					{
						// Speculative reads must not prevent displaying earlier valid frames.
						// A foreground request for the failing frame reports the error.
						warming = false;
						return;
					}
				}
			}
		}

		public void Dispose()
		{
			prefetchUntil = -1;
			lock (gate)
			{
				if (disposed) return;
				disposed = true;
				foreach (var frame in cache.Values) frame.Dispose();
				cache.Clear();
				image?.Dispose();
				stream.Dispose();
			}
		}
	}
}
