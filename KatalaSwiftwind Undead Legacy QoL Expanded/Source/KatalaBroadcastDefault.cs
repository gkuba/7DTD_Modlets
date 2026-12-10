using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// Storage containers that you place start with Broadcast Storage switched on.
// Placing runs on the placing player's game, so this is a client feature. Undead Legacy marks a container as broadcasting
// by setting the TileEntityLootContainer field variantHelperPrimary to 15 and calling SetModified (its own "broadcast_on"
// command does the same from the client); the change then syncs to the server and the other players.
public static class KatalaBroadcastDefault
{
	private const int BroadcastValue = 15;
	private static FieldInfo flag;

	public static void Apply(Harmony harmony)
	{
		flag = AccessTools.Field(typeof(TileEntityLootContainer), "variantHelperPrimary");
		if (flag == null) throw new Exception("variantHelperPrimary not found");
		HarmonyMethod postfix = new HarmonyMethod(typeof(KatalaBroadcastDefault), nameof(Postfix));
		HashSet<MethodBase> done = new HashSet<MethodBase>();
		foreach (string name in new[] { "BlockULM_Loot", "BlockULM_LootSecure", "BlockULM_LootSecureSigned" })
		{
			Type type = AccessTools.TypeByName(name);
			if (type == null) continue;
			MethodBase place = AccessTools.Method(type, "PlaceBlock");
			if (place == null || !done.Add(place)) continue;
			harmony.Patch(place, postfix: postfix);
		}
		Log.Out("[KatalaQoL] Broadcast default: patched " + done.Count + " PlaceBlock method(s).");
	}

	public static void Postfix(WorldBase _world, BlockPlacement.Result _result, EntityAlive _ea)
	{
		try
		{
			if (!(_ea is EntityPlayerLocal)) return;
			TileEntityLootContainer box = _world.GetTileEntity(_result.clrIdx, _result.blockPos) as TileEntityLootContainer;
			if (box == null || !box.bPlayerStorage) return;
			flag.SetValue(box, BroadcastValue);
			box.SetModified();
		}
		catch (Exception e)
		{
			Log.Warning("[KatalaQoL] Broadcast default failed: " + e.Message);
		}
	}
}
