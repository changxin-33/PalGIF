using System;

namespace PalGIF.Media
{
	internal sealed class CompressionPreset
	{
		internal static readonly CompressionPreset[] Levels = {
			new CompressionPreset("轻度", 128, 2, 80),
			new CompressionPreset("均衡", 64, 5, 55),
			new CompressionPreset("强力", 32, 10, 35),
			new CompressionPreset("极限", 16, 16, 20)
		};

		private readonly string name;
		internal int GifColors { get; }
		internal byte DeltaTolerance { get; }
		internal int VideoBitratePercent { get; }

		private CompressionPreset(string name, int colors, byte tolerance, int bitratePercent)
		{
			this.name = name;
			GifColors = colors;
			DeltaTolerance = tolerance;
			VideoBitratePercent = bitratePercent;
		}

		internal int TargetKbps(long bytes, long durationMs, uint videoBps, uint audioBps)
		{
			// Some MP4 headers report the encoder's requested rate or no rate at all.
			double totalKbps = bytes * 8d / durationMs;
			double videoKbps = totalKbps - audioBps / 1000d;
			if (videoKbps <= 0) videoKbps = totalKbps;
			if (videoBps > 0) videoKbps = Math.Min(videoKbps, videoBps / 1000d);
			return (int)Math.Max(1, Math.Min(50000, videoKbps * VideoBitratePercent / 100));
		}

		public override string ToString() => name;
	}
}
