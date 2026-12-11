using System.Drawing;
using System.Windows.Forms;

namespace PalGIF.UI
{
	internal sealed class ButtonStyle
	{
		internal static readonly ButtonStyle Primary = new ButtonStyle(
			Color.White, 0x26668F, 0x205678, 0x205A80, 0x184967);
		internal static readonly ButtonStyle Secondary = new ButtonStyle(
			Color.FromArgb(24, 52, 74), 0xC5DBEB, 0x7799B2, 0xB4D1E6, 0xA1C3DD);
		internal static readonly ButtonStyle Stop = new ButtonStyle(
			Color.White, 0xA83E46, 0x89333A, 0x94363E, 0x7D2D34);

		private readonly Color text, background, border, hover, pressed;

		private ButtonStyle(Color text, int background, int border, int hover, int pressed)
		{
			this.text = text;
			this.background = Opaque(background);
			this.border = Opaque(border);
			this.hover = Opaque(hover);
			this.pressed = Opaque(pressed);
		}

		private static Color Opaque(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

		internal static Button CreateHelpButton(Size size) => new Button {
			Text = "说明", Size = size, BackColor = SystemColors.Control, UseVisualStyleBackColor = true
		};

		internal Button CreateLike(Button reference, string caption)
		{
			// The recording toolbar has already been scaled when the other tabs are created.
			var button = new Button {
				Text = caption, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
				MinimumSize = reference.AutoSize ? reference.MinimumSize : reference.Size,
				Padding = reference.Padding
			};
			Apply(button);
			return button;
		}

		internal void Apply(Button button)
		{
			button.FlatStyle = FlatStyle.Flat;
			button.UseVisualStyleBackColor = false;
			button.FlatAppearance.MouseOverBackColor = hover;
			button.FlatAppearance.MouseDownBackColor = pressed;
			UpdateColors(button);
			button.EnabledChanged += (sender, args) => UpdateColors(button);
		}

		private void UpdateColors(Button button)
		{
			button.BackColor = button.Enabled ? background : Color.FromArgb(230, 234, 237);
			button.ForeColor = button.Enabled ? text : SystemColors.GrayText;
			button.FlatAppearance.BorderColor = button.Enabled ? border : Color.FromArgb(193, 201, 207);
		}
	}
}
