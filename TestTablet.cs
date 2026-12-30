// Console test for the tablet crafter, run against a simulated stash. Not part of AutoCraft.exe.
// Build: csc /target:exe /main:AutoCraft.TabletTest /out:TabletTest.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TestTablet.cs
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
            c.Upgrade(mods); // makes the goals from the regal marks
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
                TabletGoal goal = c.Goal(x.Type);
                // a magic tablet that a filter wanted must never get an alchemy: checked with the lost modifiers
                if (x.Alched == 1)
                {
                    var was = new FakeTabletGame.Item { Type = x.Type, Rarity = "Magic" };
                    foreach (TabletMod m in x.Lost) { was.Mods.Add(m); was.Rolls.Add(m.Lowest); }
                    if (goal.IsGood(Parsed(was), mods)) return "a good tablet was rerolled: " + Parsed(was).Summary();
                    if (x.Lost.Count < 2 && goal.CanBeGood(Parsed(was), mods)) return "rerolled too early: " + Parsed(was).Summary();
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

        // What the runner writes down, against the log of the same run and against what the tablets really have.
        static void RollTests()
        {
            var c = Config(Filters()); FakeTabletGame g = Game(c, 120, 9);
            var kept = new List<TabletRoll>(); var log = new List<string> { "2026-12-30 [10:00:00] === START: craft only ===" };
            var r = new TabletRunner(c, mods, g, s => log.Add("2026-12-30 [10:00:01] " + s)); r.OnRoll = kept.Add;
            string e = Try(r, true, false);
            Check(e == "" && kept.Count == r.Used && kept.Count > 100, "rolls: one record per orb, " + kept.Count + " " + e);
            Check(kept.All(x => x.Orb == Orbs.Wisdom || x.Got.Count == (x.Orb == Orbs.Alchemy ? 4 : 1) || x.Orb == TabletOrbs.Transmute && x.Got.Count == 2), "rolls: each orb added what it should");
            Check(kept.Where(x => x.Orb == Orbs.Alchemy).All(x => x.Had.Count == 0 && x.Got.Count(y => y.Prefix) == 2), "rolls: alchemy starts over");
            Func<TabletRoll, string> say = x => x.Type + x.Orb + string.Join("|", x.Had.ToArray()) + "+" + string.Join("|", x.Got.Select(y => y.Mod + y.Prefix).ToArray());
            List<TabletRoll> old = TabletRolls.FromLog(log, mods);
            Check(old.Count > kept.Count * 0.9 && old.All(x => kept.Any(k => say(k) == say(x))), "rolls: read from an old log, " + old.Count + " of " + kept.Count);
            var sum = new TabletRolls(); foreach (TabletRoll x in kept) for (int i = 0; i < 50; i++) sum.Add(x);
            string saved = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(sum);
            sum = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<TabletRolls>(saved);
            Check(TabletMods.Types.Sum(t => sum.Count(t)) == 50 * kept.Count(x => x.Orb != Orbs.Wisdom)
                && TabletMods.Types.Sum(t => sum.Got(t, TabletRolls.Alchemy, true).Values.Sum()) == 100 * kept.Count(x => x.Orb == Orbs.Alchemy), "rolls: counted, saved and read");
            Check(saved.Length < 150000, "rolls: " + 50 * kept.Count + " orbs take " + saved.Length / 1024 + " KB");

            // the size limit of the logs
            string file = Path.GetTempFileName();
            File.WriteAllLines(file, Enumerable.Range(1, 5000).Select(i => "line " + i).ToArray());
            Check(!LogFile.Trim(file, 1000000) && LogFile.Trim(file, 20000), "log: cut only over the limit");
            string[] rest = File.ReadAllLines(file); File.Delete(file);
            Check(rest.Last() == "line 5000" && rest.Length > 900 && rest[0] == "line " + (5001 - rest.Length), "log: the newest whole lines stay, " + rest.Length);
            var tail = new LogTail(); for (int i = 1; i <= 3000; i++) tail.AppendLine("roll " + i);
            Check(tail.Text("jewel.log").Split('\n').Length == LogTail.Most + 1 && tail.Text("jewel.log").EndsWith("roll 3000"), "log: the page shows the last lines only");

            double[] l = TabletRolls.Likely(10, 100);
            Check(Math.Abs(l[0] - 0.055) < 0.001 && Math.Abs(l[1] - 0.174) < 0.001, "rolls: likely range");

            // the shape of the POE2_HTC file with made-up weights
            Func<TabletMod, int, string> one = (m, w) => "{\"id\":\"Tablets/x\",\"type\":\"" + m.Affix + "\",\"text\":\"" + System.Text.RegularExpressions.Regex.Replace(m.Text, "\\(\\d+-\\d+\\)", "#") + "\",\"tiers\":[{\"weight\":" + w + "}]}";
            string other = "{\"id\":\"Rings/x\",\"type\":\"prefix\",\"text\":\"y\",\"tiers\":[{\"weight\":5}]}";
            TabletOdds all = TabletOdds.From("{\"mods\":[" + other + "," + string.Join(",", mods.All.Select(m => one(m, 10)).ToArray()) + "]}", "1", mods);
            Check(all.Weights.Count == mods.All.Count && all.Total(mods, "Ritual", true) == 10 * mods.For("Ritual").Count(m => m.IsPrefix), "estimates: every modifier is found by its words");
            TabletOdds some = TabletOdds.From("{\"mods\":[" + one(mods.All[0], 10) + "]}", "1", mods);
            Check(some.Total(mods, "Ritual", true) == 0, "estimates: no chance when a weight is missing");
            Check(TabletOdds.Rough("Breach", false) && !TabletOdds.Rough("Breach", true) && !TabletOdds.Rough("Ritual", false), "estimates: rough ones are marked");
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
            c.MoveLow = true; Check(c.TabFor(ra, mods) == TabletConfig.LowTab && c.TabFor(n, mods) == null, "few uses left: to the junk tab when that is on");
            c.MoveLow = false; Check(c.TabFor(ra, mods) == null, "or it stays");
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
            Check(next("Magic", new[] { Shrine }) == Orbs.Alchemy, "a bad suffix, only suffixes are good: no augment, straight to alchemy");
            Check(next("Magic", new[] { Exp }) == TabletOrbs.Augment, "a prefix, only suffixes are good: augment, a good suffix can still come");
            Check(next("Magic", new[] { Champions }) == TabletOrbs.Augment, "already good with one modifier: augment, then regal");
            Check(next("Rare", new[] { Exp, Champions, Shrine }) == Orbs.Exalted && next("Rare", new[] { Exp, Shrine, Gold }) == null, "after the regal: exalt, but not a rare without a good modifier");
            c.Goal("Abyss").Good.Add(W(Brimming, 0, false));
            Check(next("Magic", new[] { Shrine }) == TabletOrbs.Augment && next("Magic", new[] { Exp }) == TabletOrbs.Augment, "good prefixes too: a bad suffix still gets an augment");
            Check(next("Magic", new[] { Brimming, Shrine }) == TabletOrbs.Regal && next("Magic", new[] { Exp, Shrine }) == Orbs.Alchemy, "then one good modifier is enough");
            c.Goal("Abyss").Good.Clear(); c.Goal("Abyss").Good.Add(W(Depths, 21, false));
            Check(next("Magic", new[] { Exp, Depths }) == Orbs.Alchemy && next("Magic", new[] { Depths }) == Orbs.Alchemy, "a roll that is too low is a bad one");
            c.Goal("Abyss").Good[0].Min = 15; c.Filters.Clear();
            Check(next("Magic", new[] { Exp, Depths }) == TabletOrbs.Regal && c.MissingSetup(true, false, mods).Count == 0, "crafting needs no sorting filter");
            Check(c.MissingSetup(true, true, mods).Any(m => m.Contains("filter")), "sorting does");
            c.Goal("Abyss").Mode = TabletGoal.Alchemy; Check(next("Normal", new string[0]) == Orbs.Alchemy && next("Magic", new[] { Depths }) == Orbs.Alchemy && next("Rare", new[] { Depths, Exp, Gold }) == null, "alchemy on every one: no check");
            c.Goal("Abyss").Mode = TabletGoal.Off; Check(next("Normal", new string[0]) == null, "switched off: not crafted");
            c = Config(new TabletFilter { Type = "Abyss", Target = "rest" });
            Check(next("Normal", new string[0]) == null && next("Magic", new[] { Champions, Exp }) == null && c.Next(u, mods) == null, "nothing good picked: no currency is spent");
            Check(c.MissingSetup(true, false, mods).Any(m => m == "a good modifier") && c.MissingSetup(false, true, mods).Count == 0, "nothing good picked: crafting does not start, sorting does");
            c = Config(new TabletFilter { Type = "Abyss", Target = "x", Need = 3, Wanted = { W(Champions, 0, true), W(Depths, 0, true), W(Shrine, 0, true) } });
            Check(c.MissingSetup(true, true, mods).Any(m => m.Contains("possible")), "a filter for three suffixes at once is refused before the run");
            // pairs: a prefix and a suffix
            c = Config(new TabletFilter { Type = "Abyss", Target = "pair", Pair = true, RegalPair = true, Wanted = { W(Brimming, 0, true), W(Champions, 0, true), W(Depths, 0, true) } });
            Check(next("Normal", new string[0]) == TabletOrbs.Transmute && next("Magic", new[] { Brimming }) == TabletOrbs.Augment && next("Magic", new[] { Champions }) == TabletOrbs.Augment, "pair: half of it gets an augment");
            Check(next("Magic", new[] { Shrine }) == Orbs.Alchemy && next("Magic", new[] { Exp }) == Orbs.Alchemy, "pair: a bad first modifier goes straight to alchemy");
            Check(next("Magic", new[] { Brimming, Champions }) == TabletOrbs.Regal, "pair: both halves get a regal");
            Check(next("Magic", new[] { Exp, Champions }) == Orbs.Alchemy && next("Magic", new[] { Brimming, Shrine }) == Orbs.Alchemy, "pair: one half with a wrong other half gets alchemy");
            Func<string[], bool> fits = texts => { var x = new FakeTabletGame.Item { Rarity = "Rare" }; foreach (string t in texts) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(mods.Get(t).Highest); } return c.Best(Parsed(x), mods) != null; };
            Check(fits(new[] { Brimming, Exp, Depths, Shrine }) && !fits(new[] { Gold, Exp, Depths, Champions }), "pair: two wanted suffixes are not a pair");
            c.Goal("Abyss").Good.RemoveAt(0); c.Filters[0].Wanted.RemoveAt(0);
            Check(c.MissingSetup(true, false, mods).Any(m => m == "a good prefix and a good suffix for Abyss") && c.MissingSetup(false, true, mods).Any(m => m.Contains("possible")), "a pair without a prefix is refused before the run");

            // files from before 1.5
            c = Config(Filters());
            Check(c.Goals.Count == 2 && c.Goal("Abyss").Good.Count == 2 && c.Goal("Abyss").Good.All(w => w.Min == 0) && !c.Goal("Abyss").Pair && c.Goal("Ritual").Good[0].Min == 2, "old filters become goals: the regal marks, the lowest minimum");
            Check(Config(PairFilters()).Goal("Abyss").Pair && c.Filters.Count == 3 && c.Filters[1].Need == 2, "the regal on a pair is kept, the filters stay for sorting");
            Check(c.Filters.All(f => c.CoinOf(f) == TabletConfig.Exalted), "old prices stay in Exalted Orbs");
            c.Filters.Add(new TabletFilter { Price = 3 }); c.Upgrade(mods);
            Check(c.CoinOf(c.Filters[3]) == TabletConfig.Chaos && c.Goals.Count == 2, "new prices are in Chaos Orbs, and the change happens once");
            c.ChaosPerDivine = 16; c.ExaltedPerDivine = 320; c.Filters[3].Coin = TabletConfig.Divine;
            Check(c.InChaos(c.Filters[3]) == 48 && c.InChaos(c.Filters[1]) == 2.5, "prices in different currencies can be compared");
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            TabletConfig back = ser.Deserialize<TabletConfig>(ser.Serialize(c)); back.Upgrade(mods);
            Check(ser.Serialize(back) == ser.Serialize(c), "saving and loading changes nothing");

            // the starter setup
            c = Config(Filters()); c.PriceIn = TabletConfig.Chaos;
            const string Omens = "Ritual Favours in Map have (35-70)% increased chance to be Omens", Again = "Ritual Altars in Map allow rerolling Favours (1-3) additional times", Sooner = "Favours Deferred at Ritual Altars in Map reappear (25-40)% sooner";
            Func<string, int, double, string, StartMod> sm = (mod, min, price, date) => new StartMod { Mod = mod, Min = min, Price = price, PriceDate = date, League = "L" };
            var start = new TabletStart { Type = "Ritual", Mods = { sm(Sooner, 0, 0, ""), sm(Omens, 60, 40, "2026-12-30"), sm(Again, 2, 25, "2026-12-28") } };
            c.Goal("Ritual").Good.Add(W(Brimming, 0, false));
            c.Submit(start, mods);
            Func<string, TabletFilter> by = key => c.Filters.FirstOrDefault(f => f.StartKey == key);
            string both = TabletFilter.KeyOf(new[] { Omens, Again });
            Check(c.Filters.Count == 3 + 4 && by(both).Price == 65 && by(both).PriceFrom == TabletFilter.Sum && by(both).Need == 2 && by(both).PriceDate == "2026-12-28" && by(Omens).Price == 40 && by(Sooner).Price == 0, "starter: one filter for each suffix and one for the priced pair");
            Check(c.Goal("Ritual").Good.Count == 4 && c.Goal("Ritual").Good.First(w => w.Mod == Omens).Min == 60 && c.Goal("Ritual").Good.Any(w => w.Mod == Brimming) && c.Goal("Abyss").Good.Count == 2, "starter: the suffixes are good modifiers, the prefix and the other types stay");
            Check(c.Filters.All(f => f.Possible(mods)) && by(both).Target != by(Omens).Target && by(Omens).Target == by(Again).Target, "starter: every filter is possible, 2 tabs");
            Func<string[], TabletFilter> goes = texts => { var x = new FakeTabletGame.Item { Type = "Ritual", Rarity = "Rare" }; foreach (string t in texts) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(mods.Get(t).Highest); } return c.Best(Parsed(x), mods); };
            Check(goes(new[] { Exp, Gold, Omens, Again }) == by(both) && goes(new[] { Exp, Gold, Omens, Shrine }) == by(Omens) && goes(new[] { Exp, Gold, Sooner, Again }) == by(Again), "starter: tablets go to the pair or to the best single one");
            by(both).Price = 200; by(both).PriceFrom = ""; by(Again).Wanted.Add(W(Brimming, 0, false)); TabletFilter own = by(Again);
            start.Mods[1].Price = 50; start.Mods.RemoveAt(0); c.Submit(start, mods);
            Check(c.Filters.Count == 3 + 4 && by(both).Price == 200 && by(Omens).Price == 50 && by(Sooner) == null && c.Filters.Contains(own) && own.Wanted.Count == 2 && c.Filters.Any(f => f.Key == Again && f.StartKey == Again), "starter again: typed prices and changed filters stay, the rest follows");
            start.Mods.RemoveAt(0); c.Submit(start, mods);
            Check(c.Filters.Any(f => f.StartKey == both) && !c.Filters.Any(f => f.Key == Omens), "starter: a removed suffix goes, a pair with a typed price stays");
            start.Mods.Clear(); foreach (TabletMod m in mods.For("Ritual").Where(m => !m.IsPrefix)) start.Mods.Add(sm(m.Text, 0, 1 + start.Mods.Count, "2026-12-30"));
            Check(start.Pairs(mods).Count <= 10 && start.Pairs(mods)[0].Sum(m => m.Price) == start.Mods.Count * 2 - 1, "starter: pairs of the 5 most valuable ones only");

            // the link to the trade site
            Check(mods.All.All(m => m.Trade != null && m.Trade.Count > 0), "every modifier has its number on the trade site");
            var tf = new TabletFilter { Type = "Ritual", Need = 2, Wanted = { W("Ritual Favours in Map have (35-70)% increased chance to be Omens", 60, false), W("Rerolling Favours at Ritual Altars in Map costs (30-20)% reduced Tribute", 25, false) }, Never = { Gold } };
            string link = TradeSite.Link("Test (PL1)", TradeSite.Tablets(tf, mods, 10)), id = link.Substring(link.LastIndexOf('/') + 1), json;
            id = id.Replace('-', '+').Replace('_', '/'); while (id.Length % 4 > 0) id += "=";
            using (var zip = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(id)), System.IO.Compression.CompressionMode.Decompress)) json = new StreamReader(zip).ReadToEnd();
            Console.WriteLine("      " + link); Console.WriteLine("      " + json);
            Check(link.StartsWith("https://pathofexile2.com/trade/search/poe2/Test%20%28PL1%29/H4sI") || link.StartsWith("https://pathofexile2.com/trade/search/poe2/Test%20(PL1)/H4sI"), "the link has the league and the packed search");
            Check(json.Contains("\"type\":\"Ritual Tablet\"") && json.Contains("pseudo_number_of_uses_remaining\",\"value\":{\"min\":10}") && json.Contains("stat_4219853180\",\"value\":{\"min\":60}") && json.Contains("stat_2282052746\",\"value\":{\"max\":-25}") && json.Contains("\"type\":\"count\",\"value\":{\"min\":2}") && json.Contains("\"type\":\"not\""), "it asks for the type, the uses, both modifiers with their rolls and not for the third");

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

            // used tablets go to the junk tab, whatever they are
            c = Config(Filters()); c.MoveLow = true; c.Targets[TabletConfig.LowTab] = new TabRef { Tab = new Pt(1000, 700) };
            {
                FakeTabletGame g = Game(c, 140, 7);
                var r = new TabletRunner(c, mods, g, delegate { }); r.OnProgress = p => g.Closing = p.StartsWith("Closing");
                string end = Try(r, true, true);
                int low = g.Tabs[TabletConfig.LowTab].Count(x => x != null);
                Check(end == "" && low == 9 && g.Tabs[TabletConfig.LowTab].Where(x => x != null).All(x => x.Uses == 4 && x.Alched == 0) && !g.Tabs["source"].Any(x => x != null && x.Uses == 4), "used tablets are moved to the junk tab untouched: " + low + " " + end);
            }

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

            RollTests();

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
