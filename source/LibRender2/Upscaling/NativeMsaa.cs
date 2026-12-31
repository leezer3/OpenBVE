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

using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;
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
		private bool ScenePhaseActive { get; set; }

		public NativeMsaa(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>
		/// Binds the multisampled scene target for the world pass. Call before the scene clear.
		/// </summary>
		public void BeginScene()
		{
			int width = renderer.Screen.Width;
			int height = renderer.Screen.Height;
			int samples = MsaaSamples.Current(renderer.currentOptions);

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

			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			SilkGl.Context.Viewport(0, 0, width, height);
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

			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
			SilkGl.Context.Viewport(0, 0, configuredWidth, configuredHeight);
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

			SilkGl.Context.BindFramebuffer(FramebufferTarget.ReadFramebuffer, fbo);
			SilkGl.Context.BindFramebuffer(FramebufferTarget.DrawFramebuffer, 0);
			SilkGl.Context.BlitFramebuffer(0, 0, configuredWidth, configuredHeight, 0, 0, configuredWidth, configuredHeight,
					ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			SilkGl.Context.Viewport(0, 0, configuredWidth, configuredHeight);
		}

		private void CreateTargets(int width, int height, int samples)
		{
			SilkGl.Context.GenFramebuffers(1, out fbo);
			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);

			SilkGl.Context.GenRenderbuffers(1, out colorRbo);
			SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, colorRbo);
			SilkGl.Context.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, InternalFormat.Rgba8, width, height);
			SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, colorRbo);

			SilkGl.Context.GenRenderbuffers(1, out depthRbo);
			SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depthRbo);
			SilkGl.Context.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, InternalFormat.Depth24Stencil8, width, height);
			SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, depthRbo);

			if (SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
			{
				throw new Exception("MSAA scene framebuffer is incomplete: " + SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
			}

			SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
			SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
		}

		private void DisposeGlObjects()
		{
			if (fbo != 0)
			{
				SilkGl.Context.DeleteFramebuffer(fbo);
				fbo = 0;
			}
			if (colorRbo != 0)
			{
				SilkGl.Context.DeleteRenderbuffer(colorRbo);
				colorRbo = 0;
			}
			if (depthRbo != 0)
			{
				SilkGl.Context.DeleteRenderbuffer(depthRbo);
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
