using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using OpenBveApi.Interface;

namespace LibRender2
{
	/// <summary>An OS cursor image (custom bitmap or a standard cursor kind), applied via Silk input.
	/// Formerly OpenTK.MouseCursor; pixel data is straight RGBA rows copied from the source bitmap.</summary>
	public sealed class CursorImage
	{
		public int HotspotX;
		public int HotspotY;
		public int Width;
		public int Height;
		public byte[] Rgba;
		/// <summary>When true, this is a standard OS cursor (see <see cref="Standard"/>) and Rgba is unused.</summary>
		public bool IsStandard;
		public Silk.NET.Input.StandardCursor Standard;

		/// <summary>The default arrow cursor.</summary>
		public static readonly CursorImage Default = new CursorImage { IsStandard = true, Standard = Silk.NET.Input.StandardCursor.Default };

		/// <summary>Copies a GDI bitmap into straight (unpremultiplied) RGBA rows.</summary>
		internal static CursorImage FromBitmap(Bitmap bitmap, int hotspotX, int hotspotY)
		{
			int w = bitmap.Width;
			int h = bitmap.Height;
			using (Bitmap argb = new Bitmap(w, h, PixelFormat.Format32bppArgb))
			{
				using (Graphics g = Graphics.FromImage(argb))
				{
					g.Clear(Color.Transparent);
					g.DrawImage(bitmap, 0, 0, w, h);
				}
				BitmapData data = argb.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
				byte[] rgba = new byte[w * h * 4];
				byte[] row = new byte[w * 4];
				try
				{
					for (int y = 0; y < h; y++)
					{
						Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, w * 4);
						int dst = y * w * 4;
						for (int x = 0; x < w; x++)
						{
							// GDI 32bpp ARGB is BGRA in memory; Silk expects RGBA.
							rgba[dst + x * 4] = row[x * 4 + 2];
							rgba[dst + x * 4 + 1] = row[x * 4 + 1];
							rgba[dst + x * 4 + 2] = row[x * 4];
							rgba[dst + x * 4 + 3] = row[x * 4 + 3];
						}
					}
				}
				finally
				{
					argb.UnlockBits(data);
				}
				return new CursorImage { HotspotX = hotspotX, HotspotY = hotspotY, Width = w, Height = h, Rgba = rgba };
			}
		}
	}

	public class MouseCursor
	{
		internal readonly BaseRenderer Renderer;
		public readonly string FileName;
		public readonly CursorImage MyCursor;
		public readonly CursorImage MyCursorPlus;
		public readonly CursorImage MyCursorMinus;
		public readonly Image Image;

		public MouseCursor(BaseRenderer renderer, string fileName, Bitmap image)
		{
			Renderer = renderer;
			FileName = fileName;
			Image = image;

			MyCursor = CursorImage.FromBitmap(image, 5, 0);

			Assembly thisAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.plus.png"))
			{
				Bitmap symbol = stream != null ? new Bitmap(stream) : new Bitmap(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\plus.png"));
				MyCursorPlus = OverlaySymbol(image, symbol);
			}
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.minus.png"))
			{
				Bitmap symbol = stream != null ? new Bitmap(stream) : new Bitmap(OpenBveApi.Path.CombineFile(Renderer.fileSystem.GetDataFolder(), "Cursors\\Symbols\\minus.png"));
				MyCursorMinus = OverlaySymbol(image, symbol);
			}
		}

		/// <summary>Draws the cursor image over a + / - symbol bitmap (symbol size wins, image stretched to it).</summary>
		private static CursorImage OverlaySymbol(Bitmap image, Bitmap symbol)
		{
			using (Bitmap result = new Bitmap(symbol.Width, symbol.Height, PixelFormat.Format32bppArgb))
			{
				using (Graphics g = Graphics.FromImage(result))
				{
					g.Clear(Color.Transparent);
					g.DrawImage(image, 0, 0, symbol.Width, symbol.Height);
				}
				return CursorImage.FromBitmap(result, 5, 0);
			}
		}

		public enum Status
		{
			Default,
			Plus,
			Minus
		}

		public override string ToString()
		{
			return FileName;
		}
	}

	public static class AvailableCursors
	{
		public static readonly List<MouseCursor> CursorList = new List<MouseCursor>();
		public static CursorImage CurrentCursor;
		public static CursorImage CurrentCursorPlus;
		public static CursorImage CurrentCursorMinus;
		public static CursorImage ScrollCursor;
		internal static BaseRenderer Renderer;
		public static void LoadCursorImages(BaseRenderer renderer, string CursorFolder)
		{
			Renderer = renderer;
			if (!Directory.Exists(CursorFolder))
			{
				Renderer.currentHost.AddMessage(MessageType.Error, true, "Failed to load the default cursor images- Falling back to embedded.");
				LoadEmbeddedCursorImages();
				return;
			}

			string[] CursorImageFiles = Directory.GetFiles(CursorFolder);

			foreach (string File in CursorImageFiles)
			{
				try
				{
					using (FileStream Fs = new FileStream(File, FileMode.Open, FileAccess.Read))
					{
						if (File.EndsWith("scroll.png", StringComparison.InvariantCultureIgnoreCase))
						{
							Bitmap Image = new Bitmap(Fs);
							MouseCursor c = new MouseCursor(Renderer, Path.GetFileName(File), Image);
							ScrollCursor = c.MyCursor;
						}
						else
						{
							Bitmap Image = new Bitmap(Fs);
							CursorList.Add(new MouseCursor(Renderer, Path.GetFileName(File), Image));
						}
					}
				}
				catch
				{
					// ignored
				}
			}
		}

		private static void LoadEmbeddedCursorImages()
		{
			Assembly thisAssembly = Assembly.GetExecutingAssembly();
			using (Stream stream = thisAssembly.GetManifestResourceStream("OpenBve.nk.png"))
			{
				if (stream != null)
				{
					Bitmap Image = new Bitmap(stream);
					CursorList.Add(new MouseCursor(Renderer, "nk.png", Image));
				}
			}
			Renderer.currentOptions.CursorFileName = "nk.png";
		}
	}
}
