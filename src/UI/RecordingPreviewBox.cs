using System;
using System.Windows.Forms;

namespace PalGIF.UI
{
	internal class RecordingPreviewBox : PictureBox
	{
		public override bool AllowDrop { get; set; }

		public RecordingPreviewBox()
		{
		}
	}
}
