using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Formats.OpenBve;
using OpenBveApi;
using OpenBveApi.Graphics;
using Path = OpenBveApi.Path;

namespace RouteViewer
{
	/// <summary>Holds the program specific options</summary>
	internal class Options : BaseOptions
	{
		private ObjectOptimizationMode objectOptimizationMode;

		internal bool LoadingProgressBar;
		internal bool LoadingLogo;
		internal bool LoadingBackground;
		internal string RouteSearchDirectory;
		internal int FPSLimit;

		/// <summary>
		/// The mode of optimization to be performed on an object
		/// </summary>
		internal ObjectOptimizationMode ObjectOptimizationMode
		{
			get => objectOptimizationMode;
			set
			{
				objectOptimizationMode = value;

				switch (value)
				{
					case ObjectOptimizationMode.None:
						ObjectOptimizationBasicThreshold = 0;
						break;
					case ObjectOptimizationMode.Low:
						ObjectOptimizationBasicThreshold = 1000;
						break;
					case ObjectOptimizationMode.High:
						ObjectOptimizationBasicThreshold = 10000;
						break;
				}
			}
		}

		internal Options()
		{
			VerticalSynchronization = true;
			FPSLimit = 0;
			ObjectOptimizationMode = ObjectOptimizationMode.Low;
			ViewingDistance = 600;
			SoundNumber = 16;
		}

		public override void Save(string fileName)
		{
			try
			{
				CultureInfo Culture = CultureInfo.InvariantCulture;
				System.Text.StringBuilder Builder = new System.Text.StringBuilder();
				Builder.AppendLine("; Options");
				Builder.AppendLine("; =======");
				Builder.AppendLine("; This file was automatically generated. Please modify only if you know what you're doing.");
				Builder.AppendLine("; Route Viewer specific options file");
				Builder.AppendLine();
				Builder.AppendLine("[display]");
				Builder.AppendLine("vsync = " + (VerticalSynchronization ? "true" : "false"));
				Builder.AppendLine("fpslimit = " + FPSLimit.ToString(Culture));
				Builder.AppendLine("windowWidth = " + Program.Renderer.Screen.Width.ToString(Culture));
				Builder.AppendLine("windowHeight = " + Program.Renderer.Screen.Height.ToString(Culture));
				Builder.AppendLine("viewingdistance = " + ViewingDistance);
				Builder.AppendLine("nearclipbase = " + NearClipBase.ToString(Culture));
				Builder.AppendLine("quadleafsize = " + QuadTreeLeafSize);
				Builder.AppendLine();
				Builder.AppendLine("[quality]");
				Builder.AppendLine("interpolation = " + Interpolation);
				Builder.AppendLine("anisotropicfilteringlevel = " + AnisotropicFilteringLevel.ToString(Culture));
				Builder.AppendLine("antialiasinglevel = " + AntiAliasingLevel.ToString(Culture));
				Builder.AppendLine("transparencyMode = " + ((int)TransparencyMode).ToString(Culture));
				Builder.AppendLine("viewingdistance = " + ViewingDistance);
				Builder.AppendLine("nearclipbase = " + NearClipBase.ToString(Culture));
				Builder.AppendLine("quadleafsize = " + QuadTreeLeafSize);
				Builder.AppendLine("shadowresolution = " + (int)ShadowResolution);
				Builder.AppendLine("shadowdrawdistance = " + ShadowDrawDistance);
				Builder.AppendLine("shadowcascades = " + (int)ShadowCascades);
				Builder.AppendLine("shadowstrength = " + ShadowStrength.ToString("0.00", Culture));
				Builder.AppendLine("shadowbias = " + ShadowBias.ToString("0.000000", Culture));
				Builder.AppendLine("shadownormalbias = " + ShadowNormalBias.ToString("0.00", Culture));
				Builder.AppendLine("shadowfiltercascades = " + (ShadowFilterCascades ? "true" : "false"));
				Builder.AppendLine("shadowsmooth = " + (ShadowSmooth ? "true" : "false"));
				Builder.AppendLine("shadowautocascaderesolution = " + (ShadowAutoCascadeResolution ? "true" : "false"));
				Builder.AppendLine("shadowfilterradius = " + ShadowFilterRadius.ToString(Culture));
				Builder.AppendLine("lightazimuth = " + LightAzimuth.ToString(Culture));
				Builder.AppendLine("lightelevation = " + LightElevation.ToString(Culture));
				Builder.AppendLine("upscalermode = " + (int)UpscalerMode);
				Builder.AppendLine("upscalerquality = " + (int)UpscalerQuality);
				Builder.AppendLine("upscalersharpnessfsr = " + UpscalerSharpnessFsr.ToString("0.00", Culture));
				Builder.AppendLine("upscalersharpnessnis = " + UpscalerSharpnessNis.ToString("0.00", Culture));
				Builder.AppendLine("upscalersharpnesssgsr = " + UpscalerSharpnessSgsr.ToString("0.00", Culture));
				Builder.AppendLine("upscalerdenoise = " + (UpscalerDenoise ? "true" : "false"));
				Builder.AppendLine();
				Builder.AppendLine("[loading]");
				Builder.AppendLine("showlogo = " + (LoadingLogo ? "true" : "false"));
				Builder.AppendLine("showprogressbar = " + (LoadingProgressBar ? "true" : "false"));
				Builder.AppendLine("showbackground = " + (LoadingBackground ? "true" : "false"));
			Builder.AppendLine("[objectOptimization]");
			Builder.AppendLine($"mode = {ObjectOptimizationMode}");
			Builder.AppendLine();
			Builder.AppendLine("[parsers]");
			Builder.AppendLine("xObject = " + (int)CurrentXParser);
			Builder.AppendLine("objObject = " + (int)CurrentObjParser);
			Builder.AppendLine();
			Builder.AppendLine("[Folders]");
				Builder.AppendLine($"routesearch = {RouteSearchDirectory}");
				File.WriteAllText(fileName, Builder.ToString(), new System.Text.UTF8Encoding(true));
			}
			catch
			{
				MessageBox.Show("An error occured whilst saving the options to disk." + Environment.NewLine +
								"Please check you have write permission.");
			}
		}

		internal static void LoadOptions()
		{
			Interface.CurrentOptions = new Options();
			string optionsFolder = Path.CombineDirectory(Program.FileSystem.SettingsFolder, "1.5.0");
			if (!Directory.Exists(optionsFolder))
			{
				Directory.CreateDirectory(optionsFolder);
			}
			string configFile = Path.CombineFile(optionsFolder, "options_rv.cfg");
			if (!File.Exists(configFile))
			{
				//Attempt to load and upgrade a prior configuration file
				string assemblyFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
				configFile = Path.CombineFile(Path.CombineDirectory(Path.CombineDirectory(assemblyFolder, "UserData"), "Settings"), "options_rv.cfg");

				if (!File.Exists(configFile))
				{
					//If no route viewer specific configuration file exists, then try the main OpenBVE configuration file
					//Write out to a new Route Viewer specific file though
					configFile = Path.CombineFile(Program.FileSystem.SettingsFolder, "1.5.0/options.cfg");
				}
			}

			if (File.Exists(configFile))
			{
				ConfigFile<OptionsSection, OptionsKey> cfg = new ConfigFile<OptionsSection, OptionsKey>(File.ReadAllLines(configFile, new System.Text.UTF8Encoding()), configFile, Program.CurrentHost);

				while (cfg.RemainingSubBlocks > 0)
				{
					Block<OptionsSection, OptionsKey> block = cfg.ReadNextBlock();
					switch (block.Key)
					{
						case OptionsSection.Display:
							block.TryGetValue(OptionsKey.WindowWidth, ref Interface.CurrentOptions.WindowWidth, NumberRange.Positive);
							block.TryGetValue(OptionsKey.WindowHeight, ref Interface.CurrentOptions.WindowHeight, NumberRange.Positive);
							block.GetValue(OptionsKey.VSync, out Interface.CurrentOptions.VerticalSynchronization);
							block.GetValue(OptionsKey.FPSLimit, out Interface.CurrentOptions.FPSLimit);
							if (Interface.CurrentOptions.FPSLimit < 0)
							{
								Interface.CurrentOptions.FPSLimit = 0;
							}
							block.TryGetValue(OptionsKey.ViewingDistance, ref Interface.CurrentOptions.ViewingDistance, NumberRange.Positive);
							block.TryGetValue(OptionsKey.QuadLeafSize, ref Interface.CurrentOptions.QuadTreeLeafSize, NumberRange.Positive);
							block.TryGetValue(OptionsKey.NearClipBase, ref Interface.CurrentOptions.NearClipBase, NumberRange.Positive);
							// ensure viewing distance is greater than the near clipping plane to avoid rendering issues
							if (Interface.CurrentOptions.ViewingDistance <= Interface.CurrentOptions.NearClipBase)

							{
								Interface.CurrentOptions.ViewingDistance = (int)Math.Ceiling(Interface.CurrentOptions.NearClipBase) + 1;
							}

							break;
						case OptionsSection.Quality:
							block.GetEnumValue(OptionsKey.Interpolation, out Interface.CurrentOptions.Interpolation);
							block.TryGetValue(OptionsKey.AnisotropicFilteringLevel, ref Interface.CurrentOptions.AnisotropicFilteringLevel);
							block.TryGetValue(OptionsKey.AntiAliasingLevel, ref Interface.CurrentOptions.AntiAliasingLevel);
							block.GetEnumValue(OptionsKey.TransparencyMode, out Interface.CurrentOptions.TransparencyMode);
							block.TryGetValue(OptionsKey.ViewingDistance, ref Interface.CurrentOptions.ViewingDistance, NumberRange.Positive);
							block.TryGetValue(OptionsKey.QuadLeafSize, ref Interface.CurrentOptions.QuadTreeLeafSize, NumberRange.Positive);
							block.TryGetValue(OptionsKey.NearClipBase, ref Interface.CurrentOptions.NearClipBase, NumberRange.Positive);
							// ensure viewing distance is greater than the near clipping plane to avoid rendering issues
							if (Interface.CurrentOptions.ViewingDistance <= Interface.CurrentOptions.NearClipBase)

							{
								Interface.CurrentOptions.ViewingDistance = (int)Math.Ceiling(Interface.CurrentOptions.NearClipBase) + 1;
							}
							block.TryGetEnumValue(OptionsKey.ShadowResolution, ref Interface.CurrentOptions.ShadowResolution);
							block.TryGetEnumValue(OptionsKey.ShadowDrawDistance, ref Interface.CurrentOptions.ShadowDrawDistance);
							block.TryGetEnumValue(OptionsKey.ShadowCascades, ref Interface.CurrentOptions.ShadowCascades);
							block.TryGetValue(OptionsKey.ShadowStrength, ref Interface.CurrentOptions.ShadowStrength, NumberRange.Positive);
							block.TryGetValue(OptionsKey.ShadowBias, ref Interface.CurrentOptions.ShadowBias);
							block.TryGetValue(OptionsKey.ShadowNormalBias, ref Interface.CurrentOptions.ShadowNormalBias);
							if (Interface.CurrentOptions.ShadowNormalBias < 0.0) Interface.CurrentOptions.ShadowNormalBias = 0.0;
							if (Interface.CurrentOptions.ShadowNormalBias > 4.0) Interface.CurrentOptions.ShadowNormalBias = 4.0;
							if (block.GetValue(OptionsKey.ShadowFilterCascades, out string sfcVal))
							{
								Interface.CurrentOptions.ShadowFilterCascades = sfcVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || sfcVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ShadowSmooth, out string smoothVal))
							{
								Interface.CurrentOptions.ShadowSmooth = smoothVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || smoothVal.Trim() == "1";
							}
							if (block.GetValue(OptionsKey.ShadowAutoCascadeResolution, out string autoResVal))
							{
								Interface.CurrentOptions.ShadowAutoCascadeResolution = autoResVal.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || autoResVal.Trim() == "1";
							}
							block.TryGetValue(OptionsKey.ShadowFilterRadius, ref Interface.CurrentOptions.ShadowFilterRadius);
							if (Interface.CurrentOptions.ShadowFilterRadius < 0.5) Interface.CurrentOptions.ShadowFilterRadius = 0.5;
							if (Interface.CurrentOptions.ShadowFilterRadius > 3.0) Interface.CurrentOptions.ShadowFilterRadius = 3.0;
							block.TryGetValue(OptionsKey.LightAzimuth, ref Interface.CurrentOptions.LightAzimuth);
							block.TryGetValue(OptionsKey.LightElevation, ref Interface.CurrentOptions.LightElevation);
							// Upscaler
							if (block.GetValue(OptionsKey.UpscalerMode, out int upscalerMode))
							{
								if (upscalerMode >= 0 && Enum.IsDefined(typeof(UpscalerMode), upscalerMode))
								{
									Interface.CurrentOptions.UpscalerMode = (UpscalerMode)upscalerMode;
								}
							}
							if (block.GetValue(OptionsKey.UpscalerQuality, out int upscalerQuality))
							{
								if (upscalerQuality >= 0 && Enum.IsDefined(typeof(UpscalerQuality), upscalerQuality))
								{
									Interface.CurrentOptions.UpscalerQuality = (UpscalerQuality)upscalerQuality;
								}
							}
							block.TryGetValue(OptionsKey.UpscalerSharpnessFsr, ref Interface.CurrentOptions.UpscalerSharpnessFsr);
							if (Interface.CurrentOptions.UpscalerSharpnessFsr < 0.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessFsr = 0.0;
							}
							if (Interface.CurrentOptions.UpscalerSharpnessFsr > 1.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessFsr = 1.0;
							}
							block.TryGetValue(OptionsKey.UpscalerSharpnessNis, ref Interface.CurrentOptions.UpscalerSharpnessNis);
							if (Interface.CurrentOptions.UpscalerSharpnessNis < 0.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessNis = 0.0;
							}
							if (Interface.CurrentOptions.UpscalerSharpnessNis > 1.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessNis = 1.0;
							}
							block.TryGetValue(OptionsKey.UpscalerSharpnessSgsr, ref Interface.CurrentOptions.UpscalerSharpnessSgsr);
							if (Interface.CurrentOptions.UpscalerSharpnessSgsr < 0.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessSgsr = 0.0;
							}
							if (Interface.CurrentOptions.UpscalerSharpnessSgsr > 1.0)
							{
								Interface.CurrentOptions.UpscalerSharpnessSgsr = 1.0;
							}
							block.GetValue(OptionsKey.UpscalerDenoise, out Interface.CurrentOptions.UpscalerDenoise);
							break;
						case OptionsSection.Loading:
							block.GetValue(OptionsKey.ShowLogo, out Interface.CurrentOptions.LoadingLogo);
							block.GetValue(OptionsKey.ShowProgressBar, out Interface.CurrentOptions.LoadingProgressBar);
							block.GetValue(OptionsKey.ShowBackground, out Interface.CurrentOptions.LoadingBackground);
							break;
					case OptionsSection.Parsers:
						block.GetEnumValue(OptionsKey.XObject, out Interface.CurrentOptions.CurrentXParser);
						block.GetEnumValue(OptionsKey.ObjObject, out Interface.CurrentOptions.CurrentObjParser);
						block.GetValue(OptionsKey.GDIPlus, out Interface.CurrentOptions.UseGDIDecoders);
						break;
					case OptionsSection.ObjectOptimization:
						block.GetEnumValue(OptionsKey.Mode, out ObjectOptimizationMode mode);
						Interface.CurrentOptions.ObjectOptimizationMode = mode;
						break;
					case OptionsSection.Folders:
							block.GetValue(OptionsKey.RouteSearch, out string folder);
							if (Directory.Exists(folder))
							{
								Interface.CurrentOptions.RouteSearchDirectory = folder;
							}
							break;
					}
				}
			}
		}
	}
}
