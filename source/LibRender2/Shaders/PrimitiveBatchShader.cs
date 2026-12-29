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

using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenTK;
using OpenTK.Graphics.OpenGL;

namespace LibRender2.Shaders
{
	/// <summary>Shader used by PrimitiveBatch to draw dynamic vertex arrays without immediate mode.</summary>
	public class PrimitiveBatchShader : AbstractShader
	{
		private readonly int uCurrentProjectionMatrix;
		private readonly int uCurrentModelViewMatrix;
		private readonly int uPointSize;
		private readonly int uTexture;
		private readonly int uUseTexture;
		private readonly int uTint;

		public readonly VertexLayout VertexLayout;

		public PrimitiveBatchShader(BaseRenderer renderer) : base(renderer, "batch", "batch", true, true)
		{
			// Sampler always reads from texture unit 0.
			uCurrentProjectionMatrix = GL.GetUniformLocation(Handle, "uCurrentProjectionMatrix");
			uCurrentModelViewMatrix = GL.GetUniformLocation(Handle, "uCurrentModelViewMatrix");
			uPointSize = GL.GetUniformLocation(Handle, "uPointSize");
			uTexture = GL.GetUniformLocation(Handle, "uTexture");
			uUseTexture = GL.GetUniformLocation(Handle, "uUseTexture");
			uTint = GL.GetUniformLocation(Handle, "uTint");
			VertexLayout = new VertexLayout
			{
				Position = (short)GL.GetAttribLocation(Handle, "iPosition"),
				UV = (short)GL.GetAttribLocation(Handle, "iUv"),
				Color = (short)GL.GetAttribLocation(Handle, "iColor")
			};
			GL.ProgramUniform1(Handle, uTexture, 0);
			GL.ProgramUniform1(Handle, uUseTexture, 0);
			GL.ProgramUniform4(Handle, uTint, 1.0f, 1.0f, 1.0f, 1.0f);
		}

		public void SetCurrentProjectionMatrix(Matrix4D matrix)
		{
			SetMatrix(uCurrentProjectionMatrix, matrix);
		}

		public void SetCurrentModelViewMatrix(Matrix4D matrix)
		{
			SetMatrix(uCurrentModelViewMatrix, matrix);
		}

		public void SetPointSize(float size)
		{
			GL.ProgramUniform1(Handle, uPointSize, size);
		}

		public void SetUseTexture(bool enabled)
		{
			GL.ProgramUniform1(Handle, uUseTexture, enabled ? 1 : 0);
		}

		public void SetTint(Color128 tint)
		{
			GL.ProgramUniform4(Handle, uTint, tint.R, tint.G, tint.B, tint.A);
		}

		private void SetMatrix(int location, Matrix4D mat)
		{
			// Convert row-major OpenBveApi matrix to OpenTK.Matrix4 without transposing,
			// matching the other shaders in this project.
			Matrix4 matrix = new Matrix4(
				(float)mat.Row0.X, (float)mat.Row0.Y, (float)mat.Row0.Z, (float)mat.Row0.W,
				(float)mat.Row1.X, (float)mat.Row1.Y, (float)mat.Row1.Z, (float)mat.Row1.W,
				(float)mat.Row2.X, (float)mat.Row2.Y, (float)mat.Row2.Z, (float)mat.Row2.W,
				(float)mat.Row3.X, (float)mat.Row3.Y, (float)mat.Row3.Z, (float)mat.Row3.W
			);
			GL.ProgramUniformMatrix4(Handle, location, false, ref matrix);
		}
	}
}
