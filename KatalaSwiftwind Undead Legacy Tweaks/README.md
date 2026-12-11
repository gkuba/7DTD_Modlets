# KatalaSwiftwind Undead Legacy Tweaks

Small tweaks for Undead Legacy. Made for 7 Days to Die V2.6 with Undead Legacy 2.7.

## What it changes
Each feature below can be turned off. XML tweaks: delete or comment out that part of the file named. DLL features: set `enabled="false"` in `Settings.xml` and restart the server.

| Feature | Type | Turn it off |
|---|---|---|
| Vehicle cargo capacity +50% | XML | Delete the vehicle block in `Config/items.xml` |
| Night vision goggles no longer reduce stealth | XML | Delete the goggles block in `Config/items.xml` |
| Charge scales with quality (flashlight, miner helmet, energy weapons) | XML | Delete those blocks in `Config/items.xml` |
| Storage broadcast range 10.5 to 15 | XML | Delete the block in `Config/entityclasses.xml` |
| Level bonus extended to level 200 | XML | Delete `Config/buffs.xml` |
| Fist weapons take club spikes, chain and serrated blade | XML | Delete `Config/item_modifiers.xml` |
| Better wood processing: Carpenter T1 2 planks per log, powered Sawmill 4/7/10 planks per log (tier 1/2/3), 2 s plank crafts, 5-plank frame upgrades | XML | Delete `Config/recipes.xml` and `Config/blocks.xml` |
| All craft times -50% | XML | Delete the `KatalaSwiftwind Craft Time` block in `Config/entityclasses.xml` |
| Charismatic Nature buffs also apply to you (regen, damage, resistance, loot; the +5 attributes node is in QoL Expanded) | XML | Delete the `KatalaSwiftwind Charisma ... self` groups in `Config/buffs.xml` |
| Fuel Saver | DLL, server | `FuelSaver enabled="false"` in `Settings.xml` |
| Shared Research | DLL, server | `SharedResearch enabled="false"` in `Settings.xml` |
| Clear Quest Fix | DLL, server | `<ClearQuestFix enabled="false" />` in `Settings.xml` |
| Animal Hide carry weight 1.00 to 0.10 (forge weight unchanged) | XML | Delete the Animal Hide line in `Config/items.xml` |
| Player weight limit +200 (300 to 500) | XML | Delete the `KatalaSwiftwind Carry Weight` block in `Config/entityclasses.xml` |

- Player weight limit: +200 (300 to 500).
- Vehicle cargo capacity: +50% for every vehicle.
- Night vision goggles no longer reduce stealth.
- Charge scales with quality for the flashlight, miner helmet and energy weapons.
- Storage broadcast range for crafting: 10.5 to 15.
- Level bonus extended: Undead Legacy gives +0.5 max health and +0.5 max stamina per level up to level 100 (+50 each). This continues the same rate from level 101 to 200, for +100 each at level 200.
- Fuel Saver: forges, furnaces, kilns and other fuel stations switch themselves off when they have nothing to do.
- Shared Research: allied party members share their researched Undead Legacy tech.
- Animal Hide: carry weight 0.10 instead of 1.00, so hides no longer fill your carry capacity; the weight the forge uses is unchanged.

## Fuel Saver
A fuel-burning workstation (forge, furnace, kiln, chemistry station and the other fuel stations) is a waste of fuel when it is lit but has nothing to do. When the crafting queue is empty and there is nothing left to smelt, the station waits a few seconds and then the fire goes out. To use it again, light it as usual.

- A station a player has open is never touched.
- Electric stations are never touched (they do not burn fuel).
- The campfire is left alone by default.
- Optionally the fire also goes out when the output slots are full, because the station cannot make progress then.

Settings in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Settings.xml`, in the `FuelSaver` line:

| Setting | Default | What it does |
|---|---|---|
| `enabled` | `true` | Turn the feature on or off. |
| `delaySeconds` | `30` | Seconds the station must be idle before the fire goes out. |
| `includeCampfires` | `false` | `true` also switches off campfires. |
| `turnOffWhenOutputFull` | `false` | `true` also switches off a station whose output slots are all full. |
| `logging` | `false` | `true` writes a line to the log each time a station is switched off. |
| `<Exclude name="..." />` | none | Block names that are never switched off. Add one line per block inside `FuelSaver`. |

## Shared Research
Every 5 seconds the server looks at each party. If every member is also a mutual ally of every other member, the server takes all the Undead Legacy research nodes any member has learned and gives the missing ones to everyone in the party. Research costs are never paid twice, and nothing is ever taken away. If even one pair of members is not mutual allies, the whole party is skipped.

How to use it: add each other as allies (the other player must accept), form a party, wait 5 to 10 seconds. Players don't install anything.

In-game messages (HUD tooltips, not chat). Research names are Undead Legacy's own names in the server language:

- `Party research synced: Windfall, Copper Tools, Iron Tools (14 in total)`: you received research (up to 3 names, then the total).
- `Party research shared with your party: Workbench, Forge`: you gave research to teammates.
- `Party research paused: A and B are not mutual allies`: sent to every member once when the party forms or changes, and again after the check passes and fails again.

Files, inside the mod folder:

- `Data/<world>_<save>/<player id>.txt`: per player, the research nodes they have ever had (only added to, never removed). After a reconnect it is used to give back anything the player lost. Safe to delete; you only lose that restore.
- `Logs/KatalaTweaks.log`: timestamped log for both features, rotates to `.old` at 2 MB.
- Messages follow the server language (`Language` in `serverconfig.xml`). The texts can be changed in `Config/Localization.txt`.

Nothing is added to the save file except Undead Legacy's own research values. There are no custom network packets, so clients stay compatible.

Settings in `Settings.xml`, in the `SharedResearch` line:

| Setting | Default | What it does |
|---|---|---|
| `enabled` | `true` | Turn the feature on or off. |
| `checkIntervalSeconds` | `5` | How often parties are checked. |
| `restoreFromHistory` | `true` | Give back research from the history file after a reconnect. |
| `logging` | `true` | Log shares, blocked parties and restores. |

Safeguards:

- Sharing only happens inside a party, and only when every pair of members are mutual allies (both sides have the other as ally). One bad pair stops the whole party; nobody gets anything.
- Only the union of researched nodes is shared. Costs are never charged, and research is never taken away.
- Only Undead Legacy's own research values are set, the same ones the research window sets. Nothing custom is saved in the world. If you remove the mod, the research already given stays as normal progress.
- The history file is only added to, only written on the server, and only once a player owns at least one node. It is safe to delete; you only lose the restore after a reconnect.
- Players without a saved profile are skipped. Joins, leaves and party changes are handled, and the "paused" message is sent once per party and sent again after a change.
- Messages follow the server language, with English as the fallback.
- An error in one player or one party is logged and the rest carries on. If the feature itself fails, it switches itself off and logs why; the server keeps running. The check only runs on the server, never on a client.

**If the Ally Party Research mod (`ZZZ_UL_AllyPartyResearch`) is also installed**, Shared Research switches itself off and says so in the log, so research is not shared twice. Delete that mod's folder to use this one.

## Clear Quest Fix
Sometimes a clear quest cannot be finished because the last room's sleepers never spawn, so nothing is left to kill and the quest never completes. Every 5 seconds the server looks at the POIs of active clear quests. When the last room sits untriggered while a player of the quest is inside the building, it waits and then wakes the room so its sleepers spawn; you still have to kill them. If a woken room still has nothing that exists to kill, it is marked cleared after a second wait. The waits grow with the POI's difficulty tier (1 to 6) and only count while a quest player is inside. Server only: players need nothing.

Waits (real seconds) are in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/ClearQuestFix.xml`: `TriggerAfter` (default 180 to 360) and `ClearAfter` (default 240 to 600), plus `ScanEverySeconds` and `Verbose`. Missing values keep the defaults. Console commands on the server: `cqf` shows what each watched POI looks like, `cqf reload` re-reads `ClearQuestFix.xml`, `cqf verbose [on|off]`, `cqf trigger <tier|all> <seconds>` and `cqf clear <tier|all> <seconds>` change a wait until the next restart. Actions are logged to `Logs/KatalaTweaks.log`. Turn it off with `<ClearQuestFix enabled="false" />` in `Settings.xml`. Don't run it together with Bio's "Clear Quest Fix" mod.

## Storage broadcast range
The range is how far from a workstation your crafting can pull items from storage, in blocks.

- Undead Legacy default: 10.5
- This mod: 15
- Broadcast Radio belt mod: adds on top of the base, +1 at quality 1 up to +9 at quality 90.
- With this mod and the radio: 16 to 24. With the Undead Legacy default and the radio: 11.5 to 19.5.

To use a different base range, change the `15` in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/entityclasses.xml`. The radio's bonus is added to whatever you set.

**Performance:** a bigger range means the game has to search more space for storage containers every time crafting checks what you have, and the area grows with the square of the range. Very large values, especially with a radio and a base full of containers, can cause stutter or lag when opening workstations and crafting. That is why this mod stops at 15 and not higher. If you raise it, go up in small steps and watch how the server and your game behave. If it gets laggy, lower it again.

## Level bonus
Undead Legacy gives +0.5 max health and +0.5 max stamina per level, up to level 100. This mod continues that from level 101 to 200, so the total is +100 each at level 200. It adds a second effect group and leaves Undead Legacy's own files alone. You don't need to change anything here, but if you want to, edit `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/buffs.xml`:

- Rate per level: the `0.5` on the `multiply` line. `1` gives +1 per level (the vanilla rate).
- Cap level: the `200` in the `GT` requirement. Also change the `value="100"` on that same line to the new cap minus 100 (for a cap of 150, use `50`).
- Leave the two `100`s in the `add -100` line and the `LTE` requirement alone. That is where Undead Legacy's own bonus stops and this one starts.

## Charismatic Nature buffs for you
The five Charismatic Nature skill nodes only buff nearby allies and party members. This mod gives the health regeneration, damage, physical resistance and loot nodes to you as well. It adds one effect group per node to the player's always-on buff `buffStatusCheck01` in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/buffs.xml`, active while you have the node (setup after "UL Self-Buffs" by Wolfnacht, Nexus 13644). The +5 to all attributes node needs code, so it lives in QoL Expanded (`SelfAttributes` in its `Settings.xml`). To remove one, delete its `KatalaSwiftwind Charisma ... self` group.

## Player carry capacity
This mod adds 200 to the player's weight limit (`StatWeightMax`), so a limit of 300 becomes 500. Change the `200` in the `KatalaSwiftwind Carry Weight` block of `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/entityclasses.xml` to use another amount. Gear, perks and steroids add on top as before.

While you ride, your carried weight counts as used space in the vehicle's cargo, so the vehicle's capacity has to stay above yours. Free space left with 500 carried and the +50% vehicle cargo below (base x 1.5 minus 500):

| Vehicle | Base | With +50% | Free at 500 |
|---|---|---|---|
| Bicycle, Gokart, Gyrocopter Basic | 400 | 600 | 100 |
| Dirt Bike, Motorcycle | 500 | 750 | 250 |
| Minibike | 600 | 900 | 400 |

With the Undead Legacy default (300 carried, no bonus) the bicycle has 100 free, so the smallest vehicles keep that and larger ones get more.

## Vehicle cargo capacity
Every vehicle's cargo capacity (the weight its storage can hold) is raised by 50%. The `0.5` in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/items.xml` is a percentage added to each vehicle's own capacity: `1` would be +100% (double), `0.5` is +50%, `2` is +200%. The percentage applies to the total, so the bonus from cargo mods is raised too. Drones are not changed.

## Night vision and stealth
Undead Legacy gives the night vision goggles a light value of 0.4. That counts as light on the player, so wearing them makes zombies notice you more. This mod sets it to 0 in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/items.xml`. The goggles' own light and screen effect stay as they are. To put it back, delete that block or set the value to `.4`.

## Charge by quality
These items used to hold the same charge at every quality. Now it rises with quality, between two numbers in `ZZZ KatalaSwiftwind Undead Legacy Tweaks/Config/items.xml` (charge at quality 1, then charge at quality 90):

- Flashlight and Miner Helmet: 500 to 1000. 500 is the old fixed value, so quality H holds what it always did and S holds double.
- Stun batons, electro blades and Hector's Wrath: 50 to 100. 50 is the old fixed value, so quality H is unchanged and S holds double. Their +20% charge bonus still applies.

Change the two numbers on each `set` line to adjust it. The night vision goggles have no quality, so they keep 500, and the helmet lamps already scale.

## Credits
Clear Quest Fix is based on Bio's mod [Clear Quest Fix](https://www.nexusmods.com/7daystodie/mods/12606).

## Install
Server only: players don't need to download it. Version 1.1 adds a DLL, so a server restart is needed after installing or changing `Settings.xml`.

1. Copy the `ZZZ KatalaSwiftwind Undead Legacy Tweaks` folder into the server's `Mods` folder.
2. Keep the folder name. The `ZZZ` makes it load after Undead Legacy.
3. Restart the server.

## Building from source
The code is in `Source/`. `dotnet build -c Release` in that folder writes `KatalaSwiftwind_UL_Tweaks.dll` into the mod folder. Set `GamePath` if the game is not in the default location.

For single player, put that folder in your game's `Mods` folder.
