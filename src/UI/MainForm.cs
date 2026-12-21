using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

using Newtonsoft.Json.Linq;
using PalGIF.Interop;
using PalGIF.Recording;
using PalGIF.Mascot;

namespace PalGIF.UI
{
	internal enum WorkspaceTab { Recording, Editing, Conversion, Compression, Mcp }

	public partial class MainForm : Form
	{
		public MainForm()
		{
			this.InitializeComponent();
			shortcutHints = new ToolTip(this.components);
			shortcutHints.SetToolTip(startRecordingButton, StartShortcutHint);
			shortcutHints.SetToolTip(hideWhileRecording, "录制时最小化到任务栏，点击 PalGIF 图标可返回录制窗口");
			this.Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
			this.mascot = new ChilletMascot { Name = "chilletMascot", Dock = DockStyle.Fill };
			this.CaptureRegion = Screen.PrimaryScreen.Bounds;
			this.formatBox.SelectedIndex = 0;
			this.captureTimer.Interval = 65;
			this.startRecordingButton.Visible = true;
			this.stopRecordingButton.Visible = false;
			this.recordingPreview.AllowDrop = true;
			this.InitializeTabs();
		}

		private MediaTabPage editPage, convertPage, compressPage;
		private McpTabPage mcpPage;
		private readonly ToolTip shortcutHints;
		private const string AppTitle = "PalGIF";
		private const string StartShortcutHint = "在录制页或切换到其他窗口后按 F8 开始录制";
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

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			while (!IsDisposed && !startingRecording && session == null)
			{
				var startError = UpdateStartHotKey();
				var stopError = RegisterStopHotKey();
				// Only reserve F9 while recording.
				ReleaseStopHotKey();
				if (startError == null && stopError == null) return;

				var message = (startError == null ? "" : startError + "\n") +
					(stopError == null ? "" : stopError + "\n") +
					"\n请在其他程序中释放相应快捷键后点击“重试”。\n点击“取消”可继续使用录制页的按钮。";
				if (MessageBox.Show(this, message, "PalGIF · 全局快捷键不可用",
					MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return;
			}
		}

		private string RegisterShortcut(int id, Keys key, string action, out bool registered)
		{
			registered = NativeMethods.RegisterHotKey(Handle, id, NoRepeat, (uint)key);
			if (registered) return null;
			const int errorHotkeyAlreadyRegistered = 1409;
			int error = Marshal.GetLastWin32Error();
			return error == errorHotkeyAlreadyRegistered
				? $"{key}（{action}）已被其他程序占用。"
				: $"{key}（{action}）注册失败（Windows 错误 {error}）。";
		}

		private string UpdateStartHotKey()
		{
			if (shortcutHints == null || !IsHandleCreated || Disposing || IsDisposed) return null;
			if (startingRecording || session != null)
			{
				ReleaseStartHotKey();
				return null;
			}
			if (startHotKeyRegistered) return null;
			var error = RegisterShortcut(StartHotKeyId, Keys.F8, "开始录制", out startHotKeyRegistered);
			shortcutHints.SetToolTip(startRecordingButton, startHotKeyRegistered
				? StartShortcutHint
				: error + "切回 PalGIF 再切出即可重试。");
			return error;
		}

		private void ReleaseStartHotKey()
		{
			if (!startHotKeyRegistered) return;
			NativeMethods.UnregisterHotKey(Handle, StartHotKeyId);
			startHotKeyRegistered = false;
		}

		protected override void OnDeactivate(EventArgs e)
		{
			base.OnDeactivate(e);
			UpdateStartHotKey();
		}

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			if (WindowState != FormWindowState.Minimized) minimizedForRecording = false;
			UpdateStartHotKey();
		}

		private string RegisterStopHotKey()
		{
			var error = RegisterShortcut(StopHotKeyId, Keys.F9, "停止录制", out stopHotKeyRegistered);
			shortcutHints.SetToolTip(stopRecordingButton, stopHotKeyRegistered
				? "按 F9 停止录制，可在其他窗口使用"
				: error + "请点击按钮停止录制。");
			return error;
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
			if (m.Msg == wmHotKey && m.WParam == (IntPtr)StartHotKeyId)
			{
				if (startHotKeyRegistered && Enabled && NativeMethods.IsWindowEnabled(Handle) &&
					(NativeMethods.GetForegroundWindow() != Handle || startRecordingButton.Visible))
					StartRecordingClicked(this, EventArgs.Empty);
				return;
			}
			if (m.Msg == wmHotKey && m.WParam == (IntPtr)StopHotKeyId)
			{
				if (stopHotKeyRegistered && captureTimer.Enabled && Enabled)
					StopRecordingClicked(this, EventArgs.Empty);
				return;
			}
			base.WndProc(ref m);
		}

		private sealed class RepositoryButton : Button
		{
			protected override void OnPaint(PaintEventArgs e)
			{
				// Skip the default button border and keep a keyboard focus cue.
				e.Graphics.Clear(Parent.BackColor);
				int side = Math.Min(Width, Height);
				int left = (Width - side) / 2;
				e.Graphics.DrawImage(Image, left, (Height - side) / 2, side, side);
				if (Focused && ShowFocusCues)
					e.Graphics.DrawLine(SystemPens.Highlight, left, Height - 1, left + side - 1, Height - 1);
			}
		}

		private void InitializeTabs()
		{
			var pageSize = ClientSize;
			var recording = new TabPage("录制") { Size = pageSize, BackColor = Color.White };
			recording.Controls.Add(recordingLayout);
			var headerFont = new Font(Font.FontFamily, Font.SizeInPoints + 3f, Font.Style, GraphicsUnit.Point);
			var tabs = new TabControl {
				Dock = DockStyle.Fill, Size = pageSize, Margin = Padding.Empty, Name = "workspaceTabs",
				Font = headerFont, Padding = new Point(10, 7)
			};
			tabs.Disposed += (s,e) => headerFont.Dispose();
			var cornerSize = new Size(pageSize.Width * 122 / 390, pageSize.Height * 124 / 465);
			var inset = new Size(recordingLayout.Padding.Right, recordingLayout.Padding.Bottom);
			var corners = new Panel[5];
			for (int i = 0; i < corners.Length; i++)
				corners[i] = new Panel { Size = cornerSize, Anchor = AnchorStyles.Bottom | AnchorStyles.Right, Margin = Padding.Empty };
			recordingFooter.Controls.Add(corners[0], 1, 0);
			MediaTabPage CreateMediaPage(WorkspaceTab mode, Panel corner)
			{
				var page = new MediaTabPage(mode, () => savedPreview?.Source, corner, inset, startRecordingButton, selectRegionButton, helpButton);
				page.ExportStateChanged += mascot.ExportStateChanged;
				page.ExportCompleted += mascot.Celebrate;
				return page;
			}
			editPage = CreateMediaPage(WorkspaceTab.Editing, corners[1]);
			convertPage = CreateMediaPage(WorkspaceTab.Conversion, corners[2]);
			compressPage = CreateMediaPage(WorkspaceTab.Compression, corners[3]);
			mcpPage = new McpTabPage(corners[4], inset, startRecordingButton, helpButton, DispatchDesktopCommand);
			mcpPage.ConversionChanged += mascot.ExportStateChanged;
			mcpPage.ExportCompleted += mascot.Celebrate;
			mcpPage.RunningChanged += mascot.SetAiEnabled;
			var pages = new TabPage[] { recording, editPage, convertPage, compressPage, mcpPage };
			foreach (var page in pages) page.Font = Font;
			tabs.TabPages.AddRange(pages);
			ClientSize = pageSize + (tabs.Size - tabs.DisplayRectangle.Size);
			Controls.Add(tabs);
			// The tab strip's bottom edge is where Windows paints the page divider.
			int headerHeight = tabs.GetTabRect(0).Bottom;
			var repositoryButton = new RepositoryButton {
				Name = "repositoryButton", AccessibleName = "打开 PalGIF 的 GitHub 仓库",
				Size = new Size(headerHeight + inset.Width, headerHeight), Anchor = AnchorStyles.Top | AnchorStyles.Right,
				Image = new Bitmap(typeof(MainForm), "GitHubMark.png"), Cursor = Cursors.Hand
			};
			shortcutHints.SetToolTip(repositoryButton, "GitHub 项目主页\n" + RepositoryUrl);
			repositoryButton.Click += OpenRepository;
			repositoryButton.Disposed += (s,e) => repositoryButton.Image?.Dispose();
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

		private async void StartRecordingClicked(object sender, EventArgs e)
		{
			if (session != null || startingRecording) return;
			try { await StartRecording(null, formatBox.SelectedIndex == 0, false); }
			catch (Exception ex) { MessageBox.Show(this, ex.Message, "录制失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
		}

		private async Task StartRecording(string path, bool copyToClipboard, bool fromAgent)
		{
			if (session != null || startingRecording) throw new InvalidOperationException("录制已占用。");
			startingRecording = true;
			ReleaseStartHotKey();
			try
			{
				if (path == null && formatBox.SelectedIndex == 1)
				{
					ActivateDesktop();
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
				session = new RecordingSession(path, OutputSize, (int)frameRateInput.Value,
					(int)bitrateBox.Value, 256 >> gifCompressionBox.SelectedIndex, copyToClipboard, fromAgent);
				lastError = null;
				finishing = null;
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
				var started = session.Start(CaptureRegion, !hideCursorWhileRecording.Checked,
					recordingPreview.ClientSize, PreviewVisible);
				this.captureTimer.Start();
				await started;
				if (captureTimer.Enabled) RefreshRecording();
			}
			catch (Exception ex)
			{
				if (session != null && finishing == null)
				{
					if (session.Completion != null)
					{
						session.Capture.Stop();
						try { (await session.Completion).Dispose(); }
						catch { /* Preserve the startup error. */ }
					}
					RecordFailure(ex);
				}
				else lastError = ex.Message;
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
			this.stopRecordingButton.Enabled = true;
			this.stopRecordingButton.Text = "停止录制 (F9)";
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

		private async void StopRecordingClicked(object sender, EventArgs e)
		{
			if (captureTimer.Enabled) await StopFromWindow();
		}

		private async Task StopFromWindow()
		{
			bool interactive = !session.FromAgent;
			try { await StopRecording(); }
			catch (Exception ex)
			{
				if (interactive) MessageBox.Show(this, ex.Message, "保存录制结果时出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private Task<JObject> StopRecording()
		{
			if (finishing != null) return finishing;
			captureTimer.Stop();
			ReleaseStopHotKey();
			session.Capture.Stop();
			stopRecordingButton.Enabled = false;
			stopRecordingButton.Text = "正在保存";
			return finishing = FinishRecording();
		}

		private async Task<JObject> FinishRecording()
		{
			try
			{
				var preview = await session.Completion;
				captureFrame = session.Capture.Count;
				UpdateFrameTitle();
				mascot.Rest();
				SetPreview(preview);
				lastRecording = new JObject
				{
					["recording_id"] = session.Id, ["output_path"] = session.OutputPath,
					["duration_ms"] = session.Capture.ElapsedMilliseconds, ["captured_frames"] = captureFrame,
					["size_bytes"] = preview.Source.Length
				};
				if (session.CopyToClipboard)
				{
					// Build the embedded GIF away from the UI thread. Only the STA thread
					// can publish it to the system clipboard.
					var data = await Task.Run(() => RecordingTransfer.ClipboardData(preview.Source));
					Clipboard.SetDataObject(data, true);
				}
				return lastRecording;
			}
			catch (Exception ex)
			{
				lastError = ex.Message;
				if (session.Completion.IsFaulted)
				{
					mascot.Rest();
					Text = AppTitle;
				}
				throw;
			}
			finally { ResetRecording(); }
		}

		private void PaintRecordingPreview(object sender, PaintEventArgs e)
		{
			if (recordingPreview.Image == null)
				TextRenderer.DrawText(e.Graphics, "录制时在此显示实时画面", recordingPreview.Font, recordingPreview.ClientRectangle,
					Color.FromArgb(82, 101, 116), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}

		private void SetPreview(RecordingPreview preview)
		{
			var previous = this.savedPreview;
			this.recordingPreview.Image = preview.Image;
			this.savedPreview = preview;
			previous?.Dispose();
			this.mascot.Celebrate();
		}

		private void ResetRecording()
		{
			this.captureTimer.Stop();
			this.ReleaseStopHotKey();
			this.RestoreRecordingWindow();
			this.recordingPreview.Image = this.savedPreview?.Image;
			this.livePreview?.Dispose();
			this.livePreview = null;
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
			var save = session == null ? Task.CompletedTask : finishing ?? StopFromWindow();
			var pending = Task.WhenAll(save, editPage.Pending, convertPage.Pending, compressPage.Pending, mcpPage.StopServiceAsync());
			if (!pending.IsCompleted)
			{
				e.Cancel = true;
				if (!Enabled) return;
				Enabled = false;
				editPage.Cancel();
				convertPage.Cancel();
				compressPage.Cancel();
				try { await pending; }
				catch when (save.IsFaulted) { /* The stop caller reports the error. */ }
				BeginInvoke(new Action(Close));
				return;
			}
		}

		private bool PreviewVisible => recordingPreview.Visible && WindowState != FormWindowState.Minimized;

		// Only touch WinForms on the UI thread. A slow paint never queues more previews.
		private void CaptureTimerTick(object sender, EventArgs e)
		{
			if (!captureTimer.Enabled || startingRecording) return;
			if (session.Completion.IsCompleted)
			{
				StopRecordingClicked(this, EventArgs.Empty);
				return;
			}
			RefreshRecording();
		}

		private void RefreshRecording()
		{
			var capture = session.Capture;
			capture.PreviewEnabled = PreviewVisible;
			if (captureFrame != capture.Count)
			{
				captureFrame = capture.Count;
				UpdateFrameTitle();
			}
			var next = capture.TakePreview();
			if (next == null) return;
			var previous = livePreview;
			recordingPreview.Image = livePreview = next;
			if (previous != null) capture.RecyclePreview(previous);
		}

		private void UpdateFrameTitle() => Text = $"{AppTitle} [{captureFrame}]";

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
			if (session?.Capture != null) session.Capture.FrameRate = (int)frameRateInput.Value;
		}

		private void ShowHelpClicked(object sender, EventArgs e)
		{
			ShowHelp(WorkspaceTab.Recording);
		}

		internal void ShowHelp(WorkspaceTab topic)
		{
			using (var dialog = new HelpDialog(topic) { Icon = this.Icon })
			{
				dialog.Load += (s, e) => dialog.PositionAbove(mascot);
				dialog.Shown += (s, e) => mascot.SetPose(ChilletPose.Puzzled);
				try { dialog.ShowDialog(this); }
				finally
				{
					if (session != null) mascot.SetPose(ChilletPose.Filming);
					else mascot.Rest();
				}
			}
		}

		private void PreviewMouseDown(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left && this.savedPreview != null && session == null)
				recordingPreview.DoDragDrop(RecordingTransfer.DragData(savedPreview.Source), DragDropEffects.Copy);
		}

		private RecordingSession session;
		private JObject lastRecording;
		private string lastError;
		private readonly ChilletMascot mascot;
		private Bitmap livePreview;
		private RecordingPreview savedPreview;
		private Task<JObject> finishing;

		private Rectangle CaptureRegion;

		private static readonly int[] OutputPercentages = { 100, 75, 50, 25 };

		private Size OutputSize => this.ScaledSize(OutputPercentages[this.outputSizeBox.SelectedIndex]);

		private Size ScaledSize(int percent) => new Size(Math.Max(1, this.CaptureRegion.Width * percent / 100),
			Math.Max(1, this.CaptureRegion.Height * percent / 100));

		private int captureFrame;

	}
}
