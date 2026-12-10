using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using RouteManager2;

namespace OpenBve {
    internal partial class FormImage : Form {
	    private FormImage() {
            InitializeComponent();
        }

        // show image dialog
        internal static void ShowImageDialog(Image imageToShow) {
            FormImage imageDialog = new FormImage {currentImage = imageToShow};
            FitToScreen(imageDialog);
            imageDialog.ShowDialog();
            imageDialog.Dispose();
        }

        // show route map / gradient dialog, with the export settings integrated at the bottom
        internal static void ShowImageDialog(Image imageToShow, bool isMap, string routeFile) {
            FormImage imageDialog = new FormImage {currentImage = imageToShow, exportIsMap = isMap, exportRouteFile = routeFile};
            imageDialog.SetupExportPanel();
            FitToScreen(imageDialog);
            imageDialog.ShowDialog();
            imageDialog.Dispose();
        }

        // Keep the whole window (including the export panel) on screen at any DPI scaling.
        private static void FitToScreen(Form form) {
            Rectangle area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            if (form.Width > area.Width) {
                form.Width = area.Width;
            }
            if (form.Height > area.Height) {
                form.Height = area.Height;
            }
        }

        // members
	    private Image currentImage;
        private bool exportIsMap;
        private string exportRouteFile;
        private Panel exportPanel;
        private NumericUpDown numericWidth;
        private NumericUpDown numericHeight;
        private ComboBox comboFormat;
        private CheckBox checkTransparent;
        private TextBox textBoxExportPath;

        private void SetupExportPanel() {
            exportPanel = new Panel {Dock = DockStyle.Bottom, Height = 104, BackColor = SystemColors.Control};
            Controls.Add(exportPanel);
            Label labelWidth = new Label {Text = "Width", Location = new Point(12, 12), AutoSize = true};
            numericWidth = new NumericUpDown {Location = new Point(62, 10), Width = 80, Minimum = 100, Maximum = 10000, Value = 1024};
            Label labelHeight = new Label {Text = "Height", Location = new Point(160, 12), AutoSize = true};
            numericHeight = new NumericUpDown {Location = new Point(210, 10), Width = 80, Minimum = 100, Maximum = 10000, Value = 768};
            Label labelFormat = new Label {Text = "Format", Location = new Point(308, 12), AutoSize = true};
            comboFormat = new ComboBox {Location = new Point(358, 10), Width = 70, DropDownStyle = ComboBoxStyle.DropDownList};
            comboFormat.Items.AddRange(new object[] {"PNG", "JPG"});
            comboFormat.SelectedIndex = 0;
            comboFormat.SelectedIndexChanged += (sender, e) => {
                checkTransparent.Enabled = comboFormat.SelectedIndex == 0;
                string current = textBoxExportPath.Text;
                if (current.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || current.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)) {
                    textBoxExportPath.Text = Path.ChangeExtension(current, comboFormat.SelectedIndex == 1 ? "jpg" : "png");
                }
            };
            checkTransparent = new CheckBox {Text = "Transparent background", Location = new Point(442, 10), AutoSize = true};
            Label labelPath = new Label {Text = "Save to:", Location = new Point(12, 42), AutoSize = true};
            string suffix = exportIsMap ? " - Map" : " - Gradient Profile";
            textBoxExportPath = new TextBox {Location = new Point(62, 40), Width = 520, Text = Path.Combine(Path.GetDirectoryName(exportRouteFile), Path.GetFileNameWithoutExtension(exportRouteFile) + suffix + ".png")};
            Button buttonBrowse = new Button {Text = "Browse...", Location = new Point(590, 39), Width = 86};
            buttonBrowse.Click += buttonBrowse_Click;
            Button buttonClose = new Button {Text = "Close", Location = new Point(762, 74), Width = 90, Anchor = AnchorStyles.Bottom | AnchorStyles.Right};
            buttonClose.Click += (sender, e) => Close();
            Button buttonExport = new Button {Text = "Export", Location = new Point(862, 74), Width = 90, Anchor = AnchorStyles.Bottom | AnchorStyles.Right};
            buttonExport.Click += buttonExport_Click;
            exportPanel.Controls.AddRange(new System.Windows.Forms.Control[] {labelWidth, numericWidth, labelHeight, numericHeight, labelFormat, comboFormat, checkTransparent, labelPath, textBoxExportPath, buttonBrowse, buttonClose, buttonExport});
        }

        private static void SaveAsJpeg(Image image, string path) {
            System.Drawing.Imaging.ImageCodecInfo jpegCodec = null;
            System.Drawing.Imaging.ImageCodecInfo[] codecs = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++) {
                if (codecs[i].MimeType == "image/jpeg") {
                    jpegCodec = codecs[i];
                    break;
                }
            }
            System.Drawing.Imaging.EncoderParameters parameters = new System.Drawing.Imaging.EncoderParameters(1);
            parameters.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
            image.Save(path, jpegCodec, parameters);
        }

        private void buttonBrowse_Click(object sender, EventArgs e) {
            bool jpg = comboFormat.SelectedIndex == 1;
            string extension = jpg ? "jpg" : "png";
            using (SaveFileDialog dialog = new SaveFileDialog()) {
                dialog.Title = @"Export Image";
                dialog.InitialDirectory = Path.GetDirectoryName(textBoxExportPath.Text);
                dialog.FileName = Path.GetFileName(textBoxExportPath.Text);
                dialog.Filter = jpg ? "JPEG Image (*.jpg)|*.jpg" : "PNG Image (*.png)|*.png";
                dialog.DefaultExt = extension;
                if (dialog.ShowDialog(this) == DialogResult.OK) {
                    textBoxExportPath.Text = dialog.FileName;
                }
            }
        }

        private void buttonExport_Click(object sender, EventArgs e) {
            bool jpg = comboFormat.SelectedIndex == 1;
            string extension = jpg ? "jpg" : "png";
            string directory = Path.GetDirectoryName(textBoxExportPath.Text);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) {
                MessageBox.Show(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors", "security_checkaccess"}), @"Export Image", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                return;
            }
            string finalPath = textBoxExportPath.Text;
            if (!string.Equals(Path.GetExtension(finalPath), "." + extension, StringComparison.OrdinalIgnoreCase)) {
                finalPath = Path.ChangeExtension(finalPath, extension);
            }
            bool transparent = !jpg && checkTransparent.Checked;
            try {
                // Scale the font with the export width so text stays readable at any size.
                float scale = (float)numericWidth.Value / 640.0f;
                Font normalFont = Program.Renderer.Fonts.NormalFont.Font;
                using (Font font = new Font(normalFont.FontFamily, normalFont.Size * scale)) {
                    using (Image image = exportIsMap
                        ? Illustrations.CreateRouteMap((int)numericWidth.Value, (int)numericHeight.Value, false, out _, font: font, transparent: transparent)
                        : Illustrations.CreateRouteGradientProfile((int)numericWidth.Value, (int)numericHeight.Value, false, font: font, transparent: transparent)) {
                        if (jpg) {
                            SaveAsJpeg(image, finalPath);
                        } else {
                            image.Save(finalPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
            } catch (Exception ex) {
                Program.FileSystem.AppendToLogFile("Export failed (" + finalPath + "): " + ex);
                MessageBox.Show(ex.Message + "\n" + finalPath, @"Export Image", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                return;
            }
            Program.FileSystem.AppendToLogFile("Exported image: " + finalPath);
            Close();
        }

        // resize
        private void formImage_Resize(object sender, EventArgs e) {
            Invalidate();
        }

        // key down
        private void formImage_KeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) {
                Close();
            }
        }

        // paint
        private void formImage_Paint(object sender, PaintEventArgs e) {
            float aw = ClientRectangle.Width;
            float ah = ClientRectangle.Height;
            if (exportPanel != null) {
                ah -= exportPanel.Height;
            }
            float ar = aw / ah;
            float bw = currentImage.Width;
            float bh = currentImage.Height;
            float br = bw / bh;
            try
            {
	            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
	            LinearGradientBrush gradientBrush = new LinearGradientBrush(new Point(0, 0), new Point(0, ClientRectangle.Height), SystemColors.Control, SystemColors.ControlDark);
	            e.Graphics.FillRectangle(gradientBrush, 0, 0, ClientRectangle.Width, ClientRectangle.Height);
	            e.Graphics.DrawImage(currentImage, ar > br ? new RectangleF(0.5f * (aw - ah * br), 0.0f, ah * br, ah) : new RectangleF(0.0f, 0.5f * (ah - aw / br), aw, aw / br), new RectangleF(0.0f, 0.0f, bw, bh), GraphicsUnit.Pixel);
            }
            catch
            {
				// Ignored
            }
        }

    }
}
