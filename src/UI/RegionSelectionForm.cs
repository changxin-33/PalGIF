using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

using PalGIF.Imaging;
using PalGIF.Interop;

namespace PalGIF.UI
{
	public partial class RegionSelectionForm : Form
	{
		private readonly Rectangle screenBounds;
		private readonly LayeredWindowSurface overlay;

		protected override CreateParams CreateParams
		{
			get
			{
				var parameters = base.CreateParams;
				parameters.ExStyle |= LayeredWindowSurface.LayeredStyle;
				return parameters;
			}
		}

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
			SetStyle(ControlStyles.Opaque, true);
			this.screenBounds = screenBounds;
			this.Bounds = screenBounds;
			// Only edge snapping needs a snapshot. Windows composites the live desktop below us.
			this.screenImage = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format24bppRgb);
			using (Graphics graphics = Graphics.FromImage(this.screenImage))
			{
				graphics.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size);
			}

			overlay = new LayeredWindowSurface(screenBounds.Size);
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			pointer = PointToClient(MousePosition);
			crosshair = SnappedPoint(pointer);
			DrawOverlay();
			windowDetectionTimer.Start();
		}

		private void SelectionKeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Escape)
				CancelSelection();
		}

		private void CancelSelection()
		{
			windowDetectionTimer.Stop();
			mouseDown = false;
			DialogResult = DialogResult.Cancel;
		}

		private Point SnappedPoint(Point location)
		{
			FindNearbyEdges(location, out int edgeX, out int edgeY);
			// Rectangle.Right and Bottom are exclusive. Let the last pixel reach those edges.
			int x = location.X >= screenImage.Width - 1 ? screenImage.Width : Math.Max(0, location.X);
			int y = location.Y >= screenImage.Height - 1 ? screenImage.Height : Math.Max(0, location.Y);
			return new Point(edgeX >= 0 ? edgeX : x, edgeY >= 0 ? edgeY : y);
		}

		private void SelectionMouseDown(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Right)
				CancelSelection();
			if (e.Button != MouseButtons.Left) return;
			this.windowDetectionTimer.Stop();
			this.mouseDown = true;
			dragStart = pointer = e.Location;
			crosshair = SnappedPoint(pointer);
			this.p1 = this.p2 = crosshair;
			this.Invalidate();
		}

		private void SelectionMouseMove(object sender, MouseEventArgs e)
		{
			// The hint follows the actual pointer even when the crosshair snaps to an edge.
			if (pointer == e.Location) return;
			pointer = e.Location;
			Point snapped = SnappedPoint(pointer);
			if (this.mouseDown && crosshair == snapped) return;
			crosshair = snapped;
			if (this.mouseDown)
				this.p2 = crosshair;
			this.Invalidate();
		}

		private void SelectionMouseUp(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left && this.mouseDown)
			{
				pointer = e.Location;
				crosshair = SnappedPoint(pointer);
				this.p2 = crosshair;
				this.mouseDown = false;
				// A stationary click selects the window even before the first hover update.
				if (e.Location == dragStart)
					HighlightWindowUnderCursor(PointToScreen(e.Location));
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
			DrawOverlay();
		}

		private void DrawOverlay()
		{
			Graphics graphics = overlay.Graphics;
			graphics.Clear(Color.FromArgb(96, Color.Black));
			graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			Rectangle selection = this.LocalSelection;
			if (selection.Width > 0 && selection.Height > 0)
			{
				// Alpha zero would pass clicks through the selection to the underlying application.
				graphics.CompositingMode = CompositingMode.SourceCopy;
				using (var clear = new SolidBrush(Color.FromArgb(1, Color.Black)))
					graphics.FillRectangle(clear, selection);
				graphics.CompositingMode = CompositingMode.SourceOver;
				graphics.DrawRectangle(Pens.Red, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
			}
			int guideX = Math.Min(crosshair.X, ClientSize.Width - 1);
			int guideY = Math.Min(crosshair.Y, ClientSize.Height - 1);
			graphics.DrawLine(Pens.Red, guideX, 0, guideX, ClientSize.Height - 1);
			graphics.DrawLine(Pens.Red, 0, guideY, ClientSize.Width - 1, guideY);
			if (this.mouseDown)
			{
				string dimensions = $"{selection.Width} × {selection.Height} px";
				Size label = Size.Ceiling(graphics.MeasureString(dimensions, Font)) + new Size(8, 6);
				var bounds = LabelBounds(this.p2, label, 12);
				graphics.FillRectangle(Brushes.Black, bounds);
				graphics.DrawString(dimensions, Font, Brushes.White, bounds.X + 4, bounds.Y + 3);
			}
			else
			{
				DrawSelectionHint(graphics);
			}
			overlay.Present(Handle, screenBounds.Location);
		}

		private Rectangle LabelBounds(Point anchor, Size size, int gap)
		{
			int x = anchor.X + gap;
			int y = anchor.Y + gap;
			if (x + size.Width > ClientSize.Width) x = anchor.X - size.Width - gap;
			if (y + size.Height > ClientSize.Height) y = anchor.Y - size.Height - gap;
			return new Rectangle(Math.Max(0, Math.Min(ClientSize.Width - size.Width, x)),
				Math.Max(0, Math.Min(ClientSize.Height - size.Height, y)), size.Width, size.Height);
		}

		private void DrawSelectionHint(Graphics graphics)
		{
			var state = graphics.Save();
			float scale = DeviceDpi / 96f;
			// Reserve two pixels around the rounded border and three more below for the shadow.
			var size = Size.Ceiling(new SizeF(244 * scale, 53 * scale));
			var bounds = LabelBounds(pointer, size, (int)Math.Ceiling(16 * scale));
			graphics.TranslateTransform(bounds.X, bounds.Y);
			graphics.ScaleTransform(scale, scale);
			graphics.TranslateTransform(2, 2);
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			using (var panel = new GraphicsPath())
			using (var shadow = new SolidBrush(Color.FromArgb(64, 8, 25, 50)))
			using (var background = new SolidBrush(Color.FromArgb(241, 249, 255)))
			using (var border = new Pen(Color.FromArgb(36, 118, 199), 1.5f))
			using (var divider = new Pen(Color.FromArgb(161, 193, 221)))
			using (var text = new SolidBrush(Color.FromArgb(16, 43, 72)))
			using (var font = new Font("Microsoft YaHei UI", 16, FontStyle.Bold, GraphicsUnit.Pixel))
			using (var format = new StringFormat { LineAlignment = StringAlignment.Center })
			{
				panel.AddArc(0, 0, 20, 20, 180, 90);
				panel.AddArc(220, 0, 20, 20, 270, 90);
				panel.AddArc(220, 26, 20, 20, 0, 90);
				panel.AddArc(0, 26, 20, 20, 90, 90);
				panel.CloseFigure();
				graphics.TranslateTransform(0, 3);
				graphics.FillPath(shadow, panel);
				graphics.TranslateTransform(0, -3);
				graphics.FillPath(background, panel);
				graphics.DrawPath(border, panel);
				graphics.DrawLine(divider, 120, 12, 120, 34);
				DrawMouseIcon(graphics, 15, false);
				DrawMouseIcon(graphics, 135, true);
				graphics.DrawString("左键拖选", font, text, new RectangleF(40, 0, 78, 46), format);
				graphics.DrawString("右键取消", font, text, new RectangleF(160, 0, 78, 46), format);
			}
			graphics.Restore(state);
		}

		private static void DrawMouseIcon(Graphics graphics, int x, bool right)
		{
			using (var mouse = new GraphicsPath())
			using (var outline = new Pen(Color.FromArgb(16, 43, 72), 1.5f))
			using (var button = new SolidBrush(Color.FromArgb(0, 125, 232)))
			{
				mouse.AddArc(x, 11, 16, 16, 180, 180);
				mouse.AddArc(x, 19, 16, 16, 0, 180);
				mouse.CloseFigure();
				var state = graphics.Save();
				graphics.SetClip(mouse, CombineMode.Intersect);
				graphics.FillRectangle(button, right ? x + 9 : x, 11, 7, 10);
				graphics.Restore(state);
				graphics.DrawPath(outline, mouse);
			}
		}

		private void HighlightWindowUnderCursor(Point cursor)
		{
			IntPtr window = NativeMethods.WindowUnderOverlay(Handle, cursor);
			if (window == IntPtr.Zero) return;
			while (true)
			{
				var point = new NativeMethods.LPPOINT { X = cursor.X, Y = cursor.Y };
				if (!NativeMethods.ScreenToClient(window, ref point)) break;
				IntPtr child = NativeMethods.ChildWindowFromPointEx(window, point, NativeMethods.CWP_SKIPINVISIBL);
				if (child == IntPtr.Zero || child == window) break;
				window = child;
			}
			if (!NativeMethods.GetWindowRect(window, out NativeMethods.LPRECT rect)) return;
			var start = new Point(rect.Left - screenBounds.X, rect.Top - screenBounds.Y);
			var end = new Point(rect.Right - screenBounds.X, rect.Bottom - screenBounds.Y);
			if (p1 == start && p2 == end) return;
			p1 = start;
			p2 = end;
			Invalidate();
		}

		private void WindowDetectionTimerTick(object sender, EventArgs e)
		{
			if (!this.mouseDown)
			{
				this.HighlightWindowUnderCursor(MousePosition);
			}
		}

		private void FindNearbyEdges(Point MousePoint, out int X, out int Y)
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

		private Point dragStart;

		private readonly Bitmap screenImage;

		private Point pointer;

		private Point crosshair;

		public struct win32Rect
		{
			public int Left;

			public int Top;

			public int Right;

			public int Bottom;
		}
	}
}
