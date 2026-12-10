using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// Fuel Saver: a fuel station (forge, furnace, kiln, ...) that has nothing to do is switched off after a delay.
// Runs before the game's own tick, so the light and effects update in the same tick.
[HarmonyPatch(typeof(TileEntityWorkstation), "UpdateTick")]
public static class KatalaFuelSaverPatch
{
	private struct Idle
	{
		public float since;
		public float seen;
	}

	private static readonly Dictionary<TileEntityWorkstation, Idle> idle = new Dictionary<TileEntityWorkstation, Idle>();
	private static float lastPurge;
	private static bool failed;

	public static void Prefix(TileEntityWorkstation __instance, World world)
	{
		if (failed) return;
		try
		{
			Check(__instance, world);
		}
		catch (Exception e)
		{
			failed = true;
			KatalaTweaks.Write("Fuel Saver stopped after an error: " + e);
		}
	}

	private static void Check(TileEntityWorkstation ws, World world)
	{
		if (!ConnectionManager.Instance.IsServer) return;
		float now = Time.time;
		Purge(now);

		// Only stations with a fuel module that are lit and that nobody has open.
		if (ws.isModuleUsed == null || ws.isModuleUsed.Length < 5 || !ws.isModuleUsed[3] || !ws.isBurning || ws.bUserAccessing)
		{
			idle.Remove(ws);
			return;
		}

		bool work = HasWork(ws);
		bool blocked = work && KatalaTweaks.FuelWhenOutputFull && OutputFull(ws);
		if (work && !blocked)
		{
			idle.Remove(ws);
			return;
		}

		Idle state;
		if (!idle.TryGetValue(ws, out state))
		{
			state.since = now;
		}
		state.seen = now;
		idle[ws] = state;
		if (now - state.since < KatalaTweaks.FuelDelaySeconds) return;

		idle.Remove(ws);
		Vector3i pos = ws.ToWorldPos();
		string blockName = world.GetBlock(pos).Block.GetBlockName();
		if (KatalaTweaks.FuelExcluded.Contains(blockName)) return;
		if (!KatalaTweaks.FuelIncludeCampfires && blockName.IndexOf("campfire", StringComparison.OrdinalIgnoreCase) >= 0) return;

		ws.IsBurning = false;
		if (KatalaTweaks.FuelLogging)
		{
			KatalaTweaks.Write("Fuel Saver: " + blockName + " at " + pos + " turned off (" + (blocked ? "output full" : "nothing to do") + ")");
		}
	}

	// Something to do: a recipe in the crafting queue, or something left to smelt in the input slots.
	private static bool HasWork(TileEntityWorkstation ws)
	{
		if (ws.queue != null)
		{
			foreach (RecipeQueueItem item in ws.queue)
			{
				if (item != null && item.Multiplier > 0 && item.Recipe != null) return true;
			}
		}
		if (ws.isModuleUsed[4] && ws.input != null)
		{
			int smeltSlots = ws.input.Length - (ws.materialNames != null ? ws.materialNames.Length : 0);
			for (int i = 0; i < smeltSlots; i++)
			{
				if (!ws.input[i].IsEmpty()) return true;
			}
		}
		return false;
	}

	// No free output slot left.
	private static bool OutputFull(TileEntityWorkstation ws)
	{
		if (ws.output == null || ws.output.Length == 0) return false;
		foreach (ItemStack stack in ws.output)
		{
			if (stack.IsEmpty()) return false;
		}
		return true;
	}

	private static void Purge(float now)
	{
		if (now - lastPurge < 60f) return;
		lastPurge = now;
		List<TileEntityWorkstation> stale = null;
		foreach (KeyValuePair<TileEntityWorkstation, Idle> kv in idle)
		{
			if (now - kv.Value.seen > 30f)
			{
				if (stale == null) stale = new List<TileEntityWorkstation>();
				stale.Add(kv.Key);
			}
		}
		if (stale != null)
		{
			foreach (TileEntityWorkstation s in stale) idle.Remove(s);
		}
	}
}
