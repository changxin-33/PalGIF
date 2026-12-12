using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using PalGIF.Automation;
using PalGIF.Interop;

namespace PalGIF.UI
{
	public partial class MainForm
	{
		internal void ActivateDesktop()
		{
			if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
			Activate();
		}

		private Task<JObject> DispatchDesktopCommand(string name, JObject args, CancellationToken token)
		{
			return (Task<JObject>)Invoke(new Func<Task<JObject>>(() =>
			{
				token.ThrowIfCancellationRequested();
				return HandleDesktopCommand(name, args);
			}));
		}

		private async Task<JObject> HandleDesktopCommand(string name, JObject args)
		{
			ToolCatalog.Validate(name, args);
			switch (name)
			{
				case "get_status": return RecordingStatus();
				case "start_recording":
					if (startingRecording || session != null || !NativeMethods.IsWindowEnabled(Handle))
						throw new InvalidOperationException("录制窗口正在忙。");
					string path = ToolCatalog.MediaPath(args, "output_path", true);
					bool gif = string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase);
					if ((gif && args["bitrate_kbps"] != null) || (!gif && (args["gif_colors"] != null || (bool?)args["copy_to_clipboard"] == true)))
						throw new ArgumentException("压缩、码率或剪贴板参数与录制格式不符。");
					var region = CaptureRegion;
					if (args["region"] is JObject box)
						region = new Rectangle((int)box["x"], (int)box["y"], (int)box["width"], (int)box["height"]);
					var desktop = SystemInformation.VirtualScreen;
					if (region.Left < desktop.Left || region.Top < desktop.Top ||
						(long)region.Left + region.Width > desktop.Right || (long)region.Top + region.Height > desktop.Bottom)
						throw new ArgumentException("录制区域超出虚拟桌面，请参考 list_monitors。");
					CaptureRegion = region;
					formatBox.SelectedIndex = gif ? 0 : 1;
					RefreshOutputSizes();
					if (args["output_percent"] != null) outputSizeBox.SelectedIndex = Array.IndexOf(OutputPercentages, (int)args["output_percent"]);
					if (args["fps"] != null) frameRateInput.Value = (int)args["fps"];
					if (args["bitrate_kbps"] != null) bitrateBox.Value = (int)args["bitrate_kbps"];
					if (args["gif_colors"] != null) gifCompressionBox.SelectedIndex = Array.IndexOf(new[] {256, 128, 64, 32}, (int)args["gif_colors"]);
					if (args["hide_window"] != null) hideWhileRecording.Checked = (bool)args["hide_window"];
					if (args["hide_cursor"] != null) hideCursorWhileRecording.Checked = (bool)args["hide_cursor"];
					await StartRecording(path, (bool?)args["copy_to_clipboard"] ?? false, true);
					return RecordingStatus();

				case "stop_recording":
					string id = (string)args["recording_id"];
					if (id != null && id == (string)lastRecording?["recording_id"]) return lastRecording;
					if (session == null) throw new InvalidOperationException("当前没有正在进行的录制。");
					if (id != null && id != session.Id) throw new InvalidOperationException("录制 ID 与当前会话不符。");
					return await StopRecording();
				default: throw new ArgumentException("未知桌面命令。");
			}
		}

		private JObject RecordingStatus() => new JObject
		{
			["state"] = captureTimer.Enabled ? "recording" : session != null || startingRecording ? "busy" : "idle",
			["minimized"] = WindowState == FormWindowState.Minimized, ["global_stop_available"] = stopHotKeyRegistered,
			["recording_id"] = session?.Id, ["output_path"] = session?.OutputPath,
			["elapsed_ms"] = session?.Capture?.ElapsedMilliseconds ?? 0,
			["captured_frames"] = session?.Capture?.Count ?? 0,
			["settings"] = new JObject
			{
				["region"] = MediaTools.Bounds(CaptureRegion), ["format"] = formatBox.SelectedIndex == 0 ? "gif" : "mp4",
				["output_percent"] = OutputPercentages[outputSizeBox.SelectedIndex],
				["fps"] = (int)frameRateInput.Value, ["bitrate_kbps"] = (int)bitrateBox.Value,
				["gif_colors"] = 256 >> gifCompressionBox.SelectedIndex,
				["hide_window"] = hideWhileRecording.Checked, ["hide_cursor"] = hideCursorWhileRecording.Checked
			},
			["last_recording"] = lastRecording?.DeepClone(), ["last_error"] = lastError
		};
	}
}
