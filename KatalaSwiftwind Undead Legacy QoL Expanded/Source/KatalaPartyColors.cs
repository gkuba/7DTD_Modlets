using System;
using System.IO;
using System.Xml.Linq;
using UnityEngine;

// Party member colours (name tags, map and compass markers) in the Dracula theme.
// Switched with Settings.xml in the mod folder: <PartyColors dracula="true"/>. Read once at game start.
public static class KatalaPartyColors
{
	private static readonly Color[] Dracula =
	{
		Hex(0xBD, 0x93, 0xF9), // purple: first party slot
		Hex(0x50, 0xFA, 0x7B), // green
		Hex(0x8B, 0xE9, 0xFD), // cyan
		Hex(0xF1, 0xFA, 0x8C), // yellow
		Hex(0xFF, 0x79, 0xC6), // pink
		Hex(0xFF, 0xB8, 0x6C), // orange
		Hex(0xFF, 0x55, 0x55), // red
		Hex(0xF8, 0xF8, 0xF2), // foreground white
	};

	private static Color Hex(int r, int g, int b)
	{
		return new Color32((byte)r, (byte)g, (byte)b, 255);
	}

	public static void Apply(string modPath)
	{
		try
		{
			bool enabled = true;
			string file = Path.Combine(modPath, "Settings.xml");
			if (File.Exists(file))
			{
				XElement node = XDocument.Load(file).Root?.Element("PartyColors");
				string value = node != null ? (string)node.Attribute("dracula") : null;
				if (value != null) enabled = !string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			}

			if (!enabled)
			{
				Log.Out("[KatalaQoL] Party colours: Dracula theme off (Settings.xml).");
				return;
			}

			Color[] colors = Constants.TrackedFriendColors;
			for (int i = 0; i < colors.Length; i++) colors[i] = Dracula[i % Dracula.Length];
			Log.Out("[KatalaQoL] Party colours: Dracula theme on.");
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Party colours: " + ex.Message);
		}
	}
}
