// Based on Clear Quest Fix by Bio (Nexus 12606): https://www.nexusmods.com/7daystodie/mods/12606
// Rescues clear quests that stall on a room whose sleepers never spawn. When the last room of a clear quest sits untriggered
// with a quest player inside the building, it is woken after a wait (per POI difficulty tier) so its sleepers spawn.
// If a woken room still has nothing that exists to kill, it is marked cleared after a second wait. Server only.
// Waits and the scan interval are read from ClearQuestFix.xml in the mod folder, and again by the console command "cqf reload".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using HarmonyLib;
using UnityEngine;

namespace KatalaClearQuestFix
{
	public static class Feature
	{
		public static void Apply(Harmony harmony, string modPath)
		{
			Settings.Load(modPath);
			harmony.Patch(AccessTools.Method(typeof(QuestEventManager), "Update"), postfix: new HarmonyMethod(typeof(QuestEventManagerUpdate), "Postfix"));
		}

		public static void Say(string text)
		{
			KatalaTweaks.Write("Clear Quest Fix: " + text);
		}
	}

	public class ConsoleCmdClearQuestFix : ConsoleCmdAbstract
	{
		public override bool IsExecuteOnClient => false;

		public override string[] getCommands()
		{
			return new string[2] { "clearquestfix", "cqf" };
		}

		public override string getDescription()
		{
			return "Show what Clear Quest Fix sees on quested POIs";
		}

		public override string getHelp()
		{
			return "Usage:\n  cqf                  - what every watched POI looks like right now\n  cqf verbose [on|off] - log every scan, not only actions\n  cqf trigger <tier|all> <secs> - wait before a stalled room is woken\n  cqf clear   <tier|all> <secs> - wait after that before it is marked cleared\n  cqf reload           - re-read ClearQuestFix.xml from the mod folder\n\nWaits are per POI difficulty tier, 1 to 6. Changes made with trigger and clear\nhold for this session; edit ClearQuestFix.xml to make them permanent.\n\nRun on the server. Sleeper volumes only exist on the authoritative world, so a\nremote client has nothing to report.";
		}

		public override void Execute(List<string> _params, CommandSenderInfo _senderInfo)
		{
			SdtdConsole console = SingletonMonoBehaviour<SdtdConsole>.Instance;
			string sub = _params.Count > 0 ? _params[0].ToLowerInvariant() : "";
			switch (sub)
			{
			case "":
				Rescue.Report(console.Output);
				break;
			case "reload":
				console.Output(Settings.Reload()
					? "[ClearQuestFix] Reloaded ClearQuestFix.xml: " + Settings.Summary() + "."
					: "[ClearQuestFix] No ClearQuestFix.xml at " + Settings.SettingsPath + "; defaults restored: " + Settings.Summary() + ".");
				break;
			case "verbose":
				Settings.Verbose = _params.Count > 1 ? _params[1].ToLowerInvariant() != "off" : !Settings.Verbose;
				console.Output("[ClearQuestFix] Verbose logging " + (Settings.Verbose ? "on" : "off") + ".");
				break;
			case "trigger":
			case "clear":
			{
				if (_params.Count < 3)
				{
					console.Output("[ClearQuestFix] Usage: cqf " + sub + " <tier 1-6 or all> <seconds>");
					break;
				}
				float seconds;
				if (!float.TryParse(_params[2], out seconds) || seconds < Settings.MinWait)
				{
					console.Output("[ClearQuestFix] Give a number of seconds, " + Settings.MinWait + " or more.");
					break;
				}
				float[] table = sub == "trigger" ? Settings.TriggerAfterTier : Settings.ClearAfterTier;
				if (_params[1].ToLowerInvariant() == "all")
				{
					for (int i = Settings.MinTier; i <= Settings.MaxTier; i++) table[i] = seconds;
				}
				else
				{
					int tier;
					if (!int.TryParse(_params[1], out tier) || tier < Settings.MinTier || tier > Settings.MaxTier)
					{
						console.Output("[ClearQuestFix] Tier must be 1 to 6, or 'all'.");
						break;
					}
					table[tier] = seconds;
				}
				console.Output("[ClearQuestFix] " + Settings.Summary() + ". Holds for this session; edit ClearQuestFix.xml to keep it.");
				break;
			}
			default:
				console.Output(getHelp());
				break;
			}
		}
	}

	public static class QuestEventManagerUpdate
	{
		public static void Postfix()
		{
			Rescue.Tick();
		}
	}

	public static class Rescue
	{
		private static readonly Dictionary<SleeperVolume, VolumeState> states = new Dictionary<SleeperVolume, VolumeState>();

		private static float nextScan;

		public static void Tick()
		{
			if (Time.time < nextScan) return;
			nextScan = Time.time + Settings.ScanEvery;
			ConnectionManager connections = SingletonMonoBehaviour<ConnectionManager>.Instance;
			if (connections != null && !connections.IsServer) return;
			GameManager gm = GameManager.Instance;
			World world = gm != null ? gm.World : null;
			QuestEventManager quests = QuestEventManager.Current;
			if (world == null || quests == null || quests.SleeperVolumeUpdateDictionary == null) return;
			foreach (KeyValuePair<Vector3, SleeperEventData> entry in quests.SleeperVolumeUpdateDictionary)
			{
				try
				{
					Examine(entry.Value, world);
				}
				catch (Exception ex)
				{
					Feature.Say("examining the POI at " + entry.Key + " failed: " + ex.Message);
				}
			}
		}

		private static void Examine(SleeperEventData data, World world)
		{
			if (data == null || data.SleeperVolumes == null || data.SleeperVolumes.Count == 0) return;
			// Only the last room(s) of the quest are of interest: while more rooms are left than the game shows dots for, keep clocks at zero.
			if (data.SleeperVolumes.Count > Math.Max(1, data.ShowQuestClearCount))
			{
				for (int i = 0; i < data.SleeperVolumes.Count; i++) State(data.SleeperVolumes[i]).Reset();
				return;
			}
			for (int j = 0; j < data.SleeperVolumes.Count; j++) Consider(data.SleeperVolumes[j], world, data);
		}

		private static void Consider(SleeperVolume volume, World world, SleeperEventData data)
		{
			VolumeState state = State(volume);
			Diagnosis diagnosis = Inspect.Read(volume, world);
			if (diagnosis == Diagnosis.Fine || diagnosis == Diagnosis.OwesLiving)
			{
				if (state.Last != diagnosis && Settings.Verbose)
				{
					Feature.Say(Inspect.Describe(volume, world) + " -> " + diagnosis);
				}
				if (diagnosis == Diagnosis.Fine)
				{
					states.Remove(volume);
					return;
				}
				state.Reset();
				state.Last = diagnosis;
				return;
			}
			EntityPlayer player = Inspect.QuestPlayerInPrefab(volume, world, data.EntityList);
			if (player == null)
			{
				state.Last = diagnosis;
				return;
			}
			if (state.Last != diagnosis)
			{
				state.Last = diagnosis;
				state.Waiting = 0f;
				state.LoggedAtWait = -1;
				Feature.Say("watching " + Inspect.Describe(volume, world) + " | diagnosis " + diagnosis + " | player " + player.EntityName + " inside");
			}
			state.Waiting += Settings.ScanEvery;
			if (Settings.Verbose)
			{
				int minute = (int)(state.Waiting / 60f);
				if (minute != state.LoggedAtWait)
				{
					state.LoggedAtWait = minute;
					Feature.Say(Inspect.Describe(volume, world) + " | " + diagnosis + " | waiting " + state.Waiting.ToString("0") + "s");
				}
			}
			if (diagnosis == Diagnosis.Untriggered && !state.Triggered && state.Waiting >= Settings.TriggerAfter(volume))
			{
				Trigger(volume, world, player, state);
			}
			else if (state.Waiting >= Settings.ClearAfter(volume) && !state.Cleared)
			{
				Clear(volume, world, state);
			}
		}

		private static void Trigger(SleeperVolume volume, World world, EntityPlayer player, VolumeState state)
		{
			Feature.Say("TRIGGER after " + state.Waiting.ToString("0") + "s: " + Inspect.Describe(volume, world));
			volume.OnTriggered(player, world, 0);
			state.Triggered = true;
			state.Waiting = 0f;
			Feature.Say("TRIGGER done: " + Inspect.Describe(volume, world));
		}

		private static void Clear(SleeperVolume volume, World world, VolumeState state)
		{
			Feature.Say("CLEAR after " + state.Waiting.ToString("0") + "s, nothing spawnable: " + Inspect.Describe(volume, world));
			volume.respawnMap.Clear();
			volume.isSpawning = false;
			int days = GamePrefs.GetInt(EnumGamePrefs.LootRespawnDays);
			if (days <= 0) days = 30;
			volume.respawnTime = world.worldTime + (uint)(days * 24000);
			volume.wasCleared = true;
			state.Cleared = true;
			state.Waiting = 0f;
		}

		private static VolumeState State(SleeperVolume volume)
		{
			VolumeState state;
			if (!states.TryGetValue(volume, out state))
			{
				state = new VolumeState();
				states[volume] = state;
			}
			return state;
		}

		public static void Report(Action<string> output)
		{
			GameManager gm = GameManager.Instance;
			World world = gm != null ? gm.World : null;
			QuestEventManager quests = QuestEventManager.Current;
			if (world == null || quests == null || quests.SleeperVolumeUpdateDictionary == null)
			{
				output("No world or quest manager - is this the server?");
				return;
			}
			if (quests.SleeperVolumeUpdateDictionary.Count == 0)
			{
				output("No POI is being watched: nobody has a clear quest active.");
				return;
			}
			foreach (KeyValuePair<Vector3, SleeperEventData> entry in quests.SleeperVolumeUpdateDictionary)
			{
				SleeperEventData data = entry.Value;
				output("POI " + entry.Key + " | rooms left " + data.SleeperVolumes.Count + " | shows dots at " + data.ShowQuestClearCount);
				for (int i = 0; i < data.SleeperVolumes.Count; i++)
				{
					SleeperVolume volume = data.SleeperVolumes[i];
					VolumeState state = State(volume);
					output("   tier " + Settings.TierOf(volume) + " | trigger at " + Settings.TriggerAfter(volume).ToString("0") + "s, clear at " + Settings.ClearAfter(volume).ToString("0") + "s");
					output("   " + Inspect.Describe(volume, world) + " | " + Inspect.Read(volume, world) + " | waited " + state.Waiting.ToString("0") + "s"
						+ (state.Triggered ? " | triggered by this mod" : "") + (state.Cleared ? " | cleared by this mod" : ""));
				}
			}
		}
	}

	public static class Settings
	{
		public const string FileName = "ClearQuestFix.xml";

		public static readonly float[] TriggerAfterTier = new float[7] { 0f, 180f, 180f, 240f, 300f, 360f, 360f };

		public static readonly float[] ClearAfterTier = new float[7] { 0f, 240f, 240f, 360f, 480f, 600f, 600f };

		public static float ScanEvery = DefaultScanEvery;

		public static bool Verbose;

		public const int MinTier = 1;

		public const int MaxTier = 6;

		public const float MinWait = 10f;

		private const float DefaultScanEvery = 5f;

		private static readonly float[] defaultTrigger = (float[])TriggerAfterTier.Clone();

		private static readonly float[] defaultClear = (float[])ClearAfterTier.Clone();

		public static string SettingsPath { get; private set; }

		public static void Load(string modPath)
		{
			SettingsPath = Path.Combine(modPath, FileName);
			Reload();
		}

		private static void Defaults()
		{
			Array.Copy(defaultTrigger, TriggerAfterTier, TriggerAfterTier.Length);
			Array.Copy(defaultClear, ClearAfterTier, ClearAfterTier.Length);
			ScanEvery = DefaultScanEvery;
			Verbose = false;
		}

		public static bool Reload()
		{
			Defaults();
			if (SettingsPath == null || !File.Exists(SettingsPath))
			{
				Feature.Say("no " + FileName + " found; using the built-in defaults.");
				return false;
			}
			try
			{
				XElement root = XDocument.Load(SettingsPath).Root;
				if (root == null)
				{
					Feature.Say(FileName + " is empty; using the built-in defaults.");
					return false;
				}
				ReadTiers(root.Element("TriggerAfter"), TriggerAfterTier, "TriggerAfter");
				ReadTiers(root.Element("ClearAfter"), ClearAfterTier, "ClearAfter");
				float scan = ReadFloat(root.Element("ScanEverySeconds"), "ScanEverySeconds", ScanEvery);
				if (scan < 1f) Feature.Say("ScanEverySeconds " + scan + " is below 1; keeping " + ScanEvery + ".");
				else ScanEvery = scan;
				Verbose = ReadBool(root.Element("Verbose"), "Verbose", Verbose);
				Feature.Say("loaded " + FileName + ": " + Summary() + "; scan every " + ScanEvery.ToString("0.#") + "s; verbose " + (Verbose ? "on" : "off") + ".");
				return true;
			}
			catch (Exception ex)
			{
				Feature.Say("could not read " + FileName + " (" + ex.Message + "); using the built-in defaults.");
				Defaults();
				return false;
			}
		}

		private static void ReadTiers(XElement element, float[] table, string name)
		{
			if (element == null) return;
			for (int i = MinTier; i <= MaxTier; i++)
			{
				XAttribute attr = element.Attribute("tier" + i);
				if (attr == null) continue;
				float value;
				if (!float.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
				{
					Feature.Say(name + " tier" + i + "=\"" + attr.Value + "\" is not a number; keeping " + table[i].ToString("0") + "s.");
				}
				else if (value < MinWait)
				{
					Feature.Say(name + " tier" + i + "=" + value.ToString("0") + " is under the " + MinWait.ToString("0") + "s minimum; keeping " + table[i].ToString("0") + "s.");
				}
				else
				{
					table[i] = value;
				}
			}
		}

		private static float ReadFloat(XElement element, string name, float fallback)
		{
			XAttribute attr = element != null ? element.Attribute("value") : null;
			if (attr == null) return fallback;
			float value;
			if (float.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
			Feature.Say(name + " value=\"" + attr.Value + "\" is not a number; keeping " + fallback + ".");
			return fallback;
		}

		private static bool ReadBool(XElement element, string name, bool fallback)
		{
			XAttribute attr = element != null ? element.Attribute("value") : null;
			if (attr == null) return fallback;
			bool value;
			if (bool.TryParse(attr.Value, out value)) return value;
			Feature.Say(name + " value=\"" + attr.Value + "\" is not true or false; keeping " + fallback + ".");
			return fallback;
		}

		public static int TierOf(SleeperVolume volume)
		{
			int tier = 1;
			if (volume != null && volume.PrefabInstance != null && volume.PrefabInstance.prefab != null) tier = volume.PrefabInstance.prefab.DifficultyTier;
			return Math.Max(MinTier, Math.Min(MaxTier, tier));
		}

		public static float TriggerAfter(SleeperVolume volume)
		{
			return TriggerAfterTier[TierOf(volume)];
		}

		public static float ClearAfter(SleeperVolume volume)
		{
			return ClearAfterTier[TierOf(volume)];
		}

		public static string Summary()
		{
			string text = "";
			for (int i = MinTier; i <= MaxTier; i++)
			{
				text += (i == 1 ? "" : ", ") + "T" + i + " " + TriggerAfterTier[i].ToString("0") + "s/" + ClearAfterTier[i].ToString("0") + "s";
			}
			return text;
		}
	}

	public enum Diagnosis
	{
		Fine,
		Untriggered,
		OwesLiving,
		OwesMissing
	}

	public class VolumeState
	{
		public Diagnosis Last;

		public float Waiting;

		public bool Triggered;

		public bool Cleared;

		public int LoggedAtWait = -1;

		public void Reset()
		{
			Last = Diagnosis.Fine;
			Waiting = 0f;
			LoggedAtWait = -1;
		}
	}

	public static class Inspect
	{
		public static bool WasTriggered(SleeperVolume v)
		{
			return v.isSpawned || v.isSpawning || v.numSpawned > 0 || v.respawnMap.Count > 0;
		}

		public static List<int> LivingOwed(SleeperVolume v, World world)
		{
			List<int> list = new List<int>();
			foreach (KeyValuePair<int, SleeperVolume.RespawnData> item in v.respawnMap)
			{
				EntityAlive alive = ((WorldBase)world).GetEntity(item.Key) as EntityAlive;
				if (alive != null && !alive.IsDead()) list.Add(item.Key);
			}
			return list;
		}

		public static Diagnosis Read(SleeperVolume v, World world)
		{
			if (v.wasCleared) return Diagnosis.Fine;
			if (!WasTriggered(v)) return Diagnosis.Untriggered;
			return LivingOwed(v, world).Count <= 0 ? Diagnosis.OwesMissing : Diagnosis.OwesLiving;
		}

		// A living quest player standing inside the POI's footprint (or within 60 blocks of the room when it has no prefab).
		public static EntityPlayer QuestPlayerInPrefab(SleeperVolume v, World world, List<int> questPlayerIds)
		{
			PrefabInstance prefab = v.PrefabInstance;
			if (questPlayerIds == null) return null;
			for (int i = 0; i < questPlayerIds.Count; i++)
			{
				EntityPlayer player = ((WorldBase)world).GetEntity(questPlayerIds[i]) as EntityPlayer;
				if (player == null || player.IsSpectator || player.IsDead()) continue;
				if (prefab != null)
				{
					Vector3i min = prefab.boundingBoxPosition;
					Vector3i max = prefab.boundingBoxPosition + prefab.boundingBoxSize;
					Vector3 pos = player.position;
					if (pos.x >= min.x && pos.x <= max.x && pos.z >= min.z && pos.z <= max.z) return player;
				}
				else if (Vector3.Distance(player.position, v.Center) < 60f)
				{
					return player;
				}
			}
			return null;
		}

		public static string Describe(SleeperVolume v, World world)
		{
			return (v.PrefabInstance != null ? v.PrefabInstance.name : "?") + " at " + v.BoxMin + " | triggered " + WasTriggered(v) + " | spawning " + v.isSpawning
				+ " | spawned " + v.numSpawned + " | owed " + v.respawnMap.Count + " (alive " + LivingOwed(v, world).Count + ") | cleared " + v.wasCleared;
		}
	}
}
