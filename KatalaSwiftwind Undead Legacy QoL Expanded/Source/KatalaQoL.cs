using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// Entry point: the game calls InitMod for every mod DLL in its Mods folder.
public class KatalaQoLMod : IModApi
{
	public void InitMod(Mod _modInstance)
	{
		Harmony harmony = new Harmony("katalaswiftwind.ul.qol");
		harmony.PatchAll(typeof(KatalaQoLMod).Assembly);
		KatalaScope.Apply(harmony);
		KatalaPartyTags.Apply(harmony);
		KatalaPartyColors.Apply(_modInstance.Path);
		KatalaStorageFeatures.Apply(harmony, _modInstance.Path);
		KatalaEquipment.Apply(harmony);
		KatalaStorageFeatures.Run("Stash Radar", "StashRadar", _modInstance.Path, () => KatalaStashRadar.Feature.Apply(harmony));
		KatalaStorageFeatures.Run("Priority Queue", "PriorityQueue", _modInstance.Path, () => KatalaPriorityQueue.Feature.Apply(harmony));
		KatalaStorageFeatures.Run("Honk to Open", "HonkToOpen", _modInstance.Path, () => KatalaHonkToOpen.Feature.Apply(harmony));
		KatalaStorageFeatures.Run("Character preview", "CharacterPreview", _modInstance.Path, () => KatalaCharacterPreview.Apply(harmony));
		KatalaStorageFeatures.Run("Quick Move", "QuickMove", _modInstance.Path, () => KatalaQuickMove.Feature.Apply(harmony));
		KatalaStorageFeatures.Run("Broadcast default", "BroadcastDefault", _modInstance.Path, () => KatalaBroadcastDefault.Apply(harmony));
		KatalaStorageFeatures.Run("Self attributes", "SelfAttributes", _modInstance.Path, () => KatalaSelfAttributes.Apply(harmony));
		Log.Out("[KatalaQoL] 1.3 loaded (Data Info Display, Stats row, Scope fixes, Party name tags, Party colours).");
	}
}

// After Undead Legacy's item info window updates, fill in the scrap block that windows.xml added.
[HarmonyPatch(typeof(XUiC_ULM_ItemInfoWindow), "Update")]
public static class DataInfoDisplayPatch
{
	private const string ResearchMaterial = "matResearch";

	private class Entry
	{
		public XUiView block;
		public XUiV_Sprite icon;
		public XUiV_Label count;
		public string lastSprite = "";
		public string lastCount = "";
		public bool ready;
	}

	private static readonly Dictionary<XUiController, Entry> entries = new Dictionary<XUiController, Entry>();

	public static void Postfix(XUiC_ULM_ItemInfoWindow __instance)
	{
		try
		{
			Entry e;
			if (!entries.TryGetValue(__instance, out e))
			{
				e = new Entry();
				entries[__instance] = e;
			}

			if (!e.ready)
			{
				// Look only inside this window's own controls: the window group can hold other info windows with their own blocks.
				XUiController root = __instance;
				XUiController block = root.GetChildById("kswDataInfoBlock");
				XUiController iconC = root.GetChildById("kswDataInfoIcon");
				XUiController titleC = root.GetChildById("kswDataInfoTitle");
				XUiController countC = root.GetChildById("kswDataInfoCount");
				if (block == null || iconC == null || titleC == null || countC == null) return;
				e.block = block.ViewComponent;
				e.icon = iconC.ViewComponent as XUiV_Sprite;
				e.count = countC.ViewComponent as XUiV_Label;
				XUiV_Label title = titleC.ViewComponent as XUiV_Label;
				if (e.block == null || e.icon == null || e.count == null || title == null) return;
				string text = Localization.Get("kswDataInfoTitle", false);
				title.SetTextImmediately(string.Equals(text, "kswDataInfoTitle", StringComparison.Ordinal) ? "You will receive it after disposal:" : text);
				e.ready = true;
			}

			ItemStack stack = __instance.itemStack;
			ItemValue value = stack != null ? stack.itemValue : ItemValue.None;
			ItemClass itemClass = value != ItemValue.None ? value.ItemClass : null;

			string sprite = "";
			string countText = "";
			if (itemClass != null && !itemClass.NoScrapping)
			{
				DynamicProperties props = itemClass.Properties;
				string material = props != null && props.Contains("ScrapMaterial") ? props.GetStringValue("ScrapMaterial") : "";
				// matResearchTools -> ulmResourceResearchTools, matResearch -> ulmResourceResearch
				if (!string.IsNullOrEmpty(material) && material.StartsWith(ResearchMaterial, StringComparison.Ordinal))
				{
					float weight = props.Contains("Weight") ? props.GetFloat("Weight") : 0f;
					string outputName = "ulmResource" + material.Substring(3);
					ItemClass output = ItemClass.GetItemClass(outputName, false);
					if (weight > 0f && output != null)
					{
						// Scrapping turns weight into research items: the amount is the input weight divided by the weight of one research item, rounded down.
						DynamicProperties outProps = output.Properties;
						float outputWeight = outProps != null && outProps.Contains("Weight") ? outProps.GetFloat("Weight") : 1f;
						if (outputWeight <= 0f) outputWeight = 1f;
						int stackCount = stack.count > 0 ? stack.count : 1;
						int amount = Mathf.FloorToInt(weight * stackCount / outputWeight);
						if (amount > 0)
						{
							sprite = outputName;
							countText = amount.ToString();
						}
					}
				}
			}

			bool visible = sprite.Length > 0;
			e.block.IsVisible = visible;
			if (!visible) return;
			if (!string.Equals(sprite, e.lastSprite, StringComparison.Ordinal))
			{
				e.lastSprite = sprite;
				e.icon.SetSpriteImmediately(sprite);
			}
			if (!string.Equals(countText, e.lastCount, StringComparison.Ordinal))
			{
				e.lastCount = countText;
				e.count.SetTextImmediately(countText);
			}
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + ex.Message);
		}
	}
}
