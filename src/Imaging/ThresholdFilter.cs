using System;
using System.Drawing;

namespace PalGIF.Imaging
{
	public class ThresholdFilter : IImageFilter
	{
		public ThresholdFilter(byte t)
		{
			this.threshold = t;
		}

		public void Apply(ref Bitmap image)
		{
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(image);
			pixelBuffer.ReadPixels();
			for (int i = 0; i < pixelBuffer.Pixels.Length; i += 3)
			{
				if (pixelBuffer.Pixels[i + 1] < this.threshold)
				{
					pixelBuffer.Pixels[i] = 0;
					pixelBuffer.Pixels[i + 1] = 0;
					pixelBuffer.Pixels[i + 2] = 0;
				}
				else
				{
					pixelBuffer.Pixels[i] = byte.MaxValue;
					pixelBuffer.Pixels[i + 1] = byte.MaxValue;
					pixelBuffer.Pixels[i + 2] = byte.MaxValue;
				}
			}
			pixelBuffer.WritePixels();
		}

		public void Apply(ref Bitmap image, byte r, byte g, byte b)
		{
			byte[] array = new byte[image.Width * image.Height * 3];
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(image, array);
			pixelBuffer.ReadPixels();
			for (int i = 0; i < array.Length; i += 3)
			{
				if (array[i + 1] < this.threshold)
				{
					array[i] = b;
					array[i + 1] = g;
					array[i + 2] = r;
				}
			}
			pixelBuffer.WritePixels();
		}

		public byte GetTh(Bitmap image)
		{
			byte b = this.threshold;
			byte b2 = 0;
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(image);
			pixelBuffer.ReadPixels();
			while (b != b2)
			{
				b2 = b;
				int num = 0;
				int num2 = 0;
				int num3 = 0;
				int num4 = 0;
				for (int i = 1; i < pixelBuffer.Pixels.Length; i += 3)
				{
					if (pixelBuffer.Pixels[i] < b)
					{
						num++;
						num3 += (int)pixelBuffer.Pixels[i];
					}
					else
					{
						num2++;
						num4 += (int)pixelBuffer.Pixels[i];
					}
				}
				if (num == 0)
				{
					num = 1;
				}
				if (num2 == 0)
				{
					num2 = 1;
				}
				num3 /= num;
				num4 /= num2;
				b = (byte)((num3 + num4) / 2);
			}
			return b;
		}

		public byte threshold;
	}
}
