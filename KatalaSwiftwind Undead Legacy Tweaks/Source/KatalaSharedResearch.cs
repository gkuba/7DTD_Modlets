using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// Shared Research: every few seconds the server checks each party. If every member is a mutual ally of
// every other member, the researched Undead Legacy nodes of the whole party are shared with all members.
// Research is stored by Undead Legacy as one CVar per node (value above 0 = learned); we set the same CVars
// Undead Legacy sets itself, so nothing else is added to the save file.
public static class KatalaSharedResearch
{
	private const string OtherModFolder = "ZZZ_UL_AllyPartyResearch";
	private const float RestoreDelaySeconds = 10f;

	private static float nextCheck;
	private static bool otherModChecked;
	private static bool disabled;
	private static bool failed;

	// Parties that already got the "paused" message, with the member list it was sent for.
	private static readonly Dictionary<Party, string> pausedSent = new Dictionary<Party, string>();
	private static readonly Dictionary<string, HashSet<string>> history = new Dictionary<string, HashSet<string>>();
	private static readonly Dictionary<int, float> firstSeen = new Dictionary<int, float>();
	private static readonly HashSet<int> restored = new HashSet<int>();
	private static string historyDir;

	public static void Register()
	{
		ModEvents.GameUpdate.RegisterHandler(OnGameUpdate);
		ModEvents.PlayerDisconnected.RegisterHandler(OnPlayerDisconnected);
	}

	private static void OnPlayerDisconnected(ref ModEvents.SPlayerDisconnectedData data)
	{
		if (data.ClientInfo == null) return;
		if (firstSeen.ContainsKey(data.ClientInfo.entityId)) Info("Leave: entity " + data.ClientInfo.entityId);
		firstSeen.Remove(data.ClientInfo.entityId);
		restored.Remove(data.ClientInfo.entityId);
	}

	private static void OnGameUpdate(ref ModEvents.SGameUpdateData data)
	{
		if (disabled || failed) return;
		if (Time.time < nextCheck) return;
		nextCheck = Time.time + KatalaTweaks.ResearchIntervalSeconds;
		try
		{
			if (!ConnectionManager.Instance.IsServer) return;
			World world = GameManager.Instance.World;
			if (world == null || world.Players == null) return;
			if (!CheckOtherMod()) return;
			Tick(world);
		}
		catch (Exception e)
		{
			failed = true;
			KatalaTweaks.Write("Shared Research stopped after an error: " + e);
		}
	}

	// The other author's Ally Party Research does the same job. Running both would grant twice and show two messages, so ours steps aside.
	private static bool CheckOtherMod()
	{
		if (otherModChecked) return true;
		otherModChecked = true;
		foreach (Mod mod in ModManager.GetLoadedMods())
		{
			if (string.Equals(mod.FolderName, OtherModFolder, StringComparison.OrdinalIgnoreCase))
			{
				disabled = true;
				KatalaTweaks.Write("Shared Research is off: the mod folder " + OtherModFolder + " is installed and already shares research. Remove that folder to use this one.");
				return false;
			}
		}
		KatalaTweaks.Write("Shared Research ready: " + ULM_ResearchManager.GetAll().Count + " research nodes, language " + Localization.language);
		return true;
	}

	private static void Tick(World world)
	{
		List<EntityPlayer> players = world.Players.list;
		float now = Time.time;
		PersistentPlayerList persistent = GameManager.Instance.persistentPlayers;

		// History: remember what each online player has researched, and restore it after a reconnect.
		foreach (EntityPlayer player in players)
		{
			if (player == null || player.IsDead() || persistent == null) continue;
			try
			{
			PersistentPlayerData ppd = persistent.GetPlayerDataFromEntityID(player.entityId);
			if (ppd == null) continue;
			HashSet<string> hist = GetHistory(ppd);
			HashSet<string> owned = Researched(player);

			float seen;
			if (!firstSeen.TryGetValue(player.entityId, out seen))
			{
				firstSeen[player.entityId] = now;
				seen = now;
				Info("Join: " + player.EntityName + " (" + ppd.PrimaryId.CombinedString + ") owns " + owned.Count + " nodes, history " + hist.Count);
			}
			if (KatalaTweaks.ResearchRestore && !restored.Contains(player.entityId) && now - seen >= RestoreDelaySeconds)
			{
				restored.Add(player.entityId);
				List<string> missing = new List<string>();
				foreach (string node in hist)
				{
					if (!owned.Contains(node) && ULM_ResearchManager.Get(node) != null) missing.Add(node);
				}
				if (missing.Count > 0)
				{
					foreach (string node in missing) Grant(player, ULM_ResearchManager.Get(node));
					owned.UnionWith(missing);
					Info("Restore: " + player.EntityName + " got back " + missing.Count + " nodes from history");
				}
			}
			AppendHistory(ppd, hist, owned);
			}
			catch (Exception e)
			{
				KatalaTweaks.Write("History/restore failed for a player: " + e.Message);
			}
		}

		// Parties.
		HashSet<Party> seenParties = new HashSet<Party>();
		foreach (EntityPlayer player in players)
		{
			Party party = player != null ? player.Party : null;
			if (party == null || !seenParties.Add(party)) continue;
			try
			{
				ShareParty(party, persistent);
			}
			catch (Exception e)
			{
				KatalaTweaks.Write("Party check failed: " + e);
			}
		}
		List<Party> gone = null;
		foreach (Party p in pausedSent.Keys)
		{
			if (!seenParties.Contains(p))
			{
				if (gone == null) gone = new List<Party>();
				gone.Add(p);
			}
		}
		if (gone != null) foreach (Party p in gone) pausedSent.Remove(p);
	}

	private static void ShareParty(Party party, PersistentPlayerList persistent)
	{
		List<EntityPlayer> members = new List<EntityPlayer>();
		foreach (EntityPlayer m in party.MemberList)
		{
			if (m != null && !m.IsDead()) members.Add(m);
		}
		if (members.Count < 2) return;

		// Every pair must be allies in both directions.
		List<string> badPairs = new List<string>();
		for (int i = 0; i < members.Count; i++)
		{
			for (int j = i + 1; j < members.Count; j++)
			{
				if (!MutualAllies(persistent, members[i], members[j]))
				{
					badPairs.Add(string.Format(KatalaTweaks.Text("kswResearchPair", "{0} and {1}"), members[i].EntityName, members[j].EntityName));
				}
			}
		}

		StringBuilder sig = new StringBuilder();
		foreach (EntityPlayer m in members) sig.Append(m.entityId).Append(',');
		string signature = sig.ToString();

		if (badPairs.Count > 0)
		{
			string sent;
			if (pausedSent.TryGetValue(party, out sent) && sent == signature) return;
			pausedSent[party] = signature;
			string list = string.Join(", ", badPairs.GetRange(0, Math.Min(3, badPairs.Count)).ToArray());
			string text = badPairs.Count > 3
				? string.Format(KatalaTweaks.Text("kswResearchPausedMore", "Party research paused: {0} and {1} more pairs are not mutual allies"), list, badPairs.Count - 3)
				: string.Format(KatalaTweaks.Text("kswResearchPaused", "Party research paused: {0} are not mutual allies"), list);
			foreach (EntityPlayer m in members) Tooltip(m, text);
			Info("Party BLOCKED: " + Names(members) + " | " + string.Join("; ", badPairs.ToArray()));
			return;
		}
		pausedSent.Remove(party);

		// Union of everything the party has researched.
		Dictionary<string, ULM_Research> all = ULM_ResearchManager.GetAll();
		List<HashSet<string>> owned = new List<HashSet<string>>();
		HashSet<string> union = new HashSet<string>();
		foreach (EntityPlayer m in members)
		{
			HashSet<string> set = Researched(m);
			owned.Add(set);
			union.UnionWith(set);
		}

		// Names are collected in the research list's own order.
		List<List<string>> received = new List<List<string>>();
		List<HashSet<string>> provided = new List<HashSet<string>>();
		for (int i = 0; i < members.Count; i++)
		{
			received.Add(new List<string>());
			provided.Add(new HashSet<string>());
		}
		foreach (string node in union)
		{
			ULM_Research research;
			if (!all.TryGetValue(node, out research)) continue;
			for (int i = 0; i < members.Count; i++)
			{
				if (owned[i].Contains(node)) continue;
				Grant(members[i], research);
				received[i].Add(node);
				for (int k = 0; k < members.Count; k++)
				{
					if (owned[k].Contains(node)) provided[k].Add(node);
				}
			}
		}

		StringBuilder summary = new StringBuilder();
		for (int i = 0; i < members.Count; i++)
		{
			if (received[i].Count > 0)
			{
				Tooltip(members[i], ListMessage("kswResearchSynced", "kswResearchSyncedMore", "Party research synced: {0}", "Party research synced: {0} ({1} in total)", received[i], all));
				summary.Append(members[i].EntityName).Append(" +").Append(received[i].Count).Append(' ');
			}
			if (provided[i].Count > 0)
			{
				List<string> nodes = new List<string>(provided[i]);
				Tooltip(members[i], ListMessage("kswResearchShared", "kswResearchSharedMore", "Party research shared with your party: {0}", "Party research shared with your party: {0} ({1} in total)", nodes, all));
			}
		}
		if (summary.Length > 0) Info("Shared: " + Names(members) + " | union=" + union.Count + " | " + summary.ToString().Trim());
	}

	private static string ListMessage(string keyShort, string keyLong, string englishShort, string englishLong, List<string> nodes, Dictionary<string, ULM_Research> all)
	{
		List<string> names = new List<string>();
		for (int i = 0; i < nodes.Count && i < 3; i++)
		{
			ULM_Research r;
			names.Add(all.TryGetValue(nodes[i], out r) ? r.GetLocalizedName() : nodes[i]);
		}
		string list = string.Join(", ", names.ToArray());
		return nodes.Count > 3
			? string.Format(KatalaTweaks.Text(keyLong, englishLong), list, nodes.Count)
			: string.Format(KatalaTweaks.Text(keyShort, englishShort), list);
	}

	private static bool MutualAllies(PersistentPlayerList persistent, EntityPlayer a, EntityPlayer b)
	{
		PersistentPlayerData pa = persistent.GetPlayerDataFromEntityID(a.entityId);
		PersistentPlayerData pb = persistent.GetPlayerDataFromEntityID(b.entityId);
		return pa != null && pb != null && pa.ACL != null && pb.ACL != null && pa.ACL.Contains(pb.PrimaryId) && pb.ACL.Contains(pa.PrimaryId);
	}

	// Learned nodes (research CVar above 0). Nodes that are unlocked from the start are left out.
	private static HashSet<string> Researched(EntityPlayer player)
	{
		HashSet<string> set = new HashSet<string>();
		foreach (KeyValuePair<string, ULM_Research> kv in ULM_ResearchManager.GetAll())
		{
			ULM_Research r = kv.Value;
			if (r == null || r.alwaysUnlocked || string.IsNullOrEmpty(r.name)) continue;
			if (player.GetCVar(r.name) > 0f) set.Add(r.name);
		}
		return set;
	}

	// Same CVars Undead Legacy sets when a player researches a node (the server sends them on to the client).
	private static void Grant(EntityPlayer player, ULM_Research research)
	{
		foreach (ULM_Research.Unlock unlock in research.Unlocks)
		{
			if (!unlock.displayOnly) player.SetCVar(unlock.name, 1f);
		}
		player.SetCVar(research.name, 1f);
	}

	private static void Tooltip(EntityPlayer player, string text)
	{
		GameManager.ShowTooltipMP(player, text, "");
	}

	private static string Names(List<EntityPlayer> members)
	{
		List<string> names = new List<string>();
		foreach (EntityPlayer m in members) names.Add(m.EntityName);
		return "[" + string.Join(", ", names.ToArray()) + "]";
	}

	private static void Info(string text)
	{
		if (KatalaTweaks.ResearchLogging) KatalaTweaks.Write(text);
	}

	// ---- History: Data/<save>/<player id>.txt, one node name per line, only ever appended to ----

	private static string FileSafe(string s)
	{
		foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
		return s.Replace(':', '_');
	}

	private static string HistoryFile(PersistentPlayerData ppd)
	{
		if (historyDir == null || !Directory.Exists(historyDir))
		{
			string save = FileSafe(GamePrefs.GetString(EnumGamePrefs.GameWorld) + "_" + GamePrefs.GetString(EnumGamePrefs.GameName));
			historyDir = Path.Combine(Path.Combine(KatalaTweaks.ModPath, "Data"), save);
			Directory.CreateDirectory(historyDir);
		}
		return Path.Combine(historyDir, FileSafe(ppd.PrimaryId.CombinedString) + ".txt");
	}

	private static HashSet<string> GetHistory(PersistentPlayerData ppd)
	{
		string file = HistoryFile(ppd);
		HashSet<string> set;
		if (history.TryGetValue(file, out set)) return set;
		set = new HashSet<string>();
		if (File.Exists(file))
		{
			foreach (string line in File.ReadAllLines(file))
			{
				string n = line.Trim();
				if (n.Length > 0) set.Add(n);
			}
		}
		history[file] = set;
		return set;
	}

	private static void AppendHistory(PersistentPlayerData ppd, HashSet<string> hist, HashSet<string> owned)
	{
		List<string> added = null;
		foreach (string node in owned)
		{
			if (hist.Add(node))
			{
				if (added == null) added = new List<string>();
				added.Add(node);
			}
		}
		if (added == null) return;
		File.AppendAllLines(HistoryFile(ppd), added.ToArray());
	}
}
