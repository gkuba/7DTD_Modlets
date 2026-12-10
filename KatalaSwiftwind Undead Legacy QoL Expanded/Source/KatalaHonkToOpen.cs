// Based on Honk To Open by Bio (Nexus 12374): https://www.nexusmods.com/7daystodie/mods/12374
// Sound a vehicle's horn and the doors within 10 blocks open; honk again to close them.
// Only doors you could open yourself: your own or code-entered doors, doors on your land claim,
// and trader gates while the trader is open. Powered doors are not included (their wiring works them).
// The original "honk" console command and its saved range setting are left out: range is fixed at 10 blocks
// and a second honk always closes. Client side only.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Platform;
using UnityEngine;

namespace KatalaHonkToOpen
{
	public static class Feature
	{
		public const float Range = 10f;

		public const bool CloseOnSecondHonk = true;

		public static void Apply(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(EntityVehicle), "UseHorn"), postfix: new HarmonyMethod(typeof(UseHornPatch), "Postfix"));
			harmony.Patch(AccessTools.Method(typeof(World), "SetWorldAreas"), postfix: new HarmonyMethod(typeof(WorldAreasPatch), "Postfix"));
		}
	}

	public static class DoorOpener
	{
		private struct Door
		{
			public Vector3i Pos;

			public BlockValue Value;

			public BlockDoor Block;

			public bool IsOpen;
		}

		public struct Verdict
		{
			public bool Allowed;

			public string Reason;
		}

		// Trader areas the server sent us (a client's own World.TraderAreas can be empty).
		private static List<TraderArea> replicatedAreas;

		public static void OnHorn(EntityVehicle vehicle, EntityPlayerLocal player)
		{
			if (vehicle == null || player == null)
			{
				return;
			}
			World world = GameManager.Instance != null ? GameManager.Instance.World : null;
			if (world == null)
			{
				return;
			}
			int candidates;
			string firstRefusal;
			List<Door> doors = FindDoors(world, vehicle.position, player, out candidates, out firstRefusal);
			if (doors.Count == 0)
			{
				if (candidates > 0)
				{
					Log.Warning("[KatalaQoL] Honk to Open: " + candidates + " door(s) in range, none allowed. First: " + firstRefusal);
				}
				return;
			}
			// Any shut door -> open them all; all open -> close them.
			bool open = false;
			foreach (Door door in doors)
			{
				if (!door.IsOpen)
				{
					open = true;
					break;
				}
			}
			if (!open && !Feature.CloseOnSecondHonk)
			{
				return;
			}
			string command = open ? "open" : "close";
			int done = 0;
			int tried = 0;
			string firstFailure = null;
			foreach (Door door in doors)
			{
				if (open == door.IsOpen)
				{
					continue;
				}
				tried++;
				try
				{
					if (door.Block.OnBlockActivated(command, world, 0, door.Pos, door.Value, player))
					{
						done++;
					}
					else if (firstFailure == null)
					{
						firstFailure = door.Pos + " " + door.Block.GetBlockName() + " [" + door.Block.GetType().Name + "]";
					}
				}
				catch (Exception ex)
				{
					Log.Warning("[KatalaQoL] Honk to Open: door at " + door.Pos + " refused to " + command + ": " + ex.Message);
				}
			}
			if (done > 0)
			{
				Log.Out("[KatalaQoL] Honk to Open: " + (open ? "opened " : "closed ") + done + " door(s).");
			}
			if (tried > done && firstFailure != null)
			{
				Log.Warning("[KatalaQoL] Honk to Open: " + (tried - done) + " of " + tried + " door(s) would not " + command + " - the game refused them (locked, or not yours). First: " + firstFailure);
			}
		}

		private static IEnumerable<Vector3i> Candidates(World world, Vector3 origin)
		{
			HashSet<Vector3i> seen = new HashSet<Vector3i>();
			float range = Feature.Range;
			float rangeSq = range * range;
			int r = Mathf.CeilToInt(range);
			Vector3i center = World.worldToBlockPos(origin);
			for (int dy = -r; dy <= r; dy++)
			{
				for (int dz = -r; dz <= r; dz++)
				{
					for (int dx = -r; dx <= r; dx++)
					{
						Vector3i pos = new Vector3i(center.x + dx, center.y + dy, center.z + dz);
						if ((pos.ToVector3() + Vector3.one * 0.5f - origin).sqrMagnitude > rangeSq)
						{
							continue;
						}
						BlockValue block;
						try
						{
							block = world.GetBlock(pos);
						}
						catch (Exception)
						{
							continue;
						}
						if (block.isair || block.Block == null || !(block.Block is BlockDoor))
						{
							continue;
						}
						// Multi-block doors: use the parent block.
						Vector3i parentPos = pos;
						if (block.ischild)
						{
							parentPos = block.Block.multiBlockPos.GetParentPos(pos, block);
							BlockValue parent;
							try
							{
								parent = world.GetBlock(parentPos);
							}
							catch (Exception)
							{
								continue;
							}
							if (!(parent.Block is BlockDoor))
							{
								continue;
							}
						}
						if (seen.Add(parentPos))
						{
							yield return parentPos;
						}
					}
				}
			}
		}

		private static List<Door> FindDoors(World world, Vector3 origin, EntityPlayerLocal player, out int candidates, out string firstRefusal)
		{
			List<Door> doors = new List<Door>();
			candidates = 0;
			firstRefusal = null;
			foreach (Vector3i pos in Candidates(world, origin))
			{
				candidates++;
				Verdict verdict = Judge(world, pos, player);
				if (!verdict.Allowed)
				{
					if (firstRefusal == null)
					{
						Block refused = world.GetBlock(pos).Block;
						firstRefusal = pos + " " + (refused != null ? refused.GetBlockName() : null) + " -> " + verdict.Reason;
					}
					continue;
				}
				BlockValue value = world.GetBlock(pos);
				BlockDoor door = value.Block as BlockDoor;
				if (door != null)
				{
					doors.Add(new Door
					{
						Pos = pos,
						Value = value,
						Block = door,
						IsOpen = BlockDoor.IsDoorOpen(value.meta)
					});
				}
			}
			return doors;
		}

		public static Verdict Judge(World world, Vector3i pos, EntityPlayerLocal player)
		{
			try
			{
				TileEntitySecureDoor secure = world.GetTileEntity(0, pos) as TileEntitySecureDoor;
				if (secure != null && secure.IsUserAllowed(PlatformManager.InternalLocalUserIdentifier))
				{
					return Yes("yours (owner, or code entered)");
				}
				bool locked = secure != null && secure.IsLocked();
				if (!locked && OnYourClaim(world, pos))
				{
					return Yes("on your land claim");
				}
				TraderArea trader = TraderAreaAt(world, pos);
				if (trader == null)
				{
					return No(locked ? "locked, and not yours" : "not yours");
				}
				Block block = world.GetBlock(pos).Block;
				if (!LooksLikeAGate(block != null ? block.GetBlockName() : null))
				{
					return No("trader ground, but not a gate -> the trader's own building");
				}
				bool? traderOpen = TraderIsOpen(world, trader);
				if (traderOpen != true)
				{
					return No(traderOpen.HasValue ? "trader CLOSED (trading hours)" : "trader gate, but no trader found to ask");
				}
				if (locked)
				{
					return No("trader gate, still locked (the server has not opened it yet)");
				}
				return Yes("TRADER GATE (trader is open)");
			}
			catch (Exception ex)
			{
				Log.Warning("[KatalaQoL] Honk to Open: could not judge the door at " + pos + ": " + ex.Message);
				return No("could not be judged (see log)");
			}
		}

		private static Verdict Yes(string why)
		{
			return new Verdict { Allowed = true, Reason = why };
		}

		private static Verdict No(string why)
		{
			return new Verdict { Allowed = false, Reason = why };
		}

		public static bool LooksLikeAGate(string blockName)
		{
			if (string.IsNullOrEmpty(blockName))
			{
				return false;
			}
			return blockName.IndexOf("Gate", StringComparison.Ordinal) >= 0 || blockName.IndexOf("FenceDoor", StringComparison.Ordinal) >= 0;
		}

		public static void RememberTraderAreas(List<TraderArea> areas)
		{
			replicatedAreas = areas;
			if (areas != null && areas.Count > 0)
			{
				Log.Out("[KatalaQoL] Honk to Open: learned " + areas.Count + " trader compound(s) from the server.");
			}
		}

		private static TraderArea TraderAreaAt(World world, Vector3i pos)
		{
			Vector3 p = pos.ToVector3();
			return Search(world.TraderAreas, p) ?? Search(replicatedAreas, p);
		}

		private static TraderArea Search(List<TraderArea> areas, Vector3 p)
		{
			if (areas == null)
			{
				return null;
			}
			for (int i = 0; i < areas.Count; i++)
			{
				if (areas[i] != null && areas[i].IsWithinProtectArea(p))
				{
					return areas[i];
				}
			}
			return null;
		}

		// Asks the trader inside the compound whether it is open; null when no trader is loaded.
		private static bool? TraderIsOpen(World world, TraderArea area)
		{
			BoundsInt protect = area.ProtectBounds;
			Bounds bounds = default(Bounds);
			bounds.SetMinMax(new Vector3(protect.xMin, protect.yMin - 16f, protect.zMin), new Vector3(protect.xMax, protect.yMax + 16f, protect.zMax));
			List<Entity> found = new List<Entity>();
			world.GetEntitiesInBounds(typeof(EntityTrader), bounds, found);
			for (int i = 0; i < found.Count; i++)
			{
				EntityTrader trader = found[i] as EntityTrader;
				TraderInfo info = trader != null ? trader.TraderInfo : null;
				if (info != null)
				{
					return info.IsOpen;
				}
			}
			return null;
		}

		private static bool OnYourClaim(World world, Vector3i pos)
		{
			// Same check as the original: land claims count only in game mode id 1.
			if (GameStats.GetInt(EnumGameStats.GameModeId) != 1)
			{
				return false;
			}
			IGameManager gameManager = world.GetGameManager();
			PersistentPlayerData me = gameManager != null ? gameManager.GetPersistentLocalPlayer() : null;
			return me != null && world.GetLandClaimOwner(pos, me) == EnumLandClaimOwner.Self;
		}
	}

	public static class UseHornPatch
	{
		public static void Postfix(EntityVehicle __instance, EntityPlayerLocal player)
		{
			try
			{
				DoorOpener.OnHorn(__instance, player);
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Honk to Open: horn handler failed: " + ex);
			}
		}
	}

	public static class WorldAreasPatch
	{
		public static void Postfix(List<TraderArea> _traders)
		{
			try
			{
				DoorOpener.RememberTraderAreas(_traders);
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Honk to Open: could not read the trader areas: " + ex);
			}
		}
	}
}
