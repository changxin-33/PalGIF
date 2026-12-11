using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	internal enum HelpTopic { Recording, Editing, Conversion, Mcp }

	public partial class HelpDialog : Form
	{
		public HelpDialog() : this(HelpTopic.Recording) { }

		private HelpDialog(HelpTopic topic)
		{
			InitializeComponent();
			switch (topic)
			{
				case HelpTopic.Recording:
					Text = "PalGIF · 录制说明";
					AddSection("选择区域", "默认录制主屏全屏。点击“选择区域”，按住左键拖动可查看选区的像素尺寸。松开即应用，按 Esc 取消。也可右键选取自动高亮的窗口。");
					AddSection("设置画面", "选择 GIF 或 MP4 (H.264)，再设置输出尺寸和帧率。MP4 可调整码率。默认录入鼠标指针，勾选“录制时隐藏鼠标”可在预览和成片中隐藏指针。");
					AddSection("开始与停止", "在录制页或主窗口最小化时按 F8 开始录制，录制中按 F9 停止。从最小化状态启动会使用当前录制设置，MP4 仍需先选择保存位置。勾选“录制时隐藏主窗口”后，点击任务栏上的 PalGIF 图标即可返回窗口，查看实时预览或点击“停止录制”。");
					AddSection("GIF 压缩", "标准、均衡、高压缩和极限档的每帧颜色上限依次为 256、128、64 和 32 色。变化区域能用当前调色板容量完整表示时，优先保留原色。颜色较多时，均衡及更高压缩档可合并轻微帧间色差，高压缩和极限档还会简化低对比度纹理。较高压缩可能使渐变出现色带。合并重复帧会累计播放时长。");
					AddSection("保存结果", "MP4 在开始录制时选择保存位置。GIF 录制完成后可粘贴到支持富文本图片的应用，也可从预览区拖到文件夹保存。");
					break;
				case HelpTopic.Editing:
					Text = "PalGIF · 编辑说明";
					AddSection("打开素材", "将一个 GIF 或 MP4 文件拖入编辑页即可预览并显示时间轴。也可点击“打开文件”或“使用刚录制的文件”。");
					AddSection("逐帧预览", "点击或拖动时间轴可预览对应帧。选中时间轴后，按左右方向键逐帧移动，Home 和 End 可跳到素材首尾。");
					AddSection("截取片段", "在要保留的第一帧点击“设为首帧”，在最后一帧点击“设为末帧”。蓝色区段包含这两帧，也可只保留同一帧。拖动蓝色端点或输入秒数可调整范围，点击“定位”可查看对应边界帧。");
					AddSection("导出编辑结果", "选择输出尺寸。编辑 MP4 时还可调整码率。点击“导出编辑结果”，用新文件名保存为原格式。导出过程中可点击“取消”。");
					break;
				case HelpTopic.Mcp:
					Text = "PalGIF · MCP 说明";
					AddSection("连接 Agent", "在 MCP 页选择监听端口并点击“启动服务”。点击“复制地址”，在本机 Agent 的 MCP 设置中选择 Streamable HTTP 并粘贴地址。服务只监听本机，可在停止后更换端口。");
					AddSection("验证连接", "保存并重新加载客户端配置，然后让 Agent “列出我的显示器”。返回结果包含各显示器的像素范围，可用于指定录制区域。");
					AddSection("控制录制", "告诉 Agent 录制区域、输出格式和保存路径。使用期间保持 PalGIF 运行，可以最小化窗口。可以让 Agent 停止，也可以按 F9 保存后再查询结果。");
					AddSection("处理文件", "输入和输出使用绝对路径，输出目录须已存在，请指定新文件名。裁剪帧号从 1 开始，包含首帧和末帧。");
					break;
				case HelpTopic.Conversion:
					Text = "PalGIF · 转换说明";
					AddSection("选择源文件", "将一个 GIF 或 MP4 文件拖入转换页，软件会根据源格式自动确定转换方向。也可点击“打开文件”或“使用刚录制的文件”。");
					AddSection("GIF 转 MP4", "选择输出尺寸和 MP4 码率，点击“转换为 MP4”。同一段动画使用较低码率通常能生成更小的文件。");
					AddSection("MP4 转 GIF", "选择输出尺寸和 GIF 帧率，点击“转换为 GIF”。较低的帧率可减少帧数，生成的动图不含声音。");
					AddSection("保存结果", "选择保存位置后会转换整个文件。页面显示导出进度，点击“取消”可中止。");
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

		internal static void ShowFor(Form owner, HelpTopic topic)
		{
			using (var dialog = new HelpDialog(topic) { Icon = owner.Icon })
				dialog.ShowDialog(owner);
		}
	}
}
