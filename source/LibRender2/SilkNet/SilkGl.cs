using System;
using System.Threading;
using SilkGL = Silk.NET.OpenGL.GL;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Lazily creates Silk.NET OpenGL bindings over the host's GL context.
	/// Silk windowing hosts bind via <see cref="BindToWindow"/> (GLFW's loader over window.GLContext).
	/// The binding is refreshed when the current context or render thread changes.
	/// </summary>
	public static class SilkGl
	{
		private static Silk.NET.Core.Contexts.IGLContextSource boundSource;
		private static int boundThread;
		private static SilkGL context;
		private static string initError;
		private static string versionString;

		/// <summary>
		/// Binds the Silk.NET GL bindings over the given Silk windowing context
		/// (<c>window.GLContext</c>). Call once on the render thread after the window is initialized.
		/// </summary>
		public static void BindToWindow(Silk.NET.Core.Contexts.IGLContextSource source)
		{
			if (source == null)
			{
				return;
			}
			Invalidate();
			boundSource = source;
			boundThread = Thread.CurrentThread.ManagedThreadId;
			Ensure();
		}

		/// <summary>Marks the binding unavailable (e.g. after a Silk window closed or when no GL context exists).</summary>
		public static void MarkUnavailable(string reason)
		{
			boundSource = null;
			boundThread = -1;
			context = null;
			versionString = null;
			initError = reason ?? "GL context unavailable";
		}

		/// <summary>The core Silk.NET OpenGL binding, or null when no GL context is current.</summary>
		public static SilkGL Context
		{
			get
			{
				Ensure();
				return context;
			}
		}

		/// <summary>True when a Silk binding is available over the current GL context.</summary>
		public static bool Available
		{
			get
			{
				Ensure();
				return context != null;
			}
		}

		/// <summary>GL_VERSION read through Silk, or null when unavailable.</summary>
		public static string VersionString
		{
			get
			{
				Ensure();
				return versionString;
			}
		}

		/// <summary>Why binding failed, or null when it succeeded.</summary>
		public static string InitError
		{
			get
			{
				Ensure();
				return initError;
			}
		}

		/// <summary>Forces a rebind on the next access, e.g. after recreating a GL context.</summary>
		public static void Invalidate()
		{
			boundSource = null;
			boundThread = -1;
			context = null;
			initError = null;
			versionString = null;
		}

		private static void Ensure()
		{
			if (boundSource == null)
			{
				return;
			}
			if (context != null || initError != null)
			{
				return;
			}
			try
			{
				context = SilkGL.GetApi(boundSource);
				if (context == null)
				{
					initError = "Silk.NET.OpenGL.GL.GetApi returned null";
					return;
				}
				try
				{
					versionString = context.GetStringS(Silk.NET.OpenGL.StringName.Version);
				}
				catch
				{
					versionString = null;
				}
			}
			catch (Exception ex)
			{
				context = null;
				initError = ex.GetType().Name + ": " + ex.Message;
			}
		}
	}
}
