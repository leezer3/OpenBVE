using System;
using System.Collections.Generic;
using LibRender2.Objects;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Textures;
using Silk.NET.OpenGL;
using Shader = LibRender2.Shaders.Shader;

namespace LibRender2.ShadowMapping
{
	/// <summary>
	/// Manages the Cascaded Shadow Mapping (CSM) system, including depth passes and shader binding.
	/// </summary>
	public class Shadows
	{
		private readonly BaseRenderer renderer;

		/// <summary>The shadow map textures and framebuffers.</summary>
		internal CascadedShadowMap Map;
		/// <summary>The math engine for computing cascade frustums and matrices.</summary>
		internal CascadedShadowCaster Caster;
		/// <summary>The shader used for rendering the shadow depth pass.</summary>
		internal ShadowDepthShader DepthShader;

		/// <summary>Whether shadows are currently active.</summary>
		public bool Enabled;
		/// <summary>The current darkness of the shadows (0.0 to 1.0).</summary>
		public float Strength;

		// Reference tuning for ComputeEffectiveFilterRadius: Medium preset (300m / 3 cascades) with 2048px maps.
		private const double ReferenceDistPerCascade = 100.0;
		private const double ReferenceResolution = 2048.0;
		private const double MinDistFactor = 0.7;
		private const double MaxDistFactor = 1.8;
		private const double MinResFactor = 0.7;
		private const double MaxResFactor = 1.4;
		private const double MinFilterRadius = 0.5;
		private const double MaxFilterRadius = 3.0;
		private const float MinNormalBiasTexels = 0.0f;
		private const float MaxNormalBiasTexels = 4.0f;

		public Shadows(BaseRenderer renderer)
		{
			this.renderer = renderer;
		}

		/// <summary>
		/// Initializes (or reinitializes) shadow mapping from current options.
		/// </summary>
		public void Initialize()
		{
			var opts = renderer.currentOptions;

			if (opts.ShadowResolution == ShadowMapResolution.Off)
			{
				Dispose();
				Enabled = false;
				renderer.fileSystem.AppendToLogFile("[CSM] Shadows disabled by user setting.");
				return;
			}

			int resolution = Math.Max(1, (int)opts.ShadowResolution);
			int cascadeCount = (int)opts.ShadowCascades;
			bool autoResolution = opts.ShadowAutoCascadeResolution;
			double shadowDistance = opts.ShadowDrawDistance == ShadowDistance.ViewingDistance ? opts.ViewingDistance : (double)(int)opts.ShadowDrawDistance;
			shadowDistance = Math.Max(1.0, shadowDistance);
			Strength = (float)opts.ShadowStrength;

			try
			{
				if (Map == null)
				{
					Map = new CascadedShadowMap(cascadeCount, resolution, autoResolution);
				}
				else
				{
					Map.Resize(cascadeCount, resolution, autoResolution);
				}

				if (Caster == null || cascadeCount != Caster.CascadeCount)
				{
					Caster = new CascadedShadowCaster(cascadeCount);
				}

				Caster.ShadowDistance = shadowDistance;
				Caster.Resolution = resolution;
				Caster.Resolutions = Map.Resolutions;
				Caster.SplitLambda = 0.75;
				Caster.DepthMargin = 40.0;

				if (DepthShader == null)
				{
					DepthShader = new ShadowDepthShader(renderer, "shadow_depth", "shadow_depth", true);
				}

				Enabled = true;
				string cascadeResolutions = string.Join(", ", Map.Resolutions);
				renderer.fileSystem.AppendToLogFile($"[CSM] Initialized: {cascadeCount} cascades [{cascadeResolutions}] (auto={autoResolution}), distance={shadowDistance}m, strength={Strength:P0}");
			}
			catch (Exception ex)
			{
				renderer.fileSystem.AppendToLogFile($"[CSM] Init failed: {ex.Message}");
				Enabled = false;
				SilkGl.Context.GetError();
			}
		}

		/// <summary>
		/// Performs the shadow depth pass for all cascades.
		/// </summary>
		public void RenderPass()
		{
			renderer.ShadowDrawCalls = 0;
			renderer.ShadowFallbackDrawCalls = 0;
			renderer.ShadowInstancedDrawCalls = 0;

			if (!Enabled || Map == null || Caster == null || DepthShader == null)
			{
				return;
			}

			// 1. Get light direction pointing FROM the sun TOWARD the scene
			// Sun position is in OpenBVE coordinates (X: right, Y: up, Z: backward)
			// Light direction needs to be negated for some components to match the shadow math.
			Vector3 lightDir = new Vector3(
				-renderer.Lighting.OptionLightPosition.X,
				-renderer.Lighting.OptionLightPosition.Y,
				renderer.Lighting.OptionLightPosition.Z
			);

			if (lightDir.IsNullVector())
			{
				return;
			}

			// 2. Update cascade matrices
			// NOTE: We pass renderer.CurrentViewMatrix here which reflects the camera's rotation.
			// The Caster will use this to align the shadow frustums with the view direction.
			Caster.Resolutions = Map.Resolutions;
			if (renderer.currentOptions.ShadowDrawDistance == ShadowDistance.ViewingDistance)
			{
				Caster.ShadowDistance = renderer.currentOptions.ViewingDistance;
			}
			Caster.Update(lightDir, renderer.CurrentViewMatrix, renderer.CurrentProjectionMatrix, 0.1, renderer.Camera.VerticalViewingAngle, renderer.Screen.AspectRatio);

			// 3. Setup state for depth pass
			renderer.CurrentShader?.Deactivate();
			DepthShader.Activate();
			SilkGl.Context.Enable(EnableCap.DepthTest);
			SilkGl.Context.DepthFunc(DepthFunction.Less);
			if (renderer.OptionBackFaceCulling)
			{
				SilkGl.Context.Enable(EnableCap.CullFace);
				SilkGl.Context.CullFace(TriangleFace.Front); // OpenBVE culls Front faces by default
			}
			else
			{
				SilkGl.Context.Disable(EnableCap.CullFace);
			}
			SilkGl.Context.DepthMask(true);
			DepthShader.SetTexture(0);

			for (int i = 0; i < Caster.CascadeCount; i++)
			{
				Map.BindCascadeForWriting(i);
				SilkGl.Context.Clear(ClearBufferMask.DepthBufferBit);
				DepthShader.SetLightSpaceMatrix(Caster.LightSpaceMatrices[i]);

				lock (renderer.VisibleObjects.LockObject)
				{
					int lastVAO = -1;
					/*
					 * Culling Per-Cascade:
					 * Distant objects don't need to be rendered into near-field high-res shadow maps.
					 * We use a safety margin (150m) to catch long shadows from tall objects.
					 */
					double maxDistance = renderer.currentOptions.ShadowFilterCascades ? Caster.SplitDistances[i] + 150.0 : double.MaxValue;
					double maxDistanceSquared = maxDistance * maxDistance;

					renderer.RenderShadowFaces(DepthShader, renderer.VisibleObjects.OpaqueFaces, maxDistanceSquared, ref lastVAO);
					renderer.RenderShadowFaces(DepthShader, renderer.VisibleObjects.AlphaFaces, maxDistanceSquared, ref lastVAO);
				}
				Map.Unbind();
			}

			// 4. Restore state
			SilkGl.Context.DepthFunc(DepthFunction.Lequal);
			SilkGl.Context.CullFace(TriangleFace.Front);
			renderer.UpdateGlViewport();
			// Shadow pass corrupts the GL texture state, so ensure we null it out
			// so the next render pass re-binds what it needs.
			renderer.LastBoundTexture = null;
		}

		/// <summary>
		/// Renders a collection of faces while minimizing VAO and texture state switches.
		/// </summary>
		/// <param name="faces">The faces to render.</param>
		/// <param name="lastVAO">A reference to the last bound VAO handle, to avoid redundant binds.</param>
		private void RenderFaces(IEnumerable<FaceState> faces, ref int lastVAO)
		{
			RenderFacesFiltered(faces, ref lastVAO, double.MaxValue);
		}

		/// <summary>
		/// Renders a collection of faces filtered by distance to optimize per-cascade draw calls.
		/// </summary>
		/// <param name="faces">The faces to render.</param>
		/// <param name="lastVAO">A reference to the last bound VAO handle, to avoid redundant binds.</param>
		/// <param name="maxDistanceSquared">The squared maximum distance from camera for an object to cast shadows into this cascade.</param>
		private void RenderFacesFiltered(IEnumerable<FaceState> faces, ref int lastVAO, double maxDistanceSquared)
		{
			Vector3 cameraPos = renderer.Camera.AbsolutePosition;

			foreach (var face in faces)
			{
				if (face.Object.Prototype.Mesh.VAO == null || face.Object.DisableShadowCasting)
				{
					continue;
				}

				ObjectState state = face.Object;

				// Per-cascade distance culling
				if (maxDistanceSquared < double.MaxValue)
				{
					double dx = state.WorldPosition.X - cameraPos.X;
					double dy = state.WorldPosition.Y - cameraPos.Y;
					double dz = state.WorldPosition.Z - cameraPos.Z;

					if (dx * dx + dy * dy + dz * dz > maxDistanceSquared)
					{
						continue;
					}
				}

				DepthShader.SetModelMatrix(state.ModelMatrix * renderer.Camera.TranslationMatrix);
				DepthShader.SetTextureMatrix(state.TextureTranslation);

				var material = face.Object.Prototype.Mesh.Materials[face.Face.Material];
				if ((material.Flags & MaterialFlags.NoShadow) != 0 || material.BlendMode == MeshMaterialBlendMode.Additive)
				{
					continue;
				}
				if (material.DaytimeTexture != null && renderer.currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))
				{
					SilkGl.Context.ActiveTexture(TextureUnit.Texture0);
					SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);
					DepthShader.SetHasTexture(true);
				}
				else
				{
					DepthShader.SetHasTexture(false);
				}

				DepthShader.SetAlphaCutoff(0.5f);
				DepthShader.SetMaterialAlpha(material.Color.A / 255.0f);
				DepthShader.SetMaterialFlags(material.Flags);
				
				if (state.Matricies != null && state.Matricies.Length > 0)
				{
					DepthShader.SetCurrentAnimationMatricies(state);
					SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 0, state.MatrixBufferIndex);
				}

				VertexArrayObject vao = (VertexArrayObject)face.Object.Prototype.Mesh.VAO;
				if (vao.handle != lastVAO)
				{
					vao.Bind();
					lastVAO = vao.handle;
				}
				if (renderer.OptionBackFaceCulling)
				{
					if ((face.Face.Flags & FaceFlags.Face2Mask) != 0)
					{
						// Double-sided faces (Face2) must not be culled to ensure they cast shadows from both sides
						SilkGl.Context.Disable(EnableCap.CullFace);
					}
					else
					{
						SilkGl.Context.Enable(EnableCap.CullFace);
					}
				}
				PrimitiveType drawMode = renderer.GetPrimitiveType(face.Face.Flags);
				vao.Draw(drawMode, face.Face.IboStartIndex, face.Face.IboCount);
			}
		}

		/// <summary>
		/// Binds shadow data to the main scene shader.
		/// </summary>
		public void Bind(Shader shader)
		{
			if (!Enabled || Map == null || Caster == null)
			{
				shader.SetShadowEnabled(false);
				// To satisfy strict OpenGL drivers, always bind something to the shadow map units
				// even if shadow is disabled, to avoid "sampler collision" errors.
				for (int i = 0; i < 4; i++)
				{
					SilkGl.Context.ActiveTexture(TextureUnit.Texture4 + i);
					SilkGl.Context.BindTexture(TextureTarget.Texture2D, renderer.nullDepthMap);
				}
				SilkGl.Context.ActiveTexture(TextureUnit.Texture0);
				return;
			}

			shader.Activate();
			shader.SetShadowEnabled(true);
			shader.SetShadowStrength((float)renderer.currentOptions.ShadowStrength);
			shader.SetShadowSmooth(renderer.currentOptions.ShadowSmooth);
			shader.SetShadowFilterRadius(ComputeEffectiveFilterRadius());
			shader.SetCurrentViewMatrix(renderer.CurrentViewMatrix);

			Map.BindAllCascadesForReading(TextureUnit.Texture4);

			int cascadeCount = Caster.CascadeCount;
			// Normal bias is in Unity-style texel units (typical 0.3-1.0). Clamp so a stale
			// config (old 2.0x multiplier default) can't detach shadows catastrophically.
			float normalBiasTexels = Math.Max(MinNormalBiasTexels, Math.Min(MaxNormalBiasTexels, (float)renderer.currentOptions.ShadowNormalBias));
			for (int i = 0; i < cascadeCount; i++)
			{
				shader.SetCascadeLightSpaceMatrix(i, Caster.LightSpaceMatrices[i]);
				shader.SetCascadeShadowMapUnit(i, 4 + i);
				// Split distance = the view-space Z where this cascade ends.
				shader.SetShadowSplitDistance(i, (float)Caster.SplitDistances[i]);
				shader.SetCascadeBias(i, Caster.CascadeBiases[i] + (float)renderer.currentOptions.ShadowBias);
				shader.SetNormalBias(i, normalBiasTexels);
				shader.SetTexelWorldSize(i, Caster.TexelWorldSizes[i]);
			}

			for (int i = cascadeCount; i < 4; i++)
			{
				shader.SetShadowSplitDistance(i, 0.0f);
				shader.SetTexelWorldSize(i, cascadeCount > 0 ? Caster.TexelWorldSizes[cascadeCount - 1] : 0.05f);
			}
			shader.SetShadowCascadeCount(cascadeCount);
		}

		/// <summary>
		/// Auto-scales the filter radius by cascade count, shadow distance and resolution
		/// so softness stays perceptually consistent: far distance / few cascades / high res → slightly larger texel radius.
		/// </summary>
		private float ComputeEffectiveFilterRadius()
		{
			double baseRadius = renderer.currentOptions.ShadowFilterRadius;

			double shadowDist = renderer.currentOptions.ShadowDrawDistance == ShadowDistance.ViewingDistance
				? renderer.currentOptions.ViewingDistance
				: (double)(int)renderer.currentOptions.ShadowDrawDistance;
			int optCascadeCount = Math.Max(1, (int)renderer.currentOptions.ShadowCascades);
			int res = Math.Max(512, (int)renderer.currentOptions.ShadowResolution);

			double actualDistPerCascade = shadowDist / optCascadeCount;
			double distFactor = Math.Sqrt(actualDistPerCascade / ReferenceDistPerCascade);
			distFactor = Math.Max(MinDistFactor, Math.Min(MaxDistFactor, distFactor));

			double resFactor = Math.Sqrt((double)res / ReferenceResolution);
			resFactor = Math.Max(MinResFactor, Math.Min(MaxResFactor, resFactor));

			double effectiveRadius = baseRadius * distFactor * resFactor;
			effectiveRadius = Math.Max(MinFilterRadius, Math.Min(MaxFilterRadius, effectiveRadius));
			return (float)effectiveRadius;
		}

		/// <summary>
		/// Disposes shadow resources.
		/// </summary>
		public void Dispose()
		{
			Map?.Dispose();
			Map = null;
			DepthShader?.Dispose();
			DepthShader = null;
			Caster = null;
			Enabled = false;
		}
	}
}
