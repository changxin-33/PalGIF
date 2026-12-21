using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;

namespace PalGIF.Media
{
	// A full, opaque GIF image can be decoded independently with the file's
	// screen descriptor and global palette. Leave compositing to GDI+ otherwise.
	internal sealed class GifFrameIndex
	{
		private readonly byte[] header;
		private readonly (long Offset, int Length)[] frames;

		private GifFrameIndex(byte[] header, int count)
		{
			this.header = header;
			frames = new (long, int)[count];
		}

		private static int PaletteBytes(int flags) => (flags & 128) == 0 ? 0 : 3 * (2 << (flags & 7));

		internal static GifFrameIndex TryCreate(Stream stream, Size canvas, int count, CancellationToken token)
		{
			if (count < 2) return null;
			using (var input = new BinaryReader(stream, Encoding.ASCII, true))
			{
				try
				{
					stream.Position = 10;
					int headerLength = 13 + PaletteBytes(input.ReadByte());
					stream.Position = 0;
					var index = new GifFrameIndex(input.ReadBytes(headerLength), count);
					byte[] scratch = new byte[255];
					int frame = 0;
					while (frame < count)
					{
						token.ThrowIfCancellationRequested();
						long start = stream.Position;
						int marker = input.ReadByte();
						if (marker == 0x21)
						{
							// A transparent frame can depend on every preceding frame.
							if (input.ReadByte() == 0xf9)
							{
								if (input.ReadByte() != 4 || (input.ReadByte() & 1) != 0) return null;
								input.ReadUInt16();
								input.ReadByte();
								if (input.ReadByte() != 0) return null;
								continue;
							}
						}
						else if (marker == 0x2c)
						{
							if (input.ReadUInt32() != 0 || input.ReadUInt16() != canvas.Width ||
								input.ReadUInt16() != canvas.Height) return null;
							int palette = PaletteBytes(input.ReadByte());
							if (palette != 0) stream.Position += palette;
							input.ReadByte(); // LZW minimum code size
						}
						else return null;

						// Both extensions and compressed image data use length-prefixed sub-blocks.
						int length;
						while ((length = input.ReadByte()) != 0)
							if (input.Read(scratch, 0, length) != length) return null;
						if (marker == 0x2c)
							index.frames[frame++] = (start, checked((int)(stream.Position - start)));
					}
					return index;
				}
				catch (EndOfStreamException) { return null; }
				finally { stream.Position = 0; }
			}
		}

		internal Bitmap Decode(Stream stream, int index, Size size)
		{
			var frame = frames[index];
			var bytes = new byte[checked(header.Length + frame.Length + 1)];
			header.CopyTo(bytes, 0);
			stream.Position = frame.Offset;
			int read = 0;
			while (read < frame.Length)
			{
				int n = stream.Read(bytes, header.Length + read, frame.Length - read);
				if (n == 0) throw new EndOfStreamException();
				read += n;
			}
			bytes[bytes.Length - 1] = 0x3b; // GIF trailer
			using (var input = new MemoryStream(bytes, false))
			using (var image = Image.FromStream(input))
				return MediaDocument.GifFrame(image, 0, size, false);
		}
	}
}
