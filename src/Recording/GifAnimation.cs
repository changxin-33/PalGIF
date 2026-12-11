using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using KGySoft.Drawing.Imaging;

namespace PalGIF.Recording
{
	public class GifAnimation
	{
		public bool OpenOK
		{
			get
			{
				return this.m_Open;
			}
		}

		public int ImageCount
		{
			get
			{
				return this.m_GraphicControlExtension.Count;
			}
		}

		public Image Image
		{
			get
			{
				if (this.m_GraphicControlExtension.Count == 0)
				{
					return null;
				}
				MemoryStream memoryStream = new MemoryStream();
				memoryStream.Position = 0L;
				byte[] @byte = this.m_Header.GetByte();
				memoryStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_LogicalScreen.GetByte();
				memoryStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_GlobalColorTable.GetByte();
				memoryStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_ApplicationExtension.GetByte();
				memoryStream.Write(@byte, 0, @byte.Length);
				for (int num = 0; num != this.m_GraphicControlExtension.Count; num++)
				{
					@byte = this.m_GraphicControlExtension[num].GetByte();
					memoryStream.Write(@byte, 0, @byte.Length);
				}
				for (int num2 = 0; num2 != this.m_ExtensionIntroducer.Count; num2++)
				{
					@byte = this.m_ExtensionIntroducer[num2].GetByte();
					memoryStream.Write(@byte, 0, @byte.Length);
				}
				memoryStream.WriteByte(59);
				return Image.FromStream(memoryStream);
			}
		}

		public GifAnimation(string p_GifFileName)
		{
			FileStream fileStream = new FileStream(p_GifFileName, FileMode.Open);
			byte[] array = new byte[fileStream.Length];
			fileStream.Read(array, 0, array.Length);
			fileStream.Close();
			this.m_Header = new GifAnimation.Header(array, ref this.m_Index, ref this.m_Open);
			if (!this.m_Open)
			{
				return;
			}
			this.m_LogicalScreen = new GifAnimation.LogicalScreen(array, ref this.m_Index, ref this.m_Open);
			if (!this.m_Open)
			{
				return;
			}
			this.m_GlobalColorTable = new GifAnimation.ColorTable(this.m_LogicalScreen.GlobalPal, this.m_LogicalScreen.GlobalColorSize, array, ref this.m_Index, ref this.m_Open);
			if (!this.m_Open)
			{
				return;
			}
			this.m_Open = false;
			byte b;
			for (;;)
			{
				b = array[this.m_Index];
				if (b != 33)
				{
					break;
				}
				this.m_Index += 2;
				byte b2 = array[this.m_Index - 1];
				if (b2 != 249)
				{
					switch (b2)
					{
					case 254:
						this.m_ExtensionIntroducer.Add(new GifAnimation.ExtensionIntroducer(array, ref this.m_Index, ref this.m_Open));
						if (!this.m_Open)
						{
							return;
						}
						continue;
					case 255:
						this.m_ApplicationExtension = new GifAnimation.ApplicationExtension(array, ref this.m_Index, ref this.m_Open);
						if (!this.m_Open)
						{
							return;
						}
						continue;
					}
					goto Block_7;
				}
				this.m_GraphicControlExtension.Add(new GifAnimation.GraphicControlExtension(array, ref this.m_Index, ref this.m_Open));
				if (!this.m_Open)
				{
					return;
				}
			}
			if (b != 59)
			{
				this.m_Open = false;
				MessageBox.Show(array[this.m_Index].ToString("X02"), this.m_Index.ToString());
				return;
			}
			this.m_Open = true;
			return;
			Block_7:
			MessageBox.Show(array[this.m_Index - 1].ToString("X02"));
		}

		public GifAnimation(ushort p_Width, ushort p_Height)
		{
			this.m_Header = new GifAnimation.Header();
			this.m_LogicalScreen = new GifAnimation.LogicalScreen(p_Width, p_Height);
			this.m_ApplicationExtension = new GifAnimation.ApplicationExtension();
		}

		private static GraphicControlExtension ReadEncodedFrame(byte[] bytes, out ColorTable palette)
		{
			int index = 6;
			bool valid = false;
			var screen = new LogicalScreen(bytes, ref index, ref valid);
			palette = new ColorTable(screen.GlobalPal, screen.GlobalColorSize, bytes, ref index, ref valid);
			while (bytes[index] == 0x21 && bytes[index + 1] != 0xf9)
			{
				index += 2;
				while (bytes[index] != 0) index += 1 + bytes[index];
				index++;
			}
			GraphicControlExtension frame;
			if (bytes[index] == 0x21)
			{
				index += 2;
				frame = new GraphicControlExtension(bytes, ref index, ref valid);
			}
			else frame = new GraphicControlExtension(new ImageDescriptor(bytes, ref index, ref valid));
			if (!valid) throw new InvalidDataException("Invalid GIF frame from the bitmap encoder.");
			if (frame.UserColorTable) palette = frame.ColorTable;
			return frame;
		}

		private GraphicControlExtension GetGraphicsControl(Image image, ushort delay, bool useGlobalPalette, DisposalMethod disposal)
		{
			using (var stream = new MemoryStream())
			{
				image.Save(stream, ImageFormat.Gif);
				var frame = ReadEncodedFrame(stream.GetBuffer(), out var palette);
				while (palette.ColorTableList.Count < 256) palette.ColorTableList.Add(Color.Black);
				if (m_GlobalColorTable == null) m_GlobalColorTable = palette;
				frame.UserColorTable = !useGlobalPalette;
				frame.ColorTable = useGlobalPalette ? new ColorTable() : palette;
				frame.TransparentColorFlag = true;
				frame.TransparentColorIndex = 16;
				frame.DelayTime = delay;
				frame.Disposal = disposal;
				return frame;
			}
		}

		private GraphicControlExtension EncodePatch(IReadableBitmapData patch)
		{
			using (var stream = new MemoryStream())
			{
				using (var encoder = new GifEncoder(stream, patch.Size) { GlobalPalette = patch.Palette })
					encoder.AddImage(patch, Point.Empty, 1, GifGraphicDisposalMethod.DoNotDispose);
				var frame = ReadEncodedFrame(stream.GetBuffer(), out var palette);
				if (m_GlobalColorTable == null)
				{
					m_GlobalColorTable = palette;
					m_LogicalScreen.GlobalColorSize = palette.ColorTableList.Count;
				}
				bool local = !System.Linq.Enumerable.SequenceEqual(m_GlobalColorTable.ColorTableList, palette.ColorTableList);
				frame.UserColorTable = local;
				if (local) frame.UserColorTableNumb = palette.ColorTableList.Count;
				frame.ColorTable = local ? palette : new ColorTable();
				return frame;
			}
		}

		internal bool AddScreenRegion(IReadableBitmapData indexed, IReadableBitmapData alternative, Point location)
		{
			var frame = EncodePatch(indexed);
			bool useAlternative = false;
			if (alternative != null)
			{
				var candidate = EncodePatch(alternative);
				useAlternative = candidate.EncodedSize < frame.EncodedSize;
				if (useAlternative) frame = candidate;
			}
			frame.Point = location;
			m_GraphicControlExtension.Add(frame);
			return useAlternative;
		}

		internal void SetLastScreenFrameDuration(long centiseconds)
		{
			var frame = this.m_GraphicControlExtension[this.ImageCount - 1];
			while (centiseconds > ushort.MaxValue)
			{
				frame.DelayTime = ushort.MaxValue;
				centiseconds -= ushort.MaxValue;
				// Replaying the same patch preserves the canvas for another delay block.
				frame = frame.CopyForHold();
				this.m_GraphicControlExtension.Add(frame);
			}
			frame.DelayTime = (ushort)centiseconds;
		}

		public void AddImage(Image p_Image, ushort p_DelayTime, bool p_UserColorTable, GifAnimation.DisposalMethod p_Disposal)
		{
			GifAnimation.GraphicControlExtension graphicsControl = this.GetGraphicsControl(p_Image, p_DelayTime, p_UserColorTable, p_Disposal);
			if (graphicsControl != null)
			{
				this.m_GraphicControlExtension.Add(graphicsControl);
			}
		}

		public void RemoveImage(int p_Index)
		{
			if (p_Index > this.m_GraphicControlExtension.Count - 1)
			{
				return;
			}
			this.m_GraphicControlExtension.RemoveAt(p_Index);
		}

		public void InsertImage(Image p_Image, ushort p_DelayTime, bool p_UserColorTable, int p_Index, GifAnimation.DisposalMethod p_Disposal)
		{
			if (p_Index > this.m_GraphicControlExtension.Count - 1)
			{
				return;
			}
			GifAnimation.GraphicControlExtension graphicsControl = this.GetGraphicsControl(p_Image, p_DelayTime, p_UserColorTable, p_Disposal);
			if (graphicsControl != null)
			{
				this.m_GraphicControlExtension.Insert(p_Index, graphicsControl);
			}
		}

		public void SetImageTime(int p_Index, ushort p_DelayTime)
		{
			if (p_Index > this.m_GraphicControlExtension.Count - 1)
			{
				return;
			}
			this.m_GraphicControlExtension[p_Index].DelayTime = p_DelayTime;
		}

		public void SetImageLocatch(int p_Index, Point p_Point)
		{
			if (p_Index > this.m_GraphicControlExtension.Count - 1)
			{
				return;
			}
			this.m_GraphicControlExtension[p_Index].Point = p_Point;
		}

		public void SetImageDisposalMethod(int p_Index, GifAnimation.DisposalMethod p_DisposalMethod)
		{
			if (p_Index > this.m_GraphicControlExtension.Count - 1)
			{
				return;
			}
			this.m_GraphicControlExtension[p_Index].Disposal = p_DisposalMethod;
		}

		public void SaveFile(string p_FileName)
		{
			if (this.m_GraphicControlExtension.Count == 0)
			{
				return;
			}
			using (var fileStream = new FileStream(p_FileName, FileMode.Create))
			{
				byte[] @byte = this.m_Header.GetByte();
				fileStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_LogicalScreen.GetByte();
				fileStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_GlobalColorTable.GetByte();
				fileStream.Write(@byte, 0, @byte.Length);
				@byte = this.m_ApplicationExtension.GetByte();
				fileStream.Write(@byte, 0, @byte.Length);
				for (int num = 0; num != this.m_GraphicControlExtension.Count; num++)
				{
					@byte = this.m_GraphicControlExtension[num].GetByte();
					fileStream.Write(@byte, 0, @byte.Length);
				}
				for (int num2 = 0; num2 != this.m_ExtensionIntroducer.Count; num2++)
				{
					@byte = this.m_ExtensionIntroducer[num2].GetByte();
					fileStream.Write(@byte, 0, @byte.Length);
				}
				fileStream.WriteByte(59);
			}
		}

		private Stream GetImage(Stream m_Stream, int p_Index)
		{
			if (p_Index < 0 || p_Index > this.ImageCount)
			{
				return null;
			}
			m_Stream.Position = 0L;
			byte[] @byte = this.m_Header.GetByte();
			m_Stream.Write(@byte, 0, @byte.Length);
			@byte = this.m_LogicalScreen.GetByte();
			m_Stream.Write(@byte, 0, @byte.Length);
			@byte = this.m_GlobalColorTable.GetByte();
			m_Stream.Write(@byte, 0, @byte.Length);
			@byte = this.m_ApplicationExtension.GetByte();
			m_Stream.Write(@byte, 0, @byte.Length);
			@byte = this.m_GraphicControlExtension[p_Index].GetByte();
			m_Stream.Write(@byte, 0, @byte.Length);
			for (int num = 0; num != this.m_ExtensionIntroducer.Count; num++)
			{
				@byte = this.m_ExtensionIntroducer[num].GetByte();
				m_Stream.Write(@byte, 0, @byte.Length);
			}
			m_Stream.WriteByte(59);
			return m_Stream;
		}

		public Image GetImage(int p_Index)
		{
			MemoryStream stream = new MemoryStream();
			return Image.FromStream(this.GetImage(stream, p_Index));
		}

		public void GetImage(int p_Index, string p_FileName)
		{
			FileStream fileStream = new FileStream(p_FileName, FileMode.Create);
			this.GetImage(fileStream, p_Index);
			fileStream.Close();
		}

		public static Bitmap ToImageGif(Bitmap p_MyBitMap, Color p_Transparent)
		{
			int width = p_MyBitMap.Width;
			int height = p_MyBitMap.Height;
			MemoryStream memoryStream = new MemoryStream();
			p_MyBitMap.Save(memoryStream, ImageFormat.Gif);
			Bitmap bitmap = (Bitmap)Image.FromStream(memoryStream);
			memoryStream.Dispose();
			ColorPalette palette = bitmap.Palette;
			palette.Entries[16] = Color.FromArgb((int)palette.Entries[16].A, (int)p_Transparent.R, (int)p_Transparent.G, (int)p_Transparent.B);
			BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format8bppIndexed);
			byte[] array = new byte[bitmapData.Stride * bitmapData.Height];
			Marshal.Copy(bitmapData.Scan0, array, 0, bitmapData.Stride * bitmapData.Height);
			Bitmap bitmap2 = new Bitmap(width, height, PixelFormat.Format32bppArgb);
			Graphics graphics = Graphics.FromImage(bitmap2);
			graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
			graphics.PixelOffsetMode = PixelOffsetMode.Half;
			graphics.DrawImage(p_MyBitMap, new Rectangle(0, 0, width, height));
			graphics.Dispose();
			BitmapData bitmapData2 = bitmap2.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			byte[] array2 = new byte[bitmapData2.Stride * bitmapData.Height];
			Marshal.Copy(bitmapData2.Scan0, array2, 0, bitmapData2.Stride * bitmapData2.Height);
			Color color = Color.Transparent;
			int num = p_Transparent.ToArgb();
			for (int num2 = 0; num2 != height; num2++)
			{
				int num3 = num2 * bitmapData2.Stride;
				int num4 = num2 * bitmapData.Stride;
				for (int num5 = 0; num5 != width; num5++)
				{
					int num6 = num5 * 4;
					color = Color.FromArgb((int)array2[num3 + num6 + 3], (int)array2[num3 + num6 + 2], (int)array2[num3 + num6 + 1], (int)array2[num3 + num6]);
					if (color.A == 0 || color.ToArgb() == num)
					{
						array[num4 + num5] = 16;
					}
				}
			}
			bitmap2.UnlockBits(bitmapData2);
			bitmap2.Dispose();
			Marshal.Copy(array, 0, bitmapData.Scan0, array.Length);
			bitmap.UnlockBits(bitmapData);
			bitmap.Palette = palette;
			return bitmap;
		}

		private GifAnimation.Header m_Header;

		private GifAnimation.LogicalScreen m_LogicalScreen;

		private GifAnimation.ColorTable m_GlobalColorTable;

		private IList<GifAnimation.ExtensionIntroducer> m_ExtensionIntroducer = new List<GifAnimation.ExtensionIntroducer>();

		private GifAnimation.ApplicationExtension m_ApplicationExtension;

		private IList<GifAnimation.GraphicControlExtension> m_GraphicControlExtension = new List<GifAnimation.GraphicControlExtension>();

		private int m_Index;

		private bool m_Open;

		public enum DisposalMethod
		{
			NoDisposalMethod,

			NoDisposalImage,

			RestoreBackgroundColor,

			RestoreFrontState,

			Null
		}

		private class Header
		{
			public Header(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				if (p_Byte[0] != this._Signature[0] || p_Byte[1] != this._Signature[1] || p_Byte[2] != this._Signature[2])
				{
					return;
				}
				this._Version[0] = p_Byte[3];
				this._Version[1] = p_Byte[4];
				this._Version[2] = p_Byte[5];
				p_Index += 6;
				p_Open = true;
			}

			public Header()
			{
			}

			public string Version
			{
				get
				{
					return Encoding.ASCII.GetString(this._Version);
				}
				set
				{
					if (value == "87a")
					{
						this._Version[1] = 55;
					}
				}
			}

			public byte[] GetByte()
			{
				return new byte[]
				{
					this._Signature[0],
					this._Signature[1],
					this._Signature[2],
					this._Version[0],
					this._Version[1],
					this._Version[2]
				};
			}

			private byte[] _Signature = new byte[]
			{
				71,
				73,
				70
			};

			private byte[] _Version = new byte[]
			{
				56,
				57,
				97
			};
		}

		private class LogicalScreen
		{
			public LogicalScreen(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				this._Width[0] = p_Byte[p_Index];
				this._Width[1] = p_Byte[p_Index + 1];
				this._Height[0] = p_Byte[p_Index + 2];
				this._Height[1] = p_Byte[p_Index + 3];
				this._BitArray[0] = p_Byte[p_Index + 4];
				this._Blackground = p_Byte[p_Index + 5];
				this._PixelAspectRadio = p_Byte[p_Index + 6];
				p_Index += 7;
				p_Open = true;
			}

			public LogicalScreen(ushort p_Width, ushort p_Height)
			{
				this.Width = p_Width;
				this.Height = p_Height;
				this._Blackground = 0;
				this._PixelAspectRadio = 0;
				this._BitArray[0] = 135;
			}

			public ushort Width
			{
				get
				{
					return BitConverter.ToUInt16(this._Width, 0);
				}
				set
				{
					this._Width = BitConverter.GetBytes(value);
				}
			}

			public ushort Height
			{
				get
				{
					return BitConverter.ToUInt16(this._Height, 0);
				}
				set
				{
					this._Height = BitConverter.GetBytes(value);
				}
			}

			public byte Blackground
			{
				get
				{
					return this._Blackground;
				}
				set
				{
					this._Blackground = value;
				}
			}

			public byte PixelAspectRadio
			{
				get
				{
					return this._PixelAspectRadio;
				}
				set
				{
					this._PixelAspectRadio = value;
				}
			}

			public bool GlobalPal
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[7];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[7] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public bool SortFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[3];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[3] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public int GlobalColorSize
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					BitArray bitArray2 = new BitArray(3);
					bitArray2[0] = bitArray[0];
					bitArray2[1] = bitArray[1];
					bitArray2[2] = bitArray[2];
					byte[] array = new byte[1];
					bitArray2.CopyTo(array, 0);
					return (int)Math.Pow(2.0, (double)(array[0] + 1));
				}
				set { _BitArray[0] = WithTableSize(_BitArray[0], value); }
			}

			public byte ColorResolution
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					BitArray bitArray2 = new BitArray(3);
					bitArray2[0] = bitArray[4];
					bitArray2[1] = bitArray[5];
					bitArray2[2] = bitArray[6];
					byte[] array = new byte[1];
					bitArray2.CopyTo(array, 0);
					return array[0];
				}
			}

			public byte[] GetByte()
			{
				return new byte[]
				{
					this._Width[0],
					this._Width[1],
					this._Height[0],
					this._Height[1],
					this._BitArray[0],
					this._Blackground,
					this._PixelAspectRadio
				};
			}

			private byte[] _Width = new byte[2];

			private byte[] _Height = new byte[2];

			private byte[] _BitArray = new byte[1];

			private byte _Blackground;

			private byte _PixelAspectRadio;
		}

		// GIF stores the power-of-two table size as log2(entries) - 1.
		private static byte WithTableSize(byte flags, int entries)
		{
			int bits = 0;
			for (int size = 2; size < entries; size <<= 1) bits++;
			return (byte)((flags & 0xf8) | bits);
		}

		private class ColorTable
		{
			public ColorTable(bool p_GlobalPal, int p_ColorNumb, byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				if (p_GlobalPal)
				{
					for (int num = 0; num != p_ColorNumb; num++)
					{
						this._ColorTable.Add(Color.FromArgb((int)p_Byte[p_Index], (int)p_Byte[p_Index + 1], (int)p_Byte[p_Index + 2]));
						p_Index += 3;
					}
				}
				p_Open = true;
			}

			public ColorTable()
			{
			}

			public IList<Color> ColorTableList
			{
				get
				{
					return this._ColorTable;
				}
				set
				{
					this._ColorTable = value;
				}
			}

			public byte[] GetByte()
			{
				byte[] array = new byte[this._ColorTable.Count * 3];
				for (int num = 0; num != this._ColorTable.Count; num++)
				{
					array[num * 3] = this._ColorTable[num].R;
					array[num * 3 + 1] = this._ColorTable[num].G;
					array[num * 3 + 2] = this._ColorTable[num].B;
				}
				return array;
			}

			private IList<Color> _ColorTable = new List<Color>();
		}

		private class ExtensionIntroducer
		{
			public ExtensionIntroducer(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				while (p_Index <= p_Byte.Length - 1)
				{
					if (p_Byte[p_Index] == 0)
					{
						this._Text.WriteByte(0);
						p_Index++;
						p_Open = true;
						return;
					}
					this._Text.WriteByte(p_Byte[p_Index]);
					p_Index++;
				}
			}

			public ExtensionIntroducer(string p_Text)
			{
				this.Text = p_Text;
			}

			public string Text
			{
				get
				{
					return Encoding.ASCII.GetString(this._Text.GetBuffer());
				}
				set
				{
					this._Text = new MemoryStream(Encoding.ASCII.GetBytes(value));
					this._Text.WriteByte(0);
				}
			}

			public byte[] GetByte()
			{
				byte[] array = new byte[2L + this._Text.Length];
				array[0] = this._Header[0];
				array[1] = this._Header[1];
				this._Text.Position = 0L;
				int num = 0;
				while ((long)num != this._Text.Length - 1L)
				{
					array[2 + num] = (byte)this._Text.ReadByte();
					num++;
				}
				return array;
			}

			private byte[] _Header = new byte[]
			{
				33,
				254
			};

			private MemoryStream _Text = new MemoryStream();
		}

		private class ApplicationExtension
		{
			public ApplicationExtension(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				this._BlockSize = p_Byte[p_Index];
				this._Identifier[0] = p_Byte[p_Index + 1];
				this._Identifier[1] = p_Byte[p_Index + 2];
				this._Identifier[2] = p_Byte[p_Index + 3];
				this._Identifier[3] = p_Byte[p_Index + 4];
				this._Identifier[4] = p_Byte[p_Index + 5];
				this._Identifier[5] = p_Byte[p_Index + 6];
				this._Identifier[6] = p_Byte[p_Index + 7];
				this._Identifier[7] = p_Byte[p_Index + 8];
				this._AuthenticationCode[0] = p_Byte[p_Index + 9];
				this._AuthenticationCode[1] = p_Byte[p_Index + 10];
				this._AuthenticationCode[2] = p_Byte[p_Index + 11];
				p_Index += 12;
				while (p_Index + 1 <= p_Byte.Length - 1)
				{
					if (p_Byte[p_Index] == 0 && p_Byte[p_Index + 1] != 0)
					{
						this._Data.WriteByte(0);
						p_Index++;
						p_Open = true;
						return;
					}
					this._Data.WriteByte(p_Byte[p_Index]);
					p_Index++;
				}
			}

			public ApplicationExtension()
			{
				this._Identifier[0] = 78;
				this._Identifier[1] = 69;
				this._Identifier[2] = 84;
				this._Identifier[3] = 83;
				this._Identifier[4] = 67;
				this._Identifier[5] = 65;
				this._Identifier[6] = 80;
				this._Identifier[7] = 69;
				this._AuthenticationCode[0] = 50;
				this._AuthenticationCode[1] = 46;
				this._AuthenticationCode[2] = 48;
				this._Data.Position = 0L;
				this._Data.WriteByte(3);
				this._Data.WriteByte(1);
				this._Data.WriteByte(232);
				this._Data.WriteByte(3);
				this._Data.WriteByte(0);
			}

			public byte[] GetByte()
			{
				byte[] array = new byte[14L + this._Data.Length];
				array[0] = this._Header[0];
				array[1] = this._Header[1];
				array[2] = this._BlockSize;
				array[3] = this._Identifier[0];
				array[4] = this._Identifier[1];
				array[5] = this._Identifier[2];
				array[6] = this._Identifier[3];
				array[7] = this._Identifier[4];
				array[8] = this._Identifier[5];
				array[9] = this._Identifier[6];
				array[10] = this._Identifier[7];
				array[11] = this._AuthenticationCode[0];
				array[12] = this._AuthenticationCode[1];
				array[13] = this._AuthenticationCode[2];
				this._Data.Position = 0L;
				int num = 0;
				while ((long)num != this._Data.Length - 1L)
				{
					array[14 + num] = (byte)this._Data.ReadByte();
					num++;
				}
				return array;
			}

			private byte[] _Header = new byte[]
			{
				33,
				byte.MaxValue
			};

			private byte _BlockSize = 11;

			private byte[] _Identifier = new byte[8];

			private byte[] _AuthenticationCode = new byte[3];

			private MemoryStream _Data = new MemoryStream();
		}

		private class GraphicControlExtension
		{
			public long EncodedSize => 18 + 3 * ColorTable.ColorTableList.Count + _Image.LzwData.Length;

			public GraphicControlExtension(ImageDescriptor image)
			{
				this._Image = image;
			}

			public GraphicControlExtension CopyForHold()
			{
				return (GraphicControlExtension)this.MemberwiseClone();
			}

			public GraphicControlExtension(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				this._BlockSize = p_Byte[p_Index];
				this._BitArray[0] = p_Byte[p_Index + 1];
				this._DelayTime[0] = p_Byte[p_Index + 2];
				this._DelayTime[1] = p_Byte[p_Index + 3];
				this._TransparentColorIndex = p_Byte[p_Index + 4];
				this._BlockEnd = p_Byte[p_Index + 5];
				p_Index += 6;
				this._Image = new GifAnimation.ImageDescriptor(p_Byte, ref p_Index, ref p_Open);
			}

			public GifAnimation.ColorTable ColorTable
			{
				get
				{
					return this._Image.ColorList;
				}
				set
				{
					this._Image.ColorList = value;
				}
			}

			public bool UserColorTable
			{
				get
				{
					return this._Image.LocalColorTableFlag;
				}
				set
				{
					this._Image.LocalColorTableFlag = value;
				}
			}

			public int UserColorTableNumb
			{
				get
				{
					return this._Image.PixelNumb;
				}
				set
				{
					this._Image.PixelNumb = value;
				}
			}

			public ushort DelayTime
			{
				get
				{
					return BitConverter.ToUInt16(this._DelayTime, 0);
				}
				set
				{
					this._DelayTime = BitConverter.GetBytes(value);
				}
			}

			public byte TransparentColorIndex
			{
				get
				{
					return this._TransparentColorIndex;
				}
				set
				{
					this._TransparentColorIndex = value;
				}
			}

			public bool TransparentColorFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[0];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[0] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public bool UseInputFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[1];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[1] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public GifAnimation.DisposalMethod Disposal
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					BitArray bitArray2 = new BitArray(3);
					bitArray2[0] = bitArray[2];
					bitArray2[1] = bitArray[3];
					bitArray2[2] = bitArray[4];
					byte[] array = new byte[1];
					bitArray2.CopyTo(array, 0);
					switch (array[0])
					{
					case 1:
						return GifAnimation.DisposalMethod.NoDisposalMethod;
					case 2:
						return GifAnimation.DisposalMethod.NoDisposalImage;
					case 3:
						return GifAnimation.DisposalMethod.RestoreBackgroundColor;
					case 4:
						return GifAnimation.DisposalMethod.RestoreFrontState;
					default:
						return GifAnimation.DisposalMethod.Null;
					}
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bool[] array = new bool[3];
					switch (value)
					{
					case GifAnimation.DisposalMethod.NoDisposalMethod:
						array[0] = true;
						break;
					case GifAnimation.DisposalMethod.NoDisposalImage:
						array[1] = true;
						break;
					case GifAnimation.DisposalMethod.RestoreBackgroundColor:
						array[0] = true;
						array[1] = true;
						break;
					case GifAnimation.DisposalMethod.RestoreFrontState:
						array[2] = true;
						break;
					}
					new BitArray((int)value);
					bitArray[2] = array[0];
					bitArray[3] = array[1];
					bitArray[4] = array[2];
					byte[] array2 = new byte[1];
					bitArray.CopyTo(array2, 0);
					this._BitArray[0] = array2[0];
				}
			}

			public byte[] GetByte()
			{
				byte[] @byte = this._Image.GetByte();
				byte[] array = new byte[8 + @byte.Length];
				array[0] = this._Header[0];
				array[1] = this._Header[1];
				array[2] = this._BlockSize;
				array[3] = this._BitArray[0];
				array[4] = this._DelayTime[0];
				array[5] = this._DelayTime[1];
				array[6] = this._TransparentColorIndex;
				array[7] = this._BlockEnd;
				Array.Copy(@byte, 0, array, 8, @byte.Length);
				return array;
			}

			public Point Point
			{
				get
				{
					return new Point((int)this._Image.Left, (int)this._Image.Top);
				}
				set
				{
					this._Image.Left = (ushort)value.X;
					this._Image.Top = (ushort)value.Y;
				}
			}

			private byte[] _Header = new byte[]
			{
				33,
				249
			};

			private byte _BlockSize = 4;

			private byte[] _BitArray = new byte[1];

			private byte[] _DelayTime = new byte[2];

			private byte _TransparentColorIndex;

			private byte _BlockEnd;

			private GifAnimation.ImageDescriptor _Image;
		}

		private class ImageDescriptor
		{
			public ImageDescriptor(byte[] p_Byte, ref int p_Index, ref bool p_Open)
			{
				p_Open = false;
				if (p_Byte[p_Index] != this._Header[0])
				{
					return;
				}
				this._Left[0] = p_Byte[p_Index + 1];
				this._Left[1] = p_Byte[p_Index + 2];
				this._Top[0] = p_Byte[p_Index + 3];
				this._Top[1] = p_Byte[p_Index + 4];
				this._Width[0] = p_Byte[p_Index + 5];
				this._Width[1] = p_Byte[p_Index + 6];
				this._Height[0] = p_Byte[p_Index + 7];
				this._Height[1] = p_Byte[p_Index + 8];
				this._BitArray[0] = p_Byte[p_Index + 9];
				p_Index += 10;
				this._ColorTable = new GifAnimation.ColorTable(this.LocalColorTableFlag, this.PixelNumb, p_Byte, ref p_Index, ref p_Open);
				this._Lzw.WriteByte(p_Byte[p_Index]);
				p_Index++;
				for (;;)
				{
					int num = (int)p_Byte[p_Index];
					this._Lzw.WriteByte(p_Byte[p_Index]);
					p_Index++;
					if (num <= 0)
					{
						break;
					}
					this._Lzw.Write(p_Byte, p_Index, num);
					p_Index += num;
				}
				p_Open = true;
			}

			public bool LocalColorTableFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[7];
				}
				set
				{
					if (value)
					{
						this.PixelNumb = 256;
					}
					else
					{
						this.PixelNumb = 0;
					}
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[7] = value;
					byte[] array = new byte[1];
					bitArray.CopyTo(array, 0);
					this._BitArray[0] = array[0];
				}
			}

			public bool InterlaceFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[6];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[6] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public bool SortFlag
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					return bitArray[5];
				}
				set
				{
					BitArray bitArray = new BitArray(this._BitArray);
					bitArray[5] = value;
					bitArray.CopyTo(this._BitArray, 0);
				}
			}

			public int PixelNumb
			{
				get
				{
					BitArray bitArray = new BitArray(this._BitArray);
					BitArray bitArray2 = new BitArray(3);
					bitArray2[0] = bitArray[0];
					bitArray2[1] = bitArray[1];
					bitArray2[2] = bitArray[2];
					byte[] array = new byte[1];
					bitArray2.CopyTo(array, 0);
					return (int)Math.Pow(2.0, (double)(array[0] + 1));
				}
				set { _BitArray[0] = WithTableSize(_BitArray[0], value); }
			}

			public ushort Left
			{
				get
				{
					return BitConverter.ToUInt16(this._Left, 0);
				}
				set
				{
					this._Left = BitConverter.GetBytes(value);
				}
			}

			public ushort Top
			{
				get
				{
					return BitConverter.ToUInt16(this._Top, 0);
				}
				set
				{
					this._Top = BitConverter.GetBytes(value);
				}
			}

			public short Width
			{
				get
				{
					return BitConverter.ToInt16(this._Width, 0);
				}
				set
				{
					this._Width = BitConverter.GetBytes(value);
				}
			}

			public short Height
			{
				get
				{
					return BitConverter.ToInt16(this._Height, 0);
				}
				set
				{
					this._Height = BitConverter.GetBytes(value);
				}
			}

			public GifAnimation.ColorTable ColorList
			{
				get
				{
					return this._ColorTable;
				}
				set
				{
					this._ColorTable = value;
				}
			}

			public MemoryStream LzwData
			{
				get
				{
					return this._Lzw;
				}
				set
				{
					this._Lzw = value;
				}
			}

			public byte[] GetByte()
			{
				int num = this._ColorTable.ColorTableList.Count * 3;
				byte[] array = new byte[(long)(10 + num) + this._Lzw.Length];
				array[0] = this._Header[0];
				array[1] = this._Left[0];
				array[2] = this._Left[1];
				array[3] = this._Top[0];
				array[4] = this._Top[1];
				array[5] = this._Width[0];
				array[6] = this._Width[1];
				array[7] = this._Height[0];
				array[8] = this._Height[1];
				array[9] = this._BitArray[0];
				int num2 = 10;
				if (this.PixelNumb != 0)
				{
					for (int num3 = 0; num3 != this._ColorTable.ColorTableList.Count; num3++)
					{
						array[num2] = this._ColorTable.ColorTableList[num3].R;
						array[num2 + 1] = this._ColorTable.ColorTableList[num3].G;
						array[num2 + 2] = this._ColorTable.ColorTableList[num3].B;
						num2 += 3;
					}
				}
				Array.Copy(this._Lzw.GetBuffer(), 0, array, num2, this._Lzw.Length);
				return array;
			}

			private byte[] _Header = new byte[]
			{
				44
			};

			private byte[] _Left = new byte[2];

			private byte[] _Top = new byte[2];

			private byte[] _Width = new byte[2];

			private byte[] _Height = new byte[2];

			private byte[] _BitArray = new byte[1];

			private GifAnimation.ColorTable _ColorTable = new GifAnimation.ColorTable();

			private MemoryStream _Lzw = new MemoryStream();
		}
	}
}
