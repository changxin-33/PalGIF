using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using KGySoft.Drawing.Imaging;

namespace PalGIF.Recording
{
	internal sealed class GifRecording
	{
		private readonly Rectangle canvas;
		private int[] previousPixels;
		private int[] currentPixels;
		private readonly int colorLimit;
		private readonly int temporalTolerance;
		private readonly int[] displayed;
		private int[] acceptedSource;
		private int[] patchPixels = Array.Empty<int>();
		private byte[] indices = Array.Empty<byte>(), alternativeIndices = Array.Empty<byte>();
		private bool[] holes = Array.Empty<bool>();
		private long frameStart; // GIF time, in hundredths of a second from the start.
		private readonly Stream output;
		public GifAnimation Gif { get; }

		public GifRecording(Size size, int colorLimit = 256) : this(size, colorLimit, null) { }

		internal GifRecording(Size size, int colorLimit, Stream output)
		{
			this.output = output;
			if (colorLimit < 2 || colorLimit > 256) throw new ArgumentOutOfRangeException(nameof(colorLimit));
			this.colorLimit = colorLimit;
			temporalTolerance = colorLimit <= 32 ? 16 : colorLimit <= 64 ? 10 : colorLimit <= 128 ? 6 : 0;
			this.canvas = new Rectangle(Point.Empty, size);
			this.Gif = new GifAnimation(checked((ushort)size.Width), checked((ushort)size.Height));
			this.currentPixels = new int[checked(size.Width * size.Height)];
			this.previousPixels = new int[this.currentPixels.Length];
			displayed = new int[this.currentPixels.Length];
		}

		public void AddSample(Bitmap sample, long elapsedMilliseconds)
		{
			BitmapData data = sample.LockBits(this.canvas, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
			try
			{
				if (data.Stride == canvas.Width * sizeof(int))
					Marshal.Copy(data.Scan0, currentPixels, 0, currentPixels.Length);
				else
					for (int y = 0; y < canvas.Height; y++)
						Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), currentPixels, y * canvas.Width, canvas.Width);
			}
			finally
			{
				sample.UnlockBits(data);
			}

			Rectangle changes = Gif.ImageCount == 0 ? canvas : FindChanges();
			if (changes.IsEmpty) return;
			EncodeRegion(changes, elapsedMilliseconds);

			int[] spare = this.previousPixels;
			this.previousPixels = this.currentPixels;
			this.currentPixels = spare;
		}

		private void EncodeRegion(Rectangle region, long elapsedMilliseconds)
		{
			bool first = Gif.ImageCount == 0;
			bool hasHoles = CopyRawChanges(region, first);
			// Prefer exact colors for any update that fits the selected palette, even
			// when it is a small overlay on top of a previously quantized image.
			var indexed = GifPatch.TryIndex(patchPixels, region.Size, colorLimit, ref indices);
			if (indexed == null && hasHoles)
			{
				FillBackground(region);
				indexed = GifPatch.TryIndex(patchPixels, region.Size, colorLimit, ref indices);
				if (indexed != null) hasHoles = false;
				else RestoreHoles(region.Width * region.Height);
			}
			bool needsQuantization = indexed == null;
			if (needsQuantization)
			{
				if (temporalTolerance > 0)
				{
					region = PrepareReducedPatch(region, first, out hasHoles);
					if (region.IsEmpty) return;
					indexed = GifPatch.TryIndex(patchPixels, region.Size, colorLimit, ref indices);
				}
				if (indexed == null)
					indexed = GifPatch.Quantize(patchPixels, region.Size, colorLimit, indices);
			}
			else if (acceptedSource != null)
			{
				for (int y = region.Top; y < region.Bottom; y++)
					for (int x = region.Left; x < region.Right; x++)
					{
						int pos = y * canvas.Width + x;
						if (!SamePixel(pos)) acceptedSource[pos] = currentPixels[pos];
					}
			}

			using (indexed)
			{
				if (!first) WriteFrame(elapsedMilliseconds, false);
				WritePatch(region, indexed, hasHoles, needsQuantization && temporalTolerance > 0);
			}
			for (int y = 0; y < region.Height; y++)
				Array.Copy(patchPixels, y * region.Width, displayed, (region.Y + y) * canvas.Width + region.X, region.Width);
		}

		private bool CopyRawChanges(Rectangle region, bool first)
		{
			int length = region.Width * region.Height;
			if (patchPixels.Length < length) patchPixels = new int[length];
			bool hasHoles = false;
			int i = 0;
			for (int y = region.Top; y < region.Bottom; y++)
			{
				int pos = y * canvas.Width + region.Left;
				for (int x = 0; x < region.Width; x++, pos++, i++)
				{
					bool unchanged = !first && SamePixel(pos);
					patchPixels[i] = unchanged ? 0 : currentPixels[pos] | unchecked((int)0xff000000);
					hasHoles |= unchanged;
				}
			}
			return hasHoles;
		}

		private Rectangle PrepareReducedPatch(Rectangle region, bool first, out bool hasHoles)
		{
			if (acceptedSource == null) acceptedSource = (int[])previousPixels.Clone();
			for (int y = 0; y < region.Height; y++)
				Array.Copy(currentPixels, (region.Y + y) * canvas.Width + region.X, patchPixels, y * region.Width, region.Width);
			if (colorLimit <= 64)
				GifPatch.SimplifyBlocks(patchPixels, region, colorLimit <= 32 ? 4 : 2,
					colorLimit <= 32 ? 48 : 28);
			return KeepVisibleChanges(region, first, out hasHoles);
		}

		private void WritePatch(Rectangle region, IReadableBitmapData indexed, bool hasHoles, bool allowRuns)
		{
			IReadableBitmapData alternative = null;
			if (hasHoles)
			{
				FillBackground(region);
				alternative = GifPatch.TryIndex(patchPixels, region.Size, colorLimit, ref alternativeIndices);
			}
			bool tryRuns = allowRuns && hasHoles && alternative == null;
			if (tryRuns && ExtendRuns(region))
				alternative = GifPatch.TryIndex(patchPixels, region.Size, colorLimit, ref alternativeIndices);
			using (alternative)
			{
				bool used = Gif.AddScreenRegion(indexed, alternative, region.Location);
				if (tryRuns)
				{
					int index = 0;
					for (int y = region.Top; y < region.Bottom; y++)
						for (int x = region.Left; x < region.Right; x++, index++)
							if (holes[index] && (!used || patchPixels[index] == 0))
								patchPixels[index] = displayed[y * canvas.Width + x];
				}
			}
		}

		// Anchor to the source color last accepted for each pixel. Palette rounding
		// and tiny sequential changes should not repeatedly trigger the same update.
		private Rectangle KeepVisibleChanges(Rectangle region, bool first, out bool hasHoles)
		{
			int left = region.Width, right = -1, top = region.Height, bottom = -1, visible = 0;
			for (int y = 0; y < region.Height; y++)
			{
				int row = y * region.Width;
				int screen = (region.Top + y) * canvas.Width + region.Left;
				for (int x = 0; x < region.Width; x++)
				{
					int color = patchPixels[row + x] | unchecked((int)0xff000000);
					int pos = screen + x;
					if (!first && (SamePixel(pos) || GifPatch.Similar(color, acceptedSource[pos], temporalTolerance)))
					{
						patchPixels[row + x] = 0;
						continue;
					}
					acceptedSource[pos] = color;
					patchPixels[row + x] = color;
					left = Math.Min(left, x);
					right = Math.Max(right, x);
					top = Math.Min(top, y);
					bottom = y;
					visible++;
				}
			}
			if (visible == 0) { hasHoles = false; return Rectangle.Empty; }
			int width = right - left + 1, height = bottom - top + 1;
			hasHoles = visible < width * height;
			if (width != region.Width || top > 0)
				for (int y = 0; y < height; y++)
					Array.Copy(patchPixels, (top + y) * region.Width + left, patchPixels, y * width, width);
			return new Rectangle(region.Left + left, region.Top + top, width, height);
		}

		// Try extending runs of a palette color over matching background pixels before LZW.
		private bool ExtendRuns(Rectangle region)
		{
			int filled = 0;
			for (int y = 0; y < region.Height; y++)
			{
				int row = y * region.Width;
				int screen = (region.Y + y) * canvas.Width + region.X;
				int left = 0;
				for (int x = 0; x < region.Width; x++)
				{
					int i = row + x;
					if (holes[i])
					{
						if (left != 0 && GifPatch.Similar(left, displayed[screen + x], temporalTolerance)
							&& GifPatch.Similar(left, currentPixels[screen + x], temporalTolerance))
						{
							patchPixels[i] = left;
							filled++;
						}
						else patchPixels[i] = 0;
					}
					left = patchPixels[i];
				}
			}
			// A second LZW pass is worthwhile only if enough pixels were filled.
			return filled > region.Width * region.Height / 64;
		}

		private void FillBackground(Rectangle region)
		{
			int length = region.Width * region.Height;
			if (holes.Length < length) holes = new bool[length];
			int i = 0;
			for (int y = region.Top; y < region.Bottom; y++)
			{
				int pos = y * canvas.Width + region.Left;
				for (int x = 0; x < region.Width; x++, pos++, i++)
				{
					holes[i] = patchPixels[i] == 0;
					if (holes[i]) patchPixels[i] = displayed[pos];
				}
			}
		}

		private void RestoreHoles(int length)
		{
			for (int i = 0; i < length; i++)
				if (holes[i]) patchPixels[i] = 0;
		}

		public void FinishFrame(long elapsedMilliseconds) => WriteFrame(elapsedMilliseconds, true);

		private void WriteFrame(long elapsedMilliseconds, bool complete)
		{
			// Round absolute timestamps so fractional centiseconds carry across frames.
			long end = Math.Max(this.frameStart + 1, (elapsedMilliseconds + 5) / 10);
			this.Gif.SetLastScreenFrameDuration(end - this.frameStart);
			if (output != null) Gif.FlushScreenFrame(output, complete);
			this.frameStart = end;
		}

		private Rectangle FindChanges()
		{
			int left = this.canvas.Width, right = -1;
			int top = this.canvas.Height, bottom = -1;
			for (int y = 0; y < this.canvas.Height; y++)
			{
				int row = y * this.canvas.Width;
				int first = 0;
				while (first < this.canvas.Width && this.SamePixel(row + first))
					first++;
				if (first == this.canvas.Width)
					continue;

				int last = this.canvas.Width - 1;
				while (last > first && this.SamePixel(row + last))
					last--;
				left = Math.Min(left, first);
				right = Math.Max(right, last);
				top = Math.Min(top, y);
				bottom = y;
			}
			return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
		}

		private bool SamePixel(int index)
		{
			// The fourth byte in Format32bppRgb is padding.
			return ((this.previousPixels[index] ^ this.currentPixels[index]) & 0x00ffffff) == 0;
		}
	}
}
