using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using RouteManager2;
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace OpenBve
{
	internal partial class FormImageExport : Form
	{
		private readonly bool IsMap;
		private readonly string routeFileName;
		internal FormImageExport(bool isMap, string fileName)
		{
			InitializeComponent();
			IsMap = isMap;
			routeFileName = fileName;
			textBoxPath.Text = Path.GetDirectoryName(routeFileName);
		}

		private void buttonCancel_Click(object sender, EventArgs e)
		{
			Close();
		}

		private void buttonExport_Click(object sender, EventArgs e)
		{
			if (!string.IsNullOrEmpty(textBoxPath.Text) && Directory.Exists(textBoxPath.Text))
			{
				string finalPath = Path.Combine(textBoxPath.Text) + (IsMap ? Path.GetFileNameWithoutExtension(routeFileName) + " - Map.png" : Path.GetFileNameWithoutExtension(routeFileName) + " - Gradient Profile.png");
				try
				{
					// Scale the font with the export width so text stays readable at any size
					// (the drawing code uses a fixed font size regardless of canvas size).
					float scale = (float)numericUpDownWidth.Value / 640.0f;
					Font normalFont = Program.Renderer.Fonts.NormalFont.Font;
					using (Font font = new Font(normalFont.FontFamily, normalFont.Size * scale))
					{
						if (IsMap)
						{
							using (Image map = Illustrations.CreateRouteMap((int)numericUpDownWidth.Value, (int)numericUpDownHeight.Value, false, out _, font: font))
							{
								map.Save(finalPath);
							}
						}
						else
						{
							using (Image gradient = Illustrations.CreateRouteGradientProfile((int)numericUpDownWidth.Value, (int)numericUpDownHeight.Value, false, font: font))
							{
								gradient.Save(finalPath);
							}
						}
					}
				}
				catch
				{
					MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "errors", "package_file_generic" }) + finalPath, @"Export Image", MessageBoxButtons.OK, MessageBoxIcon.Hand);
					return;
				}
				Close();
			}
			else
			{
				MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "errors", "security_checkaccess" }), @"Export Image", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}

		private void buttonBrowse_Click(object sender, EventArgs e)
		{
			FolderBrowserDialog fb = new FolderBrowserDialog();
			if (fb.ShowDialog() == DialogResult.OK)
			{
				textBoxPath.Text = fb.SelectedPath;
			}
		}
	}
}
