using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Use Undead Legacy's Broadcast Storage (the containers it already finds for crafting) for more than crafting.
// This file: the shared storage helper, plus block upgrades and repairs taking what the backpack is missing from storage.
public static class KatalaStorage
{
	private static MethodInfo getStorage;

	public static bool Init()
	{
		Type type = AccessTools.TypeByName("H_LootContainer");
		getStorage = type != null ? AccessTools.Method(type, "GetStorage", new[] { typeof(EntityPlayer) }) : null;
		return getStorage != null;
	}

	// Broadcasting containers in range of the player. Empty when there are none or it is not the local player.
	public static List<TileEntityLootContainer> Containers(EntityAlive e)
	{
		EntityPlayerLocal player = e as EntityPlayerLocal;
		if (player == null || getStorage == null) return new List<TileEntityLootContainer>();
		return (getStorage.Invoke(null, new object[] { player }) as List<TileEntityLootContainer>) ?? new List<TileEntityLootContainer>();
	}

	private static bool Matches(ItemStack stack, ItemValue wanted)
	{
		return !stack.IsEmpty() && stack.itemValue.type == wanted.type && !stack.itemValue.HasMods();
	}

	public static int InStorage(EntityAlive e, ItemValue wanted)
	{
		int total = 0;
		foreach (TileEntityLootContainer box in Containers(e))
		{
			foreach (ItemStack stack in box.GetItems())
			{
				if (Matches(stack, wanted)) total += stack.count;
			}
		}
		return total;
	}

	// Inventory + backpack + storage.
	public static int Total(EntityAlive e, ItemValue wanted)
	{
		return e.inventory.GetItemCount(wanted, false, -1, -1, true) + e.bag.GetItemCount(wanted, -1, -1, true) + InStorage(e, wanted);
	}

	// Takes from the belt, then the backpack, then storage. All or nothing.
	public static bool Take(EntityAlive e, ItemValue wanted, int count)
	{
		if (count <= 0) return true;
		if (Total(e, wanted) < count) return false;

		int left = count;
		left -= e.inventory.DecItem(wanted, left, true, null);
		if (left > 0) left -= e.bag.DecItem(wanted, left, true, null);
		if (left > 0) left -= TakeFromStorage(e, wanted, left);

		EntityPlayerLocal local = e as EntityPlayerLocal;
		if (local != null) local.AddUIHarvestingItem(new ItemStack(wanted, -(count - left)), false);
		return left <= 0;
	}

	public static int TakeFromStorage(EntityAlive e, ItemValue wanted, int count)
	{
		int taken = 0;
		foreach (TileEntityLootContainer box in Containers(e))
		{
			ItemStack[] items = box.GetItems();
			bool changed = false;
			for (int i = 0; i < items.Length && taken < count; i++)
			{
				ItemStack stack = items[i];
				if (!Matches(stack, wanted)) continue;
				int part = Math.Min(count - taken, stack.count);
				ItemStack rest = stack.Clone();
				rest.count -= part;
				box.UpdateSlot(i, rest.count > 0 ? rest : ItemStack.Empty.Clone());
				taken += part;
				changed = true;
			}
			if (changed) box.SetModified();
			if (taken >= count) break;
		}
		return taken;
	}
}

// Block upgrades and repairs: when the backpack is short, the rest comes from Broadcast Storage.
public static class KatalaStorageRepair
{
	private static MethodInfo getUpgradeItemName;
	private static Type repairType;

	public static void Apply(Harmony harmony)
	{
		if (!KatalaStorage.Init()) throw new Exception("Undead Legacy storage not found");
		repairType = AccessTools.TypeByName("ItemActionULM_Repair");
		if (repairType == null) throw new Exception("ItemActionULM_Repair not found");
		getUpgradeItemName = AccessTools.Method(repairType, "GetUpgradeItemName");
		Type me = typeof(KatalaStorageRepair);
		harmony.Patch(AccessTools.Method(repairType, "CanRemoveRequiredResource"), postfix: new HarmonyMethod(me, "CanUpgradePostfix"));
		harmony.Patch(AccessTools.Method(repairType, "RemoveRequiredResource"), prefix: new HarmonyMethod(me, "UpgradePrefix"));
		harmony.Patch(AccessTools.Method(repairType, "canRemoveRequiredItem"), postfix: new HarmonyMethod(me, "CanRepairPostfix"));
		harmony.Patch(AccessTools.Method(repairType, "removeRequiredItem"), prefix: new HarmonyMethod(me, "RepairPrefix"));
	}

	// The upgrade material and amount for a block, or false when this block can't be upgraded by this tool.
	private static bool UpgradeCost(object action, BlockValue blockValue, out ItemValue item, out int count)
	{
		item = ItemValue.None;
		count = 0;
		Block block = blockValue.Block;
		string name = getUpgradeItemName.Invoke(action, new object[] { block }) as string;
		if (string.IsNullOrEmpty(name)) return false;
		string allowed = (Traverse.Create(action).Field("allowedUpgradeItems").GetValue() as string) ?? "";
		string restricted = (Traverse.Create(action).Field("restrictedUpgradeItems").GetValue() as string) ?? "";
		if (allowed.Length > 0 && allowed.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) return false;
		if (restricted.Length > 0 && restricted.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return false;
		string hits;
		if (!block.Properties.Values.TryGetValue("UpgradeBlock.UpgradeHitCount", out hits)) return false;
		string amount;
		if (!block.Properties.Values.TryGetValue(Block.PropUpgradeBlockClassItemCount, out amount) || !int.TryParse(amount, out count)) return false;
		item = ItemClass.GetItem(name, false);
		return !item.IsEmpty();
	}

	public static void CanUpgradePostfix(object __instance, ItemInventoryData data, BlockValue blockValue, ref bool __result)
	{
		try
		{
			if (__result) return;
			ItemValue item;
			int count;
			if (UpgradeCost(__instance, blockValue, out item, out count)) __result = KatalaStorage.Total(data.holdingEntity, item) >= count;
		}
		catch (Exception ex) { Log.Warning("[KatalaQoL] Upgrade check: " + ex.Message); }
	}

	public static bool UpgradePrefix(object __instance, ItemInventoryData data, BlockValue blockValue, ref bool __result)
	{
		try
		{
			ItemValue item;
			int count;
			if (!UpgradeCost(__instance, blockValue, out item, out count)) return true;
			__result = KatalaStorage.Take(data.holdingEntity, item, count);
			return false;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Upgrade take: " + ex.Message);
			return true;
		}
	}

	public static void CanRepairPostfix(ItemInventoryData _data, ItemStack _itemStack, ref bool __result)
	{
		try
		{
			if (__result || _itemStack == null || _itemStack.IsEmpty()) return;
			__result = KatalaStorage.Total(_data.holdingEntity, _itemStack.itemValue) >= _itemStack.count;
		}
		catch (Exception ex) { Log.Warning("[KatalaQoL] Repair check: " + ex.Message); }
	}

	public static bool RepairPrefix(ItemInventoryData _data, ItemStack _itemStack, ref bool __result)
	{
		try
		{
			if (_itemStack == null || _itemStack.IsEmpty()) return true;
			__result = KatalaStorage.Take(_data.holdingEntity, _itemStack.itemValue, _itemStack.count);
			return false;
		}
		catch (Exception ex)
		{
			Log.Warning("[KatalaQoL] Repair take: " + ex.Message);
			return true;
		}
	}
}
