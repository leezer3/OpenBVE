using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using LibRender2;
using OpenBveApi;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Routes;
using RouteManager2;
using Path = OpenBveApi.Path;

namespace OpenBve
{
	internal partial class formMain
	{
		// ===============
		// route selection
		// ===============

		/// <summary>The current routefile search folder</summary>
		private string currentRouteFolder;
		private bool populateRouteOnce;
		private FileSystemWatcher routeWatcher;
		private FileSystemWatcher trainWatcher;
		//Separate strings for package browser, so we can go back to the previous location!
		private string currentRoutePackageFolder;
		private string currentTrainPackageFolder;

		private readonly Dictionary<string, string> compatibilitySignals = new Dictionary<string, string>();
		private readonly Dictionary<string, string> routeImagePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, string> trainImagePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		private sealed class BrowseEntry
		{
			public readonly string Text;
			public readonly string Path;
			public readonly string ImageKey;
			public BrowseEntry(string text, string path, string imageKey)
			{
				Text = text;
				Path = path;
				ImageKey = imageKey;
			}
		}

		private readonly List<BrowseEntry> routeItems = new List<BrowseEntry>();
		private readonly List<BrowseEntry> trainItems = new List<BrowseEntry>();
		private readonly Dictionary<string, System.Drawing.Image> thumbCache = new Dictionary<string, System.Drawing.Image>(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, System.Drawing.Image> cardIconCache = new Dictionary<string, System.Drawing.Image>(StringComparer.OrdinalIgnoreCase);
		private readonly Queue<PictureBox> thumbQueue = new Queue<PictureBox>();
		private readonly System.Windows.Forms.Timer thumbTimer;
		private Panel selectedRouteCard;
		private Panel selectedTrainCard;
		private const int MaxCachedThumbs = 256;

		/// <summary>Loads a fit-inside thumbnail (never cropped, transparent matte) at the exact box size, cached in memory.</summary>
		private System.Drawing.Image GetRouteThumb(string path, int width, int height)
		{
			string cacheKey = width + "x" + height + ":" + path;
			System.Drawing.Image cached;
			if (thumbCache.TryGetValue(cacheKey, out cached)) return cached;
			if (thumbCache.Count >= MaxCachedThumbs) ClearThumbCache();
			try
			{
				using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				using (System.Drawing.Image original = System.Drawing.Image.FromStream(fs))
				{
					Bitmap bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
					using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
					{
						g.InterpolationMode = InterpolationMode.HighQualityBicubic;
						g.Clear(System.Drawing.Color.Transparent);
						double scale = Math.Min((double)width / original.Width, (double)height / original.Height);
						int dw = Math.Max(1, (int)(original.Width * scale));
						int dh = Math.Max(1, (int)(original.Height * scale));
						g.DrawImage(original, (width - dw) / 2, (height - dh) / 2, dw, dh);
					}
					thumbCache[cacheKey] = bmp;
					return bmp;
				}
			}
			catch
			{
				return null;
			}
		}

		private void ClearThumbCache()
		{
			foreach (System.Drawing.Image image in thumbCache.Values) image.Dispose();
			thumbCache.Clear();
		}

		/// <summary>Scales a base file/folder icon to a card-sized canvas so it never stays stuck at 16x16.</summary>
		private static System.Drawing.Image CreateCardIcon(System.Drawing.Image icon, int width, int height)
		{
			Bitmap bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
			using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
			{
				g.Clear(System.Drawing.Color.Transparent);
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				int side = Math.Max(16, Math.Min(width, height) / 2);
				g.DrawImage(icon, (width - side) / 2, (height - side) / 2, side, side);
			}
			return bmp;
		}

		/// <summary>Cached version of CreateCardIcon; rebuilding cards on folder navigation must not allocate a new bitmap per item.</summary>
		private System.Drawing.Image GetCardIcon(string imageKey, System.Drawing.Image icon, int width, int height)
		{
			string cacheKey = imageKey + ":" + width + "x" + height;
			System.Drawing.Image cached;
			if (cardIconCache.TryGetValue(cacheKey, out cached)) return cached;
			cached = CreateCardIcon(icon, width, height);
			cardIconCache[cacheKey] = cached;
			return cached;
		}

		/// <summary>Fills route thumbnails in small idle chunks so switching view never blocks the UI thread.</summary>
		private void ThumbTimer_Tick(object sender, EventArgs e)
		{
			for (int i = 0; i < 2 && thumbQueue.Count > 0; i++)
			{
				PictureBox pic = thumbQueue.Dequeue();
				if (pic.IsDisposed) continue;
				string imgPath = pic.Tag as string;
				if (imgPath == null) continue;
				System.Drawing.Image thumb = GetRouteThumb(imgPath, pic.Width, pic.Height);
				if (thumb != null) pic.Image = thumb;
			}
			if (thumbQueue.Count == 0) thumbTimer.Stop();
		}

		private void SelectTrainPath(string path)
		{
			listviewTrainFolders.SelectedItems.Clear();
			foreach (ListViewItem item in listviewTrainFolders.Items)
			{
				if (string.Equals(item.Tag as string, path, StringComparison.OrdinalIgnoreCase))
				{
					item.Selected = true;
					break;
				}
			}
			listviewTrainFolders_DoubleClick(null, null);
		}

		private void Card_Click(object sender, EventArgs e)
		{
			Panel card = sender as Panel;
			string path = card?.Tag as string;
			FlowLayoutPanel panel = card?.Parent as FlowLayoutPanel;
			if (path == null || panel == null) return;
			Panel previous = panel == routeCardPanel ? selectedRouteCard : selectedTrainCard;
			if (previous != null) previous.Invalidate();
			if (panel == routeCardPanel) selectedRouteCard = card;
			else selectedTrainCard = card;
			card.Invalidate();
			if (panel == routeCardPanel)
			{
				string imgPath;
				if (routeImagePaths.TryGetValue(path, out imgPath)) TryLoadImage(pictureboxRouteImage, imgPath);
				if (File.Exists(path))
				{
					Result.RouteFile = path;
					ShowRoute(false);
				}
			}
			else
			{
				SelectTrainPath(path);
			}
		}

		/// <summary>Double-clicking a card mirrors the ListView behaviour: folders are entered,
		/// train entries use the normal selection path.</summary>
		private void Card_DoubleClick(object sender, EventArgs e)
		{
			Panel card = sender as Panel;
			string path = card?.Tag as string;
			FlowLayoutPanel panel = card?.Parent as FlowLayoutPanel;
			if (path == null || panel == null) return;
			if (panel == routeCardPanel)
			{
				if (path.Length == 0 || Directory.Exists(path))
				{
					SetFolderPath(textboxRouteFolder, true, path);
				}
			}
			else
			{
				SelectTrainPath(path);
			}
		}

		/// <summary>Builds fixed-size cards with truncated labels and fit-inside thumbnails.</summary>
		private void RebuildCards(FlowLayoutPanel panel, ListView source, Dictionary<string, string> imagePaths, bool large)
		{
			thumbTimer.Stop();
			thumbQueue.Clear();
			panel.SuspendLayout();
			panel.Controls.Clear();
			if (panel == routeCardPanel) selectedRouteCard = null;
			else selectedTrainCard = null;
			int cardW = large ? 148 : 100;
			int picW = large ? 140 : 92;
			int picH = large ? 96 : 56;
			foreach (ListViewItem item in source.Items)
			{
				string path = item.Tag as string;
				if (path == null) continue;
				Panel card = new Panel
				{
					Width = cardW,
					Height = picH + 34,
					Margin = new Padding(3),
					BackColor = SystemColors.Window,
					Tag = path
				};
				PictureBox pic = new PictureBox
				{
					Location = new System.Drawing.Point((cardW - picW) / 2, 3),
					Size = new System.Drawing.Size(picW, picH),
					SizeMode = PictureBoxSizeMode.Zoom,
					BackColor = SystemColors.Window
				};
				bool versionIcon = (item.ImageKey == @"bve5" || item.ImageKey == @"bve6") &&
					source.SmallImageList != null && source.SmallImageList.Images.ContainsKey(item.ImageKey);
				string imgPath;
				if (imagePaths.TryGetValue(path, out imgPath))
				{
					pic.Tag = imgPath;
					thumbQueue.Enqueue(pic);
				}
				else if (!versionIcon &&
					source.SmallImageList != null &&
					!string.IsNullOrEmpty(item.ImageKey) &&
					source.SmallImageList.Images.ContainsKey(item.ImageKey))
				{
					pic.Image = GetCardIcon(item.ImageKey, source.SmallImageList.Images[item.ImageKey], picW, picH);
					pic.SizeMode = PictureBoxSizeMode.Normal;
				}
				int labelX = versionIcon ? 22 : 3;
				Label label = new Label
				{
					Location = new System.Drawing.Point(labelX, picH + 5),
					Size = new System.Drawing.Size(cardW - labelX - 3, 26),
					Text = item.Text,
					AutoEllipsis = true
				};
				card.Controls.Add(pic);
				card.Controls.Add(label);
				if (versionIcon)
				{
					PictureBox versionBadge = new PictureBox
					{
						Location = new System.Drawing.Point(3, picH + 5),
						Size = new System.Drawing.Size(16, 16),
						SizeMode = PictureBoxSizeMode.CenterImage,
						BackColor = System.Drawing.Color.Transparent,
						Image = source.SmallImageList.Images[item.ImageKey]
					};
					versionBadge.Click += (s, ev) => Card_Click(card, ev);
					versionBadge.DoubleClick += (s, ev) => Card_DoubleClick(card, ev);
					card.Controls.Add(versionBadge);
				}
				card.Click += Card_Click;
				card.DoubleClick += Card_DoubleClick;
				card.Paint += (s, pe) =>
				{
					Panel self = (Panel)s;
					Panel selected = panel == routeCardPanel ? selectedRouteCard : selectedTrainCard;
					if (self != selected) return;
					using (Pen pen = new Pen(SystemColors.Highlight, 2))
						pe.Graphics.DrawRectangle(pen, 1, 1, self.Width - 2, self.Height - 2);
				};
				pic.Click += (s, ev) => Card_Click(card, ev);
				pic.DoubleClick += (s, ev) => Card_DoubleClick(card, ev);
				label.Click += (s, ev) => Card_Click(card, ev);
				label.DoubleClick += (s, ev) => Card_DoubleClick(card, ev);
				panel.Controls.Add(card);
			}
			panel.ResumeLayout();
			if (thumbQueue.Count > 0) thumbTimer.Start();
		}

		// Indexes of comboBoxRouteViewMode / comboBoxTrainViewMode items.
		private const int ViewModeSmallCards = 1;
		private const int ViewModeLargeCards = 2;

		/// <summary>Switches one browse tab between ListView and the fixed-size card panel.</summary>
		private void SyncBrowseView(FlowLayoutPanel cardPanel, ListView listView, ComboBox modeBox, Dictionary<string, string> imagePaths)
		{
			if (cardPanel == null) return;
			int mode = modeBox.SelectedIndex;
			bool cards = mode >= ViewModeSmallCards;
			listView.Visible = !cards;
			cardPanel.Visible = cards;
			if (cards) RebuildCards(cardPanel, listView, imagePaths, mode == ViewModeLargeCards);
			else
			{
				thumbTimer.Stop();
				thumbQueue.Clear();
			}
		}

		/// <summary>Case-insensitive substring match for all whitespace-separated query tokens.</summary>
		private static bool MatchesQuery(string text, string query)
		{
			if (string.IsNullOrWhiteSpace(query)) return true;
			string hay = (text ?? "").ToLowerInvariant();
			foreach (string token in query.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
			{
				if (hay.IndexOf(token.ToLowerInvariant(), StringComparison.Ordinal) < 0) return false;
			}
			return true;
		}

		private void ApplySearchFilter(ListView listView, List<BrowseEntry> allItems, string query)
		{
			listView.Items.Clear();
			foreach (BrowseEntry entry in allItems)
			{
				if (MatchesQuery(entry.Text + " " + (entry.Path ?? ""), query))
				{
					ListViewItem item = listView.Items.Add(entry.Text);
					item.ImageKey = entry.ImageKey;
					item.Tag = entry.Path;
				}
			}
		}

		private void textboxRouteSearch_TextChanged(object sender, EventArgs e)
		{
			ApplySearchFilter(listviewRouteFiles, routeItems, textboxRouteSearch.Text);
			SyncBrowseView(routeCardPanel, listviewRouteFiles, comboBoxRouteViewMode, routeImagePaths);
		}

		private void textboxTrainSearch_TextChanged(object sender, EventArgs e)
		{
			ApplySearchFilter(listviewTrainFolders, trainItems, textboxTrainSearch.Text);
			SyncBrowseView(trainCardPanel, listviewTrainFolders, comboBoxTrainViewMode, trainImagePaths);
		}

		private void comboBoxVersionFilter_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (sender == comboBoxRouteVersionFilter && !string.IsNullOrEmpty(currentRouteFolder))
				PopulateRouteList(currentRouteFolder, listviewRouteFiles, false);
			else if (sender == comboBoxTrainVersionFilter && !string.IsNullOrEmpty(currentTrainFolder))
				PopulateTrainList(currentTrainFolder, listviewTrainFolders, false);
		}

		private void comboBoxViewMode_SelectedIndexChanged(object sender, EventArgs e)
		{
			bool route = sender == comboBoxRouteViewMode;
			ComboBox modeBox = route ? comboBoxRouteViewMode : comboBoxTrainViewMode;
			ListView listView = route ? listviewRouteFiles : listviewTrainFolders;
			SyncBrowseView(route ? routeCardPanel : trainCardPanel, listView, modeBox, route ? routeImagePaths : trainImagePaths);
		}

		/// <summary>Adds a route entry if it passes the selected content filter.</summary>
		private ListViewItem AddVersionedItem(ListView listView, string path, string displayName, string imageKey,
			ContentFormat format, ContentFilter filter)
		{
			if (!ContentClassifier.PassesFilter(format, filter)) return null;
			ListViewItem item = listView.Items.Add(displayName);
			item.ImageKey = imageKey;
			item.Tag = path;
			return item;
		}

		private void LoadCompatibilitySignalSets()
		{
			string[] possibleFiles = Directory.GetFiles(Path.CombineDirectory(Program.FileSystem.GetDataFolder("Compatibility"), "Signals"), "*.xml");
			for (int i = 0; i < possibleFiles.Length; i++)
			{
				XmlDocument currentXML = new XmlDocument();
				try
				{
					currentXML.Load(possibleFiles[i]);
					XmlNode node = currentXML.SelectSingleNode("/openBVE/CompatibilitySignals/SignalSetName");
					if (node != null)
					{
						compatibilitySignals.Add(node.InnerText, possibleFiles[i]);
						comboBoxCompatibilitySignals.Items.Add(node.InnerText);
					}
				}
				catch
				{
					//Ignored
				}

			}
		}

		private void textboxRouteFolder_TextChanged(object sender, EventArgs e)
		{
			if (folderPathHidden) return;
			routeFolderRealPath = textboxRouteFolder.Text;
			ApplyRouteFolder(routeFolderRealPath);
		}

		private void ApplyRouteFolder(string Folder)
		{
			if (listviewRouteFiles.Columns.Count == 0 || Path.ContainsInvalidChars(Folder))
			{
				return;
			}
			while (!Directory.Exists(Folder) && Path.IsPathRooted(Folder))
			{
				try
				{
					// ReSharper disable once PossibleNullReferenceException
					Folder = Directory.GetParent(Folder).ToString();
				}
				catch
				{
					// Can't get the root of \\ => https://github.com/leezer3/OpenBVE/issues/468
					// Probably safer overall too
					return;
				}
				
			}

			if (currentRouteFolder != Folder)
			{
				PopulateRouteList(Folder, listviewRouteFiles, false);
			}
			currentRouteFolder = Folder;
			try
			{
				if (Program.CurrentHost.Platform != HostPlatform.AppleOSX && !string.IsNullOrEmpty(Folder) && Folder.Length > 2)
				{
					//BUG: Mono's filesystem watcher can exceed the OS-X handles limit on some systems
					//Triggered by NWM which has 600+ files in the route folder
					routeWatcher?.Dispose();
					routeWatcher = new FileSystemWatcher
					{
						Path = Folder, 
						NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName, 
						Filter = "*.*"
					};
					routeWatcher.Changed += OnRouteFolderChanged;
					routeWatcher.EnableRaisingEvents = true;
				}
			}
			catch
			{
				//Most likely some sort of permissions issue, only means we can't monitor for new files
			}
			if (listviewRouteFiles.Columns.Count > 0)
			{
				listviewRouteFiles.Columns[0].AutoResize(ColumnHeaderAutoResizeStyle.ColumnContent);
			}
		}
		
		private void OnRouteFolderChanged(object sender, EventArgs e)
		{
			//We need to invoke the control so we don't get a cross thread exception
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker) delegate
				{
					OnRouteFolderChanged(this, e);
				});
				return;
			}
			if (populateRouteOnce)
			{
				/*
				 * If we attempt to browse to the temp folder, we'll likely get an infinite loop
				 * from FS changed events, unless we only populate the folder once
				 */
				if (currentRouteFolder == System.IO.Path.GetTempPath())
				{
					return;
				}
			}
			PopulateRouteList(currentRouteFolder, listviewRouteFiles, false);
			populateRouteOnce = currentRouteFolder == System.IO.Path.GetTempPath();
		}

		/// <summary>Populates the route display list from the selected folder</summary>
		/// <param name="routeFolder">The folder containing route files</param>
		/// <param name="listView">The list view to populate</param>
		/// <param name="packages">Whether this is a packaged content folder</param>
		private void PopulateRouteList(string routeFolder, ListView listView, bool packages)
		{
			bool browse = listView == listviewRouteFiles;
			ContentFilter versionFilter = browse ? comboBoxRouteVersionFilter.SelectedItem as ContentFilter : null;
			if (browse)
			{
				thumbTimer.Stop();
				thumbQueue.Clear();
				routeImagePaths.Clear();
			}
			try
			{
				if (routeFolder.Length == 0)
				{
					// drives
					listView.Items.Clear();
					try
					{
						DriveInfo[] driveInfos = DriveInfo.GetDrives();
						for (int i = 0; i < driveInfos.Length; i++)
						{
							ListViewItem Item = listView.Items.Add(driveInfos[i].Name);
							Item.ImageKey = Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows ? @"disk" : @"folder";
							Item.Tag = driveInfos[i].RootDirectory.FullName;
							listView.Tag = null;
						}
					}
					catch
					{
						//Unable to get list of drives
					}
				}
				else if (Directory.Exists(routeFolder))
				{
					listView.Items.Clear();
					
					if (!packages || routeFolder != Program.FileSystem.RouteInstallationDirectory)
					{
						// Show parent if applicable
						try
						{
							DirectoryInfo Info = Directory.GetParent(routeFolder);
							if (Info != null)
							{
								ListViewItem Item = listView.Items.Add("..");
								Item.ImageKey = @"parent";
								Item.Tag = Info.FullName;
								listView.Tag = Info.FullName;
							}
							else
							{
								ListViewItem Item = listView.Items.Add("..");
								Item.ImageKey = @"parent";
								Item.Tag = "";
								listView.Tag = "";
							}
						}
						catch
						{
							//Another permissions issue??
						}
					}
					
					// folders
					try
					{
						string[] Folders = Directory.GetDirectories(routeFolder);
						Array.Sort(Folders, StringComparer.InvariantCultureIgnoreCase);
						for (int i = 0; i < Folders.Length; i++)
						{
							DirectoryInfo info = new DirectoryInfo(Folders[i]);
							if ((info.Attributes & FileAttributes.Hidden) == 0)
							{
								string folderName = System.IO.Path.GetFileName(Folders[i]);
								if (!string.IsNullOrEmpty(folderName) && folderName[0] != '.')
								{
									ListViewItem Item = listView.Items.Add(folderName);
									Item.ImageKey = @"folder";
									Item.Tag = Folders[i];
								}
							}
						}
					}
					catch
					{
						//Another permissions issue??
					}
					// files
					try
					{
						if (Program.CurrentHost.Plugins == null &&
							!Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
						{
							throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
						}
						string[] Files = Directory.GetFiles(routeFolder);
						Array.Sort(Files, StringComparer.InvariantCultureIgnoreCase);
						for (int i = 0; i < Files.Length; i++)
						{
							string fileName;
							if (string.IsNullOrEmpty(Files[i])) return;
							string Extension = System.IO.Path.GetExtension(Files[i]).ToLowerInvariant();
							switch (Extension)
							{
								case ".rw":
								case ".csv":
									fileName = System.IO.Path.GetFileName(Files[i]);
									if (!string.IsNullOrEmpty(fileName) && fileName[0] != '.')
									{
										AddVersionedItem(listView, Files[i], fileName, Extension == ".csv" ? @"csvroute" : @"rwroute",
											ContentClassifier.DetectRoute(Files[i]), versionFilter);
									}
									break;
								case ".dat":
									fileName = System.IO.Path.GetFileName(Files[i]);
									if (fileName == null || Path.IsInvalidDatName(Files[i]))
									{
										continue;
									}
									for (int j = 0; j < Program.CurrentHost.Plugins.Length; j++)
									{
										if (Program.CurrentHost.Plugins[j].Route != null && Program.CurrentHost.Plugins[j].Route.CanLoadRoute(Files[i]))
										{
											AddVersionedItem(listView, Files[i], fileName, @"mechanik",
												ContentClassifier.DetectRoute(Files[i]), versionFilter);
											break;
										}
									}
									break;
								case ".txt":
									if (Path.IsInvalidTxtName(Files[i]))
									{
										continue;
									}
									for (int j = 0; j < Program.CurrentHost.Plugins.Length; j++)
									{
										if (Program.CurrentHost.Plugins[j].Route != null && Program.CurrentHost.Plugins[j].Route.CanLoadRoute(Files[i]))
										{
											string imagePath;
											ContentFormat format = ContentClassifier.DetectRoute(Files[i], out imagePath);
											string iconKey = (format & ContentFormat.Bve6) != 0 ? @"bve6" : @"bve5";
											if (AddVersionedItem(listView, Files[i], System.IO.Path.GetFileName(Files[i]), iconKey, format, versionFilter) != null &&
												browse && !string.IsNullOrEmpty(imagePath))
											{
												routeImagePaths[Files[i]] = imagePath;
											}
											break;
										}
									}
									break;
							}
						}
					}
					catch
					{
						//Ignore all errors
					}
				}
			}
			catch
			{
				//Ignore all errors
			}
			//If this method is triggered whilst the form is disposing, bad things happen...
			if (listView.Columns.Count > 0)
			{
				listView.Columns[0].AutoResize(ColumnHeaderAutoResizeStyle.ColumnContent);
			}
			if (listView == listviewRouteFiles)
			{
				routeItems.Clear();
				foreach (ListViewItem item in listView.Items)
					routeItems.Add(new BrowseEntry(item.Text, item.Tag as string, item.ImageKey));
				ApplySearchFilter(listView, routeItems, textboxRouteSearch.Text);
				SyncBrowseView(routeCardPanel, listView, comboBoxRouteViewMode, routeImagePaths);
			}
		}
		
		// route files
		private void listviewRouteFiles_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (listviewRouteFiles.SelectedItems.Count == 1)
			{
				string t;
				try
				{
					t = listviewRouteFiles.SelectedItems[0].Tag as string;
				}
				catch
				{

					return;
				}
				if (t != null)
				{

					if (File.Exists(t))
					{
						Result.RouteFile = t;
						ShowRoute(false);
					}
					else
					{
						groupboxRouteDetails.Visible = false;
						buttonStart.Enabled = false;
					}
				}
			}
		}

		private void listviewRouteFiles_DoubleClick(object sender, EventArgs e)
		{
			if (listviewRouteFiles.SelectedItems.Count == 1)
			{
				if (listviewRouteFiles.SelectedItems[0].Tag is string t)
				{
					if (t.Length == 0 || Directory.Exists(t))
					{
						SetFolderPath(textboxRouteFolder, true, t);
					}
				}
			}
		}

		private void listviewRouteFiles_KeyDown(object sender, KeyEventArgs e)
		{
			switch (e.KeyCode)
			{
				case Keys.Return:
					listviewRouteFiles_DoubleClick(null, null);
					break;
				case Keys.Back:
					if (listviewRouteFiles.Tag is string t)
					{
						if (t.Length == 0 || Directory.Exists(t))
						{
							SetFolderPath(textboxRouteFolder, true, t);
						}
					}
					break;
			}
		}

		private void listViewRoutePackages_DoubleClick(object sender, EventArgs e)
		{
			if (listViewRoutePackages.SelectedItems.Count == 1)
			{
				if (listViewRoutePackages.SelectedItems[0].Tag is string t)
				{
					if (t.Length == 0 || Directory.Exists(t))
					{
						currentRoutePackageFolder = t;
						PopulateRouteList(currentRoutePackageFolder, listViewRoutePackages, true);
					}
				}
			}
		}

		private void listViewRoutePackages_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (listViewRoutePackages.SelectedItems.Count == 1)
			{
				string t;
				try
				{
					t = listViewRoutePackages.SelectedItems[0].Tag as string;
				}
				catch
				{

					return;
				}
				if (t != null)
				{

					if (File.Exists(t))
					{
						Result.RouteFile = t;
						ShowRoute(false);
					}
					else
					{
						groupboxRouteDetails.Visible = false;
						buttonStart.Enabled = false;
					}
				}
			}
		}

		private void tabcontrolRouteSelection_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (tabcontrolRouteSelection.SelectedIndex == 2)
			{
				PopulateRouteList(currentRoutePackageFolder, listViewRoutePackages, true);
			}
		}

		private void tabcontrolTrainSelection_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (tabcontrolTrainSelection.SelectedIndex == 3)
			{
				PopulateTrainList(currentTrainPackageFolder, listViewTrainPackages, true);
			}
		}

		// route recently
		private void listviewRouteRecently_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (listviewRouteRecently.SelectedItems.Count == 1)
			{
				if (!(listviewRouteRecently.SelectedItems[0].Tag is string t)) return;
				if (!File.Exists(t)) return;
				Result.RouteFile = t;
				ShowRoute(false);
			}
		}

		// =============
		// route details
		// =============

		// route image
		private void pictureboxRouteImage_Click(object sender, EventArgs e)
		{
			if (pictureboxRouteImage.Image != null)
			{
				FormImage.ShowImageDialog(pictureboxRouteImage.Image);
			}
		}

		private void pictureboxRouteMap_Click(object sender, EventArgs e)
		{
			ShowEnlargedRouteImage(true);
		}

		private void pictureboxRouteGradient_Click(object sender, EventArgs e)
		{
			ShowEnlargedRouteImage(false);
		}

		// Opens the enlarged map / gradient view, which also contains the export settings.
		private void ShowEnlargedRouteImage(bool isMap)
		{
			if (isMap ? !routeMapDrawn : !routeGradientDrawn)
			{
				return;
			}
			// Re-render at full size so the enlarged view is sharp, not an upscale of the preview.
			try
			{
				Bitmap image;
				lock (BaseRenderer.GdiPlusLock)
				{
					Font normalFont = Program.Renderer.Fonts.NormalFont.Font;
					using (Font largeFont = new Font(normalFont.FontFamily, normalFont.Size * 2.0f))
					{
						image = isMap
							? Illustrations.CreateRouteMap(1280, 720, false, out _, font: largeFont)
							: Illustrations.CreateRouteGradientProfile(1280, 720, false, font: largeFont);
					}
				}
				using (image)
				{
					FormImage.ShowImageDialog(image, isMap, Result.RouteFile);
				}
			}
			catch
			{
				FormImage.ShowImageDialog(isMap ? pictureboxRouteMap.Image : pictureboxRouteGradient.Image, isMap, Result.RouteFile);
			}
		}

		// route encoding
		private void comboboxRouteEncoding_SelectedIndexChanged(object sender, EventArgs e)
		{
			int i = comboboxRouteEncoding.SelectedIndex;

			if (Result.RouteFile == null && Result.ErrorFile != null)
			{
				//Workaround for the route worker thread
				Result.RouteFile = Result.ErrorFile;
			}
			if (comboboxRouteEncoding.Tag == null)
			{

				if (!(i >= 0 & i < EncodingCodepages.Length)) return;
				Result.RouteEncoding = Encoding.GetEncoding(EncodingCodepages[i]);
				if (i == 0)
				{
					// remove from cache
					for (int j = 0; j < Interface.CurrentOptions.RouteEncodings.Length; j++)
					{
						if (Interface.CurrentOptions.RouteEncodings[j].Value == Result.RouteFile)
						{
							Interface.CurrentOptions.RouteEncodings[j] =
								Interface.CurrentOptions.RouteEncodings[Interface.CurrentOptions.RouteEncodings.Length - 1];
							Array.Resize(ref Interface.CurrentOptions.RouteEncodings,
								Interface.CurrentOptions.RouteEncodings.Length - 1);
							break;
						}
					}
				}
				else
				{
					// add to cache
					int j;
					for (j = 0; j < Interface.CurrentOptions.RouteEncodings.Length; j++)
					{
						if (Interface.CurrentOptions.RouteEncodings[j].Value == Result.RouteFile)
						{
							Interface.CurrentOptions.RouteEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[i];
							break;
						}
					}
					if (j == Interface.CurrentOptions.RouteEncodings.Length)
					{
						Array.Resize(ref Interface.CurrentOptions.RouteEncodings, j + 1);
						Interface.CurrentOptions.RouteEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[i];
						Interface.CurrentOptions.RouteEncodings[j].Value = Result.RouteFile;
					}
				}
				ShowRoute(true);
			}
		}

		private string[] GetCurrentRouteVariants()
		{
			if (Result.RouteFile == null || !File.Exists(Result.RouteFile))
			{
				return Array.Empty<string>();
			}
			if (Program.CurrentHost.Plugins == null)
			{
				Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer);
			}
			if (Program.CurrentHost.Plugins == null)
			{
				return Array.Empty<string>();
			}
			RouteInterface routeInterface = Program.CurrentHost.Plugins.Select(x => x.Route).FirstOrDefault(x => x != null && x.CanLoadRoute(Result.RouteFile));
			return routeInterface?.GetRouteVariants(Result.RouteFile) ?? Array.Empty<string>();
		}

		private void UpdateRouteVariantDropdown()
		{
			string[] variants = GetCurrentRouteVariants();

			comboboxRouteVariant.Tag = new object();
			comboboxRouteVariant.Items.Clear();
			comboboxRouteVariant.Items.Add(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start","route_settings_variant_auto"}));
			comboboxRouteVariant.Items.AddRange(variants);
			int selected = Result.RouteVariant + 1;
			if (selected < 0 || selected >= comboboxRouteVariant.Items.Count)
			{
				selected = 0;
			}
			comboboxRouteVariant.SelectedIndex = selected;
			comboboxRouteVariant.Tag = null;

			labelRouteVariant.Visible = variants.Length > 0;
			comboboxRouteVariant.Visible = variants.Length > 0;

			// Make room for the dropdown at the bottom of the Description tab.
			int imageHeight = variants.Length > 0 ? 184 : 213;
			pictureboxRouteImage.Height = imageHeight;
			textboxRouteDescription.Height = imageHeight;
		}

		private void comboboxRouteVariant_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (comboboxRouteVariant.Tag != null || comboboxRouteVariant.SelectedIndex < 0)
			{
				return;
			}
			Result.RouteVariant = comboboxRouteVariant.SelectedIndex - 1;
			ShowRoute(true);
		}

		private void buttonRouteEncodingLatin1_Click(object sender, EventArgs e)
		{
			for (int i = 1; i < EncodingCodepages.Length; i++)
			{
				if (EncodingCodepages[i] == 1252)
				{
					comboboxRouteEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}

		private void buttonRouteEncodingShiftJis_Click(object sender, EventArgs e)
		{
			for (int i = 1; i < EncodingCodepages.Length; i++)
			{
				if (EncodingCodepages[i] == 932)
				{
					comboboxRouteEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}

		private void buttonRouteEncodingBig5_Click(object sender, EventArgs e)
		{
			for (int i = 1; i < EncodingCodepages.Length; i++)
			{
				if (EncodingCodepages[i] == 950)
				{
					comboboxRouteEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}

		// ===============
		// train selection
		// ===============

		/// <summary>The current train search folder</summary>
		private string currentTrainFolder;
		private bool populateTrainOnce;

		private void textboxTrainFolder_TextChanged(object sender, EventArgs e)
		{
			if (folderPathHidden) return;
			trainFolderRealPath = textboxTrainFolder.Text;
			ApplyTrainFolder(trainFolderRealPath);
		}

		private void ApplyTrainFolder(string Folder)
		{
			if (listviewTrainFolders.Columns.Count == 0 || Path.ContainsInvalidChars(Folder))
			{
				return;
			}
			while (!Directory.Exists(Folder) && Path.IsPathRooted(Folder) && Folder.Length > 2)
			{
				try
				{
					// ReSharper disable once PossibleNullReferenceException
					Folder = Directory.GetParent(Folder).ToString();
				}
				catch
				{
					// Can't get the root of \\ => https://github.com/leezer3/OpenBVE/issues/468
					// Probably safer overall too
					return;
				}
			}
			if (currentTrainFolder != Folder)
			{
				PopulateTrainList(Folder, listviewTrainFolders, false);
			}
			currentTrainFolder = Folder;
			try
			{
				if (Program.CurrentHost.Platform != HostPlatform.AppleOSX && !string.IsNullOrEmpty(Folder) && Folder.Length > 2)
				{
					trainWatcher?.Dispose();
					trainWatcher = new FileSystemWatcher
					{
						Path = Folder, 
						NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName, 
						Filter = "*.*"
					};
					trainWatcher.Changed += OnTrainFolderChanged;
					trainWatcher.EnableRaisingEvents = true;
				}
			}
			catch
			{
				//Most likely some sort of permissions issue, only means we can't monitor for new files
			}
		}

		private void OnTrainFolderChanged(object sender, EventArgs e)
		{
			//We need to invoke the control so we don't get a cross thread exception
			if (InvokeRequired)
			{
				BeginInvoke((MethodInvoker) delegate
				{
					OnTrainFolderChanged(this, e);
				});
				return;
			}
			if (populateTrainOnce)
			{
				/*
				 * If we attempt to browse to the temp folder, we'll likely get an infinite loop
				 * from FS changed events, unless we only populate the folder once
				 */
				if (currentTrainFolder == System.IO.Path.GetTempPath())
				{
					return;
				}
			}
			PopulateTrainList(currentTrainFolder, listviewTrainFolders, false);
			populateTrainOnce = currentTrainFolder == System.IO.Path.GetTempPath();
		}

		/// <summary>Populates the train display list from the selected folder</summary>
		/// <param name="selectedFolder">The folder containing train folders</param>
		/// <param name="listView">The list view to populate</param>
		/// <param name="packages">Whether this is a packaged content folder</param>
		private void PopulateTrainList(string selectedFolder, ListView listView, bool packages)
		{
			ContentFilter versionFilter = listView == listviewTrainFolders ? comboBoxTrainVersionFilter.SelectedItem as ContentFilter : null;
			// error ignored in this case, background thread
			if (Program.CurrentHost.Plugins == null && !Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
			{
				throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
			}
			try
			{
				if (selectedFolder.Length == 0)
				{
					// drives
					listView.Items.Clear();
					try
					{
						DriveInfo[] driveInfos = DriveInfo.GetDrives();
						for (int i = 0; i < driveInfos.Length; i++)
						{
							ListViewItem Item = listView.Items.Add(driveInfos[i].Name);
							Item.ImageKey = Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows ? @"disk" : @"folder";
							
							Item.Tag = driveInfos[i].RootDirectory.FullName;
							listView.Tag = null;
						}
					}
					catch
					{
						//Unable to get list of drives
					}
				}
				else if (Directory.Exists(selectedFolder))
				{
					listView.Items.Clear();
					if (!packages || selectedFolder != Program.FileSystem.TrainInstallationDirectory)
					{
						// parent
						try
						{
							DirectoryInfo Info = Directory.GetParent(selectedFolder);
							if (Info != null)
							{
								ListViewItem Item = listView.Items.Add("..");
								Item.ImageKey = @"parent";
								Item.Tag = Info.FullName;
								listView.Tag = Info.FullName;
							}
							else
							{
								ListViewItem Item = listView.Items.Add("..");
								Item.ImageKey = @"parent";
								Item.Tag = "";
								listView.Tag = "";
							}
						}
						catch
						{
							//Another permissions issue?
						}
					}
					
					// folders
					try
					{
						string[] Folders = Directory.GetDirectories(selectedFolder);
						string[] Files = Directory.GetFiles(selectedFolder);
						Array.Sort(Folders, StringComparer.InvariantCultureIgnoreCase);
						Array.Sort(Files, StringComparer.InvariantCultureIgnoreCase);
						bool checkDirectories = !string.IsNullOrEmpty(Program.FileSystem.MSTSDirectory) &&
						                        selectedFolder.StartsWith(Program.FileSystem.MSTSDirectory, StringComparison.OrdinalIgnoreCase);
						for (int i = 0; i < Folders.Length; i++)
						{
							try
							{
								DirectoryInfo info = new DirectoryInfo(Folders[i]);
								if ((info.Attributes & FileAttributes.Hidden) == 0)
								{
									string folderName = System.IO.Path.GetFileName(Folders[i]);
									if (!string.IsNullOrEmpty(folderName) && folderName[0] != '.')
									{
										ContentFormat version = checkDirectories ? ContentFormat.Msts : ContentClassifier.DetectTrain(Folders[i]);
										if (!ContentClassifier.PassesFilter(version, versionFilter)) continue;
										ListViewItem Item = listView.Items.Add(folderName);
										Item.ImageKey = @"folder";
										if (checkDirectories == false)
										{
											string File = Path.CombineFile(Folders[i], "train.dat");
											if (!System.IO.File.Exists(File))
											{
												File = Path.CombineFile(Folders[i], "train.xml");
											}
											Item.ImageKey = System.IO.File.Exists(File) ? "train" : "folder";
										}
										Item.Tag = Folders[i];
									}
								}
							}
							catch
							{
								//Most likely permissions
							}
						}

						for (int i = 0; i < Files.Length; i++)
						{
							if (!ContentClassifier.PassesFilter(ContentFormat.Msts, versionFilter)) continue;
							for (int j = 0; j < Program.CurrentHost.Plugins.Length; j++)
							{
								string fileName = Path.GetFileName(Files[i]);
								if (fileName[0] == '#' && fileName.EndsWith(".con", StringComparison.InvariantCultureIgnoreCase))
								{
									// MSTS / ORTS use a hash at the start of the filename to deliminate AI consists
									// These generally have missing cabviews etc- Hide from visibility in the main menu
									continue;
								}
								if (Program.CurrentHost.Plugins[j].Train != null && Program.CurrentHost.Plugins[j].Train.CanLoadTrain(Files[i]))
								{
									ListViewItem item = listView.Items.Add(System.IO.Path.GetFileName(Files[i]));
									item.ImageKey = @"msts";
									item.Tag = Files[i];
								}
							}
						}
					}
					catch
					{
						//Ignore all errors
					}
				}
			}
			catch
			{
				//Ignore all errors
			}
			if (listView.Columns.Count > 0)
			{
				listView.Columns[0].AutoResize(ColumnHeaderAutoResizeStyle.ColumnContent);
			}
			if (listView == listviewTrainFolders)
			{
				trainItems.Clear();
				foreach (ListViewItem item in listView.Items)
					trainItems.Add(new BrowseEntry(item.Text, item.Tag as string, item.ImageKey));
				ApplySearchFilter(listView, trainItems, textboxTrainSearch.Text);
				trainImagePaths.Clear();
				string scenarioRoot = !string.IsNullOrEmpty(currentRouteFolder) ? currentRouteFolder : Program.FileSystem.RouteInstallationDirectory;
				foreach (var pair in ContentClassifier.BuildVehicleImageMap(scenarioRoot))
					trainImagePaths[pair.Key] = pair.Value;
				SyncBrowseView(trainCardPanel, listView, comboBoxTrainViewMode, trainImagePaths);
			}
		}

		// train folders
		private void listviewTrainFolders_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (listviewTrainFolders.SelectedItems.Count == 1)
			{
				string t;
				try
				{
					t = listviewTrainFolders.SelectedItems[0].Tag as string;
				}
				catch (Exception)
				{
					return;
				}
				if (t != null) {
					if (t.EndsWith(".con", StringComparison.InvariantCultureIgnoreCase))
					{
						Result.TrainFolder = t;
						ShowTrain(false);
					}
					else if (Directory.Exists(t)) 
					{
						try
						{
							string File = Path.CombineFile(t, "train.dat");
							if (!System.IO.File.Exists(File))
							{
								File = Path.CombineFile(t, "train.xml");
							}
							
							if (System.IO.File.Exists(File))
							{
								Result.TrainFolder = t;
								ShowTrain(false);
								if (checkboxTrainDefault.Checked) checkboxTrainDefault.Checked = false;
							}
							else
							{
								lock (previewLock)
								{
									groupboxTrainDetails.Visible = false;
									buttonStart.Enabled = false;
								}
							}
						}
						catch
						{
							//Ignored
						}
					}
				}
			}
		}
		private void listviewTrainFolders_DoubleClick(object sender, EventArgs e)
		{
			if (!Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
			{
				throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
			}
			if (listviewTrainFolders.SelectedItems.Count == 1) {
				if (listviewTrainFolders.SelectedItems[0].Tag is string t) {
					if (t.Length == 0)
					{
						//Pop up to parent directory
						SetFolderPath(textboxTrainFolder, false, t);
						return;
					}
					if (Directory.Exists(t))
					{
						string[] newDirectories = Directory.EnumerateDirectories(t).ToArray();
						bool shouldEnter = true;
						for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
						{
							if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(t))
							{
								shouldEnter = false;
								break;
							}
						}
						if (shouldEnter || newDirectories.Length > 5)
						{
							/*
							 * Either a train folder with more than 5 subdirs (false positive?)
							 * Or a plain folder
							 */
							SetFolderPath(textboxTrainFolder, false, t);
							return;
						}

						foreach (string dir in newDirectories)
						{
							for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
							{
								if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(dir))
								{
									SetFolderPath(textboxTrainFolder, false, t);
									return;
								}
							}
						}
						string[] splitPath = t.Split('\\', '/');
						if (splitPath.Length < 3)
						{
							//If we're on less than the 3rd level subdir assume it may be a false positive
							SetFolderPath(textboxTrainFolder, false, t);
						}
					}
				}
			}
		}

		private void listViewTrainPackages_DoubleClick(object sender, EventArgs e)
		{
			if (!Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
			{
				throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
			}
			if (listViewTrainPackages.SelectedItems.Count == 1) {
				if (listViewTrainPackages.SelectedItems[0].Tag is string t) {
					if (t.Length == 0)
					{
						//Pop up to parent directory
						currentTrainPackageFolder = t;
						PopulateTrainList(currentTrainPackageFolder, listViewTrainPackages, true);
						return;
					}
					if (Directory.Exists(t))
					{
						string[] newDirectories = Directory.EnumerateDirectories(t).ToArray();
						bool shouldEnter = true;
						for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
						{
							if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(t))
							{
								shouldEnter = false;
								break;
							}
						}
						if (shouldEnter || newDirectories.Length > 5)
						{
							/*
							 * Either a train folder with more than 5 subdirs (false positive?)
							 * Or a plain folder
							 */
							currentTrainPackageFolder = t;
							PopulateTrainList(currentTrainPackageFolder, listViewTrainPackages, true);
							return;
						}

						foreach (string dir in newDirectories)
						{
							for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
							{
								if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(dir))
								{
									currentTrainPackageFolder = t;
									PopulateTrainList(currentTrainPackageFolder, listViewTrainPackages, true);
									return;
								}
							}
						}
						string[] splitPath = t.Split('\\', '/');
						if (splitPath.Length < 3)
						{
							//If we're on less than the 3rd level subdir assume it may be a false positive
							currentTrainPackageFolder = t;
							PopulateTrainList(currentTrainPackageFolder, listViewTrainPackages, true);
						}
					}
				}
			}
		}

		private void listViewTrainPackages_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (listViewTrainPackages.SelectedItems.Count == 1)
			{
				string t;
				try
				{
					t = listViewTrainPackages.SelectedItems[0].Tag as string;
				}
				catch (Exception)
				{
					return;
				}
				if (t != null) {
					if (Directory.Exists(t)) {
						try
						{
							string File = Path.CombineFile(t, "train.dat");
							if (!System.IO.File.Exists(File))
							{
								File = Path.CombineFile(t, "train.xml");
							}
							if (System.IO.File.Exists(File))
							{
								Result.TrainFolder = t;
								ShowTrain(false);
								if (checkboxTrainDefault.Checked) checkboxTrainDefault.Checked = false;
							}
							else
							{
								lock (previewLock)
								{
									groupboxTrainDetails.Visible = false;
									buttonStart.Enabled = false;
								}
							}
						}
						catch
						{
							//Ignored
						}
					}
				}
			}
		}

		private void listviewTrainFolders_KeyDown(object sender, KeyEventArgs e) {
			switch (e.KeyCode) {
				case Keys.Return:
					listviewTrainFolders_DoubleClick(null, null);
					break;
				case Keys.Back:
					if (listviewTrainFolders.Tag is string t) {
						if (t.Length == 0 || Directory.Exists(t)) {
							SetFolderPath(textboxTrainFolder, false, t);
						}
					} break;
			}
		}

		// train recently
		private void listviewTrainRecently_SelectedIndexChanged(object sender, EventArgs e) {
			if (listviewTrainRecently.SelectedItems.Count == 1) {
				if (!(listviewTrainRecently.SelectedItems[0].Tag is string t) || !Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
				{
					return;
				}

				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(t))
					{
						Result.TrainFolder = t;
						ShowTrain(false);
						if (checkboxTrainDefault.Checked) checkboxTrainDefault.Checked = false;
						return;
					}
				}
				// No plugin reports able to load the selected train
				groupboxTrainDetails.Visible = false;
				buttonStart.Enabled = false;
			}
		}

		// train default
		private void CheckboxTrainDefaultCheckedChanged(object sender, EventArgs e) {
			if (checkboxTrainDefault.Checked) {
				if (listviewTrainFolders.SelectedItems.Count == 1) {
					listviewTrainFolders.SelectedItems[0].Selected = false;
				}
				if (listviewTrainRecently.SelectedItems.Count == 1) {
					listviewTrainRecently.SelectedItems[0].Selected = false;
				}
				ShowDefaultTrain();
			}
		}
		

		// =============
		// train details
		// =============

		// train image
		private void pictureboxTrainImage_Click(object sender, EventArgs e) {
			if (pictureboxTrainImage.Image != null) {
				FormImage.ShowImageDialog(pictureboxTrainImage.Image);
			}
		}

		// train encoding
		private void comboboxTrainEncoding_SelectedIndexChanged(object sender, EventArgs e) {
			if (comboboxTrainEncoding.Tag == null) {
				int i = comboboxTrainEncoding.SelectedIndex;
				if (i >= 0 & i < EncodingCodepages.Length) {
					Result.TrainEncoding = Encoding.GetEncoding(EncodingCodepages[i]);
					if (i == 0) {
						// remove from cache
						for (int j = 0; j < Interface.CurrentOptions.TrainEncodings.Length; j++) {
							if (Interface.CurrentOptions.TrainEncodings[j].Value == Result.TrainFolder) {
								Interface.CurrentOptions.TrainEncodings[j] = Interface.CurrentOptions.TrainEncodings[Interface.CurrentOptions.TrainEncodings.Length - 1];
								Array.Resize(ref Interface.CurrentOptions.TrainEncodings, Interface.CurrentOptions.TrainEncodings.Length - 1);
								break;
							}
						}
					} else {
						// add to cache
						int j; for (j = 0; j < Interface.CurrentOptions.TrainEncodings.Length; j++) {
							if (Interface.CurrentOptions.TrainEncodings[j].Value == Result.TrainFolder) {
								Interface.CurrentOptions.TrainEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[i];
								break;
							}
						} if (j == Interface.CurrentOptions.TrainEncodings.Length) {
							Array.Resize(ref Interface.CurrentOptions.TrainEncodings, j + 1);
							Interface.CurrentOptions.TrainEncodings[j].Codepage = (TextEncoding.Encoding)EncodingCodepages[i];
							Interface.CurrentOptions.TrainEncodings[j].Value = Result.TrainFolder;
						}
					}
					ShowTrain(true);
				}
			}
		}
		private void buttonTrainEncodingLatin1_Click(object sender, EventArgs e) {
			for (int i = 1; i < EncodingCodepages.Length; i++) {
				if (EncodingCodepages[i] == 1252) {
					comboboxTrainEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}
		private void buttonTrainEncodingShiftJis_Click(object sender, EventArgs e) {
			for (int i = 1; i < EncodingCodepages.Length; i++) {
				if (EncodingCodepages[i] == 932) {
					comboboxTrainEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}
		private void buttonTrainEncodingBig5_Click(object sender, EventArgs e) {
			for (int i = 1; i < EncodingCodepages.Length; i++) {
				if (EncodingCodepages[i] == 950) {
					comboboxTrainEncoding.SelectedIndex = i;
					return;
				}
			}
			System.Media.SystemSounds.Hand.Play();
		}

		
		// =====
		// start
		// =====

		// start
		private readonly object StartGame = new object();

		private const string Bve56TrainUnsupported = "BVE5/BVE6 trains unsupported. Select another train.";

		private static bool CanLoadTrain(string folder)
		{
			if (string.IsNullOrEmpty(folder) || Program.CurrentHost.Plugins == null) return false;
			for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
			{
				if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(folder))
					return true;
			}
			return false;
		}

		private void buttonStart_Click(object sender, EventArgs e) {
			if (Result.RouteFile != null && Result.TrainFolder != null)
			{
				bool canLoadRoute = false;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.CanLoadRoute(Result.RouteFile))
					{
						canLoadRoute = true;
						break;
					}
				}

				if (canLoadRoute && CanLoadTrain(Result.TrainFolder))
				{
					Result.Start = true;
					buttonClose_Click(StartGame, e);
					//HACK: Call Application.DoEvents() to force the message pump to process all pending messages when the form closes
					//This fixes the main form failing to close on Linux
					Application.DoEvents();
				}
			} else {
				System.Media.SystemSounds.Exclamation.Play();
			}
		}
		
		
		// =========
		// functions
		// =========

		private BlockingCollection<LaunchParameters> previewRouteResultQueue;
		private CancellationTokenSource previewRouteCancelTokenSource;
		private Task previewRouteTask;
		private bool previewRouteIsLoading;

		private void InitializePreviewRouteThread()
		{
			previewRouteResultQueue = new BlockingCollection<LaunchParameters>();
			previewRouteCancelTokenSource = new CancellationTokenSource();
			previewRouteTask = Task.Run(() => PreviewRoute(previewRouteCancelTokenSource.Token));
		}

		private void PreviewRoute(CancellationToken cancelToken)
		{
			while (!previewRouteResultQueue.IsCompleted)
			{
				// Wait for a item to be put into the queue.
				LaunchParameters result;
				try
				{
					bool takeSuccess = previewRouteResultQueue.TryTake(out result, Timeout.Infinite, cancelToken);

					if (!takeSuccess)
					{
						continue;
					}
				}
				catch (OperationCanceledException)
				{
					// Preview thread has been cancelled.
					return;
				}

				// Gets the last item put into the queue at this time.
				{
					while (previewRouteResultQueue.TryTake(out LaunchParameters tmp))
					{
						result = tmp;
					}
					// The queue is empty.
				}

				// Load the route.
				Exception ex = null;
				previewRouteIsLoading = true;
				try
				{
					PreviewLoadRoute(result);
				}
				catch (Exception e)
				{
					ex = e;
				}
				

				// If it is not canceled during loading, show the route information.
				if (!Loading.Cancel)
				{
					Invoke((MethodInvoker) delegate
					{
						ShowRouteInformation(ex, result.FullPreview);
					});
				}
				else
				{
					Loading.Cancel = false;
				}

				previewRouteIsLoading = false;
			}
		}

		private void PreviewLoadRoute(LaunchParameters result)
		{
			if (!Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
			{
				throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
			}

			Game.Reset(false);

			// ReSharper disable once AssignNullToNotNullAttribute - Already checked when loading plugins
			RouteInterface routeInterface = Program.CurrentHost.Plugins.Select(x => x.Route).FirstOrDefault(x => x != null && x.CanLoadRoute(result.RouteFile));

			if (routeInterface == null)
			{
				throw new Exception($"No plugins capable of loading route file {result.RouteFile} were found.");
			}

			// ReSharper disable once RedundantCast
			object route = (object)Program.CurrentRoute; //must cast to allow us to use the ref keyword.
			string railwayFolder = Program.FileSystem.GetRailwayFolder(result.RouteFile, Application.StartupPath);
			string objectFolder = Path.CombineDirectory(railwayFolder, "Object");
			string soundFolder = Path.CombineDirectory(railwayFolder, "Sound");

			routeInterface.RouteVariantIndex = result.RouteVariant;
			if (routeInterface.LoadRoutePreview(result.RouteFile, result.RouteEncoding, null, objectFolder, soundFolder, result.FullPreview, ref route))
			{
				Program.CurrentRoute = (CurrentRoute)route;
				return;
			}

			if (routeInterface.LastException != null)
			{
				throw routeInterface.LastException; //Re-throw last exception generated by the route parser plugin so that the UI thread captures it
			}

			throw new Exception($"An unknown error was encountered whilst attempting to parser the route file {result.RouteFile}");
		}

		/// <summary>Lock to be held when the route / train details are being updated</summary>
		private readonly object previewLock = new object();
		/// <summary>Whether the current route has finished loading and can be used to draw the route illustrations</summary>
		private bool routeDetailsReady;
		/// <summary>Whether the full route data needed for the map and gradient is available</summary>
		private bool routeTrackReady;
		/// <summary>Whether a full route preview is already queued or loading</summary>
		private bool routeTrackLoading;
		/// <summary>Whether the route map has been drawn for the current preview</summary>
		private bool routeMapDrawn;
		/// <summary>Whether the route gradient has been drawn for the current preview</summary>
		private bool routeGradientDrawn;

		private void ClearRouteIllustrations()
		{
			pictureboxRouteMap.Image = null;
			pictureboxRouteGradient.Image = null;
			routeMapDrawn = false;
			routeGradientDrawn = false;
		}

		private void ShowLoadingIcon(PictureBox pictureBox)
		{
			string file = Path.CombineFile(Program.FileSystem.GetDataFolder("Menu"), "loading.png");
			try
			{
				pictureBox.Image = new Bitmap(file);
			}
			catch
			{
				pictureBox.Image = null;
			}
		}

		private void LoadTrackPreview()
		{
			if (tabcontrolRouteDetails.SelectedTab == tabpageRouteMap)
			{
				ShowLoadingIcon(pictureboxRouteMap);
			}
			else if (tabcontrolRouteDetails.SelectedTab == tabpageRouteGradient)
			{
				ShowLoadingIcon(pictureboxRouteGradient);
			}

			if (routeTrackLoading || previewRouteResultQueue == null)
			{
				return;
			}
			routeTrackLoading = true;
			Result.FullPreview = true;
			previewRouteResultQueue.Add(Result);
			Result.FullPreview = false;
			Cursor = System.Windows.Forms.Cursors.WaitCursor;
		}

		private void UpdateRouteIllustrations()
		{
			if (!routeDetailsReady)
			{
				return;
			}

			bool mapSelected = tabcontrolRouteDetails.SelectedTab == tabpageRouteMap;
			bool gradientSelected = tabcontrolRouteDetails.SelectedTab == tabpageRouteGradient;
			if (!mapSelected && !gradientSelected)
			{
				return;
			}
			if (!routeTrackReady)
			{
				LoadTrackPreview();
				return;
			}

			try
			{
				lock (BaseRenderer.GdiPlusLock)
				{
					if (mapSelected)
					{
						if (routeMapDrawn)
						{
							return;
						}
						pictureboxRouteMap.Image = Illustrations.CreateRouteMap(pictureboxRouteMap.Width, pictureboxRouteMap.Height, false, out _, font: Program.Renderer.Fonts.NormalFont.Font);
						routeMapDrawn = true;
					}
					else if (gradientSelected)
					{
						if (routeGradientDrawn)
						{
							return;
						}
						pictureboxRouteGradient.Image = Illustrations.CreateRouteGradientProfile(pictureboxRouteGradient.Width, pictureboxRouteGradient.Height, false, font: Program.Renderer.Fonts.NormalFont.Font);
						routeGradientDrawn = true;
					}
				}
			}
			catch (Exception ex)
			{
				textboxRouteDescription.Text = ex.Message;
				tabcontrolRouteDetails.SelectedTab = tabpageRouteDescription;
			}
		}

		/// <summary>Reads the BVE5 scenario header fields for the Details description pane (title, route, vehicle, author, comment).</summary>
		private static string GetBve5ScenarioInfo(string scenarioPath)
		{
			string text = ContentClassifier.ReadScenarioText(scenarioPath);
			if (text == null) return null;
			StringBuilder sb = new StringBuilder();
			foreach (string rawLine in text.Split('\n'))
			{
				string line = rawLine.Trim('\r').Trim();
				int eq = line.IndexOf('=');
				if (eq <= 0) continue;
				string key = line.Substring(0, eq).Trim();
				string value = line.Substring(eq + 1).Trim();
				if (value.Length == 0) continue;
				if (string.Equals(key, "Title", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(key, "RouteTitle", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(key, "VehicleTitle", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(key, "Author", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(key, "Comment", StringComparison.OrdinalIgnoreCase))
				{
					if (sb.Length > 0) sb.AppendLine();
					sb.Append(key).Append(": ").Append(value);
				}
			}
			return sb.Length > 0 ? sb.ToString().ConvertNewlinesToCrLf() : null;
		}

		private void ShowRouteInformation(Exception e, bool fullPreview)
		{
			lock (previewLock)
			{
				try
				{
					if (e != null)
					{
						throw e;
					}

					// image
					string scenarioImage;
					if (Result.RouteFile != null && routeImagePaths.TryGetValue(Result.RouteFile, out scenarioImage))
					{
						TryLoadImage(pictureboxRouteImage, scenarioImage);
					}
					else if (!string.IsNullOrEmpty(Program.CurrentRoute.Image))
					{
						TryLoadImage(pictureboxRouteImage, Program.CurrentRoute.Image);
					}
					else
					{
						string[] f = { ".png", ".bmp", ".gif", ".tiff", ".tif", ".jpeg", ".jpg" };
						int i;
						for (i = 0; i < f.Length; i++)
						{
							string g = Path.CombineFile(Path.GetDirectoryName(Result.RouteFile),
								System.IO.Path.GetFileNameWithoutExtension(Result.RouteFile) + f[i]);
							if (File.Exists(g))
							{
								try
								{
									using (var fs = new FileStream(g, FileMode.Open, FileAccess.Read))
									{
										pictureboxRouteImage.Image = new Bitmap(fs);
									}
								}
								catch
								{
									pictureboxRouteImage.Image = null;
								}

								break;
							}
						}

						if (i == f.Length)
						{
							TryLoadImage(pictureboxRouteImage, "route_unknown.png");
						}
					}

					// description
					string routeDescription = Program.CurrentRoute.Comment.ConvertNewlinesToCrLf();
					string scenarioInfo = GetBve5ScenarioInfo(Result.RouteFile);
					if (!string.IsNullOrEmpty(scenarioInfo)) routeDescription = scenarioInfo;
					textboxRouteDescription.Text = routeDescription.Length != 0 ? routeDescription : System.IO.Path.GetFileNameWithoutExtension(Result.RouteFile);
					textboxRouteEncodingPreview.Text = routeDescription.ConvertNewlinesToCrLf();
					if (Interface.CurrentOptions.TrainName != null)
					{
						checkboxTrainDefault.Text = $@"{Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start","train_usedefault"})} ({Interface.CurrentOptions.TrainName})";
					}
					else
					{
						checkboxTrainDefault.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start","train_usedefault"});
					}

					Result.ErrorFile = null;
				}
				catch (Exception ex)
				{
					TryLoadImage(pictureboxRouteImage, "route_error.png");
					textboxRouteDescription.Text = ex.Message;
					textboxRouteEncodingPreview.Text = "";
					routeDetailsReady = false;
					routeTrackReady = false;
					routeTrackLoading = false;
					labelRouteVariant.Visible = false;
					comboboxRouteVariant.Visible = false;
					pictureboxRouteImage.Height = 213;
					textboxRouteDescription.Height = 213;
					ClearRouteIllustrations();
					Result.ErrorFile = Result.RouteFile;
					Result.RouteFile = null;
					checkboxTrainDefault.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start","train_usedefault"});
				}

				if (checkboxTrainDefault.Checked)
				{
					ShowDefaultTrain();
				}

				Cursor = System.Windows.Forms.Cursors.Default;
				routeDetailsReady = Result.RouteFile != null;
				routeTrackLoading = false;
				routeTrackReady = routeDetailsReady && fullPreview;
				if (!fullPreview)
				{
					//Deliberately select the tab when the process is complete
					//This hopefully fixes another instance of the 'grey tabs' bug
					tabcontrolRouteDetails.SelectedTab = tabpageRouteDescription;
				}
				UpdateRouteIllustrations();

				buttonStart.Enabled = Result.RouteFile != null && CanLoadTrain(Result.TrainFolder);
			}
		}

		internal void DisposePreviewRouteThread()
		{
			if (previewRouteIsLoading)
			{
				Loading.Cancel = true;
			}

			previewRouteResultQueue?.CompleteAdding();
			previewRouteCancelTokenSource?.Cancel();

			if (previewRouteTask != null && !previewRouteTask.IsCompleted)
			{
				Console.WriteLine(@"Wait for Preview Thread to finish...");
				previewRouteTask.Wait();
				previewRouteTask = null;
				Console.WriteLine(@"Preview Thread finished.");
			}

			previewRouteResultQueue?.Dispose();
			previewRouteCancelTokenSource?.Dispose();

			previewRouteResultQueue = null;
			previewRouteCancelTokenSource = null;
		}


		// show route
		private void ShowRoute(bool userSelectedEncoding)
		{
			Cursor = System.Windows.Forms.Cursors.WaitCursor;
			TryLoadImage(pictureboxRouteImage, "loading.png");
			groupboxRouteDetails.Visible = true;
			textboxRouteDescription.Text = Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"start","route_processing"});
			routeDetailsReady = false;
			routeTrackReady = false;
			routeTrackLoading = false;
			Result.FullPreview = false;
			ClearRouteIllustrations();
			if (!userSelectedEncoding)
			{
				// A freshly selected route starts on automatic variant selection.
				Result.RouteVariant = -1;
			}
			UpdateRouteVariantDropdown();

			// determine encoding
			if (!userSelectedEncoding)
			{
				Result.RouteEncoding = TextEncoding.GetSystemEncodingFromFile(Result.RouteFile);
				comboboxRouteEncoding.Tag = new object();
				comboboxRouteEncoding.SelectedIndex = 0;
				comboboxRouteEncoding.Items[0] = $"{Result.RouteEncoding.EncodingName} - {Result.RouteEncoding.CodePage}";
				comboboxRouteEncoding.Tag = null;

				comboboxRouteEncoding.Tag = new object();
				int i;
				for (i = 0; i < Interface.CurrentOptions.RouteEncodings.Length; i++)
				{
					if (Interface.CurrentOptions.RouteEncodings[i].Value == Result.RouteFile)
					{
						int j;
						for (j = 1; j < EncodingCodepages.Length; j++)
						{
							if ((TextEncoding.Encoding)EncodingCodepages[j] == Interface.CurrentOptions.RouteEncodings[i].Codepage)
							{
								comboboxRouteEncoding.SelectedIndex = j;
								Result.RouteEncoding = Encoding.GetEncoding(EncodingCodepages[j]);
								break;
							}
						}

						if (j == EncodingCodepages.Length)
						{
							comboboxRouteEncoding.SelectedIndex = 0;
							Result.RouteEncoding = Encoding.UTF8;
						}

						break;
					}
				}

				comboboxRouteEncoding.Tag = null;
			}

			if (previewRouteIsLoading)
			{
				Loading.Cancel = true;
			}

			previewRouteResultQueue.Add(Result);
		}

		// show train
		private void ShowTrain(bool userSelectedEncoding)
		{
			lock (previewLock)
			{
				labelTrainWarning.Visible = false;
				if (!Program.CurrentHost.LoadPlugins(Program.FileSystem, Interface.CurrentOptions, out _, Program.TrainManager, Program.Renderer))
				{
					throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
				}

				bool canLoad = false;
				string trainImage = string.Empty;
				// ReSharper disable once PossibleNullReferenceException - Already checked when loading plugins
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.CanLoadTrain(Result.TrainFolder))
					{
						canLoad = true;
						trainImage = Program.CurrentHost.Plugins[i].Train.GetImage(Result.TrainFolder);
						if (!userSelectedEncoding)
						{
							string descriptionFile = Path.CombineFile(Result.TrainFolder, "train.txt");
							if (!File.Exists(descriptionFile))
							{
								descriptionFile = Path.CombineFile(Result.TrainFolder, "readme.txt");
							}

							if (!File.Exists(descriptionFile))
							{
								descriptionFile = Path.CombineFile(Result.TrainFolder, "read me.txt");
							}
							Result.TrainEncoding = TextEncoding.GetSystemEncodingFromFile(descriptionFile);
							comboboxTrainEncoding.Tag = new object();
							comboboxTrainEncoding.SelectedIndex = 0;
							comboboxTrainEncoding.Items[0] = $"{Result.TrainEncoding.EncodingName} - {Result.TrainEncoding.CodePage}";

							comboboxTrainEncoding.Tag = null;
							for (int k = 0; k < Interface.CurrentOptions.TrainEncodings.Length; k++)
							{
								if (Interface.CurrentOptions.TrainEncodings[k].Value == Result.TrainFolder)
								{
									int j;
									for (j = 1; j < EncodingCodepages.Length; j++)
									{
										if ((TextEncoding.Encoding)EncodingCodepages[j] == Interface.CurrentOptions.TrainEncodings[k].Codepage)
										{
											comboboxTrainEncoding.SelectedIndex = j;
											Result.TrainEncoding = Encoding.GetEncoding(EncodingCodepages[j]);
											break;
										}
									}

									if (j == EncodingCodepages.Length)
									{
										comboboxTrainEncoding.SelectedIndex = 0;
										Result.TrainEncoding = Encoding.UTF8;
									}

									break;
								}
							}

							panelTrainEncoding.Enabled = true;
							comboboxTrainEncoding.Tag = null;
						}

						textboxTrainDescription.Text = Program.CurrentHost.Plugins[i].Train.GetDescription(Result.TrainFolder, Result.TrainEncoding);
						break;
					}
				}

				if (!canLoad)
				{
					groupboxTrainDetails.Visible = false;
					buttonStart.Enabled = false;
					//No plugin capable of loading train found
					return;
				}

				
				if (!string.IsNullOrEmpty(trainImage))
				{
					try
					{
						Image image = Image.FromFile(trainImage);
						pictureboxTrainImage.Image = image;
						pictureboxTrainImage.Enabled = true;
					}
					catch
					{
						TryLoadImage(pictureboxTrainImage, "train_unknown.png");
						pictureboxTrainImage.Enabled = false;
					}
				}
				else
				{
					TryLoadImage(pictureboxTrainImage, "train_unknown.png");
					pictureboxTrainImage.Enabled = false;
				}

				groupboxTrainDetails.Visible = true;
				labelTrainEncoding.Enabled = true;
				labelTrainEncodingPreview.Enabled = true;
				textboxTrainEncodingPreview.Enabled = true;
				buttonStart.Enabled = Result.RouteFile != null && Result.TrainFolder != null;
			}
		}

		// show default train
		private void ShowDefaultTrain() {
			string vehicleTitle;
			string trainFolder = ContentClassifier.GetDefaultTrainFolder(Result.RouteFile, out vehicleTitle);
			if (!string.IsNullOrEmpty(trainFolder))
			{
				Result.TrainFolder = trainFolder;
				ShowTrain(false);
				if (!groupboxTrainDetails.Visible)
				{
					// No installed train plugin handles BVE5/6 vehicles; show the detected default instead of an error or blank panel.
					lock (previewLock)
					{
					textboxTrainDescription.Text = string.IsNullOrEmpty(vehicleTitle) ? System.IO.Path.GetFileName(trainFolder) : vehicleTitle;
					labelTrainWarning.Text = Bve56TrainUnsupported;
					labelTrainWarning.Visible = true;
					TryLoadImage(pictureboxTrainImage, "train_unknown.png");
					labelTrainEncoding.Enabled = false;
					panelTrainEncoding.Enabled = false;
					labelTrainEncodingPreview.Enabled = false;
					textboxTrainEncodingPreview.Enabled = false;
					textboxTrainEncodingPreview.Text = "";
					groupboxTrainDetails.Visible = Result.RouteFile != null;
					}
				}
				return;
			}
			trainFolder = Loading.GetDefaultTrainFolder(Result.RouteFile);
			if (!string.IsNullOrEmpty(trainFolder))
			{
				Result.TrainFolder = trainFolder;
				ShowTrain(false);
				return;
			}
			// train not found
			Result.TrainFolder = null;
			lock (previewLock)
			{
				labelTrainWarning.Visible = false;
				if (!string.IsNullOrEmpty(Interface.CurrentOptions.TrainDownloadLocation))
				{
					string s = (Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "start", "train_notfound_download" }) + Interface.CurrentOptions.TrainDownloadLocation).ConvertNewlinesToCrLf();
					s = s.Replace("[train]", Interface.CurrentOptions.TrainName);
					textboxTrainDescription.Text = s;
					TryLoadImage(pictureboxTrainImage, "train_link.png");
				}
				else
				{
					textboxTrainDescription.Text = (Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "start", "train_notfound" }) + Interface.CurrentOptions.TrainName).ConvertNewlinesToCrLf();
					TryLoadImage(pictureboxTrainImage, "train_error.png");
				}

				
				comboboxTrainEncoding.Tag = new object();
				comboboxTrainEncoding.SelectedIndex = 0;
				comboboxTrainEncoding.Tag = null;
				labelTrainEncoding.Enabled = false;
				panelTrainEncoding.Enabled = false;
				labelTrainEncodingPreview.Enabled = false;
				textboxTrainEncodingPreview.Enabled = false;
				textboxTrainEncodingPreview.Text = "";
				groupboxTrainDetails.Visible = Result.RouteFile != null;
			}
		}

	}
}
