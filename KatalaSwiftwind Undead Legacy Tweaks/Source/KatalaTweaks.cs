using System;
using System.IO;
using System.Collections.Generic;
using System.Xml.Linq;
using HarmonyLib;

// Entry point: the game calls InitMod for every mod DLL in its Mods folder.
public class KatalaTweaksMod : IModApi
{
	public void InitMod(Mod _modInstance)
	{
		try
		{
			KatalaTweaks.Init(_modInstance.Path);
			if (KatalaTweaks.FuelSaverOn)
			{
				new Harmony("katalaswiftwind.ul.tweaks").PatchAll(typeof(KatalaTweaksMod).Assembly);
			}
			if (KatalaTweaks.SharedResearchOn)
			{
				KatalaSharedResearch.Register();
			}
		}
		catch (Exception e)
		{
			Log.Error("[KatalaTweaks] Failed to start: " + e);
		}
		try
		{
			if (KatalaTweaks.ClearQuestFixOn)
			{
				KatalaClearQuestFix.Feature.Apply(new Harmony("katalaswiftwind.ul.tweaks.clearquestfix"), _modInstance.Path);
			}
		}
		catch (Exception e)
		{
			Log.Error("[KatalaTweaks] Failed to start: " + e);
		}
	}
}

// Settings (Settings.xml in the mod folder) and the log file (Logs/KatalaTweaks.log, rotated at 2 MB).
public static class KatalaTweaks
{
	public const string Version = "1.1";
	private const long MaxLogBytes = 2L * 1024 * 1024;
	private static readonly object logLock = new object();

	public static string ModPath = "";
	private static string logFile = "";

	public static bool FuelSaverOn = true;
	public static float FuelDelaySeconds = 30f;
	public static bool FuelIncludeCampfires = false;
	public static bool FuelWhenOutputFull = false;
	public static bool FuelLogging = false;
	public static readonly HashSet<string> FuelExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


	public static bool ClearQuestFixOn = true;

	public static bool SharedResearchOn = true;
	public static float ResearchIntervalSeconds = 5f;
	public static bool ResearchRestore = true;
	public static bool ResearchLogging = true;

	public static void Init(string modPath)
	{
		ModPath = modPath;
		string logDir = Path.Combine(modPath, "Logs");
		Directory.CreateDirectory(logDir);
		logFile = Path.Combine(logDir, "KatalaTweaks.log");
		LoadSettings(Path.Combine(modPath, "Settings.xml"));
		Write("Loaded v" + Version + " | FuelSaver=" + FuelSaverOn + " (delay " + FuelDelaySeconds + "s, campfires " + FuelIncludeCampfires + ", output full " + FuelWhenOutputFull + ", excluded " + FuelExcluded.Count + ") | SharedResearch=" + SharedResearchOn + " (every " + ResearchIntervalSeconds + "s, restore " + ResearchRestore + ")");
	}

	private static void LoadSettings(string file)
	{
		if (!File.Exists(file))
		{
			Write("Settings.xml not found, using defaults.");
			return;
		}
		try
		{
			XElement root = XDocument.Load(file).Root;
			XElement fuel = root.Element("FuelSaver");
			if (fuel != null)
			{
				FuelSaverOn = Bool(fuel, "enabled", FuelSaverOn);
				FuelDelaySeconds = Math.Max(0f, Float(fuel, "delaySeconds", FuelDelaySeconds));
				FuelIncludeCampfires = Bool(fuel, "includeCampfires", FuelIncludeCampfires);
				FuelWhenOutputFull = Bool(fuel, "turnOffWhenOutputFull", FuelWhenOutputFull);
				FuelLogging = Bool(fuel, "logging", FuelLogging);
				foreach (XElement ex in fuel.Elements("Exclude"))
				{
					string n = (string)ex.Attribute("name");
					if (!string.IsNullOrWhiteSpace(n)) FuelExcluded.Add(n.Trim());
				}
			}
			XElement clearQuest = root.Element("ClearQuestFix");
			if (clearQuest != null)
			{
				ClearQuestFixOn = Bool(clearQuest, "enabled", ClearQuestFixOn);
			}
			XElement research = root.Element("SharedResearch");
			if (research != null)
			{
				SharedResearchOn = Bool(research, "enabled", SharedResearchOn);
				ResearchIntervalSeconds = Math.Max(1f, Float(research, "checkIntervalSeconds", ResearchIntervalSeconds));
				ResearchRestore = Bool(research, "restoreFromHistory", ResearchRestore);
				ResearchLogging = Bool(research, "logging", ResearchLogging);
			}
		}
		catch (Exception e)
		{
			Write("Settings.xml could not be read, using defaults: " + e.Message);
		}
	}

	private static bool Bool(XElement e, string attr, bool def)
	{
		bool v;
		return bool.TryParse((string)e.Attribute(attr), out v) ? v : def;
	}

	private static float Float(XElement e, string attr, float def)
	{
		float v;
		return float.TryParse((string)e.Attribute(attr), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
	}

	// Writes one timestamped line to the log file and to the game log.
	public static void Write(string text)
	{
		string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text;
		Log.Out("[KatalaTweaks] " + text);
		if (logFile.Length == 0) return;
		lock (logLock)
		{
			try
			{
				FileInfo fi = new FileInfo(logFile);
				if (fi.Exists && fi.Length > MaxLogBytes)
				{
					string old = logFile + ".old";
					if (File.Exists(old)) File.Delete(old);
					File.Move(logFile, old);
				}
				File.AppendAllText(logFile, line + Environment.NewLine);
			}
			catch (Exception)
			{
				// A log file problem must never break the game.
			}
		}
	}

	// Text from Localization.txt, or the built-in English text when the key is missing.
	public static string Text(string key, string english)
	{
		string t = Localization.Get(key, false);
		return string.IsNullOrEmpty(t) || string.Equals(t, key, StringComparison.Ordinal) ? english : t;
	}
}
