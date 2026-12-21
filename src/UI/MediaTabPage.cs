using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

using PalGIF.Interop;
using PalGIF.Media;

namespace PalGIF.UI
{
	internal sealed class MediaTabPage : TabPage
	{
		private readonly WorkspaceTab mode;
		private bool IsEditing => mode == WorkspaceTab.Editing;
		private bool IsCompressing => mode == WorkspaceTab.Compression;
		private readonly ComboBox compression;
		private readonly Func<MediaSource> recentRecording;
		private readonly FlowLayoutPanel tools = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
		private readonly Button recent;
		private readonly TableLayoutPanel source = new TableLayoutPanel {
			Dock = DockStyle.Fill, AutoSize = true, MinimumSize = new Size(0, 28), Visible = false, ColumnCount = 2, RowCount = 1
		};
		private readonly Label sourceName = new Label {
			Anchor = AnchorStyles.Left | AnchorStyles.Right, AutoEllipsis = true, UseMnemonic = false,
			TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
		};
		private readonly Label sourceDetails = new Label {
			Anchor = AnchorStyles.Right, AutoSize = true, ForeColor = Color.FromArgb(82, 101, 116)
		};
		private readonly PictureBox preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(244, 247, 249) };
		private readonly NumericUpDown start = TimeBox();
		private readonly NumericUpDown end = TimeBox();
		private readonly ComboBox scale = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 86 };
		private readonly NumericUpDown rate = new NumericUpDown { Minimum = 100, Maximum = 50000, Increment = 100, Value = 4000, Width = 86 };
		private readonly NumericUpDown fps = new NumericUpDown { Minimum = 1, Maximum = 30, Value = 12, Width = 86 };
		private readonly Button save;
		private readonly Button cancel;
		private readonly Label percentDone = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
		private readonly LinkLabel status = new LinkLabel {
			Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
			LinkArea = new LinkArea(0, 0), LinkColor = Color.FromArgb(38, 102, 143)
		};
		private readonly TableLayoutPanel settings = CreateSettings();
		private readonly TableLayoutPanel times;
		private readonly Label rateLabel, fpsLabel;
		private readonly int[] sizes = { 100, 75, 50, 25 };
		private MediaDocument document;
		private IFramePreview previewReader;
		private CancellationTokenSource operation;
		private readonly FrameTimeline timeline;
		private CancellationTokenSource previewCancellation;
		private long pendingPreview = -1;
		private Task previewTask = Task.CompletedTask;
		private Task operationTask = Task.CompletedTask;
		internal Task Pending => Task.WhenAll(operationTask, previewTask);
		internal event Action ExportCompleted;
		internal event Action<bool> ExportStateChanged;

		internal MediaTabPage(WorkspaceTab mode, Func<MediaSource> recentRecording, Panel mascotCorner, Size inset,
			Button primary, Button secondary, Button compact)
		{
			this.mode = mode;
			this.recentRecording = recentRecording;
			Text = IsEditing ? "编辑" : IsCompressing ? "压缩" : "转换";
			AllowDrop = true;
			DragEnter += (s,e) => GetDroppedFile(e);
			DragDrop += (s,e) =>
			{
				string path = GetDroppedFile(e);
				if (path != null) LoadFile(path);
			};
			BackColor = Color.White;
			Padding = new Padding(inset.Width, inset.Height, inset.Width, inset.Height);
			var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			for (int i = 0; i < 2; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			Controls.Add(layout);
			var open = ButtonStyle.Secondary.CreateLike(secondary, "打开文件");
			recent = ButtonStyle.Secondary.CreateLike(secondary, "使用刚录制的文件");
			save = ButtonStyle.Primary.CreateLike(primary, IsEditing ? "开始导出" : IsCompressing ? "开始压缩" : "开始转换");
			cancel = ButtonStyle.Stop.CreateLike(compact, "取消");
			cancel.Visible = false;
			open.Margin = new Padding(0, 0, inset.Width, 0);
			recent.Margin = Padding.Empty;
			open.Click += (s,e) => ChooseFile();
			recent.Click += (s,e) => LoadSource(recentRecording());
			tools.Controls.AddRange(new Control[] { open, recent });
			var header = new TableLayoutPanel {
				Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, inset.Height)
			};
			header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			var help = ButtonStyle.CreateHelpButton(compact.Size);
			help.Anchor = AnchorStyles.Right;
			help.Margin = Padding.Empty;
			help.Click += (s,e) => ((MainForm)FindForm()).ShowHelp(mode);
			header.Controls.Add(tools, 0, 0);
			header.Controls.Add(help, 1, 0);
			layout.Controls.Add(header, 0, 0);
			source.Margin = preview.Margin = Padding.Empty;
			// Reserve the metadata width and keep the filename to a single line.
			source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			sourceName.Height = sourceName.Font.Height;
			sourceName.FontChanged += (s,e) => sourceName.Height = sourceName.Font.Height;
			sourceDetails.Margin = new Padding(inset.Width, 0, 0, 0);
			source.Controls.Add(sourceName, 0, 0);
			source.Controls.Add(sourceDetails, 1, 0);
			layout.Controls.Add(source, 0, 1);
			preview.Paint += PaintDropHint;
			layout.Controls.Add(preview, 0, 2);
			var footer = new TableLayoutPanel {
				Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 3,
				Margin = Padding.Empty, MinimumSize = new Size(0, mascotCorner.Height)
			};
			footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, mascotCorner.Width + inset.Width));
			footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			layout.Controls.Add(footer, 0, 4);
			footer.Controls.Add(settings, 0, 0);
			footer.Controls.Add(mascotCorner, 1, 0);
			footer.SetRowSpan(mascotCorner, 3);
			if (IsEditing)
			{
				times = CreateSettings();
				layout.Controls.Add(times, 0, 3);
				timeline = new FrameTimeline { Visible = false };
				times.Controls.Add(timeline, 0, times.RowCount++);
				times.SetColumnSpan(timeline, 2);
				timeline.FrameChanged += RequestFrame;
				timeline.MarkFrame += MarkCurrentFrame;
				VisibleChanged += (s,e) => ReleaseHiddenReader();
				AddTime("开始（秒）", start, false, compact);
				AddTime("结束（秒）", end, true, compact);
			}
			if (IsCompressing)
			{
				compression = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 86 };
				compression.Items.AddRange(CompressionPreset.Levels);
				compression.SelectedIndex = 1;
				AddSetting(settings, "压缩程度", compression);
				compression.SelectedIndexChanged += (s,e) => ShowCompressionHint();
				scale.SelectedIndexChanged += (s,e) => ShowCompressionHint();
			}
			scale.Items.AddRange(new object[] { "100%", "75%", "50%", "25%" });
			scale.SelectedIndex = 0;
			AddSetting(settings, "输出尺寸", scale);
			rateLabel = AddSetting(settings, "MP4 码率（kbps）", rate);
			fpsLabel = AddSetting(settings, "GIF 帧率（fps）", fps);
			var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
			actions.Controls.AddRange(new Control[] {save, cancel, percentDone});
			footer.Controls.Add(actions, 0, 1);
			status.MinimumSize = new Size(0, 24);
			status.LinkClicked += OpenExportFolder;
			footer.Controls.Add(status, 0, 2);
			save.Click += (s,e) => SaveFile();
			cancel.Click += (s,e) => Cancel();
			start.ValueChanged += (s,e) => RefreshState();
			end.ValueChanged += (s,e) => RefreshState();
			Enter += (s,e) => RefreshState();
			RefreshState();
		}

		private void PaintDropHint(object sender, PaintEventArgs e)
		{
			if (preview.Image == null)
				TextRenderer.DrawText(e.Graphics, document == null ? "可将一个 GIF 或 MP4 文件拖入此页" : "内存不足，已跳过预览。可尝试缩小输出尺寸。",
					preview.Font, preview.ClientRectangle,
					Color.FromArgb(82, 101, 116), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}

		private static NumericUpDown TimeBox() => new NumericUpDown { DecimalPlaces = 3, Increment = 0.1m, Width = 94 };

		private static TableLayoutPanel CreateSettings()
		{
			var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
			table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			return table;
		}

		private static Label AddSetting(TableLayoutPanel table, string text, Control field)
		{
			int row = table.RowCount++;
			var label = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
			table.Controls.Add(label, 0, row);
			table.Controls.Add(field, 1, row);
			return label;
		}

		private void AddTime(string name, NumericUpDown field, bool last, Button secondary)
		{
			var line = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
			var show = ButtonStyle.Secondary.CreateLike(secondary, "定位");
			show.AccessibleName = last ? "定位到末帧" : "定位到首帧";
			var mark = ButtonStyle.Secondary.CreateLike(secondary, last ? "设为末帧" : "设为首帧");
			field.Anchor = AnchorStyles.Left;
			show.Click += (s,e) => { timeline.Seek(Ticks(field) - (last ? 1 : 0)); timeline.Focus(); };
			mark.Click += (s,e) => { MarkCurrentFrame(last); timeline.Focus(); };
			line.Controls.AddRange(new Control[] {field, mark, show});
			AddSetting(times, name, line);
		}

		private static long Ticks(NumericUpDown field) => (long)(field.Value * TimeSpan.TicksPerSecond);

		private void MarkCurrentFrame(bool last)
		{
			decimal from = timeline.FrameStart / (decimal)TimeSpan.TicksPerSecond;
			decimal until = timeline.FrameEnd / (decimal)TimeSpan.TicksPerSecond;
			if (!last || start.Value >= until) start.Value = from;
			if (last || end.Value <= from) end.Value = until;
		}

		private bool GifOutput => mode == WorkspaceTab.Conversion ? !document.IsGif : document.IsGif;

		private void ShowStatus(string message, string savedFile = null)
		{
			status.Links.Clear();
			status.MinimumSize = new Size(0, savedFile == null ? 24 : Math.Max(24, status.Font.Height * 2 + 4));
			if (savedFile == null)
			{
				status.Text = message;
				return;
			}
			string name = Path.GetFileName(savedFile);
			status.Text = message + name;
			status.Links.Add(message.Length, name.Length, Path.GetFullPath(savedFile));
		}

		private void OpenExportFolder(object sender, LinkLabelLinkClickedEventArgs e)
		{
			string path = (string)e.Link.LinkData;
			if (!File.Exists(path))
				MessageBox.Show(this, "找不到导出的文件，文件可能已被移动或删除。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
			else if (!NativeMethods.SelectFileInExplorer(path))
				MessageBox.Show(this, "无法在文件资源管理器中定位文件。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}

		private void ShowCompressionHint()
		{
			if (document == null) return;
			var preset = (CompressionPreset)compression.SelectedItem;
			ShowStatus(document.IsGif ? $"每帧调色板最多 {preset.GifColors} 色" : $"目标视频码率为原来的 {preset.VideoBitratePercent}%");
		}

		private static string FileSize(long bytes)
		{
			if (bytes < 1024) return bytes + " B";
			if (bytes < 1024 * 1024) return (bytes / 1024d).ToString("0.#") + " KB";
			return (bytes / 1048576d).ToString("0.##") + " MB";
		}

		private void RefreshState()
		{
			bool ready = document != null;
			bool busy = operation != null;
			tools.Enabled = !busy;
			recent.Enabled = recentRecording()?.Available == true;
			settings.Enabled = ready && !busy;
			if (IsEditing)
			{
				times.Enabled = ready && !busy;
				timeline.SetRange(Ticks(start), Ticks(end));
			}
			rate.Visible = rateLabel.Visible = ready && !IsCompressing && !GifOutput;
			fps.Visible = fpsLabel.Visible = ready && mode == WorkspaceTab.Conversion && GifOutput;
			save.Enabled = ready && !busy && (!IsEditing || start.Value < end.Value);
			cancel.Visible = busy;
		}

		private void ChooseFile()
		{
			using (var dialog = new OpenFileDialog { Filter = "GIF 或 MP4|*.gif;*.mp4|GIF 动图|*.gif|MP4 视频|*.mp4" })
				if (dialog.ShowDialog(this) == DialogResult.OK) LoadFile(dialog.FileName);
		}

		private string GetDroppedFile(DragEventArgs e)
		{
			e.Effect = DragDropEffects.None;
			if (operation != null || (e.AllowedEffect & DragDropEffects.Copy) == 0 ||
				e.Data?.GetDataPresent(DataFormats.FileDrop, false) != true)
				return null;

			var files = e.Data.GetData(DataFormats.FileDrop, false) as string[];
			if (files == null || files.Length != 1 || !File.Exists(files[0])) return null;
			string extension = Path.GetExtension(files[0]);
			if (!string.Equals(extension, ".gif", StringComparison.OrdinalIgnoreCase) &&
				!string.Equals(extension, ".mp4", StringComparison.OrdinalIgnoreCase)) return null;

			e.Effect = DragDropEffects.Copy;
			return files[0];
		}

		internal void LoadFile(string path) => LoadSource(new MediaSource(path));

		private void LoadSource(MediaSource input)
		{
			Run(async token =>
			{
				ShowStatus("正在读取…");
				var next = await Task.Run(() => MediaDocument.OpenSource(input), token);
				var frames = IsEditing ? await Task.Run(() => next.ReadFrameBoundaries(token), token) : null;
				var reader = IsEditing ? await Task.Run(() => next.CreatePreviewReader(token), token) : null;
				try { await ShowFrame(next, reader, 0, token); }
				catch (Exception ex) when (IsCompressing && !next.IsGif && VideoFrameReader.IsMemoryError(ex))
				{
					// A poster is optional. Keep the new file selectable for a smaller export.
					token.ThrowIfCancellationRequested();
					var old = preview.Image;
					preview.Image = null;
					old?.Dispose();
				}
				catch { reader?.Dispose(); throw; }
				previewReader?.Dispose();
				previewReader = reader;
				ReleaseHiddenReader();
				document = next;
				if (IsEditing)
				{
					timeline.LoadFrames(frames);
					timeline.Visible = true;
				}
				start.Value = end.Value = 0;
				start.Maximum = end.Maximum = next.DurationTicks / (decimal)TimeSpan.TicksPerSecond;
				end.Value = end.Maximum;
				sourceName.Text = input.FileName;
				string details = $"{next.Size.Width}×{next.Size.Height}   {end.Value:0.###} 秒";
				sourceDetails.Text = IsCompressing ? FileSize(next.SourceBytes) + "   " + details : details;
				source.Visible = true;
				if (IsCompressing) ShowCompressionHint();
				else ShowStatus(IsEditing ? "" : (next.IsGif ? "GIF → MP4" : "MP4 → GIF"));
			});
		}

		private async Task ShowFrame(MediaDocument input, IFramePreview reader, long time, CancellationToken token)
		{
			var bitmap = await Task.Run(() => reader?.Preview(time, token) ?? input.Preview(time, token), token);
			if (token.IsCancellationRequested) { bitmap.Dispose(); token.ThrowIfCancellationRequested(); }
			var old = preview.Image;
			preview.Image = bitmap;
			old?.Dispose();
		}

		private void RequestFrame()
		{
			if (operation != null || document == null) return;
			pendingPreview = timeline.FrameStart;
			previewCancellation?.Cancel();
			if (previewTask.IsCompleted) previewTask = PreviewFrames();
		}

		// Keep the displayed bitmap and timeline, but don't retain a second decoder
		// while another tab is importing or compressing a large file.
		private void ReleaseHiddenReader()
		{
			if (Visible || previewCancellation != null) return;
			previewReader?.Dispose();
			previewReader = null;
		}

		private async Task PreviewFrames()
		{
			while (pendingPreview >= 0)
			{
				long time = pendingPreview;
				pendingPreview = -1;
				using (var request = new CancellationTokenSource())
				{
					previewCancellation = request;
					try
					{
						if (previewReader == null)
							previewReader = await Task.Run(() => document.CreatePreviewReader(request.Token), request.Token);
						await ShowFrame(document, previewReader, time, request.Token);
					}
					catch (OperationCanceledException) { }
					catch (Exception ex) { if (!request.IsCancellationRequested) ShowStatus(ex.Message); }
					finally { previewCancellation = null; }
				}
			}
			ReleaseHiddenReader();
		}

		private void StopPreview()
		{
			pendingPreview = -1;
			previewCancellation?.Cancel();
		}

		private void SaveFile()
		{
			string ext = GifOutput ? "gif" : "mp4";
			using (var dialog = new SaveFileDialog
			{
				Filter = ext.ToUpperInvariant() + " 文件|*." + ext, DefaultExt = ext, AddExtension = true,
				InitialDirectory = Path.GetDirectoryName(document.Source.FilePath) ?? string.Empty,
				FileName = Path.GetFileNameWithoutExtension(document.Source.FileName) + "-" + Text + "." + ext
			})
			{
				if (dialog.ShowDialog(this) != DialogResult.OK) return;
				if (!string.Equals(Path.GetExtension(dialog.FileName), "." + ext, StringComparison.OrdinalIgnoreCase))
				{
					MessageBox.Show(this, "请使用 ." + ext + " 文件扩展名。", Text);
					return;
				}
				ExportTo(dialog.FileName);
			}
		}

		internal void ExportTo(string destination)
		{
			long from = IsEditing ? Ticks(start) : 0;
			long to = IsEditing ? Ticks(end) : document.DurationTicks;
			int percent = sizes[scale.SelectedIndex], frameRate = (int)fps.Value, bitrate = (int)rate.Value;
			var preset = (CompressionPreset)compression?.SelectedItem;
			Run(async token =>
			{
				ShowStatus(IsCompressing ? "正在压缩…" : "正在导出…");
				var progress = new Progress<int>(p => { if (operation?.Token == token && !token.IsCancellationRequested) percentDone.Text = p + "%"; });
				ExportStateChanged?.Invoke(true);
				try
				{
					bool written = await Task.Run(() => document.Export(destination, from, to, percent, frameRate, bitrate,
						token, progress, compression: preset), token);
					if (!written)
					{
						ShowStatus("文件未变小，未保存。可尝试缩小尺寸。");
						return;
					}
				}
				finally
				{
					ExportStateChanged?.Invoke(false);
				}
				if (IsCompressing)
				{
					long bytes = new FileInfo(destination).Length;
					double saved = 1 - (double)bytes / document.SourceBytes;
					ShowStatus($"已保存 {FileSize(bytes)}，节省 {saved:0.#%}\n", destination);
				}
				else ShowStatus("已保存 ", destination);
				ExportCompleted?.Invoke();
			});
		}

		private void Run(Func<CancellationToken, Task> action)
		{
			if (operation == null) operationTask = RunAsync(action);
		}

		private async Task RunAsync(Func<CancellationToken, Task> action)
		{
			using (operation = new CancellationTokenSource())
			{
				RefreshState();
				try
				{
					await previewTask;
					operation.Token.ThrowIfCancellationRequested();
					await action(operation.Token);
				}
				catch (OperationCanceledException) { ShowStatus("已取消"); }
				catch (Exception ex) when (VideoFrameReader.IsMemoryError(ex))
				{
					ShowStatus("内存不足");
					MessageBox.Show(this, "可用内存不足。请关闭占用内存较多的程序，或缩小输出尺寸后重试。", Text,
						MessageBoxButtons.OK, MessageBoxIcon.Warning);
				}
				catch (Exception ex) { ShowStatus("操作失败"); MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
				finally { operation = null; percentDone.Text = ""; RefreshState(); }
			}
		}

		internal void Cancel()
		{
			operation?.Cancel();
			StopPreview();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Cancel();
				previewReader?.Dispose();
				previewReader = null;
				preview.Image?.Dispose();
			}
			base.Dispose(disposing);
		}
	}
}
