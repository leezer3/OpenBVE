using System;
using System.Collections.Generic;

namespace OpenBve
{
	/// <summary>
	/// Translation between Silk.NET.Input.Key and the plugin-facing
	/// OpenBveApi.Input.Key (a name-clone of the old OpenTK key enum — configs
	/// and plugins see only this; LibRender2's GLUI/menu key surface is
	/// OpenBveApi-typed too since the Phase 6 retype).
	/// Name-based parse first (case-insensitive), then an explicit alias table
	/// for the names that differ between Silk and OpenBveApi.
	/// Untranslatable keys (Silk World1/World2/KeypadEqual) report false.
	/// </summary>
	internal static class SilkKeyTranslation
	{
		private static readonly Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key> silkToApi = BuildSilkToApi();
		private static readonly Dictionary<OpenBveApi.Input.Key, Silk.NET.Input.Key> apiToSilk = BuildApiToSilk();

		private static Dictionary<Silk.NET.Input.Key, OpenBveApi.Input.Key> BuildSilkToApi()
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
			// Names that differ between Silk.NET.Input.Key and OpenTK's enum.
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

		private static Dictionary<OpenBveApi.Input.Key, Silk.NET.Input.Key> BuildApiToSilk()
		{
			Dictionary<OpenBveApi.Input.Key, Silk.NET.Input.Key> map = new Dictionary<OpenBveApi.Input.Key, Silk.NET.Input.Key>();
			foreach (OpenBveApi.Input.Key apiKey in Enum.GetValues(typeof(OpenBveApi.Input.Key)))
			{
				Silk.NET.Input.Key silkKey;
				if (Enum.TryParse(apiKey.ToString(), true, out silkKey))
				{
					map[apiKey] = silkKey;
				}
			}
			// Inverse of the differing names above. Enum.GetValues de-duplicates
			// aliases (LShift etc. share values), so only canonical names land here.
			map[OpenBveApi.Input.Key.Quote] = Silk.NET.Input.Key.Apostrophe;
			map[OpenBveApi.Input.Key.Plus] = Silk.NET.Input.Key.Equal;
			map[OpenBveApi.Input.Key.Grave] = Silk.NET.Input.Key.GraveAccent;
			map[OpenBveApi.Input.Key.BracketLeft] = Silk.NET.Input.Key.LeftBracket;
			map[OpenBveApi.Input.Key.BracketRight] = Silk.NET.Input.Key.RightBracket;
			map[OpenBveApi.Input.Key.WinLeft] = Silk.NET.Input.Key.SuperLeft;
			map[OpenBveApi.Input.Key.WinRight] = Silk.NET.Input.Key.SuperRight;
			map[OpenBveApi.Input.Key.Number0] = Silk.NET.Input.Key.Number0;
			map[OpenBveApi.Input.Key.Number1] = Silk.NET.Input.Key.Number1;
			map[OpenBveApi.Input.Key.Number2] = Silk.NET.Input.Key.Number2;
			map[OpenBveApi.Input.Key.Number3] = Silk.NET.Input.Key.Number3;
			map[OpenBveApi.Input.Key.Number4] = Silk.NET.Input.Key.Number4;
			map[OpenBveApi.Input.Key.Number5] = Silk.NET.Input.Key.Number5;
			map[OpenBveApi.Input.Key.Number6] = Silk.NET.Input.Key.Number6;
			map[OpenBveApi.Input.Key.Number7] = Silk.NET.Input.Key.Number7;
			map[OpenBveApi.Input.Key.Number8] = Silk.NET.Input.Key.Number8;
			map[OpenBveApi.Input.Key.Number9] = Silk.NET.Input.Key.Number9;
			return map;
		}

		/// <summary>Silk key -> plugin-facing OpenBveApi key. False when untranslatable.</summary>
		internal static bool TryTranslate(Silk.NET.Input.Key silkKey, out OpenBveApi.Input.Key apiKey)
		{
			return silkToApi.TryGetValue(silkKey, out apiKey);
		}

		/// <summary>Plugin-facing key -> Silk key (reverse direction for polling grabs).</summary>
		internal static bool TryTranslateToSilk(OpenBveApi.Input.Key apiKey, out Silk.NET.Input.Key silkKey)
		{
			return apiToSilk.TryGetValue(apiKey, out silkKey);
		}

		/// <summary>Polls the game window's Silk keyboard for a plugin-facing key (controls grab UI).</summary>
		internal static bool IsApiKeyPressed(OpenBveApi.Input.Key apiKey)
		{
			Silk.NET.Input.Key silkKey;
			return Program.SilkKeyboard != null
				&& TryTranslateToSilk(apiKey, out silkKey)
				&& Program.SilkKeyboard.IsKeyPressed(silkKey);
		}
	}
}

