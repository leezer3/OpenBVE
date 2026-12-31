using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Security.Permissions;
using System.Windows.Forms;
using OpenBveApi.Interface;
using Reactive.Bindings;
using Reactive.Bindings.Binding;
using Reactive.Bindings.Extensions;
using TrainEditor2.Extensions;
using TrainEditor2.Models.Others;
using TrainEditor2.Models.Trains;
using TrainEditor2.Systems;
using TrainEditor2.ViewModels;
using TrainEditor2.ViewModels.Others;
using TrainEditor2.ViewModels.Trains;

namespace TrainEditor2.Views
{
	public partial class FormEditor : Form
	{
		private readonly CompositeDisposable disposable;

		private readonly AppViewModel app;

		private TreeNode TreeViewCarsTopNode
		{
			get
			{
				if (treeViewCars.Nodes.Count == 0)
				{
					treeViewCars.Nodes.Add(new TreeNode());
				}

				return treeViewCars.Nodes[0];
			}
			// ReSharper disable once UnusedMember.Local
			set
			{
				treeViewCars.Nodes.Clear();
				treeViewCars.Nodes.Add(value);
				treeViewCars.ExpandAll();
				treeViewCars.SelectedNode = treeViewCars.Nodes
					.OfType<TreeNode>()
					.Select(y => SearchTreeNode(app.SelectedItem.Value, y))
					.FirstOrDefault(y => y != null);
				app.SelectedItem.ForceNotify();
			}
		}

		private TreeNode TreeViewPanelTopNode
		{
			get
			{
				if (treeViewPanel.Nodes.Count == 0)
				{
					treeViewPanel.Nodes.Add(new TreeNode());
				}

				return treeViewPanel.Nodes[0];
			}
			// ReSharper disable once UnusedMember.Local
			set
			{
				treeViewPanel.Nodes.Clear();
				treeViewPanel.Nodes.Add(value);
				treeViewPanel.ExpandAll();
				treeViewPanel.SelectedNode = treeViewPanel.Nodes
					.OfType<TreeNode>()
					.Select(z => SearchTreeNode(app.Panel.Value.SelectedTreeItem.Value, z))
					.FirstOrDefault(z => z != null);
				app.Panel.Value.SelectedTreeItem.ForceNotify();
			}
		}

		private ListViewItem ListViewPanelSelectedItem
		{
			get
			{
				if (listViewPanel.SelectedItems.Count == 1)
				{
					return listViewPanel.SelectedItems[0];
				}

				return null;
			}
			// ReSharper disable once UnusedMember.Local
			set
			{
				foreach (ListViewItem item in listViewPanel.Items.OfType<ListViewItem>().Where(x => x.Selected))
				{
					item.Selected = false;
				}

				if (value != null)
				{
					value.Selected = true;
				}
			}
		}

		private TreeNode TreeViewSoundTopNode
		{
			get
			{
				if (treeViewSound.Nodes.Count == 0)
				{
					treeViewSound.Nodes.Add(new TreeNode());
				}

				return treeViewSound.Nodes[0];
			}
			// ReSharper disable once UnusedMember.Local
			set
			{
				treeViewSound.Nodes.Clear();
				treeViewSound.Nodes.Add(value);
				treeViewSound.ExpandAll();
				treeViewSound.SelectedNode = treeViewSound.Nodes
					.OfType<TreeNode>()
					.Select(z => SearchTreeNode(app.Sound.Value.SelectedTreeItem.Value, z))
					.FirstOrDefault(z => z != null);
				app.Sound.Value.SelectedTreeItem.ForceNotify();
			}
		}

		private ListViewItem ListViewSoundSelectedItem
		{
			get
			{
				if (listViewSound.SelectedItems.Count == 1)
				{
					return listViewSound.SelectedItems[0];
				}

				return null;
			}
			// ReSharper disable once UnusedMember.Local
			set
			{
				foreach (ListViewItem item in listViewSound.Items.OfType<ListViewItem>().Where(x => x.Selected))
				{
					item.Selected = false;
				}

				if (value != null)
				{
					value.Selected = true;
				}
			}
		}

		public FormEditor()
		{
			UIDispatcherScheduler.Initialize();

			disposable = new CompositeDisposable();

			CompositeDisposable messageDisposable = new CompositeDisposable().AddTo(disposable);
			CompositeDisposable openFileDialogDisposable = new CompositeDisposable().AddTo(disposable);
			CompositeDisposable saveFileDialogDisposable = new CompositeDisposable().AddTo(disposable);
			CompositeDisposable trainDisposable = new CompositeDisposable().AddTo(disposable);
			CompositeDisposable panelDisposable = new CompositeDisposable().AddTo(disposable);
			CompositeDisposable soundDisposable = new CompositeDisposable().AddTo(disposable);

			app = new AppViewModel();

			InitializeComponent();

			app.SaveLocation
				.BindTo(
					this,
					x => x.Text,
					x => string.IsNullOrEmpty(x) ? $@"NewFile - {Application.ProductName}" : $@"{Path.GetFileName(x)} - {Application.ProductName}"
				)
				.AddTo(disposable);

			app.MessageBox
				.Subscribe(x =>
				{
					messageDisposable.Dispose();
					messageDisposable = new CompositeDisposable().AddTo(disposable);

					BindToMessageBox(x).AddTo(messageDisposable);
				})
				.AddTo(disposable);

			app.OpenFileDialog
				.Subscribe(x =>
				{
					openFileDialogDisposable.Dispose();
					openFileDialogDisposable = new CompositeDisposable().AddTo(disposable);

					BindToOpenFileDialog(x).AddTo(openFileDialogDisposable);
				})
				.AddTo(disposable);

			app.SaveFileDialog
				.Subscribe(x =>
				{
					saveFileDialogDisposable.Dispose();
					saveFileDialogDisposable = new CompositeDisposable().AddTo(disposable);

					BindToSaveFileDialog(x).AddTo(saveFileDialogDisposable);
				})
				.AddTo(disposable);

			app.Train
				.Subscribe(x =>
				{
					trainDisposable.Dispose();
					trainDisposable = new CompositeDisposable().AddTo(disposable);

					BindToTrain(x).AddTo(trainDisposable);
				})
				.AddTo(disposable);

			app.Panel
				.Subscribe(x =>
				{
					panelDisposable.Dispose();
					panelDisposable = new CompositeDisposable().AddTo(disposable);

					BindToPanel(x).AddTo(panelDisposable);
				})
				.AddTo(disposable);

			app.Sound
				.Subscribe(x =>
				{
					soundDisposable.Dispose();
					soundDisposable = new CompositeDisposable().AddTo(disposable);

					BindToSound(x).AddTo(soundDisposable);
				})
				.AddTo(disposable);

			app.Item
				.BindTo(
					this,
					x => x.TreeViewCarsTopNode,
					BindingMode.OneWay,
					TreeViewItemViewModelToTreeNode
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					treeViewCars,
					x => x.SelectedNode,
					BindingMode.TwoWay,
					x => treeViewCars.Nodes.OfType<TreeNode>().Select(y => SearchTreeNode(x, y)).FirstOrDefault(y => y != null),
					x => (TreeViewItemViewModel)x.Tag,
					Observable.FromEvent<TreeViewEventHandler, TreeViewEventArgs>(
							h => (s, e) => h(e),
							h => treeViewCars.AfterSelect += h,
							h => treeViewCars.AfterSelect -= h
						)
						.ToUnit()
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageTrain,
					x => x.Enabled,
					BindingMode.OneWay,
					x => x == app.Item.Value.Children[0]
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageParticleSource,
					x => x.Enabled,
					BindingMode.OneWay,
					x => app.SelectedItem?.Value?.Model?.Tag is ParticleSource
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageCar,
					x => x.Enabled,
					BindingMode.OneWay,
					x => app.Item.Value.Children[1].Children.Contains(x)
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageAccel,
					x => x.Enabled,
					BindingMode.OneWay,
					x => x?.Tag.Value is MotorCar && app.Item.Value.Children[1].Children.Contains(x)
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageMotor,
					x => x.Enabled,
					BindingMode.OneWay,
					x => x?.Tag.Value is MotorCar && app.Item.Value.Children[1].Children.Contains(x)
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageCoupler,
					x => x.Enabled,
					BindingMode.OneWay,
					x => app.Item.Value.Children[2].Children.Contains(x)
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPagePanel,
					x => x.Enabled,
					BindingMode.OneWay,
					x => x == app.Item.Value.Children[0]
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabPageSound,
					x => x.Enabled,
					BindingMode.OneWay,
					x => x == app.Item.Value.Children[0]
				)
				.AddTo(disposable);

			app.SelectedItem
				.BindTo(
					tabControlEditor,
					x => x.SelectedTab,
					BindingMode.OneWay,
					_ =>
					{
						return tabControlEditor.SelectedTab.Enabled ? tabControlEditor.SelectedTab : tabControlEditor.TabPages.OfType<TabPage>().FirstOrDefault(x => x.Enabled);
					}
				)
				.AddTo(disposable);

			app.IsVisibleInfo
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemInfo,
					x => x.Checked
				)
				.AddTo(disposable);

			app.IsVisibleInfo
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemInfo,
					x => x.BackColor,
					x => x ? SystemColors.GradientActiveCaption : SystemColors.Control
				)
				.AddTo(disposable);

			app.IsVisibleWarning
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemWarning,
					x => x.Checked
				)
				.AddTo(disposable);

			app.IsVisibleWarning
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemWarning,
					x => x.BackColor,
					x => x ? SystemColors.GradientActiveCaption : SystemColors.Control
				)
				.AddTo(disposable);

			app.IsVisibleError
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemError,
					x => x.Checked
				)
				.AddTo(disposable);

			app.IsVisibleError
				.ToReadOnlyReactivePropertySlim()
				.BindTo(
					toolStripMenuItemError,
					x => x.BackColor,
					x => x ? SystemColors.GradientActiveCaption : SystemColors.Control
				)
				.AddTo(disposable);

			Interface.LogMessages
				.CollectionChangedAsObservable()
				.Subscribe(_ =>
				{
					tabPageStatus.Text = $@"{Utilities.GetInterfaceString("status", "name")} ({Interface.LogMessages.Count})";
					toolStripMenuItemError.Text = $@"{Interface.LogMessages.Count(m => m.Type == MessageType.Error || m.Type == MessageType.Critical)} {Utilities.GetInterfaceString("status", "menu", "error")}";
					toolStripMenuItemWarning.Text = $@"{Interface.LogMessages.Count(m => m.Type == MessageType.Warning)} {Utilities.GetInterfaceString("status", "menu", "warning")}";
					toolStripMenuItemInfo.Text = $@"{Interface.LogMessages.Count(m => m.Type == MessageType.Information)} {Utilities.GetInterfaceString("status", "menu", "info")}";
				})
				.AddTo(disposable);

			app.VisibleLogMessages
				.ObserveAddChanged()
				.Subscribe(y =>
				{
					listViewStatus.Items.Add(ListViewItemViewModelToListViewItem(y));
					listViewStatus.AutoResizeColumns(ColumnHeaderAutoResizeStyle.HeaderSize);
				})
				.AddTo(disposable);

			app.VisibleLogMessages
				.ObserveRemoveChanged()
				.Subscribe(y =>
				{
					foreach (ListViewItem item in listViewStatus.Items.OfType<ListViewItem>().Where(z => z.Tag == y).ToArray())
					{
						listViewStatus.Items.Remove(item);
					}

					listViewStatus.AutoResizeColumns(ColumnHeaderAutoResizeStyle.HeaderSize);
				})
				.AddTo(disposable);

			app.CreateNewFile.BindToButton(toolStripMenuItemNew).AddTo(disposable);
			app.OpenFile.BindToButton(toolStripMenuItemOpen).AddTo(disposable);
			app.SaveFile.BindToButton(toolStripMenuItemSave).AddTo(disposable);
			app.SaveAsFile.BindToButton(toolStripMenuItemSaveAs).AddTo(disposable);

			new[] { app.UpCar, app.UpCoupler }.BindToButton(buttonCarsUp).AddTo(disposable);
			new[] { app.DownCar, app.DownCoupler }.BindToButton(buttonCarsDown).AddTo(disposable);
			new[] { app.AddParticleSource, app.AddCar }.BindToButton(buttonCarsAdd).AddTo(disposable);
			new[] { app.RemoveParticleSource, app.RemoveCar }.BindToButton(buttonCarsRemove).AddTo(disposable);

			app.CopyCar.BindToButton(buttonCarsCopy).AddTo(disposable);
			

			app.ChangeCarClass.BindToCheckBox(checkBoxIsMotorCar).AddTo(disposable);

			app.ChangeVisibleLogMessages.BindToButton(MessageType.Information, toolStripMenuItemInfo).AddTo(disposable);
			app.ChangeVisibleLogMessages.BindToButton(MessageType.Warning, toolStripMenuItemWarning).AddTo(disposable);
			app.ChangeVisibleLogMessages.BindToButton(MessageType.Error, toolStripMenuItemError).AddTo(disposable);
			app.ChangeVisibleLogMessages.BindToButton(MessageType.Critical, toolStripMenuItemError).AddTo(disposable);
			app.ClearLogMessages.BindToButton(toolStripMenuItemClear).AddTo(disposable);
			app.OutputLogs.BindToButton(buttonOutputLogs).AddTo(disposable);
		}

		private void FormEditor_Load(object sender, EventArgs e)
		{
			MinimumSize = Size;

			motorPreviewSyncContext = System.Threading.SynchronizationContext.Current;
			buttonMotorPreview = new Button();
			buttonMotorPreview.Dock = DockStyle.Fill;
			buttonMotorPreview.Text = "Open Motor Preview";
			buttonMotorPreview.Click += delegate { ToggleMotorPreview(); };
			panelMotorPreview.Controls.Add(buttonMotorPreview);
			ToggleMotorPreview();

			ComboBox comboBox = toolStripComboBoxIndex.ComboBox;

			if (comboBox != null)
			{
				comboBox.DrawMode = DrawMode.OwnerDrawFixed;
				comboBox.DrawItem += ToolStripComboBoxIndex_DrawItem;
			}

			Icon = GetIcon();

			toolStripMenuItemError.Image = Bitmap.FromHicon(SystemIcons.Error.Handle);
			toolStripMenuItemWarning.Image = Bitmap.FromHicon(SystemIcons.Warning.Handle);
			toolStripMenuItemInfo.Image = Bitmap.FromHicon(SystemIcons.Information.Handle);

			listViewStatus.SmallImageList = new ImageList();
			listViewStatus.SmallImageList.Images.AddRange(new Image[]
			{
				Bitmap.FromHicon(SystemIcons.Information.Handle),
				Bitmap.FromHicon(SystemIcons.Warning.Handle),
				Bitmap.FromHicon(SystemIcons.Error.Handle),
				Bitmap.FromHicon(SystemIcons.Error.Handle)
			});

			toolStripMenuItemNew.Image = GetImage("new.png");
			toolStripMenuItemOpen.Image = GetImage("open.png");
			toolStripMenuItemSave.Image = GetImage("save.png");

			toolStripButtonUndo.Image = GetImage("undo.png");
			toolStripButtonRedo.Image = GetImage("redo.png");
			toolStripButtonTearingOff.Image = GetImage("cut.png");
			toolStripButtonCopy.Image = GetImage("copy.png");
			toolStripButtonPaste.Image = GetImage("paste.png");
			toolStripButtonDelete.Image = GetImage("delete.png");
			toolStripButtonCleanup.Image = GetImage("cleanup.png");
			toolStripButtonSelect.Image = GetImage("select.png");
			toolStripButtonMove.Image = GetImage("move.png");
			toolStripButtonDot.Image = GetImage("draw.png");
			toolStripButtonLine.Image = GetImage("ruler.png");

			buttonAccelZoomIn.Image = GetImage("zoomin.png");
			buttonAccelZoomOut.Image = GetImage("zoomout.png");
			buttonAccelReset.Image = GetImage("reset.png");

			buttonMotorZoomIn.Image = GetImage("zoomin.png");
			buttonMotorZoomOut.Image = GetImage("zoomout.png");
			buttonMotorReset.Image = GetImage("reset.png");

			buttonDirectDot.Image = GetImage("draw.png");
			buttonDirectMove.Image = GetImage("move.png");

			buttonMotorSwap.Image = GetImage("change.png");
			buttonPlay.Image = GetImage("play.png");
			buttonPause.Image = GetImage("pause.png");
			buttonStop.Image = GetImage("stop.png");

			toolStripMenuItemError.PerformClick();
			toolStripMenuItemWarning.PerformClick();
			toolStripMenuItemInfo.PerformClick();

			Translations.CurrentLanguageCode = Interface.CurrentOptions.LanguageCode;
			string folder = Program.FileSystem.GetDataFolder("Languages");
			Translations.LoadLanguageFiles(folder);
			Translations.ListLanguages(toolStripComboBoxLanguage.ComboBox);
			app.CurrentLanguageCode.ForceNotify();
		}

		[UIPermission(SecurityAction.Demand, Window = UIPermissionWindow.AllWindows)]
		protected override bool ProcessDialogKey(Keys keyData)
		{
			bool ret = false;

			MotorCarViewModel car = app.Train.Value.SelectedCar.Value as MotorCarViewModel;

			if (keyData == Keys.Left)
			{
				if (pictureBoxAccel.Focused)
				{
					car?.Acceleration.Value.MoveLeft.Execute();
					ret = true;
				}
			}

			if (keyData == Keys.Right)
			{
				if (pictureBoxAccel.Focused)
				{
					car?.Acceleration.Value.MoveRight.Execute();
					ret = true;
				}
			}

			if (keyData == Keys.Down)
			{
				if (pictureBoxAccel.Focused)
				{
					car?.Acceleration.Value.MoveBottom.Execute();
					ret = true;
				}
			}

			if (keyData == Keys.Up)
			{
				if (pictureBoxAccel.Focused)
				{
					car?.Acceleration.Value.MoveTop.Execute();
					ret = true;
				}
			}

			return ret;
		}

		private void FormEditor_KeyDown(object sender, KeyEventArgs e)
		{
			ModifierKeysDownUp(e);
		}

		private void FormEditor_KeyUp(object sender, KeyEventArgs e)
		{
			ModifierKeysDownUp(e);
		}

		private bool ShowSaveDialog()
		{
			switch (MessageBox.Show(Utilities.GetInterfaceString("menu", "message", "exit"), Application.ProductName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
			{
				case DialogResult.Cancel:
					return false;
				case DialogResult.Yes:
					if (app.SaveFile.CanExecute())
					{
						app.SaveFile.Execute();
					}
					else
					{
						app.SaveAsFile.Execute();
					}
					return true;
				default:
					return true;
			}
		}

		private void ToolStripMenuItemImport_Click(object sender, EventArgs e)
		{
			using (FormImport form = new FormImport(app))
			{
				form.ShowDialog(this);
			}
		}

		private void ToolStripMenuItemExport_Click(object sender, EventArgs e)
		{
			using (FormExport form = new FormExport(app))
			{
				form.ShowDialog(this);
			}
		}

		private void ToolStripMenuItemExit_Click(object sender, EventArgs e)
		{
			Close();
		}

		private void ToolStripComboBoxLanguage_SelectedIndexChanged(object sender, EventArgs e)
		{
			string currentLanguageCode = app.CurrentLanguageCode.Value;

			if (Translations.SelectedLanguage(ref currentLanguageCode, toolStripComboBoxLanguage.ComboBox))
			{
				ApplyLanguage();
			}

			app.CurrentLanguageCode.Value = currentLanguageCode;
			Interface.CurrentOptions.LanguageCode = currentLanguageCode;
		}

		private void ButtonDelayPowerSet_Click(object sender, EventArgs e)
		{
			using (FormDelay form = new FormDelay(app.Train.Value.SelectedCar.Value.Delay.Value.DelayPower))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonDelayBrakeSet_Click(object sender, EventArgs e)
		{
			using (FormDelay form = new FormDelay(app.Train.Value.SelectedCar.Value.Delay.Value.DelayBrake))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonDelayLocoBrakeSet_Click(object sender, EventArgs e)
		{
			using (FormDelay form = new FormDelay(app.Train.Value.SelectedCar.Value.Delay.Value.DelayLocoBrake))
			{
				form.ShowDialog(this);
			}
		}

		private void buttonDelayElectricBrake_Click(object sender, EventArgs e)
		{
			using (FormDelay form = new FormDelay(app.Train.Value.SelectedCar.Value.Delay.Value.DelayElectricBrake))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonFrontBogieSet_Click(object sender, EventArgs e)
		{
			using (FormBogie form = new FormBogie(app.Train.Value.SelectedCar.Value.FrontBogie.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonRearBogieSet_Click(object sender, EventArgs e)
		{
			using (FormBogie form = new FormBogie(app.Train.Value.SelectedCar.Value.RearBogie.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonObjectOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxObject);
		}

		private void PictureBoxAccel_MouseEnter(object sender, EventArgs e)
		{
			pictureBoxAccel.Focus();
		}

		private void PictureBoxAccel_MouseMove(object sender, MouseEventArgs e)
		{
			MotorCarViewModel car = app.Train.Value.SelectedCar.Value as MotorCarViewModel;

			car?.Acceleration.Value.MouseMove.Execute(MouseEventArgsToModel(e));
		}

		private void ToolStripComboBoxIndex_DrawItem(object sender, DrawItemEventArgs e)
		{
			e.DrawBackground();

			if (e.Index == -1)
			{
				return;
			}

			Color c;

			if (e.Index - 1 >= 0)
			{
				double hue = Utilities.HueFactor * (e.Index - 1);
				hue -= Math.Floor(hue);
				c = Utilities.GetColor(hue, false);
			}
			else
			{
				c = Color.FromArgb((int)Math.Round(Color.Silver.R * 0.6), (int)Math.Round(Color.Silver.G * 0.6), (int)Math.Round(Color.Silver.B * 0.6));
			}

			e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
			e.Graphics.FillRectangle(new SolidBrush(c), e.Bounds.X, e.Bounds.Y, e.Bounds.Height, e.Bounds.Height);
			e.Graphics.DrawString(toolStripComboBoxIndex.Items[e.Index].ToString(), e.Font, new SolidBrush(e.ForeColor), e.Bounds.X + e.Bounds.Height + 10, e.Bounds.Y);
		}

		private LibRender2.SilkNet.SilkPreviewWindow motorPreview;
		private bool motorPreviewInitialized;
		private Button buttonMotorPreview;
		private System.Threading.SynchronizationContext motorPreviewSyncContext;

		/// <summary>Opens/closes the separate Silk motor-preview window (the embedded
		/// OpenTK GLControl host is gone; drawing/input already run on Silk).</summary>
		private void ToggleMotorPreview()
		{
			if (motorPreview != null && motorPreview.IsRunning)
			{
				motorPreview.Dispose();
				motorPreview = null;
				if (buttonMotorPreview != null)
				{
					buttonMotorPreview.Text = "Open Motor Preview";
				}
				return;
			}
			motorPreview = new LibRender2.SilkNet.SilkPreviewWindow("Motor Preview", 800, 600,
				delegate
				{
					if (!motorPreviewInitialized)
					{
						motorPreviewInitialized = true;
						Program.Renderer.Initialize();
					}
				},
				delegate(int width, int height)
				{
					MotorCarViewModel car = app.Train.Value.SelectedCar.Value as MotorCarViewModel;
					if (car != null)
					{
						car.Motor.Value.GlControlWidth.Value = width;
						car.Motor.Value.GlControlHeight.Value = height;
						car.Motor.Value.DrawGlControl.Execute();
					}
					else
					{
						LibRender2.SilkNet.SilkGl.Context?.ClearColor(0.0f, 0.0f, 0.0f, 1.0f);
						LibRender2.SilkNet.SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
					}
				},
				HandleMotorPreviewInput);
			motorPreview.Show();
			if (buttonMotorPreview != null)
			{
				buttonMotorPreview.Text = "Close Motor Preview";
			}
		}

		private void HandleMotorPreviewInput(LibRender2.SilkNet.PreviewInput input)
		{
			if (motorPreviewSyncContext == null)
			{
				return;
			}
			motorPreviewSyncContext.Post(delegate
			{
				MotorCarViewModel car = app.Train.Value.SelectedCar.Value as MotorCarViewModel;
				if (car == null)
				{
					return;
				}
				InputEventModel.ModifierKeys modifiers = InputEventModel.ModifierKeys.None;
				if (input.Alt)
				{
					modifiers |= InputEventModel.ModifierKeys.Alt;
				}
				if (input.Control)
				{
					modifiers |= InputEventModel.ModifierKeys.Control;
				}
				if (input.Shift)
				{
					modifiers |= InputEventModel.ModifierKeys.Shift;
				}
				car.Motor.Value.CurrentModifierKeys.Value = modifiers;
				MouseButtons buttons = input.LeftButton ? MouseButtons.Left : input.MiddleButton ? MouseButtons.Middle : input.RightButton ? MouseButtons.Right : MouseButtons.None;
				switch (input.Kind)
				{
					case LibRender2.SilkNet.PreviewInputKind.MouseDown:
						car.Motor.Value.MouseDown.Execute(MouseEventArgsToModel(new MouseEventArgs(buttons, input.X, input.Y, 1, 0)));
						break;
					case LibRender2.SilkNet.PreviewInputKind.MouseMove:
						car.Motor.Value.MouseMove.Execute(MouseEventArgsToModel(new MouseEventArgs(buttons, input.X, input.Y, 0, 0)));
						break;
					case LibRender2.SilkNet.PreviewInputKind.MouseUp:
						car.Motor.Value.MouseUp.Execute();
						break;
					case LibRender2.SilkNet.PreviewInputKind.KeyDown:
						switch (input.Key)
						{
							case LibRender2.SilkNet.PreviewKey.Left:
								car.Motor.Value.MoveLeft.Execute();
								break;
							case LibRender2.SilkNet.PreviewKey.Right:
								car.Motor.Value.MoveRight.Execute();
								break;
							case LibRender2.SilkNet.PreviewKey.Down:
								car.Motor.Value.MoveBottom.Execute();
								break;
							case LibRender2.SilkNet.PreviewKey.Up:
								car.Motor.Value.MoveTop.Execute();
								break;
						}
						break;
				}
			}, null);
		}

		private void ButtonCouplerObject_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxCouplerObject);
		}

		private void ButtonThisDaytimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxThisDaytimeImage);
		}

		private void ButtonThisNighttimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxThisNighttimeImage);
		}

		private void ButtonThisTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxThisTransparentColor);
		}

		private void ButtonPilotLampSubjectSet_Click(object sender, EventArgs e)
		{
			using (FormSubject form = new FormSubject(app.Panel.Value.SelectedPilotLamp.Value.Subject.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonPilotLampDaytimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxPilotLampDaytimeImage);
		}

		private void ButtonPilotLampNighttimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxPilotLampNighttimeImage);
		}

		private void ButtonPilotLampTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxPilotLampTransparentColor);
		}

		private void ButtonNeedleSubjectSet_Click(object sender, EventArgs e)
		{
			using (FormSubject form = new FormSubject(app.Panel.Value.SelectedNeedle.Value.Subject.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonNeedleDaytimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxNeedleDaytimeImage);
		}

		private void ButtonNeedleNighttimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxNeedleNighttimeImage);
		}

		private void ButtonNeedleColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxNeedleColor);
		}

		private void ButtonNeedleTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxNeedleTransparentColor);
		}

		private void ButtonDigitalNumberSubjectSet_Click(object sender, EventArgs e)
		{
			using (FormSubject form = new FormSubject(app.Panel.Value.SelectedDigitalNumber.Value.Subject.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonDigitalNumberDaytimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxDigitalNumberDaytimeImage);
		}

		private void ButtonDigitalNumberNighttimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxDigitalNumberNighttimeImage);
		}

		private void ButtonDigitalNumberTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxDigitalNumberTransparentColor);
		}

		private void ButtonDigitalGaugeSubjectSet_Click(object sender, EventArgs e)
		{
			using (FormSubject form = new FormSubject(app.Panel.Value.SelectedDigitalGauge.Value.Subject.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonDigitalGaugeColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxDigitalGaugeColor);
		}

		private void ButtonLinearGaugeSubjectSet_Click(object sender, EventArgs e)
		{
			using (FormSubject form = new FormSubject(app.Panel.Value.SelectedLinearGauge.Value.Subject.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonLinearGaugeDaytimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxLinearGaugeDaytimeImage);
		}

		private void ButtonLinearGaugeNighttimeImageOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxLinearGaugeNighttimeImage);
		}

		private void ButtonLinearGaugeTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxLinearGaugeTransparentColor);
		}

		private void ButtonTimetableTransparentColorSet_Click(object sender, EventArgs e)
		{
			OpenColorDialog(textBoxTimetableTransparentColor);
		}

		private void ButtonTouchSoundCommand_Click(object sender, EventArgs e)
		{
			using (FormTouch form = new FormTouch(app.Panel.Value.SelectedTouch.Value))
			{
				form.ShowDialog(this);
			}
		}

		private void ButtonSoundFileNameOpen_Click(object sender, EventArgs e)
		{
			OpenFileDialog(textBoxSoundFileName);
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (ShowSaveDialog())
			{
				if (motorPreview != null)
				{
					motorPreview.Dispose();
					motorPreview = null;
				}
				Program.Renderer.DeInitialize();
				Interface.CurrentOptions.Save(OpenBveApi.Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options_te2.cfg"));
			}
			else
			{
				e.Cancel = true;
			}
		}
		
	}
}
