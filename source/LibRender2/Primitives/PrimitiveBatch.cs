//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2026, The OpenBVE Project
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

using System;
using LibRender2.Shaders;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK.Graphics.OpenGL;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Modern replacement for OpenGL immediate-mode vertex submission.
	/// Accumulates vertices into a reusable dynamic VBO and submits them with a single DrawArrays call.
	/// </summary>
	/// <remarks>Reuses one VAO/VBO across draws to avoid per-frame GL allocations.</remarks>
	public class PrimitiveBatch : IDisposable
	{
		private readonly BaseRenderer renderer;
		private PrimitiveBatchShader shader;
		private VertexArrayObject vao;
		private LibRenderVertex[] vertices = new LibRenderVertex[256];
		private int vertexCount;
		private Matrix4D projection = Matrix4D.Identity;
		private Matrix4D modelView = Matrix4D.Identity;
		private Color128 tint = Color128.White;
		private float pointSize = 1.0f;
		private Texture texture;
		private int textureHandle;
		private AbstractShader previousShader;
		private bool disposed;

		public PrimitiveBatch(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		// Created lazily so the batch can be constructed before the GL context is active.
		private void EnsureResources()
		{
			if (shader == null)
			{
				shader = new PrimitiveBatchShader(renderer);
			}

			if (vao == null)
			{
				GrowVao();
			}
		}

		/// <summary>(Re)creates the VAO and VBO to match the current capacity of the vertex array.</summary>
		/// <remarks>Called on first use and whenever the vertex array grows.</remarks>
		private void GrowVao()
		{
			vao?.UnBind();
			vao?.Dispose();
			vao = new VertexArrayObject();
			vao.Bind();
			vao.SetVBO(new VertexBufferObject(vertices, BufferUsageHint.DynamicDraw));
			vao.SetAttributes(shader.VertexLayout);
			vao.UnBind();
			renderer.lastVAO = -1;
		}

		/// <summary>Prepares the batch for drawing with the given projection and model-view matrices.</summary>
		/// <remarks>Remembers the active shader so Draw/Clear can restore it afterwards.</remarks>
		public void Prepare(Matrix4D projectionMatrix, Matrix4D modelViewMatrix, Color128? tintColor = null, float pointSize = 1.0f)
		{
			EnsureResources();
			projection = projectionMatrix;
			modelView = modelViewMatrix;
			tint = tintColor ?? Color128.White;
			this.pointSize = pointSize;
			texture = null;
			textureHandle = 0;
			vertexCount = 0;
			previousShader = renderer.CurrentShader;
		}

		/// <summary>Binds a managed texture for the next draw call.</summary>
		public void BindTexture(Texture texture)
		{
			this.texture = texture;
			textureHandle = 0;
		}

		/// <summary>Binds an existing OpenGL texture handle for the next draw call.</summary>
		/// <remarks>Used for textures owned outside TextureManager, such as the motion blur copy buffer.</remarks>
		public void BindTexture(int textureHandle)
		{
			texture = null;
			this.textureHandle = textureHandle;
		}

		/// <summary>Appends a vertex with a per-vertex colour.</summary>
		public void AddVertex(double x, double y, Color128 color)
		{
			AddVertex(x, y, 0.0, 0.0, color);
		}

		/// <summary>Appends a vertex with texture coordinates and a per-vertex colour.</summary>
		public void AddVertex(double x, double y, double u, double v, Color128 color)
		{
			if (vertexCount >= vertices.Length)
			{
				Array.Resize(ref vertices, vertices.Length * 2);
				GrowVao();
			}

			vertices[vertexCount] = new LibRenderVertex(new Vector3f((float)x, (float)y, 0.0f))
			{
				UV = new Vector2f((float)u, (float)v),
				Color = color
			};
			vertexCount++;
		}

		/// <summary>Uploads the accumulated vertices and draws them in one call, then clears the batch.</summary>
		/// <remarks>Only vertexCount vertices are uploaded, so the buffer may be larger than the draw.</remarks>
		public void Draw(PrimitiveType primitiveType)
		{
			if (vertexCount == 0)
			{
				return;
			}

			shader.Activate();
			shader.SetCurrentProjectionMatrix(projection);
			shader.SetCurrentModelViewMatrix(modelView);
			shader.SetPointSize(pointSize);
			shader.SetTint(tint);

			BindTexture();

			vao.Bind();
			renderer.lastVAO = vao.handle;
			vao.UpdateVBO(vertices, 0, vertexCount);
			GL.DrawArrays(primitiveType, 0, vertexCount);
			vertexCount = 0;

			RestoreShader();
		}

		private void BindTexture()
		{
			if (texture != null && renderer.currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))
			{
				GL.BindTexture(TextureTarget.Texture2D, texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
				renderer.LastBoundTexture = texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp];
				shader.SetUseTexture(true);
			}
			else if (textureHandle != 0)
			{
				GL.BindTexture(TextureTarget.Texture2D, textureHandle);
				renderer.LastBoundTexture = null;
				shader.SetUseTexture(true);
			}
			else
			{
				shader.SetUseTexture(false);
			}
		}

		/// <summary>Discards any accumulated vertices without drawing.</summary>
		public void Clear()
		{
			vertexCount = 0;
			RestoreShader();
		}

		private void RestoreShader()
		{
			if (previousShader != null)
			{
				previousShader.Activate();
				previousShader = null;
			}
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}

			vao?.UnBind();
			vao?.Dispose();
			shader?.Dispose();
			vao = null;
			shader = null;
			disposed = true;
			GC.SuppressFinalize(this);
		}
	}
}
