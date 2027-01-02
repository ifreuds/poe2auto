# AutoCraft

A crafting helper for Path of Exile 2. Double-click `AutoCraft.exe` and pick what you want to craft:

- **Waystones**: crafts a whole stash tab, then sorts it into your tabs.
- **Tablets**: finds out what crafting is worth with your prices, then crafts and sorts one tab.
- **Chaos rolling**: rolls one piece of jewellery, armour or a weapon with Chaos Orbs until a modifier you picked lands, and keeps a profit log.
- **Mod book**, **Crafting log**, **Tablet chances**, **Price check** (F10 by default), **Market prices** and **Stash search (Regex)** (builds, saves and copies texts for the search box of the game's stash).
- **Quick wheel** (F4 by default, or a mouse button): opens around the mouse over the game. Hold the key, move to a name and let go. It fills in a saved search or sends one chat command such as `/hideout`. A shortcut can also have a key of its own, which does it at once without the wheel. Set it up on the page Quick wheel.

The menu on the left is on every page. The button next to "AutoCraft" folds it to small pictures.

No install is needed, it uses the .NET Framework that comes with Windows 10 and 11. The exe is not in the repository: double-click `build.bat` once to make it. Keep the `.json` files and the `fonts` folder next to the exe.

> **Clicks don't reach the game?** The game probably runs as administrator. Right-click `AutoCraft.exe`, then **Run as administrator**.
>
> **The app hides behind the game?** Set the game to Borderless or Windowed Fullscreen.

A full run does many actions from one key press. That breaks GGG's rule of one action per key press, so using it is at your own risk.

## First start

1. **Settings > Currency tab**: hover your currency tab in the game and press **F6**. If it is inside a folder, choose **In a folder** first and save the folder too.
2. Click **Check in the game**. The app opens the tab, hovers all 37 slots and tells you if one is in another place. It uses nothing. An empty slot can't be checked.
3. **Waystones > Setup** (or **Tablets > Setup**): save the tab with your items, and for waystones one tab for each rule. F6 jumps to the next one by itself.
4. On **Craft**, choose **Exact amount**, type 5 and start.

Already used version 1.2 or older? Put the new files in the same folder, one last time. Your tabs, rules and prices are taken over, and the old files are kept as `waystone.json.old` and `tablet.json.old`.

### Updates

AutoCraft looks for a new version when it starts. If there is one, **Update to ...** appears in the menu. Click it: the app downloads the new version, checks it, closes and opens again. Your settings, rules and logs are never part of an update.

- **Settings > Updates** shows what is new, looks again, and can turn the check at start off. Nothing is installed without your click.
- The version before is kept in the folder `previous`, with a copy of your settings and logs. If an update fails, the old version is put back by itself.
- An antivirus can warn, because the app is not signed and replaces its own exe.

### One currency tab for everything

The currency tab is set once, in Settings, and every crafter uses it. The places of the slots are pre-set from a 1920x1080 screenshot and scaled to the height of your screen. Only 1920x1080 was measured, so on another size use **Show in the game** and **Check in the game** first. To change one slot, click it, hover it in the game and press F6. The big slot in the middle, for the item you roll, can be set in the same way. A white dot marks slots you set by hand, and **Use the pre-set position** takes it back.

The inventory and the slots of a stash tab are worked out in the same way, and can be set by hand too.

### Keys

| Key | Action |
|-----|--------|
| **F6** | Save the position under the mouse |
| **F8** | Start, with 3 seconds to cancel |
| **F9** | Stop at once |
| **F7** | Save the item under the mouse to the crafting log |
| **F10** | Check the price of the item under the mouse: inventory, stash, or worn |

Every key can be changed under **Settings > Keys and speed**: click it and press the new one, alone or with Ctrl, Alt or Shift.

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
5. Test first: **Exact amount** 5 with **Craft only**. This corrupts 5 stones. Then **Sort only**. When both work, choose **Auto detect**.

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

One list for each kind of tablet. A run uses only the list you open.

1. **Good modifiers**: mark what sells with one click. **Top** sells well alone, **Good** is worth more together, **With others** counts only when a Top or Good one is on the same tablet. Everything without a mark is ignored. Point at a line to see the full modifier. Click the roll range of a marked modifier to split it into two groups, for example 35-59% and 60-70%. Both count, and each has its own price. **Base prices** at the bottom are the lowest prices of a normal, magic and rare tablet with 10 uses; step 3 uses the same ones. The column **Price alone** shows what one modifier is worth (**Chance** shows how often it comes): the magnifier opens a trade search for a magic tablet with only that modifier, with a roll in the upper half, and keeps the price you type. Green sells for more than a normal tablet. A low price alone says little, because some only pay next to others. **Add a combination** saves a combination you found on the trade site: click its modifiers, type a lowest roll if it matters, and the price. It needs no marks. A tablet with all of them counts as good when the price is above a normal tablet.
2. **Craft and sort** (F8): the app reads the tab until a few empty slots in a row (it knows the gaps of its last sort and reads past them), crafts the tablets of this type, and puts them in groups inside the same tab, column by column. A group is every tablet with the same marked modifiers. Groups with your price are ordered by it. For the others the app uses the prices of the combinations inside them and your marks, so the best ones still lie in front. Inside a group the highest rolls come first, and rarer modifiers count more. **Automatic** starts a new column for each group when there is room, or leaves one empty slot between groups when the tab is full.
3. **Price what came out**: only the combinations you really have, the most promising first. **Trade search** opens the trade site in your browser, filled in with the modifiers and the lowest roll of the group. Type the price you see, in chaos, exalted or divine. The app remembers it for the next run. Under each combination it says what your other prices already tell: "At least" the price of a smaller combination, or "Below" the price of a bigger one. The list has the order of the tab: top to bottom in the list is left to right in the tab. Combinations with the same price share one column and stand under one price, so the whole column can be listed at once. A split roll has one line for each part. Combinations below the price of a normal tablet stand apart at the end. **Sort the tab again** uses the new prices and no orbs.

   When your prices do not fit your marks, one line below the list proposes other ones, for example Good to With others when a modifier only pays next to a Top one. **Why?** shows the reason for each, one click changes them, and **Undo** takes it back. Very few tablets count as uncertain and are not chosen by themselves. A combination that sells for more than a normal tablet stays good, whatever its marks are.

   The line at the bottom compares the tablets at the start (normal, magic and rare, each at the price you typed) with what they are worth now, orbs paid. "At least" means that some have no price yet.

**Shared combinations**, on the page with all lists, count on every tablet type. They can only have modifiers that every tablet can have. A price typed in a list wins on that list. When such a combination sells above a normal tablet on one type, the app offers to use it on every tablet, with a trade search for all types or for one.

In the picture of the tab, point at a tablet to see what is on it. A click offers a trade search with exactly its modifiers, and **Add price**, which opens the combination page with them filled in.

Every price shows its date and league. One that is older than a week or from another league is yellow and still counts, until you type a new one or click **Still right**.

**Share** copies the marks and prices of a list as text for a friend: the prices of the current league with their dates, no logs, no stash positions, not even the name of the list. The friend copies that text and clicks **Add a friend's prices** on the page with all lists. When the app finds no text, it opens a box to paste it into and says what is wrong. It shows everything first. It becomes a new list, or fills the gaps of a list that is there; own prices and marks always stay.

**Saved prices** (the link on the first page) has one line for each combination, sorted into worth crafting for and not worth it. **How the app picks the orb** explains the choice in three steps: every normal tablet becomes magic, a good one gets a regal and an exalt, a bad one an alchemy. **All numbers behind it** shows the averages, orbs already paid, and lets you choose the other way. Where a price is missing the app guesses from your marks. **Allow stopping at magic** leaves a good magic tablet as it is, when you typed a price for it and that sells for more.

**Was it worth it?** shows the same for the last crafting run in detail.

**Past runs** lists every crafting run with its date: what came out, the value with your prices, the orbs, and what selling the tablets as they were would have brought. It also shows the tab as it was. The last run follows your prices until the next run starts, then its values stay. The runs are kept in `tablet-runs.json` on your PC.

The order of the orbs: Scroll of Wisdom, Orb of Transmutation, Orb of Augmentation (or straight to alchemy when nothing good can come any more), Regal Orb, Exalted Orb, Orb of Alchemy. Each tablet is read right before and right after every click. Rare tablets need the atlas passives Environment of the Exceptional and Divine Power for 4 modifiers.

Left alone: tablets of another type, unique and corrupted ones, and tablets with fewer than 10 uses (**Setup > Options** changes that). They lie behind the others after sorting.

**Setup** needs only the tab with your tablets and the currency tab. Both can be set from **Craft and sort**.

**Test first:** choose **Test 10**, or **Exact amount** and your own number, with cheap tablets. The first ones count whether they are finished or not. The app stops reading when it has them, puts them in price order in their own slots, and leaves the rest of the tab alone. **Auto detect** reads until the tablets end and sorts the whole tab. Sorting picks tablets up with the cursor and puts them down in another slot. If a run stops, look at your cursor first: it may hold a tablet. Put it in an empty slot of the tab and start again. Everything is written to `tablet.log`.

The modifier list is `tablet-mods.json`, from the game data of version 1.0.1.2.2. Keep it next to the exe.

### Tablet chances

The app counts what every orb adds to a tablet, per tablet type and modifier (`tablet-rolls.json`, on your PC only). These are counts, so the file stays small. The first start with version 1.10 also reads the runs in `tablet.log`. The orbs are kept apart, because they don't show the same thing: a Regal or Exalted Orb is only used on tablets that already have a good modifier, and that one can't come again.

Next to your own numbers are estimates from [POE2_HTC](https://github.com/Dboire9/POE2_HTC) by Dboire9, with roll counts by Morce Faster (AGPL-3.0). They are not part of AutoCraft: the app reads them from that project's page when you open the page or a tablet list, and keeps them on your PC for a week. The game does not publish real numbers. The suffixes of Abyss, Breach, Delirium and Expedition are rough, worked out from tablets for sale. The plan of a tablet list uses these estimates.

## Chaos rolling

Rolls one item with Chaos Orbs and stops the moment a modifier you want lands. A Chaos Orb takes one random modifier away and adds a new one.

1. Put a rare item in the big slot in the middle of the **currency tab**. The app never leaves that tab.
2. Choose **Auto detect the item** (or press F8): with the currency tab open, it moves the mouse to that slot and copies the item without clicking. The app then shows the item with its stats and modifiers, much like the game does. Or choose **Choose a base**: pick type and base from the list and type the item level. Armour is split into Str, Dex, Int and their mixes, and wands and staves by their element, because each has its own modifiers.
3. **Add prefix** or **Add suffix** opens the list of modifiers for this type. What your item can't roll is muted, with the reason next to it.
4. Move the slider to ask for a better tier, or open **Show all tiers** and click one. T1 is the best. One hit is enough to stop.
5. The top of the page shows the **expected cost** of a hit, in orbs and in Divine Orbs. Every modifier shows its own odds.
6. Choose the orb and how many it may use, then press **F8**.

**Prices** are all shown in one unit. The two coins at the top right switch between divine and chaos.

**The odds** come from community weights on poe2db, because the game does not publish any. For swords, axes, claws, flails, shields, traps and Str/Dex/Int armour nobody has, so the app takes them from similar items and says that it is an estimate. A modifier without any weight shows "not available". The calculation follows the rules of a Chaos Orb: it takes away one random modifier that is not fractured, then adds one that fits the free side, the item level and the groups already on the item. Greater and Perfect orbs leave out tiers below modifier level 35 and 50, but never the best tier an item can have.

**It stops when** a wanted modifier lands (it looks twice), the orbs run out, the limit is reached, you press F9, or something is wrong:

- After each click it waits until the item is different before it clicks again. So a hit can't be rolled away by a click that was already on its way.
- If nothing changes, it counts the orbs. That tells a lost click from a roll that gave exactly the same modifier and value. It goes on after the first and the second time, and stops at the third in a row.
- It uses nothing if the item is of another type, not rare, corrupted, too low in item level for all your picks, or already has what you want.

**The log** keeps every item: base, orbs used, time, how it ended, the exchange rate at that moment, and how many orbs the odds expected. After a run, type the base cost and the price and choose **Not sold yet**, **Sold** or **Kept or junk**. Until then the entry says "Input missing" and is left out of the profit. An item that goes on in the crafting log has its prices there, so it is not asked for or counted twice. Going on with the same item continues its entry.

The rate comes from the public data of the in-game currency exchange, once per hour. Click the rate at the top right to choose your league or type your own rate. The league is shared with the other crafters. A private league has no public rate, so type it.

Settings are in `jewel.json`, the log in `jewel-log.json`. Both stay on this PC. Types, bases and modifiers are in `gear-data.json`, from the game data of version 1.0.1.2.2. After a game update, make it again with `tools/make-gear-data.py`, then run `tools/add-tags.py` for the tags. Weights and the other modifiers are in `gear-library.json`, made with `tools/make-gear-library.py` from poe2db, then `tools/fill-weights.py` estimates a few that poe2db has no number for. That file is under CC BY-NC-SA 3.0, like its source. Pictures of bases are downloaded when a page shows them and kept in `icons`.

### Crafting log

Chaos rolling > Crafting log keeps what happens to an item after rolling. Start a new item, or press "Keep crafting, log the steps" on a rolled one, which brings its base cost and orbs along.

- **Folders** sort the items: every league has one, and you can add your own, for example for a session. Drag an item onto a folder, or use the folder button at its right. New items go into the open folder. Totals are shown for each league on its own, because a divine is not worth the same in every league. Deleting a folder never deletes items.
- The list shows the name, state, modifiers, cost and price of every item. Click a state above the list to see only those.
- **F7 is the main way.** Use a currency in the game, hover the item and press F7. The app copies the item once per press, compares it with the step before and shows what came, went or changed. Each step keeps its own copy of the item; click a step to see it. In front of the tier stands the level of each modifier, and the modifier that an Omen of Whittling takes away, the one with the lowest level, is marked. If two have the same level, both are marked, because the game picks one by chance.
- The app then lists only what can make that change. A magic item that goes from one to two modifiers gets the augmentation orbs, never a Regal Orb. What is made for exactly that change comes first: a flux when a resistance turned into another one, one of Aldur's runes when the elements of a weapon turned. After that comes what you use most. If only one material fits, it is filled in. You can also choose later.
- An anoint is found from the line "Allocates ..." on the amulet, with its three liquids (`anoints.json`, from GGG's own export of the passive tree; make it again with `tools/make-anoints.py`). When two skills share a name or the recipe is not known, the app asks.
- A reveal at the Well of Souls is free, and asks with one click whether an Omen of Abyssal Echoes was used, because only the reveal uses it up. If the omen is already in another step, it can be moved here.
- A step can hold many orbs, for example 150 Chaos Orbs. Omens that fit the change are one click away.
- Everything also works by hand: the last combinations with one click, or "All materials" with a search. "Other cost" is for everything else.
- Prices come from the in-game currency exchange when a step is logged, and can be typed over. The bar at the bottom adds up the item, the rolling and all steps. **Done** asks what happens with the item (for sale, sold, kept, failed) and for how much, and shows the profit. An item for sale has a **Sold** button for later.
- **Summary**: after Done, and when you open a finished item, the item is shown like in the game while a bar plays its steps: what was used, what it cost, what changed. Click a step, pause with space, or use the arrow keys.
- **Share** saves the summary as a GIF, as a picture, or as a `.craft` file that others open with **Open a shared craft**. Your price stays out unless you turn it on, and your note is never in it. Nothing is sent anywhere.

The rules for what fits are in `Fit.cs`. The ? next to a page's title opens a short guide.

The log is in `craft-log.json`, its folders in `craft-folders.json`, the last known prices in `prices.json`, all only on this PC. The list of materials, `materials.json`, comes from the game data; make it again with `tools/make-materials.py`.

The older window for amulets still opens with `AutoCraft.exe /gear`.

## Mod book

Everything an item type can get, on the PC and without loading. Open it from the menu, or with **Open in the mod book** in Chaos rolling, which brings your item along. F8 reads the item in the middle slot of the currency tab, without a click.

**Find one to buy** turns the list into a search: click a tier to pick a modifier from that tier on, choose a base and the lowest item level if you like, and **Search trade site** opens the search in your browser. With **Any element**, resistances and added damage of the same tier count whatever their element, like in the price check.

- **First page**: all gear types as pictures, armour by Str, Dex and Int. The search finds a modifier in all types and shows which items can have it.
- **List**: prefixes and suffixes, grouped by theme. Each line reads like on the item. The number at the right is the chance among prefixes or suffixes, hover over a line for the chance among all modifiers. **Level** is the item level that the highest tier needs. Click a line to open its tiers, as many lines as you like, or show them **On the side**.
- **Tiers**: all tiers side by side. **Item levels**: which level brings a new tier, to choose a base. Click a level to set it.
- Essences, alloys, bones (desecrated), bloodmarks, runes, corruption and more have their own lists. **Desecrated** shows the lord (Amanamu, Kurgal or Ulaman) in front of each modifier, and the buttons above the list show one lord only.
- What your item can't get is grey, with the reason. A yellow level is too high for the item level you set.

Weights are community estimates from poe2db. `~` marks an estimate from a similar item type or modifier, "no data" means that nobody has published one. The coloured words under a modifier are the game's tags; the search finds them too.

## Price check

Hover an item in the game and press the price check key (F10 by default). A small window shows what can be searched, and **Open trade search** opens the filled-in search in your browser. The app itself never asks the trade site.

- **Armour, evasion, energy shield and DPS** are counted at 20% quality (or the item's own, if it is higher) and without runes. A modifier that is part of such a number starts switched off, also a fractured one.
- **Sockets** are listed for every item that has them. If it has more than its type normally has, like an exceptional base, they are switched on.
- **Catalyst quality** counts, so a skill level of +3 that the game shows as +4 is searched as +4. **Left out** searches the value without it.
- **Corrupted**: search only items that are corrupted like yours, or only ones that are not.
- **Any element** also finds the same tier of another element or damage type. Chaos resistance is searched by itself, unless you switch on **Or elemental**.
- **Total resistance** adds up fire, cold and lightning. Chaos counts double, so "Fire and Chaos" counts three times, like "all Elemental". Chaos resistance that is searched by itself does not count again.
- **This tier, 1 lower, Roll, Any** set the lowest value, for all or for one line. You can also type it.
- **Tablets** are searched by kind, rarity, uses left and modifiers. **Waystones** by tier, drop chance and whether they are corrupted; pack size, item rarity, monster effectiveness, monster rarity and modifiers can be added.
- **Flasks, charms, relics and gems** are searched by name, with their modifiers, level or quality.
- **Uniques** are searched by name and by what differs from copy to copy. On a jewel, the passive skill it names and its random modifiers are already chosen. On other uniques every modifier with a roll is listed, switched off.
- **Unidentified uniques**: the window shows every unique the base can be, with picture and price. Click the one that looks the same. If there is only one, it is chosen for you. Other unidentified items are searched by base, item level and only among unidentified ones.
- **Currency, runes, omens, essences** and everything else on the currency exchange show their price at once, without a search. Uniques and tablets also show the asking price from poe.ninja.

## Market prices

Prices of everything on the currency exchange, plus uniques and tablets, in chaos, divine or exalted. Search, pick a kind, click a title to sort. Click an item for its last 7 days.

- **Star**: pins an item, so its price stays in the menu. Drag pins to change their order, in the menu or under **Pinned**; the first 5 are in the menu.
- **Currency of a pin**: right-click it in the menu, or use the button under **Pinned**. *Per divine* shows how many you get for 1 Divine Orb.
- The list is new every hour. The last one is kept as `market.json.gz`, so it also opens without internet.
- Exchange prices are what players really paid, from GGG's public trade history. Prices of uniques and tablets are asking prices from [poe.ninja](https://poe.ninja). A price with few trades or few items on sale is marked, because it can be off.
- Rare gear and waystones have no price here, because each one is different.
- `.github/workflows/market.yml` makes the list on GitHub once an hour and puts it on the branch `market-data`. GitHub often skips planned runs, so the app also reads the newest hours of GGG's feed itself when the file is old. It never asks poe.ninja.

## Rebuilding from source

Edit the `.cs` files, then double-click `build.bat`. It compiles with the C# compiler that ships with Windows, so Visual Studio is not needed. `AutoCraft.exe /old` still opens the old windows for everything.

### Handing out a new version

Raise `Version` in `Hub.cs`, write what is new in `notes.txt` (one line each) and merge to `main`. GitHub builds and tests it on Windows and publishes it, and every copy of the app then offers it.

## Credits

Game data and icons belong to Grinding Gear Games. Modifier lists are made with data from [RePoE](https://github.com/repoe-fork/repoe-fork.github.io) and [poe2db](https://poe2db.tw/) (CC BY-NC-SA 3.0), and the older amulet list partly from poe2db or [Craft of Exile](https://www.craftofexile.com/). The fonts are Geist and Alegreya SC (SIL Open Font License, see `fonts/LICENSE.txt`).

## Note

Automating input in an online game may violate its Terms of Service and can risk account penalties. Use at your own discretion.
