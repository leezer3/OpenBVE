using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace OpenBveApi.Interface
{
	/// <summary>
	/// Lazily-loaded part of a language file. All languages expose their display metadata immediately,
	/// but only the fallback language and the selected language pay for the full XML parse at startup.
	/// </summary>
	public partial class NewLanguage
	{
		private readonly object loadLock = new object();
		private string lazyFile;
		private bool fullyLoaded;
		private bool loading;

		/// <summary>Creates a language with metadata only. The full translation tables are loaded on first use.</summary>
		internal NewLanguage(Stream languageStream, string fileName, bool lazyLoad)
		{
			Code = Path.GetFileNameWithoutExtension(fileName); // n.b. filename must be language code
			FallbackCodes = new List<string> { "en-US" };
			if (!lazyLoad)
			{
				throw new ArgumentException("Use the non-lazy constructor for a full load.", nameof(lazyLoad));
			}
			lazyFile = fileName;
			ReadMetadata(languageStream);
		}

		/// <summary>Loads the full translation tables if this language was created in metadata-only mode.</summary>
		internal void EnsureFullyLoaded()
		{
			if (lazyFile == null || fullyLoaded)
			{
				return;
			}
			lock (loadLock)
			{
				if (fullyLoaded || loading)
				{
					return;
				}
				loading = true;
				try
				{
					NewLanguage full;
					using (FileStream stream = new FileStream(lazyFile, FileMode.Open, FileAccess.Read))
					{
						full = new NewLanguage(stream, lazyFile);
					}
					TranslationGroups.Clear();
					foreach (KeyValuePair<string, TranslationGroup> pair in full.TranslationGroups)
					{
						TranslationGroups.Add(pair.Key, pair.Value);
					}
					Name = full.Name;
					Flag = full.Flag;
					Contributors = full.Contributors;
					QuickReferences = full.QuickReferences;
					KeyInfos = full.KeyInfos;
					fullyLoaded = true;
				}
				catch
				{
					// Same behaviour as the original constructor: a broken language file yields an empty language.
					fullyLoaded = true;
				}
				finally
				{
					loading = false;
				}
			}
		}

		/// <summary>Reads only the small 'language' group needed by the language dropdown.</summary>
		private void ReadMetadata(Stream languageStream)
		{
			try
			{
				using (XmlReader reader = XmlReader.Create(languageStream))
				{
					while (reader.Read())
					{
						if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "group" ||
						    !string.Equals(reader.GetAttribute("id"), "language", StringComparison.Ordinal))
						{
							continue;
						}
						while (reader.Read())
						{
							if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "group")
							{
								return;
							}
							if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "trans-unit")
							{
								continue;
							}
							string id = reader.GetAttribute("id");
							string source = null;
							string target = null;
							using (XmlReader unit = reader.ReadSubtree())
							{
								unit.Read();
								if (unit.ReadToFollowing("source") || unit.ReadToFollowing("ns0:source"))
								{
									source = unit.ReadElementContentAsString();
								}
								if (unit.ReadToFollowing("target") || unit.ReadToFollowing("ns0:target"))
								{
									target = unit.ReadElementContentAsString();
								}
							}
							ApplyMetadata(id, target ?? source);
						}
					}
				}
			}
			catch
			{
				// Metadata is best-effort; the full load will populate everything if needed.
			}
		}

		private void ApplyMetadata(string id, string value)
		{
			switch (id)
			{
				case "name":
					Name = value;
					break;
				case "flag":
					Flag = value;
					break;
				case "contributors":
					Contributors = value;
					break;
			}
		}
	}
}
