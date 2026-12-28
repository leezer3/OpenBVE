using OpenBveApi.Colors;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Runtime;
using RouteManager2;
using RouteManager2.Climate;
using RouteManager2.Events;
using RouteManager2.SignalManager;
using RouteManager2.Stations;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Xml;
using OpenBveApi;
using Path = OpenBveApi.Path;

namespace CsvRwRouteParser {
	internal partial class Parser {
		internal string ObjectPath;
		internal string SoundPath;
		internal string TrainPath;
		internal string CompatibilityFolder;
		internal static CompatabilityHacks EnabledHacks;
		internal bool SplitLineHack = true;
		internal bool AllowTrackPositionArguments = false;
		internal readonly Plugin Plugin;

		internal static RouteData Data;

		internal Parser(Plugin plugin)
		{
			Plugin = plugin;
		}

		

		internal CurrentRoute CurrentRoute;
		// parse route
		internal void ParseRoute(string fileName, System.Text.Encoding Encoding, string trainPath, string objectPath, string soundPath, bool PreviewOnly)
		{
			CurrentRoute = Plugin.CurrentRoute;
			/*
			 * Store paths for later use
			 */
			ObjectPath = objectPath;
			SoundPath = soundPath;
			TrainPath = trainPath;
			if (!PreviewOnly)
			{
				for (int i = 0; i < Plugin.CurrentHost.Plugins.Length; i++)
				{
					Plugin.CurrentHost.Plugins[i].Object?.SetObjectParser(SoundPath); //HACK: Pass out the sound folder path to those plugins which consume it
				}
			}
			freeObjCount = 0;
			railtypeCount = 0;
			Plugin.CurrentOptions.UnitOfSpeed = "km/h";
			Plugin.CurrentOptions.SpeedConversionFactor = 0.0;
			CompatibilityFolder = Plugin.FileSystem.GetDataFolder("Compatibility");
			CompatibilityObjects.LoadCompatibilityObjects(Path.CombineFile(CompatibilityFolder, "CompatibilityObjects.xml"));

			RoutePatchDatabaseParser.LoadRoutePatchDatabase(ref availableRoutefilePatches);
			Plugin.CurrentOptions.ObjectDisposalMode = ObjectDisposalMode.Legacy;

			//First, check the format of the route file
			//RW routes were written for BVE1 / 2, and have a different command syntax
			Data = new RouteData(PreviewOnly, fileName.EndsWith(".rw", StringComparison.InvariantCultureIgnoreCase));
			Plugin.FileSystem.AppendToLogFile("Route file format is: " + (Data.FileFormat == RoutefileFormat.RW ? "RW" : "CSV"));
			if (!PreviewOnly)
			{
				Data.Blocks[0].Background = 0;
				Data.Blocks[0].Fog = new Fog(CurrentRoute.NoFogStart, CurrentRoute.NoFogEnd, Color24.Grey, 0);
				Data.Blocks[0].Cycle = new[] {-1};
				Data.Blocks[0].Height = Data.FileFormat == RoutefileFormat.RW ? 0.3 : 0.0;
				Data.Blocks[0].RailFreeObj = new Dictionary<int, List<FreeObj>>();
				Data.Blocks[0].GroundFreeObj = new List<FreeObj>();
				Data.Blocks[0].RailWall = new Dictionary<int, WallDike>();
				Data.Blocks[0].RailDike = new Dictionary<int, WallDike>();
				Data.Blocks[0].RailPole = new Pole[] {};
				string poleFolder = Path.CombineDirectory(CompatibilityFolder, "Poles");
				Data.Structure.Poles = new PoleDictionary
				{
					{0, new ObjectDictionary()}, 
					{1, new ObjectDictionary()},
					{2, new ObjectDictionary()}, 
					{3, new ObjectDictionary()}
				};
				Data.Structure.Poles[0].Add(0, LoadStaticObject(Path.CombineFile(poleFolder, "pole_1.csv"), System.Text.Encoding.UTF8, false));
				Data.Structure.Poles[1].Add(0, LoadStaticObject(Path.CombineFile(poleFolder, "pole_2.csv"), System.Text.Encoding.UTF8, false));
				Data.Structure.Poles[2].Add(0, LoadStaticObject(Path.CombineFile(poleFolder, "pole_3.csv"), System.Text.Encoding.UTF8, false));
				Data.Structure.Poles[3].Add(0, LoadStaticObject(Path.CombineFile(poleFolder, "pole_4.csv"), System.Text.Encoding.UTF8, false));
				
				Data.Structure.RailObjects = new ObjectDictionary();
				Data.Structure.Ground = new ObjectDictionary();
				Data.Structure.WallL = new ObjectDictionary();
				Data.Structure.WallR = new ObjectDictionary();
				Data.Structure.DikeL = new ObjectDictionary();
				Data.Structure.DikeR = new ObjectDictionary();
				Data.Structure.FormL = new ObjectDictionary();
				Data.Structure.FormR = new ObjectDictionary();
				Data.Structure.FormCL = new ObjectDictionary();
				Data.Structure.FormCR = new ObjectDictionary();
				Data.Structure.RoofL = new ObjectDictionary();
				Data.Structure.RoofR = new ObjectDictionary();
				Data.Structure.RoofCL = new ObjectDictionary();
				Data.Structure.RoofCR = new ObjectDictionary();
				Data.Structure.CrackL = new ObjectDictionary();
				Data.Structure.CrackR = new ObjectDictionary();
				Data.Structure.FreeObjects = new ObjectDictionary();
				Data.Structure.Beacon = new ObjectDictionary();
				Data.Structure.Cycles = new int[][] {};
				Data.Structure.RailCycles = new int[][] { };
				Data.Structure.Run = new int[] {};
				Data.Structure.Flange = new int[] {};
				Data.Backgrounds = new BackgroundDictionary();
				Data.TimetableDaytime = new OpenBveApi.Textures.Texture[] {null, null, null, null};
				Data.TimetableNighttime = new OpenBveApi.Textures.Texture[] {null, null, null, null};
				Data.Structure.WeatherObjects = new ObjectDictionary();
				Data.Structure.LightDefinitions = new Dictionary<int, LightDefinition[]>();
				if (Plugin.CurrentOptions.CurrentCompatibilitySignalSet == null) //not selected via main form
				{
					Plugin.CurrentOptions.CurrentCompatibilitySignalSet = Path.CombineFile(Plugin.FileSystem.GetDataFolder("Compatibility"), "Signals\\Japanese.xml");
				}
				CompatibilitySignalObject.ReadCompatibilitySignalXML(Plugin.CurrentHost, Plugin.CurrentOptions.CurrentCompatibilitySignalSet, out Data.CompatibilitySignals, out CompatibilityObjects.SignalPost, out Data.SignalSpeeds);
				// game data
				CurrentRoute.Sections = new[]
				{
					new RouteManager2.SignalManager.Section(0, new[] { new SectionAspect(0, 0.0), new SectionAspect(4, double.PositiveInfinity) }, SectionType.IndexBased)
				};
				
				CurrentRoute.Sections[0].CurrentAspect = 0;
				CurrentRoute.Sections[0].StationIndex = -1;
			}
		Stopwatch parseTimer = Stopwatch.StartNew();
		try
		{
			ParseRouteForData(fileName, Encoding, ref Data, PreviewOnly);
			if (Plugin.Cancel)
			{
				Plugin.IsLoading = false;
				return;
			}
			Plugin.CurrentHost.PluginParseTime = parseTimer.ElapsedMilliseconds;
			Stopwatch applyTimer = Stopwatch.StartNew();
			ApplyRouteData(fileName, ref Data, PreviewOnly);
			Plugin.CurrentHost.PluginApplyTime = applyTimer.ElapsedMilliseconds;
		}
		finally
		{
			// Working set fully consumed; release it so the parsed objects
			// are not pinned after the load finishes.
			Data = null;
		}
	}

		private void ParseRouteForData(string FileName, System.Text.Encoding Encoding, ref RouteData Data, bool PreviewOnly) {
			//Read the entire routefile into memory
			List<string> Lines = File.ReadAllLines(FileName, Encoding).ToList();
			PreprocessSplitIntoExpressions(FileName, Lines, out IList<Expression> Expressions, true);
			PreprocessChrRndSub(FileName, Encoding, ref Expressions);
			double[] UnitOfLength = { 1.0 };
			//Set units of speed initially to km/h
			//This represents 1km/h in m/s
			Data.UnitOfSpeed = 0.277777777777778;
			PreprocessOptions(Expressions, ref Data, ref UnitOfLength, PreviewOnly);
			PreprocessSortByTrackPosition(UnitOfLength, ref Expressions);
			ParseRouteForData(FileName, Encoding, Expressions, UnitOfLength, ref Data, PreviewOnly);
			CurrentRoute.UnitOfLength = UnitOfLength;
		}
		
		private int freeObjCount;
		private int missingObjectCount;
		private int railtypeCount;
		private readonly System.Globalization.CultureInfo Culture = System.Globalization.CultureInfo.InvariantCulture;

		// parse route for data
		private void ParseRouteForData(string FileName, System.Text.Encoding Encoding, IList<Expression> Expressions, double[] UnitOfLength, ref RouteData Data, bool PreviewOnly) {
			CurrentStation = -1;
			CurrentStop = -1;
			CurrentSection = 0;
			
			string Section = string.Empty; 
			bool SectionAlwaysPrefix = false;
			int BlockIndex = 0;
			CurrentRoute.Tracks[0].Direction = TrackDirection.Forwards;
			CurrentRoute.Stations = new RouteStation[] { };
			double progressFactor = Expressions.Count == 0 ? 0.15 : 0.15 / Expressions.Count;
			// process non-track namespaces
			//Check for any special-cased fixes we might need
			CheckForAvailablePatch(FileName, ref Data, ref Expressions, PreviewOnly);
			//Apply parameters to object loaders
			if (!PreviewOnly)
			{
				for (int i = 0; i < Plugin.CurrentHost.Plugins.Length; i++)
				{
					if (Plugin.CurrentHost.Plugins[i].Object != null)
					{
						EnabledHacks.BveTsHacks = Plugin.CurrentOptions.EnableBveTsHacks;
						EnabledHacks.TransparencyMode = BlackTransparencyMode.AllFiles;
						Plugin.CurrentHost.Plugins[i].Object.SetCompatibilityHacks(EnabledHacks);
						//Remember that these will be ignored if not the correct plugin
						Plugin.CurrentHost.Plugins[i].Object.SetObjectParser(Plugin.CurrentOptions.CurrentXParser);
						Plugin.CurrentHost.Plugins[i].Object.SetObjectParser(Plugin.CurrentOptions.CurrentObjParser);
					}
				}
			}
			
			for (int j = 0; j < Expressions.Count; j++) {
				Plugin.CurrentProgress = j * progressFactor;
				if ((j & 255) == 0) {
					System.Threading.Thread.Yield();
					if (Plugin.Cancel)
					{
						Plugin.IsLoading = false;
						return;
					}
				}
				if (Expressions[j].Text.StartsWith("[") && Expressions[j].Text.EndsWith("]")) {
					Section = Expressions[j].Text.Substring(1, Expressions[j].Text.Length - 2).Trim();
					if (string.Compare(Section, "object", StringComparison.OrdinalIgnoreCase) == 0) {
						Section = "Structure";
					} else if (string.Compare(Section, "railway", StringComparison.OrdinalIgnoreCase) == 0) {
						Section = "Track";
					}
					SectionAlwaysPrefix = true;
				} else {
					// find equals
					if (Data.FileFormat == RoutefileFormat.RW)
					{
						Expressions[j].ConvertRwToCsv(Section, SectionAlwaysPrefix);
					}
					
					// separate command and arguments
					Expressions[j].SeparateCommandsAndArguments(out string Command, out string ArgumentSequence, Culture, Data.FileFormat, false, Section);
					// process command
					bool NumberCheck = Data.FileFormat != RoutefileFormat.RW || string.Compare(Section, "track", StringComparison.OrdinalIgnoreCase) == 0;
					if (NumberCheck && NumberFormats.IsValidDouble(Command, UnitOfLength)) {
						// track position (ignored)
					} else {
						string[] Arguments = SplitArguments(ArgumentSequence);

						// preprocess command
						if (string.Equals(Command, "with", StringComparison.OrdinalIgnoreCase)) {
							SectionAlwaysPrefix = false;
							Section = Arguments.Length >= 1 ? Arguments[0] : string.Empty;
							Command = null;
						} else {
							if (Command.StartsWith(".")) {
								if (Plugin.CurrentOptions.EnableBveTsHacks && (Command.StartsWith(".run", StringComparison.InvariantCultureIgnoreCase) || Command.StartsWith(".flange", StringComparison.InvariantCultureIgnoreCase)) && Section != "train")
								{
									/*
									 * Handle run / flange sounds in the following format:
									 *
									 *  Train.Folder X911_3
									 *  .Run(0) 0
									 *
									 */
									Command = "train" + Command;
								}
								else
								{
									Command = Section + Command;
								}
									
							} else if (SectionAlwaysPrefix) {
								Command = Section + "." + Command;
							}
							Command = Command.Replace(".Void", string.Empty, StringComparison.InvariantCultureIgnoreCase);
							
							if (Command.StartsWith("structure", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".load", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 5).TrimEnd();
							} else if (Command.StartsWith("texture.background", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".load", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 5).TrimEnd();
							} else if (Command.StartsWith("texture.background", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".x", StringComparison.OrdinalIgnoreCase))
							{
								Command = "texture.backgroundx" + Command.Substring(18, Command.Length - 20).TrimEnd();
							} else if (Command.StartsWith("texture.background", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".aspect", StringComparison.OrdinalIgnoreCase))
							{
								Command = "texture.backgroundaspect" + Command.Substring(18, Command.Length - 25).TrimEnd();
							} else if (Command.StartsWith("structure.back", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".x", StringComparison.OrdinalIgnoreCase))
							{
								Command = "texture.backgroundx" + Command.Substring(14, Command.Length - 16).TrimEnd();
							} else if (Command.StartsWith("structure.back", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".aspect", StringComparison.OrdinalIgnoreCase))
							{
								Command = "texture.backgroundaspect" + Command.Substring(14, Command.Length - 21).TrimEnd();
							} else if (Command.StartsWith("cycle", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".params", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 7).TrimEnd();
							} else if (Command.StartsWith("signal", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".load", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 5).TrimEnd();
							} else if (Command.StartsWith("train.run", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".set", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 4).TrimEnd();
							} else if (Command.StartsWith("train.flange", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".set", StringComparison.OrdinalIgnoreCase))
							{
								Command = Command.Substring(0, Command.Length - 4).TrimEnd();
							} else if (Command.StartsWith("train.timetable", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".day.load", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.timetable.day" + Command.Substring(15, Command.Length - 24).Trim();
							} else if (Command.StartsWith("train.timetable", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".night.load", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.timetable.night" + Command.Substring(15, Command.Length - 26).Trim();
							} else if (Command.StartsWith("train.timetable", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".day", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.timetable.day" + Command.Substring(15, Command.Length - 19).Trim();
							} else if (Command.StartsWith("train.timetable", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".night", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.timetable.night" + Command.Substring(15, Command.Length - 21).Trim();
							} else if (Command.StartsWith("route.signal", StringComparison.OrdinalIgnoreCase) && Command.EndsWith(".set", StringComparison.OrdinalIgnoreCase))  {
								Command = Command.Substring(0, Command.Length - 4).TrimEnd();
							} else if (Command.StartsWith("route.runinterval", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.interval" + Command.Substring(17, Command.Length - 17);
							} else if (Command.StartsWith("train.runinterval", StringComparison.OrdinalIgnoreCase)) {
								Command = "train.interval" + Command.Substring(17, Command.Length - 17);
							} else if (Command.StartsWith("train.gauge", StringComparison.OrdinalIgnoreCase)) {
								Command = "route.gauge" + Command.Substring(11, Command.Length - 11);
							} else if (Command.StartsWith("texture.", StringComparison.OrdinalIgnoreCase)) {
								Command = "structure." + Command.Substring(8, Command.Length - 8);
							}
							//Needed after the initial processing to make the enum parse work
							Command = Command.Replace("timetable.day", "timetableday");
							Command = Command.Replace("timetable.night", "timetablenight");
						}

						int[] commandIndices = FindIndices(ref Command, Expressions[j]);

						// process command
						if (!string.IsNullOrEmpty(Command))
						{
							int period = Command.IndexOf('.');
							string nameSpace = string.Empty;
							if (period != -1)
							{
								nameSpace = Command.Substring(0, period).ToLowerInvariant();
								Command = Command.Substring(period + 1);

							}
							Command = Command.ToLowerInvariant();
							
							switch (nameSpace)
							{
								case "options":
									if (Enum.TryParse(Command, true, out OptionsCommand parsedOptionCommand))
									{
										ParseOptionCommand(parsedOptionCommand, Arguments, UnitOfLength, Expressions[j], ref Data, PreviewOnly);
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Unrecognised command " + Command + " encountered in the Options namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									}
									break;
								case "route":
									if (Enum.TryParse(Command, true, out RouteCommand parsedRouteCommand))
									{
										ParseRouteCommand(parsedRouteCommand, Arguments, commandIndices[0], FileName, UnitOfLength, Expressions[j], ref Data, PreviewOnly);
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Unrecognised command " + Command + " encountered in the Route namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									}
									break;
								case "train":
									if (Enum.TryParse(Command.Split(' ')[0], true, out TrainCommand parsedTrainCommand))
									{
										ParseTrainCommand(parsedTrainCommand, Arguments, commandIndices[0], Expressions[j], ref Data, PreviewOnly);
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Unrecognised command " + Command + " encountered in the Train namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									}
									break;
								case "structure":
								case "texture":
									if (Enum.TryParse(Command, true, out StructureCommand parsedStructureCommand))
									{
										ParseStructureCommand(parsedStructureCommand, Arguments, commandIndices, FileName, Encoding, Expressions[j], ref Data, PreviewOnly);
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Unrecognised command " + Command + " encountered in the Structure namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									}
									break;
								case "":
									ParseSignalCommand(Command, Arguments, commandIndices[0], Encoding, Expressions[j], ref Data, PreviewOnly);
									break;
								case "cycle":
									if (Enum.TryParse(Command, true, out CycleCommand parsedCycleCommand))
									{
										// Deferred: Cycle validates indices against committed
										// Structure dictionaries, replayed after the parallel load.
										QueueCycle(parsedCycleCommand, Arguments, commandIndices[0], Expressions[j]);
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Unrecognised command " + Command + " encountered in the Cycle namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									}
									break;
								case "track":
									break;
								// ReSharper disable once RedundantEmptySwitchSection
								default:
									/*
									 * This needs an unrecognised command at some stage
									 */
									break;
							}
						}
					}
				}
			}

			Data.Blocks[0].LightDefinition = new LightDefinition(Plugin.CurrentRoute.Atmosphere.AmbientLightColor, Plugin.CurrentRoute.Atmosphere.DiffuseLightColor, Plugin.CurrentRoute.Atmosphere.LightPosition, -1, -1);
			Data.Blocks[0].DynamicLightDefinition = int.MaxValue;
			// Parallel object load: all Structure.* paths collected above are decoded
			// concurrently, then committed sequentially. Barrier: this call returns
			// only after every object is ready, so 100% loading still means playable.
			Stopwatch objectTimer = Stopwatch.StartNew();
			LoadAndCommitPendingObjects(Encoding, 0.15, 0.1833);
			objectTimer.Stop();
			Plugin.CurrentHost.PluginObjectLoadTime = objectTimer.ElapsedMilliseconds;
			if (Plugin.Cancel)
			{
				Plugin.IsLoading = false;
				return;
			}
			// Replay deferred Cycle commands now that Structure dictionaries are populated.
			CommitPendingCycles(PreviewOnly);
			if (Plugin.Cancel)
			{
				Plugin.IsLoading = false;
				return;
			}
			// process track namespace
			double trackProgressFactor = Expressions.Count == 0 ? 0.3333 : 0.3333 / Expressions.Count;
			for (int j = 0; j < Expressions.Count; j++) {
				Plugin.CurrentProgress = 0.3333 + j * trackProgressFactor;
				if ((j & 255) == 0) {
					System.Threading.Thread.Yield();
					if (Plugin.Cancel)
					{
						Plugin.IsLoading = false;
						return;
					}
				}
				if (Data.LineEndingFix)
				{
					if (Expressions[j].Text.EndsWith("_"))
					{
						Expressions[j].Text = Expressions[j].Text.Substring(0, Expressions[j].Text.Length - 1).Trim();
					}
				}
				if (Expressions[j].Text.StartsWith("[") && Expressions[j].Text.EndsWith("]")) {
					Section = Expressions[j].Text.Substring(1, Expressions[j].Text.Length - 2).Trim();
					if (string.Compare(Section, "object", StringComparison.OrdinalIgnoreCase) == 0) {
						Section = "Structure";
					} else if (string.Compare(Section, "railway", StringComparison.OrdinalIgnoreCase) == 0) {
						Section = "Track";
					}
					SectionAlwaysPrefix = true;
				} else {
					if (Data.FileFormat == RoutefileFormat.RW)
					{
						Expressions[j].ConvertRwToCsv(Section, SectionAlwaysPrefix);
					}
					// separate command and arguments
					Expressions[j].SeparateCommandsAndArguments(out string Command, out string ArgumentSequence, Culture, Data.FileFormat, false, Section);

					if (Command == "." && string.IsNullOrWhiteSpace(ArgumentSequence))
					{
						// e.g. extra period at the end of a line- otherwise this produces pointless empty error
						Expressions[j].Skip = true;
						continue;
					}

					// process command
					bool NumberCheck = Data.FileFormat != RoutefileFormat.RW || string.Compare(Section, "track", StringComparison.OrdinalIgnoreCase) == 0;
					if (NumberCheck && NumberFormats.TryParseDouble(Command, UnitOfLength, out double currentTrackPosition)) {
						// track position
						if (ArgumentSequence.Length != 0) {
							Plugin.CurrentHost.AddMessage(MessageType.Error, false, "A track position must not contain any arguments at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
							if (AllowTrackPositionArguments)
							{
								Data.TrackPosition = currentTrackPosition;
								BlockIndex = (int)Math.Floor(currentTrackPosition / Data.BlockInterval + 0.001);
								if (Data.FirstUsedBlock == -1) Data.FirstUsedBlock = BlockIndex;
								Data.CreateMissingBlocks(BlockIndex, PreviewOnly);
							}
						} else if (currentTrackPosition < 0.0) {
							Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Negative track position encountered at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
						} else {
							if (Plugin.CurrentOptions.EnableBveTsHacks && Data.FileFormat == RoutefileFormat.RW && currentTrackPosition == 4535545100)
							{
								//WMATA Red line has an erroneous track position causing an out of memory cascade
								currentTrackPosition = 45355;
							}
							Data.TrackPosition = currentTrackPosition;
							BlockIndex = (int)Math.Floor(currentTrackPosition / Data.BlockInterval + 0.001);
							if (Data.FirstUsedBlock == -1) Data.FirstUsedBlock = BlockIndex;
							Data.CreateMissingBlocks(BlockIndex, PreviewOnly);
						}
					} else {
						string[] Arguments = SplitArguments(ArgumentSequence);
						
						// preprocess command
						if (string.Equals(Command, "with", StringComparison.OrdinalIgnoreCase)) {
							SectionAlwaysPrefix = false;
							Section = Arguments.Length >= 1 ? Arguments[0] : string.Empty;
							Command = null;
						} else {
							if (Command.StartsWith(".")) {
								Command = Section + Command;
							} else if (SectionAlwaysPrefix) {
								Command = Section + "." + Command;
							}
							Command = Command.Replace(".Void", string.Empty, StringComparison.InvariantCultureIgnoreCase);
						}
						
						// process command
						if (!string.IsNullOrEmpty(Command)) {
							int period = Command.IndexOf('.');
							string nameSpace = string.Empty;
							if (period != -1)
							{
								nameSpace = Command.Substring(0, period).ToLowerInvariant();
								Command = Command.Substring(period + 1);
							}
							if (nameSpace.StartsWith("signal", StringComparison.InvariantCultureIgnoreCase))
							{
								nameSpace = string.Empty;
							}
							Command = Command.ToLowerInvariant();

							switch (nameSpace)
							{
								case "track":
									if (Enum.TryParse(Command, true, out TrackCommand parsedCommand))
									{
										ParseTrackCommand(parsedCommand, Arguments, FileName, UnitOfLength, Expressions[j], ref Data, BlockIndex, PreviewOnly);
									}
									else
									{
										if (Data.FileFormat == RoutefileFormat.Hmmsim)
										{
											period = Command.IndexOf('.');
											string railKey = Command.Substring(0, period);
											int railIndex = Data.RailKeys.Count;
											if (Data.RailKeys.ContainsKey(railKey))
											{
												railIndex = Data.RailKeys[railKey];
											}
											else
											{
												Data.RailKeys.Add(railKey, railIndex);
											}
											Command = Command.Substring(period + 1);
											if (Enum.TryParse(Command, true, out parsedCommand))
											{
												ParseTrackCommand(parsedCommand, Arguments, FileName, UnitOfLength, Expressions[j], ref Data, BlockIndex, PreviewOnly);
											}
											else
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Hmmsim: Unrecognised command " + Command + " encountered in the Track namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);	
											}
										}
										else
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "OpenBVE: Unrecognised command " + Command + " encountered in the Track namespace at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);	
										}
										
									}
									break;
								case "options":
								case "route":
								case "train":
								case "structure":
								case "texture":
								case "":
								case "cycle":
									break;
								default:
									Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "The command " + Command + " is not supported at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
									break;
							}

						}
					}
				}
			}
		}

		// ================================
		// Lightweight selection preview
		// ================================
		// Streams the route file once and keeps only what the menu needs:
		// the description details, plus (for the map tabs) curve / pitch / turn
		// changes and station positions. No expressions, blocks or objects
		// are built, so selecting a huge route stays cheap.

		internal bool ParseRoutePreview(string fileName, System.Text.Encoding encoding, bool fullPreview)
		{
			CurrentRoute = Plugin.CurrentRoute;
			if (fileName.EndsWith(".rw", StringComparison.InvariantCultureIgnoreCase))
			{
				// RW syntax needs the full preprocessor, fall back to the normal preview parse
				return false;
			}

			List<Illustrations.PreviewTrackChange> curveChanges = fullPreview ? new List<Illustrations.PreviewTrackChange>() : null;
			List<Illustrations.PreviewTrackChange> pitchChanges = fullPreview ? new List<Illustrations.PreviewTrackChange>() : null;
			List<Illustrations.PreviewTrackChange> turnChanges = fullPreview ? new List<Illustrations.PreviewTrackChange>() : null;
			List<double> stationPositions = fullPreview ? new List<double>() : null;
			List<RouteStation> stations = fullPreview ? new List<RouteStation>() : null;

			double[] unitOfLength = { 1.0 };
			string section = string.Empty;
			bool sectionAlwaysPrefix = false;

			double trackPosition = 0.0;
			bool trackPositionSet = false;
			double firstPosition = 0.0;
			bool haveFirstPosition = false;

			using (StreamReader reader = new StreamReader(fileName, encoding))
			{
				string rawLine;
				while ((rawLine = reader.ReadLine()) != null)
				{
					if (Plugin.Cancel)
					{
						return false;
					}
					string line = rawLine.Trim();
					if (line.Length == 0)
					{
						continue;
					}
					if (line[0] == '[' && line.EndsWith("]"))
					{
						section = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant();
						if (section == "railway")
						{
							section = "track";
						}
						else if (section == "object")
						{
							section = "structure";
						}
						sectionAlwaysPrefix = true;
						continue;
					}
					if (line.StartsWith("With ", StringComparison.OrdinalIgnoreCase))
					{
						section = line.Substring(5).Trim().ToLowerInvariant();
						if (section == "railway")
						{
							section = "track";
						}
						else if (section == "object")
						{
							section = "structure";
						}
						sectionAlwaysPrefix = false;
						continue;
					}

					double newPosition;
					if (NumberFormats.TryParseDouble(line, unitOfLength, out newPosition))
					{
						trackPosition = newPosition;
						if (!trackPositionSet)
						{
							firstPosition = trackPosition;
							haveFirstPosition = true;
						}
						trackPositionSet = true;
						if (!fullPreview && !string.IsNullOrEmpty(CurrentRoute.Comment) && !string.IsNullOrEmpty(Plugin.CurrentOptions.TrainName))
						{
							// Header details found, no need to read the rest of the file
							break;
						}
						continue;
					}

					if (line.StartsWith("Route.Comment", StringComparison.OrdinalIgnoreCase))
					{
						string rest = line.Substring("Route.Comment".Length).Trim();
						if (rest.StartsWith("(") && rest.EndsWith(")"))
						{
							rest = rest.Substring(1, rest.Length - 2);
						}
						CurrentRoute.Comment = ExpandChrCodes(rest);
						continue;
					}

					int paren = line.IndexOf('(');
					string command = paren >= 0 ? line.Substring(0, paren).Trim() : line;
					string[] arguments = new string[0];
					if (paren >= 0)
					{
						int close = line.LastIndexOf(')');
						string inside = close > paren ? line.Substring(paren + 1, close - paren - 1) : line.Substring(paren + 1);
						arguments = inside.Split(';');
						for (int i = 0; i < arguments.Length; i++)
						{
							arguments[i] = arguments[i].Trim();
						}
					}
					if (command.StartsWith("."))
					{
						command = section + command;
					}
					else if (sectionAlwaysPrefix && command.IndexOf('.') < 0)
					{
						command = section + "." + command;
					}
					command = command.ToLowerInvariant();

					switch (command)
					{
						case "route.comment":
							if (arguments.Length > 0)
							{
								CurrentRoute.Comment = ExpandChrCodes(arguments[0]);
							}
							break;
						case "route.image":
							if (arguments.Length > 0)
							{
								string imageFile = Path.CombineFile(Path.GetDirectoryName(fileName), arguments[0]);
								if (File.Exists(imageFile))
								{
									CurrentRoute.Image = imageFile;
								}
							}
							break;
						case "route.elevation":
							double elevation;
							if (arguments.Length > 0 && NumberFormats.TryParseDouble(arguments[0], unitOfLength, out elevation))
							{
								CurrentRoute.Atmosphere.InitialElevation = elevation;
							}
							break;
						case "train.folder":
						case "train.file":
							if (arguments.Length > 0 && arguments[0].Length > 0)
							{
								Plugin.CurrentOptions.TrainName = arguments[0];
							}
							break;
						case "track.curve":
							if (fullPreview)
							{
								double value;
								if (arguments.Length > 0 && NumberFormats.TryParseDouble(arguments[0], unitOfLength, out value))
								{
									curveChanges.Add(new Illustrations.PreviewTrackChange(trackPosition, value));
								}
							}
							break;
						case "track.pitch":
							if (fullPreview)
							{
								double value;
								if (arguments.Length > 0 && NumberFormats.TryParseDouble(arguments[0], unitOfLength, out value))
								{
									pitchChanges.Add(new Illustrations.PreviewTrackChange(trackPosition, value / 1000.0));
								}
							}
							break;
						case "track.turn":
							if (fullPreview)
							{
								double value;
								if (arguments.Length > 0 && NumberFormats.TryParseDoubleVb6(arguments[0], out value))
								{
									turnChanges.Add(new Illustrations.PreviewTrackChange(trackPosition, value));
								}
							}
							break;
						case "track.station":
						case "track.sta":
							if (fullPreview)
							{
								RouteStation station = new RouteStation();
								station.Name = arguments.Length > 0 ? arguments[0] : string.Empty;
								station.StopMode = StationStopMode.AllStop;
								if (arguments.Length > 1)
								{
									string mode = arguments[1];
									if (string.Equals(mode, "P", StringComparison.OrdinalIgnoreCase) || string.Equals(mode, "L", StringComparison.OrdinalIgnoreCase))
									{
										station.StopMode = StationStopMode.AllPass;
									}
									else if (string.Equals(mode, "B", StringComparison.OrdinalIgnoreCase) || mode.StartsWith("B:", StringComparison.OrdinalIgnoreCase))
									{
										station.StopMode = StationStopMode.PlayerPass;
									}
									else if (string.Equals(mode, "S", StringComparison.OrdinalIgnoreCase) || mode.StartsWith("S:", StringComparison.OrdinalIgnoreCase))
									{
										station.StopMode = StationStopMode.PlayerStop;
									}
								}
								station.Stops = new StationStop[1];
								station.Stops[0].TrackPosition = trackPositionSet ? trackPosition : 0.0;
								station.DefaultTrackPosition = trackPositionSet ? trackPosition : 0.0;
								stations.Add(station);
								stationPositions.Add(trackPositionSet ? trackPosition : 0.0);
							}
							break;
						case "track.stationxml":
							if (fullPreview && arguments.Length > 0)
							{
								AddPreviewStationFromXml(fileName, arguments[0], trackPositionSet ? trackPosition : 0.0, stations, stationPositions);
							}
							break;
					}
				}
			}

			if (!fullPreview)
			{
				return true;
			}
			if (!haveFirstPosition || trackPosition <= firstPosition || stations.Count == 0)
			{
				return false;
			}

			CurrentRoute.Stations = stations.ToArray();
			Illustrations.BuildPreviewTrack(CurrentRoute, firstPosition, trackPosition, curveChanges, pitchChanges, turnChanges, stationPositions);
			return true;
		}

		private static string ExpandChrCodes(string text)
		{
			return text.Replace("$chr(13)$chr(10)", "\r\n", StringComparison.InvariantCultureIgnoreCase).Replace("$chr(13)", "\r", StringComparison.InvariantCultureIgnoreCase).Replace("$chr(10)", "\n").Replace("$chr(9)", "\t", StringComparison.InvariantCultureIgnoreCase);
		}

		private void AddPreviewStationFromXml(string routeFile, string stationFile, double position, List<RouteStation> stations, List<double> stationPositions)
		{
			RouteStation station = new RouteStation();
			station.Name = string.Empty;
			station.StopMode = StationStopMode.AllStop;
			string path = Path.CombineFile(Path.GetDirectoryName(routeFile), stationFile);
			try
			{
				if (File.Exists(path))
				{
					using (XmlReader reader = XmlReader.Create(path))
					{
						while (reader.Read())
						{
							if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Name")
							{
								station.Name = reader.ReadElementContentAsString().Trim();
								break;
							}
						}
					}
				}
			}
			catch
			{
				// Keep the empty name, the station marker will simply be skipped when drawing
			}
			station.Stops = new StationStop[1];
			station.Stops[0].TrackPosition = position;
			station.DefaultTrackPosition = position;
			stations.Add(station);
			stationPositions.Add(position);
		}

	}
}
