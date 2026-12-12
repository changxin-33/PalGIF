using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using PalGIF.Media;

namespace PalGIF.Interop
{
	internal static class RecordingTransfer
	{
		internal static DataObject DragData(MediaSource source)
		{
			if (!source.InMemory)
				return new DataObject(DataFormats.FileDrop, new[] { source.FilePath });

			// FILEGROUPDESCRIPTORW with one FILEDESCRIPTORW. Explorer creates the
			// file at the drop destination using the corresponding FileContents.
			var descriptor = new MemoryStream();
			using (var writer = new BinaryWriter(descriptor, Encoding.Unicode, true))
			{
				writer.Write(1);
				writer.Write(0x04 | 0x40); // FD_ATTRIBUTES | FD_FILESIZE
				writer.Write(new byte[32]); // CLSID, SIZEL, POINTL
				writer.Write((int)FileAttributes.Normal);
				writer.Write(new byte[24]); // creation, access and write times
				writer.Write(0);
				writer.Write((uint)source.Length);
				writer.Write(Encoding.Unicode.GetBytes(source.FileName.PadRight(260, '\0')));
			}
			descriptor.Position = 0;
			var data = new DataObject();
			data.SetData("FileGroupDescriptorW", false, descriptor);
			data.SetData("FileContents", false, source.OpenRead());
			return data;
		}

		internal static DataObject ClipboardData(MediaSource source)
		{
			var data = new DataObject();
			if (source.InMemory) data.SetData("image/gif", false, source.OpenRead());
			data.SetData(DataFormats.Html, false, HtmlImage(source));
			return data;
		}

		private static MemoryStream HtmlImage(MediaSource source)
		{
			// CF_HTML offsets are measured in bytes. All markup and the URL are ASCII.
			const string header = "Version:1.0\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
			const string before = "<html><body><!--StartFragment-->";
			const string after = "<!--EndFragment--></body></html>";
			int start = string.Format(header, 0, 0, 0, 0).Length;
			long payload = source.InMemory ? (source.Length + 2) / 3 * 4 : 0;
			var html = new MemoryStream(checked((int)payload + 256));
			html.Position = start;
			using (var writer = new StreamWriter(html, Encoding.ASCII, 4096, true))
			{
				writer.Write(before);
				writer.Write("<img src=\"");
				if (source.InMemory)
				{
					writer.Write("data:image/gif;base64,");
					// Avoid an additional full-size Base64 string on the x86 heap.
					using (var input = source.OpenRead())
					{
						byte[] chunk = new byte[3 * 8192];
						char[] encoded = new char[4 * 8192];
						int count;
						while ((count = input.Read(chunk, 0, chunk.Length)) > 0)
							writer.Write(encoded, 0, Convert.ToBase64CharArray(chunk, 0, count, encoded, 0));
					}
				}
				else writer.Write(new Uri(source.FilePath).AbsoluteUri);
				writer.Write("\">");
				writer.Write(after);
				writer.Flush();
				long end = html.Length;
				html.WriteByte(0);
				html.Position = 0;
				writer.Write(header, start, end, start + before.Length, end - after.Length);
			}
			html.Position = 0;
			return html;
		}
	}
}
