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

		/// <summary>Returns the names of the maps declared on the scenario's Route line, or an empty array if there is only one</summary>
		internal static string[] GetRouteVariants(string fileName)
		{
			try
			{
				ScenarioData Data = ParseScenarioFile(fileName);
				if (Data.Route.Count <= 1)
				{
					return Array.Empty<string>();
				}
				return Data.Route.Select(route => System.IO.Path.GetFileNameWithoutExtension(route.Value)).ToArray();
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
			if (!Data.Route.Any())
			{
				throw new Exception("The BVE5 scenario did not define a route map");
			}

			double[] RouteFileWeightTable = Data.Route.Select(route => route.Weight).ToArray();

			// A chosen variant wins; otherwise pick one at random by weight, as before.
			int RouteFileIndex = GetRandomIndex(RouteFileWeightTable);
			if (routeVariantIndex >= 0 && routeVariantIndex < Data.Route.Count)
			{
				RouteFileIndex = routeVariantIndex;
			}

			string RouteFile = string.Empty;
			if (RouteFileIndex != -1)
			{
				RouteFile = Path.CombineFile(System.IO.Path.GetDirectoryName(fileName), Data.Route[RouteFileIndex].Value);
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
