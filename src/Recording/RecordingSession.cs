using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PalGIF.Media;

namespace PalGIF.Recording
{
	internal sealed class RecordingSession : IDisposable
	{
		internal readonly string Id = Guid.NewGuid().ToString("N");
		internal readonly string OutputPath;
		internal readonly bool CopyToClipboard;
		internal readonly bool FromAgent;
		private readonly Size size;
		private readonly int fps, bitrate, colors;
		private readonly TaskCompletionSource<bool> started =
			new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		internal ScreenCapture Capture { get; private set; }
		internal Task<RecordingPreview> Completion { get; private set; }

		internal RecordingSession(string path, Size size, int fps, int bitrate, int colors, bool copy, bool fromAgent)
		{
			OutputPath = path;
			CopyToClipboard = copy;
			FromAgent = fromAgent;
			this.size = size;
			this.fps = fps;
			this.bitrate = bitrate;
			this.colors = colors;
		}

		internal Task Start(Rectangle region, bool includeCursor, Size previewBounds, bool previewEnabled)
		{
			Capture = new ScreenCapture(region, size, fps, includeCursor, previewBounds) { PreviewEnabled = previewEnabled };
			Completion = Task.Factory.StartNew(Record, CancellationToken.None,
				TaskCreationOptions.LongRunning, TaskScheduler.Default);
			return started.Task;
		}

		private RecordingPreview Record()
		{
			try
			{
				return string.Equals(Path.GetExtension(OutputPath), ".mp4", StringComparison.OrdinalIgnoreCase)
					? RecordVideo() : RecordGif();
			}
			catch (Exception ex)
			{
				started.TrySetException(ex);
				throw;
			}
		}

		private RecordingPreview RecordVideo()
		{
			using (var video = new Mp4Recording(OutputPath, size, fps, bitrate, !FromAgent))
			{
				Bitmap poster = null;
				try
				{
					Capture.Encode((sample, timestamp) =>
					{
						video.AddSample(sample, timestamp);
						if (poster == null)
						{
							poster = new Bitmap(sample);
							started.TrySetResult(true);
						}
					});
					video.Finish(Capture.ElapsedMilliseconds);
					return new RecordingPreview(new MediaSource(OutputPath), poster);
				}
				catch { poster?.Dispose(); throw; }
			}
		}

		private RecordingPreview RecordGif()
		{
			if (OutputPath == null)
			{
				using (var memory = new MemoryStream())
				{
					EncodeGif(memory);
					return new RecordingPreview(new MediaSource(memory));
				}
			}

			// An explicit MCP destination is the only file created during GIF capture.
			var output = new FileStream(OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536);
			try
			{
				using (output) EncodeGif(output);
			}
			catch
			{
				File.Delete(OutputPath);
				throw;
			}
			return new RecordingPreview(new MediaSource(OutputPath));
		}

		private void EncodeGif(Stream output)
		{
			var gif = new GifRecording(size, colors, output);
			Capture.Encode((sample, timestamp) =>
			{
				started.TrySetResult(true);
				gif.AddSample(sample, timestamp);
			});
			gif.FinishFrame(Capture.ElapsedMilliseconds);
		}

		public void Dispose() => Capture?.Dispose();
	}

	// GDI+ needs the GIF stream for the lifetime of the animated preview.
	internal sealed class RecordingPreview : IDisposable
	{
		private readonly Stream stream;
		internal MediaSource Source { get; }
		internal Image Image { get; }

		internal RecordingPreview(MediaSource source, Bitmap poster) { Source = source; Image = poster; }

		internal RecordingPreview(MediaSource source)
		{
			Source = source;
			stream = source.OpenRead();
			try { Image = Image.FromStream(stream); }
			catch { stream.Dispose(); throw; }
		}

		public void Dispose()
		{
			Image.Dispose();
			stream?.Dispose();
		}
	}
}
