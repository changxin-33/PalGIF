using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace PalGIF.Automation
{
	internal static class ToolCatalog
	{
		private static JObject Integer(int min, int max) => new JObject { ["type"] = "integer", ["minimum"] = min, ["maximum"] = max };
		private static JObject Choices(params int[] values) => new JObject { ["type"] = "integer", ["enum"] = new JArray(values) };
		private static JObject Text(string description) => new JObject { ["type"] = "string", ["description"] = description };
		private static JObject Flag() => new JObject { ["type"] = "boolean" };
		private static JObject Schema(JObject properties, params string[] required) => new JObject
		{
			["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false, ["required"] = new JArray(required)
		};

		private static JObject Tool(string name, string title, string description, JObject schema) => new JObject
		{
			["name"] = name, ["title"] = title, ["description"] = description, ["inputSchema"] = schema
		};

		private static JObject ExportProperties() => new JObject
		{
			["input_path"] = Text("Absolute path to a GIF or MP4."),
			["output_path"] = Text("New absolute destination path in an existing directory."),
			["output_percent"] = Choices(100, 75, 50, 25),
			["bitrate_kbps"] = Integer(100, 50000)
		};

		internal static readonly JArray Tools = Build();

		private static JArray Build()
		{
			var trim = ExportProperties();
			trim["first_frame"] = Integer(1, int.MaxValue);
			trim["last_frame"] = Integer(1, int.MaxValue);
			var convert = ExportProperties();
			convert["gif_fps"] = Integer(1, 30);
			var start = new JObject
			{
				["output_path"] = Text("New absolute .gif or .mp4 path; the extension selects the recording format."),
				["region"] = Schema(new JObject
				{
					["x"] = Integer(int.MinValue, int.MaxValue), ["y"] = Integer(int.MinValue, int.MaxValue),
					["width"] = Integer(1, 65535), ["height"] = Integer(1, 65535)
				}, "x", "y", "width", "height"),
				["fps"] = Integer(1, 30), ["output_percent"] = Choices(100, 75, 50, 25),
				["gif_colors"] = Choices(256, 128, 64, 32), ["bitrate_kbps"] = Integer(100, 50000),
				["hide_window"] = Flag(), ["hide_cursor"] = Flag(), ["copy_to_clipboard"] = Flag()
			};
			return new JArray(
				Tool("get_status", "查询录制状态和最近结果", "Read desktop recording state, current settings, and the last saved recording or error.", Schema(new JObject())),
				Tool("list_monitors", "列出显示器及像素范围", "List monitors with physical pixel bounds in Windows virtual desktop coordinates.", Schema(new JObject())),
				Tool("start_recording", "开始录制 GIF 或 MP4", "Start desktop screen capture. Omitted settings use the recording page; clipboard defaults to false (GIF only). Returns a recording_id.", Schema(start, "output_path")),
				Tool("stop_recording", "结束录制并获取文件", "Stop capture and wait for the saved file. Pass the recording_id to avoid stopping a different recording or to retrieve a result already saved by F9.", Schema(new JObject { ["recording_id"] = Text("ID returned by start_recording.") })),
				Tool("inspect_media", "读取尺寸、时长和帧数", "Inspect a GIF or MP4: dimensions, duration_ms, frame_count. Frames are numbered from 1.", Schema(new JObject { ["input_path"] = Text("Absolute GIF or MP4 path.") }, "input_path")),
				Tool("trim_media", "按首尾帧裁剪片段", "Export frames first_frame through last_frame inclusive (1-based) in the source format. Defaults: original size, 4000 kbps for MP4.", Schema(trim, "input_path", "output_path", "first_frame", "last_frame")),
				Tool("convert_media", "GIF 与 MP4 双向转换", "Convert a whole GIF to MP4 or MP4 to GIF. Defaults: original size, 12 fps for GIF or 4000 kbps for MP4.", Schema(convert, "input_path", "output_path")));
		}

		internal static void Validate(string name, JObject arguments)
		{
			var tool = Tools.FirstOrDefault(t => (string)t["name"] == name);
			if (tool == null) throw new ArgumentException("未知工具：" + name);
			ValidateObject((JObject)tool["inputSchema"], arguments);
		}

		private static void ValidateObject(JObject schema, JObject value)
		{
			foreach (string key in schema["required"])
				if (value[key] == null) throw new ArgumentException("缺少参数：" + key);
			foreach (var property in value.Properties())
			{
				var rule = schema["properties"][property.Name];
				var v = property.Value;
				bool valid = false;
				switch ((string)rule?["type"])
				{
					case "object":
						if (v is JObject obj) { ValidateObject((JObject)rule, obj); valid = true; }
						break;
					case "boolean": valid = v.Type == JTokenType.Boolean; break;
					case "string": valid = v.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)v); break;
					case "integer":
						valid = v.Type == JTokenType.Integer && (decimal)v >= ((int?)rule["minimum"] ?? int.MinValue)
							&& (decimal)v <= ((int?)rule["maximum"] ?? int.MaxValue)
							&& (rule["enum"] == null || rule["enum"].Values<int>().Contains((int)v));
						break;
				}
				if (!valid) throw new ArgumentException("无效参数：" + property.Name);
			}
		}

		internal static string MediaPath(JObject args, string key, bool output)
		{
			string path = (string)args[key];
			if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || Path.GetPathRoot(path).Length <= 2)
				throw new ArgumentException(key + " 须为绝对路径。");
			path = Path.GetFullPath(path);
			string ext = Path.GetExtension(path).ToLowerInvariant();
			if (ext != ".gif" && ext != ".mp4") throw new ArgumentException("文件扩展名须为 .gif 或 .mp4。");
			if (output)
			{
				if (!Directory.Exists(Path.GetDirectoryName(path))) throw new DirectoryNotFoundException("输出目录不存在。");
				if (File.Exists(path) || Directory.Exists(path)) throw new IOException("输出路径已存在，请使用新文件名。");
			}
			else if (!File.Exists(path)) throw new FileNotFoundException("输入文件不存在。", path);
			return path;
		}
	}
}
