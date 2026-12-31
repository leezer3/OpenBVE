using LibRender2;
using LibRender2.Viewports;
using ObjectViewer.Trains;
using OpenBveApi;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using Vector3 = OpenBveApi.Math.Vector3;

namespace ObjectViewer
{
    /// <summary>Silk.NET (GLFW) window host (formerly the OpenTK GameWindow subclass).
    /// GL goes through SilkGl bound over this window's context; Silk keys are translated
    /// to OpenBveApi.Input.Key by member name + alias table at this boundary.</summary>
    internal class ObjectViewer
    {
        private readonly IWindow window;
        private IInputContext inputContext;

        private ObjectViewer(IWindow window)
        {
            this.window = window;
            if (Program.Renderer != null)
            {
                Program.Renderer.SilkWindow = window;
            }
            window.Load += OnLoad;
            window.Render += OnRender;
            window.Update += OnUpdate;
            window.Resize += OnResize;
            window.Closing += OnClosing;
            window.FileDrop += OnFileDrop;
        }

        /// <summary>The Silk window (for title/visibility/Run by the host).</summary>
        internal IWindow Window
        {
            get { return window; }
        }

        private static bool IsApple64 => Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4;

        // OS-X needs an explicit GL3 forward-compatible context, otherwise it falls back to GL 2.1 and the 410 shaders fail
        public static ObjectViewer Create(int width, int height, string title)
        {
            bool forwardCompatible = IsApple64 || Interface.CurrentOptions.ForceForwardsCompatibleContext;
            if (IsApple64)
            {
                Interface.CurrentOptions.ForceForwardsCompatibleContext = true;
            }
            WindowOptions windowOptions = WindowOptions.Default;
            windowOptions.IsVisible = false;
            windowOptions.Size = new Vector2D<int>(width, height);
            windowOptions.Title = title;
            windowOptions.VSync = Interface.CurrentOptions.VerticalSynchronization;
            windowOptions.FramesPerSecond = Interface.CurrentOptions.VerticalSynchronization ? 0 : Interface.CurrentOptions.FPSLimit;
            windowOptions.UpdatesPerSecond = 0;
            windowOptions.ShouldSwapAutomatically = false;
            // Core profile 3.3: the renderer no longer uses fixed-function state or immediate mode.
            // A forward-compatible flag is still requested where the platform requires it (Apple 64-bit).
            ContextProfile profile = ContextProfile.Core;
            windowOptions.API = new GraphicsAPI(ContextAPI.OpenGL, profile,
                forwardCompatible ? ContextFlags.ForwardCompatible : (ContextFlags)0,
                new APIVersion(3, 3));
            windowOptions.PreferredBitDepth = new Vector4D<int>(8, 8, 8, 8);
            windowOptions.PreferredDepthBufferBits = 24;
            windowOptions.PreferredStencilBufferBits = 8;
            windowOptions.Samples = Interface.CurrentOptions.AntiAliasingLevel;
            IWindow created = Silk.NET.Windowing.Window.Create(windowOptions);
            return new ObjectViewer(created);
        }

        private void AttachInput()
        {
            inputContext = window.CreateInput();
            if (inputContext.Keyboards.Count > 0)
            {
                IKeyboard keyboard = inputContext.Keyboards[0];
                keyboard.KeyDown += OnSilkKeyDown;
                keyboard.KeyUp += OnSilkKeyUp;
            }
            if (inputContext.Mice.Count > 0)
            {
                IMouse mouse = inputContext.Mice[0];
                Program.SilkMouse = mouse;
                LibRender2.SilkNet.SilkCursor.SetMouse(mouse);
                mouse.MouseDown += OnSilkMouseDown;
                mouse.MouseUp += OnSilkMouseUp;
                mouse.MouseMove += OnSilkMouseMove;
                mouse.Scroll += OnSilkMouseScroll;
            }
        }

        private void OnSilkKeyDown(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
        {
            OpenBveApi.Input.Key translated;
            if (LibRender2.SilkNet.SilkKeyMap.TryTranslate(key, out translated))
            {
                Program.KeyDown(translated);
            }
        }

        private void OnSilkKeyUp(IKeyboard keyboard, Silk.NET.Input.Key key, int scancode)
        {
            OpenBveApi.Input.Key translated;
            if (LibRender2.SilkNet.SilkKeyMap.TryTranslate(key, out translated))
            {
                Program.KeyUp(translated);
            }
        }

        private void OnSilkMouseDown(IMouse mouse, Silk.NET.Input.MouseButton button)
        {
            TrackButton(button, true);
            Program.MouseEvent((int)mouse.Position.X, (int)mouse.Position.Y, true, button);
        }

        private void OnSilkMouseUp(IMouse mouse, Silk.NET.Input.MouseButton button)
        {
            TrackButton(button, false);
            Program.MouseEvent((int)mouse.Position.X, (int)mouse.Position.Y, false, button);
        }

        private void OnSilkMouseMove(IMouse mouse, System.Numerics.Vector2 position)
        {
            Program.CurrentMouseX = (int)position.X;
            Program.CurrentMouseY = (int)position.Y;
            Program.MouseMoveEvent(Program.CurrentMouseX, Program.CurrentMouseY);
        }

        private void OnSilkMouseScroll(IMouse mouse, ScrollWheel wheel)
        {
            Program.MouseWheelEvent((int)wheel.Y);
        }

        private static void TrackButton(Silk.NET.Input.MouseButton button, bool pressed)
        {
            switch (button)
            {
                case Silk.NET.Input.MouseButton.Left:
                    Program.MouseLeftDown = pressed;
                    break;
                case Silk.NET.Input.MouseButton.Right:
                    Program.MouseRightDown = pressed;
                    break;
                case Silk.NET.Input.MouseButton.Middle:
                    Program.MouseMiddleDown = pressed;
                    break;
            }
        }

        private void OnFileDrop(string[] files)
        {
            Program.DragFile(files);
        }

        private double RenderRealTimeElapsed;
        private double TotalTimeElapsedForInfo;
        private int frameCountForInfo;

        private static double RotateXSpeed = 0.0;
        private static double RotateYSpeed = 0.0;

        private static double MoveXSpeed = 0.0;
        private static double MoveYSpeed = 0.0;
        private static double MoveZSpeed = 0.0;

        private void OnRender(double delta)
        {
            if (window.IsClosing)
            {
                return;
            }
            Program.ApplyPendingTitle(window);
            if (Program.Renderer.RenderThreadJobWaiting)
            {
                while (!Program.Renderer.RenderThreadJobs.IsEmpty)
                {
                    Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
                    currentJob();
                    lock (currentJob)
                    {
                        System.Threading.Monitor.Pulse(currentJob);
                    }
                }
                Program.Renderer.RenderThreadJobWaiting = false;
            }
            if (Program.IsLoading)
            {
                // Show the frozen frame + progress instead of the half-torn scene.
                // (Render-thread jobs above are still pumped so worker GL requests complete.)
                Program.DrawLoaderScreen();
                RenderRealTimeElapsed = 0.0;
                return;
            }
            double timeElapsed = RenderRealTimeElapsed;

            frameCountForInfo++;
            if (TotalTimeElapsedForInfo >= 0.2)
            {
                // Average over the info window (like OpenTK's RenderFrequency) instead of a
                // single frame's delta, which jitters wildly when VSync holds a steady cadence.
                Program.Renderer.FrameRate = TotalTimeElapsedForInfo > 0.0 ? frameCountForInfo / TotalTimeElapsedForInfo : 0.0;
                TotalTimeElapsedForInfo = 0.0;
                frameCountForInfo = 0;
            }

            Program.MouseMovement();

            ObjectManager.UpdateAnimatedWorldObjects(timeElapsed, false);

            if (Program.TrainManager.Trains.Count != 0)
            {
                Program.TrainManager.Trains[0].UpdateObjects(timeElapsed, false);
            }

            // rotate x
            if (Program.RotateX == 0)
            {
                double d = (1.0 + Math.Abs(RotateXSpeed)) * timeElapsed;
                if (RotateXSpeed >= -d && RotateXSpeed <= d)
                {
                    RotateXSpeed = 0.0;
                }
                else
                {
                    RotateXSpeed -= Math.Sign(RotateXSpeed) * d;
                }
            }
            else
            {
                double d = (1.0 + 1.0 - 1.0 / (1.0 + RotateXSpeed * RotateXSpeed)) * timeElapsed;
                RotateXSpeed += Program.RotateX * d;
                if (RotateXSpeed < -1.0)
                {
                    RotateXSpeed = -1.0;
                }
                else if (RotateXSpeed > 1.0)
                {
                    RotateXSpeed = 1.0;
                }
            }
            if (RotateXSpeed != 0.0)
            {
                Program.Renderer.Camera.AbsoluteDirection.Rotate(Vector3.Down, RotateXSpeed * timeElapsed);
                Program.Renderer.Camera.AbsoluteUp.Rotate(Vector3.Down, RotateXSpeed * timeElapsed);
                Program.Renderer.Camera.AbsoluteSide.Rotate(Vector3.Down, RotateXSpeed * timeElapsed);
            }
            // rotate y
            if (Program.RotateY == 0)
            {
                double d = (1.0 + Math.Abs(RotateYSpeed)) * timeElapsed;
                if (RotateYSpeed >= -d && RotateYSpeed <= d)
                {
                    RotateYSpeed = 0.0;
                }
                else
                {
                    RotateYSpeed -= Math.Sign(RotateYSpeed) * d;
                }
            }
            else
            {
                double d = (1.0 + 1.0 - 1.0 / (1.0 + RotateYSpeed * RotateYSpeed)) * timeElapsed;
                RotateYSpeed += Program.RotateY * d;
                if (RotateYSpeed < -1.0)
                {
                    RotateYSpeed = -1.0;
                }
                else if (RotateYSpeed > 1.0)
                {
                    RotateYSpeed = 1.0;
                }
            }
            if (RotateYSpeed != 0.0)
            {
                Program.Renderer.Camera.AbsoluteDirection.Rotate(Program.Renderer.Camera.AbsoluteSide, RotateYSpeed * timeElapsed);
                Program.Renderer.Camera.AbsoluteUp.Rotate(Program.Renderer.Camera.AbsoluteSide, RotateYSpeed * timeElapsed);
            }
            // move x
            if (Program.MoveX == 0)
            {
                double d = (2.5 + Math.Abs(MoveXSpeed)) * timeElapsed;
                if (MoveXSpeed >= -d && MoveXSpeed <= d)
                {
                    MoveXSpeed = 0.0;
                }
                else
                {
                    MoveXSpeed -= Math.Sign(MoveXSpeed) * d;
                }
            }
            else
            {
                double d = (5.0 + 10.0 - 10.0 / (1.0 + MoveXSpeed * MoveXSpeed)) * timeElapsed;
                MoveXSpeed += Program.MoveX * d;
                if (MoveXSpeed < -25.0)
                {
                    MoveXSpeed = -25.0;
                }
                else if (MoveXSpeed > 25.0)
                {
                    MoveXSpeed = 25.0;
                }
            }
            if (MoveXSpeed != 0.0)
            {
                Program.Renderer.Camera.AbsolutePosition += MoveXSpeed * timeElapsed * Program.Renderer.Camera.AbsoluteSide;
            }
            // move y
            if (Program.MoveY == 0)
            {
                double d = (2.5 + Math.Abs(MoveYSpeed)) * timeElapsed;
                if (MoveYSpeed >= -d && MoveYSpeed <= d)
                {
                    MoveYSpeed = 0.0;
                }
                else
                {
                    MoveYSpeed -= Math.Sign(MoveYSpeed) * d;
                }
            }
            else
            {
                double d = (5.0 + 10.0 - 10.0 / (1.0 + MoveYSpeed * MoveYSpeed)) * timeElapsed;
                MoveYSpeed += Program.MoveY * d;
                if (MoveYSpeed < -25.0)
                {
                    MoveYSpeed = -25.0;
                }
                else if (MoveYSpeed > 25.0)
                {
                    MoveYSpeed = 25.0;
                }
            }
            if (MoveYSpeed != 0.0)
            {
                Program.Renderer.Camera.AbsolutePosition += MoveYSpeed * timeElapsed * Program.Renderer.Camera.AbsoluteUp;
            }
            // move z
            if (Program.MoveZ == 0)
            {
                double d = (2.5 + Math.Abs(MoveZSpeed)) * timeElapsed;
                if (MoveZSpeed >= -d && MoveZSpeed <= d)
                {
                    MoveZSpeed = 0.0;
                }
                else
                {
                    MoveZSpeed -= Math.Sign(MoveZSpeed) * d;
                }
            }
            else
            {
                double d = (5.0 + 10.0 - 10.0 / (1.0 + MoveZSpeed * MoveZSpeed)) * timeElapsed;
                MoveZSpeed += Program.MoveZ * d;
                if (MoveZSpeed < -25.0)
                {
                    MoveZSpeed = -25.0;
                }
                else if (MoveZSpeed > 25.0)
                {
                    MoveZSpeed = 25.0;
                }
            }
            if (MoveZSpeed != 0.0)
            {
                Program.Renderer.Camera.AbsolutePosition += MoveZSpeed * timeElapsed * Program.Renderer.Camera.AbsoluteDirection;
            }
            bool updateLight = false;
            // lighting
            if (Program.LightingRelative == -1)
            {
                Program.LightingRelative = Program.LightingTarget;
                updateLight = true;
            }
            if (Program.LightingTarget == 0)
            {
                if (Program.LightingRelative != 0.0)
                {
                    Program.LightingRelative -= 0.5 * timeElapsed;
                    if (Program.LightingRelative < 0.0) Program.LightingRelative = 0.0;
                    updateLight = true;
                }
            }
            else
            {
                if (Program.LightingRelative != 1.0)
                {
                    Program.LightingRelative += 0.5 * timeElapsed;
                    if (Program.LightingRelative > 1.0) Program.LightingRelative = 1.0;
                    updateLight = true;
                }
            }
            // continue
            if (updateLight)
            {
                Program.Renderer.Lighting.OptionAmbientColor.R = (byte)Math.Round(32.0 + 128.0 * Program.LightingRelative * (2.0 - Program.LightingRelative));
                Program.Renderer.Lighting.OptionAmbientColor.G = (byte)Math.Round(32.0 + 128.0 * 0.5 * (Program.LightingRelative + Program.LightingRelative * (2.0 - Program.LightingRelative)));
                Program.Renderer.Lighting.OptionAmbientColor.B = (byte)Math.Round(32.0 + 128.0 * Program.LightingRelative);
                Program.Renderer.Lighting.OptionDiffuseColor.R = (byte)Math.Round(32.0 + 128.0 * Program.LightingRelative);
                Program.Renderer.Lighting.OptionDiffuseColor.G = (byte)Math.Round(32.0 + 128.0 * Program.LightingRelative);
                Program.Renderer.Lighting.OptionDiffuseColor.B = (byte)Math.Round(32.0 + 128.0 * Math.Sqrt(Program.LightingRelative));
            }
            Program.Renderer.Lighting.Initialize();
            Program.Renderer.RenderScene(timeElapsed);
            TrySwapBuffers();

            RenderRealTimeElapsed = 0.0;
        }

        private void TrySwapBuffers()
        {
            try
            {
                if (window.IsClosing)
                {
                    return;
                }
                window.GLContext.SwapBuffers();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void OnUpdate(double delta)
        {
            double RealTimeElapsed = CPreciseTimer.GetElapsedTime();
            DateTime time = DateTime.Now;
            Game.SecondsSinceMidnight = 3600 * time.Hour + 60 * time.Minute + time.Second + 0.001 * time.Millisecond;

            NearestTrain.Apply();

            if (NearestTrain.IsExtensionsCfg)
            {
                Program.TrainManager.Trains[0].UpdateBrakeSystem(RealTimeElapsed, out _, out _); // dummy simulation
            }

            TotalTimeElapsedForInfo += RealTimeElapsed;
            RenderRealTimeElapsed += RealTimeElapsed;

            // Modeless options dialog pump (cross-platform realtime preview):
            // the dialog only writes plain memory. WinForms messages need
            // explicit pumping while the window loop owns the thread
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
            else if (Program.ShadowSettingsDirty && !Program.IsLoading)
            {
                Program.ShadowSettingsDirty = false;
                Program.Renderer.ReloadShadowSettings();
            }

            Program.CheckFileChanges(RealTimeElapsed);

            if (Program.IsLoading)
            {
                // A reload requested mid-load is coalesced; the loader consumes PendingReload on completion.
                if (Program.ReloadRequested)
                {
                    Program.ReloadRequested = false;
                    Program.PendingReload = true;
                }
                Program.PumpLoader();
                return;
            }
            if (Program.ReloadRequested)
            {
                Program.ReloadRequested = false;
                Program.RefreshObjectsAsync();
            }
        }

        private void OnResize(Vector2D<int> size)
        {
            Program.Renderer.Screen.Width = size.X;
            Program.Renderer.Screen.Height = size.Y;
            Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
            Game.Menu.ComputePosition();
            Program.Renderer.Rectangle.Update();
            Program.Renderer.OpenGlString.Update();
        }

        private void OnLoad()
        {
            // Context is current during Load: bind before any GL work below.
            LibRender2.SilkNet.SilkGl.BindToWindow(window);
            AttachInput();
            Program.Renderer.Camera.Reset(new Vector3(-5.0, 2.5, -25.0));
            Program.Renderer.Initialize();
            Program.Renderer.DetermineMaxAFLevel();
            Program.Renderer.UpdateViewport(ViewportChangeMode.NoChange);
            Program.Renderer.InitializeVisibility();
            Program.Renderer.UpdateVisibility(true);
            ObjectManager.UpdateAnimatedWorldObjects(0.01, true);
            Program.RefreshObjectsAsync();
            try
            {
                Silk.NET.Windowing.VideoMode mode = window.Monitor.VideoMode;
                if (mode.Resolution.HasValue && window.Size.X == mode.Resolution.Value.X && window.Size.Y == mode.Resolution.Value.Y)
                {
                    window.WindowState = Silk.NET.Windowing.WindowState.Maximized;
                }
            }
            catch
            {
                // No monitor info (headless/odd driver): windowed size stands.
            }
        }

        private void OnClosing()
        {
            Interface.CurrentOptions.Save(Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options_ov.cfg"));
            Program.Renderer.VisibilityThreadShouldRun = false;
            Program.Renderer.DeInitialize();
            OnUnload(); // Silk has no separate Unload event; Closing is the last callback.
            if (Program.CurrentHost.MonoRuntime)
            {
                Environment.Exit(0);
            }
        }

        private void OnUnload()
        {
            formTrain.Instance?.CloseUI_Async();
        }
    }
}
