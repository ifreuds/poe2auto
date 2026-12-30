# AutoCraft

A crafting helper for Path of Exile 2. Double-click `AutoCraft.exe` and pick what you want to craft:

- **Waystones & tablets**: crafts a whole stash tab, then sorts it into your tabs.
- **Gear rolling**: rolls one piece of jewellery, armour or a weapon with Chaos Orbs until a modifier you picked lands, and keeps a profit log.

No install is needed, it uses the .NET Framework that comes with Windows 10 and 11. The exe is not in the repository: double-click `build.bat` once to make it. Keep the `.json` files and the `fonts` folder next to the exe.

> **Clicks don't reach the game?** The game probably runs as administrator. Right-click `AutoCraft.exe`, then **Run as administrator**.
>
> **The app hides behind the game?** Set the game to Borderless or Windowed Fullscreen.

A full run does many actions from one key press. That breaks GGG's rule of one action per key press, so using it is at your own risk.

## First start

1. **Settings > Currency tab**: hover your currency tab in the game and press **F6**. If it is inside a folder, choose **In a folder** first and save the folder too.
2. Click **Check in the game**. The app opens the tab, hovers all 37 slots and tells you if one is in another place. It uses nothing. An empty slot can't be checked.
3. **Waystones > Setup** (or **Tablets > Setup**): save the tab with your items and one tab for each rule. F6 jumps to the next one by itself.
4. On **Craft**, choose **Try 3 first** and start.

Already used version 1.2 or older? Put the new files in the same folder, one last time. Your tabs, rules and filters are taken over, and the old files are kept as `waystone.json.old` and `tablet.json.old`.

### Updates

AutoCraft looks for a new version when it starts. If there is one, **Update to ...** appears on the first page. Click it: the app downloads the new version, checks it, closes and opens again. Your settings, rules and logs are never part of an update.

- **Settings > Updates** shows what is new, looks again, and can turn the check at start off. Nothing is installed without your click.
- The version before is kept in the folder `previous`, with a copy of your settings and logs. If an update fails, the old version is put back by itself.
- An antivirus can warn, because the app is not signed and replaces its own exe.

### One currency tab for everything

The currency tab is set once, in Settings, and every crafter uses it. The places of the slots are pre-set from a 1920x1080 screenshot and scaled to the height of your screen. Only 1920x1080 was measured, so on another size use **Show in the game** and **Check in the game** first. To change one slot, click it, hover it in the game and press F6. The big slot in the middle, for the item you roll, can be set in the same way. A white dot marks slots you set by hand, and **Use the pre-set position** takes it back.

The bag and the slots of a stash tab are worked out in the same way, and can be set by hand too.

### Keys

| Key | Action |
|-----|--------|
| **F6** | Save the position under the mouse |
| **F8** | Start, with 3 seconds to cancel |
| **F9** | Stop at once |

During a run the window gets out of the way and a small line at the top of the screen shows the progress. Clicks go through it.

## Waystones

It crafts a whole stash tab of waystones and sorts the results.

It counts your currency and reads every stone in the source tab. A line at the top of the screen shows the current step. Then it makes one full pass over the tab per currency, from the top-left slot to the bottom-right one:

1. Scroll of Wisdom
2. Orb of Alchemy (normal and magic stones only)
3. Exalted Orb, twice in a row on each stone (until it has 6 modifiers)
4. Vaal Orb

For each pass it right-clicks the currency in the currency tab, holds Shift, opens the source tab and clicks every stone. It does not click stones the game would refuse, such as an exalt on a stone with 6 modifiers.

To save time it waits for the result on every 10th stone only. Every stone is read once right before its Vaal Orb and once after it, so a lost click is noticed and repaired, and an unfinished stone is not corrupted. To wait for every stone, close AutoCraft and set `CheckEvery` to 1 in `waystone.json`.

At the end it moves every finished stone to the tab chosen by your sorting rules, in batches through your inventory.

Setup, once:

1. In the game, open the stash and your inventory, and keep the tab list open (pinned), so tab names stay in the same place.
2. In **Setup**, save the waystone tab and one tab for each rule. The folder of the last tab is used again, so you save it only once.
3. Choose quad or normal tab under **Slots in the tab**.
4. In **Sorting**, there is one rule each for T14, T15 and T16 to begin with. Add your own for good stones. A stone goes to the first rule it fits, and a stone that fits none stays where it is. Drag a rule, or use its arrows, to change the order. Pick modifiers with **Must have** and **Never**: prefixes are on the left, suffixes on the right. If a rule can never be used because a wider one stands above it, the app says so, and **Fix** puts it in the right place.
5. Test first: **Try 3 first** with **Craft only**. This corrupts 3 stones. Then **Sort only**. When both work, choose **Whole tab**.

Good to know:

- Currency comes only from the currency tab. Nothing that is already in your inventory is used or moved.
- Crafting does not need the inventory at all. Sorting carries stones through the free slots and skips the taken ones, so more free slots means fewer trips.
- Do not press Shift during a run: letting go of it can drop the currency from the cursor.
- Put the stones in without gaps, column by column from the top left. The first empty slot after them ends the reading, so the tab can be partly full. Turn on **Look for gaps** in Setup > Options if your stones have gaps.
- **Close gaps after sorting** (on by default) moves the last stones that stayed in the source tab into the empty slots before them. It does not run after a test with a stone limit.
- After a stop, put stones that are still in your inventory back into the source tab and press start again. It does only what is left. If it was stopped while sorting, it remembers how far the stones went and reads past the gaps.
- It stops on a stone of the wrong tier, a missing currency, a full target tab, a lost window focus, or any result it did not expect.
- Every Vaal result is added to `waystones.jsonl`, so you can see your real odds over time.
- If stones do not go into the target tab, change **Move items with** in Settings to `Ctrl+click`. With it, a stash affinity for waystones can send them to a different tab.

## Tablets

It works in two steps that have their own pages:

- **Good modifiers** decides the crafting: which magic tablets are worth a Regal Orb, and which start over with an Alchemy.
- **Sorting** comes after that: which finished tablets go to which tab, for which price.

### Quick setup

The easiest start: open **Quick setup with prices** on either page. Tick the suffixes that are worth something, set the lowest roll, and type what a magic tablet with it costs today (**Look up** opens that search on the trade site). **Fill in my lists** then makes:

- the good modifiers for that tablet type
- one filter for each suffix, with your price, in one tab
- one filter for each pair of your 5 most valuable suffixes, in a second tab, because a finished tablet has 2 suffixes

The price of a pair is only a guess, the two prices added up, and is marked with "about". Type a real price and it stays. You can open the quick setup again to change prices: your own filters and prices are not touched. Add good prefixes by hand, there are only a few.

### Chances

The app counts what every orb adds to a tablet, per tablet type and modifier (`tablet-rolls.json`, on your PC only). These are counts, so the file stays small. The first start with version 1.10 also reads the runs in `tablet.log`. The orbs are kept apart, because they don't show the same thing: a Regal or Exalted Orb is only used on tablets that already have a good modifier, and that one can't come again.

Next to your own numbers are estimates from [POE2_HTC](https://github.com/Dboire9/POE2_HTC) by Dboire9, with roll counts by Morce Faster (AGPL-3.0). They are not part of AutoCraft: the app reads them from that project's page when you open Chances, and keeps them on your PC for a week. The game does not publish real numbers. The suffixes of Abyss, Breach, Delirium and Expedition are rough, worked out from tablets for sale. Nothing on this page changes what gets crafted.

### Good modifiers

Click a tablet type and add the modifiers that make it good. Prefixes are on the left, suffixes on the right, and the slider sets the lowest roll. For example, for Ritual: a high omen chance, or additional rerolls. A type without good modifiers is not crafted.

One pass over the tab per currency:

1. Scroll of Wisdom on unidentified tablets
2. Orb of Transmutation on white ones
3. Orb of Augmentation on magic ones with 1 modifier, but only if the tablet can still become good. If only suffixes are good and the first modifier is a bad suffix, the augment is skipped.
4. Regal Orb on the good ones
5. Exalted Orb on those, to reach 4 modifiers
6. Orb of Alchemy on the bad ones: 4 new modifiers, the old ones are lost

**Good with** asks for one good modifier, or for a good prefix together with a good suffix. **Alchemy on every one** skips the check. Every tablet is read right before and right after each click, because the next step depends on it.

### Sorting

A filter collects finished tablets for one price in one tab:

- **Wanted modifiers**, with a lowest roll if you want one. **Use my good modifiers from crafting** fills them in. Without any, the filter takes every finished tablet of its type that fits no better filter, for example as a "Rest" tab.
- **Needs**: any one of them, a prefix and a suffix, or a number of them.
- **Never**: a tablet with it does not fit.
- **Price**, in chaos, exalted or divine: typed in by hand and saved with the date and the league. If a tablet fits several filters, the highest price wins. Prices in different currencies are compared with the rates of the in-game currency exchange. Prices older than 7 days or from another league are marked as old.
- **Look up price** opens the trade site in your browser, filled in with the tablet type, the uses left and the modifiers with their lowest rolls. The app itself never asks the site for anything.
- The league comes from a list (the public feed of the currency exchange), or type the name of a private league. It counts for every crafter and is also in **Settings**.

**Few uses left** (last row on the Sorting page): tablets with fewer than 10 uses get no currency. They stay in the tablet tab or go to a junk tab, and you can change the number.

Tablets that fit no filter stay in the tablet tab. **Close gaps after sorting** (on by default) moves the last of them into the empty slots, but not after a run with a tablet limit. Unique tablets are left alone, and corrupted ones are not crafted.

Filters from before version 1.5 are taken over: the modifiers that were worth a Regal become the good modifiers, and old prices stay in exalted.

4 modifiers need the atlas passives Environment of the Exceptional and Divine Power.

**Setup** works as for waystones. The currency tab and the bag are shared, so only the tablet tab and the target tabs are missing.

**Test first:** the limit starts at 5 tablets. Use cheap ones, run **Craft only**, check them, then **Sort only**. The limit counts tablets that still need work, so pressing start again takes the next 5. Choose **Whole tab** when it works. Everything is written to `tablet.log`.

The modifier list is `tablet-mods.json`, from the game data of version 1.0.1.2.2. Keep it next to the exe.

## Gear rolling

Rolls one item with Chaos Orbs and stops the moment a modifier you want lands. A Chaos Orb takes one random modifier away and adds a new one.

1. Put a rare item in the big slot in the middle of the **currency tab**. The app never leaves that tab.
2. On the start page, choose **Auto detect the item** (or press F8): with the currency tab open, it moves the mouse to that slot and copies the item without clicking. The app then shows the item with its stats and modifiers, much like the game does. Or choose **Choose a base**: pick type and base from the list and type the item level. Armour is split into Str, Dex, Int and their mixes, and wands and staves by their element, because each has its own modifiers.
3. **Add prefix** or **Add suffix** opens the list of modifiers for this type. What your item can't roll is muted, with the reason next to it.
4. Move the slider to ask for a better tier, or open **Show all tiers** and click one. T1 is the best. One hit is enough to stop.
5. The top of the page shows the **expected cost** of a hit, in orbs and in Divine Orbs. Every modifier shows its own odds.
6. Choose the orb and how many it may use, then press **F8**.

**Prices** are all shown in one unit. The two coins at the top right switch between divine and chaos.

**Weights** are shown for every modifier and every tier: the weight itself, the total on that side, and the chance among prefixes or suffixes only and among all modifiers. `~` marks an estimate from a similar item type. Click a modifier, or the arrow next to it when you pick one, to see its tiers.

**The odds** come from community weights on poe2db, because the game does not publish any. For swords, axes, claws, flails, shields, traps and Str/Dex/Int armour nobody has, so the app takes them from similar items and says that it is an estimate. A modifier without any weight shows "not available". The calculation follows the rules of a Chaos Orb: it takes away one random modifier that is not fractured, then adds one that fits the free side, the item level and the groups already on the item. Greater and Perfect orbs leave out tiers below modifier level 35 and 50, but never the best tier an item can have.

**Modifiers** is the library: the normal modifiers of the type with all tiers, item levels and weights, and what comes from essences, alloys, bones (desecrated), bloodmarks, runes, corruption and more. Only the normal ones can be picked for rolling.

**It stops when** a wanted modifier lands (it looks twice), the orbs run out, the limit is reached, you press F9, or something is wrong:

- After each click it waits until the item is different before it clicks again. So a hit can't be rolled away by a click that was already on its way.
- If nothing changes, it counts the orbs. That tells a lost click from a roll that gave exactly the same modifier and value. It goes on after the first and the second time, and stops at the third in a row.
- It uses nothing if the item is of another type, not rare, corrupted, too low in item level for all your picks, or already has what you want.

**The log** keeps every item: base, orbs used, time, how it ended, the exchange rate at that moment, and how many orbs the odds expected. After a run, type the base cost and the price and choose **Not sold yet**, **Sold** or **Kept or junk**. Until then the entry says "Input missing" and is left out of the profit. An item that goes on in the crafting log has its prices there, so it is not asked for or counted twice. Going on with the same item continues its entry.

The rate comes from the public data of the in-game currency exchange, once per hour. Click the rate at the top right to choose your league or type your own rate. The league is shared with the other crafters. A private league has no public rate, so type it.

Settings are in `jewel.json`, the log in `jewel-log.json`. Both stay on this PC. Types, bases and modifiers are in `gear-data.json`, from the game data of version 1.0.1.2.2. After a game update, make it again with `tools/make-gear-data.py`. Weights and the other modifiers are in `gear-library.json`, made with `tools/make-gear-library.py` from poe2db. That file is under CC BY-NC-SA 3.0, like its source. Pictures of bases are downloaded when a page shows them and kept in `icons`.

### Crafting log

Gear rolling > Crafting log keeps what happens to an item after rolling. Start a new item, or press "Keep crafting, log the steps" on a rolled one, which brings its base cost and orbs along.

- **F7 is the main way.** Use a currency in the game, hover the item and press F7. The app copies the item once per press, compares it with the step before and shows what came, went or changed. Each step keeps its own copy of the item; click a step to see it.
- The app then lists only what can make that change. A magic item that goes from one to two modifiers gets the augmentation orbs, never a Regal Orb. If only one material fits, it is filled in. You can also choose later.
- A step can hold many orbs, for example 150 Chaos Orbs. Omens that fit the change are one click away.
- Everything also works by hand: the last combinations with one click, or "All materials" with a search. "Other cost" is for everything else.
- Prices come from the in-game currency exchange when a step is logged, and can be typed over. The bar at the bottom adds up the item, the rolling and all steps. Set the price and the status (for sale, sold, kept, failed) to see the profit.

The rules for what fits are in `Fit.cs`. The ? next to a page's title opens a short guide.

The log is in `craft-log.json`, the last known prices in `prices.json`, both only on this PC. The list of materials, `materials.json`, comes from the game data; make it again with `tools/make-materials.py`.

The older window for amulets still opens with `AutoCraft.exe /gear`.

## Market prices

Prices of everything on the currency exchange, plus uniques and tablets, in chaos, divine or exalted. Search, pick a kind, click a title to sort. Click an item for its last 7 days.

- **Star**: pins an item, so its price stays in the menu.
- The list is new every hour. The last one is kept as `market.json.gz`, so it also opens without internet.
- Exchange prices are what players really paid, from GGG's public trade history. Prices of uniques and tablets are asking prices from [poe.ninja](https://poe.ninja). A price with few trades or few items on sale is marked, because it can be off.
- Rare gear and waystones have no price here, because each one is different.
- `.github/workflows/market.yml` makes the list on GitHub once an hour and puts it on the branch `market-data`. The app only reads that one file.

## Rebuilding from source

Edit the `.cs` files, then double-click `build.bat`. It compiles with the C# compiler that ships with Windows, so Visual Studio is not needed. `AutoCraft.exe /old` still opens the old windows for everything.

### Handing out a new version

Raise `Version` in `Hub.cs`, write what is new in `notes.txt` (one line each) and merge to `main`. GitHub builds and tests it on Windows and publishes it, and every copy of the app then offers it.

## Credits

Game data and icons belong to Grinding Gear Games. Modifier lists are made with data from [RePoE](https://github.com/repoe-fork/repoe-fork.github.io) and [poe2db](https://poe2db.tw/) (CC BY-NC-SA 3.0), and the older amulet list partly from poe2db or [Craft of Exile](https://www.craftofexile.com/). The font is Geist (SIL Open Font License, see `fonts/LICENSE.txt`).

## Note

Automating input in an online game may violate its Terms of Service and can risk account penalties. Use at your own discretion.
