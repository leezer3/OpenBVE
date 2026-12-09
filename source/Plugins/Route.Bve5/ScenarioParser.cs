//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2020, S520, The OpenBVE Project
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Bve5_Parsing.ScenarioGrammar;
using OpenBveApi;
using OpenBveApi.Math;
using RouteManager2.Stations;
using Path = OpenBveApi.Path;

namespace Route.Bve5
{
	internal static partial class Bve5ScenarioParser
	{
		/// <summary>Checks whether the given file is a BVE5 scenario</summary>
		/// <param name="fileName">The filename to check</param>
		internal static bool IsBve5(string fileName)
		{
			try
			{
				using (StreamReader reader = new StreamReader(fileName))
				{
					string firstLine = reader.ReadLine() ?? "";
					string b = string.Empty;
					if (!firstLine.ToLowerInvariant().StartsWith("bvets scenario"))
					{
						return false;
					}
					for (int i = 15; i < firstLine.Length; i++)
					{
						if (char.IsDigit(firstLine[i]) || firstLine[i] == '.')
						{
							b += firstLine[i];
						}
						else
						{
							break;
						}
					}
					if (b.Length > 0)
					{
						NumberFormats.TryParseDoubleVb6(b, out double version);
						if (version > 2.0)
						{
							throw new Exception(version + " is not a supported BVE5 scenario version");
						}
					}
					else
					{
						return false;
					}
				}
				return true;
			}
			catch
			{
				return false;
			}
			
		}

		private static ScenarioData ParseScenarioFile(string fileName)
		{
			Encoding Encoding = Text.DetermineBVE5FileEncoding(fileName);
			ScenarioGrammarParser Parser = new ScenarioGrammarParser();
			return Parser.Parse(File.ReadAllText(fileName, Encoding));
		}

		/// <summary>Builds the list of route maps for a scenario: the Route line entries, plus any existing map files listed in the Comment</summary>
		private static void BuildRouteFiles(ScenarioData data, string scenarioFolder, out string[] routeFiles, out double[] routeWeights)
		{
			List<string> files = new List<string>();
			List<double> weights = new List<double>();
			for (int i = 0; i < data.Route.Count; i++)
			{
				files.Add(data.Route[i].Value);
				weights.Add(data.Route[i].Weight);
			}
			// Some authors list additional maps in the Comment instead of on the Route line,
			// e.g. Comment = SF10 | maps\MapB.txt | maps\MapC.txt. Accept those that exist on disk.
			if (!string.IsNullOrEmpty(data.Comment))
			{
				string[] parts = data.Comment.Split('|');
				for (int i = 0; i < parts.Length; i++)
				{
					string candidate = parts[i].Trim();
					if (!candidate.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					if (files.Exists(f => string.Equals(f, candidate, StringComparison.OrdinalIgnoreCase)))
					{
						continue;
					}
					if (!File.Exists(System.IO.Path.Combine(scenarioFolder, candidate)))
					{
						continue;
					}
					files.Add(candidate);
					weights.Add(1.0);
				}
			}
			routeFiles = files.ToArray();
			routeWeights = weights.ToArray();
		}

		/// <summary>Returns the names of the scenario's route maps, or an empty array if there is only one</summary>
		internal static string[] GetRouteVariants(string fileName)
		{
			try
			{
				ScenarioData Data = ParseScenarioFile(fileName);
				string[] routeFiles;
				double[] routeWeights;
				BuildRouteFiles(Data, System.IO.Path.GetDirectoryName(fileName), out routeFiles, out routeWeights);
				if (routeFiles.Length <= 1)
				{
					return Array.Empty<string>();
				}
				return routeFiles.Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).ToArray();
			}
			catch
			{
				return Array.Empty<string>();
			}
		}

		internal static void ParseScenario(string fileName, bool previewOnly, bool fullPreview, int routeVariantIndex)
		{
			ScenarioData Data = ParseScenarioFile(fileName);

			Plugin.CurrentRoute.Comment = Data.Comment ?? string.Empty;
			Plugin.CurrentRoute.Stations = Array.Empty<RouteStation>();
			CurrentStation = 0;
			if (!string.IsNullOrEmpty(Data.Image))
			{
				Plugin.CurrentRoute.Image = Path.CombineFile(System.IO.Path.GetDirectoryName(fileName), Data.Image);
			}
			if (!fullPreview)
			{
				// The route map can be parsed later if the player opens the map or gradient tab.
				return;
			}
			string scenarioFolder = System.IO.Path.GetDirectoryName(fileName);
			string[] routeFiles;
			double[] routeWeights;
			BuildRouteFiles(Data, scenarioFolder, out routeFiles, out routeWeights);

			if (routeFiles.Length == 0)
			{
				throw new Exception("The BVE5 scenario did not define a route map");
			}

			// A chosen variant wins; otherwise pick one at random by weight, as before.
			int RouteFileIndex = GetRandomIndex(routeWeights);
			if (routeVariantIndex >= 0 && routeVariantIndex < routeFiles.Length)
			{
				RouteFileIndex = routeVariantIndex;
			}

			string RouteFile = string.Empty;
			if (RouteFileIndex != -1)
			{
				RouteFile = Path.CombineFile(scenarioFolder, routeFiles[RouteFileIndex]);
			}

			ParseMap(RouteFile, previewOnly);
		}

		private static int GetRandomIndex(params double[] WeightTable)
		{
			double TotalWeight = 0.0;
			double[] ThresholdTable = new double[WeightTable.Length];

			for (int i = 0; i < WeightTable.Length; i++)
			{
				ThresholdTable[i] = TotalWeight;
				TotalWeight += WeightTable[i];
			}

			double Value = Plugin.CurrentHost.Random.NextDouble() * TotalWeight;
			int RetIndex = -1;

			for (int i = WeightTable.Length - 1; i >= 0; i--)
			{
				if (Value >= ThresholdTable[i])
				{
					RetIndex = i;
					break;
				}
			}

			return RetIndex;
		}
	}
}
