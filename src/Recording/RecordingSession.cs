using System;
using System.Drawing;
using System.IO;

namespace PalGIF.Recording
{
	internal sealed class RecordingSession : IDisposable
	{
		internal readonly string Id = Guid.NewGuid().ToString("N");
		internal readonly string OutputPath;
		internal readonly bool CopyToClipboard;
		internal readonly bool FromAgent;
		private readonly Mp4Recording video;
		private readonly GifRecording gif;
		private Bitmap poster;

		internal RecordingSession(string path, Size size, int fps, int bitrate, int colors, bool copy, bool fromAgent)
		{
			OutputPath = path;
			CopyToClipboard = copy;
			FromAgent = fromAgent;
			if (string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
				video = new Mp4Recording(path, size, fps, bitrate, !fromAgent);
			else
				gif = new GifRecording(size, colors);
		}

		internal void Add(Bitmap sample, long milliseconds)
		{
			if (gif != null) gif.AddSample(sample, milliseconds);
			else
			{
				video.AddSample(sample, milliseconds);
				if (poster == null) poster = new Bitmap(sample);
			}
		}

		internal Image Finish(long milliseconds)
		{
			if (gif == null)
			{
				video.Finish(milliseconds);
				var result = poster;
				poster = null;
				return result;
			}

			gif.FinishFrame(milliseconds);
			string temp = Path.Combine(Path.GetDirectoryName(OutputPath), ".palgif-" + Id + ".gif");
			try
			{
				gif.Gif.SaveFile(temp);
				File.Move(temp, OutputPath);
			}
			finally { if (File.Exists(temp)) File.Delete(temp); }
			return gif.Gif.Image;
		}

		public void Dispose()
		{
			video?.Dispose();
			poster?.Dispose();
		}
	}
}
