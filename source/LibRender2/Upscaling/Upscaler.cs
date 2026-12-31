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
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;
using System;
using System.IO;
using System.Reflection;
using System.Text;
using GLPixelFormat = Silk.NET.OpenGL.PixelFormat;

namespace LibRender2.Upscaling
{
		/// <summary>
		/// Spatial upscaler framework (AMD FSR 1.0 EASU+RCAS / Qualcomm SGSR v1).
		///
		/// Pipeline (when active):
		///   1. BeginScene(): the 3D world is rendered into a low-resolution framebuffer
		///      object (color texture RGBA8 + depth/stencil renderbuffer at scene size).
		///      If the selected MSAA level is nonzero, multisampled renderbuffers are
		///      used and resolved into the scene texture via glBlitFramebuffer.
		///   2. EndScene(): FSR 1.0 runs EASU into a full-resolution color texture and
		///      then RCAS from that texture to the default framebuffer. SGSR uses a
		///      single pass directly to the default framebuffer.
		///   3. HUD / overlays / menus are drawn afterwards at native resolution,
		///      never through the upscaler.
		///
		/// When the selected mode is Off, the class is fully dormant (no GL state
		/// changes, zero overhead); NativeMsaa handles the world pass instead.
		/// </summary>
		public class Upscaler : IDisposable
		{
				/// <summary>Holds a reference to the base renderer</summary>
				private readonly BaseRenderer renderer;

				// --- GL objects ---
				private int programHandle;
				private int rcasProgramHandle;
				private int sceneTexture;
				private int sceneFbo;
				private int sceneDepthRbo;
				private int easuTexture;
				private int easuFbo;
				private int msaaFbo;
				private int msaaColorRbo;
				private int msaaDepthRbo;

				// --- uniform locations (cached once per program) ---
				private int uSrcLoc;
				private int uEasuCon0Loc;
				private int uInputSizeLoc;
				private int uTexelStepLoc;
				private int uRcasSrcLoc;
				private int uRcasSharpnessLoc;
				private int uEdgeSharpnessLoc;

				// --- current configuration state ---
				private UpscalerMode configuredMode = UpscalerMode.Off;
				private int configuredSceneW;
				private int configuredSceneH;
				private int configuredWindowW;
				private int configuredWindowH;
				private bool configured;
				private bool configuredEasuNeeded;
				private int configuredSamples;

				/// <summary>Whether shader compilation or framebuffer creation failed at runtime; the upscaler disables itself</summary>
				public bool Failed { get; private set; }

				/// <summary>The currently selected upscaler mode</summary>
				public UpscalerMode Mode => renderer.currentOptions.UpscalerMode;

				/// <summary>Whether the upscaler will process the world this frame</summary>
				public bool Active => Mode != UpscalerMode.Off && !Failed;

				/// <summary>Width of the low-resolution scene render target</summary>
				public int SceneWidth => configuredSceneW;

				/// <summary>Height of the low-resolution scene render target</summary>
				public int SceneHeight => configuredSceneH;

				/// <summary>Whether rendering is currently taking place inside the low-resolution scene phase</summary>
				internal bool ScenePhaseActive { get; private set; }

				public Upscaler(BaseRenderer renderer)
				{
						this.renderer = renderer;
				}

				/// <summary>
				/// The internal render scale for the selected quality preset at the given window size,
				/// snapped to the vendor-recommended presets of the selected upscaler and clamped by
				/// the preset's minimum internal resolution.
				/// </summary>
				private double GetEffectiveScale(int windowWidth, int windowHeight)
				{
						UpscalerQuality quality = UpscalerPresets.SnapToMode(Mode, renderer.currentOptions.UpscalerQuality);
						return UpscalerPresets.GetEffectiveRenderScale(quality, windowWidth, windowHeight);
				}

				/// <summary>
				/// Computes the low-resolution scene size for the given window size from the
				/// current options. Pure math - safe to call outside the render thread / without
				/// touching any GL objects.
				/// </summary>
				public void ComputeSceneSize(int windowWidth, int windowHeight, out int sceneWidth, out int sceneHeight)
				{
						double scale = GetEffectiveScale(windowWidth, windowHeight);
						sceneWidth = Math.Max(1, (int)Math.Round(windowWidth * scale));
						sceneHeight = Math.Max(1, (int)Math.Round(windowHeight * scale));
				}

				/// <summary>
				/// Binds the low-resolution scene framebuffer and switches the viewport.
				/// Call immediately before the world rendering (and before the scene clear).
				/// </summary>
				public void BeginScene()
				{
						int windowW = renderer.Screen.Width;
						int windowH = renderer.Screen.Height;

						// A minimized window can report zero; skip the offscreen pass
						// until it has a real size again instead of allocating invalid targets.
						if (windowW <= 0 || windowH <= 0)
						{
								ScenePhaseActive = false;
								return;
						}

						ComputeSceneSize(windowW, windowH, out int sceneW, out int sceneH);

						UpscalerMode mode = Mode;
						int samples = MsaaSamples.Current(renderer.currentOptions);
						bool easuNeeded = mode == UpscalerMode.Fsr1 && (sceneW < windowW || sceneH < windowH);

						bool reconfigure = !configured ||
								configuredMode != mode ||
								configuredEasuNeeded != easuNeeded ||
								configuredSamples != samples ||
								configuredSceneW != sceneW ||
								configuredSceneH != sceneH ||
								configuredWindowW != windowW ||
								configuredWindowH != windowH;

						if (reconfigure)
						{
								// Rebuild everything (cheap: happens only on setting changes / resizes)
								DisposeGlObjects();
								configuredMode = mode;
								configuredEasuNeeded = easuNeeded;
								configuredSamples = samples;
								configuredSceneW = sceneW;
								configuredSceneH = sceneH;
								configuredWindowW = windowW;
								configuredWindowH = windowH;
								configured = true;

								try
								{
										CreateProgram(mode);
										CreateSceneTargets(sceneW, sceneH, samples);
										Failed = false;
								}
								catch (Exception ex)
								{
										renderer.currentHost.AddMessage(MessageType.Error, false, "The upscaler failed to initialize and has been disabled: " + ex.Message);
										Failed = true;
										SilkGl.Context.GetError();
										DisposeGlObjects();
										return;
								}
						}

						ScenePhaseActive = true;

						if (samples > 1)
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
						}
						else
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						}

						SilkGl.Context.Viewport(0, 0, sceneW, sceneH);
				}

				/// <summary>
				/// Re-binds the low-resolution scene framebuffer after another subsystem
				/// (e.g. the cascaded shadow pass) has bound its own framebuffer and reset
				/// the binding to the default framebuffer. No-op outside the scene phase.
				/// </summary>
				internal void RebindTarget()
				{
						if (!ScenePhaseActive)
						{
								return;
						}

						if (configuredSamples > 1)
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
						}
						else
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						}

						SilkGl.Context.Viewport(0, 0, configuredSceneW, configuredSceneH);
				}

				/// <summary>
				/// Resolves and upscales the low-resolution scene to the default framebuffer,
				/// then restores the native viewport. Call after the world rendering, before
				/// any HUD / overlay / menu rendering.
				/// </summary>
				public void EndScene()
				{
						if (!ScenePhaseActive)
						{
								return;
						}

						ScenePhaseActive = false;

						int windowW = configuredWindowW;
						int windowH = configuredWindowH;

						// Resolve the MSAA scene into the single-sample scene texture.
						if (configuredSamples > 1)
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.ReadFramebuffer, msaaFbo);
								SilkGl.Context.BindFramebuffer(FramebufferTarget.DrawFramebuffer, sceneFbo);
								SilkGl.Context.BlitFramebuffer(0, 0, configuredSceneW, configuredSceneH, 0, 0, configuredSceneW, configuredSceneH,
										ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
						}

						// Save blend factors and set clean raster state for the fullscreen passes.
						BlendingFactor srcFactor = renderer.GetBlendSrcFactor();
						BlendingFactor dstFactor = renderer.GetBlendDestFactor();
						bool blendWasEnabled = renderer.IsBlendEnabled();

						SilkGl.Context.Disable(EnableCap.DepthTest);
						SilkGl.Context.DepthMask(false);
						SilkGl.Context.Disable(EnableCap.CullFace);
						SilkGl.Context.Disable(EnableCap.ScissorTest);
						SilkGl.Context.Disable(EnableCap.AlphaTest);
						SilkGl.Context.Disable(EnableCap.Blend);
						SilkGl.Context.ColorMask(true, true, true, true);

						// Program switching must go through the renderer's current shader tracking.
						// The active shader stays referenced (mirrors AbstractShader.Deactivate()):
						// it is only flagged inactive so the next Activate() call rebinds its
						// program. Nulling CurrentShader would crash the SetAlphaFunc() /
						// SetBlendFunc() callers in the overlay pass.
						if (renderer.CurrentShader != null)
						{
								renderer.CurrentShader.IsActive = false;
						}
						renderer.dummyVao.Bind();

						SilkGl.Context.ActiveTexture(TextureUnit.Texture0);

						if (configuredMode == UpscalerMode.Fsr1)
						{
								float scaleX = (float)(configuredSceneW / (double)windowW);
								float scaleY = (float)(configuredSceneH / (double)windowH);

								if (configuredEasuNeeded)
								{
										SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, easuFbo);
										SilkGl.Context.Viewport(0, 0, windowW, windowH);
										SilkGl.Context.UseProgram(programHandle);
										SilkGl.Context.BindTexture(TextureTarget.Texture2D, sceneTexture);
										SilkGl.Context.Uniform1(uSrcLoc, 0);
										SilkGl.Context.Uniform4(uEasuCon0Loc, scaleX, scaleY, 0.5f * scaleX - 0.5f, 0.5f * scaleY - 0.5f);
										SilkGl.Context.Uniform2(uTexelStepLoc, 1.0f / configuredSceneW, 1.0f / configuredSceneH);
										SilkGl.Context.DrawArrays(PrimitiveType.Triangles, 0, 3);
								}

								// RCAS consumes the full-resolution EASU output. At Native AA
								// the scene texture is already full resolution, so EASU is skipped.
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
								SilkGl.Context.Viewport(0, 0, windowW, windowH);
								SilkGl.Context.UseProgram(rcasProgramHandle);
								SilkGl.Context.BindTexture(TextureTarget.Texture2D, configuredEasuNeeded ? easuTexture : sceneTexture);
								double rcasSharpness = Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessFsr));
								SilkGl.Context.Uniform1(uRcasSrcLoc, 0);
								SilkGl.Context.Uniform1(uRcasSharpnessLoc, (float)rcasSharpness);
								SilkGl.Context.DrawArrays(PrimitiveType.Triangles, 0, 3);
						}
						else
						{
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
								SilkGl.Context.Viewport(0, 0, windowW, windowH);
								SilkGl.Context.UseProgram(programHandle);
								SilkGl.Context.BindTexture(TextureTarget.Texture2D, sceneTexture);

								// Qualcomm SGSR v1 (mobile + edge direction variant)
								double sharpness = Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessSgsr));
								SilkGl.Context.Uniform1(uSrcLoc, 0);
								SilkGl.Context.Uniform2(uInputSizeLoc, configuredSceneW, configuredSceneH);
								SilkGl.Context.Uniform2(uTexelStepLoc, 1.0f / configuredSceneW, 1.0f / configuredSceneH);
								SilkGl.Context.Uniform1(uEdgeSharpnessLoc, (float)(1.0 + sharpness));

								SilkGl.Context.DrawArrays(PrimitiveType.Triangles, 0, 3);
						}

						// Restore state for the native-resolution overlay pass.
						SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);
						SilkGl.Context.ActiveTexture(TextureUnit.Texture1);
						SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);
						SilkGl.Context.ActiveTexture(TextureUnit.Texture0);
						SilkGl.Context.UseProgram(0);
						renderer.LastBoundTexture = null;
						renderer.lastVAO = -1;

						if (blendWasEnabled)
						{
								SilkGl.Context.Enable(EnableCap.Blend);
								SilkGl.Context.BlendFunc(srcFactor, dstFactor);
						}
				}

				/// <summary>Compiles the shader program for the given mode. The GLSL sources
				/// live in assets/Shaders/*.vert / *.frag and are compiled into LibRender2
				/// as embedded resources (same mechanism as AbstractShader).</summary>
				private void CreateProgram(UpscalerMode mode)
				{
						string vertexSource = LoadShaderResource("fullscreen.vert");

						if (mode == UpscalerMode.Fsr1)
						{
								programHandle = LinkProgram(vertexSource, LoadShaderResource("fsr1_easu.frag"));
								rcasProgramHandle = LinkProgram(vertexSource, LoadShaderResource("fsr1_rcas.frag"));

								uSrcLoc = SilkGl.Context.GetUniformLocation(programHandle, "uSrc");
								uEasuCon0Loc = SilkGl.Context.GetUniformLocation(programHandle, "uEasuCon0");
								uTexelStepLoc = SilkGl.Context.GetUniformLocation(programHandle, "uTexelStep");
								uRcasSrcLoc = SilkGl.Context.GetUniformLocation(rcasProgramHandle, "uSrc");
								uRcasSharpnessLoc = SilkGl.Context.GetUniformLocation(rcasProgramHandle, "uSharpness");
								return;
						}

						string fragmentSource = LoadShaderResource("sgsr1.frag");

						programHandle = LinkProgram(vertexSource, fragmentSource);

						uSrcLoc = SilkGl.Context.GetUniformLocation(programHandle, "uSrc");
						uInputSizeLoc = SilkGl.Context.GetUniformLocation(programHandle, "uInputSize");
						uTexelStepLoc = SilkGl.Context.GetUniformLocation(programHandle, "uTexelStep");
						uEdgeSharpnessLoc = SilkGl.Context.GetUniformLocation(programHandle, "uEdgeSharpness");
				}

				private int LinkProgram(string vertexSource, string fragmentSource)
				{
						int handle = SilkGl.Context.CreateProgram();
						int vertexShader = CompileShader(ShaderType.VertexShader, vertexSource);
						int fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentSource);
						SilkGl.Context.AttachShader(handle, vertexShader);
						SilkGl.Context.AttachShader(handle, fragmentShader);
						SilkGl.Context.BindFragDataLocation(handle, 0, "fragColor");
						SilkGl.Context.LinkProgram(handle);
						SilkGl.Context.GetProgram(handle, ProgramPropertyARB.LinkStatus, out int success);
						SilkGl.Context.DeleteShader(vertexShader);
						SilkGl.Context.DeleteShader(fragmentShader);
						if (success == 0)
						{
								string infoLog = SilkGl.Context.GetProgramInfoLog(handle);
								SilkGl.Context.DeleteProgram(handle);
								throw new Exception("Shader link error: " + infoLog);
						}
						return handle;
				}


				/// <summary>Opens an embedded resource of the LibRender2 assembly</summary>
				private static Stream OpenShaderResource(string name)
				{
						Stream stream = typeof(Upscaler).Assembly.GetManifestResourceStream("LibRender2." + name);
						if (stream == null)
						{
								throw new Exception("Missing embedded resource: LibRender2." + name);
						}
						return stream;
				}

				/// <summary>Reads an embedded shader source file (UTF-8) into a string</summary>
				private static string LoadShaderResource(string name)
				{
						using (Stream stream = OpenShaderResource(name))
						{
								using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
								{
										return reader.ReadToEnd();
								}
						}
				}

				/// <summary>Compiles an individual shader object</summary>
				private int CompileShader(ShaderType type, string source)
				{
						int shader = SilkGl.Context.CreateShader(type);
						SilkGl.Context.ShaderSource(shader, source);
						SilkGl.Context.CompileShader(shader);
						SilkGl.Context.GetShader(shader, ShaderParameterName.CompileStatus, out int status);
						if (status == 0)
						{
								string infoLog = SilkGl.Context.GetShaderInfoLog(shader);
								SilkGl.Context.DeleteShader(shader);
								throw new Exception(type + " compile error: " + infoLog);
						}
						return shader;
				}

				/// <summary>Creates the low-resolution scene texture and framebuffers</summary>
				private void CreateSceneTargets(int width, int height, int samples)
				{
						SilkGl.Context.GenTextures(1, out sceneTexture);
						SilkGl.Context.BindTexture(TextureTarget.Texture2D, sceneTexture);
						SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, width, height, 0,
								GLPixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
						SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (float)TextureMinFilter.Linear);
						SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (float)TextureMagFilter.Linear);
						SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (float)TextureWrapMode.ClampToEdge);
						SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (float)TextureWrapMode.ClampToEdge);
						SilkGl.Context.TexParameter(TextureTarget.Texture2D, (TextureParameterName)GLEnum.TextureMaxLevel, 0);

						SilkGl.Context.GenFramebuffers(1, out sceneFbo);
						SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, sceneTexture, 0);
						SilkGl.Context.GenRenderbuffers(1, out sceneDepthRbo);
						SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, sceneDepthRbo);
						SilkGl.Context.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Depth24Stencil8, width, height);
						SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, sceneDepthRbo);

						if (SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
						{
								throw new Exception("Low-resolution scene framebuffer is incomplete: " + SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
						}

						if (samples > 1)
						{
								SilkGl.Context.GenFramebuffers(1, out msaaFbo);
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
								SilkGl.Context.GenRenderbuffers(1, out msaaColorRbo);
								SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, msaaColorRbo);
								SilkGl.Context.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, InternalFormat.Rgba8, width, height);
								SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, msaaColorRbo);
								SilkGl.Context.GenRenderbuffers(1, out msaaDepthRbo);
								SilkGl.Context.BindRenderbuffer(RenderbufferTarget.Renderbuffer, msaaDepthRbo);
								SilkGl.Context.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, InternalFormat.Depth24Stencil8, width, height);
								SilkGl.Context.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, msaaDepthRbo);

								if (SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
								{
										throw new Exception("MSAA scene framebuffer is incomplete: " + SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
								}
						}

						if (configuredMode == UpscalerMode.Fsr1 && configuredEasuNeeded)
						{
								SilkGl.Context.GenTextures(1, out easuTexture);
								SilkGl.Context.BindTexture(TextureTarget.Texture2D, easuTexture);
								SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, configuredWindowW, configuredWindowH, 0,
										GLPixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
								SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (float)TextureMinFilter.Nearest);
								SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (float)TextureMagFilter.Nearest);
								SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (float)TextureWrapMode.ClampToEdge);
								SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (float)TextureWrapMode.ClampToEdge);
								SilkGl.Context.TexParameter(TextureTarget.Texture2D, (TextureParameterName)GLEnum.TextureMaxLevel, 0);

								SilkGl.Context.GenFramebuffers(1, out easuFbo);
								SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, easuFbo);
								SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, easuTexture, 0);
								if (SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
								{
										throw new Exception("EASU framebuffer is incomplete: " + SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
								}
						}

						SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
				}

				/// <summary>Deletes all GL objects owned by this upscaler</summary>
				private void DisposeGlObjects()
				{
						if (programHandle != 0)
						{
								SilkGl.Context.DeleteProgram(programHandle);
								programHandle = 0;
						}
						if (rcasProgramHandle != 0)
						{
								SilkGl.Context.DeleteProgram(rcasProgramHandle);
								rcasProgramHandle = 0;
						}
						if (sceneFbo != 0)
						{
								SilkGl.Context.DeleteFramebuffer(sceneFbo);
								sceneFbo = 0;
						}
						if (sceneDepthRbo != 0)
						{
								SilkGl.Context.DeleteRenderbuffer(sceneDepthRbo);
								sceneDepthRbo = 0;
						}
						if (msaaFbo != 0)
						{
								SilkGl.Context.DeleteFramebuffer(msaaFbo);
								msaaFbo = 0;
						}
						if (msaaColorRbo != 0)
						{
								SilkGl.Context.DeleteRenderbuffer(msaaColorRbo);
								msaaColorRbo = 0;
						}
						if (msaaDepthRbo != 0)
						{
								SilkGl.Context.DeleteRenderbuffer(msaaDepthRbo);
								msaaDepthRbo = 0;
						}
						if (easuFbo != 0)
						{
								SilkGl.Context.DeleteFramebuffer(easuFbo);
								easuFbo = 0;
						}
						if (sceneTexture != 0)
						{
								SilkGl.Context.DeleteTexture(sceneTexture);
								sceneTexture = 0;
						}
						if (easuTexture != 0)
						{
								SilkGl.Context.DeleteTexture(easuTexture);
								easuTexture = 0;
						}
				}

				/// <summary>Releases all GL resources</summary>
				public void Dispose()
				{
						DisposeGlObjects();
						ScenePhaseActive = false;
						GC.SuppressFinalize(this);
				}
		}
}
