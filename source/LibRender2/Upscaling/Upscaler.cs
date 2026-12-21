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
using OpenTK;
using OpenTK.Graphics.OpenGL;
using System;
using System.IO;
using System.Reflection;
using System.Text;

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
		/// changes, zero overhead) and the world renders straight to the window as before.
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

				/// <summary>Whether the upscaler was initialized successfully for the current context</summary>
				public bool Available { get; private set; }
				/// <summary>Whether shader compilation or framebuffer creation failed at runtime; the upscaler disables itself</summary>
				public bool Failed { get; private set; }

				/// <summary>The currently selected upscaler mode</summary>
				public UpscalerMode Mode => renderer.currentOptions.UpscalerMode;

				/// <summary>Whether the upscaler will process the world this frame</summary>
				public bool Active => Mode != UpscalerMode.Off && Available && !Failed;

				/// <summary>Width of the low-resolution scene render target</summary>
				public int SceneWidth => configuredSceneW;

				/// <summary>Height of the low-resolution scene render target</summary>
				public int SceneHeight => configuredSceneH;

				/// <summary>Whether rendering is currently taking place inside the low-resolution scene phase</summary>
				internal bool ScenePhaseActive { get; private set; }

				/// <summary>
				/// Returns the sample count for the multisampled scene target. The window context
				/// cannot be recreated from the options dialog / in-game menu, so querying the
				/// default framebuffer would leave the upscaler stuck at the sample count chosen
				/// at startup. The scene framebuffer is ours, so it can follow the current option
				/// live, clamped to what the driver actually supports.
				/// </summary>
				private int GetMsaaSamples()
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

				public Upscaler(BaseRenderer renderer)
				{
						this.renderer = renderer;
						Available = true;
				}

				/// <summary>
				/// The internal render scale for the selected quality preset, snapped to the
				/// vendor-recommended presets of the selected upscaler.
				/// </summary>
				private double GetEffectiveScale()
				{
						UpscalerQuality quality = UpscalerPresets.SnapToMode(Mode, renderer.currentOptions.UpscalerQuality);
						return UpscalerPresets.GetRenderScale(quality);
				}

				/// <summary>
				/// Computes the low-resolution scene size for the given window size from the
				/// current options. Pure math - safe to call outside the render thread / without
				/// touching any GL objects.
				/// </summary>
				public void ComputeSceneSize(int windowWidth, int windowHeight, out int sceneWidth, out int sceneHeight)
				{
						double scale = GetEffectiveScale();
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
						int samples = GetMsaaSamples();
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
										GL.GetError();
										DisposeGlObjects();
										return;
								}
						}

						ScenePhaseActive = true;

						if (samples > 1)
						{
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
						}
						else
						{
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						}

						GL.Viewport(0, 0, sceneW, sceneH);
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
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
						}
						else
						{
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						}

						GL.Viewport(0, 0, configuredSceneW, configuredSceneH);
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
								GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, msaaFbo);
								GL.BindFramebuffer(FramebufferTarget.DrawFramebuffer, sceneFbo);
								GL.BlitFramebuffer(0, 0, configuredSceneW, configuredSceneH, 0, 0, configuredSceneW, configuredSceneH,
										ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
						}

						// Save blend factors and set clean raster state for the fullscreen passes.
						BlendingFactor srcFactor = renderer.GetBlendSrcFactor();
						BlendingFactor dstFactor = renderer.GetBlendDestFactor();
						bool blendWasEnabled = renderer.IsBlendEnabled();

						GL.Disable(EnableCap.DepthTest);
						GL.DepthMask(false);
						GL.Disable(EnableCap.CullFace);
						GL.Disable(EnableCap.ScissorTest);
						GL.Disable(EnableCap.AlphaTest);
						GL.Disable(EnableCap.Blend);
						GL.ColorMask(true, true, true, true);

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

						GL.ActiveTexture(TextureUnit.Texture0);

						if (configuredMode == UpscalerMode.Fsr1)
						{
								float scaleX = (float)(configuredSceneW / (double)windowW);
								float scaleY = (float)(configuredSceneH / (double)windowH);

								if (configuredEasuNeeded)
								{
										GL.BindFramebuffer(FramebufferTarget.Framebuffer, easuFbo);
										GL.Viewport(0, 0, windowW, windowH);
										GL.UseProgram(programHandle);
										GL.BindTexture(TextureTarget.Texture2D, sceneTexture);
										GL.Uniform1(uSrcLoc, 0);
										GL.Uniform4(uEasuCon0Loc, new Vector4(scaleX, scaleY, 0.5f * scaleX - 0.5f, 0.5f * scaleY - 0.5f));
										GL.Uniform2(uTexelStepLoc, new Vector2(1.0f / configuredSceneW, 1.0f / configuredSceneH));
										GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
								}

								// RCAS consumes the full-resolution EASU output. At Native AA
								// the scene texture is already full resolution, so EASU is skipped.
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
								GL.Viewport(0, 0, windowW, windowH);
								GL.UseProgram(rcasProgramHandle);
								GL.BindTexture(TextureTarget.Texture2D, configuredEasuNeeded ? easuTexture : sceneTexture);
								double rcasSharpness = Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessFsr));
								GL.Uniform1(uRcasSrcLoc, 0);
								GL.Uniform1(uRcasSharpnessLoc, (float)rcasSharpness);
								GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
						}
						else
						{
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
								GL.Viewport(0, 0, windowW, windowH);
								GL.UseProgram(programHandle);
								GL.BindTexture(TextureTarget.Texture2D, sceneTexture);

								// Qualcomm SGSR v1 (mobile + edge direction variant)
								double sharpness = Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessSgsr));
								GL.Uniform1(uSrcLoc, 0);
								GL.Uniform2(uInputSizeLoc, new Vector2(configuredSceneW, configuredSceneH));
								GL.Uniform2(uTexelStepLoc, new Vector2(1.0f / configuredSceneW, 1.0f / configuredSceneH));
								GL.Uniform1(uEdgeSharpnessLoc, (float)(1.0 + sharpness));

								GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
						}

						// Restore state for the native-resolution overlay pass.
						GL.BindTexture(TextureTarget.Texture2D, 0);
						GL.ActiveTexture(TextureUnit.Texture1);
						GL.BindTexture(TextureTarget.Texture2D, 0);
						GL.ActiveTexture(TextureUnit.Texture0);
						GL.UseProgram(0);
						renderer.LastBoundTexture = null;
						renderer.lastVAO = -1;

						if (blendWasEnabled)
						{
								GL.Enable(EnableCap.Blend);
								GL.BlendFunc(srcFactor, dstFactor);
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

								uSrcLoc = GL.GetUniformLocation(programHandle, "uSrc");
								uEasuCon0Loc = GL.GetUniformLocation(programHandle, "uEasuCon0");
								uTexelStepLoc = GL.GetUniformLocation(programHandle, "uTexelStep");
								uRcasSrcLoc = GL.GetUniformLocation(rcasProgramHandle, "uSrc");
								uRcasSharpnessLoc = GL.GetUniformLocation(rcasProgramHandle, "uSharpness");
								return;
						}

						string fragmentSource = LoadShaderResource("sgsr1.frag");

						programHandle = LinkProgram(vertexSource, fragmentSource);

						uSrcLoc = GL.GetUniformLocation(programHandle, "uSrc");
						uInputSizeLoc = GL.GetUniformLocation(programHandle, "uInputSize");
						uTexelStepLoc = GL.GetUniformLocation(programHandle, "uTexelStep");
						uEdgeSharpnessLoc = GL.GetUniformLocation(programHandle, "uEdgeSharpness");
				}

				private int LinkProgram(string vertexSource, string fragmentSource)
				{
						int handle = GL.CreateProgram();
						int vertexShader = CompileShader(ShaderType.VertexShader, vertexSource);
						int fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentSource);
						GL.AttachShader(handle, vertexShader);
						GL.AttachShader(handle, fragmentShader);
						GL.BindFragDataLocation(handle, 0, "fragColor");
						GL.LinkProgram(handle);
						GL.GetProgram(handle, GetProgramParameterName.LinkStatus, out int success);
						GL.DeleteShader(vertexShader);
						GL.DeleteShader(fragmentShader);
						if (success == 0)
						{
								string infoLog = GL.GetProgramInfoLog(handle);
								GL.DeleteProgram(handle);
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
						int shader = GL.CreateShader(type);
						GL.ShaderSource(shader, source);
						GL.CompileShader(shader);
						GL.GetShader(shader, ShaderParameter.CompileStatus, out int status);
						if (status == 0)
						{
								string infoLog = GL.GetShaderInfoLog(shader);
								GL.DeleteShader(shader);
								throw new Exception(type + " compile error: " + infoLog);
						}
						return shader;
				}

				/// <summary>Creates the low-resolution scene texture and framebuffers</summary>
				private void CreateSceneTargets(int width, int height, int samples)
				{
						GL.GenTextures(1, out sceneTexture);
						GL.BindTexture(TextureTarget.Texture2D, sceneTexture);
						GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, width, height, 0,
								OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
						GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
						GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
						GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
						GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
						GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, 0);

						GL.GenFramebuffers(1, out sceneFbo);
						GL.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
						GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, sceneTexture, 0);
						GL.GenRenderbuffers(1, out sceneDepthRbo);
						GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, sceneDepthRbo);
						GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Depth24Stencil8, width, height);
						GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, sceneDepthRbo);

						if (GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != FramebufferErrorCode.FramebufferComplete)
						{
								throw new Exception("Low-resolution scene framebuffer is incomplete: " + GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
						}

						if (samples > 1)
						{
								GL.GenFramebuffers(1, out msaaFbo);
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, msaaFbo);
								GL.GenRenderbuffers(1, out msaaColorRbo);
								GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, msaaColorRbo);
								GL.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, RenderbufferStorage.Rgba8, width, height);
								GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, msaaColorRbo);
								GL.GenRenderbuffers(1, out msaaDepthRbo);
								GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, msaaDepthRbo);
								GL.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples, RenderbufferStorage.Depth24Stencil8, width, height);
								GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, msaaDepthRbo);

								if (GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != FramebufferErrorCode.FramebufferComplete)
								{
										throw new Exception("MSAA scene framebuffer is incomplete: " + GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
								}
						}

						if (configuredMode == UpscalerMode.Fsr1 && configuredEasuNeeded)
						{
								GL.GenTextures(1, out easuTexture);
								GL.BindTexture(TextureTarget.Texture2D, easuTexture);
								GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, configuredWindowW, configuredWindowH, 0,
										OpenTK.Graphics.OpenGL.PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
								GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
								GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
								GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
								GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
								GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, 0);

								GL.GenFramebuffers(1, out easuFbo);
								GL.BindFramebuffer(FramebufferTarget.Framebuffer, easuFbo);
								GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, easuTexture, 0);
								if (GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != FramebufferErrorCode.FramebufferComplete)
								{
										throw new Exception("EASU framebuffer is incomplete: " + GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
								}
						}

						GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
				}

				/// <summary>Deletes all GL objects owned by this upscaler</summary>
				private void DisposeGlObjects()
				{
						if (programHandle != 0)
						{
								GL.DeleteProgram(programHandle);
								programHandle = 0;
						}
						if (rcasProgramHandle != 0)
						{
								GL.DeleteProgram(rcasProgramHandle);
								rcasProgramHandle = 0;
						}
						if (sceneFbo != 0)
						{
								GL.DeleteFramebuffer(sceneFbo);
								sceneFbo = 0;
						}
						if (sceneDepthRbo != 0)
						{
								GL.DeleteRenderbuffer(sceneDepthRbo);
								sceneDepthRbo = 0;
						}
						if (msaaFbo != 0)
						{
								GL.DeleteFramebuffer(msaaFbo);
								msaaFbo = 0;
						}
						if (msaaColorRbo != 0)
						{
								GL.DeleteRenderbuffer(msaaColorRbo);
								msaaColorRbo = 0;
						}
						if (msaaDepthRbo != 0)
						{
								GL.DeleteRenderbuffer(msaaDepthRbo);
								msaaDepthRbo = 0;
						}
						if (easuFbo != 0)
						{
								GL.DeleteFramebuffer(easuFbo);
								easuFbo = 0;
						}
						if (sceneTexture != 0)
						{
								GL.DeleteTexture(sceneTexture);
								sceneTexture = 0;
						}
						if (easuTexture != 0)
						{
								GL.DeleteTexture(easuTexture);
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
