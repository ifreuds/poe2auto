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
        public List<string> ModNames = new List<string>(); // "Infernal", "of Smothering"
        public string Text = "";

        static readonly Regex TierRe = new Regex("Waystone \\(Tier (\\d+)\\)");
        static readonly Regex PropRe = new Regex("^(Waystone Drop Chance|Monster Effectiveness|Item Rarity|Pack Size|Monster Rarity): \\+?(-?\\d+)%");
        static readonly Regex ModRe = new Regex("^\\{.*\\b(Prefix|Suffix) Modifier\\b(?: \"([^\"]*)\")?");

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
                    Match h = ModRe.Match(line);
                    inMod = h.Success;
                    if (inMod) { it.ModCount++; it.ModNames.Add(h.Groups[2].Value.Trim()); }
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
        public static readonly string[] Passes = { Wisdom, Alchemy, Exalted, Vaal };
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
                case Orbs.Exalted: ok = after.Rarity == "Rare" && after.ModCount > before.ModCount && after.ModCount <= MaxMods && !after.Corrupted && after.Tier == before.Tier; break;
                default: ok = after.Corrupted && Math.Abs(after.Tier - before.Tier) <= 1; break;
            }
            return ok ? null : "before: " + before.Summary() + "; after: " + after.Summary();
        }

        // How often a currency is used on one stone before moving on.
        public static int Uses(string orb, WaystoneItem it) { return orb == Orbs.Exalted ? MaxMods - it.ModCount : 1; }

        // What the stone should be after the currency, for stones that are not read right away.
        public static WaystoneItem Predict(string orb, WaystoneItem it, int uses)
        {
            return new WaystoneItem
            {
                IsWaystone = true, Rarity = "Rare", Tier = it.Tier, Text = "", Effectiveness = it.Effectiveness,
                ModCount = orb == Orbs.Alchemy ? 4 : orb == Orbs.Exalted ? it.ModCount + uses : it.ModCount,
                Corrupted = orb == Orbs.Vaal
            };
        }

        // Does the stone look as predicted? A Vaal Orb can change anything else.
        public static bool AsPredicted(WaystoneItem guess, WaystoneItem real)
        {
            if (!real.IsWaystone || real.Unidentified || real.Corrupted != guess.Corrupted) return false;
            return guess.Corrupted || (real.Rarity == guess.Rarity && real.ModCount == guess.ModCount);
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
        public List<string> Must { get; set; }  // modifier names picked from the list
        public bool MustAll { get; set; }       // false = one of them is enough
        public List<string> Never { get; set; } // modifier names picked from the list

        public SortRule() { Enabled = true; Target = ""; Corrupted = "Any"; Avoid = ""; Must = new List<string>(); Never = new List<string>(); }

        public bool Matches(WaystoneItem it)
        {
            if (!Enabled || string.IsNullOrEmpty(Target)) return false;
            if (Tier > 0 && it.Tier != Tier) return false;
            if (Corrupted == "Yes" && !it.Corrupted) return false;
            if (Corrupted == "No" && it.Corrupted) return false;
            if (Never.Any(n => it.ModNames.Contains(n))) return false;
            if (Must.Count > 0 && !(MustAll ? Must.All(n => it.ModNames.Contains(n)) : Must.Any(n => it.ModNames.Contains(n)))) return false;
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

        int[] Limits() { return new[] { MinDrop, MinEffectiveness, MinRarity, MinPackSize, MinMods }; }

        // True when every stone that fits "other" also fits this rule. Such a rule must not stand above "other".
        public bool Covers(SortRule other)
        {
            if (!Enabled || !other.Enabled || string.IsNullOrEmpty(Target)) return false;
            if (Tier > 0 && Tier != other.Tier) return false;
            if (Corrupted != "Any" && Corrupted != other.Corrupted) return false;
            if ((Avoid ?? "").Trim().Length > 0 && Avoid != other.Avoid) return false;
            if (Never.Any(n => !other.Never.Contains(n))) return false;
            if (Must.Count > 0)
            {
                if (other.Must.Count == 0) return false;
                bool otherAll = other.MustAll || other.Must.Count == 1;
                if (MustAll && Must.Count > 1) { if (!otherAll || Must.Any(n => !other.Must.Contains(n))) return false; }
                else if (otherAll ? !other.Must.Any(n => Must.Contains(n)) : other.Must.Any(n => !Must.Contains(n))) return false;
            }
            int[] a = Limits(), b = other.Limits();
            List<int> mine = Enumerable.Range(0, a.Length).Where(i => a[i] > 0).ToList(), theirs = Enumerable.Range(0, b.Length).Where(i => b[i] > 0).ToList();
            if (mine.Count == 0) return true;
            if (theirs.Count == 0) return false;
            Func<int, bool> met = i => a[i] > 0 && b[i] >= a[i];
            bool theirsAll = other.NeedAll || theirs.Count == 1;
            if (NeedAll && mine.Count > 1) return theirsAll && mine.All(met);
            return theirsAll ? theirs.Any(met) : theirs.All(met);
        }
    }

    public class WaystoneConfig
    {
        public int StartTier { get; set; }
        public int GridSize { get; set; }            // 24 = quad tab, 12 = normal tab
        public bool SkipGaps { get; set; }           // read the whole tab; off = the first empty slot ends the stones
        public bool CloseGaps { get; set; }          // after sorting, move the last stones into the gaps
        public int SortUntil { get; set; }           // last slot of a sort that did not finish, 0 = none
        public int SkipVaalAtEffectiveness { get; set; } // 0 = always corrupt
        public string DepositClick { get; set; }     // "Ctrl+Shift" or "Ctrl"
        public string CopyHotkey { get; set; }
        public int ActionDelayMs { get; set; }
        public int TabWaitMs { get; set; }
        public int StallTimeoutMs { get; set; }
        public int EmptyWaitMs { get; set; }
        public int CheckEvery { get; set; }          // while crafting, wait for the result on every n-th stone; 1 = all
        public int StoneLimit { get; set; }          // 0 = all stones, otherwise only the first ones, for a test

        public bool GridManual { get; set; }         // the player set the stash grid, so the app must not calculate it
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
            CheckEvery = 10;
            CloseGaps = true;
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
        class Stone
        {
            public int Slot; public WaystoneItem Item; public SortRule Rule;
            public bool Guess;               // Item is a prediction, the stone was not read since
            public WaystoneItem BeforeVaal;  // set until the Vaal result was read
        }

        readonly WaystoneConfig cfg;
        readonly IGame game;
        readonly Action<string> log;
        readonly List<Stone> stones = new List<Stone>();
        readonly Dictionary<string, int> inBank = new Dictionary<string, int>();
        string held;     // currency on the cursor, kept there by holding Shift
        int heldLeft;    // how many of it are left in the currency tab
        // Inventory slots that sorting may use. Everything else in the inventory is never moved.
        readonly List<int> free = new List<int>();
        bool limited;    // reading ended at the stone limit, so more stones may follow
        string lastText;
        Point lastPoint;
        int sameStoneGap = 60; // extra ms between two orbs on one stone, grows when the second one gets lost

        public int Crafted, Sorted, Left, Used;
        public readonly Dictionary<string, int> UsedBy = new Dictionary<string, int>();   // per currency
        public readonly Dictionary<string, int> SortedTo = new Dictionary<string, int>(); // per target tab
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
            try
            {
                if (craft) CheckCurrencyTab();
                OpenTab(cfg.Source);
                ReadAll(craft);
                if (craft)
                {
                    LogNeeds();
                    Craft();
                }
                if (sort) SortAll();
            }
            finally { game.HoldShift(false); }
        }

        static void Add(Dictionary<string, int> to, string key, int by) { int n; to.TryGetValue(key, out n); to[key] = n + by; }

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
                // unidentified stones all have the same text, so one more look is enough for them
                if (t.Contains("Unidentified")) { t = game.Read(p, mode); break; }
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

        // Finds free slots for sorting, only as many as the largest batch needs. Full batches use these
        // slots without reading each one again, so every slot gets a second look here.
        void ScanInventory(int enough)
        {
            free.Clear();
            int total = WaystoneConfig.InvCols * WaystoneConfig.InvRows;
            for (int i = 0; i < total && free.Count < enough; i++)
            {
                Progress("Looking for free inventory slots to move stones, " + free.Count + " found");
                if (Read(cfg.InvSlot(i), ReadMode.Normal) == null) free.Add(i);
            }
            log("Inventory: " + free.Count + " free slot(s) to move stones with.");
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
                // Gaps of our own sorting are expected, and so are more empty slots after a full empty
                // column. Look at those only once to save time.
                bool quick = slot <= cfg.SortUntil && cfg.SortUntil > 0 || emptyRun >= cfg.GridSize;
                string text = Read(cfg.GridSlot(slot), quick ? ReadMode.Quick : ReadMode.Normal);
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
                    if (orb == Orbs.Exalted) need += Math.Max(0, CraftRules.MaxMods - mods);
                    else if (CraftRules.CanUse(orb, it, cfg)) need++;
                }
                int bank; inBank.TryGetValue(orb, out bank);
                if (need > 0) log(orb + ": about " + need + " needed, " + bank + " in the currency tab" + (bank < need ? " - this will run out" : ""));
            }
        }

        // Most stones are only clicked, and read later: right before the Vaal Orb and once after it.
        // A stone that missed an orb gets it in the next round, where every stone is checked.
        void Craft()
        {
            for (int round = 0; ; round++)
            {
                for (int i = 0; i < Orbs.Passes.Length; i++) Pass(i, Orbs.Passes[i], round > 0);
                DropOrb();
                List<Stone> unread = stones.Where(s => s.Guess).ToList();
                long start = game.NowMs;
                for (int i = 0; i < unread.Count; i++)
                {
                    Progress("Reading the results, " + (i + 1) + " of " + unread.Count);
                    Refresh(unread[i]);
                }
                if (unread.Count > 0) log("Results read: " + unread.Count + " stone(s), " + Seconds(start));
                int open = stones.Count(s => !CraftRules.Finished(s.Item, cfg));
                if (open == 0) return;
                if (round == 2) throw new StopRun(open + " stone(s) could not be finished. Press start again to continue with them.", true);
                log(open + " stone(s) missed a currency. Doing those again, one by one.");
            }
        }

        string Seconds(long start) { return ((game.NowMs - start) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"; }

        // One currency over the whole tab, slot by slot.
        void Pass(int index, string orb, bool checkAll)
        {
            string name = "Pass " + (index + 1) + " of " + Orbs.Passes.Length + ", " + orb;
            List<Stone> todo = stones.Where(s => CraftRules.CanUse(orb, s.Item, cfg)).ToList();
            if (todo.Count == 0) { log(name + ": no stone needs it"); return; }
            long start = game.NowMs;
            // what an unidentified stone turns into cannot be predicted
            int every = checkAll || orb == Orbs.Wisdom ? 1 : Math.Max(1, cfg.CheckEvery);
            for (int i = 0; i < todo.Count; i++)
            {
                Progress(name + ": " + (i + 1) + " of " + todo.Count);
                bool check = i < 3 || i % every == 0 || i == todo.Count - 1;
                Stone s = todo[i];
                while (CraftRules.CanUse(orb, s.Item, cfg))
                {
                    TakeOrb(orb, s);
                    if (orb == Orbs.Vaal)
                    {
                        // corrupting is final, so be sure that nothing is missing
                        if (s.Guess) Refresh(s);
                        if (Orbs.All.Any(o => o != orb && CraftRules.CanUse(o, s.Item, cfg))) break;
                    }
                    if (!CraftRules.CanUse(orb, s.Item, cfg)) break;
                    Use(orb, s, Math.Min(heldLeft, CraftRules.Uses(orb, s.Item)), check, false);
                }
            }
            log(name + ": " + todo.Count + " stone(s), " + Seconds(start));
        }

        // Reads a stone that was only predicted so far.
        void Refresh(Stone s)
        {
            Point p = cfg.GridSlot(s.Slot);
            WaystoneItem it = WaystoneItem.Parse(Read(p, ReadMode.Sure));
            if (!CraftRules.AsPredicted(s.Item, it))
            {
                // a late answer for the slot before, or a lost click: look again before believing it
                game.Pause(100);
                lastText = game.Read(p, ReadMode.Sure); lastPoint = p;
                it = WaystoneItem.Parse(lastText);
            }
            if (!it.IsWaystone) throw new StopRun("No waystone at " + Where(s.Slot) + " any more. Check your cursor: it may hold the stone.", true);
            Known(s, it);
        }

        // The stone was read, so its real state is known.
        void Known(Stone s, WaystoneItem it)
        {
            WaystoneItem before = s.BeforeVaal;
            s.Item = it; s.Guess = false; s.BeforeVaal = null;
            if (before == null || !it.Corrupted) return;
            string bad = CraftRules.Unexpected(Orbs.Vaal, before, it);
            if (bad != null) throw new StopRun(Orbs.Vaal + " gave an unexpected result at " + Where(s.Slot) + " (" + bad + ").", true);
            Crafted++;
            string outcome = CraftRules.VaalOutcome(before, it);
            int n; Outcomes.TryGetValue(outcome, out n); Outcomes[outcome] = n + 1;
            if (OnVaal != null) OnVaal(before, it, outcome);
        }

        // Picks the currency up in the currency tab and brings it to the source tab. Shift stays down,
        // so it remains on the cursor until another currency is needed or it runs out.
        void TakeOrb(string orb, Stone next)
        {
            if (held == orb) return;
            DropOrb();
            Pt pos;
            if (!cfg.OrbSlots.TryGetValue(orb, out pos) || !pos.Set)
                throw new StopRun("A stone needs " + orb + ", but its slot in the currency tab is not set.", true);
            OpenTab(cfg.Currency);
            StackItem s = StackItem.Parse(Read(pos.P, ReadMode.Sure));
            if (s == null || s.Count <= 0) throw new StopRun("Out of currency: " + orb + ".", true);
            if (s.Name != orb) throw new StopRun("The slot saved for " + orb + " holds " + s.Name + ". Set it again.", true);
            game.Click(pos.P, ClickKind.Right);
            game.HoldShift(true);
            held = orb; heldLeft = s.Count;
            OpenTab(cfg.Source);
            if (next.Guess) Refresh(next);
            else if (Read(cfg.GridSlot(next.Slot), ReadMode.Sure) != next.Item.Text)
                throw new StopRun("The stone at " + Where(next.Slot) + " looks different after fetching " + orb + ". It was not clicked. Check the source tab position.", true);
        }

        // Letting go of Shift clears the currency from the cursor. The pause gives the game time to
        // notice before the next click.
        void DropOrb()
        {
            game.HoldShift(false);
            if (held != null) game.Pause(100);
            held = null;
        }

        // Uses the currency on the cursor. Without a check the result is only predicted. With a check,
        // nothing else is clicked until the stone shows the result.
        void Use(string orb, Stone s, int uses, bool check, bool again)
        {
            Point p = cfg.GridSlot(s.Slot);
            WaystoneItem before = s.Item;
            for (int i = 0; i < uses; i++)
            {
                if (i > 0) game.Pause(sameStoneGap);
                game.Click(p, ClickKind.Left);
            }
            Used += uses; Add(UsedBy, orb, uses);
            heldLeft -= uses;
            if (heldLeft <= 0) held = null; // used up, so the cursor is empty
            if (orb == Orbs.Vaal) s.BeforeVaal = before;
            if (!check)
            {
                s.Item = CraftRules.Predict(orb, before, uses);
                s.Guess = true;
                return;
            }
            long start = game.NowMs;
            while (true)
            {
                string t = game.Read(p, ReadMode.Sure);
                lastText = t; lastPoint = p;
                if (t == null)
                    throw new StopRun("Could not read the stone at " + Where(s.Slot) + " after using " + orb + ". Check your cursor: it may hold the stone or the orb.", true);
                WaystoneItem it = t == before.Text ? before : WaystoneItem.Parse(t);
                int landed = 0;
                if (it != before)
                {
                    string bad = CraftRules.Unexpected(orb, before, it);
                    if (bad != null) throw new StopRun(orb + " gave an unexpected result at " + Where(s.Slot) + " (" + bad + ").", true);
                    landed = orb == Orbs.Exalted ? it.ModCount - before.ModCount : uses;
                }
                if (landed >= uses) { Known(s, it); return; }
                if (game.NowMs - start >= (again ? cfg.StallTimeoutMs : 1000))
                {
                    int lost = uses - landed;
                    if (again)
                        throw new StopRun(orb + " did not change the stone at " + Where(s.Slot) + ". You may be out of it, or the game is lagging.", true);
                    // The click got lost. If it still arrives now, the game refuses the extra one.
                    Used -= lost; Add(UsedBy, orb, -lost); heldLeft += lost; held = orb;
                    if (uses > 1) sameStoneGap = Math.Min(400, sameStoneGap + 60);
                    log(orb + " was lost at " + Where(s.Slot) + ", trying once more.");
                    s.Item = it;
                    Use(orb, s, lost, true, true);
                    return;
                }
                game.Pause(10);
            }
        }

        // ---------- sorting ----------

        void SortAll()
        {
            foreach (Stone s in stones) if (CraftRules.Finished(s.Item, cfg)) s.Rule = cfg.Route(s.Item);
            Left = stones.Count(s => s.Rule == null);
            if (Left < stones.Count) SaveSortUntil(stones[stones.Count - 1].Slot);
            if (Left < stones.Count)
                ScanInventory(stones.Where(s => s.Rule != null).GroupBy(s => s.Rule.Target).Max(g => g.Count()));
            foreach (string target in stones.Where(s => s.Rule != null).Select(s => s.Rule.Target).Distinct().ToList())
            {
                List<Stone> mine = stones.Where(s => s.Rule != null && s.Rule.Target == target).ToList();
                var texts = new HashSet<string>(mine.Select(s => s.Item.Text));
                var queue = new List<Stone>(mine);
                bool first = true;
                int stuck = 0;
                while (queue.Count > 0)
                {
                    if (free.Count == 0) throw new StopRun("No free inventory slot to move stones.", true);
                    List<Stone> batch = queue.Take(free.Count).ToList();
                    queue.RemoveRange(0, batch.Count);
                    Progress("Moving stones to " + target + ", " + (mine.Count - queue.Count) + " of " + mine.Count);
                    List<Stone> stayed = MoveBatch(batch, target, texts, first, queue.Count == 0);
                    stuck = stayed.Count == batch.Count ? stuck + 1 : 0;
                    if (stuck == 3) throw new StopRun("The stones for " + target + " do not move into the inventory.", true);
                    queue.AddRange(stayed);
                    Sorted += batch.Count - stayed.Count; Add(SortedTo, target, batch.Count - stayed.Count);
                    first = false;
                }
                log(mine.Count + " stone(s) moved to " + target + ".");
            }
            // Stones that stay behind can have gaps before them now. After a limited run, the next
            // stone can be right behind the last one that was read.
            List<int> stay = stones.Where(s => s.Rule == null).Select(s => s.Slot).ToList();
            SaveSortUntil(limited ? stones[stones.Count - 1].Slot + 1 : stay.DefaultIfEmpty(0).Max());
            if (!cfg.CloseGaps) return;
            if (limited) log("Gaps are not closed after a run with a stone limit, because the stones behind it were not read.");
            else if (CloseGaps(stay)) SaveSortUntil(Math.Max(0, stay.Count - 1));
        }

        // Fills each gap, from the first one on, with the last stone of the tab. Every slot up to the
        // last stone is known, so only the first move is checked.
        bool CloseGaps(List<int> filled)
        {
            var taken = new HashSet<int>(filled);
            List<int> gaps = Enumerable.Range(0, filled.Count).Where(i => !taken.Contains(i)).ToList();
            List<int> from = filled.Where(i => i >= filled.Count).OrderByDescending(i => i).ToList();
            if (gaps.Count == 0) return true;
            long start = game.NowMs;
            int wait = 60;
            for (int i = 0; i < gaps.Count; i++)
            {
                Progress("Closing gaps, " + (i + 1) + " of " + gaps.Count);
                MoveStone(from[i], gaps[i], wait);
                if (i > 0) continue;
                if (Read(cfg.GridSlot(gaps[0]), ReadMode.Normal) != null) continue;
                // too fast for the game: put the stone back if it is on the cursor, then try slower
                wait = 250;
                game.Click(cfg.GridSlot(from[0]), ClickKind.Left);
                game.Pause(wait);
                if (Read(cfg.GridSlot(from[0]), ReadMode.Normal) == null)
                {
                    // that click picked it up instead
                    game.Click(cfg.GridSlot(from[0]), ClickKind.Left);
                    game.Pause(wait);
                }
                MoveStone(from[0], gaps[0], wait);
                if (Read(cfg.GridSlot(gaps[0]), ReadMode.Normal) != null) continue;
                game.Click(cfg.GridSlot(from[0]), ClickKind.Left);
                log("The gaps could not be closed: the first stone did not move. Check your cursor.");
                return false;
            }
            // If a click got lost, a stone can still be on the cursor. Clicking an empty slot puts it down,
            // and does nothing when the cursor is empty. Only click a slot that was just read as empty:
            // the last gap, or the slot the last stone came from.
            foreach (int slot in new[] { gaps[gaps.Count - 1], from[gaps.Count - 1] })
            {
                if (Read(cfg.GridSlot(slot), ReadMode.Normal) != null) continue;
                game.Click(cfg.GridSlot(slot), ClickKind.Left);
                break;
            }
            log(gaps.Count + " gap(s) closed, " + Seconds(start));
            return true;
        }

        void MoveStone(int from, int to, int wait)
        {
            game.Click(cfg.GridSlot(from), ClickKind.Left);
            game.Pause(wait);
            game.Click(cfg.GridSlot(to), ClickKind.Left);
            game.Pause(wait);
        }

        void SaveSortUntil(int slot) { if (OnSortUntil != null) OnSortUntil(slot); }

        // Moves one batch and returns the stones that stayed in the source tab.
        // texts = all stones of this target. A full batch is checked at its last slots only.
        // The last batch of a target checks every slot, so nothing can end up in the next target's tab.
        List<Stone> MoveBatch(List<Stone> batch, string target, HashSet<string> texts, bool first, bool last)
        {
            // With Ctrl+Shift the stones go to the open tab, not to the tab with the waystone affinity.
            ClickKind kind = cfg.DepositClick == "Ctrl" ? ClickKind.Ctrl : ClickKind.CtrlShift;
            if (Read(cfg.GridSlot(batch[0].Slot), ReadMode.Sure) != batch[0].Item.Text)
                throw new StopRun("The stone at " + Where(batch[0].Slot) + " is not the one read before. Nothing was moved from that slot.", true);
            foreach (Stone s in batch) { game.Click(cfg.GridSlot(s.Slot), kind); game.Pause(cfg.ActionDelayMs); }
            game.Pause(150);
            lastText = batch[batch.Count - 1].Item.Text; lastPoint = cfg.GridSlot(batch[batch.Count - 1].Slot);

            // Only slots that were free before are used, and they must hold stones of this target.
            var stayed = new List<Stone>();
            List<int> arrived;
            bool allArrived = false;
            if (batch.Count == free.Count)
            {
                // the game fills free slots in order, so the last one is filled only if all are
                string t = Read(cfg.InvSlot(free[free.Count - 1]), ReadMode.Normal);
                allArrived = t != null && texts.Contains(t) && Read(cfg.GridSlot(batch[batch.Count - 1].Slot), ReadMode.Quick) == null;
            }
            if (allArrived) arrived = free.ToList();
            else
            {
                arrived = new List<int>();
                List<Stone> missing = batch.ToList();
                foreach (int i in free)
                {
                    string t = Read(cfg.InvSlot(i), ReadMode.Normal);
                    if (t == null || !texts.Contains(t)) continue;
                    arrived.Add(i);
                    int m = missing.FindIndex(s => s.Item.Text == t);
                    if (m >= 0) missing.RemoveAt(m);
                    if (missing.Count == 0) break;
                }
                foreach (Stone s in missing)
                {
                    if (Read(cfg.GridSlot(s.Slot), ReadMode.Normal) != s.Item.Text)
                        throw new StopRun("The stone from " + Where(s.Slot) + " did not arrive in the inventory. " + arrived.Count + " stone(s) for " + target + " are in your inventory.", true);
                    stayed.Add(s);
                }
            }

            OpenTab(cfg.Targets[target]);
            List<int> check = !last || stayed.Count > 0 ? arrived.Skip(Math.Max(0, arrived.Count - 1)).ToList() : first ? arrived : free.ToList();
            List<int> click = arrived;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                foreach (int i in click) { game.Click(cfg.InvSlot(i), kind); game.Pause(cfg.ActionDelayMs); }
                game.Pause(150);
                click = StillThere(check, texts);
                if (click.Count == 0) break;
                if (check.Count < arrived.Count) { check = arrived; click = StillThere(check, texts); }
            }
            if (click.Count > 0)
                throw new StopRun(click.Count + " stone(s) did not go into " + target + " and are still in your inventory. The tab is probably full.", true);
            OpenTab(cfg.Source);
            return stayed;
        }

        List<int> StillThere(List<int> slots, HashSet<string> texts)
        {
            return slots.Where(i => { string t = Read(cfg.InvSlot(i), ReadMode.Quick); return t != null && texts.Contains(t); }).ToList();
        }

        public string Totals()
        {
            string s = Crafted + " crafted, " + Sorted + " sorted, " + Left + " left in place, " + Used + " currency used";
            foreach (KeyValuePair<string, int> k in Outcomes) s += "; " + k.Key + " " + k.Value;
            return s;
        }
    }
}
