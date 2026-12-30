// Tablet crafter: item reader, crafting goals, sorting filters, the "what next" decision and the run logic.
// Nothing here touches Windows input directly, see IGame in Waystone.cs. TestTablet.cs runs
// the whole loop against a simulated stash.
//
// The setup (stash grid, inventory, tabs, currency slots) is the same as for waystones, so
// TabletConfig extends WaystoneConfig. The run differs: every result is read, because the next
// currency depends on it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    // ---------------- modifiers ----------------

    // One line of tablet-mods.json.
    public class TabletMod
    {
        public string Name { get; set; }        // empty for Temple modifiers, the game data has no name
        public string Affix { get; set; }       // prefix / suffix
        public List<string> Types { get; set; } // "Any" = every tablet
        public string Text { get; set; }        // also the id
        public string Group { get; set; }       // two modifiers of one group cannot be on one tablet
        public List<long> Trade { get; set; }   // its numbers on the trade site, some have two
        public bool Lower { get; set; }         // the trade site counts it below zero: 25% reduced is -25% increased

        static readonly Regex RangeRe = new Regex("\\((\\d+)-(\\d+)\\)");

        public bool IsPrefix { get { return Affix == "prefix"; } }
        public bool OnType(string type) { return Types.Contains("Any") || Types.Contains(type); }
        public bool HasRange { get { return RangeRe.IsMatch(Text); } }
        public int Lowest { get { return Bound(true); } }
        public int Highest { get { return Bound(false); } }

        // some ranges are written backwards, like (30-20)
        int Bound(bool low)
        {
            Match m = RangeRe.Match(Text);
            if (!m.Success) return 0;
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
            return low ? Math.Min(a, b) : Math.Max(a, b);
        }

        public string Norm() { return CraftParser.Normalize(RangeRe.Replace(Text, "1")); }
    }

    public class TabletMods
    {
        public static readonly string[] Types = { "Abyss", "Breach", "Delirium", "Expedition", "Irradiated", "Overseer", "Ritual", "Temple" };
        public readonly List<TabletMod> All;
        readonly Dictionary<string, TabletMod> byText;

        public TabletMods(List<TabletMod> all)
        {
            All = all;
            byText = all.ToDictionary(m => m.Text);
        }

        public static TabletMods Load(string json) { return new TabletMods(new JavaScriptSerializer().Deserialize<List<TabletMod>>(json)); }

        public TabletMod Get(string text) { TabletMod m; return byText.TryGetValue(text ?? "", out m) ? m : null; }

        public List<TabletMod> For(string type) { return All.Where(m => m.OnType(type)).ToList(); }

        // The name comes first: some Overseer modifiers can print the same text as a general one.
        public TabletMod Find(string type, AffixBlock b)
        {
            List<TabletMod> can = All.Where(m => m.Affix == b.Affix && m.OnType(type)).ToList();
            return (b.Name.Length > 0 ? can.FirstOrDefault(m => m.Name == b.Name) : null)
                ?? can.FirstOrDefault(m => b.Norm.Contains(m.Norm()));
        }
    }

    // ---------------- reading a tablet ----------------

    public class RolledMod
    {
        public TabletMod Mod;    // null = not in tablet-mods.json
        public bool IsPrefix;
        public double Roll;
        public string Line;
    }

    public class TabletItem
    {
        public bool IsTablet, Unidentified, Corrupted;
        public string Rarity = "", Type = "", Text = "";
        public int UsesLeft;
        public List<RolledMod> Mods = new List<RolledMod>();

        static readonly Regex TypeRe = new Regex("\\b(" + string.Join("|", TabletMods.Types) + ") Tablet\\b");
        static readonly Regex UsesRe = new Regex("^(\\d+) uses? remaining");
        static readonly Regex RollRe = new Regex("(\\d+(?:\\.\\d+)?)\\(\\d");

        public static TabletItem Parse(string text, TabletMods mods)
        {
            var it = new TabletItem { Text = text ?? "" };
            foreach (string raw in it.Text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line == "Item Class: Tablet" || line == "Item Class: Tablets") it.IsTablet = true;
                else if (line.StartsWith("Rarity: ")) it.Rarity = line.Substring(8).Trim();
                else if (line == "Unidentified") it.Unidentified = true;
                else if (line == "Corrupted" || line == "Twice Corrupted") it.Corrupted = true;
                Match m = UsesRe.Match(line);
                if (m.Success) it.UsesLeft = int.Parse(m.Groups[1].Value);
                m = TypeRe.Match(line);
                if (m.Success && it.Type.Length == 0) it.Type = m.Groups[1].Value;
            }
            foreach (AffixBlock b in CraftParser.Parse(it.Text))
            {
                var r = new RolledMod { Mod = mods.Find(it.Type, b), IsPrefix = b.Affix == "prefix", Line = string.Join(" / ", b.Lines.ToArray()) };
                Match m = RollRe.Match(r.Line);
                if (m.Success) r.Roll = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                // the game can write a roll of 1 as a word
                else if (r.Mod != null) r.Roll = r.Mod.Lowest;
                it.Mods.Add(r);
            }
            return it;
        }

        public RolledMod Has(TabletMod mod) { return Mods.FirstOrDefault(m => m.Mod == mod); }

        public string Summary()
        {
            if (!IsTablet) return "not a tablet";
            return Rarity + " " + Type + (Unidentified ? ", unidentified" : "") + (Corrupted ? ", corrupted" : "") + ", " + UsesLeft + " use(s)" +
                (Mods.Count > 0 ? ": " + string.Join("; ", Mods.Select(m => m.Line).ToArray()) : "");
        }
    }

    // ---------------- lists of modifiers ----------------

    public class WantedMod
    {
        public string Mod { get; set; }     // TabletMod.Text
        public int Min { get; set; }        // 0 = any roll
        public bool Regal { get; set; }     // only read from files before version 1.5, see TabletConfig.Upgrade
    }

    // How a tablet does against a list of modifiers. Goals and filters both use it.
    public static class Fit
    {
        static bool Good(WantedMod w, TabletItem it, TabletMods mods)
        {
            TabletMod m = mods.Get(w.Mod);
            RolledMod r = m == null ? null : it.Has(m);
            return r != null && r.Roll >= w.Min;
        }

        public static int Have(List<WantedMod> list, TabletItem it, TabletMods mods) { return list.Count(w => Good(w, it, mods)); }

        // Is one of the listed prefixes (or suffixes) on the tablet?
        public static bool HasSide(List<WantedMod> list, TabletItem it, TabletMods mods, bool prefix) { return list.Any(w => Good(w, it, mods) && mods.Get(w.Mod).IsPrefix == prefix); }

        // Has it a listed prefix and a listed suffix, or can it still get what is missing?
        public static bool PairPossible(List<WantedMod> list, TabletItem it, TabletMods mods, int perSide)
        {
            List<TabletMod> open = Open(list, it, mods, perSide);
            bool pre = HasSide(list, it, mods, true), suf = HasSide(list, it, mods, false);
            if (pre || suf) return (pre || open.Any(m => m.IsPrefix)) && (suf || open.Any(m => !m.IsPrefix));
            return open.Any(p => p.IsPrefix && open.Any(s => !s.IsPrefix && (p.Group.Length == 0 || p.Group != s.Group)));
        }

        // Listed modifiers that can still be added, with room for perSide prefixes and suffixes.
        public static List<TabletMod> Open(List<WantedMod> list, TabletItem it, TabletMods mods, int perSide)
        {
            return list.Select(w => mods.Get(w.Mod)).Where(m => m != null && m.OnType(it.Type) && it.Has(m) == null
                && !(m.Group.Length > 0 && it.Mods.Any(r => r.Mod != null && r.Mod.Group == m.Group))
                && it.Mods.Count(r => r.IsPrefix == m.IsPrefix) < perSide).ToList();
        }
    }

    // ---------------- crafting goals ----------------

    // What makes a magic tablet of one type worth a regal. It has nothing to do with sorting.
    public class TabletGoal
    {
        public const string Check = "Check", Alchemy = "Alchemy", Off = "Off";
        public string Type { get; set; }          // one of TabletMods.Types
        public string Mode { get; set; }          // Check = look at the magic tablet, Alchemy = always reroll, Off = do not craft
        public bool Pair { get; set; }            // needs a good prefix and a good suffix, not just one of them
        public List<WantedMod> Good { get; set; }

        public TabletGoal() { Type = ""; Mode = Check; Good = new List<WantedMod>(); }

        // Without a good modifier nothing tells a good tablet from a bad one, so nothing is spent on it.
        public bool Crafts { get { return Mode == Alchemy || Mode == Check && Good.Count > 0; } }

        public bool IsGood(TabletItem it, TabletMods mods)
        {
            return Pair ? Fit.HasSide(Good, it, mods, true) && Fit.HasSide(Good, it, mods, false) : Fit.Have(Good, it, mods) > 0;
        }

        // Can one more modifier on the magic tablet still make it good?
        public bool CanBeGood(TabletItem it, TabletMods mods)
        {
            return IsGood(it, mods) || (Pair ? Fit.PairPossible(Good, it, mods, 1) : Fit.Open(Good, it, mods, 1).Count > 0);
        }

        public bool Possible(TabletMods mods) { return Mode != Check || CanBeGood(new TabletItem { Type = Type }, mods); }
    }

    // ---------------- sorting filters ----------------

    public class TabletFilter
    {
        public bool Enabled { get; set; }
        public string Type { get; set; }    // "Any" or one of TabletMods.Types
        public string Target { get; set; }
        public int Need { get; set; }       // how many of the wanted modifiers must be there
        public bool Pair { get; set; }      // among them must be a prefix and a suffix
        public bool RegalPair { get; set; } // only read from files before version 1.5, see TabletConfig.Upgrade
        public List<WantedMod> Wanted { get; set; }
        public List<string> Never { get; set; }
        public double Price { get; set; }   // typed in by the player
        public string Coin { get; set; }    // the currency of the price, "" = TabletConfig.PriceIn
        public string PriceDate { get; set; }
        public string PriceFrom { get; set; } // "" = looked up for this filter, Magic or Sum = taken over from the starter setup
        public string StartKey { get; set; }  // "" or the modifiers that the starter setup gave it
        public string League { get; set; }

        public const string Magic = "magic", Sum = "sum";

        // The wanted modifiers as one text. A filter still belongs to the starter setup while this is its StartKey.
        public string Key { get { return KeyOf(Wanted.Select(w => w.Mod)); } }
        public static string KeyOf(IEnumerable<string> mods) { return string.Join("|", mods.OrderBy(m => m, StringComparer.Ordinal).ToArray()); }

        public TabletFilter() { Enabled = true; Type = "Any"; Target = ""; Need = 1; Wanted = new List<WantedMod>(); Never = new List<string>(); Coin = ""; PriceDate = ""; PriceFrom = ""; StartKey = ""; League = ""; }

        public int Needed { get { return Math.Min(Math.Max(Pair ? 2 : 1, Need), Wanted.Count); } }

        bool Allows(TabletItem it) { return For(it.Type) && !it.Mods.Any(m => m.Mod != null && Never.Contains(m.Mod.Text)); }

        public bool Matches(TabletItem it, TabletMods mods)
        {
            return Allows(it) && Fit.Have(Wanted, it, mods) >= Needed && (!Pair || Fit.HasSide(Wanted, it, mods, true) && Fit.HasSide(Wanted, it, mods, false));
        }

        // Is there any tablet with 2 prefixes and 2 suffixes that fits?
        public bool Possible(TabletMods mods)
        {
            return (Type == "Any" ? TabletMods.Types : new[] { Type }).Any(t =>
            {
                var empty = new TabletItem { Type = t };
                List<TabletMod> open = Fit.Open(Wanted, empty, mods, 2);
                Func<bool, int> fit = prefix => Math.Min(2, open.Where(m => m.IsPrefix == prefix).GroupBy(m => m.Group.Length > 0 ? m.Group : m.Text).Count());
                return fit(true) + fit(false) >= Needed && (!Pair || Fit.PairPossible(Wanted, empty, mods, 2));
            });
        }

        public bool For(string type) { return Enabled && (Type == "Any" || Type == type); }

        public string Title() { return Target.Length > 0 ? Target : Type; }
    }

    // ---------------- starter setup ----------------

    // One suffix that is worth something on a magic tablet.
    public class StartMod
    {
        public string Mod { get; set; }
        public int Min { get; set; }
        public double Price { get; set; }     // of a magic tablet with it, typed in
        public string PriceDate { get; set; }
        public string League { get; set; }

        public StartMod() { Mod = ""; PriceDate = ""; League = ""; }
    }

    // The quick way to fill both lists for one tablet type: goals and filters are made from priced suffixes.
    public class TabletStart
    {
        public const int PairsOf = 5; // pairs are made of the most valuable ones only, or the list gets too long
        public string Type { get; set; }
        public string Coin { get; set; }
        public List<StartMod> Mods { get; set; }

        public TabletStart() { Type = ""; Coin = ""; Mods = new List<StartMod>(); }

        // Two suffixes of one tablet, the most valuable pair first. A finished tablet has room for exactly two.
        public List<StartMod[]> Pairs(TabletMods mods)
        {
            List<StartMod> top = Mods.Where(m => m.Price > 0).OrderByDescending(m => m.Price).Take(PairsOf).ToList();
            var all = new List<StartMod[]>();
            for (int i = 0; i < top.Count; i++)
                for (int j = i + 1; j < top.Count; j++)
                {
                    TabletMod a = mods.Get(top[i].Mod), b = mods.Get(top[j].Mod);
                    if (a != null && b != null && (a.Group.Length == 0 || a.Group != b.Group)) all.Add(new[] { top[i], top[j] });
                }
            return all.OrderByDescending(p => p[0].Price + p[1].Price).ToList();
        }
    }

    // ---------------- settings and decisions ----------------

    public static class TabletOrbs
    {
        public const string Transmute = "Orb of Transmutation";
        public const string Augment = "Orb of Augmentation";
        public const string Regal = "Regal Orb";
        // one pass over the tab for each, in this order
        public static readonly string[] Passes = { Orbs.Wisdom, Transmute, Augment, Regal, Orbs.Exalted, Orbs.Alchemy };
    }

    public class TabletConfig : WaystoneConfig
    {
        public const int FullMods = 4;
        public const string Exalted = "Exalted Orb", Divine = "Divine Orb", Chaos = "Chaos Orb";
        public const string LowTab = "Few uses left"; // the target tab for tablets below MinUses
        public int Version { get; set; }     // 0 = written before 1.5, see Upgrade
        public List<TabletGoal> Goals { get; set; }
        public List<TabletFilter> Filters { get; set; }
        public List<TabletStart> Starts { get; set; }
        public int MinUses { get; set; }     // tablets with fewer uses left are never crafted or sold
        public bool MoveLow { get; set; }    // sorting moves them to LowTab, otherwise they stay
        public string League { get; set; }   // saved with new prices
        public string PriceIn { get; set; }  // the currency of new prices
        public double ChaosPerDivine { get; set; } // from the exchange feed, only to compare prices in different currencies
        public double ExaltedPerDivine { get; set; }

        public TabletConfig()
        {
            Goals = new List<TabletGoal>();
            Filters = new List<TabletFilter>();
            Starts = new List<TabletStart>();
            MinUses = 10;
            League = "";
            StoneLimit = 5;
            PriceIn = Chaos;
            ChaosPerDivine = 16; ExaltedPerDivine = 380; // the feed of 2026-12-29, until the app has read a newer one
        }

        // Before 1.5 one list of filters decided both the crafting and the tab, and prices were in Exalted Orbs.
        public void Upgrade(TabletMods mods)
        {
            if (Version >= 2) return;
            Version = 2;
            foreach (TabletFilter f in Filters) if (f.Price > 0 && string.IsNullOrEmpty(f.Coin)) f.Coin = Exalted;
            foreach (string type in TabletMods.Types)
            {
                List<TabletFilter> mine = Filters.Where(f => f.For(type) && f.Wanted.Count > 0).ToList();
                if (mine.Count == 0 || Goals.Any(x => x.Type == type)) continue;
                var goal = new TabletGoal { Type = type, Pair = mine.All(f => f.RegalPair) };
                foreach (TabletFilter f in mine)
                    foreach (WantedMod w in f.Wanted.Where(w => f.RegalPair || w.Regal || !f.Wanted.Any(x => x.Regal)))
                    {
                        TabletMod m = mods.Get(w.Mod);
                        if (m == null || !m.OnType(type)) continue;
                        WantedMod there = goal.Good.FirstOrDefault(x => x.Mod == w.Mod);
                        if (there != null) there.Min = Math.Min(there.Min, w.Min);
                        else goal.Good.Add(new WantedMod { Mod = w.Mod, Min = w.Min });
                    }
                if (goal.Good.Count > 0) Goals.Add(goal);
            }
        }

        public TabletGoal Goal(string type) { return Goals.FirstOrDefault(g => g.Type == type); }

        // Fills the good modifiers and the filters of one type from its starter setup. It can be done again after a change:
        // prices typed into a filter stay, and so does everything the player made or changed.
        public void Submit(TabletStart s, TabletMods mods)
        {
            TabletGoal goal = Goal(s.Type);
            if (goal == null) Goals.Add(goal = new TabletGoal { Type = s.Type });
            goal.Mode = TabletGoal.Check;
            goal.Good.RemoveAll(w => { TabletMod m = mods.Get(w.Mod); return m == null || !m.IsPrefix; });
            if (goal.Good.Count == 0) goal.Pair = false;
            goal.Good.AddRange(s.Mods.Select(m => new WantedMod { Mod = m.Mod, Min = m.Min }));

            List<TabletFilter> old = Filters.Where(f => f.Type == s.Type && f.StartKey.Length > 0 && f.StartKey == f.Key).ToList();
            var keep = new List<TabletFilter>();
            Action<StartMod[], double, string> add = (of, price, from) =>
            {
                string key = TabletFilter.KeyOf(of.Select(m => m.Mod));
                TabletFilter f = old.FirstOrDefault(x => x.StartKey == key);
                if (f == null) Filters.Add(f = new TabletFilter { Type = s.Type, Target = s.Type + (of.Length > 1 ? " pairs" : ""), StartKey = key, PriceFrom = from });
                keep.Add(f);
                f.Wanted = of.Select(m => new WantedMod { Mod = m.Mod, Min = m.Min }).ToList();
                f.Need = of.Length; f.Pair = false;
                if (f.Price > 0 && f.PriceFrom.Length == 0) return;
                f.Price = price; f.PriceFrom = from; f.Coin = s.Coin.Length > 0 ? s.Coin : PriceIn;
                f.PriceDate = price > 0 ? of.Min(m => m.PriceDate) : ""; f.League = of[0].League; // a pair is as old as its older price
            };
            foreach (StartMod[] p in s.Pairs(mods)) add(p, p[0].Price + p[1].Price, TabletFilter.Sum);
            foreach (StartMod m in s.Mods.OrderByDescending(m => m.Price)) add(new[] { m }, m.Price, TabletFilter.Magic);
            Filters.RemoveAll(f => old.Contains(f) && !keep.Contains(f) && (f.PriceFrom.Length > 0 || f.Price <= 0));
        }

        public string CoinOf(TabletFilter f) { return string.IsNullOrEmpty(f.Coin) ? PriceIn : f.Coin; }

        public double InChaos(TabletFilter f)
        {
            string coin = CoinOf(f);
            return f.Price * (coin == Divine ? ChaosPerDivine : coin == Exalted ? ChaosPerDivine / ExaltedPerDivine : 1);
        }

        // Tablets that crafting and the filters may touch.
        public bool Usable(TabletItem it) { return it.IsTablet && it.Type.Length > 0 && it.Rarity != "Unique" && it.UsesLeft >= MinUses; }

        bool Low(TabletItem it) { return it.IsTablet && it.Rarity != "Unique" && it.UsesLeft > 0 && it.UsesLeft < MinUses; }

        // The currency this tablet needs next, or null when it is done. Only the goals count here.
        public string Next(TabletItem it, TabletMods mods)
        {
            if (!Usable(it) || it.Corrupted) return null;
            TabletGoal goal = Goal(it.Type);
            if (goal == null || !goal.Crafts) return null;
            if (it.Unidentified) return Orbs.Wisdom;
            bool check = goal.Mode == TabletGoal.Check;
            if (it.Rarity == "Normal") return check ? TabletOrbs.Transmute : Orbs.Alchemy;
            if (it.Rarity == "Magic")
            {
                // no augment when it cannot make the tablet good any more
                if (!check || !goal.CanBeGood(it, mods)) return Orbs.Alchemy;
                return it.Mods.Count < 2 ? TabletOrbs.Augment : TabletOrbs.Regal;
            }
            // after the regal; an alchemy gives all 4 at once
            return it.Rarity == "Rare" && it.Mods.Count < FullMods && check && goal.IsGood(it, mods) ? Orbs.Exalted : null;
        }

        // The filter that decides the tab: highest price, then the one that asks for more, then list order.
        public TabletFilter Best(TabletItem it, TabletMods mods)
        {
            if (!Usable(it) || it.Unidentified || it.Rarity != "Rare" || Next(it, mods) != null) return null;
            return Filters.Where(f => f.Target.Length > 0 && f.Matches(it, mods))
                .OrderByDescending(f => InChaos(f)).ThenByDescending(f => f.Needed).FirstOrDefault();
        }

        // The tab that sorting moves this tablet to, or null when it stays.
        public string TabFor(TabletItem it, TabletMods mods)
        {
            if (Low(it)) return MoveLow ? LowTab : null;
            TabletFilter f = Best(it, mods);
            return f == null ? null : f.Target;
        }

        public List<string> MissingSetup(bool craft, bool sort, TabletMods mods)
        {
            var m = new List<string>();
            List<TabletFilter> on = Filters.Where(f => f.Enabled).ToList();
            if (craft)
            {
                if (!Goals.Any(g => g.Crafts)) m.Add("a good modifier");
                foreach (TabletGoal g in Goals.Where(g => g.Crafts && !g.Possible(mods))) m.Add("a good prefix and a good suffix for " + g.Type);
            }
            if (sort)
            {
                if (on.Count == 0 && !MoveLow) m.Add("at least one filter");
                foreach (TabletFilter f in on.Where(f => !f.Possible(mods)))
                    m.Add("a filter that is possible (\"" + f.Title() + "\" can't get what it asks for: a tablet has 2 prefixes and 2 suffixes)");
            }
            if (!Source.Tab.Set) m.Add("source tab");
            if (!GridFirst.Set || !GridLast.Set) m.Add("first and last tablet slot");
            if (craft)
            {
                if (!Currency.Tab.Set) m.Add("currency tab");
                foreach (string o in TabletOrbs.Passes) if (!OrbSlots.ContainsKey(o) || !OrbSlots[o].Set) m.Add(o + " slot");
            }
            if (sort)
            {
                if (!InvFirst.Set || !InvLast.Set) m.Add("first and last inventory slot");
                if (on.Any(f => f.Target.Length == 0)) m.Add("a tab name for every filter");
                foreach (string t in on.Select(f => f.Target).Concat(MoveLow ? new[] { LowTab } : new string[0]).Where(t => t.Length > 0).Distinct())
                    if (!Targets.ContainsKey(t) || !Targets[t].Tab.Set) m.Add("tab \"" + t + "\"");
            }
            return m;
        }
    }

    // ---------------- the run ----------------

    public class TabletRunner
    {
        class Tab { public int Slot; public TabletItem Item; public string Target; }

        readonly TabletConfig cfg;
        readonly TabletMods mods;
        readonly IGame game;
        readonly Action<string> log;
        readonly List<Tab> tablets = new List<Tab>(); // only the ones this run works on
        readonly List<int> free = new List<int>();    // inventory slots that sorting may use
        string held;        // currency on the cursor, kept there by holding Shift
        int heldLeft;
        string lastText;
        Point lastPoint;
        int lastSlot;  // last slot with a tablet
        readonly List<int> staying = new List<int>(); // slots of the tablets that sorting will not move
        bool limited;

        public int Crafted, Sorted, Left, Used;
        public readonly Dictionary<string, int> UsedBy = new Dictionary<string, int>();   // per currency
        public readonly Dictionary<string, int> SortedTo = new Dictionary<string, int>(); // per target tab
        public Action<string> OnProgress;
        public Action<TabletRoll> OnRoll; // what each orb added
        public Action<int> OnSortUntil; // keep this in SortUntil for the next run

        public TabletRunner(TabletConfig cfg, TabletMods mods, IGame game, Action<string> log)
        {
            this.cfg = cfg; this.mods = mods; this.game = game; this.log = log;
        }

        public void Run(bool craft, bool sort)
        {
            List<string> missing = cfg.MissingSetup(craft, sort, mods);
            if (missing.Count > 0) throw new StopRun("Set these first: " + string.Join(", ", missing.ToArray()), true);
            try
            {
                if (craft) CheckCurrencyTab();
                OpenTab(cfg.Source);
                ReadAll(craft, sort);
                if (craft) Craft();
                if (sort) SortAll();
            }
            finally { game.HoldShift(false); }
        }

        static void Add(Dictionary<string, int> to, string key, int by) { int n; to.TryGetValue(key, out n); to[key] = n + by; }

        void Progress(string s) { if (OnProgress != null) OnProgress(s); }

        string Where(int slot) { return "column " + (slot / cfg.GridSize + 1) + ", row " + (slot % cfg.GridSize + 1); }

        void OpenTab(TabRef t)
        {
            if (t.Folder.Set) { game.Click(t.Folder.P, ClickKind.Left); game.Pause(cfg.TabWaitMs); }
            game.Click(t.Tab.P, ClickKind.Left);
            game.Pause(cfg.TabWaitMs);
            lastText = null;
        }

        // Right after the cursor moves, the game can still answer with the previous slot's item.
        // Two slots can hold the same text, so ask again a few times, then accept it.
        string Read(Point p, ReadMode mode)
        {
            string t = game.Read(p, mode);
            for (int i = 0; i < 2 && t != null && t == lastText && p != lastPoint; i++)
            {
                game.Pause(60);
                t = game.Read(p, mode);
                // normal and unidentified tablets often look the same, one more look is enough
                if (t != null && (t.Contains("Unidentified") || t.Contains("Rarity: Normal"))) break;
            }
            lastText = t; lastPoint = p;
            return t;
        }

        TabletItem ReadTablet(int slot)
        {
            TabletItem it = TabletItem.Parse(Read(cfg.GridSlot(slot), ReadMode.Sure), mods);
            if (!it.IsTablet) throw new StopRun("No tablet at " + Where(slot) + " any more. Check your cursor: it may hold the tablet.", true);
            return it;
        }

        void CheckCurrencyTab()
        {
            Progress("Counting currency in the currency tab");
            OpenTab(cfg.Currency);
            foreach (string orb in TabletOrbs.Passes)
            {
                StackItem s = StackItem.Parse(Read(cfg.OrbSlots[orb].P, ReadMode.Normal));
                if (s != null && s.Name != orb) throw new StopRun("The slot saved for " + orb + " holds " + s.Name + ". Set it again.", true);
                log(orb + ": " + (s == null ? "none in the currency tab" : s.Count + " in the currency tab"));
            }
        }

        // Reads from the top left to the first empty slot, or until the limit is reached.
        // Gaps left by earlier sorting (up to SortUntil) are skipped.
        void ReadAll(bool craft, bool sort)
        {
            int total = cfg.GridSize * cfg.GridSize, seen = 0, done = 0, used = 0, notCrafted = 0, emptyRun = 0;
            for (int slot = 0; slot < total; slot++)
            {
                if (cfg.StoneLimit > 0 && tablets.Count >= cfg.StoneLimit) { limited = true; log("Reading ends here: the limit of " + cfg.StoneLimit + " tablet(s) is reached."); break; }
                Progress("Reading the source tab, slot " + (slot + 1) + " of " + total + ", " + tablets.Count + " tablet(s) to work on");
                bool gapOk = cfg.SkipGaps || cfg.SortUntil > 0 && slot <= cfg.SortUntil;
                string text = Read(cfg.GridSlot(slot), gapOk && (!cfg.SkipGaps || emptyRun >= cfg.GridSize) ? ReadMode.Quick : ReadMode.Normal);
                if (text == null && !gapOk)
                {
                    // this ends the reading, so make sure it was not just a slow answer
                    game.Pause(250);
                    text = Read(cfg.GridSlot(slot), ReadMode.Normal);
                    if (text == null) { log("Reading ends here: " + Where(slot) + " is empty."); break; }
                }
                if (text == null) { emptyRun++; continue; }
                emptyRun = 0; seen++; lastSlot = slot;
                TabletItem it = TabletItem.Parse(text, mods);
                if (!it.IsTablet) throw new StopRun("The item at " + Where(slot) + " is not a tablet. Check the source tab and the grid. No currency was used.", true);
                string next = cfg.Next(it, mods);
                log(Where(slot) + ": " + it.Summary());
                foreach (RolledMod r in it.Mods.Where(r => r.Mod == null)) log("  Not in the modifier list: " + r.Line);
                if (craft && next != null || sort && next == null && cfg.TabFor(it, mods) != null) { tablets.Add(new Tab { Slot = slot, Item = it }); continue; }
                staying.Add(slot);
                if (it.UsesLeft < cfg.MinUses) used++;
                else if (!cfg.Usable(it) || craft && next == null && it.Rarity != "Rare") notCrafted++;
                else done++;
            }
            if (seen == 0) throw new StopRun("No tablet in the first slot(s) of the source tab. Check the source tab position, and use \"Show grid\" to check the grid.", true);
            log(seen + " tablet(s) read, " + tablets.Count + " to work on. Left alone: " + used + " with fewer than " + cfg.MinUses + " uses, " + notCrafted + " that you don't craft, " + done + " with nothing to do.");
        }

        // ---------- crafting ----------

        void Craft()
        {
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < TabletOrbs.Passes.Length; i++) Pass(i, TabletOrbs.Passes[i]);
                if (tablets.All(t => cfg.Next(t.Item, mods) == null)) { DropOrb(); return; }
            }
            throw new StopRun("Some tablets could not be finished. Press start again to continue with them.", true);
        }

        void Pass(int index, string orb)
        {
            string name = "Pass " + (index + 1) + " of " + TabletOrbs.Passes.Length + ", " + orb;
            List<Tab> todo = tablets.Where(t => cfg.Next(t.Item, mods) == orb).ToList();
            if (todo.Count == 0) { log(name + ": no tablet needs it"); return; }
            long start = game.NowMs;
            for (int i = 0; i < todo.Count; i++)
            {
                Progress(name + ": " + (i + 1) + " of " + todo.Count);
                Tab t = todo[i];
                while (cfg.Next(t.Item, mods) == orb)
                {
                    TakeOrb(orb);
                    // Look again before the click. A wrong belief here could reroll a good tablet.
                    TabletItem now = ReadTablet(t.Slot);
                    if (now.Text != t.Item.Text)
                    {
                        if (now.Type != t.Item.Type) throw new StopRun("The tablet at " + Where(t.Slot) + " is not the one read before. It was not clicked. Check the source tab position.", true);
                        t.Item = now;
                        continue;
                    }
                    Use(orb, t);
                }
            }
            log(name + ": " + todo.Count + " tablet(s), " + ((game.NowMs - start) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s");
        }

        // Picks the currency up in the currency tab and brings it to the source tab. Shift stays down,
        // so it remains on the cursor until another currency is needed or it runs out.
        void TakeOrb(string orb)
        {
            if (held == orb) return;
            DropOrb();
            OpenTab(cfg.Currency);
            Point p = cfg.OrbSlots[orb].P;
            StackItem s = StackItem.Parse(Read(p, ReadMode.Sure));
            if (s == null || s.Count <= 0) throw new StopRun("Out of currency: " + orb + ".", true);
            if (s.Name != orb) throw new StopRun("The slot saved for " + orb + " holds " + s.Name + ". Set it again.", true);
            game.Click(p, ClickKind.Right);
            game.HoldShift(true);
            held = orb; heldLeft = s.Count;
            OpenTab(cfg.Source);
        }

        // Letting go of Shift clears the currency from the cursor.
        void DropOrb()
        {
            game.HoldShift(false);
            if (held != null) game.Pause(100);
            held = null;
        }

        static string Unexpected(string orb, TabletItem before, TabletItem after)
        {
            bool ok = after.IsTablet && after.Type == before.Type && !after.Corrupted && !after.Unidentified;
            if (ok) switch (orb)
            {
                case Orbs.Wisdom: break;
                case TabletOrbs.Transmute: ok = after.Rarity == "Magic" && after.Mods.Count >= 1; break;
                case TabletOrbs.Augment: ok = after.Rarity == "Magic" && after.Mods.Count > before.Mods.Count; break;
                case Orbs.Alchemy: ok = after.Rarity == "Rare" && after.Mods.Count > 0; break;
                default: ok = after.Rarity == "Rare" && after.Mods.Count > before.Mods.Count; break;
            }
            return ok ? null : "before: " + before.Summary() + "; after: " + after.Summary();
        }

        // One click, then nothing else until the tablet shows the result. A click that got lost is
        // repeated once. If the first one still arrives, the game refuses the second, because the tablet
        // has the wrong rarity by then or is full.
        void Use(string orb, Tab t)
        {
            Point p = cfg.GridSlot(t.Slot);
            TabletItem before = t.Item;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                game.Click(p, ClickKind.Left);
                long start = game.NowMs;
                while (game.NowMs - start < (attempt == 0 ? 1000 : cfg.StallTimeoutMs))
                {
                    string text = game.Read(p, ReadMode.Sure);
                    lastText = text; lastPoint = p;
                    if (text == null) throw new StopRun("Could not read the tablet at " + Where(t.Slot) + " after using " + orb + ". Check your cursor: it may hold the tablet or the orb.", true);
                    if (text == before.Text) { game.Pause(10); continue; }
                    TabletItem after = TabletItem.Parse(text, mods);
                    string bad = Unexpected(orb, before, after);
                    if (bad != null) throw new StopRun(orb + " gave an unexpected result at " + Where(t.Slot) + " (" + bad + ").", true);
                    t.Item = after;
                    if (OnRoll != null) OnRoll(TabletRoll.Of(orb, before, after));
                    Used++; Add(UsedBy, orb, 1);
                    if (--heldLeft <= 0) held = null; // used up, so the cursor is empty
                    string next = cfg.Next(after, mods);
                    log(Where(t.Slot) + ", " + orb + ": " + after.Summary() + (next == null ? "" : "  [next: " + next + "]"));
                    if (orb == Orbs.Alchemy && after.Mods.Count < TabletConfig.FullMods)
                        throw new StopRun("Orb of Alchemy gave only " + after.Mods.Count + " modifier(s). Rare tablets need the atlas passives Environment of the Exceptional and Divine Power for 4.", true);
                    if (next == null) Crafted++;
                    return;
                }
                if (attempt == 0) log(orb + " was lost at " + Where(t.Slot) + ", trying once more.");
            }
            throw new StopRun(orb + " did not change the tablet at " + Where(t.Slot) + ". You may be out of it, the game is lagging, or the atlas passives for rare tablets are missing.", true);
        }

        // ---------- sorting ----------

        void SortAll()
        {
            foreach (Tab t in tablets)
            {
                t.Target = cfg.TabFor(t.Item, mods);
                if (t.Target == null) staying.Add(t.Slot);
            }
            Left = tablets.Count(t => t.Target == null);
            List<Tab> move = tablets.Where(t => t.Target != null).ToList();
            log(move.Count + " tablet(s) fit a filter, " + Left + " fit none and stay in the source tab.");
            if (move.Count > 0) Move(move);
            if (!cfg.CloseGaps) return;
            if (limited) log("Gaps are not closed after a run with a tablet limit, because the tablets behind it were not read.");
            else if (CloseGaps()) SaveSortUntil(Math.Max(0, staying.Count - 1));
        }

        void Move(List<Tab> move)
        {
            // sorting leaves gaps, so tell the next run how far to look past them
            SaveSortUntil(Math.Max(cfg.SortUntil, lastSlot));
            FindFree(move.GroupBy(t => t.Target).Max(g => g.Count()));
            foreach (IGrouping<string, Tab> g in move.GroupBy(t => t.Target))
            {
                var queue = new List<Tab>(g);
                int stuck = 0;
                while (queue.Count > 0)
                {
                    List<Tab> batch = queue.Take(free.Count).ToList();
                    queue.RemoveRange(0, batch.Count);
                    Progress("Moving tablets to " + g.Key + ", " + (g.Count() - queue.Count) + " of " + g.Count());
                    List<Tab> stayed = MoveBatch(batch, g.Key);
                    stuck = stayed.Count == batch.Count ? stuck + 1 : 0;
                    if (stuck == 3) throw new StopRun("The tablets for " + g.Key + " do not move into the inventory.", true);
                    queue.AddRange(stayed);
                    Sorted += batch.Count - stayed.Count; Add(SortedTo, g.Key, batch.Count - stayed.Count);
                }
                log(g.Count() + " tablet(s) moved to " + g.Key + ".");
            }
            SaveSortUntil(limited ? Math.Max(lastSlot + 1, cfg.SortUntil) : staying.DefaultIfEmpty(0).Max());
        }

        // Same as for waystones: fills each gap, from the first one on, with the last tablet of the tab.
        // Every slot up to the last tablet is known, so only the first move is checked.
        bool CloseGaps()
        {
            var taken = new HashSet<int>(staying);
            List<int> gaps = Enumerable.Range(0, staying.Count).Where(i => !taken.Contains(i)).ToList();
            List<int> from = staying.Where(i => i >= staying.Count).OrderByDescending(i => i).ToList();
            if (gaps.Count == 0) return true;
            int wait = 60;
            for (int i = 0; i < gaps.Count; i++)
            {
                Progress("Closing gaps, " + (i + 1) + " of " + gaps.Count);
                MoveTablet(from[i], gaps[i], wait);
                if (i > 0 || Read(cfg.GridSlot(gaps[0]), ReadMode.Normal) != null) continue;
                // too fast for the game: put the tablet back if it is on the cursor, then try slower
                wait = 250;
                ClickSlot(from[0], wait);
                if (Read(cfg.GridSlot(from[0]), ReadMode.Normal) == null) ClickSlot(from[0], wait); // that click picked it up instead
                MoveTablet(from[0], gaps[0], wait);
                if (Read(cfg.GridSlot(gaps[0]), ReadMode.Normal) != null) continue;
                ClickSlot(from[0], wait);
                log("The gaps could not be closed: the first tablet did not move. Check your cursor.");
                return false;
            }
            // If the last click got lost, the tablet is still on the cursor. Clicking the empty gap again
            // puts it down, and does nothing when the cursor is empty.
            int last = gaps[gaps.Count - 1];
            if (Read(cfg.GridSlot(last), ReadMode.Normal) == null) ClickSlot(last, wait);
            // A gap that was wrongly read as empty swaps its tablet onto the cursor. It goes to the slot that is empty now.
            else if (Read(cfg.GridSlot(from[gaps.Count - 1]), ReadMode.Normal) == null) ClickSlot(from[gaps.Count - 1], wait);
            log(gaps.Count + " gap(s) closed.");
            return true;
        }

        void MoveTablet(int from, int to, int wait) { ClickSlot(from, wait); ClickSlot(to, wait); }

        void ClickSlot(int slot, int wait)
        {
            game.Click(cfg.GridSlot(slot), ClickKind.Left);
            game.Pause(wait);
        }

        void SaveSortUntil(int slot) { if (OnSortUntil != null) OnSortUntil(slot); }

        void FindFree(int enough)
        {
            for (int i = 0; i < WaystoneConfig.InvCols * WaystoneConfig.InvRows && free.Count < enough; i++)
            {
                Progress("Looking for free inventory slots, " + free.Count + " found");
                if (Read(cfg.InvSlot(i), ReadMode.Normal) == null) free.Add(i);
            }
            if (free.Count == 0) throw new StopRun("No free inventory slot to move tablets.", true);
        }

        // Moves one batch through the inventory and returns the tablets that stayed in the source tab.
        // Only slots that were free before are used, and only tablets of this batch are clicked there.
        List<Tab> MoveBatch(List<Tab> batch, string target)
        {
            // With Ctrl+Shift the tablets go to the open tab, not to the tab with a tablet affinity.
            ClickKind kind = cfg.DepositClick == "Ctrl" ? ClickKind.Ctrl : ClickKind.CtrlShift;
            foreach (Tab t in batch)
            {
                if (ReadTablet(t.Slot).Text != t.Item.Text) throw new StopRun("The tablet at " + Where(t.Slot) + " is not the one read before. It was not moved.", true);
                game.Click(cfg.GridSlot(t.Slot), kind);
                game.Pause(cfg.ActionDelayMs);
            }
            game.Pause(150);

            var arrived = new Dictionary<int, string>();
            List<Tab> missing = batch.ToList();
            foreach (int i in free)
            {
                if (missing.Count == 0) break;
                string text = Read(cfg.InvSlot(i), ReadMode.Normal);
                int m = text == null ? -1 : missing.FindIndex(t => t.Item.Text == text);
                if (m < 0) continue;
                arrived[i] = text;
                missing.RemoveAt(m);
            }
            foreach (Tab t in missing)
                if (Read(cfg.GridSlot(t.Slot), ReadMode.Normal) != t.Item.Text)
                    throw new StopRun("The tablet from " + Where(t.Slot) + " did not arrive in the inventory. " + arrived.Count + " tablet(s) for " + target + " are in your inventory.", true);
            if (arrived.Count == 0) return missing;

            OpenTab(cfg.Targets[target]);
            List<int> click = arrived.Keys.ToList();
            for (int attempt = 0; attempt < 3 && click.Count > 0; attempt++)
            {
                foreach (int i in click) { game.Click(cfg.InvSlot(i), kind); game.Pause(cfg.ActionDelayMs); }
                game.Pause(150);
                click = click.Where(i => Read(cfg.InvSlot(i), ReadMode.Normal) == arrived[i]).ToList();
            }
            if (click.Count > 0) throw new StopRun(click.Count + " tablet(s) did not go into " + target + " and are still in your inventory. The tab is probably full.", true);
            OpenTab(cfg.Source);
            return missing;
        }

        public string Totals() { return Crafted + " crafted, " + Sorted + " sorted, " + Left + " fit no filter, " + Used + " currency used"; }
    }
}
