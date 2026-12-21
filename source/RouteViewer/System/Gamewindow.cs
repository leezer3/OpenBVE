using LibRender2.Viewports;
using OpenBveApi;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using SoundManager;
using System;
using System.ComponentModel;
using System.Threading;
using Vector3 = OpenBveApi.Math.Vector3;

namespace RouteViewer
{
    internal class RouteViewer : GameWindow
    {
        //Deliberately specify the default constructor with various overrides
        public RouteViewer(int width, int height, GraphicsMode currentGraphicsMode, string windowTitle, GameWindowFlags @default): base (width, height, currentGraphicsMode, windowTitle, @default)
        {
            Init();
        }

        public RouteViewer(int width, int height, GraphicsMode currentGraphicsMode, string windowTitle, GameWindowFlags @default, GraphicsContextFlags flags): base(width, height, currentGraphicsMode, windowTitle, @default, DisplayDevice.Default, 3, 3, flags)
        {
            if (IsApple64)
            {
	            Interface.CurrentOptions.ForceForwardsCompatibleContext = true;
            }
            Init();
        }

        private static bool IsApple64 => Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4;

        private void Init()
        {
            try
            {
                Icon = new System.Drawing.Icon("data\\icon.ico");
            }
            catch
            {
				// Ignored- Just an icon
            }

            if (IsApple64)
            {
	            // attempted workaround for massive CPU usage when idle
	            TargetRenderFrequency = 5.0;
			}
        }

        // OS-X needs an explicit GL3 forward-compatible context, otherwise it falls back to GL 2.1 and the 410 shaders fail
        public static RouteViewer Create(int width, int height, GraphicsMode mode, string title)
        {
            return IsApple64 || Interface.CurrentOptions.ForceForwardsCompatibleContext
	            ? new RouteViewer(width, height, mode, title, GameWindowFlags.Default, GraphicsContextFlags.ForwardCompatible)
	            : new RouteViewer(width, height, mode, title, GameWindowFlags.Default);
        }

        //Default Properties
        private static bool currentlyLoading;
        private bool pendingInitialRouteLoad;

        protected override void OnUpdateFrame(FrameEventArgs e)
        {
	        base.OnUpdateFrame(e);

	        // Modeless options dialog pump (cross-platform realtime preview):
	        // the dialog only writes plain memory. WinForms messages need
	        // explicit pumping while the GameWindow loop owns the thread
	        // (Mono/X11 has a separate event queue, so a modeless form would
	        // otherwise freeze), and GPU shadow reallocs run here on the GL
	        // thread, never inside a WinForms dispatch.
	        if (Program.OptionsDialog != null && !Program.OptionsDialog.IsDisposed)
	        {
		        try
		        {
			        System.Windows.Forms.Application.DoEvents();
		        }
		        catch
		        {
			        // Best-effort; the dialog may be mid-close
		        }
	        }
	        if (Program.PendingOptionsCommit)
	        {
		        Program.PendingOptionsCommit = false;
		        Program.ApplyOptionsCommit();
	        }
	        else if (Program.ShadowSettingsDirty && !Program.CurrentlyLoading)
	        {
		        Program.ShadowSettingsDirty = false;
		        Program.Renderer.ReloadShadowSettings();
		        Program.PreviewDirty = true;
	        }

	        if (Loading.Complete && currentlyLoading)
	        {
		        currentlyLoading = false;
	        }
	        
        }

        //This renders the frame
        protected override void OnRenderFrame(FrameEventArgs e)
        {
	        // The run loop can dispatch one last frame after the window was closed.
	        if (IsDisposed || !Exists || IsExiting)
	        {
		        return;
	        }
			Program.MouseMovement();
			Program.Renderer.FrameRate = RenderFrequency;

            if (Program.Renderer.RenderThreadJobWaiting)
            {
	            while (!Program.Renderer.RenderThreadJobs.IsEmpty)
	            {
		            Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
		            currentJob();
		            lock (currentJob)
		            {
			            Monitor.Pulse(currentJob);
		            }
	            }
	            Program.Renderer.RenderThreadJobWaiting = false;
            }

            // Paused (options dialog open): freeze animations, camera, sounds
            // and route time; present a single frame only when the preview
            // state changed. Input events are still processed so the window
            // and dialog stay responsive.
            if (Program.OptionsPaused)
            {
	            ProcessEvents();
	            double PausedElapsed = CPreciseTimer.GetElapsedTime();
	            MessageManager.UpdateMessages(PausedElapsed);
	            if (Program.ShadowSettingsDirty && !Program.CurrentlyLoading)
	            {
		            Program.ShadowSettingsDirty = false;
		            Program.Renderer.ReloadShadowSettings();
		            Program.PreviewDirty = true;
	            }
	            if (Program.PreviewDirty)
	            {
		            Program.PreviewDirty = false;
		            Program.Renderer.RenderScene(PausedElapsed);
		            TrySwapBuffers();
	            }
	            return;
            }

			ProcessEvents();
            double TimeElapsed = CPreciseTimer.GetElapsedTime();

            if (Program.CurrentRouteFile != null)
            {
	            DateTime d = DateTime.Now;
	            Game.SecondsSinceMidnight = 3600 * d.Hour + 60 * d.Minute + d.Second + 0.001 * d.Millisecond;
	            ObjectManager.UpdateAnimatedWorldObjects(TimeElapsed, false);
	            World.UpdateAbsoluteCamera(TimeElapsed);
	            Program.Sounds.Update(TimeElapsed);
            }
            Program.Renderer.Lighting.UpdateLighting(Program.CurrentRoute.SecondsSinceMidnight, Program.CurrentRoute.LightDefinitions);
            Program.Renderer.RenderScene(TimeElapsed);
            MessageManager.UpdateMessages(TimeElapsed);
            TrySwapBuffers();

            if (pendingInitialRouteLoad)
            {
                pendingInitialRouteLoad = false;
                Program.UpdateCaption();
                Program.LoadRoute();
                Program.UpdateCaption();
            }
        }

        private void TrySwapBuffers()
        {
	        // The window may be closed/disposed mid-frame; never let the final
	        // present take down the process.
	        try
	        {
		        if (IsDisposed || !Exists || IsExiting)
		        {
			        return;
		        }
		        SwapBuffers();
	        }
	        catch (ObjectDisposedException)
	        {
	        }
	        catch (InvalidOperationException)
	        {
	        }
        }

        protected override void OnResize(EventArgs e)
        {
	        Program.Renderer.Screen.Width = Width;
	        Program.Renderer.Screen.Height = Height;
            // Keep the menu font tier in step with the window size instead of leaving the pre-resize scale
            if (GameMenu.Instance != null && Program.Renderer.Fonts != null)
            {
                GameMenu.Instance.RefreshMenuFont();
            }
        Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
			Program.Renderer.Rectangle.Update();
			Program.Renderer.OpenGlString.Update();
			// A resize behind an open dialog must present itself (paused loop renders on-demand only).
			Program.PreviewDirty = true;
		}

        protected override void OnLoad(EventArgs e)
        {
            KeyDown += Program.KeyDownEvent;
            KeyUp += Program.KeyUpEvent;
			MouseDown += Program.MouseEvent;
			MouseUp += Program.MouseEvent;
	        FileDrop += Program.FileDrop;
	        MouseMove += Program.MouseMoveEvent;
	        MouseWheel += Program.MouseWheelEvent;
			Program.Renderer.Camera.Reset(new Vector3(0.0, 2.5, -5.0));
            Program.CurrentRoute.CurrentBackground.BackgroundImageDistance = 600.0;
            Program.Renderer.Camera.ForwardViewingDistance = 600.0;
            Program.Renderer.Camera.BackwardViewingDistance = 0.0;
            Program.Renderer.Camera.ExtraViewingDistance = 50.0;

            Program.Renderer.Initialize();
			try
			{
				Program.Sounds.Initialize(SoundRange.Low, false);
			}
			catch (DllNotFoundException ex)
			{
				// Missing native audio library or a corrupt install
				// (OpenTK.dll.config not deployed): report plainly instead of
				// dying with a stack trace (mirrors OpenBVE/Program.cs).
				if (ex.Message == "libopenal.so.1")
				{
					System.Windows.Forms.MessageBox.Show(@"openAL was not found on this system." + Environment.NewLine + @"Please install libopenal1 via your distribution's package management system.", @"OpenBVE", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
				}
				else if (Program.CurrentHost.Platform != HostPlatform.MicrosoftWindows)
				{
					System.Windows.Forms.MessageBox.Show(@"This installation of OpenBVE is corrupt (OpenTK.dll.config could not be found)." + Environment.NewLine + @"Please reinstall OpenBVE.", @"OpenBVE", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
				}
				else
				{
					System.Windows.Forms.MessageBox.Show(@"The required system library " + ex.Message + @" was not found on this system.", @"OpenBVE", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
				}
				Exit();
				return;
			}
			Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
            if (Program.processCommandLineArgs)
            {
                Program.processCommandLineArgs = false;
                // Paint the empty scene first, then parse the route on the first rendered frame.
                pendingInitialRouteLoad = true;
            }

            if (Width == DisplayDevice.Default.Width && Height == DisplayDevice.Default.Height)
            {
	            WindowState = WindowState.Maximized;
            }
        }

	    protected override void OnClosing(CancelEventArgs e)
	    {
			Interface.CurrentOptions.Save(Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options_rv.cfg"));
			// Minor hack:
			// If we are currently loading, catch the close event, and terminate the loader threads
			// before actually closing the game-window. DeInitialize (which flushes caches)
			// must only run on the final close, otherwise GL resources are disposed
			// while the window / loader is still alive.
			if (!Loading.Complete && Program.CurrentRouteFile != null)
			{
				e.Cancel = true;
				Loading.Cancel = true;
				return;
			}
			Program.Renderer.VisibilityThreadShouldRun = false;
			Program.Renderer.DeInitialize();
			if (Program.CurrentHost.MonoRuntime)
			{
				// Mono often fails to close the main window properly
				// give it a brief pause (to the visibility thread terminate cleanly)
				// then issue forceful closure
				Thread.Sleep(100);
				Environment.Exit(0);
			}
		}

		public static void LoadingScreenLoop()
		{
			currentlyLoading = true;

			Program.Renderer.PushMatrix(MatrixMode.Projection);
			Matrix4D.CreateOrthographicOffCenter(0.0f, Program.Renderer.Screen.Width, Program.Renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Program.Renderer.CurrentProjectionMatrix);
			Program.Renderer.PushMatrix(MatrixMode.Modelview);
			Program.Renderer.CurrentViewMatrix = Matrix4D.Identity;

			while (!Loading.Complete && !Loading.Cancel)
			{
				CPreciseTimer.GetElapsedTime();
				Program.Renderer.GameWindow.ProcessEvents();
				if (Program.Renderer.GameWindow.IsExiting)
					Loading.Cancel = true;
				double routeProgress = 1.0;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.IsLoading)
					{
						routeProgress = Program.CurrentHost.Plugins[i].Route.CurrentProgress;
					}
				}
				Program.Renderer.Loading.DrawLoadingScreen(Program.Renderer.Fonts.SmallFont, routeProgress);
				Program.Renderer.GameWindow.SwapBuffers();

				if (Program.Renderer.RenderThreadJobWaiting)
				{
					while (!Program.Renderer.RenderThreadJobs.IsEmpty)
					{
						Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
						currentJob();
						lock (currentJob)
						{
							Monitor.Pulse(currentJob);
						}

					}
					Program.Renderer.RenderThreadJobWaiting = false;
				}
				double time = CPreciseTimer.GetElapsedTime();
				double wait = 1000.0 / 60.0 - time * 1000 - 50;
				if (wait > 0)
					Thread.Sleep((int)wait);
			}
			Program.Renderer.Loading.CompleteLoading();
			if (!Loading.Cancel)
			{
				Program.Renderer.PopMatrix(MatrixMode.Modelview);
				Program.Renderer.PopMatrix(MatrixMode.Projection);
				// Reinitialize shadows after route loading completes
				Program.Renderer.ReloadShadowSettings();
				Program.ShadowSettingsDirty = false;
			}
			else
			{
				Game.Reset();
				currentlyLoading = false;
				Program.CurrentRouteFile = null;
			}
		}
	}
}
