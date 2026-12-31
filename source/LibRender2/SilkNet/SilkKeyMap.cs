using System;
using System.Collections.Generic;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Translation from Silk.NET.Input.Key to the plugin-facing OpenBveApi.Input.Key
	/// (a name-clone of the old OpenTK enum), for hosts whose windows/input are Silk
	/// but whose LibRender2 menu key surface is OpenBveApi-typed. Name-based
	/// parse first (case-insensitive), then an explicit alias table for differing
	/// names.
	/// </summary>
	public static class SilkKeyMap
	{
		private static readonly Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key> silkToApi = Build();

		private static Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key> Build()
		{
			Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key> map = new Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key>();
			foreach (Silk.NET.Input.Key silkKey in Enum.GetValues(typeof(Silk.NET.Input.Key)))
			{
				OpenBveApi.Input.Key apiKey;
				if (Enum.TryParse(silkKey.ToString(), true, out apiKey))
				{
					map[silkKey] = apiKey;
				}
			}
			map[Silk.NET.Input.Key.Apostrophe] = OpenBveApi.Input.Key.Quote;
			map[Silk.NET.Input.Key.Equal] = OpenBveApi.Input.Key.Plus;
			map[Silk.NET.Input.Key.GraveAccent] = OpenBveApi.Input.Key.Grave;
			map[Silk.NET.Input.Key.LeftBracket] = OpenBveApi.Input.Key.BracketLeft;
			map[Silk.NET.Input.Key.RightBracket] = OpenBveApi.Input.Key.BracketRight;
			map[Silk.NET.Input.Key.SuperLeft] = OpenBveApi.Input.Key.WinLeft;
			map[Silk.NET.Input.Key.SuperRight] = OpenBveApi.Input.Key.WinRight;
			map[Silk.NET.Input.Key.D0] = OpenBveApi.Input.Key.Number0;
			return map;
		}

		/// <summary>Silk key -> OpenBveApi key. False when untranslatable.</summary>
		public static bool TryTranslate(Silk.NET.Input.Key silkKey, out OpenBveApi.Input.Key apiKey)
		{
			return silkToApi.TryGetValue(silkKey, out apiKey);
		}
	}
}
