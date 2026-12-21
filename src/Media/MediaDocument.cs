using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KGySoft.Drawing;
using KGySoft.Drawing.Imaging;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.FileProperties;

using PalGIF.Recording;

namespace PalGIF.Media
{
	internal sealed class MediaDocument
	{
		internal MediaSource Source { get; private set; }
		private string FilePath => Source.FilePath;
		internal Size Size { get; private set; }
		internal long SourceBytes { get; private set; }
		internal long DurationMs { get; private set; }
		internal long DurationTicks { get; private set; }
		internal bool IsGif => frameEnds != null;

		private long[] frameEnds;
		private long[] videoBoundaries;
		private AnimationMode loop = AnimationMode.Repeat;
		private RotateFlipType rotation;

		internal static Task<MediaDocument> Open(string path) => OpenSource(new MediaSource(path));

		internal static async Task<MediaDocument> OpenSource(MediaSource source)
		{
			var doc = new MediaDocument { Source = source, SourceBytes = source.Length };
			string extension = Path.GetExtension(source.FileName);
			if (string.Equals(extension, ".gif", StringComparison.OrdinalIgnoreCase))
			{
				using (var stream = source.OpenRead())
				using (var image = Image.FromStream(stream))
				{
					if (image.RawFormat.Guid != ImageFormat.Gif.Guid) throw new InvalidDataException("文件内容不是 GIF。");
					doc.Size = image.Size;
					int count = image.GetFrameCount(FrameDimension.Time);
					var ids = image.PropertyIdList;
					byte[] delays = ids.Contains(0x5100) ? image.GetPropertyItem(0x5100).Value : null;
					doc.frameEnds = new long[count];
					for (int i = 0; i < count; i++)
					{
						int delay = delays != null && delays.Length / 4 > i ? BitConverter.ToInt32(delays, i * 4) : 0;
						doc.DurationMs += delay > 0 ? delay * 10L : 100;
						doc.frameEnds[i] = doc.DurationMs;
					}
					doc.loop = AnimationMode.PlayOnce;
					doc.DurationTicks = doc.DurationMs * TimeSpan.TicksPerMillisecond;
					if (ids.Contains(0x5101))
					{
						int repeat = BitConverter.ToUInt16(image.GetPropertyItem(0x5101).Value, 0);
						doc.loop = repeat == 0 ? AnimationMode.Repeat : (AnimationMode)repeat;
					}
				}
			}
			else
			{
				if (!string.Equals(extension, ".mp4", StringComparison.OrdinalIgnoreCase))
					throw new InvalidDataException("请选择 GIF 或 MP4 文件。");
				var file = await StorageFile.GetFileFromPathAsync(doc.FilePath);
				var info = await file.Properties.GetVideoPropertiesAsync();
				var clip = await MediaClip.CreateFromFileAsync(file);
				doc.DurationMs = (long)Math.Ceiling(clip.OriginalDuration.TotalMilliseconds);
				doc.DurationTicks = clip.OriginalDuration.Ticks;
				bool rotated = info.Orientation == VideoOrientation.Rotate90 || info.Orientation == VideoOrientation.Rotate270;
				doc.rotation = info.Orientation == VideoOrientation.Rotate90 ? RotateFlipType.Rotate90FlipNone :
					info.Orientation == VideoOrientation.Rotate180 ? RotateFlipType.Rotate180FlipNone :
					info.Orientation == VideoOrientation.Rotate270 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone;
				doc.Size = rotated ? new Size((int)info.Height, (int)info.Width) : new Size((int)info.Width, (int)info.Height);
			}
			if (doc.DurationMs <= 0 || doc.Size.Width <= 0 || doc.Size.Height <= 0)
				throw new InvalidDataException("文件中没有可读取的画面。");
			return doc;
		}

		internal int GifIndex(long position)
		{
			int found = Array.BinarySearch(frameEnds, position + 1);
			return Math.Min(frameEnds.Length - 1, found < 0 ? ~found : found);
		}

		internal long[] ReadFrameBoundaries(CancellationToken token)
		{
			if (!IsGif)
				return videoBoundaries ?? (videoBoundaries = VideoFrameReader.ReadFrameBoundaries(FilePath, DurationTicks, token));
			var boundaries = new long[frameEnds.Length + 1];
			for (int i = 0; i < frameEnds.Length; i++)
				boundaries[i + 1] = frameEnds[i] * TimeSpan.TicksPerMillisecond;
			return boundaries;
		}

		private Size PreviewSize()
		{
			double ratio = Math.Min(1, Math.Min(350d / Size.Width, 160d / Size.Height));
			return new Size(Math.Max(1,(int)(Size.Width*ratio)), Math.Max(1,(int)(Size.Height*ratio)));
		}

		internal IFramePreview CreatePreviewReader(CancellationToken token)
		{
			if (IsGif) return new GifPreviewReader(this, PreviewSize(), frameEnds.Length, token);
			return VideoFrameReader.CreatePreview(FilePath, PreviewSize(), rotation);
		}

		internal Bitmap Preview(long ticks, CancellationToken token)
		{
			ticks = Math.Max(0, Math.Min(ticks, DurationTicks - 1));
			long position = ticks / TimeSpan.TicksPerMillisecond;
			var size = PreviewSize();
			if (!IsGif)
			{
				using (var video = VideoFrameReader.CreatePreview(FilePath, size, rotation))
					return video.AtTicks(ticks, size, token);
			}
			using (var stream = Source.OpenRead())
			using (var image = Image.FromStream(stream))
				return GifFrame(image, GifIndex(position), size, false);
		}

		internal static Bitmap GifFrame(Image image, int index, Size size, bool opaque)
		{
			image.SelectActiveFrame(FrameDimension.Time, index);
			var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
			using (var g = Graphics.FromImage(bitmap))
			{
				if (opaque) g.Clear(Color.White);
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				using (var attributes = new ImageAttributes())
				{
					attributes.SetWrapMode(WrapMode.TileFlipXY);
					g.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
				}
			}
			return bitmap;
		}

		// All export work runs on a worker thread, including lazy GIF frame enumeration.
		internal async Task<bool> Export(string destination, long startTicks, long endTicks, int percent, int fps, int bitrate,
			CancellationToken token, IProgress<int> progress, bool overwrite = true, CompressionPreset compression = null)
		{
			if (startTicks < 0 || endTicks > DurationTicks || endTicks <= startTicks) throw new ArgumentException("结束时间须晚于开始时间，并在素材时长以内。");
			long start = startTicks / TimeSpan.TicksPerMillisecond;
			long end = (endTicks + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond;
			if (percent < 1 || percent > 100 || fps < 1 || fps > 60 || bitrate < 100 || bitrate > 50000)
				throw new ArgumentOutOfRangeException("导出设置");
			destination = Path.GetFullPath(destination);
			if (string.Equals(destination, FilePath, StringComparison.OrdinalIgnoreCase))
				throw new IOException("请选择新的文件名，以保留源文件。");
			bool gifOutput = string.Equals(Path.GetExtension(destination), ".gif", StringComparison.OrdinalIgnoreCase);
			if (!gifOutput && !string.Equals(Path.GetExtension(destination), ".mp4", StringComparison.OrdinalIgnoreCase))
				throw new ArgumentException("输出格式须为 GIF 或 MP4。");
			if (compression != null && (gifOutput != IsGif || startTicks != 0 || endTicks != DurationTicks))
				throw new ArgumentException("压缩时须保留原格式和完整时长。");
			bool replace = overwrite && File.Exists(destination);
			string temp = Path.Combine(Path.GetDirectoryName(destination), ".palgif-" + Guid.NewGuid().ToString("N") + Path.GetExtension(destination));
			var size = new Size(Math.Max(1, Size.Width * percent / 100), Math.Max(1, Size.Height * percent / 100));
			token.ThrowIfCancellationRequested();
			try
			{
				if (gifOutput)
					WriteGif(temp, start, end, size, fps, token, progress, compression);
				else if (IsGif)
					GifToVideo(temp, start, end, size, bitrate, token, progress);
				else
					await EditVideo(temp, startTicks, endTicks, size, bitrate, token, progress, compression);
				token.ThrowIfCancellationRequested();
				// Leave any existing destination intact when re-encoding saves no space.
				if (compression != null && new FileInfo(temp).Length >= SourceBytes) return false;
				if (replace && File.Exists(destination)) File.Replace(temp, destination, null);
				else File.Move(temp, destination);
				progress?.Report(100);
				return true;
			}
			finally { if (File.Exists(temp)) File.Delete(temp); }
		}

		private void WriteGif(string path, long start, long end, Size size, int fps, CancellationToken token, IProgress<int> progress,
			CompressionPreset compression)
		{
			var times = FrameTimes(start, end, fps);
			using (var stream = IsGif ? Source.OpenRead() : null)
			using (var image = IsGif ? Image.FromStream(stream) : null)
			using (var video = IsGif ? null : new VideoFrameReader(FilePath, start, rotation))
			using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
			{
				var frames = GifFrames(image, video, times, size, start, end, token, progress);
				var config = new AnimatedGifConfiguration(frames, FrameDelays(times, start, end)) { AnimationMode = loop };
				if (compression != null)
				{
					config.Quantizer = OptimizedPaletteQuantizer.Wu(compression.GifColors);
					config.DeltaTolerance = compression.DeltaTolerance;
				}
				GifEncoder.EncodeAnimation(config, output);
			}
		}

		private void GifToVideo(string path, long start, long end, Size size, int bitrate, CancellationToken token, IProgress<int> progress)
		{
			// The H.264 encoder samples at its declared rate. Choose a grid that
			// includes the GIF's original delay boundaries (one tick is 10 ms).
			int first = GifIndex(start);
			long step = Gcd(1000, end - start);
			for (int i = first; i < frameEnds.Length && frameEnds[i] < end; i++)
				step = Gcd(step, frameEnds[i] - start);
			int fps = (int)Math.Min(100, 1000 / step);
			using (var stream = Source.OpenRead())
			using (var image = Image.FromStream(stream))
			using (var writer = new Mp4Recording(path, size, fps, bitrate))
			{
				long sample = 0;
				for (int i = first; i < frameEnds.Length; i++)
				{
					long until = Math.Min(frameEnds[i], end) - start;
					using (var frame = GifFrame(image, i, size, true))
					{
						while (sample * 1000 < until * fps)
						{
							token.ThrowIfCancellationRequested();
							writer.AddSample(frame, (sample * 1000 + fps / 2) / fps);
							sample++;
						}
					}
					progress?.Report((int)(until * 100 / (end - start)));
					if (frameEnds[i] >= end) break;
				}
				writer.Finish(end - start);
			}
		}

		private static long Gcd(long a, long b)
		{
			while (b != 0) { long remainder = a % b; a = b; b = remainder; }
			return a;
		}

		private IEnumerable<long> FrameTimes(long start, long end, int fps)
		{
			yield return start;
			if (IsGif)
			{
				for (int i = GifIndex(start); i < frameEnds.Length && frameEnds[i] < end; i++)
					yield return frameEnds[i];
			}
			else
			{
				for (long i = 1; ; i++)
				{
					long time = start + (i * 1000 + fps / 2) / fps;
					if (time >= end) yield break;
					yield return time;
				}
			}
		}

		private static IEnumerable<TimeSpan> FrameDelays(IEnumerable<long> times, long start, long end)
		{
			long previous = 0;
			foreach (long boundary in times.Skip(1).Concat(new[] { end }))
			{
				long tick = Math.Max(previous + 1, (boundary - start + 5) / 10);
				yield return TimeSpan.FromMilliseconds((tick - previous) * 10);
				previous = tick;
			}
		}

		private IEnumerable<IReadableBitmapData> GifFrames(Image image, VideoFrameReader video, IEnumerable<long> times,
			Size size, long start, long end, CancellationToken token, IProgress<int> progress)
		{
			foreach (long time in times)
			{
				token.ThrowIfCancellationRequested();
				using (var frame = IsGif ? GifFrame(image, GifIndex(time), size, false)
					: video.At(time, size, token))
				using (var data = frame.GetReadableBitmapData())
					yield return data;
				progress?.Report((int)((time - start) * 100 / (end - start)));
			}
		}

		private async Task EditVideo(string path, long startTicks, long endTicks, Size size, int bitrate, CancellationToken token,
			IProgress<int> progress, CompressionPreset compression)
		{
			var source = await StorageFile.GetFileFromPathAsync(FilePath);
			var original = await MediaEncodingProfile.CreateFromFileAsync(source);
			var transcoder = new MediaTranscoder { TrimStartTime = TimeSpan.FromTicks(startTicks), AlwaysReencode = true };
			if (endTicks < DurationTicks) transcoder.TrimStopTime = TimeSpan.FromTicks(endTicks);
			var track = original.Video;
			if (compression != null)
				bitrate = compression.TargetKbps(SourceBytes, DurationMs, track.Bitrate, original.Audio?.Bitrate ?? 0);
			bool copyAudio = compression != null && string.Equals(original.Audio?.Subtype, MediaEncodingSubtypes.Aac, StringComparison.OrdinalIgnoreCase);
			// A transcoder can round a trim to a keyframe. Encode the selected presentation
			// samples explicitly, with the first sample starting at zero in the new file.
			string audio = null;
			string encodedPath = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".mp4");
			try
			{
				if (original.Audio != null && !copyAudio)
				{
					var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(path));
					var audioFile = await folder.CreateFileAsync(Guid.NewGuid().ToString("N") + ".m4a", CreationCollisionOption.FailIfExists);
					audio = audioFile.Path;
					var audioJob = await transcoder.PrepareFileTranscodeAsync(source, audioFile,
						MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High)).AsTask(token);
					if (!audioJob.CanTranscode) throw new IOException("无法导出音轨（" + audioJob.FailureReason + "）。");
					await audioJob.TranscodeAsync().AsTask(token);
				}
				int fps = track.FrameRate.Denominator == 0 ? 30 : Math.Max(1, (int)Math.Round((double)track.FrameRate.Numerator / track.FrameRate.Denominator));
				long[] boundaries = ReadFrameBoundaries(token);
				int first = Array.BinarySearch(boundaries, startTicks);
				if (first < 0) first = ~first - 1;
				int last = Array.BinarySearch(boundaries, endTicks);
				if (last < 0) last = ~last;
				using (var frames = new VideoFrameReader(FilePath, startTicks / TimeSpan.TicksPerMillisecond, rotation))
				using (var writer = new Mp4Recording(encodedPath, size, fps, bitrate))
				{
					// Feed the H.264 encoder a regular clock so it cannot resample VFR input.
					for (int i = first; i < last; i++)
					{
						long time = Math.Max(startTicks, boundaries[i]);
						using (var frame = frames.AtTicks(time, size, token))
							writer.AddSampleAtTicks(frame, (i - first) * TimeSpan.TicksPerSecond / fps);
						progress?.Report((int)((time - startTicks) * 95 / (endTicks - startTicks)));
					}
					writer.FinishAtTicks((last - first) * TimeSpan.TicksPerSecond / fps);
				}
				VideoClipMuxer.Write(path, encodedPath, copyAudio ? FilePath : audio, boundaries, first, last, startTicks, endTicks, token);
			}
			finally
			{
				if (File.Exists(encodedPath)) File.Delete(encodedPath);
				if (audio != null && File.Exists(audio)) File.Delete(audio);
			}
		}
	}
}
