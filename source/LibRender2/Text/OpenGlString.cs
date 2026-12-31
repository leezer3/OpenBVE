using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using Silk.NET.OpenGL;
using Shader = LibRender2.Shaders.Shader;
using Texture = OpenBveApi.Textures.Texture;

namespace LibRender2.Text
{
	public class OpenGlString
	{
		private readonly BaseRenderer renderer;

		private Shader Shader;

		internal OpenGlString(BaseRenderer renderer)
		{
			this.renderer = renderer;
			EnsureShader();
			if (Shader == null)
			{
				return;
			}
			Matrix4D.CreateOrthographicOffCenter(0.0f, renderer.Screen.Width, renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Matrix4D ProjectionMatrix);
			Shader.Activate();
			Shader.SetCurrentProjectionMatrix(ProjectionMatrix);
			Shader.SetCurrentModelViewMatrix(Matrix4D.Identity);
		}

		/// <summary>
		/// Creates the text shader on first use. Hosts such as TrainEditor2 construct the renderer
		/// before a GL context exists, so construction-time creation may legitimately fail.
		/// </summary>
		private void EnsureShader()
		{
			if (Shader != null || !SilkGl.Available)
			{
				return;
			}
			try
			{
				Shader = new Shader(renderer, "text", "rectangle", true);
			}
			catch
			{
				//
			}
		}

		public void Update()
		{
			EnsureShader();
			if (Shader == null)
			{
				return;
			}
			Matrix4D.CreateOrthographicOffCenter(0.0f, renderer.Screen.Width, renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Matrix4D ProjectionMatrix);
			Shader.Activate();
			Shader.SetCurrentProjectionMatrix(ProjectionMatrix);
		}


		/// <summary>Renders a string to the screen.</summary>
		/// <param name="font">The font to use.</param>
		/// <param name="text">The string to render.</param>
		/// <param name="location">The location.</param>
		/// <param name="alignment">The alignment.</param>
		/// <param name="color">The color.</param>
		/// <remarks>This function sets the OpenGL blend function to glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA).</remarks>
		public void Draw(OpenGlFont font, string text, Vector2 location, TextAlignment alignment, Color128 color)
		{
			if (text == null || font == null)
			{
				return;
			}
			/*
			 * Prepare the top-left coordinates for rendering, incorporating the
			 * orientation of the string in relation to the specified location.
			 * */
			double left;

			if ((alignment & TextAlignment.Left) == 0)
			{
				double width = 0;

				for (int i = 0; i < text.Length; i++)
				{
					i += font.GetCharacterData(text, i, out _, out OpenGlFontChar data) - 1;
					width += data.TypographicSize.X;
				}

				if ((alignment & TextAlignment.Right) != 0)
				{
					left = location.X - width;
				}
				else
				{
					left = location.X - width / 2;
				}
			}
			else
			{
				left = location.X;
			}

			double top;

			if ((alignment & TextAlignment.Top) == 0)
			{
				double height = 0;

				for (int i = 0; i < text.Length; i++)
				{
					i += font.GetCharacterData(text, i, out _, out OpenGlFontChar data) - 1;

					if (data.TypographicSize.Y > height)
					{
						height = data.TypographicSize.Y;
					}
				}

				if ((alignment & TextAlignment.Bottom) != 0)
				{
					top = location.Y - height;
				}
				else
				{
					top = location.Y - height / 2;
				}
			}
			else
			{
				top = location.Y;
			}

			EnsureShader();
			if (Shader != null)
			{
				DrawWithShader(text, font, left, top, color);
			}

		}

		private void DrawWithShader(string text, OpenGlFont font, double left, double top, Color128 color)
		{
			Shader.Activate();
			renderer.CurrentShader = Shader;

			/*
			 * In order to call SilkGl.Context.DrawArrays with procedural data within the shader,
			 * we first need to bind a dummy VAO
			 * If this is not done, it will generate an InvalidOperation error code
			 */
			renderer.dummyVao.Bind();

			for (int i = 0; i < text.Length; i++)
			{
				i += font.GetCharacterData(text, i, out Texture texture, out OpenGlFontChar data) - 1;
				if (renderer.currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))
				{
					if (renderer.LastBoundTexture != texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp])
					{
						SilkGl.Context.BindTexture(TextureTarget.Texture2D, texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
						renderer.LastBoundTexture = texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp];
					}
					
					Shader.SetAtlasLocation(data.TextureCoordinates);
					double x = left - (data.PhysicalSize.X - data.TypographicSize.X) / 2;
					double y = top - (data.PhysicalSize.Y - data.TypographicSize.Y) / 2;

					/*
					 * In the first pass, mask off the background with pure black.
					 */
					SilkGl.Context.BlendFunc(BlendingFactor.Zero, BlendingFactor.OneMinusSrcColor);
					Shader.SetColor(new Color128(color.A, color.A, color.A, 1.0f));
					Shader.SetPoint(new Vector2(x, y));
					Shader.SetSize(data.PhysicalSize);
					
					SilkGl.Context.DrawArrays(PrimitiveType.TriangleStrip, 0, 6);
					SilkGl.Context.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
					Shader.SetColor(color);
					SilkGl.Context.DrawArrays(PrimitiveType.TriangleStrip, 0, 6);
				}
				left += data.TypographicSize.X;
			}
			renderer.RestoreBlendFunc();
		}

		/// <summary>Renders a string to the screen.</summary>
		/// <param name="font">The font to use.</param>
		/// <param name="text">The string to render.</param>
		/// <param name="location">The location.</param>
		/// <param name="alignment">The alignment.</param>
		/// <param name="color">The color.</param>
		/// <param name="shadow">Whether to draw a shadow.</param>
		/// <remarks>This function sets the OpenGL blend function to glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA).</remarks>
		public void Draw(OpenGlFont font, string text, Vector2 location, TextAlignment alignment, Color128 color, bool shadow)
		{
			if (shadow)
			{
				Draw(font, text, new Vector2(location.X - 1, location.Y + 1), alignment, new Color128(0.0f, 0.0f, 0.0f, 0.5f * color.A));
			}
			Draw(font, text, location, alignment, color);
		}
	}
}
