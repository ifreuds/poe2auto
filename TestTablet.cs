// Console test for the tablet crafter, run against a simulated stash. Not part of AutoCraft.exe.
// Build: csc /target:exe /main:AutoCraft.TabletTest /out:TabletTest.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TabletForm.cs TestTablet.cs
// Run it next to tablet-mods.json.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace AutoCraft
{
    // A small stash that follows the tablet rules of the game and refuses what the game refuses.
    // It throws on anything the tool must never do.
    public class FakeTabletGame : IGame
    {
        public class Item
        {
            public string Orb; public int Count;
            public string Type = "Abyss", Rarity = "Normal"; public bool Unid; public int Uses = 10, Id;
            public List<TabletMod> Mods = new List<TabletMod>(); public List<int> Rolls = new List<int>();
            public int Alched; // how often it was rerolled, and what was lost
            public List<TabletMod> Lost = new List<TabletMod>();

            public string Text()
            {
                if (Orb != null) return "Item Class: Stackable Currency\r\nRarity: Currency\r\n" + Orb + "\r\n--------\r\nStack Size: " + Count + "/5,000\r\n";
                string t = "Item Class: Tablet\r\nRarity: " + Rarity + "\r\n" + (Rarity == "Rare" && !Unid ? "Voidtouched Mandate " + Id + "\r\n" : "") + Type + " Tablet\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Implicit Modifier }\r\nAdds Abysses to a Map\r\n" + Uses + (Uses == 1 ? " use" : " uses") + " remaining\r\n--------\r\n";
                if (Unid) t += "Unidentified\r\n--------\r\n";
                else if (Mods.Count > 0)
                {
                    for (int i = 0; i < Mods.Count; i++)
                        t += "{ " + (Mods[i].IsPrefix ? "Prefix" : "Suffix") + " Modifier" + (Mods[i].Name.Length > 0 ? " \"" + Mods[i].Name + "\"" : "") + " (Tier: 1) }\r\n" + System.Text.RegularExpressions.Regex.Replace(Mods[i].Text, "\\(\\d+-\\d+\\)", Rolls[i] + "$0") + "\r\n";
                    t += "--------\r\n";
                }
                return t + "Can be used in a personal Map Device to add modifiers to a Map.\r\n";
            }
        }

        readonly TabletConfig cfg;
        readonly TabletMods mods;
        readonly Random rng;
        public readonly Dictionary<string, Item[]> Tabs = new Dictionary<string, Item[]>();
        public readonly Item[] Inv = new Item[60];
        public readonly Dictionary<string, Item> Bank = new Dictionary<string, Item>();
        public string Open = "source", HeldOrb; public bool Shift, StaleHover;
        public int LoseEvery, LoseMovesEvery, Clicks, StopAtClick = int.MaxValue, MaxPerAffix = 2, FullAfter = int.MaxValue;
        public readonly List<string> Order = new List<string>();
        public Item OnCursor; public bool Closing; public int MoveMs, LoseClosing; // Closing: item clicks are allowed
        int uses, moves; Point hover; long now, lastMove = -9999;

        public FakeTabletGame(TabletConfig c, TabletMods m, int seed)
        {
            cfg = c; mods = m; rng = new Random(seed);
            Tabs["source"] = new Item[c.GridSize * c.GridSize];
            foreach (string t in c.Targets.Keys) Tabs[t] = new Item[576];
        }

        public long NowMs { get { return now; } }
        public void Pause(int ms) { now += ms; if (Clicks > StopAtClick) throw new StopRun("F9", false); }
        public void HoldShift(bool down) { if (Shift && !down) HeldOrb = null; Shift = down; }

        Item At(Point p, out Item[] box, out int idx)
        {
            for (int i = 0; i < 60; i++) if (cfg.InvSlot(i) == p) { box = Inv; idx = i; return Inv[i]; }
            box = null; idx = -1;
            if (Open == "currency")
            {
                foreach (var k in cfg.OrbSlots) if (k.Value.P == p) return Bank.ContainsKey(k.Key) ? Bank[k.Key] : null;
                return null;
            }
            for (int i = 0; i < cfg.GridSize * cfg.GridSize; i++) if (cfg.GridSlot(i) == p) { box = Tabs[Open]; idx = i; return box[i]; }
            return null;
        }

        public string Read(Point p, ReadMode mode)
        {
            now += 40;
            Item[] b; int i; Item it;
            if (StaleHover && p != hover) { it = At(hover, out b, out i); hover = p; if (it != null) return it.Text(); }
            hover = p;
            it = At(p, out b, out i);
            return it == null ? null : it.Text();
        }

        public void AddRandom(Item it)
        {
            int per = it.Rarity == "Magic" ? 1 : MaxPerAffix;
            List<TabletMod> can = mods.For(it.Type).Where(m => it.Mods.Count(x => x.IsPrefix == m.IsPrefix) < per && !it.Mods.Contains(m) && !it.Mods.Any(x => x.Group.Length > 0 && x.Group == m.Group)).ToList();
            TabletMod n = can[rng.Next(can.Count)];
            it.Mods.Add(n); it.Rolls.Add(n.HasRange ? rng.Next(n.Lowest, n.Highest + 1) : 0);
        }

        bool Accepts(string orb, Item it)
        {
            switch (orb)
            {
                case Orbs.Wisdom: return it.Unid;
                case TabletOrbs.Transmute: return !it.Unid && it.Rarity == "Normal";
                case TabletOrbs.Augment: return !it.Unid && it.Rarity == "Magic" && it.Mods.Count < 2;
                case TabletOrbs.Regal: return !it.Unid && it.Rarity == "Magic" && it.Mods.Count < 2 * MaxPerAffix;
                case Orbs.Exalted: return !it.Unid && it.Rarity == "Rare" && it.Mods.Count < 2 * MaxPerAffix;
                default: return !it.Unid && it.Rarity != "Rare";
            }
        }

        public void Click(Point p, ClickKind k)
        {
            now += 40;
            if (++Clicks > StopAtClick) throw new StopRun("F9", false);
            hover = p;
            if (k == ClickKind.Left && !Shift) HeldOrb = null;
            if (p == cfg.Source.Tab.P) { Open = "source"; return; }
            if (p == cfg.Currency.Tab.P) { Open = "currency"; return; }
            foreach (var t in cfg.Targets) if (t.Value.Tab.P == p) { Open = t.Key; return; }
            Item[] box; int idx;
            Item it = At(p, out box, out idx);
            if (k == ClickKind.Right)
            {
                if (it == null || it.Orb == null || box == Inv || HeldOrb != null) throw new Exception("bad right click");
                HeldOrb = it.Orb; return;
            }
            if (k == ClickKind.Left)
            {
                if (HeldOrb == null && Closing && Open == "source" && box != Inv && box != null)
                {
                    // moving an item: pick up, put down or swap
                    if (now - lastMove < MoveMs || LoseClosing > 0 && ++moves % LoseClosing == 0) return;
                    lastMove = now;
                    box[idx] = OnCursor; OnCursor = it;
                    return;
                }
                if (HeldOrb == null || it == null || Open != "source") throw new Exception("left click without currency or on an empty slot");
                if (LoseEvery > 0 && ++uses % LoseEvery == 0) return;
                if (!Accepts(HeldOrb, it)) return;
                if (it.Uses < 10) throw new Exception("used " + HeldOrb + " on a used tablet");
                Use(HeldOrb, it);
                if (Order.Count == 0 || Order[Order.Count - 1] != HeldOrb) Order.Add(HeldOrb);
                if (--Bank[HeldOrb].Count == 0) { Bank.Remove(HeldOrb); HeldOrb = null; }
                return;
            }
            if (HeldOrb != null) throw new Exception("moved an item with a currency on the cursor");
            if (it == null) return;
            if (LoseMovesEvery > 0 && ++moves % LoseMovesEvery == 0) return;
            if (box == Inv)
            {
                if (it.Orb != null || it.Id >= 90000) throw new Exception("moved something of the player");
                int f = Array.IndexOf(Tabs[Open], null);
                if (f < 0 || f >= FullAfter) return;
                Tabs[Open][f] = it; Inv[idx] = null; return;
            }
            int slot = Array.IndexOf(Inv, null);
            if (slot < 0) return;
            Inv[slot] = it; box[idx] = null;
        }

        void Use(string orb, Item it)
        {
            switch (orb)
            {
                case Orbs.Wisdom: it.Unid = false; break;
                case TabletOrbs.Transmute: it.Rarity = "Magic"; AddRandom(it); break;
                case TabletOrbs.Regal: it.Rarity = "Rare"; AddRandom(it); break;
                case Orbs.Alchemy:
                    it.Alched++; it.Lost.AddRange(it.Mods);
                    it.Mods.Clear(); it.Rolls.Clear(); it.Rarity = "Rare";
                    for (int i = 0; i < 2 * MaxPerAffix; i++) AddRandom(it);
                    break;
                default: AddRandom(it); break;
            }
        }
    }

    public static class TabletTest
    {
        static int fails;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

        // copied in game by the player
        const string Unid = "Item Class: Tablet\nRarity: Magic\nAbyss Tablet\n--------\nItem Level: 81\n--------\n{ Implicit Modifier }\nAdds Abysses to a Map\n10 uses remaining\n--------\nUnidentified\n--------\nCan be used in a personal Map Device to add modifiers to a Map.\n";
        const string Normal = "Item Class: Tablet\nRarity: Normal\nAbyss Tablet\n--------\nItem Level: 80\n--------\n{ Implicit Modifier }\nAdds Abysses to a Map\n10 uses remaining\n--------\nCan be used in a personal Map Device to add modifiers to a Map.\n";
        const string Magic = "Item Class: Tablet\nRarity: Magic\nChallenger's Abyss Tablet\n--------\nItem Level: 80\n--------\n{ Implicit Modifier }\nAdds Abysses to a Map\n10 uses remaining\n--------\n{ Prefix Modifier \"Challenger's\" (Tier: 1) }\nMonsters have 11(10-15)% increased Effectiveness\n--------\nCan be used in a personal Map Device to add modifiers to a Map.\n";
        const string Rare = "Item Class: Tablet\nRarity: Rare\nVoidtouched Mandate\nAbyss Tablet\n--------\nItem Level: 80\n--------\n{ Implicit Modifier }\nAdds Abysses to a Map\n1 use remaining\n--------\n{ Prefix Modifier \"Elevated\" (Tier: 1) }\n12(12-18)% increased Experience gain in Map\n{ Prefix Modifier \"Brimming\" (Tier: 1) }\nMap has 31(25-35)% increased number of Rare Monsters\n{ Suffix Modifier \"of Champions\" (Tier: 1) }\n3(2-3) additional Rare Monsters are spawned from Abysses in Map\n{ Suffix Modifier \"of the Depths\" (Tier: 1) }\nAbysses in Map have 18(10-20)% increased chance to lead to an Abyssal Depths\n--------\nCan be used in a personal Map Device to add modifiers to a Map.\n";

        const string Champions = "(2-3) additional Rare Monsters are spawned from Abysses in Map";
        const string Depths = "Abysses in Map have (10-20)% increased chance to lead to an Abyssal Depths";
        const string Brimming = "Map has (25-35)% increased number of Rare Monsters";
        const string Gold = "(25-35)% increased Gold found in Map";

        static TabletMods mods;

        static WantedMod W(string text, int min, bool regal) { return new WantedMod { Mod = text, Min = min, Regal = regal }; }

        static TabletConfig Config(params TabletFilter[] filters)
        {
            var c = new TabletConfig { GridSize = 12, StoneLimit = 0 };
            c.Source.Tab = new Pt(73, 145); c.Currency.Tab = new Pt(750, 104);
            int y = 0;
            foreach (string o in TabletOrbs.Passes) c.OrbSlots[o] = new Pt(700, 500 + 40 * y++);
            c.Filters.AddRange(filters);
            foreach (TabletFilter f in filters) if (!c.Targets.ContainsKey(f.Target)) c.Targets[f.Target] = new TabRef { Tab = new Pt(1000, 100 + 20 * y++) };
            return c;
        }

        static TabletFilter[] Filters()
        {
            return new[]
            {
                new TabletFilter { Type = "Abyss", Target = "abyss", Need = 1, Price = 5, Wanted = { W(Champions, 0, true), W(Depths, 0, true) } },
                new TabletFilter { Type = "Abyss", Target = "abyss top", Need = 2, Price = 50, Wanted = { W(Champions, 3, true), W(Depths, 15, true), W(Brimming, 0, false) }, Never = { Gold } },
                new TabletFilter { Type = "Ritual", Target = "ritual", Price = 9, Wanted = { W("Ritual Altars in Map allow rerolling Favours (1-3) additional times", 2, true) } }
            };
        }

        static TabletFilter[] PairFilters()
        {
            TabletFilter[] f = Filters();
            foreach (TabletFilter x in f.Take(2)) { x.Pair = x.RegalPair = true; if (x.Wanted.All(w => w.Mod != Brimming)) x.Wanted.Add(W(Brimming, 0, true)); }
            return f;
        }

        static FakeTabletGame Game(TabletConfig c, int count, int seed)
        {
            var g = new FakeTabletGame(c, mods, seed);
            string[] types = { "Abyss", "Ritual", "Abyss", "Breach" }; // no filter for Breach
            for (int i = 0; i < count; i++)
            {
                var it = new FakeTabletGame.Item { Id = i, Type = types[i % 4], Unid = i % 5 == 1, Rarity = i % 5 < 2 ? "Magic" : "Normal", Uses = i % 17 == 3 ? 4 : 10 };
                if (it.Rarity == "Magic") for (int n = 0; n < 1 + i % 2; n++) g.AddRandom(it);
                g.Tabs["source"][i] = it;
            }
            foreach (string o in TabletOrbs.Passes) g.Bank[o] = new FakeTabletGame.Item { Orb = o, Count = 2000 };
            for (int i = 0; i < 12; i++) g.Inv[i * 4] = new FakeTabletGame.Item { Id = 90000 + i, Rarity = "Rare" };
            g.Inv[1] = new FakeTabletGame.Item { Orb = Orbs.Alchemy, Count = 3 };
            return g;
        }

        static string Try(TabletRunner r, bool craft, bool sort) { try { r.Run(craft, sort); return ""; } catch (StopRun s) { return s.Message; } }

        static TabletItem Parsed(FakeTabletGame.Item x) { return TabletItem.Parse(x.Text(), mods); }

        // Everything that must hold after a finished craft and sort.
        static string Wrong(TabletConfig c, FakeTabletGame g, int count)
        {
            var all = g.Tabs.Values.SelectMany(t => t).Where(x => x != null).ToList();
            if (all.Count != count) return "tablets lost: " + all.Count;
            foreach (FakeTabletGame.Item x in all)
            {
                bool touched = x.Uses == 10 && x.Type != "Breach";
                if (touched && (x.Unid || x.Rarity != "Rare")) return "not finished: " + Parsed(x).Summary();
                if (!touched && x.Alched > 0) return "touched: " + Parsed(x).Summary();
                if (x.Alched > 1) return "rerolled twice";
                if (x.Alched == 1 && x.Lost.Count < 2) return "rerolled before it had 2 modifiers";
                // a magic tablet that a filter wanted must never get an alchemy: checked with the lost modifiers
                if (x.Alched == 1)
                {
                    var was = new FakeTabletGame.Item { Type = x.Type, Rarity = "Magic" };
                    foreach (TabletMod m in x.Lost) { was.Mods.Add(m); was.Rolls.Add(0); }
                    bool good = x.Lost.Any(m => m.Text == Champions || m.Text == Depths) && (!c.Filters[0].RegalPair || x.Lost.Any(m => m.Text == Brimming));
                    if (x.Type == "Abyss" && good) return "a good tablet was rerolled: " + Parsed(was).Summary();
                }
                foreach (string t in c.Targets.Keys)
                {
                    bool here = g.Tabs[t].Contains(x);
                    TabletFilter best = c.Best(Parsed(x), mods);
                    if (here != (best != null && best.Target == t)) return "wrong tab " + t + ": " + Parsed(x).Summary();
                }
            }
            for (int i = 0; i < 12; i++) if (g.Inv[i * 4] == null || g.Inv[i * 4].Id != 90000 + i) return "inventory touched";
            if (g.Inv.Count(x => x != null) != 13) return "something was left in the inventory";
            if (g.OnCursor != null) return "a tablet is still on the cursor";
            return g.HeldOrb == null && !g.Shift ? "" : "currency still held";
        }

        public static int Main()
        {
            mods = TabletMods.Load(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tablet-mods.json")));
            Check(mods.All.Count == 86 && TabletMods.Types.All(t => mods.For(t).Count(m => m.IsPrefix) == 13) && mods.For("Abyss").Count == 33 && mods.For("Irradiated").Count == 24, "86 modifiers, 13 prefixes on every type");
            Check(TabletMods.Types.All(t => mods.For(t).Where(m => m.Name.Length > 0).GroupBy(m => m.Name).All(g => g.Count() == 1)), "names are unique within a tablet type");
            // every modifier is found again in a text as the game prints it
            foreach (string type in TabletMods.Types)
                foreach (TabletMod m in mods.For(type))
                {
                    var x = new FakeTabletGame.Item { Type = type, Rarity = "Magic" }; x.Mods.Add(m); x.Rolls.Add(m.Highest);
                    TabletItem p = Parsed(x);
                    if (p.Mods.Count != 1 || p.Mods[0].Mod != m || p.Mods[0].Roll != m.Highest || p.Type != type) Check(false, type + ": " + m.Text);
                }

            TabletItem u = TabletItem.Parse(Unid, mods), n = TabletItem.Parse(Normal, mods), mg = TabletItem.Parse(Magic, mods), ra = TabletItem.Parse(Rare, mods);
            Check(u.IsTablet && u.Unidentified && u.Rarity == "Magic" && u.Type == "Abyss" && u.UsesLeft == 10 && u.Mods.Count == 0, "reads the unidentified tablet");
            Check(n.Rarity == "Normal" && !n.Unidentified && n.Type == "Abyss" && n.Mods.Count == 0, "reads the normal tablet");
            Check(mg.Mods.Count == 1 && mg.Mods[0].Mod.Name == "Challenger's" && mg.Mods[0].Roll == 11 && mg.Type == "Abyss", "reads the magic tablet");
            Check(ra.UsesLeft == 1 && ra.Mods.Count == 4 && ra.Mods.All(m => m.Mod != null) && ra.Mods[2].Roll == 3 && ra.Mods[3].Roll == 18, "reads the rare tablet with 1 use left");

            TabletConfig c = Config(Filters());
            Check(c.Next(u, mods) == Orbs.Wisdom && c.Next(n, mods) == TabletOrbs.Transmute, "unidentified: wisdom, normal: transmute");
            Check(c.Next(mg, mods) == TabletOrbs.Augment, "one unwanted prefix: augment, a wanted suffix can still come");
            Check(c.Next(ra, mods) == null && c.Best(ra, mods) == null, "a partly used tablet is left alone");
            c.MinUses = 1;
            Check(c.Best(ra, mods).Target == "abyss top", "fits two filters: the higher price wins");
            c.Filters[1].Price = 1; Check(c.Best(ra, mods).Target == "abyss", "the price decides, not the order");
            c.Filters[1].Price = 50; c.Filters[1].Wanted[1].Min = 19; c.Filters[1].Need = 3;
            Check(c.Best(ra, mods).Target == "abyss", "a roll below the minimum does not count");
            c = Config(Filters());
            Func<string, string[], string> next = (rarity, texts) =>
            {
                var x = new FakeTabletGame.Item { Rarity = rarity };
                foreach (string t in texts) { TabletMod m = mods.Get(t); x.Mods.Add(m); x.Rolls.Add(m.Highest); }
                return c.Next(Parsed(x), mods);
            };
            const string Exp = "(12-18)% increased Experience gain in Map", Shrine = "Map contains an additional Shrine";
            Check(next("Magic", new[] { Exp, Champions }) == TabletOrbs.Regal, "wanted suffix on magic: regal");
            Check(next("Magic", new[] { Exp, Shrine }) == Orbs.Alchemy, "nothing wanted on magic: alchemy");
            Check(next("Magic", new[] { Shrine }) == TabletOrbs.Augment, "one modifier: always an augment before the decision");
            Check(next("Magic", new[] { Champions }) == TabletOrbs.Augment, "wanted suffix alone: augment first");
            Check(next("Rare", new[] { Exp, Champions, Shrine }) == Orbs.Exalted, "after the regal: exalt");
            Check(next("Rare", new[] { Exp, Gold, Shrine }) == Orbs.Exalted && next("Rare", new[] { Exp, Shrine, "Map has 1 additional random Modifier" }) == null, "a rare that cannot fit any more gets no exalt");
            c.Filters.RemoveRange(0, 1); c.Filters[0].Need = 1;
            Check(next("Magic", new[] { Gold, Champions }) == Orbs.Alchemy, "a never modifier sends a magic tablet to alchemy");
            Check(next("Magic", new[] { Brimming, Shrine }) == Orbs.Alchemy, "a wanted modifier without the regal tick is not enough");
            c.Filters[0].Need = 3; c.Filters[0].Wanted.Clear(); c.Filters[0].Wanted.AddRange(new[] { W(Champions, 0, true), W(Depths, 0, true), W(Shrine, 0, true) });
            Check(c.MissingSetup(true, true, mods).Any(m => m.Contains("possible")), "three suffixes at once are refused before the run");
            // a filter without wanted modifiers only sorts
            c = Config(new TabletFilter { Type = "Abyss", Target = "rest" });
            Check(next("Normal", new string[0]) == null && next("Magic", new[] { Champions, Exp }) == null && c.Next(u, mods) == null, "nothing wanted: no currency is spent");
            Check(c.MissingSetup(true, false, mods).Any(m => m.Contains("wanted")) && c.MissingSetup(false, true, mods).Count == 0, "nothing wanted: crafting does not start, sorting does");
            c.Filters.Add(new TabletFilter { Type = "Abyss", Target = "rest", Wanted = { W(Champions, 0, false) } });
            Check(next("Normal", new string[0]) == Orbs.Alchemy, "no check after 2 modifiers: straight to alchemy");
            // pairs: a prefix and a suffix
            c = Config(new TabletFilter { Type = "Abyss", Target = "pair", Pair = true, RegalPair = true, Wanted = { W(Brimming, 0, true), W(Champions, 0, true), W(Depths, 0, true) } });
            Check(next("Normal", new string[0]) == TabletOrbs.Transmute && next("Magic", new[] { Brimming }) == TabletOrbs.Augment && next("Magic", new[] { Champions }) == TabletOrbs.Augment, "pair: half of it gets an augment");
            Check(next("Magic", new[] { Brimming, Champions }) == TabletOrbs.Regal, "pair: both halves get a regal");
            Check(next("Magic", new[] { Exp, Champions }) == Orbs.Alchemy && next("Magic", new[] { Brimming, Shrine }) == Orbs.Alchemy, "pair: one half with a wrong other half gets alchemy");
            Func<string[], bool> fits = texts => { var x = new FakeTabletGame.Item { Rarity = "Rare" }; foreach (string t in texts) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(mods.Get(t).Highest); } return c.Best(Parsed(x), mods) != null; };
            Check(fits(new[] { Brimming, Exp, Depths, Shrine }) && !fits(new[] { Gold, Exp, Depths, Champions }), "pair: two wanted suffixes are not a pair");
            c.Filters[0].RegalPair = false;
            Check(next("Magic", new[] { Exp, Champions }) == TabletOrbs.Regal && next("Rare", new[] { Exp, Champions, Shrine }) == Orbs.Exalted && next("Rare", new[] { Exp, Gold, Champions }) == null, "pair wanted, regal on one: exalt only while the pair can still come");
            c.Filters[0].Pair = false; c.Filters[0].RegalPair = true;
            Check(next("Magic", new[] { Exp, Champions }) == Orbs.Alchemy && fits(new[] { Gold, Exp, Depths, Shrine }), "regal only on a pair, but one is enough to keep a finished tablet");
            c.Filters[0].Pair = true; c.Filters[0].Wanted.RemoveAt(0);
            Check(c.MissingSetup(true, true, mods).Any(m => m.Contains("possible")), "a pair without a wanted prefix is refused before the run");

            for (int seed = 0; seed < 40; seed++)
            {
                c = Config(Filters());
                FakeTabletGame g = Game(c, 140, seed); g.StaleHover = seed % 2 == 1;
                if (seed >= 20) { g.LoseEvery = 5 + seed % 7; g.LoseMovesEvery = 6 + seed % 5; }
                var r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing");
                string end = Try(r, true, true), bad = Wrong(c, g, 140);
                if (end != "" || bad != "") Check(false, "seed " + seed + ": " + end + " " + bad);
                if (seed % 10 == 0) Console.WriteLine("      seed " + seed + ": " + r.Totals() + ", " + g.NowMs / 1000 + " simulated s, " + string.Join(", ", g.Order.ToArray()));
            }
            Check(fails == 0, "40 full runs: no good tablet rerolled, used and Breach tablets untouched, all in the right tab, also with lost clicks");

            for (int seed = 0; seed < 20; seed++)
            {
                c = Config(PairFilters());
                FakeTabletGame g = Game(c, 140, 300 + seed);
                var r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing");
                string end = Try(r, true, true), bad = Wrong(c, g, 140);
                if (end != "" || bad != "") Check(false, "pairs, seed " + seed + ": " + end + " " + bad);
            }
            Check(fails == 0, "20 full runs with pairs: no pair rerolled, all in the right tab");

            // tablets that stay close up at the start of the tab, and the next run finds nothing to do
            foreach (int mode in new[] { 0, 1, 2, 3, 4 })
            {
                c = Config(Filters()); c.CloseGaps = mode != 1;
                FakeTabletGame g = Game(c, 140, 50 + mode); g.StaleHover = mode == 4;
                if (mode == 2) g.MoveMs = 200;       // the game needs longer between two clicks
                if (mode == 3) g.MoveMs = 100000000; // moving does not work at all
                var lines = new List<string>();
                string bad = "", end = "";
                int crafted = 0, before = 0;
                for (int run = 0; run < 2; run++)
                {
                    g.Closing = false; before = g.Tabs["source"].Count(x => x != null);
                    var r = new TabletRunner(c, mods, g, lines.Add);
                    r.OnProgress = p => { if (p.StartsWith("Closing")) g.Closing = true; };
                    r.OnSortUntil = s => c.SortUntil = s;
                    end += Try(r, true, true); bad += Wrong(c, g, 140); crafted = r.Crafted;
                }
                FakeTabletGame.Item[] tab = g.Tabs["source"];
                int stay = tab.Count(x => x != null);
                bool tidy = Array.FindLastIndex(tab, x => x != null) == stay - 1;
                Check(end + bad == "" && crafted == 0 && stay == before && stay > 60 && tidy == (mode != 1 && mode != 3) && (mode != 3 || lines.Any(l => l.Contains("could not be closed"))),
                    "closing gaps, case " + mode + ": " + stay + " tablets stay, " + (tidy ? "no gaps" : "gaps left") + " " + end + bad);
            }

            for (int lose = 4; lose < 60; lose++)
            {
                c = Config(Filters());
                FakeTabletGame g = Game(c, 100, lose); g.LoseClosing = lose;
                var r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing");
                string end = Try(r, true, true), bad = Wrong(c, g, 100);
                if (end + bad != "") Check(false, "closing gaps, every " + lose + ". click lost: " + end + bad);
            }
            Check(fails == 0, "a lost click while closing gaps never leaves a tablet on the cursor");

            // stopped anywhere, then started again
            for (int stop = 20; stop < 700; stop += 23)
            {
                c = Config(Filters());
                FakeTabletGame g = Game(c, 60, stop); g.StopAtClick = stop;
                var r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing"); r.OnSortUntil = s => c.SortUntil = s;
                Try(r, true, true);
                if (g.Shift) Check(false, "Shift still down after a stop");
                g.StopAtClick = int.MaxValue; g.HeldOrb = null;
                if (g.OnCursor != null) { g.Tabs["source"][Array.IndexOf(g.Tabs["source"], null)] = g.OnCursor; g.OnCursor = null; }
                // the player puts stranded tablets back
                for (int i = 0; i < 60; i++) if (g.Inv[i] != null && g.Inv[i].Orb == null && g.Inv[i].Id < 90000) { g.Tabs["source"][Array.IndexOf(g.Tabs["source"], null)] = g.Inv[i]; g.Inv[i] = null; }
                g.Open = "source";
                r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing"); r.OnSortUntil = s => c.SortUntil = s;
                string end = Try(r, true, true), bad = Wrong(c, g, 60);
                if (end != "" && !end.StartsWith("No tablet") || bad != "") Check(false, "restart after click " + stop + ": " + end + " " + bad);
            }
            Check(fails == 0, "a run stopped at any point can be started again");

            // small batches: the limit counts tablets with work left, so a second run takes the next ones
            c = Config(Filters()); c.StoneLimit = 5;
            FakeTabletGame h = Game(c, 40, 3);
            for (int i = 0; i < 12; i++)
            {
                var r = new TabletRunner(c, mods, h, delegate { }); r.OnProgress = p => h.Closing = p.StartsWith("Closing"); r.OnSortUntil = s => c.SortUntil = s;
                string e = Try(r, true, true);
                if (i == 0) Check(e == "" && r.Crafted <= 5 && r.Crafted > 0, "the limit holds: " + r.Totals());
            }
            Check(Wrong(c, h, 40) == "", "repeated limited runs finish the tab " + Wrong(c, h, 40));

            c = Config(Filters()); h = Game(c, 60, 4); h.Bank[TabletOrbs.Augment].Count = 7;
            string msg = Try(new TabletRunner(c, mods, h, delegate { }), true, true);
            Check(msg == "Out of currency: Orb of Augmentation." && !h.Shift && h.Tabs["source"].Count(x => x != null) == 60, "stops when a currency runs out: " + msg);
            c = Config(Filters()); h = Game(c, 60, 4); h.MaxPerAffix = 1;
            msg = Try(new TabletRunner(c, mods, h, delegate { }), true, true);
            Check(msg.Contains("atlas passives"), "explains missing atlas passives: " + msg);
            c = Config(Filters()); h = Game(c, 60, 4); h.FullAfter = 1;
            msg = Try(new TabletRunner(c, mods, h, delegate { }), true, true);
            Check(msg.Contains("probably full"), "stops when a target tab is full: " + msg);
            c = Config(Filters()); h = Game(c, 60, 4); h.Tabs["source"][9] = new FakeTabletGame.Item { Orb = "Exalted Orb", Count = 1 };
            msg = Try(new TabletRunner(c, mods, h, delegate { }), true, true);
            Check(msg.Contains("not a tablet") && h.Order.Count == 0, "stops before any craft when something else is in the tab: " + msg);

            Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            return fails;
        }
    }
}
