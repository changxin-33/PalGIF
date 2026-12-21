using System;
using System.IO;
using System.Threading;
using SharpDX.MediaFoundation;

namespace PalGIF.Media
{
	internal static class VideoClipMuxer
	{
		// The recorder produces low-latency H.264 in presentation order. Copy the
		// compressed samples, restoring the source timing without another encode.
		internal static void Write(string path, string videoPath, string audioPath, long[] boundaries,
			int first, int last, long start, long end, CancellationToken token)
		{
			MediaFactory.Startup(MediaFactory.Version, 0);
			try
			{
				using (var video = new SourceReader(videoPath))
				using (var audio = audioPath == null ? null : new SourceReader(audioPath))
				using (var output = MediaFactory.CreateSinkWriterFromURL(path, null, null))
				{
					// The audio source may be the original MP4. Don't buffer its video track.
					if (audio != null)
					{
						audio.SetStreamSelection(SourceReaderIndex.AllStreams, false);
						audio.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);
					}
					int videoStream = AddTrack(output, video, SourceReaderIndex.FirstVideoStream);
					int audioStream = audio == null ? -1 : AddTrack(output, audio, SourceReaderIndex.FirstAudioStream);
					output.BeginWriting();
					Sample sound = null;
					try
					{
						if (audio != null) sound = Next(audio, SourceReaderIndex.FirstAudioStream, token);
						for (int i = first; i < last; i++)
						{
							long time = Math.Max(start, boundaries[i]) - start;
							long until = Math.Min(end, boundaries[i + 1]) - start;
							using (var frame = Next(video, SourceReaderIndex.FirstVideoStream, token))
							{
								if (frame == null) throw new InvalidDataException("编码后的视频帧数与所选范围不符。");
								frame.SampleTime = time;
								frame.SampleDuration = until - time;
								frame.Set(SampleAttributeKeys.DecodeTimestamp, time);
								output.WriteSample(videoStream, frame);
							}
							while (sound != null && sound.SampleTime < until)
							{
								sound.SampleDuration = Math.Min(sound.SampleDuration, end - start - sound.SampleTime);
								output.WriteSample(audioStream, sound);
								sound.Dispose();
								sound = null;
								sound = Next(audio, SourceReaderIndex.FirstAudioStream, token);
							}
						}
					}
					finally { sound?.Dispose(); }
					output.Finalize();
				}
			}
			finally { MediaFactory.Shutdown(); }
		}

		private static int AddTrack(SinkWriter output, SourceReader source, SourceReaderIndex track)
		{
			using (var type = source.GetNativeMediaType(track, 0))
			{
				output.AddStream(type, out int index);
				output.SetInputMediaType(index, type, null);
				return index;
			}
		}

		private static Sample Next(SourceReader reader, SourceReaderIndex stream, CancellationToken token)
		{
			while (true)
			{
				token.ThrowIfCancellationRequested();
				var sample = reader.ReadSample(stream, 0, out _, out var flags, out _);
				if ((flags & SourceReaderFlags.Error) != 0)
				{
					sample?.Dispose();
					throw new InvalidDataException("无法读取编码后的媒体数据。");
				}
				if (sample != null || (flags & SourceReaderFlags.Endofstream) != 0) return sample;
			}
		}
	}
}
