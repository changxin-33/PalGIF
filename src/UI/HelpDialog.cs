using System;
using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	internal enum HelpTopic { Recording, Editing, Conversion, Mcp }

	public partial class HelpDialog : Form
	{
		public HelpDialog() : this(HelpTopic.Recording) { }

		internal HelpDialog(HelpTopic topic)
		{
			InitializeComponent();
			switch (topic)
			{
				case HelpTopic.Recording:
					Text = "PalGIF · 录制说明";
					AddSection("选择区域", "默认录制整个主屏。点击“选择区域”，左键拖选范围或单击窗口，右键取消。");
					AddSection("开始与停止", "选择 GIF 或 MP4，设置输出尺寸和帧率。按 F8 开始录制，按 F9 停止。切换到其他程序或最小化后也可使用。");
					AddSection("保存录制", "GIF 自动复制到剪贴板。将预览图拖到文件夹即可保存。录制 MP4 时，PalGIF 会先回到前台，请选择保存位置。");
					break;
				case HelpTopic.Editing:
					Text = "PalGIF · 编辑说明";
					AddSection("打开文件", "点击“打开文件”或拖入 GIF 或 MP4 文件。也可点击“使用刚录制的文件”。");
					AddSection("截取片段", "在时间轴上选好起点，点击“设为首帧”。再选好终点，点击“设为末帧”。");
					AddSection("导出", "选择输出尺寸，点击“导出”保存片段。");
					break;
				case HelpTopic.Mcp:
					Text = "PalGIF · MCP 说明";
					AddSection("启动服务", "确认监听端口，点击“启动服务”，再点击“复制地址”。");
					AddSection("连接 AI 助手", "在本机 AI 助手的 MCP 设置中选择 Streamable HTTP，粘贴地址并保存。");
					AddSection("使用与停止", "连接后，可让助手录屏、裁剪片段或转换格式。用完后点击“停止服务”。");
					break;
				case HelpTopic.Conversion:
					Text = "PalGIF · 转换说明";
					AddSection("打开文件", "点击“打开文件”或拖入 GIF 或 MP4 文件。也可点击“使用刚录制的文件”。");
					AddSection("设置输出", "选择输出尺寸。转为 MP4 时可调整码率，转为 GIF 时可调整帧率。");
					AddSection("转换并保存", "点击“转换为 MP4”或“转换为 GIF”，选择保存位置。");
					break;
			}
			content.Select(0, 0);
			content.ScrollToCaret();
		}

		private void AddSection(string heading, string body)
		{
			if (content.TextLength > 0) content.AppendText("\n\n");
			using (var bold = new Font(content.Font, FontStyle.Bold))
			{
				content.SelectionFont = bold;
				content.SelectedText = heading + "\n";
			}
			content.SelectionFont = content.Font;
			content.SelectedText = body;
		}

		internal void PositionAbove(Control mascot)
		{
			// Use the final, DPI-scaled window bounds, including the title bar.
			var pet = mascot.RectangleToScreen(mascot.ClientRectangle);
			var work = Screen.FromRectangle(pet).WorkingArea;
			int gap = LogicalToDeviceUnits(10);
			int x = Left;
			int above = pet.Top - gap - work.Top;
			int y = Math.Min(Top, pet.Top - gap - Height);
			if (above < Height)
			{
				// The owner can be partly off-screen. Prefer a side with room for the full dialog.
				if (pet.Left - gap - Width >= work.Left)
					x = pet.Left - gap - Width;
				else if (pet.Right + gap + Width <= work.Right)
					x = pet.Right + gap;
				else
				{
					int below = work.Bottom - pet.Bottom - gap;
					Height = Math.Min(Height, Math.Max(above, below));
					y = above >= below ? work.Top : pet.Bottom + gap;
				}
			}
			Location = new Point(Math.Max(work.Left, Math.Min(x, work.Right - Width)),
				Math.Max(work.Top, Math.Min(y, work.Bottom - Height)));
		}
	}
}
