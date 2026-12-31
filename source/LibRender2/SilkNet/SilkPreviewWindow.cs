using System;
using System.Threading;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace LibRender2.SilkNet
{
	/// <summary>Kinds of input forwarded by <see cref="SilkPreviewWindow"/>.</summary>
	public enum PreviewInputKind
	{
		MouseDown,
		MouseMove,
		MouseUp,
		KeyDown
	}

	/// <summary>Keys the preview window reports (only what preview hosts need).</summary>
	public enum PreviewKey
	{
		None,
		Left,
		Right,
		Up,
		Down
	}

	/// <summary>One input event from a preview window, in window coordinates
	/// (origin top-left, Y down — same convention as WinForms mouse events).</summary>
	public struct PreviewInput
	{
		public PreviewInputKind Kind;
		public int X;
		public int Y;
		public bool LeftButton;
		public bool MiddleButton;
		public bool RightButton;
		public bool Shift;
		public bool Control;
		public bool Alt;
		public PreviewKey Key;
	}

	/// <summary>
	/// A separate Silk.NET (GLFW) OpenGL preview window on its own STA thread,
	/// for hosts that cannot embed a GL control (TrainEditor2's WinForms form
	/// previously hosted an OpenTK GLControl for the motor graph). The window
	/// owns the current frame's GL context: it binds <see cref="SilkGl"/> over
	/// its context on its thread, runs the init callback once, then loops
	/// draw-callback + explicit swap. Input callbacks fire on the preview
	/// thread — hosts must marshal mutations back to their UI thread.
	/// </summary>
	public sealed class SilkPreviewWindow : IDisposable
	{
		private readonly string title;
		private readonly int width;
		private readonly int height;
		private readonly Action init;
		private readonly Action<int, int> draw;
		private readonly Action<PreviewInput> input;
		private Thread thread;
		private volatile bool disposeRequested;
		private volatile bool running;

		public SilkPreviewWindow(string title, int width, int height, Action init, Action<int, int> draw, Action<PreviewInput> input)
		{
			this.title = title;
			this.width = width;
			this.height = height;
			this.init = init;
			this.draw = draw;
			this.input = input;
		}

		/// <summary>True while the window thread is alive.</summary>
		public bool IsRunning => running;

		/// <summary>Starts the window thread (no-op if already running).</summary>
		public void Show()
		{
			if (running)
			{
				return;
			}
			disposeRequested = false;
			thread = new Thread(StartLoop);
			// SetApartmentState is Windows-only (throws elsewhere); the preview
			// loop does not need STA off Windows.
			try
			{
				thread.SetApartmentState(ApartmentState.STA);
			}
			catch (PlatformNotSupportedException)
			{
			}
			thread.IsBackground = true;
			thread.Name = "SilkPreviewWindow";
			thread.Start();
		}

		/// <summary>Requests close from any thread and waits briefly for the loop to exit.</summary>
		public void Dispose()
		{
			disposeRequested = true;
			Thread t = thread;
			if (t != null && t.IsAlive && Thread.CurrentThread != t)
			{
				t.Join(2000);
			}
			thread = null;
		}

		/// <summary>Thread entry: a preview must never crash the host process
		/// (missing-method/JIT failures on the thread are caught and logged here).</summary>
		private void StartLoop()
		{
			try
			{
				RunLoop();
			}
			catch (Exception ex)
			{
				running = false;
				try
				{
					System.Text.StringBuilder loaded = new System.Text.StringBuilder();
					try
					{
						foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
						{
							Type im = asm.GetType("Silk.NET.Input.IMouse");
							if (im != null)
							{
								loaded.Append("[IMouse in ").Append(asm.Location).Append(" events:");
								foreach (System.Reflection.EventInfo ev in im.GetEvents())
								{
									loaded.Append(' ').Append(ev.Name).Append('=').Append(ev.EventHandlerType.FullName).Append(';');
								}
								loaded.Append("] ");
								System.Reflection.PropertyInfo pp = im.GetProperty("Position");
								loaded.Append("[Position prop: ").Append(pp == null ? "null" : pp.PropertyType.FullName + " from " + pp.PropertyType.Assembly.GetName().Name + " " + pp.PropertyType.Assembly.GetName().Version).Append("] ");
							}
						}
					}
					catch { }
					foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
					{
						string n = asm.GetName().Name;
						if (n.StartsWith("Silk") || n.StartsWith("System.Numerics") || n.StartsWith("System.Memory"))
						{
							loaded.Append(n).Append(' ').Append(asm.GetName().Version).Append(" @ ").Append(asm.Location).Append(" | ");
						}
					}
					System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "silkpreview.log"),
						DateTime.Now.ToString("o") + " preview loop failed: " + ex + Environment.NewLine + "loaded: " + loaded + Environment.NewLine);
				}
				catch { }
			}
		}

		private void RunLoop()
		{
			running = true;
			IWindow window = null;
			try
			{
				Window.PrioritizeGlfw();
				WindowOptions options = WindowOptions.Default;
				options.Title = title;
				options.Size = new Vector2D<int>(width, height);
				options.IsVisible = true;
				options.ShouldSwapAutomatically = false;
				options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3));
				window = Window.Create(options);
				window.Initialize();
				SilkGl.BindToWindow(window);
				try { init?.Invoke(); } catch { }
				IInputContext inputContext = window.CreateInput();
				IMouse mouse = inputContext.Mice.Count > 0 ? inputContext.Mice[0] : null;
				IKeyboard keyboard = inputContext.Keyboards.Count > 0 ? inputContext.Keyboards[0] : null;
				// Input is polled per frame (edge-detected in PollInput) rather than via
				// IMouse/IKeyboard events: event-accessor tokens in this method failed
				// JIT resolution in the net48 TrainEditor2 host (MissingMethodException
				// on add_MouseMove) even though the loaded assemblies expose the events.
				float lastPosX, lastPosY;
				TryGetMousePosition(mouse, out lastPosX, out lastPosY);
				bool lastLeft = false, lastMiddle = false, lastRight = false;
				bool lastKeyLeft = false, lastKeyRight = false, lastKeyUp = false, lastKeyDown = false;
				while (!window.IsClosing && !disposeRequested)
				{
					PollInput(mouse, keyboard, ref lastPosX, ref lastPosY, ref lastLeft, ref lastMiddle, ref lastRight, ref lastKeyLeft, ref lastKeyRight, ref lastKeyUp, ref lastKeyDown);
					window.DoEvents();
					Vector2D<int> size = window.Size;
					if (size.X > 0 && size.Y > 0)
					{
						try { draw?.Invoke(size.X, size.Y); } catch { }
						window.SwapBuffers();
					}
					Thread.Sleep(16);
				}
			}
			catch
			{
				// Window creation/loop failures must not crash the host process:
				// the preview is best-effort. (Draw failures are swallowed above too.)
			}
			finally
			{
				running = false;
				try { window?.Dispose(); } catch { }
				// The bound context is gone; pin SilkGl unavailable until a host rebinds.
				SilkGl.MarkUnavailable("preview window closed");
			}
		}


		private static System.Reflection.PropertyInfo mousePositionProperty;

		/// <summary>Reads IMouse.Position (X/Y) reflectively. Direct access fails JIT
		/// resolution under net48: the compiler unifies System.Numerics.Vector2 to the
		/// framework System.Numerics (4.0.0.0) while Silk's netstandard asset returns
		/// the Vectors-package Vector2 (4.1.3.0) — same type name, different identity.
		/// Reflection sidesteps the token mismatch on both TFMs (Numerics.Vector2
		/// fields on net48, Vector2D&lt;float&gt; properties on net10).</summary>
		private static bool TryGetMousePosition(IMouse mouse, out float x, out float y)
		{
			x = 0.0f;
			y = 0.0f;
			if (mouse == null)
			{
				return false;
			}
			try
			{
				if (mousePositionProperty == null)
				{
					mousePositionProperty = mouse.GetType().GetProperty("Position") ?? typeof(IMouse).GetProperty("Position");
				}
				if (mousePositionProperty == null)
				{
					return false;
				}
				object pos = mousePositionProperty.GetValue(mouse, null);
				if (pos == null)
				{
					return false;
				}
				Type posType = pos.GetType();
				System.Reflection.FieldInfo fx = posType.GetField("X");
				System.Reflection.FieldInfo fy = posType.GetField("Y");
				if (fx != null && fy != null)
				{
					x = Convert.ToSingle(fx.GetValue(pos));
					y = Convert.ToSingle(fy.GetValue(pos));
					return true;
				}
				System.Reflection.PropertyInfo px = posType.GetProperty("X");
				System.Reflection.PropertyInfo py = posType.GetProperty("Y");
				if (px != null && py != null)
				{
					x = Convert.ToSingle(px.GetValue(pos, null));
					y = Convert.ToSingle(py.GetValue(pos, null));
					return true;
				}
			}
			catch { }
			return false;
		}

		private void PollInput(IMouse mouse, IKeyboard keyboard, ref float lastPosX, ref float lastPosY, ref bool lastLeft, ref bool lastMiddle, ref bool lastRight, ref bool lastKeyLeft, ref bool lastKeyRight, ref bool lastKeyUp, ref bool lastKeyDown)
		{
			bool shift = keyboard != null && (keyboard.IsKeyPressed(Key.ShiftLeft) || keyboard.IsKeyPressed(Key.ShiftRight));
			bool control = keyboard != null && (keyboard.IsKeyPressed(Key.ControlLeft) || keyboard.IsKeyPressed(Key.ControlRight));
			bool alt = keyboard != null && (keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight));
			if (mouse != null)
			{
				bool left = mouse.IsButtonPressed(MouseButton.Left);
				bool middle = mouse.IsButtonPressed(MouseButton.Middle);
				bool right = mouse.IsButtonPressed(MouseButton.Right);
				float posX, posY;
				TryGetMousePosition(mouse, out posX, out posY);
				if (left != lastLeft)
				{
					Emit(new PreviewInput { Kind = left ? PreviewInputKind.MouseDown : PreviewInputKind.MouseUp, X = (int)posX, Y = (int)posY, LeftButton = left && lastLeft == false, MiddleButton = false, RightButton = false, Shift = shift, Control = control, Alt = alt });
					lastLeft = left;
				}
				if (middle != lastMiddle)
				{
					Emit(new PreviewInput { Kind = middle ? PreviewInputKind.MouseDown : PreviewInputKind.MouseUp, X = (int)posX, Y = (int)posY, LeftButton = false, MiddleButton = middle && lastMiddle == false, RightButton = false, Shift = shift, Control = control, Alt = alt });
					lastMiddle = middle;
				}
				if (right != lastRight)
				{
					Emit(new PreviewInput { Kind = right ? PreviewInputKind.MouseDown : PreviewInputKind.MouseUp, X = (int)posX, Y = (int)posY, LeftButton = false, MiddleButton = false, RightButton = right && lastRight == false, Shift = shift, Control = control, Alt = alt });
					lastRight = right;
				}
				if (posX != lastPosX || posY != lastPosY)
				{
					Emit(new PreviewInput { Kind = PreviewInputKind.MouseMove, X = (int)posX, Y = (int)posY, LeftButton = left, MiddleButton = middle, RightButton = right, Shift = shift, Control = control, Alt = alt });
					lastPosX = posX;
					lastPosY = posY;
				}
			}
			if (keyboard != null)
			{
				PollKey(keyboard.IsKeyPressed(Key.Left), ref lastKeyLeft, PreviewKey.Left, shift, control, alt);
				PollKey(keyboard.IsKeyPressed(Key.Right), ref lastKeyRight, PreviewKey.Right, shift, control, alt);
				PollKey(keyboard.IsKeyPressed(Key.Up), ref lastKeyUp, PreviewKey.Up, shift, control, alt);
				PollKey(keyboard.IsKeyPressed(Key.Down), ref lastKeyDown, PreviewKey.Down, shift, control, alt);
			}
		}

		private void PollKey(bool pressed, ref bool last, PreviewKey key, bool shift, bool control, bool alt)
		{
			// Edge-triggered only (no key auto-repeat, unlike WinForms KeyDown).
			if (pressed && !last)
			{
				Emit(new PreviewInput { Kind = PreviewInputKind.KeyDown, Shift = shift, Control = control, Alt = alt, Key = key });
			}
			last = pressed;
		}

		private void EmitMouse(PreviewInputKind kind, IMouse mouse, MouseButton button)
		{
			Emit(new PreviewInput
			{
				Kind = kind,
				X = (int)mouse.Position.X,
				Y = (int)mouse.Position.Y,
				LeftButton = button == MouseButton.Left,
				MiddleButton = button == MouseButton.Middle,
				RightButton = button == MouseButton.Right
			});
		}

		private void Emit(PreviewInput value)
		{
			try { input?.Invoke(value); } catch { }
		}
	}
}
