using System;
using System.Drawing;

namespace PalGIF.Imaging
{
	internal interface IImageFilter
	{
		void Apply(ref Bitmap image);
	}
}
