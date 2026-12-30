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
        public List<TabletGoal> Goals { get; set; }     // these three are from before version 1.11
        public List<TabletFilter> Filters { get; set; }
        public List<TabletStart> Starts { get; set; }
        public int MinUses { get; set; }     // tablets with fewer uses left are never crafted or sold
        public string League { get; set; }   // saved with new prices
        public string PriceIn { get; set; }  // the currency of new prices
        public double ChaosPerDivine { get; set; } // from the exchange feed, only to compare prices in different currencies
        public double ExaltedPerDivine { get; set; }

        [ScriptIgnore] public TabletPlan Plan; // made for each run, see TabletPlan.cs

        public TabletConfig()
        {
            Lists = new List<TabletList>();
            Goals = new List<TabletGoal>();
            Filters = new List<TabletFilter>();
            Starts = new List<TabletStart>();
            MinUses = 10;
            League = "";
            PriceIn = Chaos;
            ChaosPerDivine = 16; ExaltedPerDivine = 380; // the feed of 2026-12-29, until the app has read a newer one
        }

        [ScriptIgnore] public TabletList List { get { return ListAt >= 0 && ListAt < Lists.Count ? Lists[ListAt] : null; } }

        // Prices that were typed into the filters and the quick setup of older versions become lists, one for each tablet type.
        public void Upgrade(TabletMods mods)
        {
            if (Version >= 3) return;
            bool veryOld = Version < 2; // before 1.5 prices were in Exalted Orbs
            Version = 3;
            StoneLimit = 3; // the first run in this version is a small one, the player changes it to the whole tab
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
            else if (!List.Prices.Any(p => p.Price > 0)) m.Add("a price");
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
        class Tab { public int Slot; public TabletItem Item; public bool Made; public int Group; }

        readonly TabletConfig cfg;
        readonly TabletMods mods;
        readonly IGame game;
        readonly Action<string> log;
        List<Tab> all = new List<Tab>();     // everything in the tab
        List<Tab> tablets = new List<Tab>(); // only the ones this run crafts
        string held;        // currency on the cursor, kept there by holding Shift
        int heldLeft;
        string lastText;
        Point lastPoint;

        public int Crafted, Sorted, Left, Used;
        public bool Holding; // a tablet may be on the cursor
        public readonly Dictionary<string, int> UsedBy = new Dictionary<string, int>();   // per currency
        public List<TabletGroup> Groups = new List<TabletGroup>(); // how the tab looks after sorting
        public Action<string> OnProgress;
        public Action<TabletRoll> OnRoll; // what each orb added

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
                all = ReadAll();
                Choose(craft);
                if (craft) Craft();
                if (sort) Arrange();
                else Count();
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

        // Reads every slot: new tablets may lie anywhere, and sorting must know what is in its way.
        List<Tab> ReadAll()
        {
            int total = cfg.GridSize * cfg.GridSize, empty = 0;
            var found = new List<Tab>();
            for (int slot = 0; slot < total; slot++)
            {
                Progress("Reading the source tab, slot " + (slot + 1) + " of " + total + ", " + found.Count + " tablet(s)");
                string text = Read(cfg.GridSlot(slot), empty >= 3 ? ReadMode.Quick : ReadMode.Normal);
                if (text == null) { empty++; continue; }
                empty = 0;
                TabletItem it = TabletItem.Parse(text, mods);
                if (!it.IsTablet) throw new StopRun("The item at " + Where(slot) + " is not a tablet. Check the source tab and the grid. No currency was used.", true);
                found.Add(new Tab { Slot = slot, Item = it });
            }
            if (found.Count == 0) throw new StopRun("No tablet in the source tab. Check its position, and use \"Show it in the game\" to check the slots.", true);
            return found;
        }

        void Choose(bool craft)
        {
            int used = 0, other = 0;
            foreach (Tab t in all)
            {
                TabletItem it = t.Item;
                log(Where(t.Slot) + ": " + it.Summary());
                foreach (RolledMod r in it.Mods.Where(r => r.Mod == null)) log("  Not in the modifier list: " + r.Line);
                if (it.UsesLeft < cfg.MinUses) used++; else if (it.Type != cfg.List.Type) other++;
                if (!craft || cfg.Next(it, mods) == null || cfg.StoneLimit > 0 && tablets.Count >= cfg.StoneLimit) continue;
                t.Made = true;
                tablets.Add(t);
            }
            log(all.Count + " tablet(s) read, " + tablets.Count + " to craft. Left alone: " + used + " with fewer than " + cfg.MinUses + " uses, " + other + " of another type.");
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

        // Groups by price, then nothing good, then everything that is not finished.
        int GroupOf(TabletItem it)
        {
            int nothing = cfg.Plan.Prices.Count;
            if (!cfg.Finished(it, mods)) return nothing + 1;
            int i = cfg.Plan.PriceOf(it);
            return i < 0 ? nothing : i;
        }

        int[] Count()
        {
            int n = cfg.Plan.Prices.Count;
            var counts = new int[n + 2];
            foreach (Tab t in all) counts[t.Group = GroupOf(t.Item)]++;
            Groups = Enumerable.Range(0, n + 2).Select(i => new TabletGroup
            {
                Name = i == n ? TabletGroup.Nothing : i == n + 1 ? TabletGroup.Rest : "", Mods = i < n ? cfg.Plan.Prices[i].Mods : new List<WantedMod>(), Start = -1,
                Count = counts[i], Made = all.Count(t => t.Made && t.Group == i), Chaos = i < n ? cfg.InChaos(cfg.Plan.Prices[i]) : i == n ? cfg.Plan.NothingWorth : 0
            }).ToList();
            Left = counts[n + 1];
            return counts;
        }

        // Every tablet goes to its group inside the same tab. Tablets swap places, so it also works when the tab is almost full.
        void Arrange()
        {
            for (int round = 0; round < 4; round++)
            {
                int total = cfg.GridSize * cfg.GridSize;
                int[] counts = Count(), start = TabletLayout.Starts(counts, total, cfg.GridSize, cfg.List.Gaps);
                for (int i = 0; i < Groups.Count; i++) if (counts[i] > 0) Groups[i].Start = start[i];
                if (MoveAll(counts, start, round == 0 ? Math.Max(60, cfg.ActionDelayMs) : 250)) { Sorted = all.Count - Left; log("Sorted: " + string.Join(", ", counts.Select(c => c.ToString()).ToArray()) + "."); return; }
                log("Not every tablet is in its place, reading the tab again.");
                // the tablets that were crafted in this run are found again by their text
                List<string> made = all.Where(t => t.Made).Select(t => t.Item.Text).ToList();
                int before = all.Count;
                all = ReadAll();
                foreach (Tab t in all) t.Made = made.Remove(t.Item.Text);
                if (all.Count < before) throw new StopRun("A tablet is missing from the tab. Check your cursor: it may hold it. Put it in an empty slot, then start again.", true);
            }
            throw new StopRun("Some tablets did not move to their place. Nothing is lost, start again to sort the rest. If it happens again, raise \"Wait around clicks\" in Settings.", true);
        }

        // Returns false when the tab does not look as expected.
        bool MoveAll(int[] counts, int[] start, int wait)
        {
            var at = all.ToDictionary(t => t.Slot);
            var wrong = new List<Tab>(all.OrderBy(t => t.Slot));
            var holes = new List<int>[counts.Length];
            for (int g = 0; g < counts.Length; g++)
            {
                holes[g] = Enumerable.Range(start[g], counts[g]).ToList();
                foreach (int slot in holes[g].ToList()) { Tab t; if (at.TryGetValue(slot, out t) && t.Group == g) { holes[g].Remove(slot); wrong.Remove(t); } }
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
                    List<int> mine = holes[hand.Group];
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
                if (end != path[0] && Read(cfg.GridSlot(end), ReadMode.Normal) != null) return false;
                Holding = true;
                for (int i = 0; i < path.Count; i++)
                {
                    Progress("Moving tablets, " + Math.Min(todo, todo - wrong.Count - path.Count + 2 + i) + " of " + todo);
                    ClickSlot(path[i], wait);
                }
                bool good = true;
                foreach (int slot in path.Skip(1).Reverse())
                {
                    string text = Read(cfg.GridSlot(slot), ReadMode.Normal);
                    if (text == null)
                    {
                        // a lost click: the tablet is still on the cursor, and this puts it down. Without one the click does nothing
                        ClickSlot(slot, 250);
                        text = Read(cfg.GridSlot(slot), ReadMode.Normal);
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

        public string Totals() { return Crafted + " crafted, " + Sorted + " sorted, " + Left + " not finished, " + Used + " currency used"; }
    }
}
