// Waystone crafter: item reader, step picker, sorting rules and the run logic.
// Nothing here touches Windows input directly. The runner talks to the game through
// IGame, so TestWaystone.cs can run the whole loop against a simulated stash.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    // ---------------- reading a waystone ----------------

    public class WaystoneItem
    {
        public bool IsWaystone;
        public string Rarity = "";
        public int Tier;
        public bool Unidentified;
        public bool Corrupted;
        public int Drop, Effectiveness, ItemRarity, PackSize, MonsterRarity;
        public int ModCount;
        public List<string> ModLines = new List<string>();
        public string Text = "";

        static readonly Regex TierRe = new Regex("Waystone \\(Tier (\\d+)\\)");
        static readonly Regex PropRe = new Regex("^(Waystone Drop Chance|Monster Effectiveness|Item Rarity|Pack Size|Monster Rarity): \\+?(-?\\d+)%");
        static readonly Regex ModRe = new Regex("^\\{.*\\b(Prefix|Suffix) Modifier\\b");

        public static WaystoneItem Parse(string text)
        {
            var it = new WaystoneItem { Text = text ?? "" };
            bool inMod = false;
            foreach (string raw in it.Text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("---")) { inMod = false; continue; }
                if (line == "Item Class: Waystones") { it.IsWaystone = true; continue; }
                if (line.StartsWith("Rarity: ")) { it.Rarity = line.Substring(8).Trim(); continue; }
                if (line == "Unidentified") { it.Unidentified = true; continue; }
                if (line == "Corrupted" || line == "Twice Corrupted") { it.Corrupted = true; continue; }
                if (line.StartsWith("{"))
                {
                    inMod = ModRe.IsMatch(line);
                    if (inMod) it.ModCount++;
                    continue;
                }
                if (inMod) { it.ModLines.Add(line); continue; }
                Match m = TierRe.Match(line);
                if (m.Success) { it.Tier = int.Parse(m.Groups[1].Value); continue; }
                m = PropRe.Match(line);
                if (m.Success)
                {
                    int v = int.Parse(m.Groups[2].Value);
                    switch (m.Groups[1].Value)
                    {
                        case "Waystone Drop Chance": it.Drop = v; break;
                        case "Monster Effectiveness": it.Effectiveness = v; break;
                        case "Item Rarity": it.ItemRarity = v; break;
                        case "Pack Size": it.PackSize = v; break;
                        case "Monster Rarity": it.MonsterRarity = v; break;
                    }
                }
            }
            return it;
        }

        public string Summary()
        {
            if (!IsWaystone) return "not a waystone";
            return "T" + Tier + " " + Rarity + (Unidentified ? ", unidentified" : ", " + ModCount + " mods") +
                ", drop " + Drop + "%, effectiveness " + Effectiveness + "%" + (Corrupted ? ", corrupted" : "");
        }
    }

    // A stack of currency: "Vaal Orb", "Stack Size: 1,357/5,000"
    public class StackItem
    {
        public string Name;
        public int Count;
        static readonly Regex StackRe = new Regex("^Stack Size: ([\\d,.\\s\\u00a0]+)/");

        public static StackItem Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            string name = null;
            int count = 1;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("Rarity:") && i + 1 < lines.Length) name = lines[i + 1].Trim();
                Match m = StackRe.Match(line);
                if (m.Success) int.TryParse(Regex.Replace(m.Groups[1].Value, "\\D", ""), out count);
            }
            return name == null ? null : new StackItem { Name = name, Count = count };
        }
    }

    // ---------------- crafting rules ----------------

    public static class Orbs
    {
        public const string Wisdom = "Scroll of Wisdom";
        public const string Alchemy = "Orb of Alchemy";
        public const string Exalted = "Exalted Orb";
        public const string Vaal = "Vaal Orb";
        public static readonly string[] All = { Wisdom, Alchemy, Exalted, Vaal };

        // one full pass over the tab for each entry, in this order
        public static readonly string[] Passes = { Wisdom, Alchemy, Exalted, Exalted, Vaal };

        public static int StackSize(string orb) { return orb == Wisdom ? 40 : 20; }
    }

    public static class CraftRules
    {
        public const int MaxMods = 6;

        // Would the game accept this currency on the stone?
        public static bool CanUse(string orb, WaystoneItem it, WaystoneConfig cfg)
        {
            if (it.Corrupted) return false;
            switch (orb)
            {
                case Orbs.Wisdom: return it.Unidentified;
                case Orbs.Alchemy: return !it.Unidentified && (it.Rarity == "Normal" || it.Rarity == "Magic");
                case Orbs.Exalted: return !it.Unidentified && it.Rarity == "Rare" && it.ModCount < MaxMods;
                default: return !Skipped(it, cfg);
            }
        }

        static bool Skipped(WaystoneItem it, WaystoneConfig cfg)
        {
            return cfg.SkipVaalAtEffectiveness > 0 && it.Effectiveness >= cfg.SkipVaalAtEffectiveness;
        }

        // Finished stones can be sorted.
        public static bool Finished(WaystoneItem it, WaystoneConfig cfg)
        {
            return it.Corrupted || (!it.Unidentified && it.ModCount >= MaxMods && Skipped(it, cfg));
        }

        // Checks that a currency did what it should. Returns null when it did.
        public static string Unexpected(string orb, WaystoneItem before, WaystoneItem after)
        {
            if (!after.IsWaystone) return "the slot no longer holds a waystone";
            bool ok;
            switch (orb)
            {
                case Orbs.Wisdom: ok = !after.Unidentified && !after.Corrupted && after.Tier == before.Tier; break;
                case Orbs.Alchemy: ok = after.Rarity == "Rare" && !after.Corrupted && after.Tier == before.Tier; break;
                case Orbs.Exalted: ok = after.ModCount == before.ModCount + 1 && !after.Corrupted && after.Tier == before.Tier; break;
                default: ok = after.Corrupted && Math.Abs(after.Tier - before.Tier) <= 1; break;
            }
            return ok ? null : "before: " + before.Summary() + "; after: " + after.Summary();
        }

        public static string VaalOutcome(WaystoneItem before, WaystoneItem after)
        {
            if (after.Tier > before.Tier) return "tier up";
            if (after.Tier < before.Tier) return "tier down";
            if (after.ModCount > before.ModCount) return "extra modifiers";
            if (after.ModLines.SequenceEqual(before.ModLines)) return "no change";
            return "modifiers rerolled";
        }
    }

    // ---------------- settings ----------------

    public class Pt
    {
        public int X { get; set; }
        public int Y { get; set; }
        public bool Set { get; set; }
        public Pt() { }
        public Pt(int x, int y) { X = x; Y = y; Set = true; }
        public Point P { get { return new Point(X, Y); } }
        public override string ToString() { return Set ? X + ", " + Y : "not set"; }
    }

    // A tab is opened with one click, or two when it sits inside a folder.
    public class TabRef
    {
        public Pt Folder { get; set; }
        public Pt Tab { get; set; }
        public TabRef() { Folder = new Pt(); Tab = new Pt(); }
    }

    // One sorting rule. Limits of 0 are ignored.
    public class SortRule
    {
        public bool Enabled { get; set; }
        public string Target { get; set; }
        public int Tier { get; set; }          // 0 = any
        public int MinDrop { get; set; }
        public int MinEffectiveness { get; set; }
        public int MinRarity { get; set; }
        public int MinPackSize { get; set; }
        public int MinMods { get; set; }
        public bool NeedAll { get; set; }      // false = reaching one limit is enough
        public string Corrupted { get; set; }  // Any / Yes / No
        public string Avoid { get; set; }      // modifier texts, separated by ;

        public SortRule() { Enabled = true; Target = ""; Corrupted = "Any"; Avoid = ""; }

        public bool Matches(WaystoneItem it)
        {
            if (!Enabled || string.IsNullOrEmpty(Target)) return false;
            if (Tier > 0 && it.Tier != Tier) return false;
            if (Corrupted == "Yes" && !it.Corrupted) return false;
            if (Corrupted == "No" && it.Corrupted) return false;
            foreach (string term in (Avoid ?? "").Split(';'))
            {
                string t = CraftParser.Normalize(term);
                if (t.Length > 0 && it.ModLines.Any(l => CraftParser.Normalize(l).Contains(t))) return false;
            }
            var checks = new List<bool>();
            if (MinDrop > 0) checks.Add(it.Drop >= MinDrop);
            if (MinEffectiveness > 0) checks.Add(it.Effectiveness >= MinEffectiveness);
            if (MinRarity > 0) checks.Add(it.ItemRarity >= MinRarity);
            if (MinPackSize > 0) checks.Add(it.PackSize >= MinPackSize);
            if (MinMods > 0) checks.Add(it.ModCount >= MinMods);
            if (checks.Count == 0) return true;
            return NeedAll ? checks.All(c => c) : checks.Any(c => c);
        }
    }

    public class WaystoneConfig
    {
        public int StartTier { get; set; }
        public int GridSize { get; set; }            // 24 = quad tab, 12 = normal tab
        public bool SkipGaps { get; set; }           // read the whole tab; off = the first empty slot ends the stones
        public int SortUntil { get; set; }           // last slot of a sort that did not finish, 0 = none
        public int SkipVaalAtEffectiveness { get; set; } // 0 = always corrupt
        public string DepositClick { get; set; }     // "Ctrl+Shift" or "Ctrl"
        public string CopyHotkey { get; set; }
        public int ActionDelayMs { get; set; }
        public int TabWaitMs { get; set; }
        public int StallTimeoutMs { get; set; }
        public int EmptyWaitMs { get; set; }
        public bool HoldShift { get; set; }          // pick an orb stack up once, then only click stones
        public int StoneLimit { get; set; }          // 0 = all stones, otherwise only the first ones, for a test

        public Pt GridFirst { get; set; }
        public Pt GridLast { get; set; }
        public Pt InvFirst { get; set; }
        public Pt InvLast { get; set; }
        public TabRef Source { get; set; }
        public TabRef Currency { get; set; }
        public Dictionary<string, Pt> OrbSlots { get; set; }
        public Dictionary<string, TabRef> Targets { get; set; }
        public List<SortRule> Rules { get; set; }

        public WaystoneConfig()
        {
            StartTier = 15;
            GridSize = 24;
            DepositClick = "Ctrl+Shift";
            CopyHotkey = "Ctrl+Shift+C";
            ActionDelayMs = 30;
            TabWaitMs = 500;
            StallTimeoutMs = 2500;
            EmptyWaitMs = 250;
            // measured on a 1920x1080 screenshot; the grid is for a quad tab inside a folder
            GridFirst = new Pt(31, 175);
            GridLast = new Pt(634, 778);
            InvFirst = new Pt(1297, 617);
            InvLast = new Pt(1877, 827);
            Source = new TabRef();
            Currency = new TabRef();
            OrbSlots = new Dictionary<string, Pt>();
            Targets = new Dictionary<string, TabRef>();
            Rules = new List<SortRule>();
        }

        public static List<SortRule> DefaultRules()
        {
            return new List<SortRule>
            {
                new SortRule { Target = "T16 sell", Tier = 16, MinDrop = 140, MinEffectiveness = 40 },
                new SortRule { Target = "T16", Tier = 16 },
                new SortRule { Target = "T14", Tier = 14 },
                new SortRule { Target = "T15 bossing", Tier = 15, MinDrop = 140 },
                new SortRule { Target = "T15 juiced", Tier = 15, MinEffectiveness = 40 },
                new SortRule { Target = "T15 8-mod", Tier = 15, MinMods = 8 },
                new SortRule { Target = "T15 corrupt", Tier = 15 }
            };
        }

        public SortRule Route(WaystoneItem it) { return Rules.FirstOrDefault(r => r.Matches(it)); }

        // Slots run down each column first, which is how the game fills a tab.
        public Point GridSlot(int index)
        {
            return Lerp(GridFirst, GridLast, index / GridSize, index % GridSize, GridSize, GridSize);
        }

        public const int InvCols = 12, InvRows = 5;
        public Point InvSlot(int index)
        {
            return Lerp(InvFirst, InvLast, index / InvRows, index % InvRows, InvCols, InvRows);
        }

        static Point Lerp(Pt a, Pt b, int col, int row, int cols, int rows)
        {
            return new Point(
                (int)Math.Round(a.X + (b.X - a.X) * (double)col / (cols - 1)),
                (int)Math.Round(a.Y + (b.Y - a.Y) * (double)row / (rows - 1)));
        }

        // Both tab types fill the same area, so the outer edge stays and the slot centers move.
        public void ChangeGridSize(int size)
        {
            if (size == GridSize) return;
            if (GridFirst.Set && GridLast.Set)
            {
                double px = (GridLast.X - GridFirst.X) / (double)(GridSize - 1), py = (GridLast.Y - GridFirst.Y) / (double)(GridSize - 1);
                double dx = (px * GridSize / size - px) / 2, dy = (py * GridSize / size - py) / 2;
                GridFirst = new Pt((int)Math.Round(GridFirst.X + dx), (int)Math.Round(GridFirst.Y + dy));
                GridLast = new Pt((int)Math.Round(GridLast.X - dx), (int)Math.Round(GridLast.Y - dy));
            }
            GridSize = size;
        }

        // What is still missing before a run can start.
        public List<string> Missing(bool craft, bool sort)
        {
            var m = new List<string>();
            if (!Source.Tab.Set) m.Add("source tab");
            if (!GridFirst.Set || !GridLast.Set) m.Add("first and last stone slot");
            if (!InvFirst.Set || !InvLast.Set) m.Add("first and last inventory slot");
            if (craft)
            {
                if (!Currency.Tab.Set) m.Add("currency tab");
                foreach (string o in new[] { Orbs.Wisdom, Orbs.Exalted, Orbs.Vaal })
                    if (!OrbSlots.ContainsKey(o) || !OrbSlots[o].Set) m.Add(o + " slot");
            }
            if (sort)
            {
                if (!Rules.Any(r => r.Enabled)) m.Add("at least one sorting rule");
                foreach (string t in Rules.Where(r => r.Enabled && !string.IsNullOrEmpty(r.Target)).Select(r => r.Target).Distinct())
                    if (!Targets.ContainsKey(t) || !Targets[t].Tab.Set) m.Add("tab \"" + t + "\"");
            }
            return m;
        }
    }

    // ---------------- the run ----------------

    // Sure = an item must be there, so try harder. Quick = probably empty, look only once.
    public enum ReadMode { Normal, Sure, Quick }

    public enum ClickKind { Left, Right, Ctrl, CtrlShift }

    public interface IGame
    {
        // Hovers the point and copies the item. Null when nothing was copied.
        string Read(Point p, ReadMode mode);
        void Click(Point p, ClickKind kind);
        void HoldShift(bool down);
        void Pause(int ms);
        long NowMs { get; }
    }

    // Ends a run. Any IGame call may throw it, for example when F9 is pressed.
    public class StopRun : Exception
    {
        public readonly bool IsError;
        public StopRun(string message, bool isError) : base(message) { IsError = isError; }
    }

    public class WaystoneRunner
    {
        class Stone { public int Slot; public WaystoneItem Item; public SortRule Rule; }

        readonly WaystoneConfig cfg;
        readonly IGame game;
        readonly Action<string> log;
        readonly List<Stone> stones = new List<Stone>();
        readonly Dictionary<string, int> inBank = new Dictionary<string, int>();
        string held;     // currency on the cursor
        int heldStack;   // inventory slot it came from
        // inventory: slots the run may use. Everything else in the inventory is never clicked.
        readonly List<int> free = new List<int>();
        readonly SortedDictionary<int, StackItem> orbs = new SortedDictionary<int, StackItem>();
        bool limited;    // reading ended at the stone limit, so more stones may follow
        string lastText;
        Point lastPoint;

        public int Crafted, Sorted, Left, Used;
        public readonly SortedDictionary<string, int> Outcomes = new SortedDictionary<string, int>();
        public Action<WaystoneItem, WaystoneItem, string> OnVaal;
        public Action<string> OnProgress;
        public Action<int> OnSortUntil; // keep this in WaystoneConfig.SortUntil for the next run

        public WaystoneRunner(WaystoneConfig cfg, IGame game, Action<string> log)
        {
            this.cfg = cfg; this.game = game; this.log = log;
        }

        public void Run(bool craft, bool sort)
        {
            List<string> missing = cfg.Missing(craft, sort);
            if (missing.Count > 0) throw new StopRun("Set these first: " + string.Join(", ", missing.ToArray()), true);
            if (craft) CheckCurrencyTab();
            OpenTab(cfg.Source);
            ReadAll(craft);
            ScanInventory();
            if (craft)
            {
                LogNeeds();
                for (int i = 0; i < Orbs.Passes.Length; i++) Pass(i, Orbs.Passes[i]);
            }
            if (sort) SortAll();
        }

        void Progress(string s) { if (OnProgress != null) OnProgress(s); }

        void OpenTab(TabRef t)
        {
            if (t.Folder.Set) { game.Click(t.Folder.P, ClickKind.Left); game.Pause(cfg.TabWaitMs); }
            game.Click(t.Tab.P, ClickKind.Left);
            game.Pause(cfg.TabWaitMs);
            lastText = null;
        }

        // Right after the cursor moves, the game can still answer with the previous slot's
        // item. Two slots can hold the same text, so ask again a few times, then accept it.
        string Read(Point p, ReadMode mode)
        {
            string t = game.Read(p, mode);
            for (int i = 0; i < 2 && t != null && t == lastText && p != lastPoint; i++)
            {
                game.Pause(60);
                t = game.Read(p, mode);
            }
            lastText = t; lastPoint = p;
            return t;
        }

        string Where(int slot)
        {
            return "column " + (slot / cfg.GridSize + 1) + ", row " + (slot % cfg.GridSize + 1);
        }

        void CheckCurrencyTab()
        {
            Progress("Counting currency in the currency tab");
            OpenTab(cfg.Currency);
            foreach (string orb in Orbs.All)
            {
                Pt pos;
                if (!cfg.OrbSlots.TryGetValue(orb, out pos) || !pos.Set) continue;
                StackItem s = StackItem.Parse(Read(pos.P, ReadMode.Normal));
                if (s != null && s.Name != orb)
                    throw new StopRun("The slot saved for " + orb + " holds " + s.Name + ". Set it again.", true);
                inBank[orb] = s == null ? 0 : s.Count;
                log(orb + ": " + (s == null ? "none in the currency tab" : s.Count + " in the currency tab"));
            }
        }

        void ScanInventory()
        {
            // The game fills the first free slots, so a small run does not need the whole inventory.
            // Slots that are not checked are never used.
            int enough = stones.Count + Orbs.All.Length;
            free.Clear(); orbs.Clear();
            for (int i = 0; i < WaystoneConfig.InvCols * WaystoneConfig.InvRows; i++)
            {
                if (free.Count >= enough) break;
                Progress("Looking for free inventory slots (" + (i + 1) + " of 60), nothing is crafted here");
                string t = Read(cfg.InvSlot(i), ReadMode.Normal);
                if (t == null) { free.Add(i); continue; }
                StackItem s = StackItem.Parse(t);
                if (s != null && Orbs.All.Contains(s.Name)) orbs[i] = s;
            }
            log("Inventory: " + free.Count + " free slots found, " + orbs.Count + " usable currency stacks.");
        }

        // ---------- crafting ----------

        // First look at every slot, with nothing on the cursor. Later passes know from this
        // which stones the game would refuse.
        // Reads from the top left to the first empty slot, or until the stone limit is reached.
        // Gaps left by our own sorting (up to SortUntil) are skipped.
        void ReadAll(bool craft)
        {
            int total = cfg.GridSize * cfg.GridSize, emptyRun = 0;
            var empty = new List<int>();
            var gaps = new List<int>();
            for (int slot = 0; slot < total; slot++)
            {
                if (cfg.StoneLimit > 0 && stones.Count >= cfg.StoneLimit) { limited = true; log("Reading ends here: the limit of " + cfg.StoneLimit + " stone(s) is reached."); break; }
                Progress("Reading the source tab, slot " + (slot + 1) + " of " + total + ", " + stones.Count + " stone(s) found");
                // after a full empty column, look at each slot only once to save time
                string text = Read(cfg.GridSlot(slot), emptyRun >= cfg.GridSize ? ReadMode.Quick : ReadMode.Normal);
                bool canEnd = !cfg.SkipGaps && slot > cfg.SortUntil;
                if (text == null && canEnd)
                {
                    // this ends the reading, so make sure it was not just a slow answer
                    game.Pause(250);
                    text = Read(cfg.GridSlot(slot), ReadMode.Normal);
                    if (text == null) { log("Reading ends here: " + Where(slot) + " is empty."); break; }
                }
                if (text == null) { log(Where(slot) + ": empty"); empty.Add(slot); emptyRun++; continue; }
                emptyRun = 0;
                WaystoneItem it = WaystoneItem.Parse(text);
                if (!it.IsWaystone) throw new StopRun("The item at " + Where(slot) + " is not a waystone. Check the source tab and the stone grid.", true);
                if (craft && !it.Corrupted && it.Tier != cfg.StartTier)
                    throw new StopRun("The stone at " + Where(slot) + " is tier " + it.Tier + ", not " + cfg.StartTier + ". No currency was used.", true);
                if (empty.Count > 0)
                {
                    if (stones.Count > 0) gaps.AddRange(empty);
                    empty.Clear();
                }
                stones.Add(new Stone { Slot = slot, Item = it });
                log(Where(slot) + ": " + it.Summary());
            }
            if (stones.Count == 0) throw new StopRun("No stone in the first slot(s) of the source tab. Check the source tab position, and use \"Show grid\" to check the stone grid. If the stones start further down, turn on \"Read the whole tab\".", true);
            int finished = stones.Count(s => CraftRules.Finished(s.Item, cfg));
            log(stones.Count + " stone(s) found: " + (stones.Count - finished) + " to craft, " + finished + " already finished. The last one is at " + Where(stones[stones.Count - 1].Slot) + ".");
            if (gaps.Count > 0)
                log(gaps.Count + " empty slot(s) between stones, skipped: " + string.Join("; ", gaps.Take(5).Select(g => Where(g)).ToArray()) + (gaps.Count > 5 ? "; ..." : ""));
        }

        void LogNeeds()
        {
            foreach (string orb in Orbs.All)
            {
                int need = 0;
                foreach (Stone s in stones)
                {
                    WaystoneItem it = s.Item;
                    if (it.Corrupted) continue;
                    // unidentified and normal stones are expected to end up with 4 modifiers
                    int mods = it.Unidentified || it.Rarity != "Rare" ? 4 : it.ModCount;
                    if (orb == Orbs.Exalted) need += Math.Min(2, Math.Max(0, CraftRules.MaxMods - mods));
                    else if (CraftRules.CanUse(orb, it, cfg)) need++;
                }
                int bank; inBank.TryGetValue(orb, out bank);
                int have = bank + orbs.Values.Where(o => o.Name == orb).Sum(o => o.Count);
                if (need > 0) log(orb + ": about " + need + " needed, " + have + " available" + (have < need ? " - this will run out" : ""));
            }
        }

        // One currency over the whole tab, slot by slot.
        void Pass(int index, string orb)
        {
            string name = "Pass " + (index + 1) + " of " + Orbs.Passes.Length + ", " + orb;
            List<Stone> todo = stones.Where(s => CraftRules.CanUse(orb, s.Item, cfg)).ToList();
            log(name + ": " + todo.Count + " stone(s)");
            for (int i = 0; i < todo.Count; i++)
            {
                Progress(name + ": " + (i + 1) + " of " + todo.Count);
                Stone s = todo[i];
                TakeOrb(orb, todo.Count - i, s);
                WaystoneItem before = s.Item;
                s.Item = Apply(orb, s.Slot, before);
                string bad = CraftRules.Unexpected(orb, before, s.Item);
                if (bad != null) throw new StopRun(orb + " gave an unexpected result at " + Where(s.Slot) + " (" + bad + ").", true);
                if (orb != Orbs.Vaal) continue;
                Crafted++;
                string outcome = CraftRules.VaalOutcome(before, s.Item);
                int n; Outcomes.TryGetValue(outcome, out n); Outcomes[outcome] = n + 1;
                if (OnVaal != null) OnVaal(before, s.Item, outcome);
            }
            DropOrb();
        }

        // Puts the currency on the cursor, fetching more from the currency tab when needed.
        void TakeOrb(string orb, int stillNeeded, Stone next)
        {
            if (held == orb) return;
            DropOrb();
            int stack = FindOrb(orb);
            if (stack < 0)
            {
                Refill(orb, stillNeeded);
                stack = FindOrb(orb);
                if (Read(cfg.GridSlot(next.Slot), ReadMode.Sure) != next.Item.Text)
                    throw new StopRun("The stone at " + Where(next.Slot) + " looks different after fetching currency. Check the source tab position.", true);
            }
            game.Click(cfg.InvSlot(stack), ClickKind.Right);
            if (cfg.HoldShift) game.HoldShift(true);
            held = orb; heldStack = stack;
        }

        // A right-click on an empty inventory slot clears an orb from the cursor.
        void DropOrb()
        {
            if (cfg.HoldShift) game.HoldShift(false);
            if (held != null && free.Count > 0) game.Click(cfg.InvSlot(free[0]), ClickKind.Right);
            held = null;
        }

        // One orb, then nothing else is clicked until the stone reads differently.
        WaystoneItem Apply(string orb, int slot, WaystoneItem before)
        {
            Point p = cfg.GridSlot(slot);
            game.Click(p, ClickKind.Left);
            long start = game.NowMs;
            while (true)
            {
                string t = game.Read(p, ReadMode.Sure);
                lastText = t; lastPoint = p;
                if (t == null)
                    throw new StopRun("Could not read the stone at " + Where(slot) + " after using " + orb + ". Check your cursor: it may hold the stone or the orb." +
                        (cfg.HoldShift ? " If this happens on the first stone, turn off \"Hold Shift\"." : ""), true);
                if (t != before.Text)
                {
                    Used++;
                    StackItem s = orbs[heldStack];
                    if (--s.Count <= 0)
                    {
                        orbs.Remove(heldStack); free.Add(heldStack); free.Sort();
                        held = null; // the stack is used up, so the cursor is empty
                    }
                    if (!cfg.HoldShift) held = null;
                    return WaystoneItem.Parse(t);
                }
                if (game.NowMs - start >= cfg.StallTimeoutMs)
                    throw new StopRun(orb + " did not change the stone at " + Where(slot) + ". You may be out of it, or the game is lagging.", true);
                game.Pause(10);
            }
        }

        int FindOrb(string orb)
        {
            foreach (KeyValuePair<int, StackItem> k in orbs) if (k.Value.Name == orb) return k.Key;
            return -1;
        }

        void Refill(string orb, int needed)
        {
            Pt pos;
            if (!cfg.OrbSlots.TryGetValue(orb, out pos) || !pos.Set)
                throw new StopRun("A stone needs " + orb + ", but its slot in the currency tab is not set.", true);
            if (free.Count == 0) throw new StopRun("No free inventory slot to fetch " + orb + ".", true);
            Progress("Fetching " + orb + "...");
            OpenTab(cfg.Currency);
            int moved = 0;
            int size = Orbs.StackSize(orb);
            int want = Math.Min((needed + size - 1) / size, free.Count);
            for (int i = 0; i < want; i++)
            {
                StackItem s = StackItem.Parse(Read(pos.P, i == 0 ? ReadMode.Sure : ReadMode.Normal));
                if (s == null || s.Count <= 0) break;
                if (s.Name != orb) throw new StopRun("The slot saved for " + orb + " holds " + s.Name + ". Set it again.", true);
                game.Click(pos.P, ClickKind.Ctrl);
                game.Pause(150);
                moved++;
            }
            if (moved == 0) throw new StopRun("Out of currency: " + orb + ".", true);
            OpenTab(cfg.Source);
            int found = 0;
            foreach (int i in free.ToList())
            {
                StackItem s = StackItem.Parse(Read(cfg.InvSlot(i), ReadMode.Normal));
                if (s == null || s.Name != orb) continue;
                orbs[i] = s; free.Remove(i);
                if (++found == moved) break;
            }
            if (found == 0) throw new StopRun(orb + " did not arrive in the inventory.", true);
        }

        // ---------- sorting ----------

        void SortAll()
        {
            foreach (Stone s in stones) if (CraftRules.Finished(s.Item, cfg)) s.Rule = cfg.Route(s.Item);
            Left = stones.Count(s => s.Rule == null);
            if (Left < stones.Count) SaveSortUntil(stones[stones.Count - 1].Slot);
            foreach (string target in stones.Where(s => s.Rule != null).Select(s => s.Rule.Target).Distinct().ToList())
            {
                List<Stone> mine = stones.Where(s => s.Rule != null && s.Rule.Target == target).ToList();
                for (int i = 0; i < mine.Count; )
                {
                    if (free.Count == 0) throw new StopRun("No free inventory slot to move stones.", true);
                    List<Stone> batch = mine.Skip(i).Take(free.Count).ToList();
                    Progress("Moving " + (i + batch.Count) + " of " + mine.Count + " to " + target);
                    MoveBatch(batch, target);
                    i += batch.Count;
                    Sorted += batch.Count;
                }
                log(mine.Count + " stone(s) moved to " + target + ".");
            }
            // Stones that stay behind can have gaps before them now. After a limited run, the next
            // stone can be right behind the last one that was read.
            SaveSortUntil(limited ? stones[stones.Count - 1].Slot + 1 : stones.Where(s => s.Rule == null).Select(s => s.Slot).DefaultIfEmpty(0).Max());
        }

        void SaveSortUntil(int slot) { if (OnSortUntil != null) OnSortUntil(slot); }

        void MoveBatch(List<Stone> batch, string target)
        {
            // With Ctrl+Shift the stones go to the open tab, not to the tab with the waystone affinity.
            ClickKind kind = cfg.DepositClick == "Ctrl" ? ClickKind.Ctrl : ClickKind.CtrlShift;
            foreach (Stone s in batch)
            {
                Point p = cfg.GridSlot(s.Slot);
                if (Read(p, ReadMode.Sure) != s.Item.Text)
                    throw new StopRun("The stone at " + Where(s.Slot) + " is not the one read before. Nothing was moved from that slot.", true);
                game.Click(p, kind);
                game.Pause(cfg.ActionDelayMs);
            }
            game.Pause(150);

            // Only touch inventory slots that were free and now hold a stone we just moved.
            List<string> expect = batch.Select(s => s.Item.Text).ToList();
            var held = new List<int>();
            foreach (int i in free)
            {
                string t = Read(cfg.InvSlot(i), ReadMode.Normal);
                if (t != null && expect.Remove(t)) held.Add(i);
                if (expect.Count == 0) break;
            }
            if (expect.Count > 0)
                throw new StopRun(expect.Count + " stone(s) did not arrive in the inventory. " + held.Count + " stone(s) for " + target + " are in your inventory.", true);

            OpenTab(cfg.Targets[target]);
            for (int attempt = 0; attempt < 2 && held.Count > 0; attempt++)
            {
                foreach (int i in held) { game.Click(cfg.InvSlot(i), kind); game.Pause(cfg.ActionDelayMs); }
                game.Pause(150);
                held = held.Where(i => Read(cfg.InvSlot(i), ReadMode.Normal) != null).ToList();
            }
            if (held.Count > 0)
                throw new StopRun(held.Count + " stone(s) did not go into " + target + " and are still in your inventory. The tab is probably full.", true);
            OpenTab(cfg.Source);
        }

        public string Totals()
        {
            string s = Crafted + " crafted, " + Sorted + " sorted, " + Left + " left in place, " + Used + " currency used";
            foreach (KeyValuePair<string, int> k in Outcomes) s += "; " + k.Key + " " + k.Value;
            return s;
        }
    }
}
