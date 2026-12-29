# AutoCraft

A crafting helper for Path of Exile 2. Double-click `AutoCraft.exe` and pick what you want to craft:

- **Waystones & tablets**: crafts a whole stash tab, then sorts it into your tabs.
- **Gear**: rolls one item until a modifier you picked lands. It opens in its own window.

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

Already used an older version? Put the new files in the same folder. Your tabs, rules and filters are taken over, and the old files are kept as `waystone.json.old` and `tablet.json.old`.

### One currency tab for everything

The currency tab is set once, in Settings, and every crafter uses it. The places of the slots are pre-set from a 1920x1080 screenshot and scaled to the height of your screen. Only 1920x1080 was measured, so on another size use **Show in the game** and **Check in the game** first. To change one slot, click it, hover it in the game and press F6. A white dot marks slots you set by hand, and **Use the pre-set position** takes it back.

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

## Gear

Loops a crafting action in your game and **stops automatically the moment one of your chosen prefix/suffix mods lands** on the item.

Each attempt it:
1. Right-clicks the **currency position** (your crafting orb).
2. Clicks the **item position** to apply it.
3. Sends the **copy hotkey** (default `Ctrl+Shift+C`) while hovering the item.
4. Reads the item text from the clipboard, parses the `{ Prefix Modifier ... }` / `{ Suffix Modifier ... }` blocks, and compares them against the mods you checked.
5. If a target mod landed → **stops immediately** with beeps and a green status. Otherwise it loops.

### Setup (once)

1. Open the game and your crafting screen.
2. Hover the **currency orb** and press **F6**. The app beeps and saves the spot.
3. Hover the **item** and press **F7**.
4. In the app, **check the mod(s)** that should stop the loop. Use the filter box to find them fast.
   - Optional: highlight a row, set **Max tier**, and click *Apply to highlighted rows*. Tier 1 is best — "≤ T3" means only stop on a T1/T2/T3 roll of that mod.
5. Positions and selections are saved to `config.json` automatically — they stay until you change them.

**Verify parsing first (recommended):** hover your item in game, press your copy hotkey manually, then click **Parse clipboard (test)** in the app. The log shows exactly what it sees and whether your armed mods would match.

### Running

| Key | Action |
|-----|--------|
| **F6** | Capture currency position (hover it in game first) |
| **F7** | Capture item position |
| **F8** | Start (3-second countdown so you can focus the game) |
| **F9** | **STOP — kill switch, works anytime, even mid-click** |

All hotkeys are global — they work while the game window has focus.

### Options

- **Action delay** — pause between mouse steps (default 20 ms). Increase if the game misses clicks.
- **After-craft delay** — extra wait after applying the currency before the first copy (default 0). Usually unnecessary: the app waits for the item to change anyway (see Stall timeout).
- **Stall timeout** — after each click the app re-copies the item until the text differs from what it was *before* that click. It never sends another click until that happens, so at most one click is ever in flight and every logged result is the item's true current state. If nothing changes within this timeout (default 2.5 s) the run stops with the item untouched: out of currency, wrong positions, or a lagging game.
- **Adaptive wait** (automatic) — when the first copy after a click still shows the previous roll, the app adds 15 ms before the next attempt's first copy; while first copies come back fresh it trims 3 ms again. This tracks the game's own apply latency, which can change mid-run. Each log line shows the attempt time and, when a re-copy was needed, the copy count; the run-end line shows how many attempts needed a re-copy.
- **Humanize** (on by default) — adds a random 40–180 ms think time to each attempt, a longer 0.4–0.9 s "reading" pause every 35–50 attempts, ±30–50 % jitter on the delays, randomized click and key hold lengths, and a pixel or two of cursor wobble. Turn it off for the fastest possible, perfectly regular loop.
- **Hold Shift** — picks the currency up once (right-click), then holds Shift for the whole run and only left-clicks the item each attempt, exactly like shift-clicking by hand. Roughly halves the input per attempt. Shift is released when the run ends, on F9, and on exit. If the game refuses to copy the tooltip while a currency is on the cursor, the run stops with the "could not read item text" error — turn the option off in that case.
- **Max tries** — hard safety cap; the loop stops when it's reached (0 = unlimited).
- **Apply click** — plain left click by default; switch to `Shift + Left click` etc. if your crafting flow needs a modifier.
- **Copy hotkey** — default `Ctrl+Shift+C`. If your log shows mods **without tier numbers**, switch to the game's *advanced* item copy binding (often `Ctrl+Alt+C`) or rebind in game — tiers are needed for the "max tier" filter.

### Built-in safeties

- The item is read **before the first click**, and after every click the app waits until the item actually differs from that pre-click read before it will click again. A click is never sent while the previous one is still unconfirmed, so a mod that just landed can't be rerolled away by a click that was already on its way.
- Every match is **verified by a second read** 200 ms later before the run is declared a success.
- If the item text can't be read, it **retries only the copy** (up to 5×) and then stops with an error — it never applies more currency to an item whose last result wasn't verified.
- Only accepts **fresh** clipboard text (written after our copy keystroke) — stale text from a previous attempt is never mistaken for a new result.
- Stops with an error if the item **doesn't change within the stall timeout** after a click (out of currency, or clicks not registering) — with no further clicks sent.
- On exit it waits for the loop to finish its current input and releases any held keys/buttons, so nothing stays "stuck down".
- Everything is logged on screen **and** to `autocraft.log` next to the exe.

### Run history

Click **Show run history** below the Run group to swap the live log for a table of every finished run: date, duration, attempts, ms per attempt, result (matched / stopped / error / max) and the matched mod or error. Runs are appended to `history.jsonl` next to the exe, so the table survives restarts. **Clear history** deletes that file after a confirmation.

## Rebuilding from source

Edit the `.cs` files, then double-click `build.bat`. It compiles with the C# compiler that ships with Windows, so Visual Studio is not needed. `AutoCraft.exe /old` still opens the old windows for everything.

## Note

Automating input in an online game may violate its Terms of Service and can risk account penalties. Use at your own discretion.
