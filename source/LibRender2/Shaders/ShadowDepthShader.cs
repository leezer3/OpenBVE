//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Aditiya Afrizal, The OpenBVE Project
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

using LibRender2.SilkNet;
using OpenBveApi.Objects;
using Silk.NET.OpenGL;
using Matrix4 = Silk.NET.Maths.Matrix4X4<float>;
using Shader = LibRender2.Shaders.Shader;

namespace LibRender2.Shaders
{
	/// <summary>Shader program used for the shadow map depth pass.</summary>
	public class ShadowDepthShader : AbstractShader
	{
		private readonly int uLightSpaceMatrix;
		private readonly int uModelMatrix;
		private readonly int uTexture;
		private readonly int uHasTexture;
		private readonly int uAlphaCutoff;
		private readonly int uMaterialAlpha; // Uniform location for material color alpha
		private readonly int uMaterialFlags;
		private readonly int uTextureMatrix;
		private readonly int uInstanced;

		public ShadowDepthShader(BaseRenderer Renderer,  string vertexShaderName, string fragmentShaderName, bool isFromStream = false) : base(Renderer, vertexShaderName, fragmentShaderName, isFromStream, false)
		{
			// Explicitly bind the uniform block for matrices to binding point 0
			// This matches BindBufferBase(..., 0, ...) in the rendering pass.
			int matrixBlockIndex = SilkGl.Context.GetUniformBlockIndex(Handle, "matrices");
			if (matrixBlockIndex != -1)
			{
				SilkGl.Context.UniformBlockBinding(Handle, matrixBlockIndex, 0);
			}

			// Bind the per-instance matrix block to binding point 1, matching BaseRenderer's instance buffer.
			int instanceMatrixBlockIndex = SilkGl.Context.GetUniformBlockIndex(Handle, "uInstanceMatricies");
			if (instanceMatrixBlockIndex != -1)
			{
				SilkGl.Context.UniformBlockBinding(Handle, instanceMatrixBlockIndex, 1);
			}

			// Cache uniform locations
			uLightSpaceMatrix = SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix");
			uModelMatrix = SilkGl.Context.GetUniformLocation(Handle, "uModelMatrix");
			uTexture = SilkGl.Context.GetUniformLocation(Handle, "uTexture");
			uHasTexture = SilkGl.Context.GetUniformLocation(Handle, "uHasTexture");
			uAlphaCutoff = SilkGl.Context.GetUniformLocation(Handle, "uAlphaCutoff");
			uMaterialAlpha = SilkGl.Context.GetUniformLocation(Handle, "uMaterialAlpha"); // Cache the material alpha location
			uMaterialFlags = SilkGl.Context.GetUniformLocation(Handle, "uMaterialFlags");
			uTextureMatrix = SilkGl.Context.GetUniformLocation(Handle, "uTextureMatrix");
			uInstanced = SilkGl.Context.GetUniformLocation(Handle, "uInstanced");
		}

		public void SetLightSpaceMatrix(OpenBveApi.Math.Matrix4D m)
		{
			Matrix4 matrix = ConvertToMatrix4(m);
			SilkGl.Context.UniformMatrix4(uLightSpaceMatrix, false, ref matrix);
		}

		public void SetModelMatrix(OpenBveApi.Math.Matrix4D m)
		{
			Matrix4 matrix = ConvertToMatrix4(m);
			SilkGl.Context.UniformMatrix4(uModelMatrix, false, ref matrix);
		}

		public void SetTextureMatrix(OpenBveApi.Math.Matrix4D m)
		{
			Matrix4 matrix = ConvertToMatrix4(m);
			SilkGl.Context.UniformMatrix4(uTextureMatrix, false, ref matrix);
		}

		/// <summary>Selects whether the vertex shader should read the per-instance matrix block (via gl_InstanceID) instead of the uniform model matrix.</summary>
		public void SetInstanced(bool enabled)
		{
			if (uInstanced != -1)
			{
				SilkGl.Context.Uniform1(uInstanced, enabled ? 1 : 0);
			}
		}

		public void SetTexture(int unit)
		{
			SilkGl.Context.Uniform1(uTexture, unit);
		}

		public void SetHasTexture(bool hasTexture)
		{
			SilkGl.Context.Uniform1(uHasTexture, hasTexture ? 1 : 0);
		}

		public void SetAlphaCutoff(float cutoff)
		{
			SilkGl.Context.Uniform1(uAlphaCutoff, cutoff);
		}

		/// <summary>Sets the material color alpha (0.0–1.0) for semi-transparent shadow discard</summary>
		public void SetMaterialAlpha(float alpha)
		{
			SilkGl.Context.Uniform1(uMaterialAlpha, alpha);
		}

		/// <summary>Sets the material flags for shadow discard</summary>
		public void SetMaterialFlags(MaterialFlags flags)
		{
			SilkGl.Context.Uniform1(uMaterialFlags, (int)flags);
		}

		public void SetCurrentAnimationMatricies(ObjectState objectState)
		{
			Matrix4[] matriciesToShader = new Matrix4[objectState.Matricies.Length];

			for (int i = 0; i < objectState.Matricies.Length; i++)
			{
				matriciesToShader[i] = ConvertToMatrix4(objectState.Matricies[i]);
			}

			unsafe
			{
				if (objectState.MatrixBufferIndex == 0)
				{
					objectState.MatrixBufferIndex = (int)SilkGl.Context.GenBuffer();
				}

				SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, objectState.MatrixBufferIndex);
				SilkGl.Context.BufferData(BufferTargetARB.UniformBuffer, sizeof(Matrix4) * matriciesToShader.Length, matriciesToShader, BufferUsageARB.StaticDraw);
			}
		}

		private static Matrix4 ConvertToMatrix4(OpenBveApi.Math.Matrix4D mat)
		{
			return new Matrix4(
				(float)mat.Row0.X, (float)mat.Row0.Y, (float)mat.Row0.Z, (float)mat.Row0.W,
				(float)mat.Row1.X, (float)mat.Row1.Y, (float)mat.Row1.Z, (float)mat.Row1.W,
				(float)mat.Row2.X, (float)mat.Row2.Y, (float)mat.Row2.Z, (float)mat.Row2.W,
				(float)mat.Row3.X, (float)mat.Row3.Y, (float)mat.Row3.Z, (float)mat.Row3.W
			);
		}
	}
}
