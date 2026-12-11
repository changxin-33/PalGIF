using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	public partial class MainForm : global::System.Windows.Forms.Form
	{
		protected override void Dispose(bool disposing)
		{
			if (disposing && this.components != null)
			{
				this.recordingPreview.Image = null;
				this.livePreview?.Dispose();
				this.savedPreview?.Dispose();
				this.components.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new global::System.ComponentModel.Container();
			this.startRecordingButton = new global::System.Windows.Forms.Button();
			this.stopRecordingButton = new global::System.Windows.Forms.Button();
			this.captureTimer = new global::System.Windows.Forms.Timer(this.components);
			this.selectRegionButton = new global::System.Windows.Forms.Button();
			this.outputSizeBox = new global::System.Windows.Forms.ComboBox();
			this.outputSizeLabel = new global::System.Windows.Forms.Label();
			this.frameRateLabel = new global::System.Windows.Forms.Label();
			this.frameRateInput = new global::System.Windows.Forms.NumericUpDown();
			this.helpButton = ButtonStyle.CreateHelpButton(new Size(58, 30));
			this.recordingPreview = new global::PalGIF.UI.RecordingPreviewBox();
			((global::System.ComponentModel.ISupportInitialize)this.frameRateInput).BeginInit();
			((global::System.ComponentModel.ISupportInitialize)this.recordingPreview).BeginInit();
			base.SuspendLayout();
			ButtonStyle.Primary.Apply(this.startRecordingButton);
			this.startRecordingButton.Name = "startRecordingButton";
			this.startRecordingButton.Size = new global::System.Drawing.Size(107, 30);
			this.startRecordingButton.TabIndex = 1;
			this.startRecordingButton.Text = "开始录制 (F8)";
			this.startRecordingButton.Click += new global::System.EventHandler(this.StartRecordingClicked);
			ButtonStyle.Stop.Apply(this.stopRecordingButton);
			this.stopRecordingButton.Name = "stopRecordingButton";
			this.stopRecordingButton.Size = new global::System.Drawing.Size(107, 30);
			this.stopRecordingButton.TabIndex = 3;
			this.stopRecordingButton.Text = "停止录制 (F9)";
			this.stopRecordingButton.Click += new global::System.EventHandler(this.StopRecordingClicked);
			this.captureTimer.Tick += new global::System.EventHandler(this.CaptureTimerTick);
			ButtonStyle.Secondary.Apply(this.selectRegionButton);
			this.selectRegionButton.Name = "selectRegionButton";
			this.selectRegionButton.AutoSize = true;
			this.selectRegionButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.selectRegionButton.MinimumSize = new Size(92, 30);
			this.selectRegionButton.Padding = new Padding(8, 2, 8, 2);
			this.selectRegionButton.TabIndex = 2;
			this.selectRegionButton.Text = "选择区域";
			this.selectRegionButton.Click += new global::System.EventHandler(this.SelectRegionClicked);
			this.outputSizeBox.DropDownStyle = global::System.Windows.Forms.ComboBoxStyle.DropDownList;
			this.outputSizeBox.Name = "outputSizeBox";
			this.outputSizeBox.Width = 140;
			this.outputSizeBox.TabIndex = 5;
			this.outputSizeLabel.AutoSize = true;
			this.outputSizeLabel.BackColor = global::System.Drawing.Color.Transparent;
			this.outputSizeLabel.Name = "outputSizeLabel";
			this.outputSizeLabel.Size = new global::System.Drawing.Size(53, 12);
			this.outputSizeLabel.TabIndex = 4;
			this.outputSizeLabel.Text = "输出尺寸";
			this.frameRateLabel.AutoSize = true;
			this.frameRateLabel.BackColor = global::System.Drawing.Color.Transparent;
			this.frameRateLabel.Name = "frameRateLabel";
			this.frameRateLabel.Size = new global::System.Drawing.Size(29, 12);
			this.frameRateLabel.TabIndex = 6;
			this.frameRateLabel.Text = "帧率 (fps)";
			this.frameRateInput.Maximum = 30;
			this.frameRateInput.Minimum = 1;
			this.frameRateInput.Name = "frameRateInput";
			this.frameRateInput.TabIndex = 7;
			this.frameRateInput.Value = 10;
			this.frameRateInput.ValueChanged += new global::System.EventHandler(this.FrameRateChanged);
			this.helpButton.Name = "helpButton";
			this.helpButton.TabIndex = 3;
			this.helpButton.Click += new global::System.EventHandler(this.ShowHelpClicked);
			this.recordingPreview.AllowDrop = true;
			this.recordingPreview.BackColor = Color.FromArgb(244, 247, 249);
			this.recordingPreview.Name = "recordingPreview";
			this.recordingPreview.SizeMode = global::System.Windows.Forms.PictureBoxSizeMode.Zoom;
			this.recordingPreview.TabIndex = 1;
			this.recordingPreview.TabStop = false;
			this.recordingPreview.MouseDown += new global::System.Windows.Forms.MouseEventHandler(this.PreviewMouseDown);
			base.AutoScaleDimensions = new global::System.Drawing.SizeF(6f, 12f);
			base.AutoScaleMode = global::System.Windows.Forms.AutoScaleMode.Font;
			this.BackColor = global::System.Drawing.SystemColors.ButtonHighlight;
			base.ClientSize = new global::System.Drawing.Size(390, 465);
			this.formatLabel = new System.Windows.Forms.Label();
			this.formatLabel.Text = "输出格式";
			this.formatLabel.AutoSize = true;
			this.formatLabel.BackColor = System.Drawing.Color.Transparent;
			this.formatBox = new System.Windows.Forms.ComboBox();
			this.formatBox.Name = "formatBox";
			this.formatBox.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			this.formatBox.TabIndex = 8;
			this.formatBox.Items.AddRange(new object[] { "GIF", "MP4 (H.264)" });
			this.bitrateLabel = new System.Windows.Forms.Label();
			this.bitrateLabel.Text = "码率 (kbps)";
			this.bitrateLabel.AutoSize = true;
			this.bitrateLabel.BackColor = System.Drawing.Color.Transparent;
			this.bitrateBox = new System.Windows.Forms.NumericUpDown();
			this.bitrateBox.Name = "bitrateBox";
			this.bitrateBox.Minimum = 100;
			this.bitrateBox.Maximum = 50000;
			this.bitrateBox.Increment = 100;
			this.bitrateBox.Value = 4000;
			this.bitrateBox.TabIndex = 9;
			gifCompressionLabel = new Label { Text = "GIF 压缩", AutoSize = true };
			gifCompressionBox = new ComboBox { Name = "gifCompressionBox", DropDownStyle = ComboBoxStyle.DropDownList };
			gifCompressionBox.Items.AddRange(new object[] { "标准（256 色）", "均衡（128 色）", "高压缩（64 色）", "极限（32 色）" });
			gifCompressionBox.SelectedIndex = 0;
			this.formatBox.SelectedIndexChanged += new System.EventHandler(this.FormatChanged);
			this.BuildRecordingLayout();
			this.DoubleBuffered = true;
			base.FormBorderStyle = global::System.Windows.Forms.FormBorderStyle.Fixed3D;
			base.ImeMode = global::System.Windows.Forms.ImeMode.Off;
			base.MaximizeBox = false;
			base.Name = "MainForm";
			base.StartPosition = global::System.Windows.Forms.FormStartPosition.CenterScreen;
			this.Text = AppTitle;
			((global::System.ComponentModel.ISupportInitialize)this.frameRateInput).EndInit();
			((global::System.ComponentModel.ISupportInitialize)this.recordingPreview).EndInit();
			base.ResumeLayout(false);
			base.PerformLayout();
		}

		private void BuildRecordingLayout()
		{
			recordingLayout = new TableLayoutPanel {
				Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 1, RowCount = 3
			};
			recordingLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			recordingLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			recordingLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			recordingLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			Controls.Add(recordingLayout);

			var toolbar = new TableLayoutPanel {
				Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 8)
			};
			// Reserve the preferred widths of both actions before assigning the spare space.
			toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			var recordAction = new Panel { Size = startRecordingButton.Size, Margin = new Padding(0, 0, 8, 0) };
			startRecordingButton.Dock = stopRecordingButton.Dock = DockStyle.Fill;
			recordAction.Controls.AddRange(new Control[] { startRecordingButton, stopRecordingButton });
			selectRegionButton.Anchor = AnchorStyles.Left;
			selectRegionButton.Margin = helpButton.Margin = Padding.Empty;
			toolbar.Controls.Add(recordAction, 0, 0);
			toolbar.Controls.Add(selectRegionButton, 1, 0);
			toolbar.Controls.Add(helpButton, 3, 0);
			recordingLayout.Controls.Add(toolbar, 0, 0);

			recordingPreview.AccessibleName = "录制预览";
			recordingPreview.Dock = DockStyle.Fill;
			recordingPreview.Margin = Padding.Empty;
			recordingPreview.Paint += PaintRecordingPreview;
			recordingLayout.Controls.Add(recordingPreview, 0, 1);

			recordingFooter = new TableLayoutPanel {
				Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 8, 0, 0)
			};
			recordingFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			recordingFooter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			var settings = new TableLayoutPanel {
				Anchor = AnchorStyles.Left, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
				ColumnCount = 2, RowCount = 7, Margin = Padding.Empty
			};
			settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			Label[] labels = { formatLabel, outputSizeLabel, frameRateLabel, gifCompressionLabel, bitrateLabel };
			Control[] fields = { formatBox, outputSizeBox, frameRateInput, gifCompressionBox, bitrateBox };
			for (int row = 0; row < fields.Length; row++)
			{
				labels[row].Anchor = fields[row].Anchor = AnchorStyles.Left;
				labels[row].Margin = new Padding(0, 0, 10, 0);
				fields[row].Margin = new Padding(0, 3, 0, 3);
				fields[row].Width = outputSizeBox.Width;
				fields[row].TabIndex = row;
				settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
				settings.Controls.Add(labels[row], 0, row);
				settings.Controls.Add(fields[row], 1, row);
			}
			hideWhileRecording = new CheckBox {
				Name = "hideWhileRecording", Text = "录制时隐藏主窗口",
				AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 0, 0), TabIndex = fields.Length
			};
			settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			settings.Controls.Add(hideWhileRecording, 0, fields.Length);
			settings.SetColumnSpan(hideWhileRecording, 2);
			hideCursorWhileRecording = new CheckBox {
				Name = "hideCursorWhileRecording", Text = "录制时隐藏鼠标",
				AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 0, 0), TabIndex = fields.Length + 1
			};
			settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			settings.Controls.Add(hideCursorWhileRecording, 0, fields.Length + 1);
			settings.SetColumnSpan(hideCursorWhileRecording, 2);
			recordingFooter.Controls.Add(settings, 0, 0);
			recordingLayout.Controls.Add(recordingFooter, 0, 2);
		}

		private global::System.ComponentModel.IContainer components;

		private global::PalGIF.UI.RecordingPreviewBox recordingPreview;

		private global::System.Windows.Forms.Button startRecordingButton;

		private global::System.Windows.Forms.Button stopRecordingButton;

		private global::System.Windows.Forms.Timer captureTimer;

		private global::System.Windows.Forms.Button selectRegionButton;

		private global::System.Windows.Forms.ComboBox outputSizeBox;

		private global::System.Windows.Forms.Label outputSizeLabel;

		private global::System.Windows.Forms.Label frameRateLabel;

		private global::System.Windows.Forms.NumericUpDown frameRateInput;

		private TableLayoutPanel recordingLayout;
		private TableLayoutPanel recordingFooter;
		private CheckBox hideWhileRecording;
		private CheckBox hideCursorWhileRecording;

		private global::System.Windows.Forms.Button helpButton;
		private System.Windows.Forms.Label formatLabel;
		private System.Windows.Forms.Label bitrateLabel;
		private System.Windows.Forms.ComboBox formatBox;
		private System.Windows.Forms.NumericUpDown bitrateBox;
		private Label gifCompressionLabel;
		private ComboBox gifCompressionBox;
	}
}
