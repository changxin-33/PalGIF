using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PalGIF.Imaging
{
	public class BitmapPixelBuffer
	{
		public int Width
		{
			get
			{
				return this.PicWidth;
			}
		}

		public int Height
		{
			get
			{
				return this.PicHeight;
			}
		}

		public BitmapPixelBuffer(Bitmap bmp, byte[] array)
		{
			this.Pic = bmp;
			this.Pixels = array;
			this.PicWidth = this.Pic.Width;
		}

		public BitmapPixelBuffer(Bitmap bmp)
		{
			this.Pic = bmp;
			this.rect = new Rectangle(0, 0, this.Pic.Width, this.Pic.Height);
			this.picData = this.Pic.LockBits(this.rect, ImageLockMode.ReadWrite, this.Pic.PixelFormat);
			this.Pixels = new byte[this.picData.Stride * this.picData.Height];
			this.PicWidth = this.Pic.Width;
			this.PicHeight = this.Pic.Height;
			this.Pic.UnlockBits(this.picData);
		}

		public void ReadPixels()
		{
			this.rect = new Rectangle(0, 0, this.Pic.Width, this.Pic.Height);
			this.picData = this.Pic.LockBits(this.rect, ImageLockMode.ReadWrite, this.Pic.PixelFormat);
			this.ptr = this.picData.Scan0;
			Marshal.Copy(this.ptr, this.Pixels, 0, this.picData.Stride * this.Pic.Height);
			this.Pic.UnlockBits(this.picData);
		}

		public void WritePixels()
		{
			this.rect = new Rectangle(0, 0, this.Pic.Width, this.Pic.Height);
			this.picData = this.Pic.LockBits(this.rect, ImageLockMode.ReadWrite, this.Pic.PixelFormat);
			this.ptr = this.picData.Scan0;
			Marshal.Copy(this.Pixels, 0, this.ptr, this.picData.Stride * this.Pic.Height);
			this.Pic.UnlockBits(this.picData);
		}

		public void SetPixelB(int x, int y, byte color)
		{
			this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x] = color;
		}

		public void SetPixelG(int x, int y, byte color)
		{
			this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x + 1] = color;
		}

		public void SetPixelR(int x, int y, byte color)
		{
			this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x + 2] = color;
		}

		public void SetPixel(int x, int y, byte R, byte G, byte B)
		{
			if (this.picData.Stride / this.PicWidth == 3)
			{
				int num = this.picData.Stride * y + 3 * x;
				this.Pixels[num + 2] = R;
				this.Pixels[num + 1] = G;
				this.Pixels[num] = B;
				return;
			}
			if (this.picData.Stride / this.PicWidth == 1)
			{
				this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x] = B;
			}
		}

		public byte GetPixelB(int x, int y)
		{
			return this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x];
		}

		public byte GetPixelG(int x, int y)
		{
			return this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x + 1];
		}

		public byte GetPixelR(int x, int y)
		{
			return this.Pixels[this.picData.Stride * y + this.picData.Stride / this.PicWidth * x + 2];
		}

		public byte GetPixelGray(int x, int y)
		{
			int num = this.picData.Stride * y + this.picData.Stride / this.PicWidth * x;
			return (byte)((this.Pixels[num] + this.Pixels[num + 1] + this.Pixels[num + 2]) / 3);
		}

		public void DrawHLine(int Y, byte R, byte G, byte B)
		{
			for (int i = 0; i < this.Pic.Width; i++)
			{
				this.SetPixelR(i, Y, R);
				this.SetPixelG(i, Y, G);
				this.SetPixelB(i, Y, B);
			}
		}

		public void DrawVLine(int X, byte R, byte G, byte B)
		{
			for (int i = 0; i < this.Pic.Height; i++)
			{
				this.SetPixelR(X, i, R);
				this.SetPixelG(X, i, G);
				this.SetPixelB(X, i, B);
			}
		}

		public void DrawLineX(int X1, int Y1, int X2, int Y2, byte R, byte G, byte B)
		{
			if (X2 < X1)
			{
				int num = X2;
				X2 = X1;
				X1 = num;
				num = Y2;
				Y2 = Y1;
				Y1 = num;
			}
			for (int i = X1; i < X2; i++)
			{
				int y = Y1 + (i - X1) * (Y2 - Y1) / (X2 - X1);
				this.SetPixel(i, y, R, G, B);
			}
		}

		public void DrawLineY(int X1, int Y1, int X2, int Y2, byte R, byte G, byte B)
		{
			if (Y2 < Y1)
			{
				int num = X2;
				X2 = X1;
				X1 = num;
				num = Y2;
				Y2 = Y1;
				Y1 = num;
			}
			for (int i = Y1; i < Y2; i++)
			{
				int x = X1 + (i - Y1) * (X2 - X1) / (Y2 - Y1);
				this.SetPixel(x, i, R, G, B);
			}
		}

		public void DrawLine(int X1, int Y1, int X2, int Y2, byte R, byte G, byte B)
		{
			if (Math.Abs(Y2 - Y1) > Math.Abs(X2 - X1))
			{
				this.DrawLineY(X1, Y1, X2, Y2, R, G, B);
				return;
			}
			this.DrawLineX(X1, Y1, X2, Y2, R, G, B);
		}

		public Bitmap Pic;

		public byte[] Pixels;

		private int PicWidth;

		private int PicHeight;

		private Rectangle rect;

		private IntPtr ptr;

		private BitmapData picData;
	}
}
