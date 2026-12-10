using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// The wire tool and rechargeable lights (torches, candles, lanterns) using Broadcast Storage when the backpack has none.
public static class KatalaWireStorage
{
	private const string Wire = "ulmResourceScrapWires";

	public static void Apply(Harmony harmony)
	{
		if (!KatalaStorage.Init()) throw new Exception("Undead Legacy storage not found");
		Type items = AccessTools.TypeByName("ULM_Items");
		if (items == null) throw new Exception("ULM_Items not found");
		Type me = typeof(KatalaWireStorage);
		harmony.Patch(AccessTools.Method(items, "HasItem", new[] { typeof(EntityAlive), typeof(string) }), postfix: new HarmonyMethod(me, "HasPostfix"));
		harmony.Patch(AccessTools.Method(items, "RemoveItem", new[] { typeof(EntityAlive), typeof(string), typeof(int) }), prefix: new HarmonyMethod(me, "RemovePrefix"));
	}

	public static void HasPostfix(EntityAlive entity, string itemName, ref bool __result)
	{
		try
		{
			if (__result || itemName != Wire) return;
			__result = KatalaStorage.InStorage(entity, ItemClass.GetItem(Wire, false)) > 0;
		}
		catch (Exception ex) { Log.Warning("[KatalaQoL] Wire check: " + ex.Message); }
	}

	public static bool RemovePrefix(EntityAlive entity, string itemName, int count, ref int __result)
	{
		try
		{
			if (itemName != Wire || entity as EntityPlayerLocal == null) return true;
			ItemValue wire = ItemClass.GetItem(Wire, false);
			// Enough on the player: leave it to Undead Legacy.
			if (entity.inventory.GetItemCount(wire, false, -1, -1, true) + entity.bag.GetItemCount(wire, -1, -1, true) >= count) return true;
			if (!KatalaStorage.Take(entity, wire, count)) return true;
			__result = count;
			return false;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Wire take: " + ex.Message);
			return true;
		}
	}
}

public static class KatalaLightStorage
{
	private static Type lightType;
	private static FieldInfo restockTag;
	private static MethodInfo hasAnyTags;

	public static void Apply(Harmony harmony)
	{
		if (!KatalaStorage.Init()) throw new Exception("Undead Legacy storage not found");
		lightType = AccessTools.TypeByName("BlockULM_LightRechargable");
		if (lightType == null) throw new Exception("BlockULM_LightRechargable not found");
		restockTag = AccessTools.Field(lightType, "restockItemTag");
		if (restockTag == null) throw new Exception("restockItemTag not found");
		hasAnyTags = AccessTools.Method(typeof(ItemClass), "HasAnyTags");
		if (hasAnyTags == null) throw new Exception("ItemClass.HasAnyTags not found");
		Type me = typeof(KatalaLightStorage);
		harmony.Patch(AccessTools.Method(lightType, "GetBlockActivationCommands"), postfix: new HarmonyMethod(me, "CommandsPostfix"));
		harmony.Patch(AccessTools.Method(lightType, "Recharge"), prefix: new HarmonyMethod(me, "RechargePrefix"));
	}

	// The restock tag type is not visible to this project, so tags travel as object and the tag check is called by reflection.
	private static bool Has(ItemClass c, object tags)
	{
		return c != null && (bool)hasAnyTags.Invoke(c, new[] { tags });
	}

	private static bool Carried(EntityAlive e, object tags)
	{
		foreach (ItemStack[] slots in new[] { e.bag.GetSlots(), e.inventory.GetSlots() })
		{
			foreach (ItemStack stack in slots)
			{
				if (!stack.IsEmpty() && Has(stack.itemValue.ItemClass, tags)) return true;
			}
		}
		return false;
	}

	// First stack in storage that matches the tags: container and slot.
	private static TileEntityLootContainer Find(EntityAlive e, object tags, out int slot)
	{
		foreach (TileEntityLootContainer box in KatalaStorage.Containers(e))
		{
			ItemStack[] items = box.GetItems();
			for (int i = 0; i < items.Length; i++)
			{
				ItemStack stack = items[i];
				if (!stack.IsEmpty() && Has(stack.itemValue.ItemClass, tags) && !stack.itemValue.HasMods())
				{
					slot = i;
					return box;
				}
			}
		}
		slot = -1;
		return null;
	}

	// Menu: with no fuel on you but some in storage, show the "recharge" command instead of the "no fuel" one.
	public static void CommandsPostfix(Block __instance, BlockActivationCommand[] __result, EntityAlive _entity)
	{
		try
		{
			if (__result == null || __result.Length < 2 || !__result[0].enabled || __result[1].enabled) return;
			object tags = restockTag.GetValue(__instance);
			int slot;
			if (Carried(_entity, tags) || Find(_entity, tags, out slot) == null) return;
			__result[0].enabled = false;
			__result[1].enabled = true;
		}
		catch (Exception ex) { Log.Warning("[KatalaQoL] Light menu: " + ex.Message); }
	}

	// Before Undead Legacy recharges: if you carry no fuel, move one fuel item from storage into your backpack for it to use.
	public static void RechargePrefix(Block __instance, EntityAlive _player)
	{
		try
		{
			if (_player as EntityPlayerLocal == null) return;
			object tags = restockTag.GetValue(__instance);
			if (Carried(_player, tags)) return;
			int slot;
			TileEntityLootContainer box = Find(_player, tags, out slot);
			if (box == null) return;
			ItemStack[] items = box.GetItems();
			ItemStack one = new ItemStack(items[slot].itemValue.Clone(), 1);
			if (!_player.bag.AddItem(one)) return;
			ItemStack rest = items[slot].Clone();
			rest.count--;
			box.UpdateSlot(slot, rest.count > 0 ? rest : ItemStack.Empty.Clone());
			box.SetModified();
		}
		catch (Exception ex) { Log.Warning("[KatalaQoL] Light recharge: " + ex.Message); }
	}
}

// Applies the storage features one by one, each switchable in Settings.xml.
public static class KatalaStorageFeatures
{
	public static void Apply(Harmony harmony, string modPath)
	{
		Run("Upgrades and repairs from storage", "UpgradesFromStorage", modPath, () => KatalaStorageRepair.Apply(harmony));
		Run("Wire tool from storage", "WireFromStorage", modPath, () => KatalaWireStorage.Apply(harmony));
		Run("Lights recharge from storage", "RechargeLightsFromStorage", modPath, () => KatalaLightStorage.Apply(harmony));
	}

	public static void Run(string name, string setting, string modPath, Action apply)
	{
		try
		{
			if (!KatalaSettings.Bool(modPath, setting, true))
			{
				Log.Out("[KatalaQoL] " + name + ": off (Settings.xml).");
				return;
			}
			apply();
			Log.Out("[KatalaQoL] " + name + ": on.");
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] " + name + " disabled: " + ex.Message);
		}
	}
}
