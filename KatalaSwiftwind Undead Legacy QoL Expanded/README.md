# KatalaSwiftwind Undead Legacy QoL Expanded

Quality-of-life additions for Undead Legacy that need files on the player's side (a DLL, UI layout or assets). Anything that is only XML on the server stays in the Tweaks mod; the client-side things we build go here, in one mod.

Made for 7 Days to Die V2.6 with Undead Legacy 2.7.

## Features
- **Data Info Display:** shows what a book or magazine turns into when scrapped. A block in the item info window shows the research data icon with the amount next to it, under "You will receive it after disposal:".
  - The icon comes from the item's `ScrapMaterial`: `matResearchTools` is the `ulmResourceResearchTools` icon, `matResearch` is `ulmResourceResearch`.
  - The amount is the item's weight times the stack size, divided by the weight of one research item (rounded down). A book weighing 250 that scraps into Engineering Research, where one research item weighs 2, shows 125.
  - Items that don't scrap into research show nothing extra.
- **Stats row:** a "Stats" row under Craft / Favorite / Pin in the station recipe windows (powered stations too). It shows a card laid out like Undead Legacy's item info window for what the selected recipe makes, in place of the ingredients list: a Mods row (where the item has mod slots), every stat row with its bar, then Repaired with, Crafted, Material and Recyclable where they apply, and the description at the bottom. Click it again to go back: while the card is showing the row reads "Ingredients", otherwise "Stats", so it always names what a click switches to.
  - If you wear or hold something the result can be compared with (armour in the same slot, or the weapon or tool in your hands), the card shows the difference like the item info window does: green for better, red for worse. With nothing to compare it shows the plain stats.
  - The row appears only when the result has stats: weapons, armour, tools, food, drinks and weapon/armour mods. Resources and plain blocks get no row. It uses Undead Legacy's own stat list (`ui_display.xml`) for the item, so the numbers match the item info window.
  - For items with quality the card follows the quality level shown in the window.
- **Upgrade stats:** a book button next to the pin button in the Maintenance Station upgrade window. It replaces the ingredient list with a table of the item's current stats next to its stats after the upgrade (green for better, red for worse, with the difference in brackets, plus the mod slots); the "Upgrade cost" header reads "Upgrade stats" while the table shows. Click it again to get the ingredients back. The upgraded copy is built the way Undead Legacy does it: quality plus the upgrade step, up to 90.
- **Scope fixes** (client side only, nothing for the server to know about): three fixes for Undead Legacy's picture-in-picture scopes. Each is patched separately; if Undead Legacy changes and one can't be applied, the log says which one is off and the others still work.
  - *Night exposure:* the scope camera gets the player camera's post-process volumes, so brightness no longer goes wrong at night.
  - *Middle click zoom:* with a scope, middle click steps the scope's own zoom and no longer changes your normal field of view.
  - *Vanishing zombies:* at high magnification, things hidden by Undead Legacy's culling inside the scope's view are shown again. Only active when the scope's field of view is under 30 degrees.
- **Party name tags:** each party member shows "Name · distance" above their head at any range (vanilla shows a distance marker only within 20 m, with no name). The text uses the member's party colour, fades near the crosshair and almost disappears while you aim, and replaces the vanilla white name over party members. Players outside your party keep the vanilla name. Compass and map markers are unchanged. The range and position come from `Config/nav_objects.xml`; the DLL adds the name.
  - **Party colours:** members get the Dracula theme colours (purple for the first party slot, then green, cyan, yellow, pink, orange, red, white) instead of the game's eight, which include dark browns. This also colours their map and compass markers. Turn it off with `dracula="false"` in `Settings.xml` in the mod folder and restart the game.
  - Don't run it together with the "Party Name Tags" mod (NRB): both change the same marker. Remove that one.
- **Broadcast Storage use** (client side; each can be switched off in `Settings.xml` under `Features`, then restart the game): uses the containers Undead Legacy already finds for crafting.
  - *Upgrades and repairs:* when your belt and backpack are short, block upgrades and repairs take the rest from Broadcast Storage.
  - *Wire tool:* takes Scrap Wires from storage when you have none on you.
  - *Lights:* torches, candles and lanterns recharge from storage when you aren't carrying their fuel.
- **Stash Radar** (client side; switch off with `StashRadar="false"` in `Settings.xml` under `Features`): type an item name in the inventory search box and press Enter. Every broadcasting storage container in range that holds the item gets a green marker with the item name and count. The markers stay while the inventory is open and for 20 seconds after it closes; opening a marked container removes its marker. Locked containers count only if you may open them. Don't run it together with Bio's "Stash Radar" mod.
- **Priority Queue** (client side; switch off with `PriorityQueue="false"`): hold Shift when you start a craft, a scrap or a repair at a workstation, and that job goes to the front of the queue instead of the back. Works on Undead Legacy's powered stations too. If the queue is full the job is queued normally. Don't run it together with Bio's "Priority Queue" mod.
- **Honk to Open** (client side; switch off with `HonkToOpen="false"`): sound a vehicle's horn and the doors within 10 blocks open; honk again to close them. Only doors you could open yourself: your own or code-entered doors, doors on your land claim, and trader gates while the trader is open. Powered doors are not included. Don't run it together with Bio's "Honk To Open" mod.
- **Quick Move** (client side; switch off with `QuickMove="false"`): hold Alt and scroll the mouse wheel over an item slot to move items one at a time between that slot and your cursor (wheel down picks up, wheel up puts down). Ctrl+Alt moves ten at a time. Hover a slot and press a toolbelt key to swap it with that toolbelt slot. Works on the backpack, toolbelt, containers, vehicle storage and workstation slots; trader and equipment slots and the plain wheel are untouched. Console: `move bulk <n>` sets the Ctrl+Alt amount, `move invert` swaps the wheel direction. `Config/XUi/controls.xml` turns on wheel events for the toolbelt and workstation slots. Don't run it together with Bio's "Quick Move" mod.
- **Broadcast Storage on by default** (switch off with `BroadcastDefault="false"`): every wooden chest, secure or signed container you place starts with Undead Legacy's Broadcast Storage switched on. Placing runs on your game, so this is a client feature (it was in Tweaks first, where it only worked in single player). You can still switch Broadcast off per container.
- **Self attributes** (switch off with `SelfAttributes="false"`): the Charismatic Nature "+5 to all attributes" skill node also applies to you, not only to allies in range (a patch on the skill-level calculation and the skill-tree window, after "UL Self-Buffs" by Wolfnacht, Nexus 13644). The other four Charismatic Nature buffs are XML in the Tweaks mod.

## Equipment balance
Our own take on the ideas in ULR Equipment Balance (vehicle changes left out). XML in `Config/` plus one small DLL part.
- **Combat armour** (the 16 Undead Legacy sets): one more mod slot at every grade, 2 to 7 instead of 1 to 6. Santa hat also gets one more; night vision goggles and the helmet light get 1 slot.
- **Backpacks and thermal clothing** (T1 to T3): 2 mod slots at every grade.
- **Mods that fit together:** Rad Remover no longer blocks The Hunter or Exotic Alloy. Each armour mod box blocks only a second copy of itself, not every other box.
- **Cooling Mesh and Insulated Liner** fit thermal clothing only, and one of each can be fitted together.
- **Pockets:** Simple and Cargo pockets are researched at the tier 1 research station with general research data and fewer materials. The military pockets follow the Cargo pocket in the research tree; Triple pockets need the tier 2 station. Simple and Cargo pockets get their own, cheaper upgrade costs.
- **Military Quintuple Pockets:** a new pocket after the quad pockets (+40 to 50 carry capacity). Research at the tier 3 station, craft at the Tailor's Station.
- **Older items:** items saved before this mod keep the slot count they were made with. The DLL gives backpacks and thermal clothing their second slot when they load. Combat armour that already exists keeps its old slot count; new pieces get the extra slot. Thermal mods already fitted to combat armour stay where they are.

Install it on the server and every player, like the rest of this mod.
- **Starter class and starter dyes:** changes to Undead Legacy's starter bag.
  - Adds a one-time **Class Token**. Craft it in your inventory into one class coin (Enforcer, Specialist, Assault, Scout or Recon), then use the coin to receive that class's starter gear: a weapon, ammo, food, water and bandages. The icons are recoloured: token violet, Enforcer blue, Specialist green, Assault orange, Scout purple, Recon cyan.
  - Removes the Makarov pistol and 9mm ammo from the bag; the Recon class gives a pistol and 9mm instead.
  - Adds 1 to 2 random dyes (white, brown, red, orange, yellow, green, blue, purple, black or pink) to the bag. To change the amount, edit `count="1,2"` in `Config/loot.xml`.
  - Don't run it together with the "UL StarterClass" mod from Nexus (12955): this replaces it, and both together would give two tokens.
- **Extra dyes:** 14 extra dyes: the Dracula theme colours (red, orange, yellow, green, blue, cyan, purple, pink, black, grey, white), Royal Purple, True Black and Deep Red. Each is crafted at the tailor station (needs paint and a dye plant) and fits weapons, tools, vehicles and drones. Same dyes and names as the separate "KatalaSwiftwind Undead Legacy Extra Dyes" mod: don't install both.
- **Character preview by default:** the character window opens on your character preview (the 3D model) instead of the outline with core stats. The preview and outline buttons still work during that visit, and the next time you open the window you get the preview again. Switch it off with `CharacterPreview="false"` in `Settings.xml`.

## Install
Server and every player: copy the `ZZZ KatalaSwiftwind Undead Legacy QoL Expanded` folder into `Mods`. The server sends the window layout and the DLL on each player's machine fills it in. A player without the DLL sees nothing different.

Keep the folder name. The `ZZZ` makes it load after Undead Legacy. EAC must be off, as for any mod with a DLL.

## Build
Run `dotnet build -c Release` from `Source/`. It builds the DLL into the mod folder and references the game's own DLLs; pass `-p:GamePath=...` if the game is not at the default path.

## Credits
Stash Radar, Priority Queue, Honk to Open and Quick Move are based on Bio's mods: [Stash Radar](https://www.nexusmods.com/7daystodie/mods/12411), [Priority Queue](https://www.nexusmods.com/7daystodie/mods/12337), [Honk To Open](https://www.nexusmods.com/7daystodie/mods/12374) and [Quick Move](https://www.nexusmods.com/7daystodie/mods/12375).
