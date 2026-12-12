using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	public partial class HelpDialog
	{
		private RichTextBox content;

		private void InitializeComponent()
		{
			SuspendLayout();
			AutoScaleDimensions = new SizeF(96, 96);
			AutoScaleMode = AutoScaleMode.Dpi;
			ClientSize = new Size(368, 328);
			BackColor = Color.White;
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			StartPosition = FormStartPosition.CenterParent;

			var layout = new TableLayoutPanel {
				Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 2
			};
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			content = new RichTextBox {
				Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true, BackColor = Color.White,
				Font = new Font("Microsoft YaHei UI", 10f), ScrollBars = RichTextBoxScrollBars.Vertical,
				DetectUrls = false, AccessibleName = "说明正文", Margin = Padding.Empty, TabIndex = 1
			};
			var close = new Button {
				Text = "确定", Anchor = AnchorStyles.Right, Size = new Size(78, 30),
				Margin = new Padding(0, 10, 0, 0), DialogResult = DialogResult.OK, TabIndex = 0
			};
			ButtonStyle.Primary.Apply(close);
			layout.Controls.Add(content, 0, 0);
			layout.SetColumnSpan(content, 2);
			layout.Controls.Add(new Label {
				Text = "PalGIF " + Program.ProductVersion, AutoSize = true, Anchor = AnchorStyles.Left,
				Margin = new Padding(0, 10, 0, 0)
			}, 0, 1);
			layout.Controls.Add(close, 1, 1);
			Controls.Add(layout);
			AcceptButton = CancelButton = close;
			ResumeLayout(true);
		}
	}
}
