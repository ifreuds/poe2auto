# AutoCraft: faster attempts + persistent run history

Date: 2026-09-16

## Goal

Cut the per-attempt time (measured 655 ms) to roughly 150-250 ms without ever
missing a landed mod, and keep a compact, persistent per-run summary.

## Measured baseline (config: action 30 ms, after-craft 50 ms)

| Step | ms |
|---|---|
| Tunable delays (3x action, 1x after-craft) | 140 |
| Hard-coded hover/click/key pauses in `Inp` + 60 ms pre-copy wait | ~310 |
| Clipboard poll granularity (50 ms) + game latency | ~200 |

## Changes

### 1. Shift-hold mode (opt-in, default off)

Checkbox "Hold Shift: pick currency once" in the Timing group, saved as
`ShiftHold` in config.json.

Run sequence when enabled:
1. Hover + right-click currency once (currency attaches to cursor).
2. Press Shift down (kept down for the whole run).
3. Per attempt: hover item, left-click, copy, parse. No return to the currency.
4. Shift is released in `Finish`, on stop, and in `ReleaseAllInputs` on exit.

Copy hotkey is sent with Shift already held: the Shift key is skipped from the
combo's modifier list when it is already down. `Ctrl+Shift+C` therefore still
reaches the game as Ctrl+Shift+C.

The "Apply click" modifier combobox is ignored in shift-hold mode (Shift is the
modifier). Out-of-currency detection is unchanged: the cursor empties, item text
stops changing, and the existing unchanged-3x guard stops the run.

Unknown until tested in game: whether the item tooltip is copied while a
currency is attached to the cursor. If not, the run ends with the existing
"could not read item text" error and the user turns the mode off.

### 2. Tighter fixed pauses

| Where | Before | After |
|---|---|---|
| `Inp.Click` button hold | 30 | 12 |
| `Inp.HoverAt` | 2 moves, 25 ms apart | 2 moves, 8 ms apart |
| `Inp.SendCombo` key gaps | 20/25/20/15 | 8/10/8/6 |
| `Inp.ClickWithModifier` gaps | 25/25 | 10/10 |
| pre-copy hover wait in RunLoop | 60 | 0 (cursor already on item) |
| clipboard poll in `WaitForCopiedText` | 50 | 5 |
| `SleepChecked` step | 25 | 5 |
| Action delay spinner minimum | 30 | 0 |
| After-craft spinner minimum | 50 | 0 |

Config defaults for a fresh install become action 20 ms, after-craft 0 ms.
Existing config values are respected (clamped to the new ranges).

### 3. Wait-for-change copy

Replaces the fixed after-craft delay as the safety against reading a stale
tooltip. After the apply click and the (now optional) after-craft delay:

- Copy the item. If the text differs from the previous attempt's text, proceed.
- If it is identical, wait 30 ms and copy again, repeating until the text
  changes or a "Change timeout" (new spinner, default 600 ms, saved as
  `ChangeTimeoutMs`) elapses.
- Only on timeout is the attempt counted as "unchanged" for the 3x guard.

The existing "no fresh clipboard text after 3 copy tries" error path is kept
unchanged and still never applies currency to an unverified item.

### 4. Persistent run history

- New file `history.jsonl` next to the exe. One JSON object per finished run,
  appended in `Finish`. Fields: `Start` (ISO), `DurationMs`, `Attempts`,
  `Result` ("matched" / "stopped" / "error" / "max"), `Detail` (matched block
  text or error message), `Targets` (rule display strings), `ShiftHold`.
- Runs that end before the first attempt (stopped during countdown) are not
  recorded.
- UI: a "Run history" toggle button at the bottom-left of the Run group swaps
  the bottom area between the live log and a ListView with columns:
  Date, Duration, Attempts, ms/attempt, Result, Detail. Newest first.
  Loaded on startup; new runs are inserted at the top when they finish.
- A "Clear history" button next to the toggle deletes the file after a
  confirm dialog.

## Logging

Each RUN END line also logs duration and average ms per attempt so the live
log and the history agree.

## Testing

- `TestParser.cs` remains the parser regression test (unchanged).
- Manual in-game test for shift-hold mode on a cheap item: confirm each attempt
  logs different text, timing per attempt, and that Shift is released at the
  end (no stuck modifier).
