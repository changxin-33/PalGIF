using System;
using System.Drawing;

namespace PalGIF.Imaging
{
	public class SobelEdgeFilter : IImageFilter
	{
		public SobelEdgeFilter()
		{
		}

		public void Apply(ref Bitmap image)
		{
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(image);
			pixelBuffer.ReadPixels();
			BitmapPixelBuffer picPlay2 = new BitmapPixelBuffer(image);
			for (int i = 1; i < picPlay2.Width - 1; i++)
			{
				for (int j = 1; j < picPlay2.Height - 1; j++)
				{
					int num = (int)(-(int)pixelBuffer.GetPixelG(i - 1, j - 1) - pixelBuffer.GetPixelG(i - 1, j) * 2 - pixelBuffer.GetPixelG(i - 1, j + 1) + pixelBuffer.GetPixelG(i + 1, j - 1) + pixelBuffer.GetPixelG(i + 1, j) * 2 + pixelBuffer.GetPixelG(i + 1, j + 1));
					int num2 = (int)(-(int)pixelBuffer.GetPixelG(i - 1, j - 1) - pixelBuffer.GetPixelG(i, j - 1) * 2 - pixelBuffer.GetPixelG(i + 1, j - 1) + pixelBuffer.GetPixelG(i - 1, j + 1) + pixelBuffer.GetPixelG(i, j + 1) * 2 + pixelBuffer.GetPixelG(i + 1, j + 1));
					int num3 = (int)Math.Sqrt((double)(num * num + num2 * num2));
					num3 = ((num3 > 255) ? 255 : num3);
					picPlay2.SetPixel(i, j, (byte)num3, (byte)num3, (byte)num3);
				}
			}
			picPlay2.WritePixels();
		}
	}
}
