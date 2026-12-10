using System;
using System.IO;
using HarmonyLib;

// Equipment balance: backpacks and thermal clothing now have two mod slots (items.xml, tag kswTwoSlots).
// An item's slot array is sized when the item is made, so items saved with one slot would keep one.
// After an item loads, give kswTwoSlots items a second, empty slot. Fitted mods are kept; nothing is shortened.
public static class KatalaEquipment
{
	private static FastTags<TagGroup.Global> twoSlotTag;

	public static void Apply(Harmony harmony)
	{
		try
		{
			twoSlotTag = FastTags<TagGroup.Global>.Parse("kswTwoSlots");
			System.Reflection.MethodBase original = AccessTools.Method(typeof(ItemValue), "ReadData", new[] { typeof(BinaryReader), typeof(int) });
			if (original == null) throw new Exception("ItemValue.ReadData not found");
			harmony.Patch(original, postfix: new HarmonyMethod(typeof(KatalaEquipment), "Postfix"));
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Equipment balance slot update disabled: " + ex.Message);
		}
	}

	public static void Postfix(ItemValue __instance)
	{
		try
		{
			if (__instance == null || __instance.type == 0) return;
			ItemClass ic = __instance.ItemClass;
			if (ic == null || ic is ItemClassModifier) return;
			if (!ic.ItemTags.Test_AnySet(twoSlotTag)) return;
			ItemValue[] mods = __instance.Modifications;
			int have = mods == null ? 0 : mods.Length;
			if (have >= 2) return;
			ItemValue[] grown = new ItemValue[2];
			for (int i = 0; i < 2; i++) grown[i] = i < have ? mods[i] : ItemValue.None.Clone();
			__instance.Modifications = grown;
		}
		catch (Exception)
		{
			// Leave the item as it was loaded.
		}
	}
}
