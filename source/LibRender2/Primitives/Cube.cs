//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2022, The OpenBVE Project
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

using System.Linq;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Textures;
using OpenBveApi.World;
using Silk.NET.OpenGL;
using Shader = LibRender2.Shaders.Shader;
using Texture = OpenBveApi.Textures.Texture;

namespace LibRender2.Primitives
{
	/// <summary>A Cube of nominal 1.0 size</summary>
	public class Cube
	{
		private readonly BaseRenderer renderer;
		private readonly VertexArrayObject defaultVAO;
		/// <summary>The number of vertices in the default cube geometry</summary>
		private readonly int vertexCount;

		/// <summary>Creates a new cube</summary>
		public Cube(BaseRenderer renderer) : this(renderer, Color128.White)
		{
		}

		/// <summary>Creates a new colored cube</summary>
		public Cube(BaseRenderer renderer, Color128 color)
		{
			this.renderer = renderer;

			LibRenderVertex[] vertexData =
			{
				// back
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, 1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, 1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, 1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, 1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, 1.0f)
				},

				// right
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, 1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, -1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(1.0f, 0.0f, 0.0f)
				},

				// top
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, -1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, 1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, 1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, 1.0f, 0.0f)
				},

				// front
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, -1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, -1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, 1.0f, -1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, -1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, 0.0f, -1.0f)
				},

				// left
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, 1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, 1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, 1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, 1.0f, -1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(-1.0f, 0.0f, 0.0f)
				},

				// bottom
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, -1.0f),
					UV = Vector2f.Right,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, 1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, -1.0f),
					UV = Vector2f.Null,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(-1.0f, -1.0f, 1.0f),
					UV = Vector2f.Down,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				},
				new LibRenderVertex
				{
					Position = new Vector3f(1.0f, -1.0f, 1.0f),
					UV = Vector2f.One,
					Color = color,
					Normal = new Vector3f(0.0f, -1.0f, 0.0f)
				}
			};

			vertexCount = vertexData.Length;
			defaultVAO = new VertexArrayObject();
			defaultVAO.Bind();
			defaultVAO.SetVBO(new VertexBufferObject(vertexData, BufferUsageARB.StaticDraw));
			defaultVAO.SetIBO(new IndexBufferObjectUS(Enumerable.Range(0, vertexData.Length).Select(x => (ushort)x).ToArray(), BufferUsageARB.StaticDraw));
			defaultVAO.SetAttributes(renderer.DefaultShader.VertexLayout);
			defaultVAO.UnBind();
        }

		/// <summary>Draws a 3D cube</summary>
		/// <param name="Position">The position in world-space</param>
		/// <param name="Direction">The direction vector</param>
		/// <param name="Up">The up vector</param>
		/// <param name="Side">The side vector</param>
		/// <param name="Size">The size of the cube in M</param>
		/// <param name="Camera">The camera position</param>
		/// <param name="TextureIndex">The texture to apply</param>
		public void Draw(Vector3 Position, Vector3 Direction, Vector3 Up, Vector3 Side, double Size, Vector3 Camera, Texture TextureIndex)
		{
			Draw(Position, Direction, Up, Side, new Vector3(Size, Size, Size), Camera, TextureIndex);
        }

		/// <summary>Draws a 3D cube</summary>
		/// <param name="Position">The position in world-space</param>
		/// <param name="Direction">The direction vector</param>
		/// <param name="Up">The up vector</param>
		/// <param name="Side">The side vector</param>
		/// <param name="Size">A 3D vector describing the size of the cube</param>
		/// <param name="Camera">The camera position</param>
		/// <param name="TextureIndex">The texture to apply</param>
		public void Draw(Vector3 Position, Vector3 Direction, Vector3 Up, Vector3 Side, Vector3 Size, Vector3 Camera, Texture TextureIndex)
		{
			DrawRetained(defaultVAO, Position, Direction, Up, Side, Size, Camera, TextureIndex);
        }

		/// <summary>Draws a 3D cube with the currently bound shader, lighting and shadow state</summary>
		/// <remarks>Unlike Draw, this does not reset the shader: the caller must have activated DefaultShader with lighting and shadow maps bound. Uses a default white material so the vertex colors render unmodified, mirroring RenderFace state handling.</remarks>
		/// <param name="Position">The position in world-space</param>
		/// <param name="Direction">The direction vector</param>
		/// <param name="Up">The up vector</param>
		/// <param name="Side">The side vector</param>
		/// <param name="Size">A 3D vector describing the size of the cube</param>
		/// <param name="Camera">The camera position</param>
		public void DrawLit(Vector3 Position, Vector3 Direction, Vector3 Up, Vector3 Side, Vector3 Size, Vector3 Camera)
		{
			Shader shader = renderer.DefaultShader;
			shader.Activate();
			// matrix
			shader.SetCurrentModelViewMatrix(Matrix4D.Scale(Size) * (Matrix4D)new Transformation(Direction, Up, Side) * Matrix4D.CreateTranslation(Position.X - Camera.X, Position.Y - Camera.Y, -Position.Z + Camera.Z) * renderer.CurrentViewMatrix);
			shader.SetCurrentTextureMatrix(Matrix4D.Identity);
			shader.DisableTexturing();
			// default white material so the vertex colors render unmodified
			shader.SetMaterialFlags(MaterialFlags.None);
			if (renderer.OptionLighting)
			{
				shader.SetMaterialAmbient(Color32.White);
				shader.SetMaterialDiffuse(Color32.White);
				shader.SetMaterialSpecular(Color32.White);
				shader.SetMaterialShininess(1.0f);
			}
			else
			{
				shader.SetMaterialAmbient(Color32.White);
			}
			// keep the renderer's color cache in sync so following faces set their own state
			renderer.lastColor = Color32.White;
			// match the day/night brightness of a plain static face (no glow, no night texture)
			float blendFactor = 1.0f - renderer.Lighting.OptionLightingResultingAmount;
			if (blendFactor > 1.0f)
			{
				blendFactor = 1.0f;
			}
			if (blendFactor < 0.0f)
			{
				blendFactor = 0.0f;
			}
			shader.SetBrightness(1.0f - 0.7f * blendFactor);
			shader.SetOpacity(1.0f);
			// render polygon
			defaultVAO.Bind();
			defaultVAO.Draw(PrimitiveType.Triangles);
        }

		/// <summary>Draws the default cube geometry once for every instance in the currently uploaded batch</summary>
		/// <param name="instanceCount">The number of instances to draw</param>
		/// <remarks>The caller is responsible for activating the default shader, binding the texture, enabling instancing and uploading the instance matrices</remarks>
		internal void DrawInstanced(int instanceCount)
		{
			defaultVAO.Bind();
			defaultVAO.DrawInstanced(PrimitiveType.Triangles, 0, vertexCount, instanceCount);
		}

		/// <summary>Draws a 3D cube</summary>
		/// <param name="VAO"></param>
		/// <param name="Position">The position in world-space</param>
		/// <param name="Direction">The direction vector</param>
		/// <param name="Up">The up vector</param>
		/// <param name="Side">The side vector</param>
		/// <param name="Size">A 3D vector describing the size of the cube</param>
		/// <param name="Camera">The camera position</param>
		/// <param name="TextureIndex">The texture to apply</param>
		private void DrawRetained(VertexArrayObject VAO, Vector3 Position, Vector3 Direction, Vector3 Up, Vector3 Side, Vector3 Size, Vector3 Camera, Texture TextureIndex)
		{
			renderer.DefaultShader.Activate();
			renderer.ResetShader(renderer.DefaultShader);
			// matrix
			renderer.DefaultShader.SetCurrentProjectionMatrix(renderer.CurrentProjectionMatrix);
			renderer.DefaultShader.SetCurrentModelViewMatrix(Matrix4D.Scale(Size) * (Matrix4D)new Transformation(Direction, Up, Side) * Matrix4D.CreateTranslation(Position.X - Camera.X, Position.Y - Camera.Y, -Position.Z + Camera.Z) * renderer.CurrentViewMatrix);

			// texture
			if (TextureIndex != null && renderer.currentHost.LoadTexture(ref TextureIndex, OpenGlTextureWrapMode.ClampClamp))
			{
				SilkGl.Context.BindTexture(TextureTarget.Texture2D, TextureIndex.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
			}
			else
			{
				renderer.DefaultShader.DisableTexturing();
			}

			// render polygon
			VAO.Bind();
			VAO.Draw(PrimitiveType.Triangles);
		}
	}
}
