using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace PalGIF.Interop
{
	public class NativeMethods
	{
		[DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
		private static extern int SHParseDisplayName(string path, IntPtr context, out IntPtr item, uint attributes, IntPtr result);

		[DllImport("shell32.dll", ExactSpelling = true)]
		private static extern int SHOpenFolderAndSelectItems(IntPtr item, uint count, IntPtr children, uint flags);

		internal static bool SelectFileInExplorer(string path)
		{
			if (SHParseDisplayName(path, IntPtr.Zero, out var item, 0, IntPtr.Zero) < 0) return false;
			// With zero children, the shell opens the item's parent and selects the item.
			try { return SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0) >= 0; }
			finally { Marshal.FreeCoTaskMem(item); }
		}

		[DllImport("dwmapi.dll")]
		internal static extern int DwmFlush();

		internal static void SetWindowTransitionsDisabled(IntPtr window, bool disabled)
		{
			const int transitionsForcedDisabled = 3;
			int value = disabled ? 1 : 0;
			DwmSetWindowAttribute(window, transitionsForcedDisabled, ref value, sizeof(int));
		}

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

		[DllImport("user32.dll")]
		internal static extern bool IsWindowEnabled(IntPtr window);

		[DllImport("user32.dll")]
		internal static extern IntPtr GetForegroundWindow();

		[DllImport("user32.dll", SetLastError = true)]
		internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

		[DllImport("user32.dll")]
		internal static extern bool UnregisterHotKey(IntPtr window, int id);

		[DllImport("user32.dll")]
		internal static extern IntPtr WindowFromPoint(System.Drawing.Point point);

		[DllImport("user32.dll")]
		internal static extern bool IsChild(IntPtr parent, IntPtr window);

		[DllImport("user32.dll")]
		public static extern bool SetCursorPos(int x, int y);

		private delegate bool EnumWindowCallback(IntPtr window, IntPtr data);

		[DllImport("user32.dll")]
		private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr data);

		[DllImport("user32.dll")]
		private static extern bool IsWindowVisible(IntPtr window);

		[DllImport("dwmapi.dll")]
		private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

		internal static IntPtr WindowUnderOverlay(IntPtr overlay, Point cursor)
		{
			const int cloaked = 14;
			IntPtr target = IntPtr.Zero;
			// Enumerate in Z order without disabling the overlay and losing keyboard focus.
			EnumWindows((window, data) =>
			{
				if (window == overlay || !IsWindowVisible(window) || !IsWindowEnabled(window)) return true;
				if (!GetWindowRect(window, out LPRECT rect) ||
					!Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom).Contains(cursor)) return true;
				if (DwmGetWindowAttribute(window, cloaked, out int hidden, sizeof(int)) == 0 && hidden != 0) return true;
				target = window;
				return false;
			}, IntPtr.Zero);
			return target;
		}

		[DllImport("user32.dll")]
		public static extern IntPtr ChildWindowFromPointEx(IntPtr pHwnd, NativeMethods.LPPOINT pt, uint uFlgs);

		[DllImport("user32.dll")]
		public static extern IntPtr SendMessage(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

		[DllImport("user32.dll")]
		public static extern bool ScreenToClient(IntPtr hWnd, ref NativeMethods.LPPOINT lpPoint);

		[DllImport("user32.dll")]
		public static extern bool GetWindowRect(IntPtr hWnd, out NativeMethods.LPRECT lpRect);

		[DllImport("user32.dll")]
		private static extern bool GetCursorInfo(ref PCURSORINFO info);

		[DllImport("user32.dll")]
		private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

		[DllImport("user32.dll")]
		private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon,
			int width, int height, uint step, IntPtr brush, uint flags);

		[DllImport("gdi32.dll")]
		private static extern bool DeleteObject(IntPtr handle);

		[StructLayout(LayoutKind.Sequential)]
		private struct IconInfo
		{
			public int IsIcon;
			public int HotspotX, HotspotY;
			public IntPtr Mask, Color;
		}

		internal static void DrawScreenCursor(Graphics frame, Point origin)
		{
			const int cursorShowing = 1;
			const uint drawNormal = 3;
			var cursor = new PCURSORINFO { cbSize = Marshal.SizeOf(typeof(PCURSORINFO)) };
			if (!GetCursorInfo(ref cursor) || cursor.flag != cursorShowing ||
				!GetIconInfo(cursor.hCursor, out IconInfo icon))
				return;
			try
			{
				int x = cursor.ptScreenPos.X - origin.X - icon.HotspotX;
				int y = cursor.ptScreenPos.Y - origin.Y - icon.HotspotY;
				IntPtr dc = frame.GetHdc();
				try { DrawIconEx(dc, x, y, cursor.hCursor, 0, 0, 0, IntPtr.Zero, drawNormal); }
				finally { frame.ReleaseHdc(dc); }
			}
			finally
			{
				if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
				if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
			}
		}

		public NativeMethods()
		{
		}

		public const int CWP_SKIPDISABLED = 2;

		public const int CWP_SKIPINVISIBL = 1;

		public const int CWP_All = 0;

		public const uint WM_LBUTTONUP = 514U;

		public struct LPPOINT
		{
			public int X;

			public int Y;
		}

		public struct LPRECT
		{
			public int Left;

			public int Top;

			public int Right;

			public int Bottom;
		}

		public struct PCURSORINFO
		{
			public int cbSize;

			public int flag;

			public IntPtr hCursor;

			public NativeMethods.LPPOINT ptScreenPos;
		}
	}
}
