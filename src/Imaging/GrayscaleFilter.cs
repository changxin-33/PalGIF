using System;
using System.Drawing;

namespace PalGIF.Imaging
{
	public class GrayscaleFilter : IImageFilter
	{
		public GrayscaleFilter()
		{
		}

		public void Apply(ref Bitmap image)
		{
			byte[] array = new byte[image.Width * image.Height * 3];
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(image, array);
			pixelBuffer.ReadPixels();
			for (int i = 0; i < array.Length; i += 3)
			{
				array[i] = array[i + 1];
				array[i + 2] = array[i];
			}
			pixelBuffer.WritePixels();
		}
	}
}
