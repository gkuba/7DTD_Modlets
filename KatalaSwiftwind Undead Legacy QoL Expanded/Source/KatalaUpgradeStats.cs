using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Maintenance Station upgrade window: a book button next to the pin toggles the ingredient grid to a table
// of the item's current stats next to its stats after the upgrade. The layout is in Config/XUi/windows.xml (ksw ids).
public static class KswUpgradeStats
{
	private const int MaxRows = 8;
	private const string Green = "[00FF90]";
	private const string Red = "[FF3F3F]";

	private class Row
	{
		public XUiView root;
		public XUiV_Label title, current, upgraded;
	}

	private class Card
	{
		public XUiView card, grid;
		public Row[] rows;
		public XUiV_Label hStat, hCurrent, hUpgraded;
		public XUiV_Label costHeader;
		public string costText = "";
		public bool ready, on, shown;
		public string lastKey = "";
	}

	private static readonly Dictionary<XUiController, Card> cards = new Dictionary<XUiController, Card>();
	private static readonly FieldInfo tabField = AccessTools.Field(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "selectedTab");
	private static readonly FieldInfo stackField = AccessTools.Field(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "itemStack");
	private static readonly FieldInfo modField = AccessTools.Field(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "modification");
	private static readonly FieldInfo maxField = AccessTools.Field(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "maxTierReached");
	private static readonly FieldInfo stepField = AccessTools.Field(typeof(ULM_ItemModification), "step");

	private static string Loc(string key, string fallback)
	{
		string text = Localization.Get(key, false);
		return string.Equals(text, key, StringComparison.Ordinal) ? fallback : text;
	}

	// The "Upgrade cost" section header has no id of our own, so find it by its text (read-only lookup, nothing in the XML is touched).
	private static XUiV_Label FindLabel(XUiController node, string text)
	{
		XUiV_Label label = node.ViewComponent as XUiV_Label;
		if (label != null && string.Equals(label.Text, text, StringComparison.Ordinal)) return label;
		if (node.Children == null) return null;
		foreach (XUiController child in node.Children)
		{
			XUiV_Label found = FindLabel(child, text);
			if (found != null) return found;
		}
		return null;
	}

	private static bool Setup(XUiController window, Card c)
	{
		XUiController card = window.GetChildById("kswUpgradeCard");
		XUiController btn = window.GetChildById("kswBtnUpgradeStats");
		XUiController grid = window.GetChildByType<XUiC_ULM_ModificationStationList>();
		XUiController hs = window.GetChildById("kswUpHeadStat"), hc = window.GetChildById("kswUpHeadCurrent"), hu = window.GetChildById("kswUpHeadUpgraded");
		if (card == null || btn == null || grid == null || hs == null || hc == null || hu == null || card.ViewComponent == null || grid.ViewComponent == null) return false;
		Row[] rows = new Row[MaxRows];
		for (int i = 0; i < MaxRows; i++)
		{
			XUiController r = window.GetChildById("kswUpRow" + i);
			if (r == null) return false;
			XUiController ti = r.GetChildById("kswUpTitle"), cu = r.GetChildById("kswUpCurrent"), up = r.GetChildById("kswUpUpgraded");
			if (ti == null || cu == null || up == null) return false;
			rows[i] = new Row { root = r.ViewComponent, title = ti.ViewComponent as XUiV_Label, current = cu.ViewComponent as XUiV_Label, upgraded = up.ViewComponent as XUiV_Label };
			if (rows[i].root == null || rows[i].title == null || rows[i].current == null || rows[i].upgraded == null) return false;
		}
		c.hStat = hs.ViewComponent as XUiV_Label;
		c.hCurrent = hc.ViewComponent as XUiV_Label;
		c.hUpgraded = hu.ViewComponent as XUiV_Label;
		if (c.hStat == null || c.hCurrent == null || c.hUpgraded == null) return false;
		c.hStat.Text = Loc("kswUpColStat", "Stat");
		c.hCurrent.Text = Loc("kswUpColCurrent", "Current");
		c.hUpgraded.Text = Loc("kswUpColUpgraded", "Upgraded");
		c.costText = Localization.Get("uiUpgradeCost", false);
		c.costHeader = FindLabel(window, c.costText);
		foreach (Row r0 in rows) r0.root.IsVisible = false;
		c.rows = rows;
		c.card = card.ViewComponent;
		c.grid = grid.ViewComponent;
		btn.OnPress += (XUiController _sender, int _mouse) => { c.on = !c.on; c.lastKey = ""; };
		return true;
	}

	public static void Reset(XUiController window)
	{
		Card c;
		if (!cards.TryGetValue(window, out c)) return;
		c.on = false;
		c.lastKey = "";
		if (!c.ready) return;
		Show(c, false);
		c.card.IsVisible = false;
		for (int i = 0; i < c.rows.Length; i++) c.rows[i].root.IsVisible = false;
	}

	private static void Show(Card c, bool showCard)
	{
		if (c.shown == showCard)
		{
			if (!showCard && c.card.IsVisible) c.card.IsVisible = false;
			return;
		}
		c.shown = showCard;
		c.card.IsVisible = showCard;
		c.grid.IsVisible = !showCard;
		if (c.costHeader != null) c.costHeader.Text = showCard ? Loc("kswUpgradeStatsHeader", "Upgrade stats") : c.costText;
	}

	private static string Diff(float d, DisplayInfoEntry entry, bool percent)
	{
		bool better = entry.NegativePreferred ? d < 0f : d > 0f;
		return " " + (better ? Green : Red) + "(" + (d > 0f ? "+" : "") + d.ToString("0.#") + (percent ? "%" : "") + ")[-]";
	}

	public static void Tick(XUiController window)
	{
		try
		{
			Card c;
			if (!cards.TryGetValue(window, out c)) { c = new Card(); cards[window] = c; }
			if (!c.ready)
			{
				if (!Setup(window, c)) return;
				c.ready = true;
				c.card.IsVisible = false;
			}

			ItemStack stack = stackField != null ? stackField.GetValue(window) as ItemStack : null;
			object mod = modField != null ? modField.GetValue(window) : null;
			bool maxed = maxField != null && (bool)maxField.GetValue(window);
			bool upgradeTab = tabField != null && (int)tabField.GetValue(window) != 0;
			if (!c.on || !upgradeTab || stack == null || stack.IsEmpty() || mod == null || maxed || stepField == null)
			{
				Show(c, false);
				return;
			}
			int step = (int)stepField.GetValue(mod);
			ItemValue cur = stack.itemValue;
			string key = cur.type + ":" + cur.Quality + ":" + (int)cur.UseTimes + ":" + step;
			if (key == c.lastKey) { Show(c, true); return; }

			ItemValue up = cur.Clone();
			up.Quality = (ushort)Mathf.Min(cur.Quality + step, 90);
			ItemClass itemClass = cur.ItemClass;
			if (itemClass == null) { Show(c, false); return; }
			string displayType = itemClass.IsBlock() ? Block.list[cur.type].DisplayType : itemClass.DisplayType;
			ItemDisplayEntry info = string.IsNullOrEmpty(displayType) ? null : UIDisplayInfoManager.Current.GetDisplayStatsForTag(displayType);
			EntityPlayer player = window.xui.playerUI.entityPlayer;
			ULM_ItemStack.Stat sCur = new ULM_ItemStack.Stat { player = player, info = info, item1 = new ItemStack(cur, 1), item2 = ItemStack.Empty.Clone() };
			ULM_ItemStack.Stat sUp = new ULM_ItemStack.Stat { player = player, info = info, item1 = new ItemStack(up, 1), item2 = ItemStack.Empty.Clone() };

			int n = 0;
			if (info != null)
			{
				for (int i = 0; i < info.DisplayStats.Count && i < 12 && n < MaxRows - 1; i++)
				{
					Dictionary<string, string> a = sCur.GetData(i, false, "++", "--");
					if (a["visible"] != "true" || string.IsNullOrEmpty(a["value"])) continue;
					Dictionary<string, string> b = sUp.GetData(i, false, "++", "--");
					DisplayInfoEntry entry = info.DisplayStats[i];
					float[] vc = sCur.GetValues(entry, false), vu = sUp.GetValues(entry, false);
					float d = vu[0] - vc[0];
					Row r = c.rows[n++];
					r.title.Text = a["title"];
					r.current.Text = a["value"];
					if (Mathf.Floor(Mathf.Abs(d) * 100f) > 0f)
					{
						bool better = entry.NegativePreferred ? d < 0f : d > 0f;
						r.upgraded.Text = (better ? Green : Red) + b["value"] + "[-]" + Diff(d, entry, false);
					}
					else r.upgraded.Text = b["value"];
					r.root.IsVisible = true;
				}
			}
			if (!cur.IsMod)
			{
				int sc = KswStats.BaseModSlots(cur), su = KswStats.BaseModSlots(up);
				if ((sc > 0 || su > 0) && n < MaxRows)
				{
					Row r = c.rows[n++];
					r.title.Text = Localization.Get("uiMods", false);
					r.current.Text = sc.ToString();
					r.upgraded.Text = su != sc ? (su > sc ? Green : Red) + su + "[-] " + (su > sc ? Green : Red) + "(" + (su > sc ? "+" : "") + (su - sc) + ")[-]" : su.ToString();
					r.root.IsVisible = true;
				}
			}
			for (; n < MaxRows; n++) c.rows[n].root.IsVisible = false;
			c.lastKey = key;
			Show(c, true);
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}

[HarmonyPatch]
public static class KswUpgradeStatsTickPatch
{
	public static System.Reflection.MethodBase TargetMethod()
	{
		return AccessTools.Method(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "Update");
	}

	public static void Postfix(XUiController __instance)
	{
		KswUpgradeStats.Tick(__instance);
	}
}

[HarmonyPatch]
public static class KswUpgradeStatsResetPatch
{
	public static System.Reflection.MethodBase TargetMethod()
	{
		return AccessTools.Method(AccessTools.TypeByName("XUiC_ULM_ModificationStationWindow"), "OnOpen");
	}

	public static void Postfix(XUiController __instance)
	{
		KswUpgradeStats.Reset(__instance);
	}
}
