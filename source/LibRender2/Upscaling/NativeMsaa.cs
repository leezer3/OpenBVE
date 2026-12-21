//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2025, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
//ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenTK.Graphics.OpenGL;
using System;

namespace LibRender2.Upscaling
{
	/// <summary>
	/// Multisampled offscreen scene target used when no spatial upscaler is active.
	/// The window context is created with 0 samples, so MSAA comes from this
	/// framebuffer and can be changed at runtime without recreating the context.
	/// </summary>
	public sealed class NativeMsaa : IDisposable
	{
		private readonly BaseRenderer renderer;

		private int fbo;
		private int colorRbo;
		private int depthRbo;
		private int configuredWidth;
		private int configuredHeight;
		private int configuredSamples;
		private bool configured;
		private bool failed;

		/// <summary>Whether the current frame is rendering into the multisampled target</summary>
		public bool ScenePhaseActive { get; private set; }

		public NativeMsaa(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>
		/// Returns the current MSAA option clamped to what the driver supports.
		/// The option can change from the options dialog or the in-game menu.
		/// </summary>
		private int GetSamples()
		{
			int requested = MsaaLevels.Snap(renderer.currentOptions.AntiAliasingLevel);
			if (requested <= 1)
			{
				return 0;
			}

			try
			{
				int maximum = GL.GetInteger(GetPName.MaxSamples);
				if (maximum > 0)
				{
					requested = Math.Min(requested, maximum);
				}
			}
			catch
			{
				// Assume the requested count is valid when the query is unavailable
			}

			return requested;
		}

		/// <summary>
		/// Binds the multisampled scene target for the world pass. Call before the scene clear.
		/// </summary>
		public void BeginScene()
		{
			int width = renderer.Screen.Width;
			int height = renderer.Screen.Height;
			int samples = GetSamples();

			// A minimized window can report zero; skip the offscreen pass until
			// it has a real size again instead of allocating an invalid FBO.
			if (width <= 0 || height <= 0 || samples <= 1)
			{
				ScenePhaseActive = false;
				return;
			}

			// Do not spam the log if this configuration failed before; a different
			// option or window size is allowed to retry.
			if (failed && configuredSamples == samples && configuredWidth == width && configuredHeight == height)
			{
				ScenePhaseActive = false;
				return;
			}

			if (!configured || configuredSamples != samples || configuredWidth != width || configuredHeight != height)
			{
				DisposeGlObjects();
				configuredSamples = samples;
				configuredWidth = width;
				configuredHeight = height;
				configured = true;

				try
				{
					CreateTargets(width, height, samples);
					failed = false;
				}
				catch (Exception ex)
				{
					renderer.currentHost.AddMessage(MessageType.Error, false, "Native MSAA could not be initialized and has been disabled: " + ex.Message);
					failed = true;
					DisposeGlObjects();
					ScenePhaseActive = false;
					return;
				}
			}

			GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			GL.Viewport(0, 0, width, height);
			ScenePhaseActive = true;
		}

		/// <summary>
		/// Re-binds the multisampled target after the shadow pass resets the framebuffer binding.
		/// </summary>
		internal void RebindTarget()
		{
			if (!ScenePhaseActive)
			{
				return;
			}

			GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			GL.Viewport(0, 0, configuredWidth, configuredHeight);
		}

		/// <summary>
		/// Resolves the multisampled scene into the default framebuffer, then restores
		/// the native viewport before HUD / overlay rendering.
		/// </summary>
		public void EndScene()
		{
			if (!ScenePhaseActive)
			{
				return;
			}

			ScenePhaseActive = false;

			GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, fbo);
			GL.BindFramebuffer(FramebufferTarget.DrawFramebuffer, 0);
			GL.BlitFramebuffer(0, 0, configuredWidth, configuredHeight, 0, 0, configuredWidth, configuredHeight,
					ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			GL.Viewport(0, 0, configuredWidth, configuredHeight);
		}

		private void CreateTargets(int width, int height, int samples)
		{
			GL.GenFramebuffers(1, out fbo);
			GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);

			GL.GenRenderbuffers(1, out colorRbo);
			GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, colorRbo);
			GL.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, RenderbufferStorage.Rgba8, width, height);
			GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, colorRbo);

			GL.GenRenderbuffers(1, out depthRbo);
			GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depthRbo);
			GL.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, RenderbufferStorage.Depth24Stencil8, width, height);
			GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, depthRbo);

			if (GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != FramebufferErrorCode.FramebufferComplete)
			{
				throw new Exception("MSAA scene framebuffer is incomplete: " + GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
			}

			GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
		}

		private void DisposeGlObjects()
		{
			if (fbo != 0)
			{
				GL.DeleteFramebuffer(fbo);
				fbo = 0;
			}
			if (colorRbo != 0)
			{
				GL.DeleteRenderbuffer(colorRbo);
				colorRbo = 0;
			}
			if (depthRbo != 0)
			{
				GL.DeleteRenderbuffer(depthRbo);
				depthRbo = 0;
			}
			configured = false;
		}

		public void Dispose()
		{
			DisposeGlObjects();
		}
	}
}
