// Based on Quick Move by Bio (Nexus 12375): https://www.nexusmods.com/7daystodie/mods/12375
// Alt + mouse wheel over an item slot moves items one at a time between the slot and your cursor.
// Ctrl+Alt moves ten (change it with the console command "move bulk <n>"). Hover a slot and press a toolbelt key to swap it with that toolbelt slot.
// Plain wheel is untouched. Trader and equipment slots are excluded. Client side only.
// The toolbelt and workstation grids need on_scroll="true" to deliver wheel events: Config/XUi/controls.xml does that.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace KatalaQuickMove
{
	public static class Feature
	{
		public static void Apply(Harmony harmony)
		{
			Settings.Load();
			harmony.Patch(AccessTools.Method(typeof(XUiController), "Scrolled"), prefix: new HarmonyMethod(typeof(ScrolledPatch), "Prefix"));
			harmony.Patch(AccessTools.Method(typeof(XUiController), "Hovered"), postfix: new HarmonyMethod(typeof(HoveredPatch), "Postfix"));
			harmony.Patch(AccessTools.Method(typeof(XUiC_ItemStack), "Update"), postfix: new HarmonyMethod(typeof(UpdatePatch), "Postfix"));
		}
	}

	public class ConsoleCmdMove : ConsoleCmdAbstract
	{
		public override bool IsExecuteOnClient => true;

		public override bool AllowedInMainMenu => false;

		public override string[] getCommands()
		{
			return new string[2] { "move", "quickmove" };
		}

		public override string getDescription()
		{
			return "Quick Move: Alt + mouse wheel moves items one at a time";
		}

		public override string getHelp()
		{
			return "Usage:\n  move                - current settings\n  move bulk <n>      - how many Ctrl+Alt+wheel moves at once (2-1000)\n  move invert        - swap which wheel direction picks up\n\nPlain wheel is untouched - it still pages containers as Undead Legacy\nintends. Trader and equipment slots are excluded.";
		}

		public override void Execute(List<string> _params, CommandSenderInfo _senderInfo)
		{
			SdtdConsole console = SingletonMonoBehaviour<SdtdConsole>.Instance;
			string sub = _params.Count > 0 ? _params[0].ToLowerInvariant() : string.Empty;
			if (sub == "bulk")
			{
				int n;
				if (_params.Count < 2 || !int.TryParse(_params[1], out n))
				{
					console.Output("[QuickMove] Usage: move bulk <n>");
				}
				else
				{
					console.Output("[QuickMove] Ctrl+Alt+wheel now moves " + Settings.SetBulk(n) + " at a time.");
				}
			}
			else if (sub == "invert")
			{
				bool inverted = Settings.SetInvert(!Settings.Invert);
				console.Output("[QuickMove] Wheel direction " + (inverted ? "INVERTED" : "normal") + ": wheel " + (inverted ? "up" : "down") + " now picks up.");
			}
			else
			{
				console.Output("[QuickMove] Alt+wheel moves 1; Ctrl+Alt+wheel moves " + Settings.BulkAmount + ".");
				console.Output("[QuickMove] Direction: wheel " + (Settings.Invert ? "up" : "down") + " picks up" + (Settings.Invert ? " (inverted)" : "") + ".");
				console.Output("[QuickMove] Slots: backpack, toolbelt, containers, vehicle storage, workstations.");
			}
		}
	}

	public static class Modifiers
	{
		public static bool Alt
		{
			get { return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr); }
		}

		public static bool Ctrl
		{
			get { return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl); }
		}
	}

	public static class ScrolledPatch
	{
		public static bool Prefix(XUiController __instance, float _delta)
		{
			try
			{
				if (!Modifiers.Alt) return true;
				// With Alt held the wheel never scrolls anything, whether or not an item moved
				// (an empty slot or a full cursor used to let the event through and scroll the window).
				XUiC_ItemStack slot = __instance as XUiC_ItemStack;
				if (slot != null
					&& __instance.GetType().Name.IndexOf("Trader", StringComparison.OrdinalIgnoreCase) < 0
					&& Transfer.IsAllowed(slot.StackLocation))
				{
					int amount = Modifiers.Ctrl ? Settings.BulkAmount : 1;
					Transfer.Handle(slot, _delta, amount);
				}
				return false;
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Quick Move scroll handler failed: " + ex);
				return true;
			}
		}
	}

	public static class HoveredPatch
	{
		public static void Postfix(XUiController __instance, bool _isOver)
		{
			XUiC_ItemStack slot = __instance as XUiC_ItemStack;
			if (slot != null) ToolbeltSwap.SetHovered(slot, _isOver);
		}
	}

	public static class UpdatePatch
	{
		public static void Postfix(XUiC_ItemStack __instance)
		{
			if (!__instance.isOver) return;
			try
			{
				if (!Transfer.IsAllowed(__instance.StackLocation)) return;
				int pressed = ToolbeltSwap.PressedSlot(__instance.xui);
				if (pressed >= 0)
				{
					bool swapped = ToolbeltSwap.TrySwap(__instance, pressed);
					if (!ToolbeltSwap.LoggedFirst)
					{
						ToolbeltSwap.LoggedFirst = true;
						Log.Out("[KatalaQoL] Quick Move: toolbelt hotkey " + (pressed + 1) + " over a " + __instance.StackLocation + " slot -> swap " + (swapped ? "succeeded" : "REFUSED") + ".");
					}
				}
			}
			catch (Exception ex)
			{
				Log.Error("[KatalaQoL] Quick Move toolbelt swap failed: " + ex);
			}
		}
	}

	// Ctrl+Alt amount and wheel direction, saved in the game's player prefs (same keys as Bio's mod).
	public static class Settings
	{
		private const string BulkKey = "QuickMove_Bulk";
		private const string InvertKey = "QuickMove_Invert";
		public const int DefaultBulk = 10;

		private static int bulk = DefaultBulk;
		private static bool invert;

		public static int BulkAmount { get { return bulk; } }

		public static bool Invert { get { return invert; } }

		public static void Load()
		{
			try
			{
				bulk = Math.Max(2, Math.Min(1000, SdPlayerPrefs.GetInt(BulkKey, DefaultBulk)));
				invert = SdPlayerPrefs.GetInt(InvertKey, 0) != 0;
			}
			catch (Exception ex)
			{
				Log.Warning("[KatalaQoL] Quick Move: could not read settings (" + ex.Message + "); using defaults.");
				bulk = DefaultBulk;
				invert = false;
			}
		}

		public static int SetBulk(int value)
		{
			bulk = Math.Max(2, Math.Min(1000, value));
			Save(() => SdPlayerPrefs.SetInt(BulkKey, bulk));
			return bulk;
		}

		public static bool SetInvert(bool value)
		{
			invert = value;
			Save(() => SdPlayerPrefs.SetInt(InvertKey, value ? 1 : 0));
			return invert;
		}

		private static void Save(Action write)
		{
			try
			{
				write();
			}
			catch (Exception ex)
			{
				Log.Warning("[KatalaQoL] Quick Move: could not save settings (" + ex.Message + "); the change holds for this session only.");
			}
		}
	}

	public static class ToolbeltSwap
	{
		public static XUiC_ItemStack Hovered;

		public static bool LoggedFirst;

		private const int MaxSlots = 16;

		private static readonly bool[] heldPrev = new bool[MaxSlots];

		private static int lastPollFrame = -100;

		public static void SetHovered(XUiC_ItemStack stack, bool isOver)
		{
			if (isOver) Hovered = stack;
			else if (Hovered == stack) Hovered = null;
		}

		public static bool TrySwap(XUiC_ItemStack hovered, int slotIndex)
		{
			if (hovered == null) return false;
			XUi xui = hovered.xui;
			if (xui == null) return false;
			XUiC_Toolbelt toolbelt = xui.GetChildByType<XUiC_Toolbelt>();
			XUiC_ItemStack[] slots = toolbelt != null ? toolbelt.GetItemStackControllers() : null;
			if (slots == null || slotIndex < 0 || slotIndex >= slots.Length) return false;
			XUiC_ItemStack target = slots[slotIndex];
			if (target == null || target == hovered) return false;

			ItemStack held = xui.dragAndDrop.CurrentStack;
			if (held != null && !held.IsEmpty())
			{
				// Something on the cursor: put it in the toolbelt slot and pick up what was there.
				if (!target.CanSwap(held)) return false;
				ItemStack old = target.ItemStack;
				target.ItemStack = held.Clone();
				xui.dragAndDrop.CurrentStack = Copy(old);
				return true;
			}

			ItemStack hoveredStack = hovered.ItemStack;
			bool hoveredEmpty = IsEmpty(hoveredStack);
			bool targetEmpty = IsEmpty(target.ItemStack);
			if (hoveredEmpty && targetEmpty) return false;
			if (!targetEmpty && !hovered.CanSwap(target.ItemStack)) return false;
			if (!hoveredEmpty && !target.CanSwap(hoveredStack)) return false;
			ItemStack fromTarget = Copy(target.ItemStack);
			target.ItemStack = Copy(hoveredStack);
			hovered.ItemStack = fromTarget;
			return true;
		}

		private static bool IsEmpty(ItemStack s)
		{
			return s == null || s.IsEmpty();
		}

		private static ItemStack Copy(ItemStack s)
		{
			return IsEmpty(s) ? ItemStack.Empty.Clone() : s.Clone();
		}

		// The toolbelt slot whose key went down this frame, or -1.
		public static int PressedSlot(XUi xui)
		{
			try
			{
				LocalPlayerUI ui = xui != null ? xui.playerUI : null;
				PlayerActionsLocal input = ui != null ? ui.playerInput : null;
				if (ui == null || input == null) return -1;
				if (ui.windowManager != null && ui.windowManager.IsInputActive())
				{
					lastPollFrame = -100;
					return -1;
				}
				int frame = Time.frameCount;
				bool firstPoll = frame - lastPollFrame > 1;
				lastPollFrame = frame;
				List<PlayerAction> actions = input.InventoryActions;
				if (actions == null) return -1;
				int found = -1;
				int count = Math.Min(actions.Count, MaxSlots);
				for (int i = 0; i < count; i++)
				{
					bool down = IsBindingDown(actions[i]);
					if (!firstPoll && down && !heldPrev[i] && found < 0) found = i;
					heldPrev[i] = down;
				}
				return found;
			}
			catch (Exception)
			{
				return -1;
			}
		}

		private static bool IsBindingDown(PlayerAction action)
		{
			ReadOnlyCollection<BindingSource> bindings = action != null ? action.Bindings : null;
			if (bindings == null) return false;
			for (int i = 0; i < bindings.Count; i++)
			{
				KeyBindingSource key = bindings[i] as KeyBindingSource;
				if (key != null && key.Control.IsPressed) return true;
			}
			return false;
		}
	}

	public static class Transfer
	{
		public static bool IsAllowed(XUiC_ItemStack.StackLocationTypes where)
		{
			return where == XUiC_ItemStack.StackLocationTypes.Backpack
				|| where == XUiC_ItemStack.StackLocationTypes.ToolBelt
				|| where == XUiC_ItemStack.StackLocationTypes.LootContainer
				|| where == XUiC_ItemStack.StackLocationTypes.Workstation
				|| where == XUiC_ItemStack.StackLocationTypes.Vehicle
				|| where == XUiC_ItemStack.StackLocationTypes.DewCollector;
		}

		public static bool Handle(XUiC_ItemStack slot, float delta, int amount)
		{
			if (slot == null || amount <= 0) return false;
			bool deposit = Settings.Invert ? delta < 0f : delta > 0f;
			return deposit ? Deposit(slot, amount) : PickUp(slot, amount);
		}

		private static bool PickUp(XUiC_ItemStack slot, int amount)
		{
			ItemStack inSlot = slot.ItemStack;
			if (inSlot == null || inSlot.IsEmpty()) return false;
			XUi xui = slot.xui;
			ItemStack held = xui.dragAndDrop.CurrentStack;
			bool cursorEmpty = held == null || held.IsEmpty();
			if (!cursorEmpty && !held.CanStackPartlyWith(inSlot)) return false;
			int max = MaxStack(inSlot);
			int room = cursorEmpty ? max : max - held.count;
			int moved = Math.Min(Math.Min(amount, inSlot.count), room);
			if (moved <= 0) return false;
			ItemStack newHeld;
			if (cursorEmpty)
			{
				newHeld = inSlot.Clone();
				newHeld.count = moved;
			}
			else
			{
				newHeld = held;
				newHeld.count += moved;
			}
			ItemStack rest = inSlot.Clone();
			rest.count -= moved;
			slot.ItemStack = rest.count > 0 ? rest : ItemStack.Empty.Clone();
			xui.dragAndDrop.CurrentStack = newHeld;
			xui.dragAndDrop.PickUpType = slot.StackLocation;
			return true;
		}

		private static bool Deposit(XUiC_ItemStack slot, int amount)
		{
			XUi xui = slot.xui;
			ItemStack held = xui.dragAndDrop.CurrentStack;
			if (held == null || held.IsEmpty()) return false;
			if (!slot.CanSwap(held)) return false;
			ItemStack inSlot = slot.ItemStack;
			bool slotEmpty = inSlot == null || inSlot.IsEmpty();
			int max = MaxStack(held);
			int room;
			if (slotEmpty)
			{
				room = max;
			}
			else
			{
				if (!inSlot.CanStackPartlyWith(held)) return false;
				room = max - inSlot.count;
			}
			int moved = Math.Min(Math.Min(amount, held.count), room);
			if (moved <= 0) return false;
			ItemStack newSlot;
			if (slotEmpty)
			{
				newSlot = held.Clone();
				newSlot.count = moved;
			}
			else
			{
				newSlot = inSlot.Clone();
				newSlot.count += moved;
			}
			slot.ItemStack = newSlot;
			held.count -= moved;
			xui.dragAndDrop.CurrentStack = held.count > 0 ? held : ItemStack.Empty.Clone();
			return true;
		}

		private static int MaxStack(ItemStack stack)
		{
			try
			{
				ItemClass itemClass = stack != null && stack.itemValue != null ? stack.itemValue.ItemClass : null;
				int n = itemClass != null && itemClass.Stacknumber != null ? itemClass.Stacknumber.Value : 0;
				return n <= 0 ? 1 : n;
			}
			catch (Exception)
			{
				return 1;
			}
		}
	}
}
