// Based on Priority Queue by Bio (Nexus 12337): https://www.nexusmods.com/7daystodie/mods/12337
// Hold Shift while you start a craft, a scrap or a repair at a workstation and that job goes to the front of the queue.
// Works on the normal crafting queue and on Undead Legacy's powered crafting queue. Client side only.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace KatalaPriorityQueue
{
	public static class Feature
	{
		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(XUiC_CraftingQueue), "AddRecipeToCraft"), prefix: new HarmonyMethod(typeof(CraftingQueuePatch), "Prefix"));
			harmony.Patch(AccessTools.Method(typeof(XUiC_CraftingQueue), "AddItemToRepair"),
				prefix: new HarmonyMethod(typeof(RepairQueuePatch), "Prefix"),
				postfix: new HarmonyMethod(typeof(RepairQueuePatch), "Postfix"));

			Type powered = AccessTools.TypeByName("XUiC_ULM_PoweredCraftingQueue");
			if (powered == null)
			{
				Log.Out("[KatalaQoL] Priority Queue: Undead Legacy powered stations not present; only the standard crafting queue is patched.");
				return;
			}
			harmony.Patch(AccessTools.Method(powered, "AddRecipeToCraft"), prefix: new HarmonyMethod(typeof(PoweredCraftingQueuePatch), "Prefix"));
			harmony.Patch(AccessTools.Method(powered, "AddItemToRepair"), prefix: new HarmonyMethod(typeof(PoweredRepairQueuePatch), "Prefix"));
		}

		// Sends the new queue order to the workstation right away.
		public static void SyncWorkstation(XUiController queue)
		{
			XUiC_WorkstationWindowGroup group = queue.windowGroup != null ? queue.windowGroup.Controller as XUiC_WorkstationWindowGroup : null;
			if (group != null && group.WorkstationData != null)
			{
				group.syncTEfromUI();
			}
		}
	}

	public static class CraftingQueuePatch
	{
		public static bool Prefix(XUiC_CraftingQueue __instance, Recipe _recipe, int _count, float craftTime, bool isCrafting, float _oneItemCraftingTime, ref bool __result)
		{
			if (!QueueJump.ShiftHeld)
			{
				return true;
			}
			try
			{
				XUiController[] queueItems = __instance.queueItems;
				if (!QueueJump.MakeRoomAtFront(queueItems))
				{
					return true;
				}
				int last = queueItems.Length - 1;
				__result = __instance.AddRecipeToCraftAtIndex(last, _recipe, _count, craftTime, isCrafting, false, -1, -1, _oneItemCraftingTime);
				QueueJump.MarkDirty(queueItems, last);
				if (__result)
				{
					Feature.SyncWorkstation(__instance);
				}
				return false;
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Priority Queue: front insert failed (" + ex.Message + "); queueing normally.");
				return true;
			}
		}
	}

	public static class RepairQueuePatch
	{
		public static void Prefix(XUiC_CraftingQueue __instance)
		{
			if (!QueueJump.ShiftHeld)
			{
				return;
			}
			try
			{
				QueueJump.MakeRoomAtFront(__instance.queueItems);
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Priority Queue: repair front insert failed (" + ex.Message + "); queueing normally.");
			}
		}

		public static void Postfix(XUiC_CraftingQueue __instance, bool __result)
		{
			if (!__result || !QueueJump.ShiftHeld)
			{
				return;
			}
			try
			{
				Feature.SyncWorkstation(__instance);
			}
			catch (Exception ex)
			{
				Log.Warning("[KatalaQoL] Priority Queue: could not sync the repair queue (" + ex.Message + "); the new order reaches the station when you close it.");
			}
		}
	}

	public static class PoweredRepairQueuePatch
	{
		public static void Prefix(object __instance)
		{
			if (!QueueJump.ShiftHeld)
			{
				return;
			}
			try
			{
				FieldInfo field = AccessTools.Field(__instance.GetType(), "queueItems");
				XUiController[] queueItems = field != null ? field.GetValue(__instance) as XUiController[] : null;
				QueueJump.MakeRoomAtFront(queueItems);
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Priority Queue: powered repair front insert failed (" + ex.Message + "); queueing normally.");
			}
		}
	}

	public static class PoweredCraftingQueuePatch
	{
		public static bool Prefix(object __instance, Recipe _recipe, int _count, float craftTime, bool isCrafting, float _oneItemCraftingTime, ref bool __result)
		{
			if (!QueueJump.ShiftHeld)
			{
				return true;
			}
			try
			{
				FieldInfo field = AccessTools.Field(__instance.GetType(), "queueItems");
				XUiController[] queueItems = field != null ? field.GetValue(__instance) as XUiController[] : null;
				if (queueItems == null || !QueueJump.MakeRoomAtFront(queueItems))
				{
					return true;
				}
				MethodInfo addAtIndex = AccessTools.Method(__instance.GetType(), "AddRecipeToCraftAtIndex");
				if (addAtIndex == null)
				{
					return true;
				}
				int last = queueItems.Length - 1;
				__result = (bool)addAtIndex.Invoke(__instance, new object[] { last, _recipe, _count, craftTime, isCrafting, false, -1, -1, _oneItemCraftingTime });
				QueueJump.MarkDirty(queueItems, last);
				return false;
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Priority Queue: powered front insert failed (" + ex.Message + "); queueing normally.");
				return true;
			}
		}
	}

	// The queue slots run right to left: the last slot is the one being crafted.
	// Shifting every job one slot down frees the last slot for the new job.
	internal static class QueueJump
	{
		private sealed class StackMembers
		{
			public MethodInfo HasRecipe;

			public MethodInfo CopyTo;

			public MethodInfo SetRecipe;

			public PropertyInfo IsCrafting;

			public FieldInfo IsInventoryFull;

			public FieldInfo IsDirty;

			public bool Complete
			{
				get { return HasRecipe != null && CopyTo != null && SetRecipe != null && IsCrafting != null && IsInventoryFull != null; }
			}
		}

		private static readonly Dictionary<Type, StackMembers> cache = new Dictionary<Type, StackMembers>();

		public static bool ShiftHeld
		{
			get
			{
				try
				{
					return InputUtils.ShiftKeyPressed;
				}
				catch (Exception)
				{
					return false;
				}
			}
		}

		private static StackMembers For(Type stackType)
		{
			StackMembers members;
			if (cache.TryGetValue(stackType, out members))
			{
				return members;
			}
			members = new StackMembers
			{
				HasRecipe = AccessTools.Method(stackType, "HasRecipe"),
				CopyTo = AccessTools.Method(stackType, "CopyTo"),
				SetRecipe = AccessTools.Method(stackType, "SetRecipe"),
				IsCrafting = AccessTools.Property(stackType, "IsCrafting"),
				IsInventoryFull = AccessTools.Field(stackType, "isInventoryFull"),
				IsDirty = AccessTools.Field(stackType, "IsDirty")
			};
			cache[stackType] = members;
			return members;
		}

		public static bool MakeRoomAtFront(XUiController[] queueItems)
		{
			if (queueItems == null || queueItems.Length < 2)
			{
				return false;
			}
			int last = queueItems.Length - 1;
			StackMembers m = For(queueItems[last].GetType());
			if (!m.Complete)
			{
				Log.Warning("[KatalaQoL] Priority Queue: queue stack type " + queueItems[last].GetType().Name + " is missing expected members; leaving this craft to vanilla.");
				return false;
			}
			// Queue full: no room to shift into.
			if ((bool)m.HasRecipe.Invoke(queueItems[0], null))
			{
				return false;
			}
			for (int i = 0; i < last; i++)
			{
				m.CopyTo.Invoke(queueItems[i + 1], new object[] { queueItems[i] });
				MarkDirty(m, queueItems[i]);
			}
			object front = queueItems[last];
			m.IsInventoryFull.SetValue(front, false);
			m.IsCrafting.SetValue(front, false, null);
			m.SetRecipe.Invoke(front, new object[] { null, 0, 0f, true, -1, -1, -1f });
			for (int j = 0; j < last; j++)
			{
				m.IsCrafting.SetValue(queueItems[j], false, null);
			}
			return true;
		}

		public static void MarkDirty(XUiController[] queueItems, int index)
		{
			if (queueItems != null && index >= 0 && index < queueItems.Length)
			{
				MarkDirty(For(queueItems[index].GetType()), queueItems[index]);
			}
		}

		private static void MarkDirty(StackMembers m, object stack)
		{
			if (m.IsDirty != null)
			{
				m.IsDirty.SetValue(stack, true);
			}
		}
	}
}
