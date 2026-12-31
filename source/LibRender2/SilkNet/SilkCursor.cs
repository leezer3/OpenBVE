using System;
using Silk.NET.Input;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Applies LibRender2 cursor images to the active Silk.NET window mouse.
	/// Silk.NET input is per-window, so the host reports its IMouse on attach.
	/// </summary>
	public static class SilkCursor
	{
		private static IMouse mouse;
		private static CursorImage currentCursor;

		/// <summary>Reports the host window's Silk mouse (hosts call this from AttachInput).</summary>
		public static void SetMouse(IMouse value)
		{
			mouse = value;
			currentCursor = null;
		}

		/// <summary>Applies a cursor image to the reported Silk mouse's cursor. False when no Silk mouse is reporting.</summary>
		public static bool Apply(CursorImage cursor)
		{
			IMouse m = mouse;
			if (m == null || m.Cursor == null)
			{
				return false;
			}
			if (cursor == null)
			{
				cursor = CursorImage.Default;
			}
			if (ReferenceEquals(currentCursor, cursor))
			{
				return true;
			}
			try
			{
				ICursor c = m.Cursor;
				if (cursor.IsStandard || cursor.Rgba == null)
				{
					c.Type = CursorType.Standard;
					c.StandardCursor = cursor.Standard;
				}
				else
				{
					c.Type = CursorType.Custom;
					c.HotspotX = cursor.HotspotX;
					c.HotspotY = cursor.HotspotY;
					c.Image = new Silk.NET.Core.RawImage(cursor.Width, cursor.Height, new Memory<byte>(cursor.Rgba));
				}
				currentCursor = cursor;
				return true;
			}
			catch
			{
				return false;
			}
		}
	}
}
