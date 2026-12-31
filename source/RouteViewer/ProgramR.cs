// ╔═════════════════════════════════════════════════════════════╗
// ║ Program.cs for the Route Viewer                             ║
// ╠═════════════════════════════════════════════════════════════╣
// ║ This file cannot be used in the openBVE main program.       ║
// ║ The file from the openBVE main program cannot be used here. ║
// ╚═════════════════════════════════════════════════════════════╝

using LibRender2.Cameras;
using LibRender2.Menu;
using LibRender2.Overlays;
using LibRender2.Screens;
using LibRender2.Textures;
using LibRender2.Viewports;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.FileSystem;
using OpenBveApi.Hosts;
using OpenBveApi.Input;
using OpenBveApi.Interface;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using RouteManager2;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime;
using System.Text;
using System.Windows.Forms;
using Buffer = System.Buffer;

namespace RouteViewer
{
	internal static class Program {

		// system
		internal static FileSystem FileSystem = null;
		internal static string CurrentRouteFile = null;
		internal static bool CurrentlyLoading = false;
		internal static bool JumpToPositionEnabled = false;
		internal static string JumpToPositionValue = "";
		internal static double MinimumJumpToPositionValue =  0;
		internal static bool processCommandLineArgs;

		// keys
		private static bool ShiftPressed = false;
		private static bool ControlPressed = false;
		private static bool AltPressed = false;

		// mouse
		private static int MouseButton;

		/// <summary>The host API used by this program.</summary>
		internal static Host CurrentHost = null;

		internal static NewRenderer Renderer;

		/// <summary>The Silk window host; null until created in Main.</summary>
		internal static RouteViewer MainWindow;

		/// <summary>The Silk mouse, for cursor visibility.</summary>
		internal static Silk.NET.Input.IMouse SilkMouse;

		/// <summary>Title requested from any thread; applied on the render thread (GLFW titles are main-thread only).</summary>
		private static volatile string pendingWindowTitle;

		internal static void SetWindowTitle(string title)
		{
			pendingWindowTitle = title;
		}

		internal static void ApplyPendingTitle(Silk.NET.Windowing.IWindow window)
		{
			string title = pendingWindowTitle;
			if (title != null)
			{
				window.Title = title;
				pendingWindowTitle = null;
			}
		}

		internal static void SetCursorVisible(bool visible)
		{
			if (SilkMouse != null && SilkMouse.Cursor != null)
			{
				SilkMouse.Cursor.CursorMode = visible ? Silk.NET.Input.CursorMode.Normal : Silk.NET.Input.CursorMode.Hidden;
			}
		}

		/// <summary>Presents the back buffer now (explicit presents; auto-swap is off for this host).</summary>
		internal static void SwapBuffers()
		{
			if (MainWindow != null)
			{
				try { MainWindow.Window.GLContext.SwapBuffers(); }
				catch (ObjectDisposedException) { }
				catch (InvalidOperationException) { }
			}
		}

		/// <summary>Applies the VSync/FPS-limit options to the live Silk window.</summary>
		internal static void ApplyVSyncAndFpsLimit()
		{
			if (MainWindow == null) return;
			MainWindow.Window.VSync = Interface.CurrentOptions.VerticalSynchronization;
			MainWindow.Window.FramesPerSecond = !Interface.CurrentOptions.VerticalSynchronization && Interface.CurrentOptions.FPSLimit > 0 ? Interface.CurrentOptions.FPSLimit : 0;
		}

		internal static CurrentRoute CurrentRoute;

		internal static Sounds Sounds;

		internal static TrainManager TrainManager;

		internal static formRailPaths pathForm;

		// Live options-preview state. The modeless options dialog only writes
		// plain memory; GPU work (shadow realloc) is flagged here and executed
		// at the top of the render-loop frame, on the GL thread.
		internal static volatile bool ShadowSettingsDirty = false;
		internal static volatile bool PendingOptionsCommit = false;
		// Set by the modeless options dialog on every sun / shadow change.
		// While paused the scene renders only when this is set (one frame per
		// change) instead of continuously.
		internal static volatile bool PreviewDirty = false;
		internal static FormOptions OptionsDialog = null;
		// Pre-dialog shadow snapshot for the deferred post-OK path.
		internal static ShadowMapResolution PrevShadowResolution;
		internal static ShadowDistance PrevShadowDistance;
		internal static ShadowCascadeCount PrevShadowCascades;
		internal static double PrevShadowStrength;
		internal static double PrevShadowBias;
		internal static double PrevShadowNormalBias;
		internal static bool PrevShadowFilterCascades;
		internal static bool PrevShadowAutoCascadeResolution;
		internal static bool PrevShadowSmooth;
		internal static double PrevShadowFilterRadius;

		[System.Runtime.InteropServices.DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();

		// main
		[STAThread]
		internal static void Main(string[] args)
		{
			// RouteViewer has no crash handling of it's own: an exception thrown from
			// inside the render loop used to terminate the process silently, with
			// nothing whatsoever written to disk. Catch everything and produce a
			// crash log instead.
			AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
			Application.ThreadException += UIThreadException;
			Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

			CurrentHost = new Host();
			// file system
			FileSystem = FileSystem.FromCommandLineArgs(args, CurrentHost);
			FileSystem.CreateFileSystem();
			Sounds = new Sounds(CurrentHost);
			Options.LoadOptions();
			if (CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				// We're managing our own DPI
				SetProcessDPIAware();
			}

			Renderer = new NewRenderer(CurrentHost, Interface.CurrentOptions, FileSystem);
			CurrentRoute = new CurrentRoute(CurrentHost, Renderer);
			// Apply persistent sun direction (same formula as options dialog)
			try
			{
				double savedAzimuthRad = Interface.CurrentOptions.LightAzimuth * Math.PI / 180.0;
				double savedElevationRad = Interface.CurrentOptions.LightElevation * Math.PI / 180.0;
				float slx = (float)(-Math.Cos(savedElevationRad) * Math.Sin(savedAzimuthRad));
				float sly = (float)Math.Sin(savedElevationRad);
				float slz = (float)(-Math.Cos(savedElevationRad) * Math.Cos(savedAzimuthRad));
				Renderer.Lighting.OptionLightPosition = new OpenBveApi.Math.Vector3(slx, sly, slz);
			}
			catch
			{
				// Keep default lighting on failure
			}
			TrainManager = new TrainManager(CurrentHost, Renderer, Interface.CurrentOptions, FileSystem);
			if (!CurrentHost.LoadPlugins(FileSystem, Interface.CurrentOptions, out string error, TrainManager, Renderer))
			{
				MessageBox.Show(error, @"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Error);
				return;
			}
			GameMenu.Instance = new GameMenu();
			// command line arguments
			string objectsToLoad = string.Empty;
			if (args.Length != 0)
			{
				for (int i = 0; i < args.Length; i++)
				{
					if (args[i] == null)
					{
						continue;
					}
					if (System.IO.File.Exists(args[i]))
					{
						for (int j = 0; j < CurrentHost.Plugins.Length; j++)
						{
							if (CurrentHost.Plugins[j].Object != null && CurrentHost.Plugins[j].Object.CanLoadObject(args[i]))
							{
								objectsToLoad += args[i] + " ";
								continue;
							}

							if (CurrentHost.Plugins[j].Route != null && CurrentHost.Plugins[j].Route.CanLoadRoute(args[i]))
							{
								if (string.IsNullOrEmpty(CurrentRouteFile))
								{
									CurrentRouteFile = args[i];
									processCommandLineArgs = true;
								}
							}
						}
					}
					else if (args[i].ToLowerInvariant() == "/enablehacks")
					{
						//Deliberately undocumented option for debugging use
						Interface.CurrentOptions.EnableBveTsHacks = true;
						for (int j = 0; j < CurrentHost.Plugins.Length; j++)
						{
							if (CurrentHost.Plugins[j].Object != null)
							{
								CompatabilityHacks enabledHacks = new CompatabilityHacks
								{
									BveTsHacks = true, 
									CylinderHack = false,
									TransparencyMode = BlackTransparencyMode.AllFiles
								};
								CurrentHost.Plugins[j].Object.SetCompatibilityHacks(enabledHacks);
							}
						}
					}
				}
			}

			if (objectsToLoad.Length != 0)
			{
				string File = System.IO.Path.Combine(Application.StartupPath, "ObjectViewer.exe");
				if (System.IO.File.Exists(File))
				{
					System.Diagnostics.Process.Start(File, objectsToLoad);
					if (string.IsNullOrEmpty(CurrentRouteFile))
					{
						//We only supplied objects, so launch Object Viewer instead
						Environment.Exit(0);
					}
				}

			}
			if (CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				// Tell Windows that the main game is managing it's own DPI
				SetProcessDPIAware();
			}

			string folder = FileSystem.GetDataFolder("Languages");
			Translations.LoadLanguageFiles(folder, Interface.CurrentOptions?.LanguageCode);
			// application
			if (Renderer.Screen.Width == 0 || Renderer.Screen.Height == 0)
			{
				//Duff values saved, so reset to something sensible else we crash
				Renderer.Screen.Width = 1024;
				Renderer.Screen.Height = 768;
			}
			Renderer.CameraTrackFollower = new TrackFollower(CurrentHost);
			MainWindow = RouteViewer.Create(Renderer.Screen.Width, Renderer.Screen.Height, "Route Viewer");
			LibRender2.SilkNet.SilkGl.BindToWindow(MainWindow.Window);
			MainWindow.Window.IsVisible = true;
			processCommandLineArgs = true;
			try
			{
				Silk.NET.Windowing.WindowExtensions.Run(MainWindow.Window);
			}
			catch (ObjectDisposedException)
			{
				// A close racing the event loop can dispose the native window mid-dispatch.
			}
			finally
			{
				//Unload
				Sounds.DeInitialize();
			}
		}
		
		// crash handling
		private static string crashLog;

		/// <summary>The path to the crash log file, computed on first access as the file system may not be initialised when a crash occurs</summary>
		private static string CrashLog
		{
			get
			{
				if (crashLog == null)
				{
					string settingsFolder = FileSystem != null ? FileSystem.SettingsFolder : null;
					string fileName = "RouteViewer Crash- " + DateTime.Now.ToString("yyyy.M.dd[HH.mm]") + ".log";
					crashLog = string.IsNullOrEmpty(settingsFolder)
						? OpenBveApi.Path.Combine(System.IO.Path.GetTempPath(), fileName)
						: OpenBveApi.Path.CombineFile(settingsFolder, fileName);
				}
				return crashLog;
			}
		}

		/// <summary>Catches all unhandled exceptions within the current appdomain</summary>
		private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
		{
			try
			{
				LogCrash(e.ExceptionObject + Environment.StackTrace);
				MessageBox.Show("RouteViewer has encountered an unhandled exception and will now close:" + Environment.NewLine + Environment.NewLine + e.ExceptionObject + Environment.NewLine + Environment.NewLine + "A crash log has been written to:" + Environment.NewLine + CrashLog, "Route Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
			catch
			{
				// A crash has already occurred- never throw from within the handler
			}
		}

		/// <summary>Catches all unhandled exceptions within the current UI thread</summary>
		private static void UIThreadException(object sender, System.Threading.ThreadExceptionEventArgs t)
		{
			try
			{
				LogCrash(t.Exception + Environment.NewLine + Environment.StackTrace);
				MessageBox.Show("RouteViewer has encountered an unhandled exception and will now close:" + Environment.NewLine + Environment.NewLine + t.Exception.Message + Environment.NewLine + Environment.NewLine + "A crash log has been written to:" + Environment.NewLine + CrashLog, "Route Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
			catch
			{
				// A crash has already occurred- never throw from within the handler
			}
			Environment.Exit(0);
		}

		/// <summary>Writes a crash log to disk</summary>
		private static void LogCrash(string exceptionText)
		{
			string path = CrashLog;
			try
			{
				FileSystem?.AppendToLogFile("WARNING: Program crashing. Creating CrashLog file: " + path);
			}
			catch
			{
				// ignored- logging must never be able to take the handler down
			}

			using (System.IO.StreamWriter outputFile = new System.IO.StreamWriter(path))
			{
				outputFile.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
				outputFile.WriteLine("OpenBVE Route Viewer " + Application.ProductVersion + " Crash Log");
				outputFile.WriteLine("Currently loaded route: " + (CurrentRouteFile ?? "(none)"));
				try
				{
					outputFile.WriteLine("Current screen resolution is: " + Renderer.Screen.Width + "px x " + Renderer.Screen.Height + "px");
					outputFile.WriteLine("Current track position is: " + Renderer.CameraTrackFollower.TrackPosition.ToString("0.00", CultureInfo.InvariantCulture) + " m");
					outputFile.WriteLine("Current viewing distance is: " + Interface.CurrentOptions.ViewingDistance);
					outputFile.WriteLine("Event markers enabled: " + Renderer.OptionEvents + ", track paths enabled: " + Renderer.OptionPaths);
				}
				catch
				{
					// Most likely died before the renderer was initialised, or state was mutated whilst crashing
				}
				try
				{
					using (Process proc = Process.GetCurrentProcess())
					{
						outputFile.WriteLine("Current program memory usage: " + Math.Round(proc.PrivateMemorySize64 / 1024.0 / 1024.0, 2) + "mb");
					}
				}
				catch
				{
					outputFile.WriteLine("Unable to determine the current memory usage figure.");
				}
				outputFile.WriteLine("The exception caught was as follows: ");
				outputFile.WriteLine(exceptionText);
			}
		}

		// load route
		internal static bool LoadRoute(byte[] textureBytes = null) {
			if (string.IsNullOrEmpty(CurrentRouteFile))
			{
				return false;
			}
			Renderer.UpdateViewport(ViewportChangeMode.NoChange);
			bool isReload = Loading.Complete;
			Host.TextureRegistrationTime = 0;
			TextureManager.TextureDecodeTime = 0;
			Stopwatch loadTimer = Stopwatch.StartNew();
			bool result;
			try
			{
				Encoding encoding = TextEncoding.GetSystemEncodingFromFile(CurrentRouteFile);
				Loading.Load(CurrentRouteFile, encoding, textureBytes);
				result = true;
			} catch (Exception ex) {
				MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Hand);
				Game.Reset();
				result = false;
				CurrentRouteFile = null;
			}

			if (Loading.Cancel)
			{
				result = false;
				CurrentRouteFile = null;
			}
			loadTimer.Stop();

			Renderer.Camera.QuadTreeLeaf = null;
			Renderer.Lighting.Initialize();
			Stopwatch visibilityTimer = Stopwatch.StartNew();
			Renderer.InitializeVisibility();
			visibilityTimer.Stop();

			if (result)
			{
				Interface.AddMessage(MessageType.Information, false,
					(isReload ? "Route reloaded" : "Route loaded") + " in " + loadTimer.ElapsedMilliseconds + " ms" +
					" | parser: " + Loading.RouteParseTime + " ms (parse: " + Loading.ParserParseTime + " ms, apply: " + Loading.ParserApplyTime + " ms)" +
					" | textures: " + Host.TextureRegistrationTime + " ms (decode: " + TextureManager.TextureDecodeTime + " ms)" +
					" | setup: " + Loading.PostParseTime + " ms, visibility: " + visibilityTimer.ElapsedMilliseconds + " ms.");
			}
			else if (Loading.Cancel)
			{
				Interface.AddMessage(MessageType.Information, false, "Route load cancelled after " + loadTimer.ElapsedMilliseconds + " ms.");
			}
			for (int i = 0; i < CurrentRoute.Tracks.Count; i++)
			{
				int key = CurrentRoute.Tracks.ElementAt(i).Key;
					
				if (!Renderer.trackColors.ContainsKey(key))
				{
					if (key == 0)
					{
						Renderer.trackColors.Add(key, new RailPath(CurrentHost, Renderer, key, CurrentRoute.BlockLength, Color24.Red));
						Renderer.usedTrackColors.Add(5);
					}
					else
					{
						int colorIdx = 5; // known value already in list to make our while loop easy
						while (Renderer.usedTrackColors.Contains(colorIdx) && Renderer.usedTrackColors.Count < 255)
						{
							colorIdx = CurrentHost.Random.Next(0, 255);
						}
						Renderer.usedTrackColors.Add(colorIdx);
						Renderer.trackColors.Add(key, new RailPath(CurrentHost, Renderer, key, CurrentRoute.BlockLength, ColorPalettes.Windows256ColorPalette[colorIdx])); //use the 256 color Windows palette for a decent set of contrasting colors	
					}
				}
				Renderer.trackColors[key].Render();
			}

			Renderer.CurrentInterface = InterfaceType.Normal;
			if (result)
			{
				// Initial sun must follow the route file, not the persisted options.
				// Sync in-memory options from the route so the dialog sliders open at the correct position.
				// No .cfg write here. User slider moves remain a free in-memory override (see FormOptions).
				SyncSunFromRoute();
			}
			// A reload behind an open dialog must present itself (paused loop renders on-demand only).
			PreviewDirty = true;
			return result;
		}

		/// <summary>Whether the options dialog is open (scene updates paused, preview on-demand).</summary>
		internal static bool OptionsPaused => OptionsDialog != null && !OptionsDialog.IsDisposed;

		/// <summary>Freezes camera drift and flags one preview frame (dialog opened).</summary>
		internal static void EnterOptionsPause()
		{
			ResetCameraDrift();
			PreviewDirty = true;
		}

		/// <summary>Clears any input accumulated while paused and flags one preview frame (dialog closed).</summary>
		internal static void ExitOptionsPause()
		{
			ResetCameraDrift();
			PreviewDirty = true;
		}

		/// <summary>Zeroes held camera velocities so keys pressed while paused never jump on resume.</summary>
		private static void ResetCameraDrift()
		{
			if (Renderer == null)
			{
				return;
			}
			Renderer.Camera.AlignmentDirection.TrackPosition = 0;
			Renderer.Camera.AlignmentDirection.Position.X = 0;
			Renderer.Camera.AlignmentDirection.Position.Y = 0;
			Renderer.Camera.AlignmentDirection.Yaw = 0.0;
			Renderer.Camera.AlignmentDirection.Pitch = 0.0;
			Renderer.Camera.AlignmentDirection.Roll = 0.0;
			Renderer.Camera.AlignmentDirection.Zoom = 0.0;
			MouseButton = 0;
		}

		/// <summary>Captures pre-dialog shadow state for the deferred post-OK compare.</summary>
		internal static void CaptureOptionsSnapshot()
		{
			PrevShadowResolution = Interface.CurrentOptions.ShadowResolution;
			PrevShadowDistance = Interface.CurrentOptions.ShadowDrawDistance;
			PrevShadowCascades = Interface.CurrentOptions.ShadowCascades;
			PrevShadowStrength = Interface.CurrentOptions.ShadowStrength;
			PrevShadowBias = Interface.CurrentOptions.ShadowBias;
			PrevShadowNormalBias = Interface.CurrentOptions.ShadowNormalBias;
			PrevShadowFilterCascades = Interface.CurrentOptions.ShadowFilterCascades;
			PrevShadowAutoCascadeResolution = Interface.CurrentOptions.ShadowAutoCascadeResolution;
			PrevShadowSmooth = Interface.CurrentOptions.ShadowSmooth;
			PrevShadowFilterRadius = Interface.CurrentOptions.ShadowFilterRadius;
		}

		/// <summary>Runs the post-OK reload. Called at the top of a render-loop
		/// frame, never nested inside a WinForms dispatch.</summary>
		internal static void ApplyOptionsCommit()
		{
			UpdateGraphicsSettings();
			if (PrevShadowResolution != Interface.CurrentOptions.ShadowResolution ||
			    PrevShadowDistance != Interface.CurrentOptions.ShadowDrawDistance ||
			    PrevShadowCascades != Interface.CurrentOptions.ShadowCascades ||
			    Math.Abs(PrevShadowStrength - Interface.CurrentOptions.ShadowStrength) > 0.01f ||
			    Math.Abs(PrevShadowBias - Interface.CurrentOptions.ShadowBias) > 0.000001f ||
			    Math.Abs(PrevShadowNormalBias - Interface.CurrentOptions.ShadowNormalBias) > 0.01f ||
			    PrevShadowAutoCascadeResolution != Interface.CurrentOptions.ShadowAutoCascadeResolution ||
			    PrevShadowSmooth != Interface.CurrentOptions.ShadowSmooth ||
			    Math.Abs(PrevShadowFilterRadius - Interface.CurrentOptions.ShadowFilterRadius) > 0.000001f)
			{
				Renderer.ReloadShadowSettings();
			}
			ShadowSettingsDirty = false;
		}

		/// <summary>Syncs in-memory sun options from the loaded route (route is the source of truth on load).</summary>
		internal static void SyncSunFromRoute()
		{
			try
			{
				if (Renderer == null || Interface.CurrentOptions == null || CurrentRoute == null)
				{
					return;
				}
				// Reproduce exactly what the render loop will show: interpolate dynamic lighting
				// at the route's current time; falls back to Atmosphere value when static.
				Renderer.Lighting.UpdateLighting(CurrentRoute.SecondsSinceMidnight, CurrentRoute.LightDefinitions);
				var pos = Renderer.Lighting.OptionLightPosition;
				double len = Math.Sqrt(pos.X * pos.X + pos.Y * pos.Y + pos.Z * pos.Z);
				if (len < 1e-6)
				{
					return;
				}
				double ny = Math.Max(-1.0, Math.Min(1.0, pos.Y / len));
				double elevation = Math.Asin(ny) * 180.0 / Math.PI;
				double azimuth = Math.Atan2(-pos.X / len, -pos.Z / len) * 180.0 / Math.PI;
				if (azimuth > 180.0) azimuth -= 360.0;
				if (azimuth < -180.0) azimuth += 360.0;
				Interface.CurrentOptions.LightAzimuth = Math.Max(-180.0, Math.Min(180.0, azimuth));
				Interface.CurrentOptions.LightElevation = Math.Max(-90.0, Math.Min(90.0, elevation));
			}
			catch
			{
				// Best-effort
			}
		}

		// jump to station
		private static void JumpToStation(int Direction) {
			if (CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse)
			{
				Direction = -Direction;
			}
			if (Direction < 0) {
				for (int i = CurrentRoute.Stations.Length - 1; i >= 0; i--) {
					if (CurrentRoute.Stations[i].Stops.Length != 0) {
						double p = CurrentRoute.Stations[i].Stops[CurrentRoute.Stations[i].Stops.Length - 1].TrackPosition;
						if (p < Renderer.CameraTrackFollower.TrackPosition - 0.1) {
							Renderer.CameraTrackFollower.UpdateAbsolute(p, true, false);
							Renderer.Camera.Alignment.TrackPosition = p;
							Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
							break;
						}
					}
				}
			} else if (Direction > 0) {
				for (int i = 0; i < CurrentRoute.Stations.Length; i++) {
					if (CurrentRoute.Stations[i].Stops.Length != 0) {
						double p = CurrentRoute.Stations[i].Stops[CurrentRoute.Stations[i].Stops.Length - 1].TrackPosition;
						if (p > Renderer.CameraTrackFollower.TrackPosition + 0.1) {
							Renderer.CameraTrackFollower.UpdateAbsolute(p, true, false);
							Renderer.Camera.Alignment.TrackPosition = p;
							Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
							break;
						}
					}
				}
			}
		}

		internal static void UpdateGraphicsSettings()
		{
			Renderer.Camera.ForwardViewingDistance = Interface.CurrentOptions.ViewingDistance;
			CurrentRoute.CurrentBackground.BackgroundImageDistance = Interface.CurrentOptions.ViewingDistance;
			if (CurrentRouteFile != null)
			{
				CurrentlyLoading = true;
				Renderer.RenderScene(0.0);
				SwapBuffers();
				CameraAlignment a = Renderer.Camera.Alignment;
				if (LoadRoute())
				{
					Renderer.Camera.Alignment = a;
					Renderer.CameraTrackFollower.UpdateAbsolute(-1.0, true, false);
					Renderer.CameraTrackFollower.UpdateAbsolute(a.TrackPosition, true, false);
					Renderer.Camera.AlignmentDirection = new CameraAlignment();
					Renderer.Camera.AlignmentSpeed = new CameraAlignment();
					ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
				}
				Renderer.UpdateViewingDistances(Interface.CurrentOptions.ViewingDistance);
				CurrentlyLoading = false;
			}
		}

		internal static void MouseWheelEvent(int delta)
		{
			switch (Renderer.CurrentInterface)
			{
				case InterfaceType.Menu:
				case InterfaceType.GLMainMenu:
					Game.Menu.ProcessMouseScroll(delta);
					break;
			}
		}

		internal static void MouseMoveEvent(int x, int y)
		{
			switch (Renderer.CurrentInterface)
			{
				case InterfaceType.Menu:
				case InterfaceType.GLMainMenu:
					Game.Menu.ProcessMouseMove(x, y);
					break;
			}
		}

		internal static void MouseEvent(int x, int y, bool pressed, Silk.NET.Input.MouseButton button)
		{
			CurrentMouseX = x;
			CurrentMouseY = y;
			switch (Renderer.CurrentInterface)
			{
				case InterfaceType.Menu:
				case InterfaceType.GLMainMenu:
					if (pressed)
					{
						// viewer hooks up and down to same event
						Game.Menu.ProcessMouseDown(x, y);
					}
					break;
				default:
					switch (button)
					{
						case Silk.NET.Input.MouseButton.Left:
							MouseButton = pressed ? 1 : 0;
							break;
						case Silk.NET.Input.MouseButton.Right:
							MouseButton = pressed ? 2 : 0;
							break;
						case Silk.NET.Input.MouseButton.Middle:
							MouseButton = pressed ? 3 : 0;
							break;
					}

					PreviousMouseX = x;
					PreviousMouseY = y;
					if (MouseButton == 0)
					{
						Renderer.Camera.AlignmentDirection.Yaw = 0.0;
						Renderer.Camera.AlignmentDirection.Pitch = 0.0;
						Renderer.Camera.AlignmentDirection.Position.X = 0.0;
						Renderer.Camera.AlignmentDirection.Position.Y = 0.0;
					}
					break;
			}
		}

		// Silk-tracked mouse state (set from IMouse events in the window host;
		// replaces the OpenTK Mouse.GetState() polling).
		internal static int CurrentMouseX;
		internal static int CurrentMouseY;
		internal static int PreviousMouseX;
		internal static int PreviousMouseY;
		internal static bool MouseLeftDown;
		internal static bool MouseRightDown;
		internal static bool MouseMiddleDown;

		internal static void MouseMovement()
		{
			if (MouseButton == 0 || Renderer.CurrentInterface != InterfaceType.Normal) return;

			if (!MouseLeftDown && !MouseRightDown && !MouseMiddleDown)
			{
				MouseButton = 0;
				Renderer.Camera.AlignmentDirection.Yaw = 0.0;
				Renderer.Camera.AlignmentDirection.Pitch = 0.0;
				Renderer.Camera.AlignmentDirection.Position.X = 0.0;
				Renderer.Camera.AlignmentDirection.Position.Y = 0.0;
				return;
			}
			if (CurrentMouseX != PreviousMouseX || CurrentMouseY != PreviousMouseY)
			{
				Renderer.Camera.AlignmentDirection.Yaw = 0.0;
				Renderer.Camera.AlignmentDirection.Pitch = 0.0;
				Renderer.Camera.AlignmentDirection.Position.X = 0.0;
				Renderer.Camera.AlignmentDirection.Position.Y = 0.0;
				if (MouseButton == 1)
				{
					Renderer.Camera.AlignmentDirection.Yaw = 0.025 * (PreviousMouseX - CurrentMouseX);
					Renderer.Camera.AlignmentDirection.Pitch = 0.025 * (PreviousMouseY - CurrentMouseY);
				}
				else if (MouseButton == 2)
				{
					Renderer.Camera.AlignmentDirection.Position.X = 0.1 * (PreviousMouseX - CurrentMouseX);
					Renderer.Camera.AlignmentDirection.Position.Y = 0.1 * (PreviousMouseY - CurrentMouseY);
				}
				
			}
		}

		internal static void FileDrop(string[] files)
		{
			if (files == null || files.Length == 0 || string.IsNullOrEmpty(files[0]))
			{
				return;
			}
			//Seem to need to flush the WM queue after dropping a file, else it crashes nastily after load on Mono
			Application.DoEvents();
			CurrentlyLoading = true;
			CurrentRouteFile = files[0];
			lock (Renderer.VisibilityUpdateLock)
			{
				UpdateCaption();
				LoadRoute();
				ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
			}

			CurrentlyLoading = false;
			Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
			UpdateCaption();

		}

		internal static void KeyDownEvent(OpenBveApi.Input.Key key)
		{
			double speedModified = (ShiftPressed ? 2.0 : 1.0) * (ControlPressed ? 4.0 : 1.0) * (AltPressed ? 8.0 : 1.0);
			switch (key)
			{
				case Key.ShiftLeft:
				case Key.ShiftRight:
					ShiftPressed = true;
					break;
				case Key.ControlLeft:
				case Key.ControlRight:
					ControlPressed = true;
					break;
				case Key.LAlt:
				case Key.RAlt:
					AltPressed = true;
					break;
				case Key.F5:
					if (CurrentlyLoading)
					{
						return;
					}

					if (JumpToPositionEnabled)
					{
						JumpToPositionEnabled = false;
						JumpToPositionValue = string.Empty;
					}
					byte[] textureBytes = {};
					if (CurrentRouteFile != null && CurrentlyLoading == false)
					{
						CurrentlyLoading = true;
						lock (Renderer.VisibilityUpdateLock)
						{
							Renderer.OptionInterface = false;
							UpdateCaption();
							if (!Interface.CurrentOptions.LoadingBackground)
							{
								Renderer.RenderScene(0.0);
								SwapBuffers();
								textureBytes = new byte[Renderer.Screen.Width * Renderer.Screen.Height * 4];
								Silk.NET.OpenGL.GL gl = LibRender2.SilkNet.SilkGl.Context;
								if (gl != null)
								{
									unsafe
									{
										fixed (byte* pin = textureBytes)
										{
											gl.ReadPixels(0, 0, (uint)Renderer.Screen.Width, (uint)Renderer.Screen.Height, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelFormat.Rgba, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
										}
									}
								}
								// GL.ReadPixels is reversed for what it wants as a texture, so we've got to flip it
								byte[] tmp = new byte[Renderer.Screen.Width * 4]; // temp row
								int currentLine = 0;
								while (currentLine < Renderer.Screen.Height / 2)
								{
									int start = currentLine * Renderer.Screen.Width * 4;
									int flipStart = (Renderer.Screen.Height - currentLine - 1) * Renderer.Screen.Width * 4;
									Buffer.BlockCopy(textureBytes, start, tmp, 0, Renderer.Screen.Width * 4);
									Buffer.BlockCopy(textureBytes, flipStart, textureBytes, start, Renderer.Screen.Width * 4);
									Buffer.BlockCopy(tmp, 0, textureBytes, flipStart, Renderer.Screen.Width * 4);
									currentLine++;
								}
							}

							Renderer.Reset();
							CameraAlignment a = Renderer.Camera.Alignment;

							if (LoadRoute(textureBytes))
							{
								Renderer.Camera.Alignment = a;
								Renderer.CameraTrackFollower.UpdateAbsolute(-1.0, true, false);
								Renderer.CameraTrackFollower.UpdateAbsolute(a.TrackPosition, true, false);
								ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
							}
							else
							{
								Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
								Renderer.UpdateViewport(ViewportChangeMode.NoChange);
								World.UpdateAbsoluteCamera(0.0);
								Renderer.UpdateViewingDistances(CurrentRoute.CurrentBackground.BackgroundImageDistance);
							}
						}

						CurrentlyLoading = false;
						Renderer.OptionInterface = true;
						GCSettings.LargeObjectHeapCompactionMode =  GCLargeObjectHeapCompactionMode.CompactOnce; 
						GC.Collect();
						UpdateCaption();
						
					}
					break;
				case Key.F7:
					if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						return;
					}
					
					if (CurrentlyLoading)
					{
						break;
					}

					if (JumpToPositionEnabled)
					{
						JumpToPositionEnabled = false;
						JumpToPositionValue = string.Empty;
					}

					string previousRoute = CurrentRouteFile;
					OpenFileDialog Dialog = new OpenFileDialog();
					Dialog.CheckFileExists = true;
					Dialog.Filter = @"All Supported Routes|*.csv;*.rw;*.dat;*.txt|CSV/RW files|*.csv;*.rw|Mechanik Routes|*.dat|BVE5 Routes|*.txt|All files|*";
					if (Dialog.ShowDialog() == DialogResult.OK)
					{
						Application.DoEvents();
						CurrentlyLoading = true;
						CurrentRouteFile = Dialog.FileName;
						UpdateCaption();
						bool canLoad = false;
						for (int i = 0; i < CurrentHost.Plugins.Length; i++)
						{
							if (CurrentHost.Plugins[i].Route != null && CurrentHost.Plugins[i].Route.CanLoadRoute(CurrentRouteFile))
							{
								canLoad = true;
								break;
							}
						}

						lock (Renderer.VisibilityUpdateLock)
						{
							if (canLoad && LoadRoute())
							{
								ObjectManager.UpdateAnimatedWorldObjects(0.0, true);
								Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
								Renderer.UpdateViewport(ViewportChangeMode.NoChange);
								World.UpdateAbsoluteCamera(0.0);
								Renderer.UpdateViewingDistances(CurrentRoute.CurrentBackground.BackgroundImageDistance);
							}
							else
							{
								bool isObject = false;
								for (int i = 0; i < CurrentHost.Plugins.Length; i++)
								{
									if (CurrentHost.Plugins[i].Object != null && CurrentHost.Plugins[i].Object.CanLoadObject(CurrentRouteFile))
									{
										isObject = true;
										break;
									}
								}

								if (isObject)
								{
									// oops, that's actually an object- Let's show Object Viewer
									string File = System.IO.Path.Combine(Application.StartupPath, "ObjectViewer.exe");
									if (System.IO.File.Exists(File))
									{
										System.Diagnostics.Process.Start(File, CurrentRouteFile);
									}
								}
								else
								{
									MessageBox.Show("No plugins found capable of loading routefile: " + Environment.NewLine + CurrentRouteFile);
								}

								CurrentRouteFile = previousRoute;
							}

							Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
							Renderer.UpdateViewport(ViewportChangeMode.NoChange);
							World.UpdateAbsoluteCamera(0.0);
							Renderer.UpdateViewingDistances(CurrentRoute.CurrentBackground.BackgroundImageDistance);
						}
						CurrentlyLoading = false;
						UpdateCaption();
					}
					else
					{
						if (CurrentHost.MonoRuntime)
						{
							//HACK: Dialog doesn't close properly when pressing the ESC key under Mono
							//Avoid calling Application.DoEvents() unless absolutely necessary though!
							Application.DoEvents();
						}
					}
					Dialog.Dispose();
					break;
				case Key.F8:
					if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						return;
					}

					if (CurrentlyLoading)
					{
						//Don't allow the user to update the settings during loading, bad idea..
						break;
					}

					// Modeless: returns immediately, preview stays live behind
					// the dialog; the post-OK reload runs deferred via
					// PendingOptionsCommit in the render loop. Camera drift
					// reset lives in EnterOptionsPause (called by ShowOptions).
					FormOptions.ShowOptions();
					Application.DoEvents();
					break;
				case Key.F9:
					if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						Renderer.CurrentInterface = InterfaceType.Menu;
						Game.Menu.PushMenu(MenuType.ErrorList);
						return;
					}

					if (Interface.GetLogSnapshot().Count != 0)
					{
						formMessages.ShowMessages();
						Application.DoEvents();
						Renderer.Camera.AlignmentDirection.TrackPosition = 0;
						Renderer.Camera.AlignmentDirection.Position.X = 0;
						Renderer.Camera.AlignmentDirection.Position.Y = 0;
					}
					break;
				case Key.F10:
					Renderer.RenderStatsOverlay = !Renderer.RenderStatsOverlay;
					break;
				case Key.F4:
					Renderer.OptionAlphaInstancing = (Renderer.OptionAlphaInstancing + 1) % 3;
					break;
				case Key.A:
				case Key.Keypad4:
					Renderer.Camera.Move(Translations.Command.CameraMoveLeft, speedModified);
					break;
				case Key.D:
				case Key.Keypad6:
					Renderer.Camera.Move(Translations.Command.CameraMoveRight, speedModified);
					break;
				case Key.Keypad2:
					Renderer.Camera.Move(Translations.Command.CameraMoveDown, speedModified);
					break;
				case Key.Keypad8:
					Renderer.Camera.Move(Translations.Command.CameraMoveUp, speedModified);
					break;
				case Key.W:
				case Key.Keypad9:
					Renderer.Camera.AlignmentDirection.TrackPosition = CameraProperties.ExteriorTopSpeed * (CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse ? -speedModified : speedModified);
					break;
				case Key.S:
				case Key.Keypad3:
					Renderer.Camera.AlignmentDirection.TrackPosition = -CameraProperties.ExteriorTopSpeed * (CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse ? -speedModified : speedModified);
					break;
				case Key.Left:
					Renderer.Camera.AlignmentDirection.Yaw = -CameraProperties.ExteriorTopAngularSpeed * speedModified;
					break;
				case Key.Right:
					Renderer.Camera.AlignmentDirection.Yaw = CameraProperties.ExteriorTopAngularSpeed * speedModified;
					break;
				case Key.Up:
					if (Renderer.CurrentInterface != InterfaceType.Normal)
					{
						Game.Menu.ProcessCommand(Translations.Command.MenuUp, 0);
					}
					else
					{
						Renderer.Camera.AlignmentDirection.Pitch = CameraProperties.ExteriorTopAngularSpeed * speedModified;
					}
					break;
				case Key.Down:
					if (Renderer.CurrentInterface != InterfaceType.Normal)
					{
						Game.Menu.ProcessCommand(Translations.Command.MenuDown, 0);
					}
					else
					{
						Renderer.Camera.AlignmentDirection.Pitch = -CameraProperties.ExteriorTopAngularSpeed * speedModified;
					}
					break;
				case Key.KeypadDivide:
					Renderer.Camera.AlignmentDirection.Roll = -CameraProperties.ExteriorTopAngularSpeed * speedModified;
					break;
				case Key.KeypadMultiply:
					Renderer.Camera.AlignmentDirection.Roll = CameraProperties.ExteriorTopAngularSpeed * speedModified;
					break;
				case Key.Keypad0:
					Renderer.Camera.AlignmentDirection.Zoom = CameraProperties.ZoomTopSpeed * speedModified;
					break;
				case Key.KeypadPeriod:
					Renderer.Camera.AlignmentDirection.Zoom = -CameraProperties.ZoomTopSpeed * speedModified;
					break;
				case Key.Keypad1:
					CurrentRoute.ApplyPointOfInterest(TrackDirection.Reverse);
					break;
				case Key.Keypad7:
					CurrentRoute.ApplyPointOfInterest(TrackDirection.Forwards);
					break;
				case Key.PageUp:
					JumpToStation(1);
					break;
				case Key.PageDown:
					JumpToStation(-1);
					break;
				case Key.Keypad5:
					Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
					Renderer.UpdateViewport(ViewportChangeMode.NoChange);
					World.UpdateAbsoluteCamera(0.0);
					Renderer.UpdateViewingDistances(CurrentRoute.CurrentBackground.BackgroundImageDistance);
					break;
				case Key.F:
					Renderer.OptionWireFrame = !Renderer.OptionWireFrame;
					break;
				case Key.N:
					Renderer.OptionNormals = !Renderer.OptionNormals;
					break;
				case Key.E:
					Renderer.OptionEvents = !Renderer.OptionEvents;
					break;
				case Key.I:
					Renderer.OptionInterface = !Renderer.OptionInterface;
					break;
				case Key.M:
					Sounds.GlobalMute = !Sounds.GlobalMute;
					break;
				case Key.Plus:
				case Key.KeypadPlus:
					if (!JumpToPositionEnabled)
					{
						JumpToPositionEnabled = true;
						JumpToPositionValue = "+";
					}
					break;
				case Key.Minus:
				case Key.KeypadMinus:
					if (!JumpToPositionEnabled)
					{
						JumpToPositionEnabled = true;
						JumpToPositionValue = "-";
					}
					break;
				case Key.Number0:
				case Key.Number1:
				case Key.Number2:
				case Key.Number3:
				case Key.Number4:
				case Key.Number5:
				case Key.Number6:
				case Key.Number7:
				case Key.Number8:
				case Key.Number9:
					if (!JumpToPositionEnabled)
					{
						JumpToPositionEnabled = true;
						JumpToPositionValue = string.Empty;
					}
					JumpToPositionValue += char.ConvertFromUtf32(48 + key - Key.Number0);
					break;
				case Key.Period:
					if (!JumpToPositionEnabled)
					{
						JumpToPositionEnabled = true;
						JumpToPositionValue = "0.";
					}
					else if (JumpToPositionValue.IndexOf('.') == -1)
					{
						JumpToPositionValue += ".";
					}
					break;
				case Key.BackSpace:
					if (JumpToPositionEnabled && JumpToPositionValue.Length != 0)
					{
						JumpToPositionValue = JumpToPositionValue.Substring(0, JumpToPositionValue.Length - 1);
					}
					break;
				case Key.Enter:
					if (Renderer.CurrentInterface != InterfaceType.Normal)
					{
						Game.Menu.ProcessCommand(Translations.Command.MenuEnter, 0);
						return;
					}
					if (JumpToPositionEnabled)
					{
						if (JumpToPositionValue.Length != 0)
						{
							int direction;
							switch (JumpToPositionValue[0])
							{
								case '-':
									JumpToPositionValue = JumpToPositionValue.Substring(1);
									direction = -1;
									break;
								case '+':
									JumpToPositionValue = JumpToPositionValue.Substring(1);
									direction = 1;
									break;
								default:
									direction = 0;
									break;
							}
							if (double.TryParse(JumpToPositionValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
							{
								if (value < CurrentRoute.Tracks[0].Elements[CurrentRoute.Tracks[0].Elements.Length - 1].StartingTrackPosition + 100 && value > MinimumJumpToPositionValue - 100)
								{
									if (direction != 0)
									{
										value = Renderer.CameraTrackFollower.TrackPosition + direction * value;
									}

									Renderer.CameraTrackFollower.UpdateAbsolute(value, true, false);
									Renderer.Camera.Alignment.TrackPosition = value;
									Renderer.Camera.Reset(CurrentRoute.Tracks[0].Direction == TrackDirection.Reverse);
									World.UpdateAbsoluteCamera(0.0);
									Renderer.UpdateViewingDistances(CurrentRoute.CurrentBackground.BackgroundImageDistance);
								}
							}
						}
					}
					JumpToPositionEnabled = false;
					break;
				case Key.Escape:
					if (JumpToPositionEnabled)
					{
						JumpToPositionEnabled = false;
					}
					else
					{
						if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
						{
							if (MainWindow != null) MainWindow.Window.FramesPerSecond = 0;
							Renderer.CurrentInterface = InterfaceType.Menu;
							Game.Menu.PushMenu(MenuType.GameStart);
						}
					}
					break;
				case Key.P:
					if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
					{
						// no WinForms support
						return;
					}
					if (CurrentRouteFile != null && CurrentlyLoading == false)
					{
						if (pathForm == null || pathForm.IsDisposed)
						{
							pathForm = new formRailPaths();
						}
						// Must be shown as a dialog box on Linux for paint events to work....
						if (CurrentHost.Platform == HostPlatform.MicrosoftWindows)
						{
							if (!pathForm.Visible)
							{
								pathForm.Show();
							}
							
						}
						else
						{
							pathForm.ShowDialog();
							Application.DoEvents();
						}

					}
					break;
			}
		}

		internal static void KeyUpEvent(OpenBveApi.Input.Key key)
		{
			switch (key)
			{
				case Key.LShift:
				case Key.RShift:
					ShiftPressed = false;
					break;
				case Key.LControl:
				case Key.RControl:
					ControlPressed = false;
					break;
				case Key.LAlt:
				case Key.RAlt:
					AltPressed = false;
					break;
				case Key.A:
				case Key.Keypad4:
				case Key.D:
				case Key.Keypad6:
					Renderer.Camera.AlignmentDirection.Position.X = 0.0;
					break;
				case Key.Keypad2:
				case Key.Keypad8:
					Renderer.Camera.AlignmentDirection.Position.Y = 0.0;
					break;
				case Key.W:
				case Key.Keypad9:
				case Key.S:
				case Key.Keypad3:
					Renderer.Camera.AlignmentDirection.TrackPosition = 0.0;
					break;
				case Key.Left:
				case Key.Right:
					Renderer.Camera.AlignmentDirection.Yaw = 0.0;
					break;
				case Key.Up:
				case Key.Down:
					Renderer.Camera.AlignmentDirection.Pitch = 0.0;
					break;
				case Key.KeypadDivide:
				case Key.KeypadMultiply:
					Renderer.Camera.AlignmentDirection.Roll = 0.0;
					break;
				case Key.Keypad0:
				case Key.KeypadPeriod:
					Renderer.Camera.AlignmentDirection.Zoom = 0.0;
					break;
			}
		}

		// update caption
		internal static void UpdateCaption() {
			if (CurrentRouteFile != null)
			{
				SetWindowTitle(CurrentlyLoading ? @"Loading: " + System.IO.Path.GetFileName(CurrentRouteFile) + " - " + Application.ProductName : System.IO.Path.GetFileName(CurrentRouteFile) + " - " + Application.ProductName);
			} else
			{
				SetWindowTitle(Application.ProductName);
			}
		}
	}
}
