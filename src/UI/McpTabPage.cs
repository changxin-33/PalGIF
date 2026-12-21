using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using PalGIF.Automation;

namespace PalGIF.UI
{
	internal sealed class McpTabPage : TabPage
	{
		private readonly NumericUpDown port = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 8765, Width = 86, AccessibleName = "监听端口" };
		private readonly TextBox address = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "连接地址", BackColor = Color.White };
		private readonly Label status = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
		private readonly Label hint = new Label { Dock = DockStyle.Fill };
		private readonly Button toggle;
		private readonly Func<string, JObject, CancellationToken, Task<JObject>> desktopCommand;
		internal event Action<bool> RunningChanged;
		internal event Action ExportCompleted;
		internal event Action<bool> ConversionChanged;
		private McpServer server;
		private Task starting = Task.CompletedTask;
		private Task stopping = Task.CompletedTask;

		internal McpTabPage(Panel mascotCorner, Size inset, Button primary, Button compact,
			Func<string, JObject, CancellationToken, Task<JObject>> desktopCommand)
		{
			this.desktopCommand = desktopCommand;
			Text = "MCP";
			BackColor = Color.White;
			Padding = new Padding(inset.Width, inset.Height, inset.Width, inset.Height);

			var layout = new TableLayoutPanel {
				Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Margin = Padding.Empty
			};
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, mascotCorner.Width + inset.Width));
			for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			layout.RowStyles.Add(new RowStyle(SizeType.Absolute, mascotCorner.Height));
			Controls.Add(layout);

			var heading = new Label { Text = "Streamable HTTP 服务", AutoSize = true, Anchor = AnchorStyles.Left };
			var help = ButtonStyle.CreateHelpButton(compact.Size);
			help.Anchor = AnchorStyles.Right;
			help.Margin = Padding.Empty;
			help.Click += (s, e) => ((MainForm)FindForm()).ShowHelp(WorkspaceTab.Mcp);
			layout.Controls.Add(heading, 0, 0);
			layout.Controls.Add(help, 1, 0);

			var settings = new TableLayoutPanel {
				Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 3,
				Margin = new Padding(0, inset.Height, 0, inset.Height)
			};
			settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			AddField(settings, 0, "服务状态", status);
			AddField(settings, 1, "监听端口", port);
			AddField(settings, 2, "连接地址", address);
			port.ValueChanged += (s, e) => UpdateAddress();
			UpdateAddress();
			layout.Controls.Add(settings, 0, 1);
			layout.SetColumnSpan(settings, 2);

			var toolsLabel = new Label { Text = "可用工具", AutoSize = true, Anchor = AnchorStyles.Left };
			layout.Controls.Add(toolsLabel, 0, 2);
			var tools = new ListView {
				Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
				HeaderStyle = ColumnHeaderStyle.Nonclickable, AccessibleName = toolsLabel.Text,
				Margin = new Padding(0, 3, 0, inset.Height)
			};
			tools.Columns.Add("工具名");
			tools.Columns.Add("用途");
			foreach (var tool in ToolCatalog.Tools)
				tools.Items.Add(new ListViewItem(new[] { (string)tool["name"], (string)tool["title"] }));
			tools.VisibleChanged += (s, e) =>
			{
				if (!tools.Visible) return;
				tools.AutoResizeColumn(0, ColumnHeaderAutoResizeStyle.ColumnContent);
				tools.AutoResizeColumn(1, ColumnHeaderAutoResizeStyle.HeaderSize);
			};
			layout.Controls.Add(tools, 0, 3);
			layout.SetColumnSpan(tools, 2);

			var actions = new TableLayoutPanel {
				Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty
			};
			actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			actions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			toggle = ButtonStyle.Primary.CreateLike(primary, "启动服务");
			toggle.Margin = new Padding(0, 0, inset.Width, 0);
			toggle.Click += async (s, e) =>
			{
				if (server != null) await StopServiceAsync();
				else
				{
					starting = StartServiceAsync();
					await starting;
				}
			};
			var copy = ButtonStyle.Secondary.CreateLike(compact, "复制地址");
			copy.Margin = Padding.Empty;
			copy.Anchor = AnchorStyles.Left;
			copy.Click += (s, e) =>
			{
				try
				{
					Clipboard.SetText(address.Text);
					hint.Text = "地址已复制。";
				}
				catch (ExternalException) { hint.Text = "剪贴板正被占用，请重试。"; }
			};
			var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty, WrapContents = false };
			buttons.Controls.AddRange(new Control[] { toggle, copy });
			hint.Margin = new Padding(0, inset.Height, inset.Width, 0);
			status.Text = "已停止";
			hint.Text = "启动服务后，将连接地址填入 Agent 客户端。";
			actions.Controls.Add(buttons, 0, 0);
			actions.Controls.Add(hint, 0, 1);
			layout.Controls.Add(actions, 0, 4);
			layout.Controls.Add(mascotCorner, 1, 4);
		}

		private void UpdateAddress() => address.Text = $"http://127.0.0.1:{(int)port.Value}/mcp";

		private async Task StartServiceAsync()
		{
			int listenPort = (int)port.Value;
			toggle.Enabled = port.Enabled = false;
			status.Text = "正在启动";
			hint.Text = "正在启动本地 MCP 服务。";
			try
			{
				// Kestrel loads its dependencies and binds the port synchronously.
				var ui = SynchronizationContext.Current;
				server = await Task.Run(() => new McpServer(listenPort, desktopCommand,
					() => ui.Post(_ => ExportCompleted?.Invoke(), null),
					active => ui.Post(_ => ConversionChanged?.Invoke(active), null)));
			}
			catch (Exception ex)
			{
				status.Text = "启动失败";
				hint.Text = ex.GetBaseException().Message;
				toggle.Enabled = port.Enabled = true;
				return;
			}
			if (!stopping.IsCompleted) return;
			status.Text = "运行中";
			hint.Text = "Agent 可通过上方地址连接。";
			toggle.Text = "停止服务";
			toggle.Enabled = true;
			RunningChanged?.Invoke(true);
		}

		internal Task StopServiceAsync()
		{
			if (!stopping.IsCompleted || (starting.IsCompleted && server == null)) return stopping;
			toggle.Enabled = false;
			status.Text = "正在停止";
			return stopping = FinishStop();
		}

		private async Task FinishStop()
		{
			// Closing the window can request a stop before the listener is ready.
			await starting;
			if (server == null) return;
			var active = server;
			server = null;
			try { await active.StopAsync(); hint.Text = "可调整端口并重新启动。"; }
			catch (Exception ex) { hint.Text = ex.GetBaseException().Message; }
			status.Text = "已停止";
			toggle.Text = "启动服务";
			toggle.Enabled = port.Enabled = true;
			RunningChanged?.Invoke(false);
		}

		private static void AddField(TableLayoutPanel settings, int row, string label, Control field)
		{
			settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			settings.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
			settings.Controls.Add(field, 1, row);
		}
	}
}
