//Simplified BSD License (BSD-2-Clause)

//

//Copyright (c) 2024, Christopher Lees, S520, Aditiya Afrizal, The OpenBVE Project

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

using LibRender2.Fogs;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Textures;
using Silk.NET.OpenGL;
using Matrix4 = Silk.NET.Maths.Matrix4X4<float>;
using Shader = LibRender2.Shaders.Shader;
using Texture = OpenBveApi.Textures.Texture;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;
using Vector4 = OpenBveApi.Math.Vector4;

namespace LibRender2.Shaders

{

	/// <summary>

	/// Class to represent an OpenGL shader program

	/// </summary>

	public class Shader : AbstractShader

	{

		public readonly VertexLayout VertexLayout;

		public readonly UniformLayout UniformLayout;

		private readonly int uShadowEnabledLocation;

		private readonly int uShadowStrengthLocation;

		private readonly int uShadowCascadeCountLocation;

		private readonly int uShadowSmoothLocation;

		private readonly int uShadowFilterRadiusLocation;

		private readonly int uCurrentViewMatrixLocation;

		private readonly int uInstancedLocation;

		private readonly int[] uLightSpaceMatrixLocations;

		private readonly int[] uShadowMapLocations;

		private readonly int[] uShadowSplitLocations;

		private readonly int[] uShadowBiasLocations;

		private readonly int[] uShadowNormalBiasLocations;

		private readonly int[] uShadowTexelWorldSizeLocations;





		/// <summary>

		/// Constructor

		/// </summary>

		/// <param name="Renderer">A reference to the base renderer</param>

		/// <param name="vertexShaderName">file path and name to vertex shader source</param>

		/// <param name="fragmentShaderName">file path and name to fragment shader source</param>

		/// <param name="isFromStream"></param>

		public Shader(BaseRenderer Renderer, string vertexShaderName, string fragmentShaderName, bool isFromStream = false) : base(Renderer, vertexShaderName, fragmentShaderName, isFromStream, true)

		{

			uShadowEnabledLocation = SilkGl.Context.GetUniformLocation(Handle, "uShadowEnabled");

			uShadowStrengthLocation = SilkGl.Context.GetUniformLocation(Handle, "uShadowStrength");

			uShadowCascadeCountLocation = SilkGl.Context.GetUniformLocation(Handle, "uShadowCascadeCount");

			uShadowSmoothLocation = SilkGl.Context.GetUniformLocation(Handle, "uShadowSmooth");

			uShadowFilterRadiusLocation = SilkGl.Context.GetUniformLocation(Handle, "uShadowFilterRadius");

			int uShadowMap0Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowMap0");

			int uShadowMap1Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowMap1");

			int uShadowMap2Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowMap2");

			int uShadowMap3Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowMap3");

			int uShadowSplit0Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowSplit0");

			int uShadowSplit1Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowSplit1");

			int uShadowSplit2Location1 = SilkGl.Context.GetUniformLocation(Handle, "uShadowSplit2");

			int uShadowSplit3Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowSplit3");

			int uShadowBias0Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowBias0");

			int uShadowBias1Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowBias1");

			int uShadowBias2Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowBias2");

			int uShadowBias3Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowBias3");

			int uShadowNormalBias0Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowNormalBias0");

			int uShadowNormalBias1Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowNormalBias1");

			int uShadowNormalBias2Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowNormalBias2");

			int uShadowNormalBias3Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowNormalBias3");

			int uShadowTexelWorldSize0Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowTexelWorldSize0");

			int uShadowTexelWorldSize1Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowTexelWorldSize1");

			int uShadowTexelWorldSize2Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowTexelWorldSize2");

			int uShadowTexelWorldSize3Location = SilkGl.Context.GetUniformLocation(Handle, "uShadowTexelWorldSize3");

			int uLightSpaceMatrix0Location = SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix0");

			int uLightSpaceMatrix1Location = SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix1");

			int uLightSpaceMatrix2Location = SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix2");

			int uLightSpaceMatrix3Location = SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix3");

			uCurrentViewMatrixLocation = SilkGl.Context.GetUniformLocation(Handle, "uCurrentViewMatrix");

			uInstancedLocation = SilkGl.Context.GetUniformLocation(Handle, "uInstanced");

			/*

			 * The instance matrix block is assigned an explicit uniform buffer binding point, so that it

			 * does not collide with the animation matrices which default to binding point 0. The block may

			 * be optimised out if instanced rendering is never referenced by the shader, in which case the

			 * index is GL_INVALID_INDEX (-1) and the binding call must be skipped.

			 */

			int instanceMatrixBlockIndex = SilkGl.Context.GetUniformBlockIndex(Handle, "uInstanceMatricies");

			if (instanceMatrixBlockIndex != -1)

			{

				SilkGl.Context.UniformBlockBinding(Handle, instanceMatrixBlockIndex, 1);

			}

			uLightSpaceMatrixLocations = new[] { uLightSpaceMatrix0Location, uLightSpaceMatrix1Location, uLightSpaceMatrix2Location, uLightSpaceMatrix3Location };

			uShadowMapLocations = new[] { uShadowMap0Location1, uShadowMap1Location1, uShadowMap2Location1, uShadowMap3Location1 };

			uShadowSplitLocations = new[] { uShadowSplit0Location1, uShadowSplit1Location1, uShadowSplit2Location1, uShadowSplit3Location };

			uShadowBiasLocations = new[] { uShadowBias0Location, uShadowBias1Location, uShadowBias2Location, uShadowBias3Location };

			uShadowNormalBiasLocations = new[] { uShadowNormalBias0Location, uShadowNormalBias1Location, uShadowNormalBias2Location, uShadowNormalBias3Location };

			uShadowTexelWorldSizeLocations = new[] { uShadowTexelWorldSize0Location, uShadowTexelWorldSize1Location, uShadowTexelWorldSize2Location, uShadowTexelWorldSize3Location };



			VertexLayout = GetVertexLayout();

			UniformLayout = GetUniformLayout();



			// Initialise shadow map units to something non-zero to avoid sampler collision with uTexture

			// Note: GL spec forbids different sampler types (sampler2D and sampler2DShadow) targeting the same unit

			SilkGl.Context.ProgramUniform1(Handle, uShadowMap0Location1, 4);

			SilkGl.Context.ProgramUniform1(Handle, uShadowMap1Location1, 5);

			SilkGl.Context.ProgramUniform1(Handle, uShadowMap2Location1, 6);

			SilkGl.Context.ProgramUniform1(Handle, uShadowMap3Location1, 7);

			// Also ensure shadow is disabled by default

			SilkGl.Context.ProgramUniform1(Handle, uShadowEnabledLocation, 0);

			SilkGl.Context.ProgramUniform1(Handle, uShadowCascadeCountLocation, 0);

			SilkGl.Context.ProgramUniform1(Handle, uShadowStrengthLocation, 1.0f);

			if (uShadowTexelWorldSize0Location != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowTexelWorldSize0Location, 0.05f);

			if (uShadowTexelWorldSize1Location != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowTexelWorldSize1Location, 0.05f);

			if (uShadowTexelWorldSize2Location != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowTexelWorldSize2Location, 0.05f);

			if (uShadowTexelWorldSize3Location != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowTexelWorldSize3Location, 0.05f);

			if (uShadowSmoothLocation != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowSmoothLocation, 1);

			if (uShadowFilterRadiusLocation != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowFilterRadiusLocation, 1.5f);

		}

		

		public VertexLayout GetVertexLayout()

		{

			return new VertexLayout

			{

				Position = (short)SilkGl.Context.GetAttribLocation(Handle, "iPosition"),

				Normal = (short)SilkGl.Context.GetAttribLocation(Handle, "iNormal"),

				UV = (short)SilkGl.Context.GetAttribLocation(Handle, "iUv"),

				Color = (short)SilkGl.Context.GetAttribLocation(Handle, "iColor"),

				MatrixChain = (short)SilkGl.Context.GetAttribLocation(Handle, "iMatrixChain")

			};





		}

		public UniformLayout GetUniformLayout()

		{

			return new UniformLayout

			{

				CurrentAnimationMatricies = (short)SilkGl.Context.GetUniformBlockIndex(Handle, "uAnimationMatricies"),

				CurrentProjectionMatrix = (short)SilkGl.Context.GetUniformLocation(Handle, "uCurrentProjectionMatrix"),

				CurrentModelViewMatrix = (short)SilkGl.Context.GetUniformLocation(Handle, "uCurrentModelViewMatrix"),

				CurrentTextureMatrix = (short)SilkGl.Context.GetUniformLocation(Handle, "uCurrentTextureMatrix"),

				IsLight = (short)SilkGl.Context.GetUniformLocation(Handle, "uIsLight"),

				LightPosition = (short)SilkGl.Context.GetUniformLocation(Handle, "uLight.position"),

				LightAmbient = (short)SilkGl.Context.GetUniformLocation(Handle, "uLight.ambient"),

				LightDiffuse = (short)SilkGl.Context.GetUniformLocation(Handle, "uLight.diffuse"),

				LightSpecular = (short)SilkGl.Context.GetUniformLocation(Handle, "uLight.specular"),

				LightModel = (short)SilkGl.Context.GetUniformLocation(Handle, "uLight.lightModel"),

				MaterialAmbient = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterial.ambient"),

				MaterialDiffuse = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterial.diffuse"),

				MaterialSpecular = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterial.specular"),

				MaterialEmission = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterial.emission"),

				MaterialShininess = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterial.shininess"),

				MaterialFlags = (short)SilkGl.Context.GetUniformLocation(Handle, "uMaterialFlags"),

				MaterialIsAdditive = (short)SilkGl.Context.GetUniformLocation(Handle, "uIsAdditive"),

				IsFog = (short)SilkGl.Context.GetUniformLocation(Handle, "uIsFog"),

				FogStart = (short)SilkGl.Context.GetUniformLocation(Handle, "uFogStart"),

				FogEnd = (short)SilkGl.Context.GetUniformLocation(Handle, "uFogEnd"),

				FogColor = (short)SilkGl.Context.GetUniformLocation(Handle, "uFogColor"),

				FogIsLinear = (short)SilkGl.Context.GetUniformLocation(Handle, "uFogIsLinear"),

				FogDensity = (short)SilkGl.Context.GetUniformLocation(Handle, "uFogDensity"),

				Texture = (short)SilkGl.Context.GetUniformLocation(Handle, "uTexture"),

				Brightness = (short)SilkGl.Context.GetUniformLocation(Handle, "uBrightness"),

				Opacity = (short)SilkGl.Context.GetUniformLocation(Handle, "uOpacity"),

				ObjectIndex = (short)SilkGl.Context.GetUniformLocation(Handle, "uObjectIndex"),

				Point = (short)SilkGl.Context.GetUniformLocation(Handle, "uPoint"),

				Size = (short)SilkGl.Context.GetUniformLocation(Handle, "uSize"),

				Color = (short)SilkGl.Context.GetUniformLocation(Handle, "uColor"),

				Coordinates = (short)SilkGl.Context.GetUniformLocation(Handle, "uCoordinates"),

				AtlasLocation = (short)SilkGl.Context.GetUniformLocation(Handle, "uAtlasLocation"),

				AlphaFunction = (short)SilkGl.Context.GetUniformLocation(Handle, "uAlphaTest"),

				AlphaToCoverage = (short)SilkGl.Context.GetUniformLocation(Handle, "uAlphaToCoverage"),

				LightSpaceMatrix0 = (short)SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix0"),

				LightSpaceMatrix1 = (short)SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix1"),

				LightSpaceMatrix2 = (short)SilkGl.Context.GetUniformLocation(Handle, "uLightSpaceMatrix2"),

				ShadowMap0 = (short)SilkGl.Context.GetUniformLocation(Handle, "uShadowMap0"),

				ShadowMap1 = (short)SilkGl.Context.GetUniformLocation(Handle, "uShadowMap1"),

				ShadowMap2 = (short)SilkGl.Context.GetUniformLocation(Handle, "uShadowMap2"),

				CurrentViewMatrix = (short)SilkGl.Context.GetUniformLocation(Handle, "uCurrentViewMatrix")

			};

		}





		private Matrix4 ConvertToMatrix4(Matrix4D mat)

		{

			return new Matrix4(

				(float)mat.Row0.X, (float)mat.Row0.Y, (float)mat.Row0.Z, (float)mat.Row0.W,

				(float)mat.Row1.X, (float)mat.Row1.Y, (float)mat.Row1.Z, (float)mat.Row1.W,

				(float)mat.Row2.X, (float)mat.Row2.Y, (float)mat.Row2.Z, (float)mat.Row2.W,

				(float)mat.Row3.X, (float)mat.Row3.Y, (float)mat.Row3.Z, (float)mat.Row3.W

			);

		}



		#region SetUniform



		/// <summary>

		/// Set the projection matrix

		/// </summary>

		/// <param name="ProjectionMatrix"></param>

		public void SetCurrentProjectionMatrix(Matrix4D ProjectionMatrix)

		{

			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale

			Matrix4 matrix = ConvertToMatrix4(ProjectionMatrix);

			SilkGl.Context.ProgramUniformMatrix4(Handle, UniformLayout.CurrentProjectionMatrix, false, ref matrix);

		}



		/// <summary>

		/// Set the animation matricies

		/// </summary>

		public void SetCurrentAnimationMatricies(ObjectState objectState)

		{

			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale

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



		/// <summary>

		/// Set the model view matrix

		/// </summary>

		/// <param name="ModelViewMatrix">

		/// <para>The model view matrix computed with row-major</para>

		/// <para>ScaleMatrix * RotateMatrix * TranslationMatrix * ViewMatrix</para>

		/// </param>

		public void SetCurrentModelViewMatrix(Matrix4D ModelViewMatrix)

		{

			Renderer.lastObjectState = null; // clear the cached object state, as otherwise it might be stale

			Matrix4 matrix = ConvertToMatrix4(ModelViewMatrix);



			// When transpose is false, B is equal to the transposed matrix of A.

			// B = transpose(A) = transpose(M * V) = transpose(V) * transpose(M)

			//

			// The symbols are defined as follows:

			// M: ModelMatrix, V: ViewMatrix

			//

			// Matrix4 (row-major)

			// A =

			// | m11 m12 m13 m14 |

			// | m21 m22 m23 m24 |

			// | m31 m32 m33 m34 |

			// | m41 m42 m43 m44 |

			//

			// OpenGL (column-major)

			// B =

			// | m11 m21 m31 m41 |

			// | m12 m22 m32 m42 |

			// | m13 m23 m33 m43 |

			// | m14 m24 m34 m44 |

			SilkGl.Context.ProgramUniformMatrix4(Handle, UniformLayout.CurrentModelViewMatrix, false, ref matrix);

		}

		

		/// <summary>

		/// Set the texture matrix

		/// </summary>

		/// <param name="TextureMatrix"></param>

		public void SetCurrentTextureMatrix(Matrix4D TextureMatrix)

		{

			Matrix4 matrix = ConvertToMatrix4(TextureMatrix);

			SilkGl.Context.ProgramUniformMatrix4(Handle, UniformLayout.CurrentTextureMatrix, false, ref matrix);

		}



		public void SetIsLight(bool IsLight)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.IsLight, IsLight ? 1 : 0);

		}



		public void SetLightPosition(Vector3 LightPosition)

		{

			// Pre-normalized on CPU: shader uses uLight.position directly as a direction.

			// Vector3.Normalize() is a no-op on Zero, so the IsLight=false path stays safe.

			LightPosition.Normalize();

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.LightPosition, (float)LightPosition.X, (float)LightPosition.Y, (float)LightPosition.Z);

		}



		public void SetLightAmbient(Color24 LightAmbient)

		{

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.LightAmbient, LightAmbient.R / 255.0f, LightAmbient.G / 255.0f, LightAmbient.B / 255.0f);

		}



		public void SetLightDiffuse(Color24 LightDiffuse)

		{

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.LightDiffuse, LightDiffuse.R / 255.0f, LightDiffuse.G / 255.0f, LightDiffuse.B / 255.0f);

		}



		public void SetLightSpecular(Color24 LightSpecular)

		{

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.LightSpecular, LightSpecular.R / 255.0f, LightSpecular.G / 255.0f, LightSpecular.B / 255.0f);

		}



		public void SetLightModel(Vector4 LightModel)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.LightModel, (float)LightModel.X, (float)LightModel.Y, (float)LightModel.Z, (float)LightModel.W);

		}



		public void SetMaterialAmbient(Color32 MaterialAmbient)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.MaterialAmbient, MaterialAmbient.R / 255.0f, MaterialAmbient.G / 255.0f, MaterialAmbient.B / 255.0f, MaterialAmbient.A / 255.0f);

		}



		public void SetMaterialDiffuse(Color32 MaterialDiffuse)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.MaterialDiffuse, MaterialDiffuse.R / 255.0f, MaterialDiffuse.G / 255.0f, MaterialDiffuse.B / 255.0f, MaterialDiffuse.A / 255.0f);

		}



		public void SetMaterialSpecular(Color32 MaterialSpecular)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.MaterialSpecular, MaterialSpecular.R / 255.0f, MaterialSpecular.G / 255.0f, MaterialSpecular.B / 255.0f, MaterialSpecular.A / 255.0f);

		}



		// Accepts Color32 for API consistency, but only sends RGB (vec3) to the GLSL shader

		public void SetMaterialEmission(Color32 MaterialEmission)

		{

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.MaterialEmission, MaterialEmission.R / 255.0f, MaterialEmission.G / 255.0f, MaterialEmission.B / 255.0f);

		}



		public void SetMaterialShininess(float materialShininess)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.MaterialShininess, materialShininess);

		}



		public void SetMaterialFlags(MaterialFlags Flags)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.MaterialFlags, (int)Flags);

		}



		public override void SetFog(bool enabled)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.IsFog, enabled ? 1 : 0);

		}



		public override void SetFog(Fog Fog)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.FogStart, Fog.Start);

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.FogEnd, Fog.End);

			SilkGl.Context.ProgramUniform3(Handle, UniformLayout.FogColor, Fog.Color.R / 255.0f, Fog.Color.G / 255.0f, Fog.Color.B / 255.0f);

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.FogIsLinear, Fog.IsLinear ? 1 : 0);

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.FogDensity, Fog.Density);

		}

		

		public void DisableTexturing()

		{

			if (Renderer.LastBoundTexture != Renderer.whitePixel.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp]) 

			{

				/*

				 * If we do not want to use a texture, set a single white pixel instead

				 * This eliminates some shader branching, and is marginally faster in some cases

				 */

				Renderer.currentHost.LoadTexture(ref Renderer.whitePixel, OpenGlTextureWrapMode.ClampClamp);

				SilkGl.Context.BindTexture(TextureTarget.Texture2D, Renderer.whitePixel.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);

				Renderer.LastBoundTexture = Renderer.whitePixel.OpenGlTextures[(int) OpenGlTextureWrapMode.ClampClamp];

			}

		}



		public void SetTexture(int textureUnit)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.Texture, textureUnit);

		}



		private float lastBrightness;



		public void SetBrightness(float brightness)

		{

			if(brightness == lastBrightness)

			{

				return;

			}

			lastBrightness = brightness;

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.Brightness, brightness);

		}



		public void SetOpacity(float opacity)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.Opacity, opacity);

		}



		public void SetObjectIndex(int objectIndex)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.ObjectIndex, objectIndex);

		}



		public void SetPoint(Vector2 point)

		{

			SilkGl.Context.ProgramUniform2(Handle, UniformLayout.Point, (float)point.X, (float)point.Y);

		}



		public void SetSize(Vector2 size)

		{

			SilkGl.Context.ProgramUniform2(Handle, UniformLayout.Size, (float)size.X, (float) size.Y);

		}



		public void SetColor(Color128 color)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.Color, color.R, color.G, color.B, color.A);

		}



		public void SetCoordinates(Vector2 coordinates)

		{

			SilkGl.Context.ProgramUniform2(Handle, UniformLayout.Coordinates, (float)coordinates.X, (float)coordinates.Y);

		}



		public void SetAtlasLocation(Vector4 atlasLocation)

		{

			SilkGl.Context.ProgramUniform4(Handle, UniformLayout.AtlasLocation, (float)atlasLocation.X, (float)atlasLocation.Y, (float)atlasLocation.Z, (float)atlasLocation.W);

		}



		public override void SetAlphaFunction(AlphaFunction alphaFunction, float alphaComparison)

		{

			SilkGl.Context.ProgramUniform2(Handle, UniformLayout.AlphaFunction, (int)alphaFunction, alphaComparison);

			

		}



		public override void SetAlphaTest(bool enabled)

		{

			if (!enabled)

			{

				SilkGl.Context.ProgramUniform2(Handle, UniformLayout.AlphaFunction, (int)AlphaFunction.Never, 1.0f);

			}

		}



		public override void SetAlphaToCoverage(bool enabled)

		{

			SilkGl.Context.ProgramUniform1(Handle, UniformLayout.AlphaToCoverage, enabled ? 1 : 0);

		}



		public void SetShadowEnabled(bool enabled)

		{

			SilkGl.Context.ProgramUniform1(Handle, uShadowEnabledLocation, enabled ? 1 : 0);

		}



		/// <summary>Resolves a per-cascade uniform location. Returns -1 for out-of-range cascades.</summary>

		private static int CascadeLocation(int[] locations, int cascade)

		{

			if (cascade < 0 || cascade >= locations.Length) return -1;

			return locations[cascade];

		}



		public void SetCascadeLightSpaceMatrix(int cascade, Matrix4D matrix)

		{

			int loc = CascadeLocation(uLightSpaceMatrixLocations, cascade);

			if (loc == -1) return;

			Matrix4 silkMatrix = ConvertToMatrix4(matrix);

			SilkGl.Context.ProgramUniformMatrix4(Handle, loc, false, ref silkMatrix);

		}



		public void SetCascadeShadowMapUnit(int cascade, int textureUnit)

		{

			int loc = CascadeLocation(uShadowMapLocations, cascade);

			if (loc == -1) return;

			SilkGl.Context.ProgramUniform1(Handle, loc, textureUnit);

		}



		public void SetShadowSplitDistance(int cascade, float distance)

		{

			int loc = CascadeLocation(uShadowSplitLocations, cascade);

			if (loc == -1) return;

			SilkGl.Context.ProgramUniform1(Handle, loc, distance);

		}



		public void SetCascadeBias(int cascade, float bias)

		{

			int loc = CascadeLocation(uShadowBiasLocations, cascade);

			if (loc == -1) return;

			SilkGl.Context.ProgramUniform1(Handle, loc, bias);

		}



		public void SetNormalBias(int cascade, float bias)

		{

			int loc = CascadeLocation(uShadowNormalBiasLocations, cascade);

			if (loc == -1) return;

			SilkGl.Context.ProgramUniform1(Handle, loc, bias);

		}



		/// <summary>Sets per-cascade world-space texel size for true normal offset in the vertex shader.</summary>

		public void SetTexelWorldSize(int cascade, float worldSize)

		{

			int loc = CascadeLocation(uShadowTexelWorldSizeLocations, cascade);

			if (loc != -1) SilkGl.Context.ProgramUniform1(Handle, loc, worldSize);

		}



		public void SetShadowCascadeCount(int count)

		{

			SilkGl.Context.ProgramUniform1(Handle, uShadowCascadeCountLocation, count);

		}



		public void SetShadowStrength(float strength)

		{

			SilkGl.Context.ProgramUniform1(Handle, uShadowStrengthLocation, strength);

		}



		public void SetShadowSmooth(bool smooth)

		{

			if (uShadowSmoothLocation != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowSmoothLocation, smooth ? 1 : 0);

		}



		public void SetShadowFilterRadius(float radius)

		{

			if (uShadowFilterRadiusLocation != -1) SilkGl.Context.ProgramUniform1(Handle, uShadowFilterRadiusLocation, radius);

		}



		public void SetCurrentViewMatrix(Matrix4D viewMatrix)

		{

			Matrix4 matrix = ConvertToMatrix4(viewMatrix);

			SilkGl.Context.ProgramUniformMatrix4(Handle, uCurrentViewMatrixLocation, false, ref matrix);

		}



		/// <summary>Selects whether the vertex shader should read the per-instance matrix block (via gl_InstanceID) instead of the uniform modelview matrix.</summary>

		public void SetInstanced(bool enabled)

		{

			if (uInstancedLocation != -1)

			{

				SilkGl.Context.ProgramUniform1(Handle, uInstancedLocation, enabled ? 1 : 0);

			}

		}

		#endregion

	}

}

