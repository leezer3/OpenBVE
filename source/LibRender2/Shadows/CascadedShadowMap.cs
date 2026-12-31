using System;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;

namespace LibRender2.ShadowMapping
{
    /// <summary>
    /// Manages multiple depth-only FBOs for Cascaded Shadow Mapping.
    /// Each cascade gets its own FBO and depth texture; resolutions may taper with distance.
    /// </summary>
    public class CascadedShadowMap : IDisposable
    {
        /// <summary>Number of cascades (shadow splits).</summary>
        public int CascadeCount { get; private set; }

        /// <summary>Base (highest) shadow map resolution requested for the nearest cascade.</summary>
        public int Resolution { get; private set; }

        /// <summary>Per-cascade shadow map resolutions (near cascades are sharper, far cascades cheaper).</summary>
        public int[] Resolutions { get; private set; }

        /// <summary>Per-cascade FBO handles.</summary>
        public int[] FBOs { get; private set; }

        /// <summary>Per-cascade depth texture handles.</summary>
        public int[] DepthTextures { get; private set; }

        /// <summary>
        /// Creates cascaded shadow maps.
        /// </summary>
        /// <param name="cascadeCount">Number of cascades (typically 3 or 4).</param>
        /// <param name="resolution">Base resolution of the nearest cascade's depth texture.</param>
        /// <param name="autoResolution">Whether farther cascades use progressively lower resolutions.</param>
        public CascadedShadowMap(int cascadeCount = 3, int resolution = 2048, bool autoResolution = true)
        {
            CascadeCount = cascadeCount;
            Resolution = resolution;
            Resolutions = BuildResolutions(cascadeCount, resolution, autoResolution);
            FBOs = new int[cascadeCount];
            DepthTextures = new int[cascadeCount];

            for (int i = 0; i < cascadeCount; i++)
            {
                CreateCascade(i);
            }
        }

        /// <summary>
        /// Recreates all cascade FBOs/textures with a new cascade count and resolution.
        /// Call this when the user changes shadow settings.
        /// </summary>
        /// <param name="newCascadeCount">New number of cascades.</param>
        /// <param name="newResolution">Base resolution of the nearest cascade.</param>
        /// <param name="autoResolution">Whether farther cascades use progressively lower resolutions.</param>
        public void Resize(int newCascadeCount, int newResolution, bool autoResolution = true)
        {
            // Dispose old resources
            Dispose();

            // Reallocate
            CascadeCount = newCascadeCount;
            Resolution = newResolution;
            Resolutions = BuildResolutions(newCascadeCount, newResolution, autoResolution);
            FBOs = new int[newCascadeCount];
            DepthTextures = new int[newCascadeCount];

            for (int i = 0; i < newCascadeCount; i++)
            {
                CreateCascade(i);
            }

            Console.WriteLine(
                $"[CSM] Resized to {newCascadeCount} cascades at {newResolution}×{newResolution}");
        }

        private void CreateCascade(int index)
        {
            // Generate depth texture
            DepthTextures[index] = (int)SilkGl.Context.GenTexture();
            SilkGl.Context.BindTexture(TextureTarget.Texture2D, DepthTextures[index]);
            int cascadeResolution = Resolutions[index];
            SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0,
                InternalFormat.DepthComponent24,
                cascadeResolution, cascadeResolution, 0,
                PixelFormat.DepthComponent, PixelType.UnsignedInt, IntPtr.Zero);
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToBorder);
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToBorder);
            // Anything outside the shadow map reads as "fully lit"
            float[] borderColor = { 1.0f, 1.0f, 1.0f, 1.0f };
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureBorderColor, borderColor);
            // Enable hardware PCF (compare mode)
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureCompareMode,
                (int)TextureCompareMode.CompareRefToTexture);
            SilkGl.Context.TexParameter(TextureTarget.Texture2D,
                TextureParameterName.TextureCompareFunc,
                (int)GLEnum.Lequal);
            SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);

            // Generate FBO
            FBOs[index] = (int)SilkGl.Context.GenFramebuffer();
            SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, FBOs[index]);
            SilkGl.Context.FramebufferTexture2D(FramebufferTarget.Framebuffer,
                FramebufferAttachment.DepthAttachment,
                TextureTarget.Texture2D, DepthTextures[index], 0);
            SilkGl.Context.DrawBuffer(DrawBufferMode.None);
            SilkGl.Context.ReadBuffer(ReadBufferMode.None);

            var status = SilkGl.Context.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
            if (status != GLEnum.FramebufferComplete)
            {
                Console.Error.WriteLine(
                    $"[CSM] Cascade {index} FBO incomplete: {status}");
            }

            SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        }

        /// <summary>Binds a specific cascade's FBO for depth writing.</summary>
        public void BindCascadeForWriting(int cascadeIndex)
        {
            SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, FBOs[cascadeIndex]);
            SilkGl.Context.Viewport(0, 0, Resolutions[cascadeIndex], Resolutions[cascadeIndex]);
        }

        /// <summary>Unbinds shadow FBO.</summary>
        public void Unbind()
        {
            SilkGl.Context.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        }

        /// <summary>
        /// Binds all cascade depth textures sequentially starting from the given texture unit.
        /// E.g., if baseUnit = TextureUnit.Texture4, cascade 0 → unit 4, cascade 1 → unit 5, etc.
        /// </summary>
        public void BindAllCascadesForReading(TextureUnit baseUnit)
        {
            for (int i = 0; i < CascadeCount; i++)
            {
                SilkGl.Context.ActiveTexture(baseUnit + i);
                SilkGl.Context.BindTexture(TextureTarget.Texture2D, DepthTextures[i]);
            }
            // Restore active texture to 0 so normal rendering isn't affected
            SilkGl.Context.ActiveTexture(TextureUnit.Texture0);
        }

        /// <summary>
        /// When autoResolution is enabled, near cascades keep the requested resolution and
        /// farther cascades step down to cut fill rate. Otherwise every cascade uses the
        /// full requested resolution.
        /// </summary>
        private static int[] BuildResolutions(int cascadeCount, int baseResolution, bool autoResolution)
        {
            int[] resolutions = new int[cascadeCount];
            for (int i = 0; i < cascadeCount; i++)
            {
                int scale = autoResolution ? (i == 0 ? 1 : (i == 1 ? 2 : 4)) : 1;
                int resolution = baseResolution / scale;
                if (resolution < 512)
                {
                    resolution = 512;
                }
                resolutions[i] = resolution;
            }
            return resolutions;
        }

        public void Dispose()
        {
            for (int i = 0; i < CascadeCount; i++)
            {
                if (FBOs[i] != 0)
                {
                    SilkGl.Context.DeleteFramebuffer(FBOs[i]);
                    FBOs[i] = 0;
                }
                if (DepthTextures[i] != 0)
                {
                    SilkGl.Context.DeleteTexture(DepthTextures[i]);
                    DepthTextures[i] = 0;
                }
            }
        }
    }
}
