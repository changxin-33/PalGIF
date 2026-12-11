using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

using PalGIF.Interop;

namespace PalGIF.Mascot
{
	internal sealed class ChilletMascot : Control
	{
		private readonly ChilletMotion motion = new ChilletMotion();
		private readonly ChilletModel model;
		private readonly Timer animation = new Timer { Interval = 16 };
		private readonly Stopwatch clock = Stopwatch.StartNew();
		private double lastTick;
		private double releaseFramingAt = double.PositiveInfinity;
		private bool pointerInWindow;

		public ChilletMascot()
		{
			this.model = new ChilletModel(this.motion);

			SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
			this.BackColor = Color.White;
			this.Cursor = Cursors.Hand;
			this.TabStop = true;
			this.AccessibleName = "疾旋鼬";
			this.AccessibleRole = AccessibleRole.PushButton;
			this.AccessibleDescription = "点击或按空格和疾旋鼬玩耍";
			this.animation.Tick += this.Animate;
		}

		public void SetPose(ChilletPose next)
		{
			this.releaseFramingAt = double.PositiveInfinity;
			if (this.motion.Pose == next && next != ChilletPose.Playing)
				return;
			this.motion.SetPose(next);
			this.lastTick = this.clock.Elapsed.TotalSeconds;
			this.UpdateAnimation();
		}

		internal void SetAiEnabled(bool enabled)
		{
			motion.SetAiEnabled(enabled);
			UpdateAnimation();
			Invalidate();
		}

		public void Rest()
		{
			this.SetPose(this.pointerInWindow ? ChilletPose.Curious : ChilletPose.Idle);
		}

		public void FinishFraming()
		{
			this.releaseFramingAt = this.clock.Elapsed.TotalSeconds + 0.55;
		}

		private void Animate(object sender, EventArgs e)
		{
			this.TrackPointer(Cursor.Position);
			double now = this.clock.Elapsed.TotalSeconds;
			if (now >= this.releaseFramingAt) this.Rest();
			this.motion.Advance(Math.Max(0, now - this.lastTick), this.pointerInWindow);
			this.lastTick = now;
			this.Invalidate();
			this.UpdateAnimation();
		}

		private void UpdateAnimation()
		{
			bool run = this.IsHandleCreated && this.Visible && !this.motion.Settled;
			if (run && !this.animation.Enabled)
				this.lastTick = this.clock.Elapsed.TotalSeconds;
			this.animation.Enabled = run;
		}

		protected override void OnVisibleChanged(EventArgs e)
		{
			base.OnVisibleChanged(e);
			this.UpdateAnimation();
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			this.UpdateAnimation();
		}

		protected override void OnHandleDestroyed(EventArgs e)
		{
			this.animation.Stop();
			base.OnHandleDestroyed(e);
		}

		private void TrackPointer(Point cursor)
		{
			Form window = this.FindForm();
			bool inside = false;
			if (window != null && window.Enabled && window.Bounds.Contains(cursor))
			{
				IntPtr hit = NativeMethods.WindowFromPoint(cursor);
				inside = hit == window.Handle || NativeMethods.IsChild(window.Handle, hit);
			}
			if (inside)
			{
				Point local = this.PointToClient(cursor);
				PointF center = this.model.EyeCenter(this.ClientSize);
				float dx = local.X - center.X;
				float dy = local.Y - center.Y;
				double radius = Math.Max(1, Math.Min(this.ClientSize.Width, this.ClientSize.Height) * 0.22);
				double distance = Math.Max(radius, Math.Sqrt(dx * dx + dy * dy));
				this.motion.Look = new PointF((float)(dx / distance), (float)(dy / distance));
			}
			if (this.pointerInWindow == inside) return;
			this.pointerInWindow = inside;
			if (this.motion.Pose == ChilletPose.Idle || this.motion.Pose == ChilletPose.Curious)
				this.Rest();
		}

		protected override void OnClick(EventArgs e)
		{
			base.OnClick(e);
			if (this.motion.Pose != ChilletPose.Filming && this.motion.Pose != ChilletPose.Framing)
				this.SetPose(ChilletPose.Playing);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
			{
				e.SuppressKeyPress = true;
				this.OnClick(EventArgs.Empty);
			}
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			this.model.Draw(e.Graphics, this.ClientSize);
			if (this.Focused && this.ShowFocusCues)
				ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(this.ClientRectangle, -2, -2));
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				this.animation.Stop();
			}
			base.Dispose(disposing);
			if (disposing) this.animation.Dispose();
		}
	}
}
