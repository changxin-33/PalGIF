using System;
using System.Drawing;
using System.Threading;

namespace PalGIF.Media
{
	internal interface IFramePreview : IDisposable
	{
		Bitmap Preview(long ticks, CancellationToken token);
	}
}
