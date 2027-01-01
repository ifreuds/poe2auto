// Tablet crafter: item reader, settings, and the run logic. The decisions are in TabletPlan.cs.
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
        public string Short { get; set; }       // two or three words for lists, made up by us
        public string Group { get; set; }       // two modifiers of one group cannot be on one tablet
        public List<long> Trade { get; set; }   // its numbers on the trade site, some have two
        public bool Lower { get; set; }         // the trade site counts it below zero: 25% reduced is -25% increased

        static readonly Regex RangeRe = new Regex("\\((\\d+)-(\\d+)\\)");

        public bool IsPrefix { get { return Affix == "prefix"; } }
        public bool General { get { return Types.Contains("Any"); } } // every tablet can have it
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
        public bool Blank; // no modifiers in the text, and no word about it either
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
                else if (line.StartsWith("Unidentified")) it.Unidentified = true;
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
            // a magic or rare tablet always has modifiers: without them in the text it is not identified, or the game has not sent them yet
            if (it.IsTablet && it.Mods.Count == 0 && (it.Rarity == "Magic" || it.Rarity == "Rare") && !it.Unidentified) it.Unidentified = it.Blank = true;
            return it;
        }

        public RolledMod Has(TabletMod mod) { return Mods.FirstOrDefault(m => m.Mod == mod); }

        public string Summary()
        {
            if (!IsTablet) return "not a tablet";
            return Rarity + " " + Type + (Blank ? ", no modifiers shown" : Unidentified ? ", unidentified" : "") + (Corrupted ? ", corrupted" : "") + ", " + UsesLeft + " use(s)" +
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
    }

    // ---------------- only read from files of version 1.10 ----------------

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

    public class TabletStart
    {
        public string Type { get; set; }
        public string Coin { get; set; }
        public List<StartMod> Mods { get; set; }

        public TabletStart() { Type = ""; Coin = ""; Mods = new List<StartMod>(); }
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
        public int Version { get; set; }     // see Upgrade
        public List<TabletList> Lists { get; set; }
        public int ListAt { get; set; }      // the open one
        public List<TabletPrice> Shared { get; set; } // combinations of modifiers that every tablet can have. They count in all lists
        public List<TabletGoal> Goals { get; set; }     // these three are from before version 1.11
        public List<TabletFilter> Filters { get; set; }
        public List<TabletStart> Starts { get; set; }
        public List<int> Filled { get; set; } // slots with a tablet after the last run
        public int MinUses { get; set; }     // tablets with fewer uses left are never crafted or sold
        public string League { get; set; }   // saved with new prices
        public string PriceIn { get; set; }  // the currency of new prices
        public double ChaosPerDivine { get; set; } // from the exchange feed, only to compare prices in different currencies
        public double ExaltedPerDivine { get; set; }

        [ScriptIgnore] public TabletPlan Plan; // made for each run, see TabletPlan.cs

        public TabletConfig()
        {
            Lists = new List<TabletList>();
            Shared = new List<TabletPrice>();
            Goals = new List<TabletGoal>();
            Filters = new List<TabletFilter>();
            Starts = new List<TabletStart>();
            MinUses = 10;
            Filled = new List<int>();
            League = "";
            PriceIn = Chaos;
            ChaosPerDivine = 16; ExaltedPerDivine = 380; // the feed of 2026-12-29, until the app has read a newer one
        }

        [ScriptIgnore] public TabletList List { get { return ListAt >= 0 && ListAt < Lists.Count ? Lists[ListAt] : null; } }

        // Can this combination be on a tablet of any type?
        public static bool General(TabletPrice p, TabletMods mods) { return p.Mods.Count > 0 && p.Mods.All(w => { TabletMod m = mods.Get(w.Mod); return m != null && m.General; }); }

        // The prices that count for a list: its own, then the shared ones it has no own price for.
        public List<TabletPrice> PricesOf(TabletList l, TabletMods mods)
        {
            if (Shared.Count == 0) return l.Prices.ToList();
            var own = new HashSet<string>(l.Prices.Where(p => p.Price > 0).Select(p => p.Magic + p.Key()));
            return l.Prices.Concat(Shared.Where(s => s.Price > 0 && General(s, mods) && !own.Contains(s.Magic + s.Key()))).ToList();
        }

        // Combinations that sell well on one type and could do so on the others, the best first.
        public List<KeyValuePair<TabletPrice, TabletList>> ToShare(TabletMods mods, Func<TabletPrice, bool> use)
        {
            return Lists.SelectMany(l => l.Prices.Where(p => Pays(l, p) && !p.Magic && p.Mods.Count > 1 && General(p, mods) && use(p) && !Shared.Any(s => s.Magic == p.Magic && s.Key() == p.Key())).Select(p => new KeyValuePair<TabletPrice, TabletList>(p, l)))
                .GroupBy(x => x.Key.Key()).Select(g => g.OrderByDescending(x => InChaos(x.Key)).First()).OrderByDescending(x => InChaos(x.Key)).ToList();
        }

        bool Pays(TabletList l, TabletPrice p) { return p.Price > 0 && (l.Normal.Price <= 0 ? p.ByHand : InChaos(p) > InChaos(l.Normal)); }

        public void Share(TabletPrice p) { p.ByHand = true; Shared.RemoveAll(s => s.Magic == p.Magic && s.Key() == p.Key()); Shared.Add(p); }

        // Prices that were typed into the filters and the quick setup of older versions become lists, one for each tablet type.
        public void Upgrade(TabletMods mods)
        {
            foreach (TabletList l in Lists) if (l.Gaps == TabletLayout.Scroll) l.Gaps = TabletLayout.Auto; // not offered any more since 1.35
            if (Version >= 4) return;
            if (Version < 3) PricesFromFilters(mods);
            Version = 4;
            foreach (TabletList l in Lists) if (l.Marks.Count == 0) l.MarkFromPrices(mods);
        }

        void PricesFromFilters(TabletMods mods)
        {
            bool veryOld = Version < 2; // before 1.5 prices were in Exalted Orbs
            StoneLimit = 5; // the first run in this version is a small one, the player changes it to the whole tab
            foreach (string type in TabletMods.Types)
            {
                var l = new TabletList { Type = type, Name = type };
                foreach (StartMod m in Starts.Where(x => x.Type == type).SelectMany(x => x.Mods).Where(m => m.Price > 0 && mods.Get(m.Mod) != null))
                    l.Put(new TabletPrice { Magic = true, Price = m.Price, Coin = Starts.First(x => x.Mods.Contains(m)).Coin, Date = m.PriceDate, League = m.League, Mods = { new WantedMod { Mod = m.Mod, Min = m.Min } } });
                foreach (TabletFilter f in Filters.Where(x => x.Type == type && x.Price > 0 && x.PriceFrom.Length == 0 && x.Wanted.Count > 0))
                {
                    // "one of these" becomes one price for each, "all of these" one price
                    List<List<WantedMod>> each = f.Needed >= f.Wanted.Count ? new List<List<WantedMod>> { f.Wanted } : f.Needed == 1 ? f.Wanted.Select(w => new List<WantedMod> { w }).ToList() : new List<List<WantedMod>>();
                    foreach (List<WantedMod> w in each)
                    {
                        var p = new TabletPrice { Price = f.Price, Coin = !string.IsNullOrEmpty(f.Coin) ? f.Coin : veryOld ? Exalted : PriceIn, Date = f.PriceDate, League = f.League, Mods = w.Select(x => new WantedMod { Mod = x.Mod, Min = x.Min }).ToList() };
                        if (p.Problem(mods).Length == 0) l.Put(p);
                    }
                }
                foreach (TabletPrice p in l.Prices) if (string.IsNullOrEmpty(p.Coin)) p.Coin = PriceIn;
                if (l.Prices.Count > 0) Lists.Add(l);
            }
        }

        public double InChaos(TabletPrice p) { return p.Price * (p.Coin == Divine ? ChaosPerDivine : p.Coin == Exalted ? ChaosPerDivine / ExaltedPerDivine : 1); }

        // Tablets that crafting may touch.
        public bool Usable(TabletItem it) { return it.IsTablet && it.Type.Length > 0 && it.Rarity != "Unique" && it.UsesLeft >= MinUses; }

        // The currency this tablet needs next, or null when it is done.
        public string Next(TabletItem it, TabletMods mods) { return Plan == null || !Usable(it) ? null : Plan.Next(it); }

        // Finished and for sale. A magic one is only finished when the plan keeps it.
        public bool Finished(TabletItem it, TabletMods mods)
        {
            return List != null && Usable(it) && it.Type == List.Type && !it.Unidentified && it.Rarity != "Normal" && Next(it, mods) == null;
        }

        public List<string> MissingSetup(bool craft, bool sort, TabletMods mods)
        {
            var m = new List<string>();
            if (List == null) m.Add("a list");
            else if (!List.Ready && !Shared.Any(s => s.Price > 0 && General(s, mods))) m.Add("a good modifier");
            if (!Source.Tab.Set) m.Add("source tab");
            if (!GridFirst.Set || !GridLast.Set) m.Add("first and last tablet slot");
            if (craft)
            {
                if (!Currency.Tab.Set) m.Add("currency tab");
                foreach (string o in TabletOrbs.Passes) if (!OrbSlots.ContainsKey(o) || !OrbSlots[o].Set) m.Add(o + " slot");
            }
            return m;
        }
    }

    // ---------------- the run ----------------

    public class TabletRunner
    {
        class Tab { public int Slot; public TabletItem Item; public string From = ""; public bool Made { get { return From.Length > 0; } } public int Kind, Group, Place; } // Kind: in kinds, Group: see stack, Place: see Places

        readonly TabletConfig cfg;
        readonly TabletMods mods;
        readonly IGame game;
        readonly Action<string> log;
        List<Tab> all = new List<Tab>();     // everything in the tab
        List<Tab> tablets = new List<Tab>(); // only the ones this run crafts
        readonly List<int> scrolls = new List<int>();   // slots of the tab with a Scroll of Wisdom from an earlier sort
        readonly List<int> free = new List<int>();      // empty inventory slots, only these are used
        readonly Dictionary<int, Tab> hand = new Dictionary<int, Tab>(); // inventory slot, tablet
        string held;        // currency on the cursor, kept there by holding Shift
        int heldLeft;
        string lastText;
        Point lastPoint;

        public int Crafted, Sorted, Left, Used;
        public bool Holding; // a tablet may be on the cursor
        public int InInventory { get { return hand.Count + leaving; } } // tablets that are on their way through the inventory
        public string Note = ""; // something the player should know after a run that went well
        public readonly Dictionary<string, int> UsedBy = new Dictionary<string, int>();   // per currency
        public List<TabletGroup> Groups = new List<TabletGroup>(); // how the tab looks after sorting
        public Action<string> OnProgress;
        public Action<TabletRoll> OnRoll; // what each orb added
        public Action<List<int>> OnFilled; // keep this in Filled for the next run

        public bool Few { get { return few; } }
        bool few;       // only the first ones: the rest of the tab is not read and not moved
        bool everything; // read every slot: a tablet turned up where none was expected
        HashSet<int> filled = new HashSet<int>(); // where tablets were after the last run, or where this one puts them
        readonly HashSet<int> read = new HashSet<int>(); // slots that were read
        readonly HashSet<Tab> skipped = new HashSet<Tab>(); // could not be identified

        public TabletRunner(TabletConfig cfg, TabletMods mods, IGame game, Action<string> log)
        {
            this.cfg = cfg; this.mods = mods; this.game = game; this.log = log;
        }

        public void Run(bool craft, bool sort)
        {
            List<string> missing = cfg.MissingSetup(craft, sort, mods);
            if (missing.Count > 0) throw new StopRun("Set these first: " + string.Join(", ", missing.ToArray()), true);
            if (cfg.Plan == null) throw new StopRun("There is no plan for this list.", true);
            try
            {
                if (craft) CheckCurrencyTab();
                OpenTab(cfg.Source);
                few = cfg.StoneLimit > 0;
                filled = new HashSet<int>(cfg.Filled.Count > 0 || cfg.SortUntil == 0 ? cfg.Filled : Enumerable.Range(0, cfg.SortUntil + 1)); // version 1.18 only kept the last slot
                sizeKnown = cfg.GridSize != 24;
                try { Begin(craft); }
                catch (NormalTab) { ToNormalTab(); Begin(craft); }
                sizeKnown = true;
                if (few) { Count(tablets); if (sort) ArrangeFew(); }
                else if (sort) Arrange();
                else Count(all);
                if (switched) Note = "This is a normal tab, not a quad tab. The app changed that setting for you." + (Note.Length > 0 ? " " + Note : "");
            }
            finally { game.HoldShift(false); }
        }

        void Begin(bool craft)
        {
            all = ReadAll();
            if (!few) Keep(all.Select(t => t.Slot));
            Choose(craft);
            if (craft) Craft();
        }

        // ---------- a normal tab that is set as a quad tab ----------
        // Each slot of a normal tab covers 2 x 2 slots of a quad tab, so every tablet would be read twice and more.

        class NormalTab : Exception { }

        bool sizeKnown, switched; // sizeKnown: no need to look any more
        readonly HashSet<string> doubles = new HashSet<string>();                 // tablets that answer from four slots
        readonly Dictionary<int, string> begun = new Dictionary<int, string>();   // slot and first rarity of a tablet that was crafted before the change
        public Action OnNormalTab; // keep the new size in the settings

        // While reading: two slots below each other, and the one beside them. Normal and unidentified tablets look alike, so they say nothing.
        void LookForDoubles(int slot, List<Tab> found)
        {
            if (sizeKnown || slot % 2 == 0 || slot / cfg.GridSize % 2 == 1) return;
            Tab a = found.FirstOrDefault(t => t.Slot == slot - 1), b = found.FirstOrDefault(t => t.Slot == slot);
            if (a == null && b == null) return;
            if (a == null || b == null || a.Item.Text != b.Item.Text) { sizeKnown = true; return; }
            if (b.Item.Rarity == "Normal" || b.Item.Unidentified) return;
            if (Read(cfg.GridSlot(slot - 1 + cfg.GridSize), ReadMode.Normal) != b.Item.Text) { sizeKnown = true; return; }
            doubles.Add(b.Item.Text);
            if (doubles.Count > 1 || b.Item.Rarity == "Rare") throw new NormalTab();
        }

        // After an orb: when the slots around it changed too, they are the same tablet.
        void LookForDoubles(Tab t, TabletItem before)
        {
            if (sizeKnown || t.Slot % 2 == 1 || t.Slot / cfg.GridSize % 2 == 1) return;
            Tab below = all.FirstOrDefault(x => x.Slot == t.Slot + 1);
            string now = t.Item.Text;
            if (below == null || below.Item.Text != before.Text || Read(cfg.GridSlot(t.Slot + 1), ReadMode.Sure) != now || Read(cfg.GridSlot(t.Slot + cfg.GridSize), ReadMode.Sure) != now) { sizeKnown = true; return; }
            begun[t.Slot / 24 / 2 * 12 + t.Slot % 24 / 2] = t.From;
            throw new NormalTab();
        }

        void ToNormalTab()
        {
            log("Every tablet answers from four slots, so this is a normal tab, not a quad tab. Reading it again as a normal tab.");
            DropOrb();
            cfg.ChangeGridSize(12);
            sizeKnown = switched = true;
            all.Clear(); tablets.Clear(); skipped.Clear();
            Keep(new int[0]);
            if (OnNormalTab != null) OnNormalTab();
            lastText = null;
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

        const int Enough = 3; // so many empty slots in a row are a gap or the end

        // Reads from the top left. After three empty slots in a row it goes on with the next slot that had a tablet after the last run,
        // because sorting leaves gaps between the groups. Behind the last of those it looks at the top of the next column, then it ends.
        // A run for a few ends when it has them.
        List<Tab> ReadAll()
        {
            int total = cfg.GridSize * cfg.GridSize, empty = 0, work = 0, tops = 0, end = filled.Count > 0 ? filled.Max() : -1;
            var found = new List<Tab>();
            scrolls.Clear(); read.Clear();
            for (int slot = 0; slot < total; slot++)
            {
                bool behind = slot > end;
                if (!everything && empty >= Enough && !filled.Contains(slot))
                {
                    if (slot % cfg.GridSize != 0) continue;
                    if (behind && ++tops > 1) { log("Reading ends here: nothing after " + (found.Count == 0 ? "the first slots" : Where(found[found.Count - 1].Slot)) + "."); break; }
                }
                string so = ", " + found.Count + " tablet" + (found.Count == 1 ? "" : "s");
                Progress(empty == 0 ? "Reading the source tab" + so : behind || everything ? "Empty slots, checking column " + (slot / cfg.GridSize + 1) : "Checking the gaps, column " + (slot / cfg.GridSize + 1));
                int had = found.Count;
                if (!ReadSlot(slot, found, empty >= Enough)) { empty++; LookForDoubles(slot, found); continue; }
                empty = 0; tops = 0;
                LookForDoubles(slot, found);
                if (few && found.Count > had && Mine(found[had].Item) && ++work >= cfg.StoneLimit) { log("Reading ends here: the first " + work + " tablet(s) of this kind, as set."); break; }
            }
            if (found.Count == 0 && hand.Count == 0) throw new StopRun("No tablet at the start of the source tab. Put them in from the top left, and use \"Show it in the game\" to check the slots.", true);
            return found;
        }

        // For a run with only the first ones: every tablet of this kind counts, also a finished one.
        bool Mine(TabletItem it) { return cfg.Finished(it, mods) || cfg.Next(it, mods) != null; }

        // Returns false when the slot is empty.
        bool ReadSlot(int slot, List<Tab> found, bool quick)
        {
            read.Add(slot);
            string text = Read(cfg.GridSlot(slot), quick ? ReadMode.Quick : ReadMode.Normal);
            if (text == null) return false;
            if (IsScroll(text)) { scrolls.Add(slot); return true; }
            TabletItem it = TabletItem.Parse(text, mods);
            if (!it.IsTablet) throw new StopRun("The item at " + Where(slot) + " is not a tablet. Check the source tab and the grid." + (Used == 0 ? " No currency was used." : ""), true);
            found.Add(new Tab { Slot = slot, Item = it });
            return true;
        }

        void Keep(IEnumerable<int> slots) { filled = new HashSet<int>(slots); if (OnFilled != null) OnFilled(filled.OrderBy(i => i).ToList()); }

        void Choose(bool craft)
        {
            int used = 0, other = 0, work = 0;
            foreach (Tab t in all)
            {
                TabletItem it = t.Item;
                log(Where(t.Slot) + ": " + it.Summary());
                if (it.Blank) log("  No modifiers in its text, so it counts as unidentified: " + it.Text.Replace("\r", "").Replace("\n", " | "));
                foreach (RolledMod r in it.Mods.Where(r => r.Mod == null)) log("  Not in the modifier list: " + r.Line);
                if (it.UsesLeft < cfg.MinUses) used++; else if (it.Type != cfg.List.Type) other++;
                bool todo = craft && cfg.Next(it, mods) != null;
                if (todo) { t.From = TabletOutcome.Letter(it.Rarity); work++; }
                string first;
                bool again = begun.TryGetValue(t.Slot, out first);
                if (again) t.From = first;
                if (todo || again || few && Mine(it)) tablets.Add(t);
            }
            log(all.Count + " tablet(s) read, " + work + " to craft. Left alone: " + used + " with fewer than " + cfg.MinUses + " uses, " + other + " of another type.");
            if (craft && work == 0) Note = few ? (tablets.Count == 1 ? "The first tablet is" : "The first " + tablets.Count + " tablets are") + " finished already, so nothing was crafted. Choose a higher number or All for more." : "Every tablet is finished already, so nothing was crafted.";
        }

        // ---------- crafting ----------

        void Craft()
        {
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < TabletOrbs.Passes.Length; i++) Pass(i, TabletOrbs.Passes[i]);
                if (tablets.All(t => skipped.Contains(t) || cfg.Next(t.Item, mods) == null)) { DropOrb(); return; }
            }
            throw new StopRun("Some tablets could not be finished. Press start again to continue with them.", true);
        }

        void Pass(int index, string orb)
        {
            string name = "Pass " + (index + 1) + " of " + TabletOrbs.Passes.Length + ", " + orb;
            List<Tab> todo = tablets.Where(t => !skipped.Contains(t) && cfg.Next(t.Item, mods) == orb).ToList();
            if (todo.Count == 0) { log(name + ": no tablet needs it"); return; }
            long start = game.NowMs;
            for (int i = 0; i < todo.Count; i++)
            {
                Progress(name + ": " + (i + 1) + " of " + todo.Count);
                Tab t = todo[i];
                while (!skipped.Contains(t) && cfg.Next(t.Item, mods) == orb)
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
        // has the wrong rarity by then or is full. When both do nothing, the currency is picked up again:
        // the cursor may hold nothing or something else.
        void Use(string orb, Tab t)
        {
            TabletItem before = t.Item;
            string text = TryUse(orb, t);
            if (text == null)
            {
                log(orb + " did nothing at " + Where(t.Slot) + ", picking it up again.");
                DropOrb();
                TakeOrb(orb);
                TabletItem now = ReadTablet(t.Slot);
                text = !Same(orb, before, now.Text) ? now.Text : TryUse(orb, t);
            }
            if (text == null)
            {
                log("The text of the tablet: " + before.Text.Replace("\r", "").Replace("\n", " | "));
                if (orb == Orbs.Wisdom && skipped.Count < 3)
                {
                    // one odd tablet must not hold up the others
                    skipped.Add(t);
                    Note = (skipped.Count == 1 ? "1 tablet" : skipped.Count + " tablets") + " could not be identified and " + (skipped.Count == 1 ? "was" : "were") + " left alone: " + string.Join("; ", skipped.Select(x => Where(x.Slot)).ToArray()) + " (before sorting).";
                    log(Note);
                    return;
                }
                bool rare = orb == TabletOrbs.Regal || orb == Orbs.Exalted || orb == Orbs.Alchemy;
                throw new StopRun(orb + (orb == Orbs.Wisdom ? " did not identify" : " did not change") + " the tablet at " + Where(t.Slot) + ", also after picking it up again. The app reads the tablet as: " + before.Summary() + ". " +
                    (rare ? "Rare tablets need the atlas passives Environment of the Exceptional and Divine Power for 4 modifiers." : "Look at it in the game: if you see something else there, tablet.log shows what the app got."), true);
            }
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
            LookForDoubles(t, before);
        }

        // A tablet only counts as identified when its modifiers are there.
        bool Same(string orb, TabletItem before, string text)
        {
            return text == before.Text || orb == Orbs.Wisdom && TabletItem.Parse(text, mods).Unidentified;
        }

        // Returns the new text, or null when nothing happened.
        string TryUse(string orb, Tab t)
        {
            Point p = cfg.GridSlot(t.Slot);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                game.Click(p, ClickKind.Left);
                long start = game.NowMs;
                while (game.NowMs - start < (attempt == 0 ? 1000 : cfg.StallTimeoutMs))
                {
                    string text = game.Read(p, ReadMode.Sure);
                    lastText = text; lastPoint = p;
                    if (text == null) throw new StopRun("Could not read the tablet at " + Where(t.Slot) + " after using " + orb + ". Check your cursor: it may hold the tablet or the orb.", true);
                    if (!Same(orb, t.Item, text)) return text;
                    game.Pause(10);
                }
                if (attempt == 0) log(orb + " was lost at " + Where(t.Slot) + ", trying once more.");
            }
            return null;
        }

        // ---------- sorting ----------

        List<TabletKind> kinds = new List<TabletKind>(); // the combinations that are there, the best first
        int[] stack = new int[0];  // by kind: its group in the tab. Combinations with the same price share one
        public int Stacks;         // how many groups have a tablet

        // Combinations by price, then nothing good, then everything that is not finished.
        int KindOf(TabletItem it)
        {
            if (!cfg.Finished(it, mods)) return kinds.Count + 1;
            TabletKind k = cfg.Plan.Kind(it);
            return k.Good ? kinds.IndexOf(k) : kinds.Count;
        }

        int[] Count(List<Tab> which)
        {
            kinds = cfg.Plan.InOrder(which.Where(t => cfg.Finished(t.Item, mods)).Select(t => cfg.Plan.Kind(t.Item)).Where(k => k.Good));
            int n = kinds.Count;
            var counts = new int[n + 2];
            stack = new int[n + 2];
            for (int i = 1; i < n + 2; i++) stack[i] = stack[i - 1] + (i < n && TabletPlan.SamePrice(kinds[i - 1], kinds[i]) ? 0 : 1);
            foreach (Tab t in which) { counts[t.Kind = KindOf(t.Item)]++; t.Group = stack[t.Kind]; }
            Groups = Enumerable.Range(0, n + 2).Select(i => new TabletGroup
            {
                Name = i == n ? TabletGroup.Nothing : i == n + 1 ? TabletGroup.Rest : "", Mods = i < n ? kinds[i].Mods : new List<WantedMod>(), Start = -1,
                Count = counts[i], Made = which.Count(t => t.Made && t.Kind == i), Chaos = i < n ? kinds[i].Sure : i == n ? cfg.Plan.NothingWorth : 0, Priced = i < n && kinds[i].Own != null
            }).ToList();
            Left = counts[n + 1];
            var sums = new int[stack[n + 1] + 1];
            for (int i = 0; i < n + 2; i++) sums[stack[i]] += counts[i];
            Stacks = sums.Count(x => x > 0);
            return sums;
        }

        // start: of each group. The combinations in it lie behind each other.
        void SetStarts(Func<int, int> start)
        {
            for (int i = 0; i < Groups.Count; i++) if (Groups[i].Count > 0) Groups[i].Start = start(stack[i]) + Enumerable.Range(0, i).Where(k => stack[k] == stack[i]).Sum(k => Groups[k].Count);
        }

        // Inside a combination the best rolls come first. A place is one or more slots in a row for tablets that are equally good.
        // slots: the slots of each group. Returns the slots of each place.
        List<int>[] Places(List<Tab> which, Func<int, List<int>> slots)
        {
            var places = new List<List<int>>();
            foreach (IGrouping<int, Tab> g in which.GroupBy(t => t.Group).OrderBy(g => g.Key))
            {
                List<int> mine = slots(g.Key);
                int at = 0;
                foreach (var same in g.GroupBy(t => new { t.Kind, Rolls = t.Kind > kinds.Count ? 0 : cfg.Plan.Quality(t.Item) }).OrderBy(s => s.Key.Kind).ThenByDescending(s => s.Key.Rolls))
                {
                    foreach (Tab t in same) t.Place = places.Count;
                    places.Add(mine.Skip(at).Take(same.Count()).ToList());
                    at += same.Count();
                }
            }
            return places.ToArray();
        }

        // Every tablet goes to its group inside the same tab. Tablets swap places, so it also works when the tab is almost full.
        void Arrange()
        {
            if (scrolls.Count > 0 || cfg.List.Gaps == TabletLayout.Scroll) { FreeSlots(); TakeScrollsAway(); }
            if (cfg.List.Gaps == TabletLayout.Scroll && ArrangeByInventory()) { PutScrollsBack(); return; }
            ArrangeByHand();
            PutScrollsBack();
        }

        // The ones of a small run, by price in the slots they had. Nothing else in the tab moves.
        void ArrangeFew()
        {
            for (int round = 0; round < 4 && tablets.Count > 0; round++)
            {
                int[] counts = Count(tablets);
                List<int> slots = tablets.Select(t => t.Slot).OrderBy(i => i).ToList();
                List<int>[] holes = Places(tablets, g => slots.Skip(counts.Take(g).Sum()).Take(counts[g]).ToList());
                // the picture of the tab only knows groups in one piece
                if (slots[slots.Count - 1] - slots[0] == slots.Count - 1) SetStarts(g => slots[counts.Take(g).Sum()]);
                if (MoveAll(tablets, holes, round == 0 ? Math.Max(60, cfg.ActionDelayMs) : 250)) { Sorted = tablets.Count - Left; log("Sorted in their own slots: " + string.Join(", ", counts.Select(c => c.ToString()).ToArray()) + "."); return; }
                log("Not every tablet is in its place, reading them again.");
                all = all.Except(tablets).ToList();
                List<Tab> made = tablets.ToList();
                tablets.Clear();
                foreach (int slot in slots)
                    if (!ReadSlot(slot, tablets, false)) throw new StopRun("A tablet is missing from the tab. Check your cursor: it may hold it. Put it in an empty slot, then start again.", true);
                Recognise(tablets, made);
                all.AddRange(tablets);
            }
            if (tablets.Count > 0) throw new StopRun(NotMoved, true);
        }

        const string NotMoved = "Some tablets did not move to their place. Nothing is lost, start again to sort the rest. If it happens again, raise \"Wait around clicks\" in Settings.";

        void ArrangeByHand()
        {
            string gaps = cfg.List.Gaps == TabletLayout.Scroll ? TabletLayout.One : cfg.List.Gaps;
            // many small groups mean long chains of swaps, so a few lost clicks need some more rounds
            for (int round = 0; round < 8; round++)
            {
                int total = cfg.GridSize * cfg.GridSize;
                int[] counts = Count(all), start = TabletLayout.Starts(counts, total, cfg.GridSize, gaps);
                List<int>[] holes = Places(all, g => Enumerable.Range(start[g], counts[g]).ToList());
                Keep(holes.SelectMany(l => l).Concat(all.Select(t => t.Slot)).ToList()); // a run that stops in the middle leaves some in the old and some in the new slots
                SetStarts(i => start[i]);
                if (MoveAll(all, holes, round == 0 ? Math.Max(60, cfg.ActionDelayMs) : 250)) { Keep(all.Select(t => t.Slot)); Sorted = all.Count - Left; log("Sorted: " + string.Join(", ", counts.Select(c => c.ToString()).ToArray()) + "."); return; }
                log("Not every tablet is in its place, reading the tab again.");
                // the tablets that were crafted in this run are found again by their text
                List<Tab> made = all.Where(t => t.Made).ToList();
                int before = all.Count;
                all = ReadAll();
                Recognise(all, made);
                if (all.Count < before) throw new StopRun("A tablet is missing from the tab. Check your cursor: it may hold it. Put it in an empty slot, then start again.", true);
            }
            throw new StopRun(NotMoved, true);
        }

        // The crafted ones are found again by their text, after the tab was read anew.
        static void Recognise(IEnumerable<Tab> now, List<Tab> made)
        {
            var left = made.Select(t => new { t.Item.Text, t.From }).ToList();
            foreach (Tab t in now) { int i = left.FindIndex(x => x.Text == t.Item.Text); t.From = i < 0 ? "" : left[i].From; if (i >= 0) left.RemoveAt(i); }
        }

        // Moves these tablets. slots: where each place is. Returns false when the tab does not look as expected.
        bool MoveAll(List<Tab> which, List<int>[] slots, int wait)
        {
            var at = all.ToDictionary(t => t.Slot);
            var wrong = new List<Tab>(which.OrderBy(t => t.Slot));
            List<int>[] holes = slots.Select(l => l.ToList()).ToArray();
            for (int g = 0; g < holes.Length; g++)
            {
                foreach (int slot in holes[g].ToList()) { Tab t; if (at.TryGetValue(slot, out t) && t.Place == g) { holes[g].Remove(slot); wrong.Remove(t); } }
            }
            int todo = wrong.Count;
            while (wrong.Count > 0)
            {
                // pick one up and put it where it belongs; what lies there goes on, until a slot is empty
                var path = new List<int> { wrong[0].Slot };
                Tab hand = wrong[0];
                at.Remove(hand.Slot);
                while (hand != null)
                {
                    wrong.Remove(hand);
                    List<int> mine = holes[hand.Place];
                    int to = mine.Any(i => at.ContainsKey(i)) ? mine.First(i => at.ContainsKey(i)) : mine[0];
                    mine.Remove(to);
                    Tab next;
                    at.TryGetValue(to, out next);
                    path.Add(to);
                    at[to] = hand; hand.Slot = to;
                    hand = next;
                }
                int end = path[path.Count - 1];
                // a slot that only looked empty would leave its tablet on the cursor
                if (end != path[0] && Read(cfg.GridSlot(end), ReadMode.Normal) != null) { if (!read.Contains(end)) everything = true; return false; }
                Holding = true;
                for (int i = 0; i < path.Count; i++)
                {
                    Progress("Moving tablets, " + Math.Min(todo, todo - wrong.Count - path.Count + 2 + i) + " of " + todo);
                    ClickSlot(path[i], wait);
                }
                bool good = true;
                foreach (int slot in path.Skip(1).Reverse())
                {
                    // a tablet that was just put down can take a moment to answer. Look long enough: a click on it would pick it up again
                    string text = Read(cfg.GridSlot(slot), ReadMode.Sure);
                    if (text == null)
                    {
                        log("Nothing at " + Where(slot) + " after the move, so its click was lost. Putting the tablet down again.");
                        ClickSlot(slot, 250);
                        text = Read(cfg.GridSlot(slot), ReadMode.Sure);
                    }
                    if (text != at[slot].Item.Text) good = false;
                }
                Holding = false;
                if (!good) return false;
            }
            return true;
        }

        void ClickSlot(int slot, int wait)
        {
            game.Click(cfg.GridSlot(slot), ClickKind.Left);
            game.Pause(wait);
        }

        // ---------- sorting through the inventory, with a Scroll of Wisdom between the groups ----------

        int scrollAt = -1, scrollCount;   // the stack in the inventory
        bool scrollOwn;                   // it was there before the run

        static bool IsScroll(string text) { StackItem s = StackItem.Parse(text); return s != null && s.Name == Orbs.Wisdom; }

        // With Ctrl+Shift the tablets go to the open tab, not to the tab with the tablet affinity.
        ClickKind Quick { get { return cfg.DepositClick == "Ctrl" ? ClickKind.Ctrl : ClickKind.CtrlShift; } }

        void FreeSlots()
        {
            free.Clear();
            for (int i = 0; i < WaystoneConfig.InvCols * WaystoneConfig.InvRows && free.Count < 40; i++)
            {
                Progress("Looking for free inventory slots, " + free.Count + " found");
                if (Read(cfg.InvSlot(i), ReadMode.Normal) == null) free.Add(i);
            }
            log("Inventory: " + free.Count + " free slot(s) to sort with.");
            if (free.Count < 3) throw new StopRun("Sorting with scrolls needs at least 3 free slots in your inventory.", true);
        }

        // Where the scrolls are after some came in: in a free slot, or on a stack the player had before.
        void FindScrolls()
        {
            scrollAt = -1; scrollCount = 0;
            foreach (int i in free.Concat(Enumerable.Range(0, WaystoneConfig.InvCols * WaystoneConfig.InvRows).Except(free)).ToList())
            {
                if (hand.ContainsKey(i)) continue;
                StackItem s = StackItem.Parse(Read(cfg.InvSlot(i), ReadMode.Normal));
                if (s == null || s.Name != Orbs.Wisdom) continue;
                scrollAt = i; scrollCount = s.Count; scrollOwn = !free.Contains(i);
                return;
            }
        }

        void TakeScrollsAway()
        {
            placed.Clear();
            if (scrolls.Count == 0) return;
            for (int attempt = 0; attempt < 3 && scrolls.Count > 0; attempt++)
            {
                foreach (int slot in scrolls) { Progress("Taking the old scrolls away"); game.Click(cfg.GridSlot(slot), ClickKind.Ctrl); game.Pause(cfg.ActionDelayMs); }
                game.Pause(150);
                foreach (int slot in scrolls.ToList()) if (Read(cfg.GridSlot(slot), ReadMode.Quick) == null) scrolls.Remove(slot);
            }
            if (scrolls.Count > 0) throw new StopRun("The Scrolls of Wisdom between the groups could not be taken away. Take them out by hand, then start again.", true);
            FindScrolls();
        }

        // Enough scrolls for so many gaps, or as many as there are.
        int GetScrolls(int want)
        {
            if (want > 0 && scrollCount <= want)
            {
                if (!scrollOwn) { PutScrollsBack(); scrollCount = 0; }
                Progress("Getting Scrolls of Wisdom");
                OpenTab(cfg.Currency);
                StackItem s = cfg.OrbSlots.ContainsKey(Orbs.Wisdom) ? StackItem.Parse(Read(cfg.OrbSlots[Orbs.Wisdom].P, ReadMode.Normal)) : null;
                if (s != null && s.Name == Orbs.Wisdom)
                {
                    game.Click(cfg.OrbSlots[Orbs.Wisdom].P, ClickKind.Ctrl);
                    game.Pause(200);
                    Read(cfg.OrbSlots[Orbs.Wisdom].P, ReadMode.Quick);
                    FindScrolls();
                }
                OpenTab(cfg.Source);
            }
            // one stays, so there is always a stack to put back
            int can = Math.Min(want, Math.Max(0, scrollCount - 1));
            if (can < want) { Note = "There were scrolls for " + can + " of " + want + " gaps only, so some groups have no gap."; log(Note); }
            return can;
        }

        // Takes the stack, leaves one scroll in each slot with Shift+click, and puts the rest back.
        // The first slot is a trial. Returns false when the game does something else with that click.
        bool PlaceScrolls(List<int> slots)
        {
            if (slots.Count == 0) return true;
            Point home = cfg.InvSlot(scrollAt);
            var todo = slots.ToList();
            for (int attempt = 0; attempt < 5 && todo.Count > 0; attempt++)
            {
                Progress("Placing scrolls between the groups");
                int wait = attempt < 2 ? 80 : 250;
                Holding = true;
                game.Click(home, ClickKind.Left); game.Pause(wait);
                game.HoldShift(true);
                foreach (int slot in attempt == 0 ? todo.Take(1) : todo) { game.Click(cfg.GridSlot(slot), ClickKind.Left); game.Pause(wait); }
                game.HoldShift(false);
                game.Click(home, ClickKind.Left); game.Pause(150);
                lastText = null;
                StackItem rest = StackItem.Parse(Read(home, ReadMode.Normal));
                if (rest == null)
                {
                    StackItem there = StackItem.Parse(Read(cfg.GridSlot(todo[0]), ReadMode.Normal));
                    if (there != null && there.Name == Orbs.Wisdom && there.Count > 1)
                    {
                        // the whole stack went down: take it up again
                        log("Shift+click put the whole stack down instead of one scroll.");
                        game.Click(cfg.GridSlot(todo[0]), ClickKind.Left); game.Pause(250);
                        attempt = 5;
                    }
                    game.Click(home, ClickKind.Left); game.Pause(250);
                    lastText = null;
                    rest = StackItem.Parse(Read(home, ReadMode.Normal));
                    if (rest == null) throw new StopRun("The Scrolls of Wisdom did not go back into the inventory. Your cursor may hold them.", true);
                }
                if (rest.Name != Orbs.Wisdom) throw new StopRun("The Scrolls of Wisdom are not where they were in the inventory. Your cursor may hold them.", true);
                scrollCount = rest.Count;
                Holding = false;
                foreach (int slot in todo.ToList()) if ((attempt > 0 || slot == todo[0]) && IsScroll(Read(cfg.GridSlot(slot), ReadMode.Normal))) { todo.Remove(slot); placed.Add(slot); if (attempt == 0) break; }
                if (scrollCount <= todo.Count) break;
            }
            if (todo.Count > 0) log("The scrolls did not land in their slots.");
            return todo.Count == 0;
        }

        // The stack that came from the currency tab goes back there.
        void PutScrollsBack()
        {
            if (scrollAt < 0 || scrollOwn || scrollCount == 0) return;
            OpenTab(cfg.Currency);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!IsScroll(Read(cfg.InvSlot(scrollAt), ReadMode.Normal))) return;
                game.Click(cfg.InvSlot(scrollAt), ClickKind.Ctrl); game.Pause(200);
                lastText = null;
            }
            if (IsScroll(Read(cfg.InvSlot(scrollAt), ReadMode.Normal))) log("The rest of the scrolls stays in your inventory.");
        }

        // Returns false when the scrolls can't be placed. Nothing is on the way then.
        bool ArrangeByInventory()
        {
            long begin = game.NowMs;
            int most = -1;
            for (int round = 0; round < 5; round++)
            {
                List<Tab> here = all;
                all = here.Concat(hand.Values).ToList();
                int total = cfg.GridSize * cfg.GridSize;
                int[] counts = Count(all);
                if (most < 0) most = GetScrolls(TabletLayout.Between(counts, TabletLayout.Starts(counts, total, cfg.GridSize, TabletLayout.Scroll)).Count);
                // what lies in the gaps has to fit into the inventory
                int fit = free.Count(i => i != scrollAt || scrollOwn);
                if (most > fit) { most = fit; Note = "Your inventory has room for " + fit + " gaps only, so some groups have no gap."; log(Note); }
                int[] start = TabletLayout.Starts(counts, total, cfg.GridSize, TabletLayout.Scroll, most);
                SetStarts(i => start[i]);
                List<int> gaps = TabletLayout.Between(counts, start);
                // the goals lie close together, so everything up to the last one is read before a click
                int last = Enumerable.Range(0, counts.Length).Where(i => counts[i] > 0).Max(i => start[i] + counts[i] - 1), seen = here.Count + scrolls.Count;
                foreach (int slot in Enumerable.Range(0, last + 1).Where(i => !read.Contains(i)).ToList()) { Progress("Checking the gaps before sorting"); ReadSlot(slot, here, false); }
                if (here.Count + scrolls.Count > seen) { if (scrolls.Count > 0) TakeScrollsAway(); all = here; most = -1; round--; continue; }
                List<int> goals = Enumerable.Range(0, counts.Length).SelectMany(i => Enumerable.Range(start[i], counts[i])).ToList();
                Keep(goals.Concat(here.Select(t => t.Slot)).ToList());
                List<int> room = free.Where(i => i != scrollAt || scrollCount == 0).ToList();
                bool fine = MoveByInventory(here, counts, start, gaps, room);
                if (fine)
                {
                    Keep(goals);
                    Sorted = all.Count - Left;
                    log("Sorted with scrolls: " + string.Join(", ", counts.Select(c => c.ToString()).ToArray()) + ", " + ((game.NowMs - begin) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s.");
                    return true;
                }
                log("Not every tablet is in its place, reading the tab again.");
                // the tablets that were crafted in this run are found again by their text
                List<Tab> made = all.Where(t => t.Made).ToList();
                int before = all.Count;
                hand.Clear();
                foreach (int i in room)
                {
                    string text = Read(cfg.InvSlot(i), ReadMode.Normal);
                    TabletItem it = text == null ? null : TabletItem.Parse(text, mods);
                    if (it != null && it.IsTablet) hand[i] = new Tab { Slot = -1, Item = it };
                }
                all = ReadAll();
                Recognise(all.Concat(hand.Values), made);
                if (all.Count + hand.Count < before) throw new StopRun("A tablet is missing. Look at your cursor and your inventory, put it back in the tab, then start again.", true);
                if (scrolls.Count > 0) { TakeScrollsAway(); most = -1; }
                if (!noScrolls) continue;
                var at = all.ToDictionary(t => t.Slot);
                if (!Back(at)) continue;
                all = at.Values.ToList();
                Note = "Shift+click did not leave a single scroll in the gap, so the tablets were sorted with the cursor and empty slots.";
                return false;
            }
            throw new StopRun(NotMoved, true);
        }

        bool noScrolls;

        // Tablets leave with Ctrl+Shift+click and come back into the first empty slot of the tab.
        // So a batch empties the next slots in order and takes the tablets that belong there, then puts them down one after the other.
        bool MoveByInventory(List<Tab> here, int[] counts, int[] start, List<int> gaps, List<int> room)
        {
            var at = here.ToDictionary(t => t.Slot);
            var goal = new SortedDictionary<int, int>(); // slot, place
            List<int>[] places = Places(all, g => Enumerable.Range(start[g], counts[g]).ToList());
            for (int p = 0; p < places.Length; p++) foreach (int slot in places[p]) goal[slot] = p;
            Func<Tab, bool> right = t => { int g; return goal.TryGetValue(t.Slot, out g) && g == t.Place; };

            // the scrolls first: they are put into exact slots, everything else falls around them
            List<Tab> inWay = gaps.Where(s => at.ContainsKey(s)).Select(s => at[s]).ToList();
            if (inWay.Count > 0 && (inWay.Count > room.Count - hand.Count || !Out(inWay, at, room))) return false;
            if (!PlaceScrolls(gaps))
            {
                noScrolls = true; // back into the tab, then the cursor sorts
                return false;
            }

            int todo = here.Count(t => !right(t)) + hand.Count;
            while (true)
            {
                List<int> wrong = goal.Keys.Where(s => !at.ContainsKey(s) || at[s].Place != goal[s]).ToList();
                if (wrong.Count == 0) return hand.Count == 0;
                Progress("Moving tablets, " + Math.Max(1, todo - wrong.Count + 1) + " of " + Math.Max(todo, wrong.Count));
                var outs = new List<Tab>();
                var puts = new List<Tab>();
                var pool = hand.Values.ToList();
                foreach (int slot in wrong)
                {
                    int g = goal[slot];
                    Tab lies;
                    if (at.TryGetValue(slot, out lies) && outs.Contains(lies)) lies = null;
                    Tab next = pool.FirstOrDefault(t => t.Place == g), fetch = null;
                    if (next == null) next = fetch = at.Values.Where(t => t.Place == g && !right(t) && !outs.Contains(t)).OrderBy(t => t.Slot).First();
                    if (hand.Count + outs.Count + (lies == null ? 0 : 1) + (fetch == null ? 0 : 1) > room.Count) break;
                    if (lies != null) { outs.Add(lies); pool.Add(lies); }
                    if (fetch != null) outs.Add(fetch);
                    pool.Remove(next);
                    puts.Add(next);
                }
                if (puts.Count == 0) { if (!Back(at)) return false; continue; }
                if (!Out(outs, at, room)) return false;
                if (!In(puts, wrong.Take(puts.Count).ToList(), at)) return false;
            }
        }

        // From the tab into the inventory. Every one is looked for there.
        bool Out(List<Tab> l, Dictionary<int, Tab> at, List<int> room)
        {
            if (l.Count == 0) return true;
            leaving = l.Count;
            foreach (Tab t in l) { game.Click(cfg.GridSlot(t.Slot), Quick); game.Pause(cfg.ActionDelayMs); }
            game.Pause(150);
            lastText = l[l.Count - 1].Item.Text; lastPoint = cfg.GridSlot(l[l.Count - 1].Slot);
            List<Tab> missing = l.ToList();
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // the game fills the free slots in order
                foreach (int i in room)
                {
                    if (missing.Count == 0) return true;
                    if (hand.ContainsKey(i)) continue;
                    string text = Read(cfg.InvSlot(i), ReadMode.Normal);
                    if (text == null) continue;
                    Tab t = missing.FirstOrDefault(x => x.Item.Text == text);
                    if (t == null) return false;
                    missing.Remove(t); at.Remove(t.Slot); t.Slot = -1; hand[i] = t; leaving = missing.Count;
                }
                if (missing.Count == 0) return true;
                foreach (Tab t in missing) if (Read(cfg.GridSlot(t.Slot), ReadMode.Normal) == t.Item.Text) { game.Click(cfg.GridSlot(t.Slot), Quick); game.Pause(150); }
            }
            return false;
        }

        // From the inventory into the tab. slots: the empty ones in the order the game fills them.
        // A lost click shifts everything after it, so what really landed is read. The rest stays in the hand and gets another try.
        bool In(List<Tab> l, List<int> slots, Dictionary<int, Tab> at)
        {
            if (l.Count == 0) return true;
            foreach (Tab t in l) { Point p = cfg.InvSlot(hand.First(h => h.Value == t).Key); game.Click(p, Quick); game.Pause(cfg.ActionDelayMs); lastPoint = p; lastText = t.Item.Text; }
            game.Pause(150);
            List<Tab> left = l.ToList();
            foreach (int slot in slots)
            {
                string text = Read(cfg.GridSlot(slot), ReadMode.Normal);
                if (text == null) break;
                Tab t = left.FirstOrDefault(x => x.Item.Text == text);
                if (t == null) return false;
                left.Remove(t); hand.Remove(hand.First(h => h.Value == t).Key);
                t.Slot = slot; at[slot] = t;
            }
            tries = left.Count == l.Count ? tries + 1 : 0;
            return tries < 4;
        }

        int leaving; // clicked in the tab, not found in the inventory yet
        int tries; // how often in a row nothing landed

        // Everything out of the inventory, wherever there is room.
        bool Back(Dictionary<int, Tab> at)
        {
            List<Tab> l = hand.Values.ToList();
            return In(l, Enumerable.Range(0, cfg.GridSize * cfg.GridSize).Where(s => !at.ContainsKey(s) && !placed.Contains(s)).Take(l.Count).ToList(), at);
        }

        readonly HashSet<int> placed = new HashSet<int>(); // slots with a scroll of this run

        // Every tablet this run knows about, with the slot it has now.
        public void Tell(TabletOutcome o) { foreach (Tab t in (few ? tablets : all).OrderBy(t => t.Slot)) o.Add(t.Item, t.Slot, t.From, cfg.Finished(t.Item, mods)); }

        public string Totals() { return Crafted + " crafted, " + Sorted + " sorted, " + Left + " not finished, " + Used + " currency used"; }
    }
}
