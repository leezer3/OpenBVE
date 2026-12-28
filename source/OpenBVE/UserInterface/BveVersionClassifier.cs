using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenBve
{
	/// <summary>Flags for which BVE engine a vehicle (and by extension a scenario or route) targets.</summary>
	[Flags]
	internal enum BveVersion
	{
		None = 0,
		Bve5 = 1,
		Bve6 = 2,
		Both = Bve5 | Bve6
	}

	/// <summary>
	/// Classifies BVE5/BVE6 vehicles, train folders and BVE5 scenario files by their ATS plugin keys.
	/// BVE5 is 32-bit and reads "Ats"/"Ats32"; BVE6 is 64-bit and reads "Ats64".
	/// The convention that separates dual-key packs:
	///   - Ats64 pointing at an x64/amd64 subfolder = BVE6-oriented pack.
	///   - Ats64 as a sibling "...64.dll" next to a plain Ats32 = older BVE5 pack with an added x64 build.
	///   - Ats64 only = BVE6. No ATS key = version-neutral (None).
	/// </summary>
	internal static class BveVersionClassifier
	{
		private static readonly Encoding ShiftJis = CreateShiftJis();
		private static readonly Encoding Utf8Strict = new UTF8Encoding(false, true);
		private struct RouteCacheEntry
		{
			public long Length;
			public long MtimeUtcTicks;
			public BveVersion Version;
			public string ImagePath;
			public List<string> VehiclePaths;
		}
		private static readonly Dictionary<string, RouteCacheEntry> RouteMemo =
			new Dictionary<string, RouteCacheEntry>(StringComparer.OrdinalIgnoreCase);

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

		public static BveVersion DetectVehicle(string vehiclePath)
		{
			string text;
			try
			{
				byte[] bytes = File.ReadAllBytes(vehiclePath);
				try
				{
					text = Utf8Strict.GetString(bytes);
				}
				catch (DecoderFallbackException)
				{
					text = ShiftJis.GetString(bytes);
				}
			}
			catch
			{
				return BveVersion.None;
			}

			string ats64 = KeyValue(text, "Ats64");
			bool has32 = KeyValue(text, "Ats32") != null || KeyValue(text, "Ats") != null;
			if (ats64 == null) return has32 ? BveVersion.Bve5 : BveVersion.None;

			if (IsInBitFolder(ats64)) return BveVersion.Bve6;
			if (!has32) return BveVersion.Bve6;
			return BveVersion.Bve5;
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

		/// <summary>Classifies a BVE5 scenario (.txt) via the vehicle file(s) referenced by its Vehicle lines.
		/// Other route formats (.csv/.rw/.dat) carry no ATS metadata and are version-neutral.
		/// Cached by path + size + mtime so changing the filter never re-reads scenario files.</summary>
		public static BveVersion DetectRoute(string routePath)
		{
			string imagePath;
			List<string> vehicles;
			return DetectRoute(routePath, out imagePath, out vehicles);
		}

		public static BveVersion DetectRoute(string routePath, out string imagePath)
		{
			List<string> vehicles;
			return DetectRoute(routePath, out imagePath, out vehicles);
		}

		public static BveVersion DetectRoute(string routePath, out string imagePath, out List<string> vehiclePaths)
		{
			imagePath = null;
			vehiclePaths = null;
			if (!string.Equals(System.IO.Path.GetExtension(routePath), ".txt", StringComparison.OrdinalIgnoreCase))
				return BveVersion.None;

			try
			{
				FileInfo info = new FileInfo(routePath);
				RouteCacheEntry cached;
				if (RouteMemo.TryGetValue(routePath, out cached) &&
					cached.Length == info.Length && cached.MtimeUtcTicks == info.LastWriteTimeUtc.Ticks)
				{
					imagePath = cached.ImagePath;
					vehiclePaths = cached.VehiclePaths;
					return cached.Version;
				}
				BveVersion version = DetectRouteCore(routePath, out imagePath, out vehiclePaths);
				RouteMemo[routePath] = new RouteCacheEntry
				{
					Length = info.Length,
					MtimeUtcTicks = info.LastWriteTimeUtc.Ticks,
					Version = version,
					ImagePath = imagePath,
					VehiclePaths = vehiclePaths
				};
				return version;
			}
			catch
			{
				return BveVersion.None;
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
			try
			{
				using (FileStream fs = new FileStream(scenarioPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
				{
					byte[] head = new byte[256];
					int headRead = fs.Read(head, 0, head.Length);
					string headText = Encoding.UTF8.GetString(head, 0, headRead);
					int nl = headText.IndexOf('\n');
					string headerLine = (nl >= 0 ? headText.Substring(0, nl) : headText).Trim('\r', ' ', '\t').TrimStart((char)65279);
					if (!headerLine.StartsWith("BveTs Scenario", StringComparison.OrdinalIgnoreCase)) return null;

					Encoding encoding;
					if (headerLine.IndexOf("shift_jis", StringComparison.OrdinalIgnoreCase) >= 0)
						encoding = ShiftJis;
					else if (headerLine.IndexOf("utf", StringComparison.OrdinalIgnoreCase) >= 0)
						encoding = new UTF8Encoding(false);
					else
						encoding = new UTF8Encoding(false, true);

					while (true)
					{
						try
						{
							fs.Seek(0, SeekOrigin.Begin);
							using (StreamReader reader = new StreamReader(fs, encoding, true, 1024, true))
								return reader.ReadToEnd();
						}
						catch (DecoderFallbackException)
						{
							if (encoding == ShiftJis) return null;
							encoding = ShiftJis;
						}
					}
				}
			}
			catch
			{
				return null;
			}
		}

		private static BveVersion DetectRouteCore(string routePath, out string imagePath, out List<string> vehiclePaths)
		{
			imagePath = null;
			vehiclePaths = null;
			string text = ReadScenarioText(routePath);
			if (text == null) return BveVersion.None;
			string dir = System.IO.Path.GetDirectoryName(routePath) ?? string.Empty;
			BveVersion result = BveVersion.None;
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
		public static BveVersion DetectTrain(string path)
		{
			if (Directory.Exists(path))
			{
				BveVersion result = BveVersion.None;
				string[] priority = { "vehicle.txt", "train.dat", "train.txt" };
				for (int i = 0; i < priority.Length; i++)
				{
					string candidate = System.IO.Path.Combine(path, priority[i]);
					if (File.Exists(candidate))
					{
						result |= DetectVehicle(candidate);
					}
				}
				if (result == BveVersion.None)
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
							if (result != BveVersion.None) break;
						}
					}
					catch
					{
						// permissions
					}
				}
				return result;
			}
			return BveVersion.None;
		}

		/// <summary>Version filter semantics:
		/// 0 = All, 1 = OpenBVE only (hide BVE5/BVE6), 2 = BVE5 only (None or Bve5), 3 = BVE6 only (Bve6).</summary>
		public static bool PassesFilter(BveVersion version, int filterMode)
		{
			if (filterMode <= 0) return true;
			if (filterMode == 1) return version == BveVersion.None;
			if (filterMode == 2) return version == BveVersion.None || version == BveVersion.Bve5;
			return version == BveVersion.Bve6;
		}
	}
}
