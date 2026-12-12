using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

using PalGIF.Interop;

namespace PalGIF.Mascot
{
	internal sealed class ChilletMascot : Control, IMessageFilter
	{
		private readonly ChilletMotion motion = new ChilletMotion();
		private readonly ChilletModel model;
		private readonly Timer animation = new Timer { Interval = 16 };
		private readonly Stopwatch clock = Stopwatch.StartNew();
		private double lastTick;
		private double releaseFramingAt = double.PositiveInfinity;
		private bool pointerInWindow;
		private double pointerLeftAt = double.PositiveInfinity;
		private bool celebrationPending;
		private const double SleepAfterSeconds = 60;
		private double lastActivity;
		private Point lastPointer;
		private int activeExports;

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
			if (this.motion.Pose == next && next != ChilletPose.Playing && next != ChilletPose.Celebrating)
				return;
			this.motion.SetPose(next);
			// Limit UI redraws during recording independently of the capture frame rate.
			this.animation.Interval = next == ChilletPose.Sleeping ? 40 : next == ChilletPose.Filming ? 33 : 16;
			this.lastTick = this.clock.Elapsed.TotalSeconds;
			this.lastActivity = this.lastTick;
			this.UpdateAnimation();
		}

		internal void SetAiEnabled(bool enabled)
		{
			NoteActivity();
			// Elapsed time before the service changed state is not part of the gesture.
			this.lastTick = this.clock.Elapsed.TotalSeconds;
			motion.SetAiEnabled(enabled);
			UpdateAnimation();
			Invalidate();
		}

		private bool CanInterruptPose => motion.Pose != ChilletPose.Filming &&
			motion.Pose != ChilletPose.Framing && motion.Pose != ChilletPose.Puzzled;

		internal void ExportStateChanged(bool started)
		{
			// Editing, conversion and MCP exports may overlap.
			activeExports += started ? 1 : -1;
			if (started && CanInterruptPose) SetPose(ChilletPose.Converting);
			else if (activeExports == 0 && motion.Pose == ChilletPose.Converting) Rest();
		}

		internal void Celebrate()
		{
			// Combine exports completed during the same activity into one celebration.
			if (CanInterruptPose) SetPose(ChilletPose.Celebrating);
			else celebrationPending = true;
		}

		public void Rest()
		{
			if (celebrationPending)
			{
				celebrationPending = false;
				SetPose(ChilletPose.Celebrating);
				return;
			}
			SetPose(activeExports > 0 ? ChilletPose.Converting :
				pointerInWindow ? ChilletPose.Curious : ChilletPose.Idle);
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
			if (motion.Pose == ChilletPose.Idle || motion.Pose == ChilletPose.Curious)
			{
				if (activeExports > 0) SetPose(ChilletPose.Converting);
				else if (now - lastActivity >= SleepAfterSeconds) SetPose(ChilletPose.Sleeping);
			}
			this.Invalidate();
		}

		private void NoteActivity()
		{
			lastActivity = clock.Elapsed.TotalSeconds;
			if (motion.Pose == ChilletPose.Sleeping) SetPose(ChilletPose.Waking);
		}

		bool IMessageFilter.PreFilterMessage(ref Message m)
		{
			// Only messages on PalGIF's own UI thread count, not input in other apps.
			switch (m.Msg)
			{
				case 0x0100: case 0x0104: // key down, system key down
				case 0x0201: case 0x0204: case 0x0207: case 0x020A: // mouse buttons and wheel
					NoteActivity();
					break;
			}
			return false;
		}

		private void UpdateAnimation()
		{
			bool run = this.IsHandleCreated && this.Visible;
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
			Application.AddMessageFilter(this);
			this.UpdateAnimation();
		}

		protected override void OnHandleDestroyed(EventArgs e)
		{
			Application.RemoveMessageFilter(this);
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
				if (!pointerInWindow || cursor != lastPointer) NoteActivity();
				lastPointer = cursor;
				Point local = this.PointToClient(cursor);
				PointF center = this.model.EyeCenter(this.ClientSize);
				float dx = local.X - center.X;
				float dy = local.Y - center.Y;
				double radius = Math.Max(1, Math.Min(this.ClientSize.Width, this.ClientSize.Height) * 0.22);
				double distance = Math.Max(radius, Math.Sqrt(dx * dx + dy * dy));
				this.motion.Look = new PointF((float)(dx / distance), (float)(dy / distance));
			}
			if (this.pointerInWindow == inside) return;
			// Ignore brief trips across the border and the initial pointer detection.
			double now = clock.Elapsed.TotalSeconds;
			if (!inside) pointerLeftAt = now;
			this.pointerInWindow = inside;
			if (this.motion.Pose == ChilletPose.Idle || this.motion.Pose == ChilletPose.Curious)
			{
				this.Rest();
				if (inside && now - pointerLeftAt >= 0.75) motion.Greet();
			}
		}

		protected override void OnClick(EventArgs e)
		{
			base.OnClick(e);
			if (CanInterruptPose && activeExports == 0 && motion.Pose != ChilletPose.Waking)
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
