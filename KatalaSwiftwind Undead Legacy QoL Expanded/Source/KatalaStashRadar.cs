// Based on Stash Radar by Bio (Nexus 12411): https://www.nexusmods.com/7daystodie/mods/12411
// Type an item name in Undead Legacy's backpack search box and press Enter: every broadcasting storage
// container in range that holds the item gets a marker (name and count) for 20 seconds after the inventory closes.
// Client side only.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using Platform;
using UnityEngine;

namespace KatalaStashRadar
{
	public static class Feature
	{
		public static void Apply(Harmony harmony)
		{
			if (GameManager.IsDedicatedServer)
			{
				Log.Out("[KatalaQoL] Stash Radar: client-side feature; nothing to do on a dedicated server.");
				return;
			}
			if (!Broadcast.Available)
			{
				Log.Warning("[KatalaQoL] Stash Radar: Undead Legacy's Broadcast data was not found; Enter in the inventory search will do nothing.");
			}

			Type backpack = AccessTools.TypeByName("XUiC_ULM_BackpackWindow");
			if (backpack != null)
			{
				harmony.Patch(AccessTools.Method(backpack, "Init"), postfix: new HarmonyMethod(typeof(BackpackWindowInitPatch), "Postfix"));
			}
			harmony.Patch(AccessTools.Method(typeof(NavObjectManager), "RefreshNavObjects"), prefix: new HarmonyMethod(typeof(NavObjectRefreshPatch), "Prefix"));
			harmony.Patch(AccessTools.Method(typeof(XUiC_LootWindowGroup), "SetTileEntityChest"), postfix: new HarmonyMethod(typeof(LootWindowOpenPatch), "Postfix"));

			ModEvents.GameUpdate.RegisterHandler(Markers.OnGameUpdate);
			ModEvents.WorldShuttingDown.RegisterHandler(Markers.OnWorldShuttingDown);
		}
	}

	// Undead Legacy's Broadcast Storage: the container's flag and the player's broadcast range.
	public static class Broadcast
	{
		private static readonly FieldInfo flagField = AccessTools.Field(typeof(TileEntityLootContainer), "variantHelperPrimary");

		private static readonly FieldInfo rangeEffectField = AccessTools.Field(typeof(PassiveEffects), "CraftingBroadcastRange");

		public static bool Available
		{
			get { return flagField != null && rangeEffectField != null; }
		}

		public static bool IsBroadcasting(TileEntityLootContainer te)
		{
			if (flagField == null || !te.bPlayerStorage)
			{
				return false;
			}
			int flag = (int)flagField.GetValue(te);
			return flag == 15 || flag == 14;
		}

		public static float Range(EntityPlayerLocal player)
		{
			if (rangeEffectField == null)
			{
				return 0f;
			}
			float value = EffectManager.GetValue((PassiveEffects)rangeEffectField.GetValue(null), null, 0f, player, null, default(FastTags<TagGroup.Global>), true, true, true, true, true, 1, true, false);
			return Math.Max(1f, Math.Min(20f, value));
		}
	}

	public static class Markers
	{
		private class Entry
		{
			public Vector3i Pos;

			public NavObject Nav;

			public float ExpiresAt;
		}

		public const string ClassName = "kswStashRadarHit";

		public const float LifetimeSeconds = 20f;

		private static readonly List<Entry> entries = new List<Entry>();

		public static int Count
		{
			get { return entries.Count; }
		}

		public static void EnsureClass()
		{
			if (NavObjectClass.GetNavObjectClass(ClassName) == null)
			{
				NavObjectClassesFromXml.ParseNavObjectClass(new XElement("nav_object_class", new XAttribute("name", ClassName),
					new XElement("onscreen_settings",
						Property("sprite_name", "symbol_storage"),
						Property("min_distance", "0"),
						Property("max_distance", "60"),
						Property("fade_percent", "0.34"),
						Property("color", "80,220,120,255"),
						Property("has_pulse", "true"),
						Property("offset", "0,0.5,0"),
						Property("text_type", "Name"),
						Property("show_offscreen", "true"))));
			}
		}

		private static XElement Property(string name, string value)
		{
			return new XElement("property", new XAttribute("name", name), new XAttribute("value", value));
		}

		public static void Show(List<Hit> hits)
		{
			Clear();
			if (hits.Count == 0)
			{
				return;
			}
			EnsureClass();
			NavObjectManager manager = NavObjectManager.Instance;
			float expiresAt = Time.time + LifetimeSeconds;
			for (int i = 0; i < hits.Count; i++)
			{
				Hit hit = hits[i];
				Vector3 pos = hit.Position.ToVector3() + new Vector3(0.5f, 0f, 0.5f);
				NavObject nav = manager.RegisterNavObject(ClassName, pos, "", false, -1, null);
				nav.name = hit.Label;
				nav.usingLocalizationId = false;
				entries.Add(new Entry
				{
					Pos = hit.Position,
					Nav = nav,
					ExpiresAt = expiresAt
				});
			}
		}

		public static void Remove(Vector3i pos)
		{
			for (int i = entries.Count - 1; i >= 0; i--)
			{
				if (entries[i].Pos == pos)
				{
					Unregister(entries[i]);
					entries.RemoveAt(i);
				}
			}
		}

		public static void Clear()
		{
			for (int i = 0; i < entries.Count; i++)
			{
				Unregister(entries[i]);
			}
			entries.Clear();
		}

		private static void Unregister(Entry entry)
		{
			if (NavObjectManager.HasInstance)
			{
				NavObjectManager.Instance.UnRegisterNavObject(entry.Nav);
			}
			entry.Nav = null;
		}

		public static void OnGameUpdate(ref ModEvents.SGameUpdateData _data)
		{
			if (entries.Count == 0)
			{
				return;
			}
			World world = GameManager.Instance.World;
			EntityPlayerLocal player = world != null ? world.GetPrimaryPlayer() : null;
			if (player == null)
			{
				Clear();
				return;
			}
			float time = Time.time;
			// While the inventory is open the markers stay; the 20 s start when it closes.
			if (player.playerUI.windowManager.IsWindowOpen("backpack"))
			{
				for (int i = 0; i < entries.Count; i++)
				{
					entries[i].ExpiresAt = time + LifetimeSeconds;
				}
				return;
			}
			for (int i = entries.Count - 1; i >= 0; i--)
			{
				if (time >= entries[i].ExpiresAt)
				{
					Unregister(entries[i]);
					entries.RemoveAt(i);
				}
			}
		}

		public static void OnWorldShuttingDown(ref ModEvents.SWorldShuttingDownData _data)
		{
			Clear();
		}
	}

	public static class RadarSearch
	{
		private const string Placeholder = "SEARCH";

		public static void Attach(XUiController backpackWindow)
		{
			XUiC_TextInput input = backpackWindow.GetChildById("searchInput") as XUiC_TextInput;
			if (input == null)
			{
				Log.Warning("[KatalaQoL] Stash Radar: Undead Legacy's searchInput box was not found in the backpack window.");
				return;
			}
			input.OnSubmitHandler += (XUiController _sender, string _text) =>
			{
				Run(backpackWindow, input, _text);
			};
			XUiController button = backpackWindow.GetChildById("btnSearchInventory");
			if (button != null && button.ViewComponent != null)
			{
				button.ViewComponent.ToolTip = Localization.Get("kswStashRadarSearchTooltip", false);
			}
		}

		private static void Run(XUiController window, XUiC_TextInput input, string text)
		{
			try
			{
				EntityPlayerLocal player = window.xui.playerUI.entityPlayer;
				string query = text != null ? text.Trim() : null;
				if (string.IsNullOrEmpty(query) || query.Equals(Placeholder, StringComparison.Ordinal))
				{
					input.SetSelected(true, false);
					GameManager.ShowTooltip(player, Localization.Get("kswStashRadarNoText", false), false, false, 0f);
				}
				else if (Broadcast.Available)
				{
					List<Hit> hits = Scanner.Find(player, query);
					Markers.Show(hits);
					string message = hits.Count == 0
						? string.Format(Localization.Get("kswStashRadarNoHits", false), query)
						: string.Format(Localization.Get("kswStashRadarHits", false), query, hits.Count);
					GameManager.ShowTooltip(player, message, false, false, 0f);
				}
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Stash Radar search failed: " + ex);
			}
		}
	}

	public static class BackpackWindowInitPatch
	{
		public static void Postfix(object __instance)
		{
			XUiController window = __instance as XUiController;
			if (window != null)
			{
				RadarSearch.Attach(window);
			}
		}
	}

	// The nav object classes are reloaded with the world; put ours back while markers are shown.
	public static class NavObjectRefreshPatch
	{
		public static void Prefix()
		{
			if (Markers.Count > 0)
			{
				Markers.EnsureClass();
			}
		}
	}

	// Opening a marked container removes its marker.
	public static class LootWindowOpenPatch
	{
		public static void Postfix(ITileEntityLootable _te)
		{
			if (_te != null && Markers.Count > 0)
			{
				Markers.Remove(_te.ToWorldPos());
			}
		}
	}

	public class Hit
	{
		public Vector3i Position;

		public string ItemName;

		public int Count;

		public int OtherClasses;

		public string Label
		{
			get
			{
				if (OtherClasses <= 0)
				{
					return ItemName + " (" + Count + ")";
				}
				return ItemName + " (" + Count + ") +" + OtherClasses;
			}
		}
	}

	public static class Scanner
	{
		public static List<Hit> Find(EntityPlayerLocal player, string query)
		{
			List<Hit> hits = new List<Hit>();
			World world = GameManager.Instance.World;
			if (world == null || player == null || string.IsNullOrEmpty(query))
			{
				return hits;
			}
			float range = Broadcast.Range(player);
			float rangeSq = range * range;
			Vector3 origin = player.position;
			int r = Mathf.CeilToInt(range);
			int minX = World.toChunkXZ(Mathf.FloorToInt(origin.x) - r);
			int maxX = World.toChunkXZ(Mathf.FloorToInt(origin.x) + r);
			int minZ = World.toChunkXZ(Mathf.FloorToInt(origin.z) - r);
			int maxZ = World.toChunkXZ(Mathf.FloorToInt(origin.z) + r);
			PlatformUserIdentifierAbs me = PlatformManager.InternalLocalUserIdentifier;
			for (int cx = minX; cx <= maxX; cx++)
			{
				for (int cz = minZ; cz <= maxZ; cz++)
				{
					Chunk chunk = world.GetChunkSync(cx, cz) as Chunk;
					if (chunk == null)
					{
						continue;
					}
					List<TileEntity> tileEntities = chunk.GetTileEntities().list;
					for (int k = 0; k < tileEntities.Count; k++)
					{
						TileEntityLootContainer container = tileEntities[k] as TileEntityLootContainer;
						if (container == null || !Broadcast.IsBroadcasting(container))
						{
							continue;
						}
						Vector3i pos = container.ToWorldPos();
						if ((pos.ToVector3() - origin).sqrMagnitude >= rangeSq)
						{
							continue;
						}
						// Locked containers count only when you may open them.
						TileEntitySecureLootContainer secure = container as TileEntitySecureLootContainer;
						if (secure == null || !secure.IsLocked() || secure.IsUserAllowed(me))
						{
							Hit hit = Match(container, query);
							if (hit != null)
							{
								hit.Position = pos;
								hits.Add(hit);
							}
						}
					}
				}
			}
			return hits;
		}

		private static Hit Match(TileEntityLootContainer te, string query)
		{
			ItemStack[] items = te.items;
			if (items == null)
			{
				return null;
			}
			Hit hit = null;
			ItemClass first = null;
			HashSet<int> others = null;
			foreach (ItemStack stack in items)
			{
				if (stack == null || stack.IsEmpty())
				{
					continue;
				}
				ItemClass itemClass = stack.itemValue.ItemClass;
				if (itemClass == null || !Matches(itemClass, query))
				{
					continue;
				}
				if (hit == null)
				{
					first = itemClass;
					hit = new Hit
					{
						ItemName = itemClass.GetLocalizedItemName() ?? itemClass.GetItemName(),
						Count = stack.count
					};
				}
				else if (itemClass.Id == first.Id)
				{
					hit.Count += stack.count;
				}
				else
				{
					if (others == null)
					{
						others = new HashSet<int>();
					}
					others.Add(itemClass.Id);
				}
			}
			if (hit != null && others != null)
			{
				hit.OtherClasses = others.Count;
			}
			return hit;
		}

		public static bool Matches(ItemClass ic, string query)
		{
			string itemName = ic.GetItemName();
			string localizedName = ic.GetLocalizedItemName();
			if (itemName != null && itemName.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)
			{
				return true;
			}
			return localizedName != null && localizedName.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
		}
	}
}
