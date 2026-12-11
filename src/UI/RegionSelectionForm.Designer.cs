namespace PalGIF.UI
{
	public partial class RegionSelectionForm : global::System.Windows.Forms.Form
	{
		protected override void Dispose(bool disposing)
		{
			if (disposing && this.components != null)
			{
				this.components.Dispose();
				this.screenImage?.Dispose();
				this.BackgroundImage?.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new global::System.ComponentModel.Container();
			this.windowDetectionTimer = new global::System.Windows.Forms.Timer(this.components);
			base.SuspendLayout();
			this.windowDetectionTimer.Enabled = true;
			this.windowDetectionTimer.Interval = 40;
			this.windowDetectionTimer.Tick += new global::System.EventHandler(this.WindowDetectionTimerTick);
			base.AutoScaleMode = global::System.Windows.Forms.AutoScaleMode.None;
			base.BackgroundImageLayout = global::System.Windows.Forms.ImageLayout.None;
			base.ClientSize = new global::System.Drawing.Size(284, 262);
			this.DoubleBuffered = true;
			base.FormBorderStyle = global::System.Windows.Forms.FormBorderStyle.None;
			base.Name = "RegionSelectionForm";
			base.StartPosition = global::System.Windows.Forms.FormStartPosition.Manual;
			this.Text = "RegionSelectionForm";
			base.TopMost = true;
			base.MouseUp += new global::System.Windows.Forms.MouseEventHandler(this.SelectionMouseUp);
			base.MouseDown += new global::System.Windows.Forms.MouseEventHandler(this.SelectionMouseDown);
			base.MouseMove += new global::System.Windows.Forms.MouseEventHandler(this.SelectionMouseMove);
			base.KeyDown += new global::System.Windows.Forms.KeyEventHandler(this.SelectionKeyDown);
			base.ResumeLayout(false);
		}

		private global::System.ComponentModel.IContainer components;

		private global::System.Windows.Forms.Timer windowDetectionTimer;
	}
}
