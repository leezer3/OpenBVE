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

namespace OpenBveApi.Graphics
{
		/// <summary>The spatial upscaler applied to the 3D world rendering</summary>
		public enum UpscalerMode
		{
				/// <summary>No upscaling - the world renders at native resolution (classic behavior)</summary>
				Off = 0,
				/// <summary>AMD FidelityFX Super Resolution 1.0 - two-pass EASU + RCAS</summary>
				Fsr1 = 1,
				/// <summary>Qualcomm Snapdragon Game Super Resolution v1 - single pass edge-direction aware Lanczos upscaling</summary>
				/// <remarks>Value 3 is preserved so existing options files stay compatible.</remarks>
				Sgsr1 = 3
		}

		/// <summary>
		/// The internal render resolution (upscaler quality preset) as a percentage of
		/// the window size. The upscaler then produces the native resolution output.
		/// The names and percentages follow the recommendations of the respective
		/// upscaler vendors (AMD FSR, Qualcomm SGSR).
		/// </summary>
		public enum UpscalerQuality
		{
				/// <summary>50% internal resolution (2.0x upscale) - official AMD preset</summary>
				Performance = 0,
				/// <summary>59% internal resolution (1.7x upscale) - official AMD preset</summary>
				Balanced = 1,
				/// <summary>67% internal resolution (1.5x upscale) - official AMD preset</summary>
				Quality = 2,
				/// <summary>100% internal resolution (1.0x, sharpening only) - official AMD "Native AA" preset</summary>
				NativeAA = 3,
				/// <summary>77% internal resolution (1.3x upscale) - official AMD preset</summary>
				UltraQuality = 4,
				/// <summary>33% internal resolution (3.0x upscale) - official AMD preset</summary>
				UltraPerformance = 6
		}


		/// <summary>UI index mapping for the remaining upscaler modes.</summary>
		public static class UpscalerModeUi
		{
			private static readonly UpscalerMode[] Values = { UpscalerMode.Off, UpscalerMode.Fsr1, UpscalerMode.Sgsr1 };

			public static int ToIndex(UpscalerMode mode)
			{
				for (int i = 0; i < Values.Length; i++)
				{
					if (Values[i] == mode)
					{
						return i;
					}
				}
				return 0;
			}

			public static UpscalerMode FromIndex(int index)
			{
				return index >= 0 && index < Values.Length ? Values[index] : UpscalerMode.Off;
			}
		}

		/// <summary>
		/// Vendor-recommended quality preset tables for each upscaler mode.
		///
		/// AMD FSR 1.0 official space modes (FidelityFX Super Resolution 1.0 whitepaper):
		///   Native AA 100%, Ultra Quality 77% (1.3x), Quality 67% (1.5x),
		///   Balanced 59% (1.7x), Performance 50% (2.0x), Ultra Performance 33% (3.0x).
		///
		/// Qualcomm does not publish named presets for SGSR v1 (the algorithm supports
		/// arbitrary ratios); the AMD FSR-style table is used for consistency.
		/// </summary>
		public static class UpscalerPresets
		{
				/// <summary>Quality presets shared by both upscalers, ordered from highest quality to highest performance</summary>
				private static readonly UpscalerQuality[] Presets =
				{
						UpscalerQuality.NativeAA,
						UpscalerQuality.UltraQuality,
						UpscalerQuality.Quality,
						UpscalerQuality.Balanced,
						UpscalerQuality.Performance,
						UpscalerQuality.UltraPerformance
				};

				/// <summary>Returns the quality presets used by the upscaler menus and dialogs</summary>
				public static UpscalerQuality[] GetQualities(UpscalerMode mode)
				{
						return Presets;
				}

				/// <summary>Returns the preset labels (including percentages) for the given upscaler mode</summary>
				public static string[] GetLabels(UpscalerMode mode)
				{
						UpscalerQuality[] list = GetQualities(mode);
						string[] labels = new string[list.Length];
						for (int i = 0; i < list.Length; i++)
						{
								labels[i] = GetDefaultLabel(list[i]);
						}
						return labels;
				}

				/// <summary>The nominal internal render resolution fraction for a preset (1.0 = native), using exact vendor ratios</summary>
				public static double GetRenderScale(UpscalerQuality quality)
				{
						switch (quality)
						{
								case UpscalerQuality.UltraQuality: return 1.0 / 1.3;
								case UpscalerQuality.Quality: return 1.0 / 1.5;
								case UpscalerQuality.Balanced: return 1.0 / 1.7;
								case UpscalerQuality.Performance: return 0.50;
								case UpscalerQuality.UltraPerformance: return 1.0 / 3.0;
								case UpscalerQuality.NativeAA: return 1.00;
								default: return 1.0 / 1.5;
						}
				}

				/// <summary>
				/// Minimum internal render dimensions (pixels) for a preset before the effective scale
				/// is raised. Chosen so the nominal ratios are unchanged at 720p and 1080p outputs, while
				/// smaller windows never render below a sensible input resolution (and fall back to native
				/// resolution rather than stretching or rendering an excessively small image).
				/// </summary>
				public static void GetMinimumInputSize(UpscalerQuality quality, out int minWidth, out int minHeight)
				{
						switch (quality)
						{
								case UpscalerQuality.UltraQuality: minWidth = 960; minHeight = 540; break;
								case UpscalerQuality.Quality: minWidth = 854; minHeight = 480; break;
								case UpscalerQuality.Balanced: minWidth = 768; minHeight = 432; break;
								case UpscalerQuality.Performance:
								case UpscalerQuality.UltraPerformance: minWidth = 640; minHeight = 360; break;
								default: minWidth = 0; minHeight = 0; break;
						}
				}

				/// <summary>
				/// The effective internal render scale for a preset at the given window size, after applying
				/// the per-preset minimum input resolution and clamping to native resolution. Uses a single
				/// uniform scale for both axes so the rendered image is never stretched, and falls back to
				/// native resolution (sharpening only) when the window is too small for an upscaled input.
				/// </summary>
				public static double GetEffectiveRenderScale(UpscalerQuality quality, int windowWidth, int windowHeight)
				{
						double scale = System.Math.Min(1.0, GetRenderScale(quality));
						if (windowWidth <= 0 || windowHeight <= 0)
						{
								return scale;
						}

						GetMinimumInputSize(quality, out int minWidth, out int minHeight);
						scale = System.Math.Max(scale, minWidth / (double)windowWidth);
						scale = System.Math.Max(scale, minHeight / (double)windowHeight);
						return System.Math.Min(1.0, scale);
				}

				/// <summary>The untranslated English label of a preset, including the official percentage</summary>
				public static string GetDefaultLabel(UpscalerQuality quality)
				{
						switch (quality)
						{
								case UpscalerQuality.NativeAA: return "Native AA (100%)";
								case UpscalerQuality.UltraQuality: return "Ultra Quality (77%)";
								case UpscalerQuality.Quality: return "Quality (67%)";
								case UpscalerQuality.Balanced: return "Balanced (59%)";
								case UpscalerQuality.Performance: return "Performance (50%)";
								case UpscalerQuality.UltraPerformance: return "Ultra Performance (33%)";
								default: return "Quality (67%)";
						}
				}

				/// <summary>
				/// Snaps a quality preset to the nearest preset allowed by the given mode.
				/// Used when switching upscalers.
				/// </summary>
				public static UpscalerQuality SnapToMode(UpscalerMode mode, UpscalerQuality quality)
				{
						UpscalerQuality[] allowed = GetQualities(mode);
						double scale = GetRenderScale(quality);
						UpscalerQuality best = allowed[0];
						double bestDistance = double.MaxValue;
						foreach (UpscalerQuality candidate in allowed)
						{
								double distance = System.Math.Abs(GetRenderScale(candidate) - scale);
								if (distance < bestDistance)
								{
										bestDistance = distance;
										best = candidate;
								}
						}
						return best;
				}
		}
}
