using System;
using System.IO;

namespace PalGIF.Media
{
	// Each consumer gets an independent cursor. An editor can keep using a GIF
	// after the recording preview has been replaced and disposed.
	internal sealed class MediaSource
	{
		private readonly ArraySegment<byte> data;
		internal string FilePath { get; }
		internal string FileName { get; }
		internal bool InMemory => data.Array != null;
		internal bool Available => InMemory || File.Exists(FilePath);
		internal long Length => InMemory ? data.Count : new FileInfo(FilePath).Length;

		internal MediaSource(string path)
		{
			FilePath = Path.GetFullPath(path);
			FileName = Path.GetFileName(FilePath);
		}

		internal MediaSource(MemoryStream gif)
		{
			if (!gif.TryGetBuffer(out data)) throw new ArgumentException(nameof(gif));
			FileName = "PalGIF-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".gif";
		}

		internal Stream OpenRead()
		{
			if (InMemory) return new MemoryStream(data.Array, data.Offset, data.Count, false);
			return new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		}
	}
}
