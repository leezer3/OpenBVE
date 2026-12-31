using System;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using Silk.NET.OpenGL;
using Shader = LibRender2.Shaders.Shader;

namespace LibRender2.MotionBlurs
{
	public class MotionBlur
	{
		private readonly BaseRenderer renderer;
		private readonly Shader blurShader;

		/// <summary>The pixel buffer used for rendering the motion blur</summary>
		/// <remarks>Must be static to avoid re-allocating the array memory every frame</remarks>
		private byte[] PixelBuffer;
		/// <summary>The OpenGL texture index from which the blurred image is rendered</summary>
		private int PixelBufferOpenGlTextureIndex;

		internal MotionBlur(BaseRenderer renderer)
		{
			this.renderer = renderer;
			try
			{
				blurShader = new Shader(renderer, "rectangle", "rectangle", true);
			}
			catch
			{
				blurShader = null;
			}
		}

		/// <summary>Initializes motion blur</summary>
		public void Initialize(MotionBlurMode mode)
		{
			if (mode == MotionBlurMode.None)
			{
				return;
			}
			renderer.LastBoundTexture = null;
			if (PixelBufferOpenGlTextureIndex != 0)
			{
				SilkGl.Context.DeleteTextures(1, new[] { PixelBufferOpenGlTextureIndex });
				PixelBufferOpenGlTextureIndex = 0;
			}

			// With the upscaler active, the history buffer lives at the scene resolution
			RenderDimensions(out int width, out int height);
			PixelBuffer = new byte[4 * width * height];
			int[] a = new int[1];

			SilkGl.Context.GenTextures(1, a);
			SilkGl.Context.BindTexture(TextureTarget.Texture2D, a[0]);
			SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMagFilter.Linear);
			SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgb, width, height, 0, PixelFormat.Rgb, PixelType.UnsignedByte, PixelBuffer);
			PixelBufferOpenGlTextureIndex = a[0];
			if (renderer.Screen.Minimized || renderer.Screen.Width <= 0 || renderer.Screen.Height <= 0)
			{
				return;
			}
			// Only copy the current framebuffer contents when the read buffer is at least as large
			// as the history texture (inside the low-res scene pass this is executed per frame instead)
			if (width <= renderer.Screen.Width && height <= renderer.Screen.Height)
			{
				SilkGl.Context.CopyTexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgb, 0, 0, width, height, 0);
			}
		}

		/// <summary>
		/// The pixel dimensions the motion blur history buffer must use:
		/// the low-resolution scene size when the upscaler is active,
		/// otherwise the native window size.
		/// </summary>
		private void RenderDimensions(out int width, out int height)
		{
			if (renderer.Upscaler != null && renderer.Upscaler.Active &&
			    renderer.Upscaler.SceneWidth > 0 && renderer.Upscaler.SceneHeight > 0)
			{
				width = renderer.Upscaler.SceneWidth;
				height = renderer.Upscaler.SceneHeight;
			}
			else
			{
				width = renderer.Screen.Width;
				height = renderer.Screen.Height;
			}
		}

		/// <summary>This function renderers full-screen motion blur if selected</summary>
		public void RenderFullscreen(MotionBlurMode mode, double frameRate, double speed)
		{
			if (renderer.Screen.Minimized || renderer.currentOptions.ForceForwardsCompatibleContext)
			{
				/*
		         * HACK:
		         * This breaks if minimized or using a forwards compatible context, even if we don't reset the W / H values
		         */
				return;
			}
			renderer.LastBoundTexture = null;

			// render
			if (PixelBufferOpenGlTextureIndex >= 0)
			{
				double strength;

				switch (mode)
				{
					case MotionBlurMode.Low: strength = 0.0025; break;
					case MotionBlurMode.Medium: strength = 0.0040; break;
					case MotionBlurMode.High: strength = 0.0064; break;
					default: strength = 0.0040; break;
				}

				double denominator = strength * frameRate * Math.Sqrt(speed);
				float factor;

				if (denominator > 0.001)
				{
					factor = (float)Math.Exp(-1.0 / denominator);
				}
				else
				{
					factor = 0.0f;
				}

				// initialize
				renderer.SetBlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

				// render
				if (blurShader != null)
				{
					Matrix4D.CreateOrthographicOffCenter(0.0f, renderer.Screen.Width, 0.0f, renderer.Screen.Height, -1.0f, 1.0f, out Matrix4D projection);
					blurShader.Activate();
					blurShader.SetCurrentProjectionMatrix(projection);
					blurShader.SetCurrentModelViewMatrix(Matrix4D.Identity);
					blurShader.SetColor(new Color128(1.0f, 1.0f, 1.0f, factor));
					blurShader.SetPoint(new Vector2(0.0f, 0.0f));
					blurShader.SetSize(new Vector2(renderer.Screen.Width, renderer.Screen.Height));
					blurShader.SetCoordinates(Vector2.One);
					SilkGl.Context.ActiveTexture(TextureUnit.Texture0);
					SilkGl.Context.BindTexture(TextureTarget.Texture2D, PixelBufferOpenGlTextureIndex);
					renderer.dummyVao.Bind();
					SilkGl.Context.DrawArrays(PrimitiveType.TriangleStrip, 0, 6);
				}
			}

			// retrieve buffer
			{
				RenderDimensions(out int width, out int height);
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, PixelBufferOpenGlTextureIndex);
				SilkGl.Context.CopyTexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgb8, 0, 0, width, height, 0);
			}
		}
	}
}
