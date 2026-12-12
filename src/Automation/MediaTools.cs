using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using PalGIF.Media;

namespace PalGIF.Automation
{
	internal static class MediaTools
	{
		internal static JObject Bounds(Rectangle r) => new JObject
		{
			["x"] = r.X, ["y"] = r.Y, ["width"] = r.Width, ["height"] = r.Height
		};

		internal static async Task<JObject> Call(string name, JObject args, CancellationToken token,
			Func<string, JObject, CancellationToken, Task<JObject>> desktopCommand, Action exportCompleted,
			Action<bool> conversionChanged)
		{
			ToolCatalog.Validate(name, args);
			switch (name)
			{
				case "get_status":
				case "start_recording":
				case "stop_recording":
					// Once dispatched, a recording command may already have taken effect.
					token.ThrowIfCancellationRequested();
					return await desktopCommand(name, args, token);
				case "list_monitors":
					return new JObject { ["monitors"] = new JArray(Screen.AllScreens.Select(s => new JObject
					{
						["name"] = s.DeviceName, ["primary"] = s.Primary, ["bounds"] = Bounds(s.Bounds)
					})) };
			}

			string input = ToolCatalog.MediaPath(args, "input_path", false);
			var media = await MediaDocument.Open(input);
			token.ThrowIfCancellationRequested();
			if (name == "inspect_media")
				return new JObject
				{
					["input_path"] = input, ["format"] = media.IsGif ? "gif" : "mp4", ["width"] = media.Size.Width,
					["height"] = media.Size.Height, ["duration_ms"] = media.DurationMs,
					["frame_count"] = media.ReadFrameBoundaries(token).Length - 1
				};

			string output = ToolCatalog.MediaPath(args, "output_path", true);
			bool gif = string.Equals(Path.GetExtension(output), ".gif", StringComparison.OrdinalIgnoreCase);
			bool trim = name == "trim_media";
			if ((gif == media.IsGif) != trim) throw new ArgumentException("裁剪须使用源格式，转换须使用另一种格式。");
			if ((gif && args["bitrate_kbps"] != null) || (!gif && args["gif_fps"] != null))
				throw new ArgumentException("帧率或码率参数与输出格式不符。");
			long from = 0, until = media.DurationTicks;
			if (trim)
			{
				int first = (int)args["first_frame"], last = (int)args["last_frame"];
				var boundaries = media.ReadFrameBoundaries(token);
				if (last < first || last >= boundaries.Length) throw new ArgumentOutOfRangeException("first_frame/last_frame");
				from = boundaries[first - 1];
				until = boundaries[last];
			}
			if (!trim) conversionChanged(true);
			try
			{
				await media.Export(output, from, until, (int?)args["output_percent"] ?? 100,
					(int?)args["gif_fps"] ?? 12, (int?)args["bitrate_kbps"] ?? 4000, token, null, overwrite: false);
			}
			finally
			{
				if (!trim) conversionChanged(false);
			}
			exportCompleted();
			return new JObject { ["output_path"] = output, ["size_bytes"] = new FileInfo(output).Length,
				["source_duration_ms"] = TimeSpan.FromTicks(until - from).TotalMilliseconds };
		}
	}
}
