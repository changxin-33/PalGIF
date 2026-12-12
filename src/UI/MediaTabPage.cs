using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

using PalGIF.Media;

namespace PalGIF.UI
{
	internal sealed class MediaTabPage : TabPage
	{
		private readonly bool editing;
		private readonly Func<MediaSource> recentRecording;
		private readonly FlowLayoutPanel tools = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
		private readonly Button recent;
		private readonly Label source = new Label { Dock = DockStyle.Fill, Height = 28, Visible = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
		private readonly PictureBox preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(244, 247, 249) };
		private readonly NumericUpDown start = TimeBox();
		private readonly NumericUpDown end = TimeBox();
		private readonly ComboBox scale = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 86 };
		private readonly NumericUpDown rate = new NumericUpDown { Minimum = 100, Maximum = 50000, Increment = 100, Value = 4000, Width = 86 };
		private readonly NumericUpDown fps = new NumericUpDown { Minimum = 1, Maximum = 30, Value = 12, Width = 86 };
		private readonly Button save;
		private readonly Button cancel;
		private readonly Label percentDone = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
		private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
		private readonly TableLayoutPanel settings = CreateSettings();
		private readonly TableLayoutPanel times;
		private readonly Label rateLabel, fpsLabel;
		private readonly int[] sizes = { 100, 75, 50, 25 };
		private MediaDocument document;
		private CancellationTokenSource operation;
		private readonly FrameTimeline timeline;
		private CancellationTokenSource previewCancellation;
		private long pendingPreview = -1;
		private Task previewTask = Task.CompletedTask;
		private Task operationTask = Task.CompletedTask;
		internal Task Pending => Task.WhenAll(operationTask, previewTask);
		internal event Action ExportCompleted;
		internal event Action<bool> ExportStateChanged;

		internal MediaTabPage(bool editing, Func<MediaSource> recentRecording, Panel mascotCorner, Size inset,
			Button primary, Button secondary, Button compact)
		{
			this.editing = editing;
			this.recentRecording = recentRecording;
			Text = editing ? "编辑" : "转换";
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
			save = ButtonStyle.Primary.CreateLike(primary, "");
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
			help.Click += (s,e) => ((MainForm)FindForm()).ShowHelp(editing ? HelpTopic.Editing : HelpTopic.Conversion);
			header.Controls.Add(tools, 0, 0);
			header.Controls.Add(help, 1, 0);
			layout.Controls.Add(header, 0, 0);
			source.Margin = preview.Margin = Padding.Empty;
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
			if (editing)
			{
				times = CreateSettings();
				layout.Controls.Add(times, 0, 3);
				timeline = new FrameTimeline { Visible = false };
				times.Controls.Add(timeline, 0, times.RowCount++);
				times.SetColumnSpan(timeline, 2);
				timeline.FrameChanged += RequestFrame;
				timeline.MarkFrame += MarkCurrentFrame;
				AddTime("开始（秒）", start, false, compact);
				AddTime("结束（秒）", end, true, compact);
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
				TextRenderer.DrawText(e.Graphics, "可将一个 GIF 或 MP4 文件拖入此页", preview.Font, preview.ClientRectangle,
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

		private bool GifOutput => document != null && (editing == document.IsGif);

		private void RefreshState()
		{
			bool ready = document != null;
			bool busy = operation != null;
			tools.Enabled = !busy;
			recent.Enabled = recentRecording()?.Available == true;
			settings.Enabled = ready && !busy;
			if (editing)
			{
				times.Enabled = ready && !busy;
				timeline.SetRange(Ticks(start), Ticks(end));
			}
			rate.Visible = rateLabel.Visible = ready && !GifOutput;
			fps.Visible = fpsLabel.Visible = ready && !editing && GifOutput;
			save.Text = editing ? "导出" : ready ? "转换为 " + (GifOutput ? "GIF" : "MP4") : "转换";
			save.Enabled = ready && !busy && (!editing || start.Value < end.Value);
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
				status.Text = "正在读取…";
				var next = await Task.Run(() => MediaDocument.OpenSource(input), token);
				var frames = editing ? await Task.Run(() => next.ReadFrameBoundaries(token), token) : null;
				await ShowFrame(next, 0, token);
				document = next;
				if (editing)
				{
					timeline.LoadFrames(frames);
					timeline.Visible = true;
				}
				start.Value = end.Value = 0;
				start.Maximum = end.Maximum = next.DurationTicks / (decimal)TimeSpan.TicksPerSecond;
				end.Value = end.Maximum;
				source.Text = input.FileName + "   " + next.Size.Width + "×" + next.Size.Height + "   " + end.Value.ToString("0.###") + " 秒";
				source.Visible = true;
				status.Text = editing ? "" : (next.IsGif ? "GIF → MP4" : "MP4 → GIF");
			});
		}

		private async Task ShowFrame(MediaDocument input, long time, CancellationToken token)
		{
			var bitmap = await Task.Run(() => input.Preview(time, token), token);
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

		private async Task PreviewFrames()
		{
			while (pendingPreview >= 0)
			{
				long time = pendingPreview;
				pendingPreview = -1;
				using (var request = new CancellationTokenSource())
				{
					previewCancellation = request;
					try { await ShowFrame(document, time, request.Token); }
					catch (OperationCanceledException) { }
					catch (Exception ex) { if (!request.IsCancellationRequested) status.Text = ex.Message; }
					finally { previewCancellation = null; }
				}
			}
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
				FileName = Path.GetFileNameWithoutExtension(document.Source.FileName) + (editing ? "-编辑." : "-转换.") + ext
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
			long from = editing ? Ticks(start) : 0;
			long to = editing ? Ticks(end) : document.DurationTicks;
			int percent = sizes[scale.SelectedIndex], frameRate = (int)fps.Value, bitrate = (int)rate.Value;
			Run(async token =>
			{
				status.Text = "正在导出…";
				var progress = new Progress<int>(p => { if (operation?.Token == token && !token.IsCancellationRequested) percentDone.Text = p + "%"; });
				ExportStateChanged?.Invoke(true);
				try
				{
					await Task.Run(() => document.Export(destination, from, to, percent, frameRate, bitrate, token, progress), token);
				}
				finally
				{
					ExportStateChanged?.Invoke(false);
				}
				status.Text = "已保存 " + Path.GetFileName(destination);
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
				catch (OperationCanceledException) { status.Text = "已取消"; }
				catch (Exception ex) { status.Text = "操作失败"; MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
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
			if (disposing) { Cancel(); preview.Image?.Dispose(); }
			base.Dispose(disposing);
		}
	}
}
