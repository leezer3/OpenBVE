// ╔═════════════════════════════════════════════════════════════╗
// ║ Loading.cs for the Route Viewer                             ║
// ╠═════════════════════════════════════════════════════════════╣
// ║ This file cannot be used in the openBVE main program.       ║
// ║ The file from the openBVE main program cannot be used here. ║
// ╚═════════════════════════════════════════════════════════════╝

using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibRender2.Cameras;
using OpenBveApi;
using OpenBveApi.Math;
using OpenBveApi.Routes;
using OpenBveApi.Runtime;
using OpenBveApi.Textures;
using RouteManager2;

namespace RouteViewer {
	internal static class Loading {

		internal static bool Cancel
		{
			get => _cancel;
			set
			{
				if (value)
				{
					//Send cancellation call to plugins
					for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
					{
						if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.IsLoading)
						{
							Program.CurrentHost.Plugins[i].Route.Cancel = true;
						}
					}
					_cancel = true;
				}
				else
				{
					_cancel = false;
				}
			}
		}

		private static bool _cancel;
		internal static bool Complete;
		private static string CurrentRouteFile;
		private static Encoding CurrentRouteEncoding;

		/// <summary>Time taken to parse the route file, in milliseconds.</summary>
		internal static long RouteParseTime;
		/// <summary>Time taken to set up the route after parsing, in milliseconds.</summary>
		internal static long PostParseTime;
		/// <summary>Time spent parsing route data (ms)</summary>
		internal static long ParserParseTime;
		/// <summary>Time spent applying route data (ms)</summary>
		internal static long ParserApplyTime;

		// load
		internal static void Load(string routeFile, Encoding routeEncoding, byte[] textureBytes)
		{
			if (Program.MainWindow != null) Program.MainWindow.Window.FramesPerSecond = 0;
			// Switching to a different route must fully release the previous route:
			// object caches, decoded textures and sound buffers. Same-file reload
			// keeps the partial reset so unchanged textures stay resident.
			bool routeSwitch = CurrentRouteFile != null && !CurrentRouteFile.Equals(routeFile, StringComparison.OrdinalIgnoreCase);
			// reset
			Game.Reset();
			if (routeSwitch)
			{
				// Ordered, synchronous teardown of the previous route before the
				// new one starts loading: sounds stopped above, so drain queued
				// loads, release buffers, caches and pixel bytes, then collect
				// (compacting LOH, twice across finalizers) so RAM actually drops.
				LogSwitchMemory("before", CurrentRouteFile, routeFile);
				Program.CurrentHost.ClearObjectCaches();
				Program.Renderer.TextureManager.UnloadAllTextures(false, releaseBytes: true);
				Program.Sounds.CancelPendingLoads();
				Program.Sounds.UnloadAllBuffers();
				GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				LogSwitchMemory("after", CurrentRouteFile, routeFile);
			}
			Program.Renderer.Loading.InitLoading(Program.FileSystem.GetDataFolder("In-game"), typeof(NewRenderer).Assembly.GetName().Version.ToString(), Interface.CurrentOptions.LoadingLogo, Interface.CurrentOptions.LoadingProgressBar);
			if (textureBytes != null && textureBytes.Length > 0)
			{
				Texture t = new Texture(Program.Renderer.Screen.Width, Program.Renderer.Screen.Height, PixelFormat.RGBAlpha, textureBytes, (OpenBveApi.Colors.Color24[])null);
				Program.Renderer.Loading.SetLoadingBkg(t);
			}
			// members
			Cancel = false;
			Complete = false;
			CurrentRouteFile = routeFile;
			CurrentRouteEncoding = routeEncoding;
			// thread
			LoadAsynchronously(CurrentRouteFile, CurrentRouteEncoding);
			RouteViewer.LoadingScreenLoop();
		}
		
		// load threaded
		private static void LogSwitchMemory(string stage, string oldFile, string newFile)
		{
			try
			{
				long managed = GC.GetTotalMemory(false);
				Program.FileSystem.AppendToLogFile(
					"Route switch " + stage + ": " + oldFile + " -> " + newFile +
					" managed=" + (managed / 1048576) + "MB" +
					" staticCache=" + Program.CurrentHost.StaticObjectCache.Count +
					" animatedCache=" + Program.CurrentHost.AnimatedObjectCollectionCache.Count +
					" textures=" + Program.Renderer.TextureManager.RegisteredTexturesCount);
			}
			catch
			{
				// Diagnostics must never break loading.
			}
		}

		private static async Task LoadThreaded()		{
			try
			{
				await Task.Run(() => LoadEverythingThreaded());
			}
			catch (Exception ex)
			{
				try
				{
					// The dialog only fits a summary; the full trace (with OpenBVE
					// frames, not just the rethrow location) goes to the log file.
					Program.FileSystem.AppendToLogFile("CRITICAL route load error: " + ex);
				}
				catch
				{
					// Diagnostics must never break loading.
				}
				MessageBox.Show("The route loader encountered the following critical error (" + ex.GetType().Name + "): " + ex.Message, @"OpenBVE", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				Cancel = true;
			}
		}

		internal static void LoadAsynchronously(string RouteFile, Encoding RouteEncoding)
		{
			// members
			Cancel = false;
			Complete = false;
			CurrentRouteFile = RouteFile;
			CurrentRouteEncoding = RouteEncoding;

			//Set the route and train folders in the info class
			// ReSharper disable once UnusedVariable
#pragma warning disable IDE0059 // Unnecessary assignment of a value
			Task loadThreaded = LoadThreaded();
#pragma warning restore IDE0059 // Unnecessary assignment of a value

		}

		private static void LoadEverythingThreaded() {
			string RailwayFolder = Program.FileSystem.GetRailwayFolder(CurrentRouteFile, Application.StartupPath);
			string ObjectFolder = Path.CombineDirectory(RailwayFolder, "Object");
			string SoundFolder = Path.CombineDirectory(RailwayFolder, "Sound");
			Program.Renderer.Camera.CurrentMode = CameraViewMode.Track;
			// load route
			Stopwatch parseTimer = Stopwatch.StartNew();
			bool loaded = false;
			for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
			{
				if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.CanLoadRoute(CurrentRouteFile))
				{
					object Route = (object)Program.CurrentRoute; //must cast to allow us to use the ref keyword.
					if (Program.CurrentHost.Plugins[i].Route.LoadRoute(CurrentRouteFile, CurrentRouteEncoding, null, ObjectFolder, SoundFolder, false, ref Route))
					{
						Program.CurrentRoute = (CurrentRoute) Route;
						Program.CurrentRoute.UpdateLighting();
						loaded = true;
						break;
					}
					// Preserve the original stack trace (plain 'throw' would reset it
				// to this rethrow location and hide where the load failed).
				Exception routeException = Program.CurrentHost.Plugins[i].Route.LastException;
				if (routeException != null)
				{
					ExceptionDispatchInfo.Capture(routeException).Throw();
				}
				throw new Exception("The route plugin failed to load " + CurrentRouteFile + " without reporting an error.");
				}
			}
			parseTimer.Stop();
			RouteParseTime = parseTimer.ElapsedMilliseconds;
			ParserParseTime = Program.CurrentHost.PluginParseTime;
			ParserApplyTime = Program.CurrentHost.PluginApplyTime;

			if (!loaded)
			{
				throw new Exception("No plugins capable of loading routefile " + CurrentRouteFile + " were found.");
			}
			Stopwatch postTimer = Stopwatch.StartNew();
			Program.Renderer.CameraTrackFollower = new TrackFollower(Program.CurrentHost);
			System.Threading.Thread.Sleep(1); if (Cancel) return;
			Program.CurrentRoute.Atmosphere.CalculateSeaLevelConstants();
			// camera
			Program.Renderer.CameraTrackFollower.UpdateAbsolute( 0.0, true, false);
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(0.1, true, false);
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(-0.1, true, false);
			Program.Renderer.CameraTrackFollower.TriggerType = EventTriggerType.Camera;
			// default starting time
			Game.SecondsSinceMidnight = 0.0;
			// finished created objects
			System.Threading.Thread.Sleep(1); if (Cancel) return;
			// signals
			System.Threading.Thread.Sleep(1); if (Cancel) return;
			Program.CurrentRoute.UpdateAllSections();
			// starting track position
			System.Threading.Thread.Sleep(1); if (Cancel) return;
			double FirstStationPosition = 0.0;
			for (int i = 0; i < Program.CurrentRoute.Stations.Length; i++) {
				if (Program.CurrentRoute.Stations[i].Stops.Length != 0) {
					FirstStationPosition = Program.CurrentRoute.Stations[i].Stops[Program.CurrentRoute.Stations[i].Stops.Length - 1].TrackPosition;
					if (Program.CurrentRoute.Stations[i].ArrivalTime < 0.0) {
						if (Program.CurrentRoute.Stations[i].DepartureTime < 0.0) {
							Game.SecondsSinceMidnight = 0.0;
						} else {
							Game.SecondsSinceMidnight = Program.CurrentRoute.Stations[i].DepartureTime - Program.CurrentRoute.Stations[i].StopTime;
						}
					} else {
						Game.SecondsSinceMidnight = Program.CurrentRoute.Stations[i].ArrivalTime;
					}
					break;
				}
			}
			// initialize camera
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(-1.0, true, false);
			Program.Renderer.CameraTrackFollower.UpdateAbsolute(FirstStationPosition, true, false);
			Program.Renderer.Camera.Alignment = new CameraAlignment(new Vector3(0.0, 2.5, 0.0), 0.0, 0.0, 0.0, FirstStationPosition, 1.0);
			World.UpdateAbsoluteCamera(0.0);
			postTimer.Stop();
			PostParseTime = postTimer.ElapsedMilliseconds;
			Complete = true;
		}

	}
}
