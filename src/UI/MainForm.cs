using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

using Newtonsoft.Json.Linq;
using PalGIF.Interop;
using PalGIF.Recording;
using PalGIF.Mascot;

namespace PalGIF.UI
{
	public partial class MainForm : Form
	{
		public MainForm()
		{
			this.InitializeComponent();
			shortcutHints = new ToolTip(this.components);
			shortcutHints.SetToolTip(startRecordingButton, "在录制页或主窗口最小化时按 F8 开始录制");
			shortcutHints.SetToolTip(hideWhileRecording, "录制时最小化到任务栏，点击 PalGIF 图标可返回录制窗口");
			this.Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
			this.mascot = new ChilletMascot { Name = "chilletMascot", Dock = DockStyle.Fill };
			this.CaptureRegion = Screen.PrimaryScreen.Bounds;
			this.formatBox.SelectedIndex = 0;
			this.captureTimer.Interval = 1000 / (int)this.frameRateInput.Value;
			this.startRecordingButton.Visible = true;
			this.stopRecordingButton.Visible = false;
			this.recordingPreview.AllowDrop = true;
			this.InitializeTabs();
		}

		private MediaTabPage editPage, convertPage;
		private McpTabPage mcpPage;
		private readonly ToolTip shortcutHints;
		private const string AppTitle = "PalGIF";
		private const string RepositoryUrl = "https://github.com/changxin-33/PalGIF";
		private const int StopHotKeyId = 1;
		private const int StartHotKeyId = 2;
		private const uint NoRepeat = 0x4000;
		private bool startHotKeyRegistered;
		private bool stopHotKeyRegistered;
		private bool startingRecording;
		private bool minimizedForRecording;

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			if (keyData == Keys.F8 && startRecordingButton.Visible && startRecordingButton.Enabled)
			{
				startRecordingButton.PerformClick();
				return true;
			}
			if (keyData == Keys.F9 && captureTimer.Enabled)
			{
				StopRecordingClicked(this, EventArgs.Empty);
				return true;
			}
			return base.ProcessCmdKey(ref msg, keyData);
		}

		private void UpdateStartHotKey()
		{
			if (shortcutHints == null || !IsHandleCreated || Disposing || IsDisposed) return;
			if (WindowState != FormWindowState.Minimized || startingRecording || session != null)
			{
				ReleaseStartHotKey();
				return;
			}
			if (startHotKeyRegistered) return;
			startHotKeyRegistered = NativeMethods.RegisterHotKey(Handle, StartHotKeyId, NoRepeat, (uint)Keys.F8);
			shortcutHints.SetToolTip(startRecordingButton, startHotKeyRegistered
				? "在录制页或主窗口最小化时按 F8 开始录制"
				: "F8 被其他程序占用，释放后重新最小化即可使用后台快捷键");
		}

		private void ReleaseStartHotKey()
		{
			if (!startHotKeyRegistered) return;
			NativeMethods.UnregisterHotKey(Handle, StartHotKeyId);
			startHotKeyRegistered = false;
		}

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			if (WindowState != FormWindowState.Minimized) minimizedForRecording = false;
			UpdateStartHotKey();
		}

		private void RegisterStopHotKey()
		{
			stopHotKeyRegistered = NativeMethods.RegisterHotKey(Handle, StopHotKeyId, NoRepeat, (uint)Keys.F9);
			shortcutHints.SetToolTip(stopRecordingButton, stopHotKeyRegistered
				? "按 F9 停止录制，可在其他窗口使用"
				: "按 F9 停止录制（仅在 PalGIF 窗口内有效）");
		}

		private void ReleaseStopHotKey()
		{
			if (!stopHotKeyRegistered) return;
			NativeMethods.UnregisterHotKey(Handle, StopHotKeyId);
			stopHotKeyRegistered = false;
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			UpdateStartHotKey();
			if (captureTimer?.Enabled == true)
				RegisterStopHotKey();
		}

		protected override void OnHandleDestroyed(EventArgs e)
		{
			ReleaseStartHotKey();
			ReleaseStopHotKey();
			base.OnHandleDestroyed(e);
		}

		protected override void WndProc(ref Message m)
		{
			const int wmHotKey = 0x0312;
			if (m.Msg == wmHotKey && m.WParam.ToInt32() == StartHotKeyId)
			{
				if (startHotKeyRegistered && WindowState == FormWindowState.Minimized && Enabled)
					StartRecordingClicked(this, EventArgs.Empty);
				return;
			}
			if (m.Msg == wmHotKey && m.WParam.ToInt32() == StopHotKeyId)
			{
				if (stopHotKeyRegistered && captureTimer.Enabled && Enabled)
					StopRecordingClicked(this, EventArgs.Empty);
				return;
			}
			base.WndProc(ref m);
		}

		private void InitializeTabs()
		{
			var pageSize = ClientSize;
			var recording = new TabPage("录制") { Size = pageSize, BackColor = Color.White };
			recording.Controls.Add(recordingLayout);
			var headerFont = new Font(Font.FontFamily, Font.SizeInPoints + 3f, Font.Style, GraphicsUnit.Point);
			var tabs = new TabControl {
				Dock = DockStyle.Fill, Size = pageSize, Margin = Padding.Empty, Name = "workspaceTabs",
				Font = headerFont, Padding = new Point(12, 7)
			};
			tabs.Disposed += (s,e) => headerFont.Dispose();
			var cornerSize = new Size(pageSize.Width * 122 / 390, pageSize.Height * 124 / 465);
			var inset = new Size(recordingLayout.Padding.Right, recordingLayout.Padding.Bottom);
			var corners = new Panel[4];
			for (int i = 0; i < corners.Length; i++)
				corners[i] = new Panel { Size = cornerSize, Anchor = AnchorStyles.Bottom | AnchorStyles.Right, Margin = Padding.Empty };
			recordingFooter.Controls.Add(corners[0], 1, 0);
			editPage = new MediaTabPage(true, () => previewPath, corners[1], inset, startRecordingButton, selectRegionButton, helpButton);
			convertPage = new MediaTabPage(false, () => previewPath, corners[2], inset, startRecordingButton, selectRegionButton, helpButton);
			mcpPage = new McpTabPage(corners[3], inset, startRecordingButton, helpButton, DispatchDesktopCommand);
			mcpPage.RunningChanged += mascot.SetAiEnabled;
			var pages = new TabPage[] { recording, editPage, convertPage, mcpPage };
			foreach (var page in pages) page.Font = Font;
			tabs.TabPages.AddRange(pages);
			ClientSize = pageSize + (tabs.Size - tabs.DisplayRectangle.Size);
			Controls.Add(tabs);
			// The tab strip's bottom edge is where Windows paints the page divider.
			int headerHeight = tabs.GetTabRect(0).Bottom;
			var repositoryButton = new Button {
				Name = "repositoryButton", AccessibleName = "打开 PalGIF 的 GitHub 仓库",
				Size = new Size(headerHeight + inset.Width, headerHeight), Anchor = AnchorStyles.Top | AnchorStyles.Right,
				BackgroundImage = new Bitmap(typeof(MainForm), "GitHubMark.png"),
				BackgroundImageLayout = ImageLayout.Zoom, Cursor = Cursors.Hand,
				FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, UseVisualStyleBackColor = false
			};
			repositoryButton.FlatAppearance.BorderSize = 0;
			repositoryButton.FlatAppearance.MouseOverBackColor = Color.Transparent;
			repositoryButton.FlatAppearance.MouseDownBackColor = Color.Transparent;
			shortcutHints.SetToolTip(repositoryButton, "GitHub 项目主页\n" + RepositoryUrl);
			repositoryButton.Click += OpenRepository;
			repositoryButton.Disposed += (s,e) => repositoryButton.BackgroundImage?.Dispose();
			Controls.Add(repositoryButton);
			repositoryButton.Location = new Point(ClientSize.Width - inset.Width - repositoryButton.Width, 0);
			repositoryButton.BringToFront();
			corners[0].Controls.Add(mascot);
			tabs.Selected += (s,e) => corners[e.TabPageIndex].Controls.Add(mascot);
		}

		private void OpenRepository(object sender, EventArgs e)
		{
			try
			{
				Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true })?.Dispose();
			}
			catch (System.ComponentModel.Win32Exception ex)
			{
				MessageBox.Show(this, ex.Message, "无法打开 GitHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private void StartRecordingClicked(object sender, EventArgs e)
		{
			if (session != null || startingRecording) return;
			try { StartRecording(null, formatBox.SelectedIndex == 0, false); }
			catch (Exception ex) { MessageBox.Show(this, ex.Message, "录制失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
		}

		private void StartRecording(string path, bool copyToClipboard, bool fromAgent)
		{
			if (session != null || startingRecording) throw new InvalidOperationException("录制已占用。");
			startingRecording = true;
			ReleaseStartHotKey();
			try
			{
				if (path == null && formatBox.SelectedIndex == 1)
				{
					using (var dialog = new SaveFileDialog {
						Filter = "MP4 视频 (*.mp4)|*.mp4", DefaultExt = "mp4", AddExtension = true,
						FileName = "PalGIF-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mp4",
						RestoreDirectory = true
					})
					{
						if (dialog.ShowDialog(this) != DialogResult.OK) return;
						path = dialog.FileName;
					}
				}
				path = path ?? Path.Combine(Path.GetTempPath(), "PalGIF-" + Guid.NewGuid().ToString("N") + ".gif");
				session = new RecordingSession(path, OutputSize, (int)frameRateInput.Value,
					(int)bitrateBox.Value, 256 >> gifCompressionBox.SelectedIndex, copyToClipboard, fromAgent);
				lastError = null;
				this.RegisterStopHotKey();
				this.SetRecordingControls(true);
				this.mascot.SetPose(ChilletPose.Filming);
				this.mascot.Update();
				this.captureFrame = 0;
				this.UpdateFrameTitle();
				if (hideWhileRecording.Checked && WindowState != FormWindowState.Minimized)
				{
					NativeMethods.SetWindowTransitionsDisabled(Handle, true);
					try
					{
						WindowState = FormWindowState.Minimized;
						minimizedForRecording = true;
						// Wait for the desktop to present the uncovered capture area before frame zero.
						NativeMethods.DwmFlush();
					}
					finally { NativeMethods.SetWindowTransitionsDisabled(Handle, false); }
				}
				this.clock.Restart();
				this.CaptureFrame();
				this.captureTimer.Start();
			}
			catch (Exception ex)
			{
				RecordFailure(ex);
				throw;
			}
			finally
			{
				startingRecording = false;
				UpdateStartHotKey();
			}
		}

		private void FormatChanged(object sender, EventArgs e)
		{
			bool gif = formatBox.SelectedIndex == 0;
			gifCompressionBox.Visible = gifCompressionLabel.Visible = gif;
			bitrateBox.Visible = bitrateLabel.Visible = !gif;
			bitrateBox.Enabled = !gif;
			this.RefreshOutputSizes();
		}

		private void SetRecordingControls(bool active)
		{
			this.startRecordingButton.Visible = !active;
			this.stopRecordingButton.Visible = active;
			this.selectRegionButton.Enabled = this.outputSizeBox.Enabled = this.formatBox.Enabled = !active;
			this.frameRateInput.Enabled = !active || this.formatBox.SelectedIndex == 0;
			this.bitrateBox.Enabled = !active && this.formatBox.SelectedIndex == 1;
			gifCompressionBox.Enabled = !active;
			this.hideWhileRecording.Enabled = !active;
			this.hideCursorWhileRecording.Enabled = !active;
		}

		private void RestoreRecordingWindow()
		{
			if (!minimizedForRecording) return;
			minimizedForRecording = false;
			ActivateDesktop();
		}

		private void StopRecordingClicked(object sender, EventArgs e)
		{
			if (!captureTimer.Enabled) return;
			bool interactive = !session.FromAgent;
			try { StopRecording(); }
			catch (Exception ex)
			{
				if (interactive) MessageBox.Show(this, ex.Message, "保存录制结果时出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private JObject StopRecording()
		{
			clock.Stop();
			captureTimer.Stop();
			ReleaseStopHotKey();
			RestoreRecordingWindow();
			mascot.Rest();
			try
			{
				var image = session.Finish(clock.ElapsedMilliseconds);
				lastRecording = new JObject
				{
					["recording_id"] = session.Id, ["output_path"] = session.OutputPath,
					["duration_ms"] = clock.ElapsedMilliseconds, ["captured_frames"] = captureFrame,
					["size_bytes"] = new FileInfo(session.OutputPath).Length
				};
				SetPreview(image, session.OutputPath);
				if (session.CopyToClipboard)
				{
					string url = new Uri(session.OutputPath).AbsoluteUri;
					string html = string.Format("<html> <body> <!--StartFragment--> <p><img src=\"{0}\"> </p> <!--EndFragment--> </body> </html>", url);
					Clipboard.SetData("Html Format", new MemoryStream(Encoding.Default.GetBytes(html)));
				}
				return lastRecording;
			}
			catch (Exception ex) { lastError = ex.Message; throw; }
			finally { ResetRecording(); }
		}

		private void PaintRecordingPreview(object sender, PaintEventArgs e)
		{
			if (recordingPreview.Image == null)
				TextRenderer.DrawText(e.Graphics, "录制时在此显示实时画面", recordingPreview.Font, recordingPreview.ClientRectangle,
					Color.FromArgb(82, 101, 116), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}

		private void SetPreview(Image image, string path)
		{
			Image previous = this.savedPreview;
			this.recordingPreview.Image = image;
			this.savedPreview = image;
			this.previewPath = path;
			previous?.Dispose();
			this.mascot.SetPose(ChilletPose.Celebrating);
		}

		private void ResetRecording()
		{
			this.captureTimer.Stop();
			this.ReleaseStopHotKey();
			this.RestoreRecordingWindow();
			this.recordingPreview.Image = this.savedPreview;
			this.livePreview?.Dispose();
			this.livePreview = null;
			this.clock.Stop();
			session?.Dispose();
			session = null;
			this.SetRecordingControls(false);
			UpdateStartHotKey();
		}

		private void RecordFailure(Exception ex)
		{
			this.mascot.Rest();
			this.ResetRecording();
			this.Text = AppTitle;
			lastError = ex.Message;
		}

		protected override async void OnFormClosing(FormClosingEventArgs e)
		{
			base.OnFormClosing(e);
			if (e.Cancel) return;
			var pending = Task.WhenAll(editPage.Pending, convertPage.Pending, mcpPage.StopServiceAsync());
			if (!pending.IsCompleted)
			{
				e.Cancel = true;
				if (!Enabled) return;
				Enabled = false;
				editPage.Cancel();
				convertPage.Cancel();
				await pending;
				BeginInvoke(new Action(Close));
				return;
			}
			if (!e.Cancel && session != null && (session.FromAgent || formatBox.SelectedIndex == 1))
				this.StopRecordingClicked(this, EventArgs.Empty);
		}

		private void CaptureTimerTick(object sender, EventArgs e)
		{
			try { this.CaptureFrame(); }
			catch (Exception ex)
			{
				bool interactive = session != null && !session.FromAgent;
				RecordFailure(ex);
				if (interactive) MessageBox.Show(this, ex.Message, "录制失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private void CaptureFrame()
		{
			long timestamp = this.clock.ElapsedMilliseconds;
			using (var bitmap = new Bitmap(this.CaptureRegion.Width, this.CaptureRegion.Height, PixelFormat.Format32bppRgb))
			{
				using (Graphics graphics = Graphics.FromImage(bitmap))
				{
					graphics.CopyFromScreen(this.CaptureRegion.Location, Point.Empty, bitmap.Size);
					if (!this.hideCursorWhileRecording.Checked)
						NativeMethods.DrawScreenCursor(graphics, this.CaptureRegion.Location);
				}
				Size size = this.OutputSize;
				if (bitmap.Size == size)
					this.AddSample(bitmap, timestamp);
				else
				{
					using (var scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
					{
						using (Graphics graphics = Graphics.FromImage(scaled))
							graphics.DrawImage(bitmap, new Rectangle(Point.Empty, size),
								new Rectangle(Point.Empty, bitmap.Size), GraphicsUnit.Pixel);
						this.AddSample(scaled, timestamp);
					}
				}
			}
			this.captureFrame++;
			this.UpdateFrameTitle();
		}

		private void UpdateFrameTitle() => this.Text = $"{AppTitle} [{this.captureFrame}]";

		private void AddSample(Bitmap bitmap, long timestamp)
		{
			session.Add(bitmap, timestamp);
			UpdateLivePreview(bitmap);
		}

		private void UpdateLivePreview(Bitmap sample)
		{
			Size bounds = recordingPreview.ClientSize;
			if (!recordingPreview.Visible || WindowState == FormWindowState.Minimized || bounds.Width <= 0 || bounds.Height <= 0)
				return;

			double scale = Math.Min(1, Math.Min((double)bounds.Width / sample.Width, (double)bounds.Height / sample.Height));
			var size = new Size(Math.Max(1, (int)Math.Round(sample.Width * scale)),
				Math.Max(1, (int)Math.Round(sample.Height * scale)));
			if (livePreview == null || livePreview.Size != size)
			{
				var previous = livePreview;
				livePreview = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
				recordingPreview.Image = livePreview;
				previous?.Dispose();
			}
			using (var g = Graphics.FromImage(livePreview))
				g.DrawImage(sample, new Rectangle(Point.Empty, size), 0, 0, sample.Width, sample.Height, GraphicsUnit.Pixel);
			recordingPreview.Invalidate();
		}

		private void SelectRegionClicked(object sender, EventArgs e)
		{
			this.mascot.SetPose(ChilletPose.Framing);
			this.mascot.Update();
			try
			{
				using (var selector = new RegionSelectionForm(Screen.FromControl(this).Bounds))
				{
					if (selector.ShowDialog(this) != DialogResult.OK)
						return;
					this.CaptureRegion = selector.CaptureRegion;
					this.RefreshOutputSizes();
				}
			}
			finally { this.mascot.FinishFraming(); }
		}

		private void RefreshOutputSizes()
		{
			int index = this.outputSizeBox.SelectedIndex;
			this.outputSizeBox.BeginUpdate();
			try
			{
				this.outputSizeBox.Items.Clear();
				foreach (int percent in OutputPercentages)
				{
					Size size = this.ScaledSize(percent);
					if (this.formatBox.SelectedIndex == 1)
						size = Mp4Recording.GetEncodedSize(size);
					this.outputSizeBox.Items.Add($"{percent}%（{size.Width}×{size.Height}）");
				}
				this.outputSizeBox.SelectedIndex = index < 0 ? Array.IndexOf(OutputPercentages, 50) : index;
			}
			finally { this.outputSizeBox.EndUpdate(); }
		}

		private void FrameRateChanged(object sender, EventArgs e)
		{
			this.captureTimer.Interval = 1000 / (int)this.frameRateInput.Value;
		}

		private void ShowHelpClicked(object sender, EventArgs e)
		{
			HelpDialog.ShowFor(this, HelpTopic.Recording);
		}

		private void PreviewMouseDown(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left && this.savedPreview != null && session == null)
			{
				string[] data = new string[]
				{
					this.previewPath
				};
				DataObject data2 = new DataObject(DataFormats.FileDrop, data);
				this.recordingPreview.DoDragDrop(data2, DragDropEffects.Copy);
			}
		}

		private RecordingSession session;
		private JObject lastRecording;
		private string lastError;
		private readonly ChilletMascot mascot;
		private Bitmap livePreview;
		private Image savedPreview;
		private string previewPath;

		private Rectangle CaptureRegion;

		private static readonly int[] OutputPercentages = { 100, 75, 50, 25 };

		private Size OutputSize => this.ScaledSize(OutputPercentages[this.outputSizeBox.SelectedIndex]);

		private Size ScaledSize(int percent) => new Size(Math.Max(1, this.CaptureRegion.Width * percent / 100),
			Math.Max(1, this.CaptureRegion.Height * percent / 100));

		private readonly Stopwatch clock = new Stopwatch();

		private int captureFrame;

	}
}
