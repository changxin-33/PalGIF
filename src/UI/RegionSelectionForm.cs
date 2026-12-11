using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using PalGIF.Properties;

using PalGIF.Imaging;
using PalGIF.Interop;

namespace PalGIF.UI
{
	public partial class RegionSelectionForm : Form
	{
		private readonly Rectangle screenBounds;

		private Rectangle LocalSelection => Rectangle.Intersect(
			new Rectangle(Point.Empty, this.screenBounds.Size),
			Rectangle.FromLTRB(Math.Min(this.p1.X, this.p2.X), Math.Min(this.p1.Y, this.p2.Y),
				Math.Max(this.p1.X, this.p2.X), Math.Max(this.p1.Y, this.p2.Y)));

		public Rectangle CaptureRegion
		{
			get
			{
				Rectangle selection = this.LocalSelection;
				if (selection.Width == 0 || selection.Height == 0)
					return this.screenBounds;
				selection.Offset(this.screenBounds.Location);
				return selection;
			}
		}

		public RegionSelectionForm() : this(Screen.FromPoint(Cursor.Position).Bounds)
		{
		}

		internal RegionSelectionForm(Rectangle screenBounds)
		{
			this.InitializeComponent();
			this.screenBounds = screenBounds;
			this.Bounds = screenBounds;
			this.screenImage = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format24bppRgb);
			using (Graphics graphics = Graphics.FromImage(this.screenImage))
			{
				graphics.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size);
			}

			var background = (Bitmap)this.screenImage.Clone();
			using (Graphics graphics = Graphics.FromImage(background))
			{
				graphics.DrawImage(Resources.SelectionOverlay, new Rectangle(Point.Empty, screenBounds.Size), 0, 0, 8, 8, GraphicsUnit.Pixel);
			}
			this.BackgroundImage = background;
		}

		private void SelectionKeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Escape)
				this.DialogResult = DialogResult.Cancel;
		}

		private Point SnappedPoint(Point location)
		{
			this.FindNearbyEdges(location, ref this.tmpX, ref this.tmpY);
			// Rectangle.Right and Bottom are exclusive. Let the last pixel reach those edges.
			int x = location.X >= this.screenImage.Width - 1 ? this.screenImage.Width : location.X;
			int y = location.Y >= this.screenImage.Height - 1 ? this.screenImage.Height : location.Y;
			return new Point(this.tmpX >= 0 ? this.tmpX : x, this.tmpY >= 0 ? this.tmpY : y);
		}

		private void SelectionMouseDown(object sender, MouseEventArgs e)
		{
			if (e.Button != MouseButtons.Left)
			{
				if (e.Button == MouseButtons.Right && !this.mouseDown)
				{
					// Keep the shortcut for selecting the window highlighted by the hover preview.
					this.windowDetectionTimer.Stop();
					this.DialogResult = DialogResult.OK;
				}
				return;
			}
			this.windowDetectionTimer.Stop();
			this.mouseDown = true;
			this.p1 = this.p2 = this.SnappedPoint(e.Location);
			this.Invalidate();
		}

		private void SelectionMouseMove(object sender, MouseEventArgs e)
		{
			Point snapped = this.SnappedPoint(e.Location);
			if (this.mouseDown)
				this.p2 = snapped;
			this.Invalidate();
		}

		private void SelectionMouseUp(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left && this.mouseDown)
			{
				this.p2 = this.SnappedPoint(e.Location);
				this.mouseDown = false;
				Rectangle selection = this.LocalSelection;
				if (selection.Width > 0 && selection.Height > 0)
				{
					this.DialogResult = DialogResult.OK;
					return;
				}
				this.windowDetectionTimer.Start();
				this.Invalidate();
			}
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			Rectangle selection = this.LocalSelection;
			if (selection.Width > 0 && selection.Height > 0)
			{
				e.Graphics.DrawImage(this.screenImage, selection, selection, GraphicsUnit.Pixel);
				e.Graphics.DrawRectangle(Pens.Red, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
			}
			if (this.tmpX >= 0)
				e.Graphics.DrawLine(Pens.Red, this.tmpX, 0, this.tmpX, this.ClientSize.Height);
			if (this.tmpY >= 0)
				e.Graphics.DrawLine(Pens.Red, 0, this.tmpY, this.ClientSize.Width, this.tmpY);
			if (this.mouseDown)
			{
				string dimensions = $"{selection.Width} × {selection.Height} px";
				Size label = TextRenderer.MeasureText(e.Graphics, dimensions, this.Font) + new Size(8, 6);
				int x = this.p2.X + 12;
				int y = this.p2.Y + 12;
				if (x + label.Width > this.ClientSize.Width) x = this.p2.X - label.Width - 12;
				if (y + label.Height > this.ClientSize.Height) y = this.p2.Y - label.Height - 12;
				var bounds = new Rectangle(Math.Max(0, Math.Min(this.ClientSize.Width - label.Width, x)),
					Math.Max(0, Math.Min(this.ClientSize.Height - label.Height, y)), label.Width, label.Height);
				e.Graphics.FillRectangle(Brushes.Black, bounds);
				TextRenderer.DrawText(e.Graphics, dimensions, this.Font, bounds, Color.White,
					TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			}
			else
			{
				const string instructions = "按住左键拖选，松开应用区域\r\n按 Esc 取消";
				using (var font = new Font("宋体", 24f))
				{
					e.Graphics.DrawString(instructions, font, Brushes.Black, 12f, 12f);
					e.Graphics.DrawString(instructions, font, Brushes.White, 10f, 10f);
				}
			}
		}

		private void HighlightWindowUnderCursor()
		{
			base.Enabled = false;
			NativeMethods.LPPOINT pt = default(NativeMethods.LPPOINT);
			pt.X = Control.MousePosition.X;
			pt.Y = Control.MousePosition.Y;
			IntPtr intPtr = NativeMethods.ChildWindowFromPointEx(NativeMethods.GetDesktopWindow(), pt, 3U);
			if (intPtr != IntPtr.Zero)
			{
				IntPtr intPtr2 = intPtr;
				for (;;)
				{
					NativeMethods.ScreenToClient(intPtr2, ref pt);
					intPtr2 = NativeMethods.ChildWindowFromPointEx(intPtr2, pt, 0U);
					if (intPtr2 == IntPtr.Zero || intPtr2 == intPtr)
					{
						break;
					}
					intPtr = intPtr2;
					pt.X = Control.MousePosition.X;
					pt.Y = Control.MousePosition.Y;
				}
				NativeMethods.LPRECT lprect = default(NativeMethods.LPRECT);
				if (NativeMethods.GetWindowRect(intPtr, out lprect))
				{
					this.p1 = new Point(lprect.Left - this.screenBounds.X, lprect.Top - this.screenBounds.Y);
					this.p2 = new Point(lprect.Right - this.screenBounds.X, lprect.Bottom - this.screenBounds.Y);
					this.Invalidate();
				}
			}
			base.Enabled = true;
		}

		private void WindowDetectionTimerTick(object sender, EventArgs e)
		{
			if (!this.mouseDown)
			{
				this.HighlightWindowUnderCursor();
			}
		}

		private void FindNearbyEdges(Point MousePoint, ref int X, ref int Y)
		{
			X = -1;
			Y = -1;
			int num = 60;
			int num2 = 60;
			int num3 = 25;
			Point empty = Point.Empty;
			if (MousePoint.X - num / 2 < 0)
			{
				empty.X = 0;
			}
			else if (MousePoint.X + num / 2 > this.screenImage.Width - 1)
			{
				empty.X = this.screenImage.Width - num;
			}
			else
			{
				empty.X = MousePoint.X - num / 2;
			}
			if (MousePoint.Y - num2 / 2 < 0)
			{
				empty.Y = 0;
			}
			else if (MousePoint.Y + num2 / 2 > this.screenImage.Height - 1)
			{
				empty.Y = this.screenImage.Height - num2;
			}
			else
			{
				empty.Y = MousePoint.Y - num2 / 2;
			}
			Bitmap bmp = this.screenImage.Clone(new Rectangle(empty, new Size(num, num2)), PixelFormat.Format24bppRgb);
			BitmapPixelBuffer pixelBuffer = new BitmapPixelBuffer(bmp);
			GrayscaleFilter grayscaleFilter = new GrayscaleFilter();
			grayscaleFilter.Apply(ref bmp);
			SobelEdgeFilter sobelEdgeFilter = new SobelEdgeFilter();
			sobelEdgeFilter.Apply(ref bmp);
			ThresholdFilter thresholdFilter = new ThresholdFilter(100);
			thresholdFilter.Apply(ref bmp);
			pixelBuffer.ReadPixels();
			bmp.Dispose();
			int[] array = new int[pixelBuffer.Width];
			int[] array2 = new int[pixelBuffer.Height];
			for (int i = 0; i < pixelBuffer.Pixels.Length; i += 3)
			{
				array[i % (pixelBuffer.Width * 3) / 3] += (int)pixelBuffer.Pixels[i];
				array2[i / (pixelBuffer.Width * 3)] += (int)pixelBuffer.Pixels[i];
			}
			for (int j = 0; j < array.Length; j++)
			{
				array[j] /= num2;
			}
			for (int k = 0; k < array2.Length; k++)
			{
				array2[k] /= num;
			}
			int num4 = 100;
			for (int l = 0; l < num3; l++)
			{
				if (array[num / 2 + l] > num4)
				{
					X = empty.X + num / 2 + l;
					break;
				}
				if (array[num / 2 - l] > num4)
				{
					X = empty.X + num / 2 - l;
					break;
				}
			}
			for (int m = 0; m < num3; m++)
			{
				if (array2[num2 / 2 + m] > num4)
				{
					Y = empty.Y + num2 / 2 + m;
					break;
				}
				if (array2[num2 / 2 - m] > num4)
				{
					Y = empty.Y + num2 / 2 - m;
					break;
				}
			}
			if (MousePoint.X - num / 2 < 0)
			{
				X = -1;
			}
			else if (MousePoint.X + num / 2 > this.screenImage.Width - 1)
			{
				X = -1;
			}
			if (MousePoint.Y - num2 / 2 < 0)
			{
				Y = -1;
				return;
			}
			if (MousePoint.Y + num2 / 2 > this.screenImage.Height - 1)
			{
				Y = -1;
			}
		}

		private Point p1;

		private Point p2;

		private bool mouseDown;

		private readonly Bitmap screenImage;

		private int tmpX = -1;

		private int tmpY = -1;

		public struct win32Rect
		{
			public int Left;

			public int Top;

			public int Right;

			public int Bottom;
		}
	}
}
