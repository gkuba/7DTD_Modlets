using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// "Stats" row in the recipe windows: toggles a card with the stats of the item the selected recipe makes.
// The card itself is declared in Config/XUi/windows.xml (ksw ids); this file fills it in.
public class KswStatsActionEntry : BaseItemActionEntry
{
	public KswStatsActionEntry(XUiController _controller)
		: base(_controller, "kswActionStats", "symbol_info")
	{
		UpdateLabel(FindWindow());
	}

	private XUiController FindWindow()
	{
		XUiController group = ItemController != null && ItemController.WindowGroup != null ? ItemController.WindowGroup.Controller : null;
		if (group == null) return null;
		return (XUiController)group.GetChildByType<XUiC_ULM_CraftingInfoWindow>() ?? group.GetChildByType<XUiC_ULM_PoweredCraftingInfoWindow>();
	}

	// The label names what a click switches to.
	private void UpdateLabel(XUiController window)
	{
		ActionName = Localization.Get(window != null && KswStats.IsOn(window) ? "kswActionIngredients" : "kswActionStats");
	}

	public override void OnActivated()
	{
		try
		{
			XUiController window = FindWindow();
			if (window == null) return;
			KswStats.Toggle(window);
			UpdateLabel(window);
			if (ParentItem != null) ParentItem.RefreshBindings();
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}

public static class KswStats
{
	private const int MaxRows = 17;
	private const int MaxStatRows = 12;

	private class Row
	{
		public XUiView root;
		public XUiV_Sprite icon, fill0, fill1;
		public XUiV_Label title, value;
	}

	private class Card
	{
		public XUiView body, card;
		public XUiV_Label desc;
		public Row[] rows;
		public bool ready, on, shown;
		public Recipe lastRecipe;
		public int lastTier = int.MinValue;
		public string lastOther = "";
	}

	private static readonly Dictionary<XUiController, Card> cards = new Dictionary<XUiController, Card>();

	private static ItemStack MakeStack(Recipe recipe, int tier)
	{
		ItemClass itemClass = ItemClass.GetForId(recipe.itemValueType);
		ItemValue value;
		if (itemClass != null && !itemClass.IsBlock() && itemClass.HasQuality)
		{
			int q = Mathf.Clamp(tier > 0 ? tier : 1, 1, 90);
			value = new ItemValue(recipe.itemValueType, q, q, false);
		}
		else
		{
			value = new ItemValue(recipe.itemValueType, false);
		}
		return new ItemStack(value, 1);
	}

	// What the player wears (armour) or holds (everything else) that the result can be compared with; empty if nothing fits.
	private static ItemStack Counterpart(XUi xui, ItemClass resultClass)
	{
		ItemStack none = ItemStack.Empty.Clone();
		EntityPlayerLocal player = xui.playerUI.entityPlayer;
		if (resultClass == null || player == null) return none;
		ItemClassArmor armor = resultClass as ItemClassArmor;
		if (armor != null)
		{
			ItemStack worn = xui.PlayerEquipment.GetStackFromSlot(armor.EquipSlot);
			return worn != null && !worn.IsEmpty() ? worn : none;
		}
		ItemValue held = player.inventory.holdingItemItemValue;
		if (held != null && !held.IsEmpty() && held.ItemClass != null && XUiM_ItemStack.CanCompare(held.ItemClass, resultClass))
		{
			return new ItemStack(held, 1);
		}
		return none;
	}

	private static string CounterpartKey(ItemStack s)
	{
		return s == null || s.IsEmpty() ? "" : s.itemValue.type + ":" + s.itemValue.Quality;
	}

	private static ULM_ItemStack.Stat MakeStat(XUi xui, Recipe recipe, int tier)
	{
		ItemClass itemClass = ItemClass.GetForId(recipe.itemValueType);
		if (itemClass == null) return null;
		string displayType = itemClass.IsBlock() ? Block.list[recipe.itemValueType].DisplayType : itemClass.DisplayType;
		if (string.IsNullOrEmpty(displayType)) return null;
		ItemDisplayEntry info = UIDisplayInfoManager.Current.GetDisplayStatsForTag(displayType);
		if (info == null || info.DisplayStats.Count == 0) return null;
		ULM_ItemStack.Stat stat = new ULM_ItemStack.Stat();
		stat.player = xui.playerUI.entityPlayer;
		stat.info = info;
		ItemStack result = MakeStack(recipe, tier);
		ItemStack other = Counterpart(xui, itemClass);
		if (!other.IsEmpty())
		{
			// Same setup as Undead Legacy's item info window for equipment: the worn/held item is item1, the shown item is item2.
			stat.item1 = other;
			stat.item2 = result;
			stat.equipment = true;
		}
		else
		{
			stat.item1 = result;
			stat.item2 = ItemStack.Empty.Clone();
			stat.equipment = false;
		}
		return stat;
	}

	private static bool RowShown(Dictionary<string, string> data)
	{
		return data["visible"] == "true" && !string.IsNullOrEmpty(data["value"]);
	}

	// True when the recipe's result has at least one stat row to show.
	public static bool HasStats(XUi xui, Recipe recipe, int tier)
	{
		if (recipe == null) return false;
		try
		{
			ULM_ItemStack.Stat stat = MakeStat(xui, recipe, tier);
			if (stat == null) return false;
			for (int i = 0; i < MaxStatRows && i < stat.info.DisplayStats.Count; i++)
			{
				if (RowShown(stat.GetData(i, false, "++", "--"))) return true;
			}
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
		return false;
	}

	public static bool IsOn(XUiController window)
	{
		Card c;
		return cards.TryGetValue(window, out c) && c.on;
	}

	public static void Toggle(XUiController window)
	{
		Card c;
		if (!cards.TryGetValue(window, out c)) return;
		c.on = !c.on;
		c.lastRecipe = null; // force a refresh on the next tick
	}

	private static bool Setup(XUiController window, Card c)
	{
		XUiController body = window.GetChildById("kswCraftBody");
		XUiController card = window.GetChildById("kswStatsCard");
		XUiController desc = window.GetChildById("kswStatsDesc");
		if (body == null || card == null || desc == null || body.ViewComponent == null || card.ViewComponent == null) return false;
		Row[] rows = new Row[MaxRows];
		for (int i = 0; i < MaxRows; i++)
		{
			XUiController r = window.GetChildById("kswStat" + i);
			if (r == null) return false;
			XUiController ic = r.GetChildById("kswStatIcon"), ti = r.GetChildById("kswStatTitle"), va = r.GetChildById("kswStatValue"), f0 = r.GetChildById("kswStatFill0"), f1 = r.GetChildById("kswStatFill1");
			if (ic == null || ti == null || va == null || f0 == null || f1 == null) return false;
			rows[i] = new Row
			{
				root = r.ViewComponent,
				icon = ic.ViewComponent as XUiV_Sprite,
				title = ti.ViewComponent as XUiV_Label,
				value = va.ViewComponent as XUiV_Label,
				fill0 = f0.ViewComponent as XUiV_Sprite,
				fill1 = f1.ViewComponent as XUiV_Sprite
			};
			if (rows[i].root == null || rows[i].icon == null || rows[i].title == null || rows[i].value == null || rows[i].fill0 == null || rows[i].fill1 == null) return false;
		}
		foreach (Row r0 in rows) { r0.icon.SpriteName = "ui_empty"; r0.root.IsVisible = false; }
		c.rows = rows;
		c.body = body.ViewComponent;
		c.card = card.ViewComponent;
		c.desc = desc.ViewComponent as XUiV_Label;
		return c.desc != null;
	}

	private static string Loc(string key)
	{
		return Localization.Get(key, false);
	}

	private static void SetRow(Row r, string icon, string title, string value, string iconColor, float fill0, float fill1, Color barColor)
	{
		r.icon.SpriteName = icon;
		r.icon.Color = ULM_Parser.ToColor(iconColor);
		r.title.Text = title;
		r.value.Text = value;
		r.fill0.Fill = fill0;
		r.fill0.Color = barColor;
		r.fill1.Fill = fill1;
		r.root.IsVisible = true;
	}

	// Crafting tier the window shows for this recipe (the window's own tier field is reset when a station reopens).
	public static int TierFor(XUi xui, Recipe recipe)
	{
		return recipe != null ? recipe.GetCraftingTier(xui.playerUI.entityPlayer) : -1;
	}

	public static int BaseModSlots(ItemValue value)
	{
		ItemValue copy = value.Clone();
		copy.Modifications = new ItemValue[0];
		copy.CosmeticMods = new ItemValue[0];
		return (int)EffectManager.GetValue(PassiveEffects.ModSlots, copy, (float)Mathf.Max(0, copy.Quality - 1), (EntityAlive)null, (Recipe)null, default(FastTags<TagGroup.Global>), true, true, true, true, true, 1, true, false);
	}

	// Put everything we touched back: card and rows hidden, info body visible, toggle off.
	public static void Reset(XUiController window)
	{
		Card c;
		if (!cards.TryGetValue(window, out c)) return;
		c.on = false;
		c.lastRecipe = null;
		c.lastTier = int.MinValue;
		c.lastOther = "";
		if (!c.ready) return;
		c.shown = false;
		c.body.IsVisible = true;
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
		c.body.IsVisible = !showCard;
	}

	// Called after the crafting info window's own Update.
	public static void Tick(XUiController window, Recipe recipe, int tier)
	{
		try
		{
			Card c;
			if (!cards.TryGetValue(window, out c))
			{
				c = new Card();
				cards[window] = c;
			}
			if (!c.ready)
			{
				if (!Setup(window, c)) return;
				c.ready = true;
				c.card.IsVisible = false;
			}

			if (!c.on) { Show(c, false); return; }
			ItemClass resultClass = recipe != null ? ItemClass.GetForId(recipe.itemValueType) : null;
			string other = CounterpartKey(Counterpart(window.xui, resultClass));
			if (recipe != null && recipe == c.lastRecipe && tier == c.lastTier && other == c.lastOther) { Show(c, true); return; }
			ULM_ItemStack.Stat stat = recipe != null ? MakeStat(window.xui, recipe, tier) : null;
			if (stat == null || !XUiM_Recipes.GetRecipeIsUnlocked(window.xui, recipe) || !HasStats(window.xui, recipe, tier))
			{
				// Selected result has no stats: close the card.
				c.on = false;
				Show(c, false);
				return;
			}
			Show(c, true);
			c.lastRecipe = recipe;
			c.lastTier = tier;
			c.lastOther = other;

			ItemStack shown = stat.equipment ? stat.item2 : stat.item1;
			int n = 0;
			// Mods row, as in the item info window.
			if (!shown.itemValue.IsMod)
			{
				int slots = BaseModSlots(shown.itemValue);
				if (slots > 0) SetRow(c.rows[n++], "symbol_mod", Loc("uiMods"), slots.ToString(), "255,255,255", 0f, 0f, Color.grey);
			}
			for (int i = 0; i < MaxStatRows && i < stat.info.DisplayStats.Count && n < MaxRows; i++)
			{
				Dictionary<string, string> data = stat.GetData(i, false, "++", "--");
				if (!RowShown(data)) continue;
				SetRow(c.rows[n++], data["icon"], data["title"], data["value"], data["color"], ULM_Parser.ToFloat(data["fill0"]), ULM_Parser.ToFloat(data["fill1"]), ULM_Parser.ToColor(data["compareColor"]));
			}
			// Info rows: shown when Undead Legacy's own item info window would show them.
			if (n < MaxRows && stat.ShowRepairItemName(shown)) SetRow(c.rows[n++], "symbol_repair", Loc("uiRepairItem"), stat.LocalizedRepairItemName(shown), "255,255,255", 0f, 0f, Color.grey);
			if (n < MaxRows && stat.ShowCraftingAreaNames(shown))
			{
				string areas = stat.LocalizedCraftingAreaNames(shown);
				if (areas.Length > 20) areas = areas.Substring(0, 20) + "...";
				SetRow(c.rows[n++], "symbol_mechanic", Loc("uiCrafted"), areas, "255,255,255", 0f, 0f, Color.grey);
			}
			if (n < MaxRows)
			{
				string material = stat.LocalizedMaterialName(shown);
				if (!string.IsNullOrEmpty(material)) SetRow(c.rows[n++], "ui_game_symbol_misc_crafting", Loc("uiMaterial"), material, "255,255,255", 0f, 0f, Color.grey);
			}
			if (n < MaxRows && ULM_Items.IsRecyclable(shown)) SetRow(c.rows[n++], "symbol_recycle", Loc("uiRecyclable"), Loc("statTrue"), "255,255,255", 0f, 0f, Color.grey);
			for (; n < MaxRows; n++) c.rows[n].root.IsVisible = false;
			c.desc.Text = ULM_Items.GetLocalizedDescription(shown.itemValue) ?? "";
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}

// Add the Stats row to the normal station recipe windows.
[HarmonyPatch(typeof(XUiC_ItemActionList), "SetCraftingActionList")]
public static class KswStatsRowPatch
{
	public static void Postfix(XUiC_ItemActionList __instance, XUiController itemController)
	{
		try
		{
			XUiC_RecipeEntry entry = itemController as XUiC_RecipeEntry;
			if (entry == null || entry.Recipe == null) return;
			bool craftable = false;
			foreach (BaseItemActionEntry e in __instance.itemActionEntries) if (e is ItemActionEntryCraft) craftable = true;
			if (!craftable) return;
			int tier = KswStats.TierFor(__instance.xui, entry.Recipe);
			if (!KswStats.HasStats(__instance.xui, entry.Recipe, tier)) return;
			__instance.AddActionListEntry(new KswStatsActionEntry(itemController));
			__instance.RefreshActionList();
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}

// Same for the powered stations' recipe windows (Undead Legacy has its own list class there).
[HarmonyPatch(typeof(XUiC_ULM_PoweredItemActionList), "SetCraftingActionList")]
public static class KswStatsPoweredRowPatch
{
	public static void Postfix(XUiC_ULM_PoweredItemActionList __instance, XUiController itemController)
	{
		try
		{
			XUiC_ULM_PoweredRecipeEntry entry = itemController as XUiC_ULM_PoweredRecipeEntry;
			if (entry == null || entry.Recipe == null) return;
			bool craftable = false;
			foreach (BaseItemActionEntry e in __instance.itemActionEntries) if (e is ItemActionEntryULM_PoweredCraft) craftable = true;
			if (!craftable) return;
			int tier = KswStats.TierFor(__instance.xui, entry.Recipe);
			if (!KswStats.HasStats(__instance.xui, entry.Recipe, tier)) return;
			__instance.AddActionListEntry(new KswStatsActionEntry(itemController));
			__instance.RefreshActionList();
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}

[HarmonyPatch(typeof(XUiC_ULM_CraftingInfoWindow), "Update")]
public static class KswStatsTickPatch
{
	public static void Postfix(XUiC_ULM_CraftingInfoWindow __instance)
	{
		KswStats.Tick(__instance, __instance.recipe, KswStats.TierFor(__instance.xui, __instance.recipe));
	}
}

[HarmonyPatch(typeof(XUiC_ULM_PoweredCraftingInfoWindow), "Update")]
public static class KswStatsPoweredTickPatch
{
	private static readonly System.Reflection.FieldInfo recipeField = AccessTools.Field(typeof(XUiC_ULM_PoweredCraftingInfoWindow), "recipe");

	public static void Postfix(XUiC_ULM_PoweredCraftingInfoWindow __instance)
	{
		Recipe recipe = (Recipe)recipeField.GetValue(__instance);
		KswStats.Tick(__instance, recipe, KswStats.TierFor(__instance.xui, recipe));
	}
}

[HarmonyPatch(typeof(XUiC_ULM_CraftingInfoWindow), "OnOpen")]
public static class KswStatsResetPatch
{
	public static void Postfix(XUiC_ULM_CraftingInfoWindow __instance) { KswStats.Reset(__instance); }
}

[HarmonyPatch(typeof(XUiC_ULM_PoweredCraftingInfoWindow), "OnOpen")]
public static class KswStatsPoweredResetPatch
{
	public static void Postfix(XUiC_ULM_PoweredCraftingInfoWindow __instance) { KswStats.Reset(__instance); }
}
