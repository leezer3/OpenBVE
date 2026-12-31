using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenBve
{
	/// <summary>Flags for the content format a route or train belongs to.
	/// None means native OpenBVE content or content with no format metadata.</summary>
	[Flags]
	internal enum ContentFormat
	{
		None = 0,
		Bve5 = 1,
		Bve6 = 2,
		Bve5And6 = Bve5 | Bve6,
		Mechanik = 4,
		Msts = 8,
		All = Bve5And6 | Mechanik | Msts
	}

	/// <summary>One entry in a browse filter dropdown.
	/// Matches a format when any allowed flag is set; allowNeutral also lets None content through.</summary>
	internal sealed class ContentFilter
	{
		public readonly string Label;
		private readonly ContentFormat allowed;
		private readonly bool allowNeutral;

		public ContentFilter(string label, ContentFormat allowed, bool allowNeutral)
		{
			Label = label;
			this.allowed = allowed;
			this.allowNeutral = allowNeutral;
		}

		public bool Matches(ContentFormat format)
		{
			return format == ContentFormat.None ? allowNeutral : (format & allowed) != 0;
		}

		public override string ToString()
		{
			return Label;
		}
	}

	/// <summary>
	/// Classifies routes and trains by content format so browse lists can be filtered.
	/// Adding a new format: add a flag to ContentFormat, detect it in DetectRoute/DetectTrain,
	/// and add the dropdown entries to RouteFilters/TrainFilters.
	/// BVE5/BVE6 detection uses ATS plugin keys: BVE5 is 32-bit and reads "Ats"/"Ats32";
	/// BVE6 is 64-bit and reads "Ats64". Dual-key packs:
	///   - Ats64 pointing at an x64/amd64 subfolder = BVE6-oriented pack.
	///   - Ats64 as a sibling "...64.dll" next to a plain Ats32 = older BVE5 pack with an added x64 build.
	///   - Ats64 only = BVE6. No ATS key = version-neutral (None).
	/// </summary>
	internal static class ContentClassifier
	{
		/// <summary>Filter options for the route browse list.</summary>
		public static readonly ContentFilter[] RouteFilters =
		{
			new ContentFilter("All", ContentFormat.All, true),
			new ContentFilter("OpenBVE", ContentFormat.None, true),
			new ContentFilter("BVE5", ContentFormat.Bve5, true),
			new ContentFilter("BVE6", ContentFormat.Bve6, false),
			new ContentFilter("Mechanik (DAT)", ContentFormat.Mechanik, false)
		};

		/// <summary>Filter options for the train browse list.</summary>
		public static readonly ContentFilter[] TrainFilters =
		{
			new ContentFilter("All", ContentFormat.All, true),
			new ContentFilter("OpenBVE", ContentFormat.None, true),
			new ContentFilter("BVE5", ContentFormat.Bve5, true),
			new ContentFilter("BVE6", ContentFormat.Bve6, false),
			new ContentFilter("MSTS", ContentFormat.Msts, false)
		};

		private static readonly Encoding ShiftJis = CreateShiftJis();
		private static readonly Encoding Utf8 = new UTF8Encoding(false, false);

		private struct RouteCacheEntry
		{
			public long Length;
			public long MtimeUtcTicks;
			public ContentFormat Format;
			public string ImagePath;
			public List<string> VehiclePaths;
		}

		private static readonly Dictionary<string, RouteCacheEntry> RouteMemo =
			new Dictionary<string, RouteCacheEntry>(StringComparer.OrdinalIgnoreCase);

		private struct VehicleCacheEntry
		{
			public long Length;
			public long MtimeUtcTicks;
			public ContentFormat Format;
		}

		private static readonly Dictionary<string, VehicleCacheEntry> VehicleMemo =
			new Dictionary<string, VehicleCacheEntry>(StringComparer.OrdinalIgnoreCase);

		private static Encoding CreateShiftJis()
		{
			try
			{
				return Encoding.GetEncoding(932);
			}
			catch
			{
				return Encoding.Default;
			}
		}

		/// <summary>Decodes UTF-8, falling back to Shift-JIS when invalid bytes produce a replacement character.</summary>
		private static string DecodeText(byte[] bytes)
		{
			string text = Utf8.GetString(bytes);
			return text.IndexOf('\ufffd') >= 0 ? ShiftJis.GetString(bytes) : text;
		}

		/// <summary>Returns true when the content passes the selected filter; a null filter means All.</summary>
		public static bool PassesFilter(ContentFormat format, ContentFilter filter)
		{
			return filter == null || filter.Matches(format);
		}

		public static ContentFormat DetectVehicle(string vehiclePath)
		{
			if (string.IsNullOrWhiteSpace(vehiclePath) || !File.Exists(vehiclePath)) return ContentFormat.None;
			string text;
			try
			{
				FileInfo info = new FileInfo(vehiclePath);
				VehicleCacheEntry cached;
				if (VehicleMemo.TryGetValue(vehiclePath, out cached) &&
					cached.Length == info.Length && cached.MtimeUtcTicks == info.LastWriteTimeUtc.Ticks)
					return cached.Format;
				text = DecodeText(File.ReadAllBytes(vehiclePath));
				ContentFormat format = DetectVehicleText(text);
				VehicleMemo[vehiclePath] = new VehicleCacheEntry
				{
					Length = info.Length,
					MtimeUtcTicks = info.LastWriteTimeUtc.Ticks,
					Format = format
				};
				return format;
			}
			catch
			{
				return ContentFormat.None;
			}
		}

		private static ContentFormat DetectVehicleText(string text)
		{

			string ats64 = KeyValue(text, "Ats64");
			bool has32 = KeyValue(text, "Ats32") != null || KeyValue(text, "Ats") != null;
			if (ats64 == null) return has32 ? ContentFormat.Bve5 : ContentFormat.None;

			if (IsInBitFolder(ats64)) return ContentFormat.Bve6;
			if (!has32) return ContentFormat.Bve6;
			return ContentFormat.Bve5;
		}

		private static bool IsInBitFolder(string value)
		{
			value = value.Trim().Trim('"');
			string[] parts = value.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < parts.Length - 1; i++)
			{
				string dir = parts[i].Trim();
				if (string.Equals(dir, "x64", StringComparison.OrdinalIgnoreCase) ||
					string.Equals(dir, "amd64", StringComparison.OrdinalIgnoreCase)) return true;
			}
			return false;
		}

		/// <summary>Value of the first line whose trimmed left-hand side equals key (case-insensitive); null when absent.</summary>
		private static string KeyValue(string text, string key)
		{
			int pos = 0;
			while (pos < text.Length)
			{
				int nl = text.IndexOf('\n', pos);
				int end = nl < 0 ? text.Length : nl;
				int eq = text.IndexOf('=', pos, end - pos);
				if (eq > pos)
				{
					string lhs = text.Substring(pos, eq - pos).Trim();
					if (string.Equals(lhs, key, StringComparison.OrdinalIgnoreCase))
						return text.Substring(eq + 1, end - eq - 1).Trim();
				}
				if (nl < 0) break;
				pos = nl + 1;
			}
			return null;
		}

		/// <summary>Classifies a route file. BVE5 scenarios (.txt) are classified via the vehicle
		/// file(s) referenced by their Vehicle lines; .dat is Mechanik; other formats are neutral.
		/// Cached by path + size + mtime so changing the filter never re-reads scenario files.</summary>
		public static ContentFormat DetectRoute(string routePath)
		{
			string imagePath;
			List<string> vehicles;
			return DetectRoute(routePath, out imagePath, out vehicles);
		}

		public static ContentFormat DetectRoute(string routePath, out string imagePath)
		{
			List<string> vehicles;
			return DetectRoute(routePath, out imagePath, out vehicles);
		}

		public static ContentFormat DetectRoute(string routePath, out string imagePath, out List<string> vehiclePaths)
		{
			imagePath = null;
			vehiclePaths = null;
			string extension = System.IO.Path.GetExtension(routePath);
			if (string.Equals(extension, ".dat", StringComparison.OrdinalIgnoreCase))
				return IsMechanikRoute(routePath) ? ContentFormat.Mechanik : ContentFormat.None;
			if (!string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase))
				return ContentFormat.None;

			try
			{
				FileInfo info = new FileInfo(routePath);
				RouteCacheEntry cached;
				if (RouteMemo.TryGetValue(routePath, out cached) &&
					cached.Length == info.Length && cached.MtimeUtcTicks == info.LastWriteTimeUtc.Ticks)
				{
					imagePath = cached.ImagePath;
					vehiclePaths = cached.VehiclePaths;
					return cached.Format;
				}
				ContentFormat format = DetectRouteCore(routePath, out imagePath, out vehiclePaths);
				RouteMemo[routePath] = new RouteCacheEntry
				{
					Length = info.Length,
					MtimeUtcTicks = info.LastWriteTimeUtc.Ticks,
					Format = format,
					ImagePath = imagePath,
					VehiclePaths = vehiclePaths
				};
				return format;
			}
			catch
			{
				return ContentFormat.None;
			}
		}

		/// <summary>Mechanik route commands; a .dat carrying one of these is a route, not a train.dat or module.</summary>
		private static readonly string[] MechanikCommands =
		{
			"'s", "#t", "#t_p", "#t_prz", "'o", "'k", "'z_d", "'z_p", "'z_z", "'sem", "'z_s", "'z_shp", "'z_jb"
		};

		/// <summary>A .dat is a Mechanik route when it is long enough to be a full route (the plugin
		/// rejects modules under ~800 lines) and uses Mechanik command tokens. This keeps train.dat
		/// and other unrelated .dat files out of the Mechanik bucket.</summary>
		private static bool IsMechanikRoute(string path)
		{
			try
			{
				int lines = 0;
				bool hasCommand = false;
				foreach (string raw in File.ReadLines(path))
				{
					lines++;
					string line = raw.Trim();
					if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
					int sep = line.IndexOfAny(new[] { ' ', '\t' });
					if (sep <= 0) continue;
					string token = line.Substring(0, sep).ToLowerInvariant();
					if (Array.IndexOf(MechanikCommands, token) >= 0)
					{
						hasCommand = true;
					}
					if (lines > 800 && hasCommand) return true;
				}
				return false;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>Returns the folder of the first existing Vehicle file in a BVE5/6 scenario, plus its VehicleTitle, or null.</summary>
		public static string GetDefaultTrainFolder(string routePath, out string vehicleTitle)
		{
			vehicleTitle = null;
			string imagePath;
			List<string> vehicles;
			DetectRoute(routePath, out imagePath, out vehicles);
			if (vehicles == null) return null;
			string folder = null;
			foreach (string vehicle in vehicles)
			{
				if (File.Exists(vehicle))
				{
					folder = System.IO.Path.GetDirectoryName(vehicle);
					break;
				}
			}
			if (folder == null) return null;
			string text = ReadScenarioText(routePath);
			if (text != null)
			{
				foreach (string rawLine in text.Split('\n'))
				{
					string line = rawLine.Trim('\r').Trim();
					int eq = line.IndexOf('=');
					if (eq > 0 && string.Equals(line.Substring(0, eq).Trim(), "VehicleTitle", StringComparison.OrdinalIgnoreCase))
					{
						vehicleTitle = line.Substring(eq + 1).Trim();
						break;
					}
				}
			}
			return folder;
		}

		/// <summary>Maps vehicle folders to the preview image of any BVE5 scenario referencing them.</summary>
		public static Dictionary<string, string> BuildVehicleImageMap(string scenarioRoot)
		{
			var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (!Directory.Exists(scenarioRoot)) return map;
			try
			{
				foreach (string file in Directory.GetFiles(scenarioRoot, "*.txt"))
				{
					string imagePath;
					List<string> vehicles;
					DetectRoute(file, out imagePath, out vehicles);
					if (string.IsNullOrEmpty(imagePath) || vehicles == null) continue;
					foreach (string vehicle in vehicles)
					{
						string dir = System.IO.Path.GetDirectoryName(vehicle);
						if (!string.IsNullOrEmpty(dir) && !map.ContainsKey(dir)) map[dir] = imagePath;
					}
				}
			}
			catch
			{
				// permissions
			}
			return map;
		}

		/// <summary>Reads a BVE5 scenario as text, honouring its encoding declaration; null for other or unreadable files.</summary>
		public static string ReadScenarioText(string scenarioPath)
		{
			if (string.IsNullOrEmpty(scenarioPath) || !File.Exists(scenarioPath)) return null;
			try
			{
				byte[] bytes = File.ReadAllBytes(scenarioPath);
				int headLen = Math.Min(bytes.Length, 256);
				string headText = Utf8.GetString(bytes, 0, headLen);
				int nl = headText.IndexOf('\n');
				string headerLine = (nl >= 0 ? headText.Substring(0, nl) : headText).Trim('\r', ' ', '\t').TrimStart((char)65279);
				if (!headerLine.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase)) return null;

				return headerLine.IndexOf("shift_jis", StringComparison.OrdinalIgnoreCase) >= 0
					? ShiftJis.GetString(bytes)
					: DecodeText(bytes);
			}
			catch
			{
				return null;
			}
		}

		private static ContentFormat DetectRouteCore(string routePath, out string imagePath, out List<string> vehiclePaths)
		{
			imagePath = null;
			vehiclePaths = null;
			string text = ReadScenarioText(routePath);
			if (text == null) return ContentFormat.None;
			string dir = System.IO.Path.GetDirectoryName(routePath) ?? string.Empty;
			ContentFormat result = ContentFormat.None;
			int pos = 0;
			while (pos < text.Length)
			{
				int lineEnd = text.IndexOf('\n', pos);
				int end = lineEnd < 0 ? text.Length : lineEnd;
				string line = text.Substring(pos, end - pos).Trim('\r').Trim();
				int eq = line.IndexOf('=');
				string key = eq > 0 ? line.Substring(0, eq).Trim() : string.Empty;
				if (string.Equals(key, "Image", StringComparison.OrdinalIgnoreCase))
				{
					string img = line.Substring(eq + 1).Trim().Trim('"');
					if (img.Length > 0 && imagePath == null)
					{
						imagePath = ResolvePath(dir, img);
					}
				}
				else if (string.Equals(key, "Vehicle", StringComparison.OrdinalIgnoreCase))
				{
					foreach (string part in line.Substring(eq + 1).Trim().Split('|'))
					{
						string p = part.Trim().Trim('"');
						int star = p.IndexOf('*');
						if (star > 0) p = p.Substring(0, star).Trim();
						if (p.Length == 0) continue;
						string full = ResolvePath(dir, p);
						if (vehiclePaths == null) vehiclePaths = new List<string>();
						vehiclePaths.Add(full);
						result |= DetectVehicle(full);
					}
				}
				if (lineEnd < 0) break;
				pos = lineEnd + 1;
			}
			return result;
		}

		private static string ResolvePath(string dir, string relative)
		{
			string p = relative.Replace('\\', System.IO.Path.DirectorySeparatorChar).Replace('/', System.IO.Path.DirectorySeparatorChar);
			try
			{
				return System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(p) ? p : System.IO.Path.Combine(dir, p));
			}
			catch
			{
				return p;
			}
		}

		/// <summary>Classifies a train folder from its vehicle file(s) (vehicle.txt, train.dat, train.txt,
		/// then other top-level .txt files). MSTS .con files are version-neutral.</summary>
		public static ContentFormat DetectTrain(string path)
		{
			if (Directory.Exists(path))
			{
				ContentFormat result = ContentFormat.None;
				string[] priority = { "vehicle.txt", "train.dat", "train.txt" };
				for (int i = 0; i < priority.Length; i++)
				{
					string candidate = System.IO.Path.Combine(path, priority[i]);
					if (File.Exists(candidate))
					{
						result |= DetectVehicle(candidate);
					}
				}
				if (result == ContentFormat.None)
				{
					try
					{
						string[] txtFiles = Directory.GetFiles(path, "*.txt");
						Array.Sort(txtFiles, (a, b) =>
						{
							bool av = System.IO.Path.GetFileName(a).StartsWith("vehicle", StringComparison.OrdinalIgnoreCase);
							bool bv = System.IO.Path.GetFileName(b).StartsWith("vehicle", StringComparison.OrdinalIgnoreCase);
							return av != bv ? (av ? -1 : 1) : StringComparer.OrdinalIgnoreCase.Compare(a, b);
						});
						foreach (string file in txtFiles)
						{
							result |= DetectVehicle(file);
							if (result != ContentFormat.None) break;
						}
					}
					catch
					{
						// permissions
					}
				}
				return result;
			}
			return ContentFormat.None;
		}
	}
}
