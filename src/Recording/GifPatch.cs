using System;
using System.Collections.Generic;
using System.Drawing;
using KGySoft.Drawing.Imaging;

namespace PalGIF.Recording
{
	internal static class GifPatch
	{
		internal static bool Similar(int a, int b, int tolerance)
		{
			return Math.Abs((a & 255) - (b & 255)) <= tolerance
				&& Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerance
				&& Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerance;
		}

		// Align patches to the screen grid so static detail is stable between samples.
		// High-contrast blocks (for example, text or cursor edges) keep their pixels.
		internal static void SimplifyBlocks(int[] pixels, Rectangle region, int width, int tolerance)
		{
			int firstX = (width - region.Left % width) % width;
			for (int y = region.Top % 2; y + 1 < region.Height; y += 2)
			{
				for (int x = firstX; x + width <= region.Width; x += width)
				{
					int pos = y * region.Width + x;
					int anchor = pixels[pos];
					int red = 0, green = 0, blue = 0;
					int count = 0;
					int secondColor = -1;
					bool varied = false;
					for (int i = 0; i < 2 * width; i++)
					{
						int rgb = pixels[pos + (i < width ? i : region.Width + i - width)] & 0xffffff;
						if (!Similar(rgb, anchor, tolerance)) break;
						if (rgb != (anchor & 0xffffff))
						{
							if (secondColor < 0) secondColor = rgb;
							else if (rgb != secondColor) varied = true;
						}
						red += (rgb >> 16) & 255;
						green += (rgb >> 8) & 255;
						blue += rgb & 255;
						count++;
					}
					if (count != 2 * width || !varied) continue;
					int average = unchecked((int)0xff000000) | (red / count << 16) | (green / count << 8) | (blue / count);
					for (int i = 0; i < width; i++)
						pixels[pos + i] = pixels[pos + region.Width + i] = average;
				}
			}
		}

		// Index only colors that actually occur, including transparent as a distinct entry.
		internal static IReadableBitmapData TryIndex(int[] pixels, Size size, int limit, ref byte[] indices)
		{
			int length = size.Width * size.Height;
			if (indices.Length < length) indices = new byte[length];
			var lookup = new Dictionary<int, byte>(limit);
			var colors = new List<Color32>(limit);
			for (int i = 0; i < length; i++)
			{
				int rgb = pixels[i];
				if (i > 0 && rgb == pixels[i - 1])
				{
					indices[i] = indices[i - 1];
					continue;
				}
				if (!lookup.TryGetValue(rgb, out byte index))
				{
					if (colors.Count == limit) return null;
					index = (byte)colors.Count;
					lookup.Add(rgb, index);
					colors.Add(Color32.FromArgb(rgb));
				}
				indices[i] = index;
			}
			return CreateIndexed(indices, size, colors);
		}

		private static IReadableBitmapData CreateIndexed(byte[] indices, Size size, List<Color32> colors)
		{
			// Some decoders interpret an identity grayscale table as luminance and then
			// ignore later local palettes. Keep those colors, with explicit non-identity indices.
			if (colors.Count > 1 && IsGrayRamp(colors))
			{
				byte last = (byte)(colors.Count - 1);
				var first = colors[0];
				colors[0] = colors[last];
				colors[last] = first;
				for (int i = 0; i < size.Width * size.Height; i++)
				{
					if (indices[i] == 0) indices[i] = last;
					else if (indices[i] == last) indices[i] = 0;
				}
			}
			return BitmapDataFactory.CreateBitmapData(indices, size, size.Width,
				KnownPixelFormat.Format8bppIndexed, new Palette(colors));
		}

		private static bool IsGrayRamp(List<Color32> colors)
		{
			for (int i = 0; i < colors.Count; i++)
			{
				var color = colors[i];
				if (color.A != 255 || color.R != i || color.G != i || color.B != i) return false;
			}
			return true;
		}

		internal static IReadableBitmapData Quantize(int[] pixels, Size size, int limit, byte[] indices)
		{
			using (var source = BitmapDataFactory.CreateBitmapData(pixels, size, size.Width * 4, KnownPixelFormat.Format32bppArgb))
			using (var indexed = source.Clone(KnownPixelFormat.Format8bppIndexed, OptimizedPaletteQuantizer.Wu(limit)))
			{
				// Map palette entries once instead of hashing every quantized pixel again.
				var remap = new int[256];
				var colors = new List<Color32>(limit);
				int pos = 0;
				for (int y = 0; y < size.Height; y++)
				{
					var row = indexed[y];
					for (int x = 0; x < size.Width; x++, pos++)
					{
						int entry = row.GetColorIndex(x);
						if (remap[entry] == 0)
						{
							colors.Add(indexed.Palette[entry]);
							remap[entry] = colors.Count;
						}
						byte index = (byte)(remap[entry] - 1);
						indices[pos] = index;
						pixels[pos] = colors[index].ToArgb();
					}
				}
				return CreateIndexed(indices, size, colors);
			}
		}
	}
}
