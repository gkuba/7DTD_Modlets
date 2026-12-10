using System;
using System.IO;
using System.Xml.Linq;

// Reads true/false switches from Settings.xml in the mod folder: <Features UpgradesFromStorage="true" ... />.
public static class KatalaSettings
{
	public static bool Bool(string modPath, string name, bool fallback)
	{
		try
		{
			string file = Path.Combine(modPath, "Settings.xml");
			if (!File.Exists(file)) return fallback;
			XElement features = XDocument.Load(file).Root?.Element("Features");
			string value = features != null ? (string)features.Attribute(name) : null;
			if (value == null) return fallback;
			return !string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return fallback;
		}
	}
}
