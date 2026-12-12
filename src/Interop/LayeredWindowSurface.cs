using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PalGIF.Interop
{
	// GDI+ and UpdateLayeredWindow share one premultiplied, top-down bitmap.
	internal sealed class LayeredWindowSurface : IDisposable
	{
		internal const int LayeredStyle = 0x00080000;
		private const int AlphaBlend = 2;
		private readonly IntPtr dc, bitmapHandle, previousBitmap;
		private readonly Bitmap bitmap;
		internal Graphics Graphics { get; }

		internal LayeredWindowSurface(Size size)
		{
			var header = new BitmapInfoHeader {
				Size = Marshal.SizeOf(typeof(BitmapInfoHeader)),
				Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
			};
			try
			{
				dc = CreateCompatibleDC(IntPtr.Zero);
				if (dc == IntPtr.Zero) throw new Win32Exception();
				bitmapHandle = CreateDIBSection(dc, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
				if (bitmapHandle == IntPtr.Zero) throw new Win32Exception();
				previousBitmap = SelectObject(dc, bitmapHandle);
				if (previousBitmap == IntPtr.Zero) throw new Win32Exception();
				bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
				Graphics = Graphics.FromImage(bitmap);
			}
			catch
			{
				Dispose();
				throw;
			}
		}

		internal void Present(IntPtr window, Point location)
		{
			Graphics.Flush();
			var origin = Point.Empty;
			var size = bitmap.Size;
			var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
			if (!UpdateLayeredWindow(window, IntPtr.Zero, ref location, ref size, dc, ref origin, 0, ref blend, AlphaBlend))
				throw new Win32Exception();
		}

		private bool disposed;
		public void Dispose()
		{
			if (disposed) return;
			disposed = true;
			Graphics?.Dispose();
			bitmap?.Dispose();
			if (previousBitmap != IntPtr.Zero) SelectObject(dc, previousBitmap);
			if (bitmapHandle != IntPtr.Zero) DeleteObject(bitmapHandle);
			if (dc != IntPtr.Zero) DeleteDC(dc);
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct BitmapInfoHeader
		{
			public int Size, Width, Height;
			public ushort Planes, BitCount;
			public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct BlendFunction
		{
			public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
		}

		[DllImport("gdi32.dll", SetLastError = true)]
		private static extern IntPtr CreateCompatibleDC(IntPtr dc);
		[DllImport("gdi32.dll", SetLastError = true)]
		private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage,
			out IntPtr bits, IntPtr section, uint offset);
		[DllImport("gdi32.dll", SetLastError = true)]
		private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
		[DllImport("gdi32.dll")]
		private static extern bool DeleteObject(IntPtr obj);
		[DllImport("gdi32.dll")]
		private static extern bool DeleteDC(IntPtr dc);
		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destination, ref Point location,
			ref Size size, IntPtr source, ref Point origin, int colorKey, ref BlendFunction blend, int flags);
	}
}
