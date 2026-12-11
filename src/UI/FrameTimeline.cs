using System;
using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	internal sealed class FrameTimeline : Control
	{
		private enum DragTarget { Playhead, Start, End }
		private long[] boundaries = Array.Empty<long>();
		private long start, end;
		private DragTarget drag;
		internal int Frame { get; private set; }
		internal event Action FrameChanged;
		internal event Action<bool> MarkFrame;
		internal long FrameStart => boundaries[Frame];
		internal long FrameEnd => boundaries[Frame + 1];

		internal FrameTimeline()
		{
			SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
			TabStop = true;
			AccessibleName = "裁剪时间轴";
			AccessibleDescription = "左右方向键逐帧移动，Home 和 End 跳到首尾。";
			Dock = DockStyle.Fill;
			Margin = new Padding(3, 1, 3, 1);
			MinimumSize = new Size(0, Font.Height * 3);
		}

		internal void LoadFrames(long[] times)
		{
			boundaries = times;
			Frame = 0;
			SetRange(0, times[times.Length - 1]);
		}

		internal void SetRange(long from, long until)
		{
			start = from;
			end = until;
			Invalidate();
		}

		private int FrameAt(long time)
		{
			int i = Array.BinarySearch(boundaries, time);
			return Math.Max(0, Math.Min(boundaries.Length - 2, i >= 0 ? i : ~i - 1));
		}

		internal void Seek(long time) => SelectFrame(FrameAt(time));

		private void SelectFrame(int index)
		{
			if (index == Frame) return;
			Frame = index;
			Invalidate();
			FrameChanged?.Invoke();
		}

		private int Inset => Math.Max(5, Font.Height / 2);
		private int RailWidth => Math.Max(1, ClientSize.Width - 2 * Inset);
		private int RailY => ClientSize.Height - Inset - 4;
		private int X(long ticks) => Inset + (int)Math.Round((double)ticks / boundaries[boundaries.Length - 1] * RailWidth);

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			if (boundaries.Length == 0) return;
			Graphics g = e.Graphics;
			string caption = $"时间轴   第 {Frame + 1} / {boundaries.Length - 1} 帧   {FrameStart / (decimal)TimeSpan.TicksPerSecond:0.###} 秒";
			TextRenderer.DrawText(g, caption, Font, new Point(Inset, 0), ForeColor);
			int y = RailY, left = X(start), right = X(end), cursor = X(FrameStart);
			int stride = Math.Max(1, boundaries.Length / Math.Max(1, RailWidth / Inset));
			int previous = -Inset;
			for (int i = 0; i < boundaries.Length; i += stride)
			{
				int x = X(boundaries[i]);
				if (x - previous < Inset) continue;
				g.DrawLine(SystemPens.ControlDark, x, y - 6, x, y - 2);
				previous = x;
			}
			g.FillRectangle(SystemBrushes.ControlDark, Inset, y-2, RailWidth, 4);
			using (var range = new SolidBrush(Color.FromArgb(38,102,143)))
			{
				if (right > left) g.FillRectangle(range, left, y-3, right-left, 6);
				g.FillPolygon(range, new[]{new Point(left,y),new Point(left-Inset,y+Inset),new Point(left,y+Inset)});
				g.FillPolygon(range, new[]{new Point(right,y),new Point(right,y+Inset),new Point(right+Inset,y+Inset)});
			}
			g.FillPolygon(Brushes.DarkOrange, new[]{new Point(cursor,y+1),new Point(cursor-5,y-7),new Point(cursor+5,y-7)});
			if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			base.OnMouseDown(e);
			if (e.Button != MouseButtons.Left || boundaries.Length == 0) return;
			Focus();
			Capture = true;
			int left = Math.Abs(e.X-X(start)), right = Math.Abs(e.X-X(end));
			if (e.Y >= RailY && Math.Min(left,right) <= Inset)
			{
				drag = left < right || (left == right && e.X <= X(start)) ? DragTarget.Start : DragTarget.End;
				Seek(drag == DragTarget.Start ? start : end-1);
			}
			else
			{
				drag = DragTarget.Playhead;
				MoveTo(e.X);
			}
		}

		private void MoveTo(int x)
		{
			double fraction = Math.Max(0,Math.Min(1,(x-Inset)/(double)RailWidth));
			long time = (long)Math.Round(fraction * boundaries[boundaries.Length-1]);
			if (drag == DragTarget.Start) time = Math.Min(time,end-1);
			if (drag == DragTarget.End) time = Math.Max(time-1,start);
			Seek(time);
			if (drag != DragTarget.Playhead) MarkFrame?.Invoke(drag == DragTarget.End);
		}

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			if (Capture && e.Button == MouseButtons.Left && boundaries.Length > 0) MoveTo(e.X);
		}

		protected override bool IsInputKey(Keys keyData)
		{
			Keys key = keyData & Keys.KeyCode;
			return key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End || base.IsInputKey(keyData);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if (boundaries.Length == 0) return;
			int last = boundaries.Length-2;
			switch (e.KeyCode)
			{
				case Keys.Left: SelectFrame(Math.Max(0,Frame-1)); break;
				case Keys.Right: SelectFrame(Math.Min(last,Frame+1)); break;
				case Keys.Home: SelectFrame(0); break;
				case Keys.End: SelectFrame(last); break;
				default: return;
			}
			e.Handled = true;
		}
	}
}
