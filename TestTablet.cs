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
            public string Type = "Abyss", Rarity = "Normal"; public bool Unid; public int Uses = 10, Id; public bool Silent; // unidentified, but the text does not say so
            public List<TabletMod> Mods = new List<TabletMod>(); public List<int> Rolls = new List<int>();
            public int Alched; // how often it was rerolled, and what was lost
            public List<TabletMod> Lost = new List<TabletMod>(); public List<int> LostRolls = new List<int>();

            public string Text()
            {
                if (Orb != null) return "Item Class: Stackable Currency\r\nRarity: Currency\r\n" + Orb + "\r\n--------\r\nStack Size: " + Count + "/5,000\r\n";
                string t = "Item Class: Tablet\r\nRarity: " + Rarity + "\r\n" + (Rarity == "Rare" && !Unid ? "Voidtouched Mandate " + Id + "\r\n" : "") + Type + " Tablet\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Implicit Modifier }\r\nAdds Abysses to a Map\r\n" + Uses + (Uses == 1 ? " use" : " uses") + " remaining\r\n--------\r\n";
                if (Unid) t += Silent ? "" : "Unidentified\r\n--------\r\n";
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
        public int Reads; // of the source tab
        public TabletConfig Real; // the slots the tab really has
        public int JamAt; int jams; public Item Jammed; // Jammed: no currency ever changes this one
        public int LoseEvery, LoseMovesEvery, Clicks, StopAtClick = int.MaxValue, MaxPerAffix = 2, FullAfter = int.MaxValue;
        public bool WholeStack; // Shift+click puts the whole stack down
        public readonly List<string> Order = new List<string>();
        public Item OnCursor; public bool Closing; public int MoveMs, LoseClosing; // Closing: item clicks are allowed
        int uses, moves; Point hover; long now, lastMove = -9999;

        public FakeTabletGame(TabletConfig c, TabletMods m, int seed)
        {
            cfg = c; mods = m; rng = new Random(seed);
            Tabs["source"] = new Item[c.GridSize * c.GridSize];
            foreach (string t in c.Targets.Keys) Tabs[t] = new Item[576];
        }

        public void Shuffle() { Item[] t = Tabs["source"]; for (int i = t.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); Item x = t[i]; t[i] = t[j]; t[j] = x; } }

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
            if (Real != null)
            {
                // the tab has its own slots, whatever the app believes
                double half = (Real.GridLast.X - Real.GridFirst.X) / (Real.GridSize - 1.0) / 2;
                for (int i = 0; i < Real.GridSize * Real.GridSize; i++) { Point q = Real.GridSlot(i); if (Math.Abs(q.X - p.X) < half && Math.Abs(q.Y - p.Y) < half) { box = Tabs[Open]; idx = i; return box[i]; } }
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
            if (b != null && b != Inv) Reads++;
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
                HeldOrb = it.Orb; if (JamAt > 0 && jams >= JamAt) JamAt = 0; return;
            }
            if (k == ClickKind.Left)
            {
                if (HeldOrb == null && Closing && (box == Inv || Open == "source" && box != null) && (OnCursor != null && OnCursor.Orb != null || it != null && it.Orb == Orbs.Wisdom))
                {
                    // a stack of scrolls
                    if (LoseClosing > 0 && ++moves % LoseClosing == 0) return;
                    if (OnCursor == null) { box[idx] = null; OnCursor = it; return; }
                    if (it != null) { if (it.Orb == OnCursor.Orb && !Shift) { it.Count += OnCursor.Count; OnCursor = null; return; } if (Shift) return; box[idx] = OnCursor; OnCursor = it; return; }
                    if (Shift && !WholeStack && OnCursor.Count > 1) { box[idx] = new Item { Orb = OnCursor.Orb, Count = 1 }; OnCursor.Count--; return; }
                    box[idx] = OnCursor; OnCursor = null;
                    return;
                }
                if (HeldOrb == null && Closing && (Shift || box == Inv) && OnCursor == null && it == null) return;
                if (HeldOrb == null && Closing && Open == "source" && box != Inv && box != null)
                {
                    // moving an item: pick up, put down or swap
                    if (now - lastMove < MoveMs || LoseClosing > 0 && ++moves % LoseClosing == 0) return;
                    lastMove = now;
                    box[idx] = OnCursor; OnCursor = it;
                    return;
                }
                if (HeldOrb == null || it == null || Open != "source") throw new Exception("left click without currency or on an empty slot");
                if (JamAt > 0 && ++jams >= JamAt || Jammed == it) return; // nothing works until the currency is picked up again
                if (LoseEvery > 0 && ++uses % LoseEvery == 0) return;
                if (!Accepts(HeldOrb, it)) return;
                if (it.Uses < 10) throw new Exception("used " + HeldOrb + " on a used tablet");
                Use(HeldOrb, it);
                if (Order.Count == 0 || Order[Order.Count - 1] != HeldOrb) Order.Add(HeldOrb);
                if (--Bank[HeldOrb].Count == 0) { Bank.Remove(HeldOrb); HeldOrb = null; }
                return;
            }
            if (HeldOrb != null || OnCursor != null) throw new Exception("moved an item with something on the cursor");
            if (it == null) return;
            if (LoseMovesEvery > 0 && ++moves % LoseMovesEvery == 0) return;
            if (it.Orb == Orbs.Wisdom)
            {
                if (Open == "currency" && box == Inv) { if (!Bank.ContainsKey(it.Orb)) Bank[it.Orb] = new Item { Orb = it.Orb }; Bank[it.Orb].Count += it.Count; Inv[idx] = null; return; }
                if (box == Inv) throw new Exception("the scrolls went into the tab");
                int n = Math.Min(40, it.Count);
                Item stack = Inv.FirstOrDefault(x => x != null && x.Orb == it.Orb && x.Count + n <= 40);
                int free = Array.IndexOf(Inv, null);
                if (stack == null && free < 0) return;
                if (stack != null) stack.Count += n; else Inv[free] = new Item { Orb = it.Orb, Count = n };
                it.Count -= n;
                if (box != null) box[idx] = null; else if (it.Count == 0) Bank.Remove(it.Orb);
                return;
            }
            if (Open == "currency") throw new Exception("moved something else in the currency tab");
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
                    it.Alched++; it.Lost.AddRange(it.Mods); it.LostRolls.AddRange(it.Rolls);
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

        const string Omens = "Ritual Favours in Map have (35-70)% increased chance to be Omens", Again = "Ritual Altars in Map allow rerolling Favours (1-3) additional times", Tribute = "Monsters Sacrificed at Ritual Altars in Map grant (18-30)% increased Tribute";
        const string Exp = "(12-18)% increased Experience gain in Map", Shrine = "Map contains an additional Shrine", ShrineChance = "Map has (70-100)% increased chance to contain Shrines";

        static TabletPrice P(double price, bool magic, params WantedMod[] m) { return new TabletPrice { Price = price, Magic = magic, Mods = m.ToList() }; }
        static WantedMod W(string text, int min) { return new WantedMod { Mod = text, Min = min }; }

        static TabletConfig Config(TabletList l, TabletOdds odds = null)
        {
            var c = new TabletConfig { GridSize = 12, Version = 4 };
            c.Source.Tab = new Pt(73, 145); c.Currency.Tab = new Pt(750, 104);
            int y = 0;
            foreach (string o in TabletOrbs.Passes) c.OrbSlots[o] = new Pt(700, 500 + 40 * y++);
            if (l.Marks.Count == 0) l.MarkFromPrices(mods);
            c.Lists.Add(l);
            Plan(c, odds);
            return c;
        }

        static TabletPlan Plan(TabletConfig c, TabletOdds odds = null) { return c.Plan = new TabletPlan(c.List, mods, odds, c.InChaos, null, c.PricesOf(c.List, mods)); }

        static TabletList Abyss()
        {
            return new TabletList { Name = "Abyss", Type = "Abyss", Normal = P(3, false), Nothing = P(2, false), Prices = { P(320, false, W(Champions, 3), W(Depths, 15)), P(100, true, W(Champions, 0)), P(20, false, W(Brimming, 0)), P(8, false, W(Depths, 15)) } };
        }

        // Prices like the ones of Freud's Ritual list.
        static TabletList Ritual()
        {
            return new TabletList { Name = "Ritual", Type = "Ritual", Normal = P(3, false), Nothing = P(2, false), Prices = {
                new TabletPrice { Price = 20, Coin = TabletConfig.Divine, Mods = { W(Again, 2), W(Omens, 60) } }, new TabletPrice { Price = 10, Coin = TabletConfig.Divine, Magic = true, Mods = { W(Again, 2) } },
                P(30, false, W(Omens, 60), W(Tribute, 0)), P(20, false, W(Omens, 60)) } };
        }

        static FakeTabletGame Game(TabletConfig c, int count, int seed)
        {
            var g = new FakeTabletGame(c, mods, seed);
            string[] types = { "Abyss", "Ritual", "Abyss", "Abyss" }; // only Abyss is on the list
            for (int i = 0; i < count; i++)
            {
                var it = new FakeTabletGame.Item { Id = i, Type = types[i % 4], Unid = i % 5 == 1, Rarity = i % 5 < 2 ? "Magic" : "Normal", Uses = i % 17 == 3 ? 4 : 10 };
                if (it.Rarity == "Magic") for (int n = 0; n < 1 + i % 2; n++) g.AddRandom(it);
                g.Tabs["source"][i] = it;
            }
            // some lie anywhere, with gaps between
            if (seed % 2 == 1) { g.Shuffle(); c.SortUntil = 143; }
            foreach (string o in TabletOrbs.Passes) g.Bank[o] = new FakeTabletGame.Item { Orb = o, Count = 2000 };
            for (int i = 0; i < 12; i++) g.Inv[i * 4] = new FakeTabletGame.Item { Id = 90000 + i, Rarity = "Rare" };
            g.Inv[1] = new FakeTabletGame.Item { Orb = Orbs.Alchemy, Count = 3 };
            return g;
        }

        static string Try(TabletRunner r, bool craft, bool sort) { try { r.Run(craft, sort); return ""; } catch (StopRun s) { return s.Message; } }

        static TabletItem Parsed(FakeTabletGame.Item x) { return TabletItem.Parse(x.Text(), mods); }

        // Everything that must hold after a finished craft and sort.
        static string Wrong(TabletConfig c, FakeTabletGame g, int count, bool sorted = true, int things = 13)
        {
            FakeTabletGame.Item[] tab = g.Tabs["source"];
            var all = tab.Where(x => x != null && x.Orb == null).ToList();
            if (all.Count != count || all.Distinct().Count() != count) return "tablets lost: " + all.Count;
            foreach (FakeTabletGame.Item x in all)
            {
                bool mine = x.Uses == 10 && x.Type == c.List.Type;
                if (!mine && x.Alched > 0) return "touched: " + Parsed(x).Summary();
                if (mine && x.Rarity == "Rare" && x.Mods.Count != 4) return "only " + x.Mods.Count + " modifiers";
                if (mine && c.Next(Parsed(x), mods) != null) return "not finished: " + Parsed(x).Summary();
                if (x.Alched > 1) return "rerolled twice";
                if (x.Alched == 1 && x.Lost.Count == 2)
                {
                    var was = new FakeTabletGame.Item { Type = x.Type, Rarity = "Magic", Mods = x.Lost, Rolls = x.LostRolls };
                    if (c.Next(Parsed(was), mods) != Orbs.Alchemy) return "a good tablet was rerolled: " + Parsed(was).Summary();
                }
            }
            if (sorted)
            {
                // the best price first, each group in one piece
                int last = -1; long was = 0;
                List<TabletKind> order = c.Plan.InOrder(all.Select(x => Parsed(x)).Where(i => c.Finished(i, mods)).Select(i => c.Plan.Kind(i)));
                foreach (FakeTabletGame.Item x in all)
                {
                    TabletItem it = Parsed(x);
                    int at = !c.Finished(it, mods) ? 9999 : !c.Plan.Kind(it).Good ? 9998 : order.IndexOf(c.Plan.Kind(it));
                    if (at < last) return "not in order: " + it.Summary();
                    long good = at == 9999 ? 0 : c.Plan.Quality(it);
                    if (at == last && good > was) return "a better roll lies behind: " + it.Summary();
                    last = at; was = good;
                }
                if (Enumerable.Range(1, 142).Any(i => tab[i] == null && tab[i - 1] == null && tab.Skip(i).Any(x => x != null)) && c.List.Gaps != TabletLayout.Auto) return "a wide gap";
            }
            for (int i = 0; i < 12; i++) if (g.Inv[i * 4] == null || g.Inv[i * 4].Id != 90000 + i) return "inventory touched";
            if (g.Inv.Count(x => x != null) != things) return "something was left in the inventory";
            if (g.OnCursor != null) return "a tablet is still on the cursor";
            return g.HeldOrb == null && !g.Shift ? "" : "currency still held";
        }

        static TabletRunner Runner(TabletConfig c, FakeTabletGame g, Action<string> log = null)
        {
            var r = new TabletRunner(c, mods, g, log ?? delegate { });
            r.OnFilled = l => { c.Filled = l; c.SortUntil = 0; };
            r.OnProgress = p => g.Closing = p.StartsWith("Moving") || p.StartsWith("Placing");
            return r;
        }

        // The plan against a million made tablets, made the way the plan thinks the game does it.
        static void PlanTests()
        {
            var odds = new TabletOdds { Patch = "made up", Read = "2026-12-30" };
            var dice = new Random(4);
            foreach (TabletMod m in mods.All) odds.Weights[m.Text] = 50 * dice.Next(1, 12);
            foreach (TabletList l in new[] { Ritual(), Abyss() })
            {
                TabletConfig c = Config(l, odds);
                TabletPlan p = c.Plan;
                Func<int, FakeTabletGame.Item> make = way =>
                {
                    var x = new FakeTabletGame.Item { Type = l.Type, Rarity = "Rare" };
                    if (way == 0) { for (int i = 0; i < 4; i++) Add(x, odds, dice, i % 2 == 0); return x; }
                    return x;
                };
                var cut = Config(ser.Deserialize<TabletList>(ser.Serialize(l)), odds);
                foreach (TabletPrice t in cut.List.Prices) { t.Price = Math.Min(60, c.InChaos(t)); t.Coin = TabletConfig.Chaos; }
                double said = Plan(cut, odds).AlchemyWorth + 0.044;
                double sum = 0; const int n = 40000;
                for (int i = 0; i < n; i++) sum += cut.Plan.Kind(Parsed(make(0))).Worth; // cut, so few very good ones don't make the test jump
                Check(Math.Abs(sum / n - said) < 0.35, l.Type + ": alchemy is worth " + said.ToString("0.00") + ", made tablets " + (sum / n).ToString("0.00"));
                Check(Math.Abs(p.Rows.Sum(r => r.Share) - 1) < 0.02, l.Type + ": the magic results add up to " + p.Rows.Sum(r => r.Share).ToString("0.000"));
                foreach (TabletPlan.Row row in p.Rows.Where(r => r.Share > 0.04).Take(4))
                {
                    Check(Math.Abs(row.Ends.Values.Sum() - 1) < 0.0001 && Math.Abs(row.Ends.Sum(e => e.Value * e.Key.Worth) - p.Cost(TabletOrbs.Regal) - p.Cost(Orbs.Exalted) - row.Worth[TabletPlan.Regal]) < 0.0001, l.Type + ": the shown results add up to the average");
                    double got = 0; int m = 0;
                    TabletPlan q = cut.Plan;
                    TabletPlan.Row same = q.Rows.First(r => r.Key == row.Key);
                    while (m < 2500)
                    {
                        var x = new FakeTabletGame.Item { Type = l.Type, Rarity = "Magic" };
                        Add(x, odds, dice, true); Add(x, odds, dice, false);
                        if (Key(x, q) != row.Key) continue;
                        Add(x, odds, dice, true); Add(x, odds, dice, false); x.Rarity = "Rare"; m++;
                        got += q.Kind(Parsed(x)).Worth;
                    }
                    Check(Math.Abs(got / m - same.Worth[TabletPlan.Regal] - 0.08) < 1.2, l.Type + ", " + row.Mods.Count + " good: regal is worth " + same.Worth[TabletPlan.Regal].ToString("0.00") + ", made " + (got / m).ToString("0.00"));
                }
                Check(p.CraftWorth >= p.AlchemyWorth && p.CraftWorth > 0, l.Type + ": craft " + p.CraftWorth.ToString("0.0") + ", alchemy only " + p.AlchemyWorth.ToString("0.0"));
            }
            Check(Config(Ritual()).Plan.Guess && !Config(Ritual(), odds).Plan.Guess, "plan: says when it has no estimates");
        }

        // A long list, like after adding the prices of friends who split the rolls elsewhere: every price has to count.
        static void ManyPricesTests()
        {
            var dice = new Random(7);
            var l = new TabletList { Name = "Abyss", Type = "Abyss", Normal = P(3, false), Nothing = P(2, false) };
            List<TabletMod> pre = mods.For("Abyss").Where(m => m.IsPrefix).ToList(), suf = mods.For("Abyss").Where(m => !m.IsPrefix).ToList();
            for (int i = 0; i < 400; i++)
            {
                int n = 2 + dice.Next(3);
                List<TabletMod> two = pre.OrderBy(m => dice.Next()).Take(2).Concat(suf.OrderBy(m => dice.Next()).Take(2)).OrderBy(m => dice.Next()).ToList();
                l.Put(P(4 + i * 0.5, false, two.Take(n).Select(m => W(m.Text, m.HasRange && dice.Next(4) > 0 ? m.Lowest + 1 + dice.Next(m.Highest - m.Lowest) : 0)).ToArray()));
            }
            foreach (TabletMod m in pre.Where(x => x.HasRange).Take(4)) { l.Mark(m.Text, TabletMark.Good); l.Marks.Last().High = m.Lowest + 2; }
            int pairs = l.Prices.SelectMany(p => p.Mods).Select(w => w.Mod + w.Min).Distinct().Count();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var plan = new TabletPlan(l, mods, null, p => p.Price);
            long ms = clock.ElapsedMilliseconds;
            Check(pairs > 130 && plan.Prices.Count == l.Prices.Count, "many prices: " + plan.Prices.Count + " of " + l.Prices.Count + " count, with " + pairs + " different modifiers and rolls, " + ms + " ms");
            string bad = "";
            foreach (TabletPrice p in l.Prices.Where(x => x.Mods.Count == 4))
            {
                var x = new FakeTabletGame.Item { Type = "Abyss", Rarity = "Rare" };
                foreach (WantedMod w in p.Mods) { TabletMod m = mods.Get(w.Mod); x.Mods.Add(m); x.Rolls.Add(w.Min > 0 ? w.Min : m.HasRange ? m.Lowest : 0); }
                TabletKind k = plan.Kind(Parsed(x));
                // it can also have the rolls of a better price
                if (!k.Good || k.Sure < p.Price) bad = p.Key() + ": " + k.Sure + " instead of " + p.Price;
            }
            Check(bad == "", "many prices: each one is found on its tablet " + bad);
            Check(Math.Abs(plan.Rows[0].Ends.Sum(e => e.Value * e.Key.Worth) - plan.Cost(TabletOrbs.Regal) - plan.Cost(Orbs.Exalted) - plan.Rows[0].Worth[TabletPlan.Regal]) < 0.0001, "many prices: the shown results add up to the average");

            // the split of a friend below the player's own one changes nothing for the player's groups
            TabletMod gold = pre.First(x => x.HasRange && x.Highest - x.Lowest > 4);
            TabletMod other = suf[0];
            l = new TabletList { Name = "Abyss", Type = "Abyss", Normal = P(3, false), Nothing = P(2, false), Prices = { P(20, false, W(gold.Text, 0)), P(20, false, W(gold.Text, gold.Highest)) } };
            l.Mark(gold.Text, TabletMark.Top); l.Marks[0].High = gold.Highest;
            Func<int, TabletKind> kind = roll => new TabletPlan(l, mods, null, p => p.Price).Kind(new TabletItem { IsTablet = true, Rarity = "Rare", Type = "Abyss", Mods = { new RolledMod { Mod = gold, Roll = roll } } });
            bool one = kind(gold.Highest).Has.Equals(kind(gold.Lowest).Has);
            l.Put(P(50, false, W(gold.Text, gold.Lowest + 2), W(other.Text, 0)));
            Check(one && kind(gold.Highest).Has.Equals(kind(gold.Lowest).Has) && kind(gold.Highest).Sure == 20, "many prices: equal prices stay one group, whatever a friend split");
        }

        // Marks and prices: which group a tablet is in, and what the app says about it.
        static void KindTests()
        {
            ManyPricesTests();
            var l = new TabletList { Type = "Ritual" };
            l.Mark(Again, TabletMark.Top); l.Mark(Omens, TabletMark.Good); l.Mark(Brimming, TabletMark.With); l.Mark(Gold, TabletMark.Good); l.Mark(Gold, TabletMark.Good); l.Mark(Exp, TabletMark.Top); l.Mark(Exp, TabletMark.With);
            Check(l.Marks.Count == 4 && l.LevelOf(Exp) == TabletMark.With && l.LevelOf(Gold) == 0, "marks: the same one again takes it away, another one replaces it");
            TabletConfig c = Config(l);
            Func<int, string[], TabletItem> rare = (roll, texts) =>
            {
                var x = new FakeTabletGame.Item { Rarity = "Rare", Type = "Ritual" };
                foreach (string t in texts.Concat(new[] { Shrine, "(25-35)% increased Gold found in Map" })) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(t == Omens ? roll : mods.Get(t).Highest); }
                return Parsed(x);
            };
            Func<int, string[], TabletKind> kind = (roll, texts) => c.Plan.Kind(rare(roll, texts));
            var o = new[] { Omens }; var ob = new[] { Omens, Brimming }; var ab = new[] { Again, Brimming }; var ao = new[] { Again, Omens }; var aob = new[] { Again, Omens, Brimming };
            Check(!kind(0, new[] { Brimming, Exp }).Good && kind(40, ob).Mods.Count == 2 && kind(40, o).Mods.Count == 1, "kinds: a companion alone is nothing good, next to a good one it counts");
            List<TabletKind> order = c.Plan.InOrder(new[] { kind(40, o), kind(0, new[] { Brimming }), kind(40, aob), kind(40, ob), kind(0, ab), kind(40, ao) });
            Check(order.Select(k => k.Mods.Count).SequenceEqual(new[] { 3, 2, 2, 2, 1, 0 }) && order[1] == kind(40, ao), "kinds: without a price the marks decide the order");
            Check(c.Next(rare(40, o), mods) == Orbs.Exalted && c.Plan.Rows.Any(r => r.Choice == TabletPlan.Regal) && c.Plan.Rows.Any(r => r.Choice == TabletPlan.Alchemy) && c.MissingSetup(false, false, mods).All(m => m != "a good modifier"), "marks are enough to craft, no price is needed");
            Check(order.All(k => k.Sure == 0 && k.Own == null), "kinds: a guess is never called a price");

            l.Put(new TabletPrice { Price = 5, Coin = TabletConfig.Divine, Mods = { W(Again, 0) } }); l.Put(P(500, false, W(Again, 0), W(Omens, 0), W(Brimming, 0))); Plan(c);
            Check(kind(0, ab).Low.Price == 5 && kind(0, ab).Sure == c.InChaos(l.Prices[0]) && kind(0, ab).High.Price == 500 && kind(0, ab).Worth <= 500 && kind(0, ab).Worth > kind(0, ab).Sure, "kinds: at least the best price inside, below the one that needs more");
            Check(kind(40, aob).Own.Price == 500 && kind(40, ob).High.Price == 500 && kind(40, ob).Low == null, "kinds: its own price counts");
            l.Mark(Brimming, TabletMark.With); Plan(c);
            Check(c.Plan.Prices.Count == 1 && l.Prices.Count == 2 && kind(40, aob) == kind(40, ao), "a price rests while one of its modifiers is not marked");
            l.Mark(Brimming, TabletMark.With); l.Marks.First(m => m.Mod == Omens).High = 60; Plan(c);
            Check(kind(59, o) != kind(60, o) && kind(60, o).Mods[0].Min == 60 && kind(60, o).Worth > kind(59, o).Worth && kind(59, o).Mods[0].Min == 0, "high rolls are a group of their own");
            Check(kind(60, aob).Own == null && kind(60, aob).Low.Price == 500, "and worth at least the others");
            l.Put(P(900, false, kind(60, aob).Mods.ToArray())); Plan(c);
            Check(kind(60, aob).Own.Price == 900 && kind(59, aob).Own.Price == 500 && l.Prices.Count == 3, "both have a price");

            // what is written down after a run
            var was = new TabletOutcome { When = "2027-01-01T10:00:00", Crafted = 2, Orbs = 7, Time = "1 min" };
            was.Add(rare(40, o), 3, "n", true); was.Add(rare(61, ao), 0, "m", true); was.Add(rare(61, ao), 1, "", false);
            was = ser.Deserialize<TabletOutcome>(ser.Serialize(was));
            List<TabletSeen> seen = was.Read("Ritual", mods);
            Check(seen.Count == 3 && seen[0].Slot == 3 && c.Plan.Kind(seen[0].Item) == kind(40, o) && seen[1].Item.Has(mods.Get(Omens)).Roll == 61 && !seen[2].Finished && !seen[2].Made, "the tablets of the last run are kept with their rolls");
            var sorted = new TabletOutcome(); sorted.Add(rare(61, ao), 5, "", true); sorted.Add(rare(40, o), 6, "", true); sorted.Add(rare(39, o), 7, "", true);
            sorted.SortedOnly(was);
            Check(sorted.Born == was.Born && ser.Deserialize<TabletOutcome>(ser.Serialize(sorted)).Born == was.Born, "sorting again keeps the time of the crafting");
            Check(sorted.Crafted == 2 && sorted.Orbs == 7 && sorted.Read("Ritual", mods).Select(t => t.Made).SequenceEqual(new[] { true, true, false }), "sorting again keeps what the run before made");
            l.Normal = P(7, false); l.Nothing = P(3, false); l.Magic = P(4, false); Plan(c);
            TabletTotal sum = c.Plan.Total(sorted);
            Check(sum.Count == 2 && sum.Counted && sum.Normal == 1 && sum.Magic == 1 && sum.Start == 11 && sum.Orbs == 7, "the total knows what they were before");
            sorted.Crafted = 0; sorted.WasRare = 1; sum = c.Plan.Total(sorted);
            Check(sum.Count == 3 && !sum.Counted && sum.Rare == 1 && sum.Start == 17, "without a crafting run the player says it");
            AdviceTests();
        }

        // The first real result: many good marks, but only one modifier and one combination pay.
        static void AdviceTests()
        {
            string me = "", arm = "", pits = "", four = "", depths = Depths;
            List<TabletMod> pre = mods.For("Abyss").Where(m => m.IsPrefix).ToList(), suf = mods.For("Abyss").Where(m => !m.IsPrefix && m.Text != Depths).ToList();
            me = pre[0].Text; arm = pre.First(m => m.Text != me && (m.Group.Length == 0 || m.Group != pre[0].Group)).Text; pits = suf[0].Text; four = suf.First(m => m.Text != pits && (m.Group.Length == 0 || m.Group != suf[0].Group)).Text;
            var l = new TabletList { Type = "Abyss", Normal = P(7, false), Nothing = P(3, false) };
            l.Mark(depths, TabletMark.Top); foreach (string m in new[] { me, arm, pits, four }) l.Mark(m, TabletMark.Good);
            l.Put(P(10, false, W(depths, 0))); l.Put(P(20, false, W(depths, 0), W(me, 0))); l.Put(P(12, false, W(depths, 0), W(pits, 0)));
            l.Put(P(55, false, W(arm, 0), W(four, 0), W(me, 0))); l.Put(P(6, false, W(arm, 0), W(me, 0))); l.Put(P(3, false, W(arm, 0), W(pits, 0))); l.Put(P(3, false, W(pits, 0), W(me, 0))); l.Put(P(3, false, W(me, 0)));
            TabletConfig c = Config(l);
            Func<string[], TabletItem> rare = texts => { var x = new FakeTabletGame.Item { Rarity = "Rare", Type = "Abyss" }; foreach (string t in texts) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(mods.Get(t).Highest); } return Parsed(x); };
            TabletItem jackpot = rare(new[] { arm, four, me }), bad = rare(new[] { arm, me });
            Check(c.Plan.Below(c.Plan.Kind(bad)) && !c.Plan.Below(c.Plan.Kind(jackpot)), "a price under the one of a normal tablet is below it");
            List<TabletAdvice> a = c.Plan.Advice(new[] { jackpot, bad }, p => true);
            Check(a.Count == 3 && a.All(x => x.To == TabletMark.With && x.From == TabletMark.Good) && a.First(x => x.Mod == me).Lose == 3 && a.First(x => x.Mod == me).Pay == 1 && !a.First(x => x.Mod == me).Few && a.First(x => x.Mod == pits).Few, "marks from prices: " + string.Join("; ", a.Select(x => mods.Get(x.Mod).Short + " " + x.From + ">" + x.To + " " + x.Lose + "/" + x.Pay).ToArray()));
            double before = c.Plan.Least(bad);
            foreach (TabletAdvice x in a) l.Marks.First(m => m.Mod == x.Mod).Level = x.To;
            l.Marks.First(m => m.Mod == four).Level = TabletMark.With; Plan(c);
            Check(c.Plan.Kind(jackpot).Good && c.Plan.Kind(jackpot).Own.Price == 55 && !c.Plan.Kind(bad).Good && c.Plan.Least(bad) == before && before == 6, "a combination that pays stays good whatever the marks are, the others keep their price in the total");
            Check(c.Plan.Advice(new TabletItem[0], p => true).Count == 0, "no second round of the same advice");
            l.Alone.Add(P(30, true, W(four, 0))); l.Alone.Add(P(2, true, W(depths, 0))); Plan(c);
            a = c.Plan.Advice(new TabletItem[0], p => true);
            Check(a.Count == 1 && a[0].Mod == four && a[0].To == TabletMark.Top && a[0].Magic && !a[0].Few, "one that sells alone on a magic tablet becomes a top one, a low price alone takes nothing away");
            // a combination by hand, nothing in it is marked
            TabletMod wide = suf.First(m => m.Text != pits && m.Text != four && m.HasRange && m.Highest > m.Lowest + 1 && (m.Group.Length == 0 || m.Group != mods.Get(pits).Group));
            Func<int, string[], TabletItem> roll = (r, texts) => { var x = new FakeTabletGame.Item { Rarity = "Rare", Type = "Abyss" }; foreach (string t in texts) { x.Mods.Add(mods.Get(t)); x.Rolls.Add(t == wide.Text ? r : mods.Get(t).Highest); } return Parsed(x); };
            l = new TabletList { Type = "Abyss", Normal = P(7, false), Nothing = P(3, false) }; l.Mark(depths, TabletMark.Top);
            TabletPrice own = P(90, false, W(arm, 0), W(wide.Text, wide.Highest)); own.ByHand = true; l.Put(own); c = Config(l);
            TabletKind whole = c.Plan.Kind(roll(wide.Highest, new[] { arm, wide.Text })), low = c.Plan.Kind(roll(wide.Lowest, new[] { arm, wide.Text }));
            Check(whole.Good && whole.Own == own && !low.Good && !c.Plan.Kind(rare(new[] { arm })).Good, "a combination by hand counts without marks, and only with its rolls");
            Check(c.Plan.Kind(rare(new[] { arm, depths })) == c.Plan.Kind(rare(new[] { depths })) && c.Plan.Kind(roll(wide.Highest, new[] { arm, wide.Text, depths })).Low == own, "its parts make no groups of their own");
            own.Price = 5; Plan(c); Check(c.Plan.Prices.Count == 0 && !c.Plan.Kind(roll(wide.Highest, new[] { arm, wide.Text })).Good, "below a normal tablet it needs marks");
            own.Price = 90; l.Marks.Clear(); Plan(c);
            Check(l.Ready && c.Next(new TabletItem { IsTablet = true, Type = "Abyss", Rarity = "Normal", UsesLeft = 10 }, mods) != null, "one combination is enough to craft");
            // high rolls with the same price are one group again
            l = new TabletList { Type = "Abyss", Name = "Secret name", Normal = P(7, false) }; l.Mark(wide.Text, TabletMark.Top); l.Marks[0].High = wide.Highest; l.Mark(me, TabletMark.Good);
            Func<TabletPrice, TabletPrice> dated = p => { p.Date = "2026-12-31"; p.League = "Test"; return p; };
            l.Put(dated(P(10, false, W(wide.Text, 0)))); l.Put(dated(P(15, false, W(wide.Text, wide.Highest)))); c = Config(l);
            Func<int, TabletKind> of = r => c.Plan.Kind(roll(r, new[] { wide.Text }));
            Check(of(wide.Lowest) != of(wide.Highest) && of(wide.Lowest).Same.Count == 0, "different prices: two groups");
            l.Prices[1].Price = 10; Plan(c);
            Check(of(wide.Lowest) == of(wide.Highest) && of(wide.Lowest).Same.Count == 1 && of(wide.Highest).Mods[0].Min == 0, "the same price for high rolls: one group");
            // combinations with the same price lie next to each other, the ones below a normal tablet behind the others
            l.Prices[1].Price = 30; l.Put(dated(P(20, false, W(wide.Text, 0), W(me, 0)))); l.Put(dated(P(3, false, W(me, 0)))); l.Put(dated(P(30, false, W(me, 0), W(four, 0)))); Plan(c);
            TabletItem[] items = { roll(0, new[] { me }), roll(wide.Lowest, new[] { wide.Text }), roll(wide.Lowest, new[] { wide.Text, me }), roll(wide.Highest, new[] { wide.Text }), roll(0, new[] { me, four }) };
            List<TabletKind> line = c.Plan.InOrder(items.Select(x => c.Plan.Kind(x)));
            Check(line.Select(k => k.Sure).SequenceEqual(new double[] { 30, 30, 20, 10, 3 }) && TabletPlan.SamePrice(line[0], line[1]) && !TabletPlan.SamePrice(line[1], line[2]), "order: both with 30 side by side, then 20, 10, and the one below a normal tablet");
            l.Prices.RemoveRange(2, 3); l.Prices[1].Price = 10; Plan(c);
            BookTests(l, dated, me);
            SharedTests(me);
            l = new TabletList { Type = "Abyss", Normal = P(7, false) }; l.Mark(me, TabletMark.Good); l.Put(P(3, false, W(me, 0))); l.Put(P(3, false, W(me, 0), W(pits, 0))); c = Config(l);
            Check(c.Plan.Advice(new TabletItem[0], p => true).Count == 0, "the last good mark is never taken away");
        }

        // Combinations for every tablet type.
        static void SharedTests(string me)
        {
            TabletMod xp = mods.All.First(m => m.Short == "Experience"), shrine = mods.All.First(m => m.Short == "Extra Shrine"), other = mods.All.First(m => !m.IsPrefix && !m.General && m.OnType("Ritual"));
            Func<TabletItem> hit = () => new TabletItem { IsTablet = true, Type = "Breach", Rarity = "Rare", UsesLeft = 10, Mods = { new RolledMod { Mod = mods.Get(me), IsPrefix = true, Roll = 12 }, new RolledMod { Mod = xp, IsPrefix = true, Roll = xp.Lowest }, new RolledMod { Mod = shrine, Roll = 1 } } };
            var breach = new TabletList { Type = "Breach", Normal = P(4, false) };
            TabletConfig c = Config(breach);
            Check(!c.Plan.Kind(hit()).Good && c.MissingSetup(true, false, mods).Contains("a good modifier"), "nothing shared: not a good tablet");
            c.Shared.Add(P(90, false, W(me, 0), W(xp.Text, 0), W(shrine.Text, 0)));
            c.Shared.Add(P(70, false, W(me, 0), W(other.Text, 0)));
            c = ser.Deserialize<TabletConfig>(ser.Serialize(c)); Plan(c);
            TabletKind k = c.Plan.Kind(hit());
            Check(k.Good && k.Own != null && k.Sure == 90 && c.Plan.Prices.Count == 1 && !c.MissingSetup(true, false, mods).Contains("a good modifier"), "a shared combination counts on another type without marks, one that the type can't have does not");
            TabletItem less = hit(); less.Mods.RemoveAt(2);
            Check(!c.Plan.Kind(less).Good, "a part of it is nothing good");
            c.List.Put(P(30, false, W(me, 0), W(xp.Text, 0), W(shrine.Text, 0))); Plan(c);
            Check(c.Plan.Kind(hit()).Sure == 30, "the price of the list wins");
            c.List.Prices[0].Price = 2; c.Shared.Clear(); Plan(c);
            Check(c.ToShare(mods, p => true).Count == 0, "below a normal tablet: not proposed for sharing");
            c.List.Prices[0].Price = 30; c.List.Put(P(50, false, W(me, 0), W(mods.For("Breach").First(m => !m.General && !m.IsPrefix).Text, 0)));
            Check(c.ToShare(mods, p => true).Count == 1 && c.ToShare(mods, p => true)[0].Key.Price == 30, "only general modifiers are proposed");
            c.Share(P(30, false, W(shrine.Text, 0), W(xp.Text, 0), W(me, 0)));
            Check(c.ToShare(mods, p => true).Count == 0, "and not when it is shared already");
            Check(ser.Serialize(TradeSite.Tablets("", new WantedMod[0], mods, 10, "rare")).IndexOf("\"type\":\" Tablet") < 0, "the search for all types names no type");
        }

        // The price book for a friend.
        static void BookTests(TabletList l, Func<TabletPrice, TabletPrice> dated, string me)
        {
            dated(l.Normal); l.Alone.Add(dated(P(12, true, W(me, 0)))); l.Prices[0].ByHand = true; l.Prices[0].Coin = TabletConfig.Divine; l.Prices[0].Price = 2.5;
            var other = P(99, false, W(me, 0)); other.League = "Old one"; other.Date = "2026-11-01"; l.Put(other);
            string text = TabletBook.Of(l, "Test").Message();
            TabletBook b = TabletBook.Read("> hi, here:\r\n" + text + "\r\nhave fun", mods);
            Check(b != null && b.Type == "Abyss" && b.League == "Test" && b.Marks.Count == 2 && b.Marks[0].High == l.Marks[0].High && b.Prices.Count == 2 && b.Alone.Count == 1 && b.Normal.Price == 7 && b.To == "2026-12-31" && b.Prices[0].ByHand && b.Prices[0].Price == 2.5 && b.Prices[0].Coin == TabletConfig.Divine && b.Prices[1].Key() == l.Prices[1].Key(), "a price book survives the trip, without the prices of another league, " + text.Length + " letters");
            Check(!text.Contains("Secret") && !Plain(text).Contains("Secret"), "the name of the list stays at home");
            var mine = new TabletList { Type = "Abyss" }; mine.Mark(l.Marks[0].Mod, TabletMark.With); mine.Put(P(77, false, W(l.Marks[0].Mod, 0))); mine.Normal = P(5, false);
            b.Into(mine);
            Check(mine.Prices.Count == 2 && mine.Prices[0].Price == 77 && mine.LevelOf(l.Marks[0].Mod) == TabletMark.With && mine.LevelOf(me) == TabletMark.Good && mine.Normal.Price == 5 && mine.Alone.Count == 1, "own prices and marks stay");
            b.Into(mine); Check(mine.Prices.Count == 2 && mine.Alone.Count == 1, "adding it twice changes nothing");
            Check(TabletBook.Read(null, mods) == null && TabletBook.Read("hello", mods) == null && TabletBook.Read("ACP1:abcd", mods) == null && TabletBook.Read(text.Substring(0, text.Length - 40), mods) == null, "other or damaged text is refused");
            Check(TabletBook.Read(Packed("Abyss\nTest\n+Unknown modifier\np 5 0 20261231 00 0:0\np 9999999 0 20261231 00 0:0\nn 7 0 20261231 00"), mods).Skipped == 2 && TabletBook.Read(Packed("Abyss\nTest\n+Unknown modifier\np 5 0 20261231 00 0:0\nn 7 0 20261231 00"), mods).Skipped == 1 && TabletBook.Read(Packed("Abyss\nTest\n+" + new string('x', 500000)), mods) == null, "unknown modifiers are left out, nonsense and huge texts are refused");
            string why;
            Check(TabletBook.Read(text.Replace("\r\n```", ""), mods) != null && TabletBook.Read("> " + text.Insert(text.IndexOf("ACP1:") + 60, "\r\n> ").Insert(text.IndexOf("ACP1:") + 30, " "), mods) != null, "line breaks and spaces in the text do no harm");
            TabletBook.Read("hello", mods, out why); string first = why; TabletBook.Read(text.Replace("ACP1:", "ACP2:"), mods, out why); string newer = why; TabletBook.Read(text.Remove(text.IndexOf("ACP1:") + 40, 2), mods, out why);
            Check(first.Contains("not a price list") && newer.Contains("newer") && why.Contains("damaged"), "it says what is wrong with a text");
            Check(TabletBook.Read(Packed("Abyss\nTest\nn 7 0 20261231 00"), mods) != null, "texts of older apps still work");
            var many = new TabletList { Type = "Abyss" }; var dice = new Random(4); List<TabletMod> can = mods.For("Abyss");
            while (many.Prices.Count < 40) { TabletPrice p = dated(P(dice.Next(1, 90), false, can.OrderBy(m => dice.Next()).Take(3).Select(m => W(m.Text, 0)).ToArray())); if (p.Problem(mods).Length == 0) many.Put(p); }
            text = TabletBook.Of(many, "Test").Message();
            Check(TabletBook.Read(text, mods).Prices.Count == 40, "40 combinations take " + text.Length + " letters");
        }

        static string Plain(string text)
        {
            string s = System.Text.RegularExpressions.Regex.Match(text.Substring(text.IndexOf(TabletBook.Tag) + 5), "^[A-Za-z0-9_-]+").Value.Replace('-', '+').Replace('_', '/');
            using (var z = new StreamReader(new System.IO.Compression.DeflateStream(new MemoryStream(Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4))), System.IO.Compression.CompressionMode.Decompress))) return z.ReadToEnd();
        }

        static string Packed(string plain)
        {
            var to = new MemoryStream();
            using (var z = new System.IO.Compression.DeflateStream(to, System.IO.Compression.CompressionMode.Compress)) { byte[] b = System.Text.Encoding.UTF8.GetBytes(plain); z.Write(b, 0, b.Length); }
            return TabletBook.Tag + Convert.ToBase64String(to.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static readonly System.Web.Script.Serialization.JavaScriptSerializer ser = new System.Web.Script.Serialization.JavaScriptSerializer();

        static string Key(FakeTabletGame.Item x, TabletPlan p)
        {
            var l = new List<WantedMod>();
            foreach (var g in p.Prices.SelectMany(t => t.Mods).SelectMany(m => new[] { W(m.Mod, 0), m }).GroupBy(m => m.Mod))
            {
                RolledMod r = Parsed(x).Has(mods.Get(g.Key));
                if (r != null && g.Any(m => r.Roll >= m.Min)) l.Add(g.Where(m => r.Roll >= m.Min).OrderByDescending(m => m.Min).First());
            }
            return string.Join("|", l.OrderBy(m => m.Mod, StringComparer.Ordinal).Select(m => m.Mod + ">" + m.Min).ToArray());
        }

        static void Add(FakeTabletGame.Item x, TabletOdds odds, Random dice, bool prefix)
        {
            List<TabletMod> can = mods.For(x.Type).Where(m => m.IsPrefix == prefix && !x.Mods.Contains(m) && !x.Mods.Any(y => y.IsPrefix == prefix && y.Group.Length > 0 && y.Group == m.Group)).ToList();
            double at = dice.NextDouble() * can.Sum(m => odds.Weight(m));
            TabletMod got = can.First(m => (at -= odds.Weight(m)) < 0);
            x.Mods.Add(got); x.Rolls.Add(got.HasRange ? dice.Next(got.Lowest, got.Highest + 1) : 0);
        }

        // What the runner writes down, against the log of the same run and against what the tablets really have.
        static void RollTests()
        {
            var c = Config(Abyss()); FakeTabletGame g = Game(c, 140, 9);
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

        // A normal tab, but the app is set to quad tab.
        static void WrongSizeTests()
        {
            foreach (string kind in new[] { "mixed", "normal", "magic", "few", "sort" }) for (int seed = 2; seed < 8; seed += 2)
            {
                TabletConfig c = Config(Abyss());
                c.GridSize = 24; c.ChangeGridSize(12);
                FakeTabletGame g = Game(c, 40, seed);
                g.Real = new TabletConfig { GridSize = 12, GridFirst = c.GridFirst, GridLast = c.GridLast };
                foreach (FakeTabletGame.Item x in g.Tabs["source"].Where(x => x != null && kind != "mixed"))
                {
                    x.Type = "Abyss"; x.Unid = false; x.Uses = 10; x.Mods.Clear(); x.Rolls.Clear();
                    x.Rarity = kind == "normal" ? "Normal" : kind == "sort" ? "Rare" : "Magic";
                    for (int n = 0; n < (kind == "normal" ? 0 : kind == "sort" ? 4 : 1); n++) g.AddRandom(x);
                }
                c.ChangeGridSize(24);
                if (kind == "few") c.StoneLimit = 10;
                int told = 0;
                TabletRunner r = Runner(c, g);
                r.OnNormalTab = () => told++;
                string e = Try(r, kind != "sort", kind != "few");
                string wrong = e != "" ? e : kind == "few" ? (r.Crafted == 10 && g.Tabs["source"].Count(x => x != null && x.Rarity == "Rare") == 10 ? "" : r.Crafted + " crafted") : Wrong(c, g, 40);
                Check(wrong == "" && told == 1 && c.GridSize == 12 && r.Note.StartsWith("This is a normal tab") && (kind != "normal" || r.Crafted == 40), "a normal tab set as quad tab, " + kind + " " + seed + ": " + wrong + " told " + told + ", size " + c.GridSize + ", crafted " + r.Crafted);
            }
            // a real quad tab with the same magic tablets in it stays one
            TabletConfig q = Config(Abyss()); q.GridSize = 24;
            FakeTabletGame h = Game(q, 40, 2);
            FakeTabletGame.Item one = h.Tabs["source"].First(x => x != null && x.Rarity == "Magic" && !x.Unid && x.Type == "Abyss");
            for (int i = 0; i < 40; i++) h.Tabs["source"][i] = new FakeTabletGame.Item { Id = i, Rarity = "Magic", Mods = one.Mods.ToList(), Rolls = one.Rolls.ToList() };
            string s = Try(Runner(q, h), true, true);
            Check(s == "" && q.GridSize == 24 && Wrong(q, h, 40) == "", "equal tablets in a quad tab " + s + Wrong(q, h, 40));
        }

        // How much of a quad tab is read.
        static void ReadTests()
        {
            WrongSizeTests();
            Func<TabletConfig> quad = () => { TabletConfig q = Config(Abyss()); q.GridSize = 24; return q; };
            TabletConfig c = quad(); FakeTabletGame g = Game(c, 40, 2);
            string e = Try(Runner(c, g), false, true);
            int reads = g.Reads; g.Reads = 0;
            Check(e == "" && reads < 40 + 100, "40 tablets in a quad tab: " + reads + " reads with sorting " + e);
            e = Try(new TabletRunner(c, mods, g, delegate { }), true, false);
            int end = Array.FindLastIndex(g.Tabs["source"], x => x != null);
            Check(e == "" && Wrong(c, g, 40, false) == "", "a sorted tab is read to its last tablet, " + g.Reads + " reads for the second run " + e + Wrong(c, g, 40, false));

            c = quad(); g = Game(c, 40, 2); var lines = new List<string>();
            e = Try(Runner(c, g, lines.Add), true, true);
            Check(e == "" && Wrong(c, g, 40) == "" && lines.Any(l => l.StartsWith("Reading ends here: nothing after column 2, row 16")), "a new tab is read to a few slots after the last tablet " + e + Wrong(c, g, 40));

            // the best groups are sold: a hole wider than a column
            for (int i = 0; i < 48; i++) g.Tabs["source"][i] = null;
            int left = g.Tabs["source"].Count(x => x != null);
            g.Tabs["source"][50] = g.Tabs["source"][50] ?? new FakeTabletGame.Item { Id = 777, Rarity = "Normal" };
            int now = g.Tabs["source"].Count(x => x != null);
            e = Try(Runner(c, g), true, true);
            Check(left > 0 && e == "" && Wrong(c, g, now) == "", "sold groups at the start hide nothing " + e + Wrong(c, g, now));

            // one lies far behind, where the app does not look, and in the way of a group
            foreach (int far in new[] { 72, 96, 120, 300 })
            {
                c = quad(); g = Game(c, 40, 2);
                g.Tabs["source"][far] = new FakeTabletGame.Item { Id = 778, Rarity = "Normal" };
                e = Try(Runner(c, g), false, true);
                Check(e == "" && g.OnCursor == null && g.Tabs["source"].Count(x => x != null) == 41, "a tablet far behind is not lost, slot " + far + " " + e);
                c = quad(); c.List.Gaps = TabletLayout.Scroll; g = Game(c, 40, 2);
                g.Tabs["source"][far] = new FakeTabletGame.Item { Id = 778, Rarity = "Normal" };
                e = Try(Runner(c, g), true, true);
                Check(e == "" && g.OnCursor == null && g.Tabs["source"].Count(x => x != null && x.Orb == null) == 41, "the same with scrolls " + e);
            }

            // only a few: nothing else is read or moved
            foreach (int limit in new[] { 1, 5, 10 }) foreach (int lose in new[] { 0, 7 })
            {
                c = quad(); c.StoneLimit = limit; g = Game(c, 200, 2); g.LoseClosing = lose;
                FakeTabletGame.Item[] was = g.Tabs["source"].ToArray();
                TabletRunner r = Runner(c, g); int most = 0;
                e = Try(r, true, true);
                most = Enumerable.Range(0, 576).Where(i => g.Tabs["source"][i] != was[i]).DefaultIfEmpty(0).Max();
                List<TabletItem> mine = Enumerable.Range(0, 576).Where(i => was[i] != null && was[i].Type == "Abyss" && was[i].Uses == 10).Take(limit).Select(i => Parsed(g.Tabs["source"][i])).ToList();
                bool order = Enumerable.Range(1, limit - 1).All(i => { TabletKind a = c.Plan.Kind(mine[i - 1]), b = c.Plan.Kind(mine[i]); return !b.Good || a.Good && a.Worth >= b.Worth; });
                Check(e == "" && r.Crafted == limit && order && most < limit * 2 && g.OnCursor == null && c.Filled.Count == 0 && g.Tabs["source"].Count(x => x != null) == 200 && g.Reads < limit * 40 + 40, "first " + limit + ": " + g.Reads + " reads, by price in their own slots " + e);
            }
            // the first ones count whether they are finished or not
            c = quad(); g = Game(c, 200, 2); e = Try(Runner(c, g), true, false);
            c.StoneLimit = 20; g.Reads = 0; c.Filled.Clear(); TabletRunner again = Runner(c, g);
            e += Try(again, true, true);
            Check(e == "" && again.Crafted == 0 && again.Groups.Sum(x => x.Count) == 20 && again.Note.StartsWith("The first 20") && g.Reads < 300, "first 20, all finished: " + g.Reads + " reads " + e);
            g.Reads = 0; again = Runner(c, g); e = Try(again, false, true);
            Check(e == "" && again.Groups.Sum(x => x.Count) == 20 && g.Reads < 60, "sort only the first 20: " + g.Reads + " reads " + e);
            // some of the sorted ones are taken out here and there, and new ones go into the first empty slots
            for (int seed = 0; seed < 30; seed++)
            {
                c = quad(); g = Game(c, 60, 2 + 2 * seed); c.List.Gaps = seed % 3 == 0 ? TabletLayout.One : seed % 3 == 1 ? TabletLayout.Auto : TabletLayout.Scroll;
                e = Try(Runner(c, g), true, true);
                var dice = new Random(seed); FakeTabletGame.Item[] tab = g.Tabs["source"];
                for (int i = 0; i < 576; i++) if (tab[i] != null && tab[i].Orb == null && dice.Next(10) < 6) tab[i] = null;
                int fresh = dice.Next(30);
                for (int i = 0; i < fresh; i++) tab[Array.IndexOf(tab, null)] = new FakeTabletGame.Item { Id = 800 + i, Rarity = "Normal" };
                int there = tab.Count(x => x != null && x.Orb == null);
                if (there == 0) continue;
                g.Reads = 0; c.StoneLimit = 0;
                TabletRunner r = Runner(c, g); string e2 = Try(r, true, true);
                if (e + e2 != "" || r.Groups.Sum(x => x.Count) != there || tab.Count(x => x != null && x.Orb == null) != there) Check(false, "sold and refilled, seed " + seed + ": " + e + e2 + " " + r.Groups.Sum(x => x.Count) + " of " + there);
            }
            Check(true, "tabs that were partly sold and refilled are read completely");

            c = quad(); c.StoneLimit = 5; g = Game(c, 0, 2);
            e = Try(Runner(c, g), true, true);
            Check(e.StartsWith("No tablet at the start") && g.Reads <= 4, "an empty tab stops at once: " + g.Reads + " " + e);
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

            TabletConfig c = Config(Abyss());
            Check(c.Next(u, mods) == Orbs.Wisdom && c.Next(n, mods) == TabletOrbs.Transmute, "unidentified: wisdom, normal: transmute");
            Check(c.Next(mg, mods) == TabletOrbs.Augment, "one modifier: augment, a good one can still come");
            Check(c.Next(ra, mods) == null && !c.Finished(ra, mods), "a partly used tablet is left alone");
            c.MinUses = 1; Check(c.Finished(ra, mods) && c.Plan.Kind(ra).Sure == 320, "with 1 use allowed it is sold for the highest price that fits");
            c = Config(Abyss());
            Func<string, string[], int, FakeTabletGame.Item> item = (rarity, texts, low) =>
            {
                var x = new FakeTabletGame.Item { Rarity = rarity, Type = c.List.Type };
                foreach (string t in texts) { TabletMod m = mods.Get(t); x.Mods.Add(m); x.Rolls.Add(low > 0 ? m.Lowest : m.Highest); }
                return x;
            };
            Func<string, string[], string> next = (rarity, texts) => c.Next(Parsed(item(rarity, texts, 0)), mods);
            Check(next("Magic", new[] { Exp, Champions }) == TabletOrbs.Regal && next("Magic", new[] { Exp, Shrine }) == Orbs.Alchemy, "a valuable modifier: regal, nothing: alchemy");
            Check(next("Rare", new[] { Exp, Champions, Shrine }) == Orbs.Exalted && next("Rare", new[] { Exp, Shrine, Gold }) == Orbs.Exalted, "after the regal: always an exalt");
            Check(c.Next(Parsed(item("Rare", new[] { Exp, Gold }, 1)), mods) == Orbs.Exalted && c.Next(Parsed(item("Rare", new[] { Exp, Shrine, Depths }, 1)), mods) == Orbs.Exalted, "also when nothing on it has a price");
            Check(c.Plan.Kind(Parsed(item("Rare", new[] { Exp, Champions, Shrine, Gold }, 0))).Sure == 100, "the magic price counts for the rare one too");
            Check(c.Plan.Kind(Parsed(item("Rare", new[] { Exp, Depths, Shrine, Gold }, 1))).Sure == 0, "a roll below the minimum does not count");
            c.List.Prices.Add(P(40, false, W(Champions, 0))); Plan(c);
            Check(c.Plan.Kind(Parsed(item("Rare", new[] { Exp, Champions, Shrine, Gold }, 1))).Sure == 40 && next("Magic", new[] { Exp, Champions }) == TabletOrbs.Regal, "a rare price of its own wins, and without stopping it still gets a regal");
            c.List.StopMagic = true; Plan(c);
            Check(next("Magic", new[] { Exp, Champions }) == null && next("Magic", new[] { Champions }) == TabletOrbs.Augment, "stopping allowed: it stays magic");
            c.List.Own[Champions + ">3"] = TabletPlan.Regal; Plan(c);
            Check(next("Magic", new[] { Exp, Champions }) == TabletOrbs.Regal && c.Plan.Rows.Any(r => r.Best == TabletPlan.Keep && r.Choice == TabletPlan.Regal), "but the player decides");
            c = Config(new TabletList { Type = "Abyss" });
            Check(next("Normal", new string[0]) == null && c.MissingSetup(true, true, mods).Contains("a good modifier"), "no prices: nothing is crafted");

            c = Config(Ritual());
            TabletPlan.Row again = c.Plan.Rows.First(r => r.Mods.Count == 1 && r.Mods[0].Mod == Again);
            Check(again.Worth[TabletPlan.Regal] > 160 && again.Choice == TabletPlan.Regal && c.Plan.Rows.Last().Mods.Count == 0 && c.Plan.Rows.Last().Choice == TabletPlan.Alchemy, "ritual: rerolls keep their price as a rare, nothing good gets alchemy");
            Check(P(1, true, W(Omens, 0), W(Again, 0)).Problem(mods).Length > 0 && P(1, false, W(Omens, 0), W(Again, 0)).Problem(mods) == "" && P(1, false, W(Omens, 0), W(Again, 0), W(Tribute, 0)).Problem(mods).Length > 0 && P(1, false, W(Shrine, 0), W(ShrineChance, 0)).Problem(mods).Length > 0, "a price for a tablet that can't exist is refused");
            c.ChaosPerDivine = 16; c.ExaltedPerDivine = 320;
            Check(c.InChaos(new TabletPrice { Price = 3, Coin = TabletConfig.Divine }) == 48 && c.InChaos(new TabletPrice { Price = 50, Coin = TabletConfig.Exalted }) == 2.5, "prices in different currencies can be compared");
            KindTests();
            // the order inside a group
            c = Config(new TabletList { Name = "Ritual", Type = "Ritual", Normal = P(3, false), Nothing = P(2, false), Prices = { P(50, false, W(Omens, 0)), P(20, false, W(Tribute, 25)) } });
            Func<string[], int[], long> good = (texts, at) =>
            {
                var x = new FakeTabletGame.Item { Rarity = "Rare", Type = "Ritual" };
                for (int i = 0; i < texts.Length; i++) { x.Mods.Add(mods.Get(texts[i])); x.Rolls.Add(at[i]); }
                return c.Plan.Quality(Parsed(x));
            };
            Check(good(new[] { Omens, Exp, Gold }, new[] { 60, 12, 25 }) > good(new[] { Omens, Tribute, Exp, Gold }, new[] { 35, 30, 18, 35 }), "a 60% omen tablet lies before a 35% one, whatever else is on it");
            Check(good(new[] { Omens, Tribute }, new[] { 60, 30 }) > good(new[] { Omens, Exp }, new[] { 60, 18 }) && good(new[] { Omens, Exp }, new[] { 60, 18 }) > good(new[] { Omens, Exp }, new[] { 60, 12 }), "with equal omen rolls the other modifiers decide, the listed ones first");
            Check(good(new[] { Tribute, Exp }, new[] { 24, 12 }) > good(new[] { Tribute, Exp }, new[] { 18, 18 }) && good(new[] { Exp }, new[] { 12 }) == good(new[] { Gold }, new[] { 35 }), "nothing good: only listed modifiers count");
            var rareOmens = new TabletOdds { Patch = "made up", Read = "2026-12-30" };
            foreach (TabletMod m in mods.All) rareOmens.Weights[m.Text] = m.Text == Shrine ? 10 : 100;
            Plan(c, rareOmens);
            Check(good(new[] { Omens, Shrine }, new[] { 60, 0 }) > good(new[] { Omens, Exp }, new[] { 60, 18 }), "a rare modifier counts more than a common one with a high roll");
            PlanTests();

            // where the groups go
            Func<int[], string, string> starts = (counts, gaps) => string.Join(",", TabletLayout.Starts(counts, 144, 12, gaps).Select(i => i.ToString()).ToArray());
            Check(starts(new[] { 1, 14, 0, 30 }, TabletLayout.Auto) == "0,12,36,36", "layout: a column for each group when there is room, got " + starts(new[] { 1, 14, 0, 30 }, TabletLayout.Auto));
            Check(starts(new[] { 1, 2, 5, 122 }, TabletLayout.Auto) == "0,2,5,11" && starts(new[] { 1, 2, 5, 30 }, TabletLayout.One) == "0,2,5,11", "layout: one empty slot when it is tight");
            Check(starts(new[] { 1, 2, 5, 135 }, TabletLayout.Auto) == "0,2,4,9" && starts(new[] { 4, 140 }, TabletLayout.Auto) == "0,4" && starts(new[] { 4, 4 }, TabletLayout.None) == "0,4", "layout: the cheapest groups lose their gap first");

            Check(string.Join(",", TabletLayout.Between(new[] { 1, 0, 3, 5 }, TabletLayout.Starts(new[] { 1, 0, 3, 5 }, 144, 12, TabletLayout.Scroll))) == "1,5" && TabletLayout.Between(new[] { 1, 2, 5 }, TabletLayout.Starts(new[] { 1, 2, 5 }, 144, 12, TabletLayout.Scroll, 1)).Count == 1, "layout: the gaps for the scrolls");

            // files from before 1.11
            var old = new TabletConfig { Version = 2, StoneLimit = 5 };
            old.Filters.Add(new TabletFilter { Type = "Abyss", Target = "a", Need = 2, Price = 50, Coin = TabletConfig.Chaos, PriceDate = "2026-12-29", League = "L", Wanted = { W(Champions, 3), W(Depths, 15) } });
            old.Filters.Add(new TabletFilter { Type = "Abyss", Target = "b", Need = 1, Price = 5, Wanted = { W(Champions, 0), W(Depths, 0) } });
            old.Filters.Add(new TabletFilter { Type = "Ritual", Target = "c", Need = 2, Price = 9, PriceFrom = TabletFilter.Sum, Wanted = { W(Omens, 0), W(Again, 0) } });
            old.Starts.Add(new TabletStart { Type = "Ritual", Coin = TabletConfig.Divine, Mods = { new StartMod { Mod = Again, Min = 2, Price = 10, PriceDate = "2026-12-30", League = "L" }, new StartMod { Mod = Tribute } } });
            old.Upgrade(mods); old.Upgrade(mods);
            Check(old.Lists.Count == 2 && old.Lists.First(l => l.Type == "Abyss").Prices.Count == 3 && old.Lists.First(l => l.Type == "Ritual").Prices.Count == 1 && old.StoneLimit == 5, "old prices become lists, guessed ones don't, and only once");
            Check(old.Lists.First(l => l.Type == "Ritual").Prices[0].Magic && old.Lists.First(l => l.Type == "Ritual").Prices[0].Coin == TabletConfig.Divine && old.Filters.Count == 3, "with their currency, and the old lists stay in the file");
            string text = ser.Serialize(old); TabletConfig back = ser.Deserialize<TabletConfig>(text); back.Upgrade(mods);
            Check(ser.Serialize(back) == text, "saving and loading changes nothing");
            back.Version = 3; foreach (TabletList x in back.Lists) x.Marks.Clear();
            back.Upgrade(mods);
            TabletList ab2 = back.Lists.First(x => x.Type == "Abyss");
            Check(ser.Serialize(back) == text && ab2.LevelOf(Champions) == TabletMark.Top && ab2.LevelOf(Depths) == TabletMark.Top && ab2.Marks.First(m => m.Mod == Depths).High == 15 && back.Lists.First(x => x.Type == "Ritual").LevelOf(Again) == TabletMark.Top, "a list of version 1.24 gets its marks from its prices");

            // the link to the trade site
            Check(mods.All.All(m => m.Trade != null && m.Trade.Count > 0 && !string.IsNullOrEmpty(m.Short)), "every modifier has its number on the trade site and a short name");
            var tf = new[] { W(Omens, 60), W("Rerolling Favours at Ritual Altars in Map costs (30-20)% reduced Tribute", 25) };
            string link = TradeSite.Link("Test (PL1)", TradeSite.Tablets("Ritual", tf, mods, 10, "rare")), id = link.Substring(link.LastIndexOf('/') + 1), json;
            id = id.Replace('-', '+').Replace('_', '/'); while (id.Length % 4 > 0) id += "=";
            using (var zip = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(id)), System.IO.Compression.CompressionMode.Decompress)) json = new StreamReader(zip).ReadToEnd();
            Console.WriteLine("      " + link); Console.WriteLine("      " + json);
            Check(link.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Test%20%28PL1%29/H4sI") || link.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Test%20(PL1)/H4sI"), "the link has the league and the packed search");
            Check(json.Contains("\"type\":\"Ritual Tablet\"") && json.Contains("pseudo_number_of_uses_remaining\",\"value\":{\"min\":10}") && json.Contains("stat_4219853180\",\"value\":{\"min\":60}") && json.Contains("stat_2282052746\",\"value\":{\"max\":-25}"), "it asks for the type, the uses and both modifiers with their rolls");

            // one price, one column
            {
                TabletList flat = Abyss(); foreach (TabletPrice p in flat.Prices) { p.Price = 30; p.Coin = TabletConfig.Chaos; }
                c = Config(flat); FakeTabletGame g = Game(c, 100, 3); TabletRunner r = Runner(c, g);
                string end = Try(r, true, true), bad = Wrong(c, g, 100);
                List<TabletGroup> same = r.Groups.Where(x => x.Count > 0 && x.Priced).OrderBy(x => x.Start).ToList();
                Check(end == "" && bad == "" && same.Count > 1 && Enumerable.Range(1, same.Count - 1).All(i => same[i].Start == same[i - 1].Start + same[i - 1].Count), "the same price shares a column: " + same.Count + " combinations in one piece, " + string.Join(" ", same.Select(x => x.Start + "+" + x.Count).ToArray()) + " " + end + bad);
            }

            for (int seed = 0; seed < 40; seed++)
            {
                c = Config(Abyss()); c.List.Gaps = new[] { TabletLayout.Auto, TabletLayout.One, TabletLayout.None, TabletLayout.Auto }[seed % 4];
                int count = new[] { 130, 60, 144, 140, 143 }[seed % 5];
                FakeTabletGame g = Game(c, count, seed); g.StaleHover = seed % 2 == 1;
                if (seed >= 20) g.LoseEvery = 5 + seed % 7;
                TabletRunner r = Runner(c, g);
                string end = Try(r, true, true), bad = Wrong(c, g, count);
                if (end != "" || bad != "") Check(false, "seed " + seed + ": " + end + " " + bad);
                if (r.Groups.Sum(x => x.Count) != count || r.Groups.Sum(x => x.Made) != r.Crafted || r.Groups.Where(x => x.Count > 0).Any(x => g.Tabs["source"][x.Start] == null)) Check(false, "seed " + seed + ": the groups are wrong");
                if (seed % 10 == 0) Console.WriteLine("      seed " + seed + ": " + r.Totals() + ", " + g.NowMs / 1000 + " simulated s");
                // the second run has nothing left to do
                int clicks = g.Clicks; r = Runner(c, g); end = Try(r, true, true);
                if (end != "" || r.Crafted != 0 || g.Clicks > clicks + 4) Check(false, "seed " + seed + ": the second run did something, " + end + " " + (g.Clicks - clicks) + " clicks");
            }
            Check(fails == 0, "40 full runs: no good tablet rerolled, others untouched, all in order in one tab, also when it is full");

            for (int lose = 3; lose < 60; lose++)
            {
                c = Config(Abyss()); c.List.Gaps = lose % 2 == 0 ? TabletLayout.Auto : TabletLayout.One;
                int count = 90 + lose % 3 * 27;
                FakeTabletGame g = Game(c, count, lose); g.LoseClosing = lose;
                var lines = new List<string>();
                TabletRunner r = Runner(c, g, lines.Add);
                string end = Try(r, true, true), bad = Wrong(c, g, count, end == "");
                if (end != "" && !end.StartsWith("Some tablets did not move") || bad != "") Check(false, "moving, every " + lose + ". click lost: " + end + " " + bad);
                if (lose > 30 && end != "") Check(false, "moving gave up with every " + lose + ". click lost");
            }
            Check(fails == 0, "a lost click while moving never leaves a tablet on the cursor");
            foreach (int ms in new[] { 200, 100000000 })
            {
                c = Config(Abyss());
                FakeTabletGame g = Game(c, 100, 5); g.MoveMs = ms;
                TabletRunner r = Runner(c, g);
                string end = Try(r, true, true), bad = Wrong(c, g, 100, false);
                Check(bad == "" && (ms == 200 ? end == "" : end.StartsWith("Some tablets did not move")), "the game needs " + ms + " ms between two clicks: " + end + bad);
            }

            // the other way: through the inventory, with scrolls between the groups
            int before = fails;
            Func<FakeTabletGame, int> scrollsIn = g => g.Tabs["source"].Count(x => x != null && x.Orb != null);
            for (int seed = 0; seed < 60; seed++)
            {
                int count = new[] { 130, 60, 144, 140, 143 }[seed % 5];
                c = Config(Abyss()); c.List.Gaps = TabletLayout.Scroll;
                FakeTabletGame g = Game(c, count, seed); g.StaleHover = seed % 2 == 1;
                if (seed >= 20) g.LoseMovesEvery = 7 + seed;
                if (seed >= 40) g.LoseClosing = 2 + seed % 9;
                if (seed % 7 == 3) for (int i = 5; i < 60; i++) if (g.Inv.Count(x => x == null) > 6 && g.Inv[i] == null) g.Inv[i] = new FakeTabletGame.Item { Id = 95000 + i, Rarity = "Rare" };
                int things = g.Inv.Count(x => x != null);
                var lines = new List<string>();
                TabletRunner r = Runner(c, g, lines.Add);
                long t0 = 0; Action<string> on = r.OnProgress; r.OnProgress = p => { if (t0 == 0 && p.StartsWith("Looking")) t0 = g.NowMs; on(p); };
                string end = Try(r, true, true), bad = end == "" ? Wrong(c, g, count, true, things) : g.Tabs["source"].Concat(g.Inv).Concat(new[] { g.OnCursor }).Count(x => x != null && x.Orb == null && x.Id < 90000) == count ? "" : "tablets lost";
                int want = Math.Min(144 - count, r.Stacks - 1);
                if (end == "" && r.Note == "" && scrollsIn(g) != want) bad += " " + scrollsIn(g) + " scrolls, not " + want;
                if (end != "" && (seed < 40 || !end.StartsWith("Some tablets did not move") && !end.Contains("cursor may hold")) || bad != "" && !end.Contains("cursor may hold")) { Check(false, "scrolls, seed " + seed + ": " + end + " " + bad); foreach (string line in lines.Skip(lines.Count - 6)) Console.WriteLine("        " + line); }
                if (seed < 5) Console.WriteLine("      scrolls, " + count + " tablets: " + (g.NowMs - t0) / 1000 + " simulated s to sort");
                if (seed < 5)
                {
                    TabletConfig c2 = Config(Abyss()); c2.List.Gaps = TabletLayout.One;
                    FakeTabletGame g2 = Game(c2, count, seed); g2.StaleHover = seed % 2 == 1;
                    TabletRunner r2 = Runner(c2, g2); long t2 = 0; Action<string> on2 = r2.OnProgress; r2.OnProgress = p => { if (t2 == 0 && p.StartsWith("Moving")) t2 = g2.NowMs; on2(p); };
                    Try(r2, true, true); Console.WriteLine("      with the cursor: " + (g2.NowMs - t2) / 1000 + " simulated s");
                }
                if (seed % 6 != 0 || end != "" || seed >= 40) continue;
                // sorted again, once with scrolls and once with the cursor
                g.LoseMovesEvery = 0;
                end = Try(Runner(c, g), true, true); bad = Wrong(c, g, count, true, things);
                if (end != "" || bad != "" || scrollsIn(g) != want) Check(false, "scrolls again, seed " + seed + ": " + end + " " + bad);
                c.List.Gaps = TabletLayout.One;
                end = Try(Runner(c, g), true, true); bad = Wrong(c, g, count, true, things);
                if (end != "" || bad != "" || scrollsIn(g) != 0) Check(false, "from scrolls to empty slots, seed " + seed + ": " + end + " " + bad);
            }
            Check(fails == before, "60 runs with scrolls: all in order, one scroll in each gap, nothing left in the inventory");
            c = Config(Abyss()); c.List.Gaps = TabletLayout.Scroll;
            FakeTabletGame w = Game(c, 100, 2); w.WholeStack = true;
            TabletRunner wr = Runner(c, w);
            string wEnd = Try(wr, true, true), wBad = Wrong(c, w, 100);
            Check(wEnd == "" && wBad == "" && wr.Note.Contains("cursor") && scrollsIn(w) == 0, "Shift+click puts the whole stack down: sorted with the cursor instead. " + wEnd + wBad);
            c = Config(Abyss()); c.List.Gaps = TabletLayout.Scroll;
            w = Game(c, 100, 4); w.Bank[Orbs.Wisdom].Count = 60; w.Inv[1] = new FakeTabletGame.Item { Orb = Orbs.Wisdom, Count = 5 };
            wEnd = Try(wr = Runner(c, w), true, true); wBad = Wrong(c, w, 100);
            Check(wEnd == "" && wBad == "", "scrolls of the player stay in the inventory: " + wEnd + wBad + " " + wr.Note);
            c = Config(Abyss()); c.List.Gaps = TabletLayout.Scroll;
            w = Game(c, 100, 4); Try(Runner(c, w), true, false); w.Bank.Remove(Orbs.Wisdom);
            wEnd = Try(wr = Runner(c, w), false, true); wBad = w.Tabs["source"].Count(x => x != null) == 100 && w.Inv.Count(x => x != null) == 13 ? "" : "tablets lost";
            Check(wEnd == "" && wBad == "" && wr.Note.Contains("0 of"), "without scrolls the groups have no gap: " + wEnd + wBad + " " + wr.Note);
            int stops = 0, onTheWay = 0;
            for (int stop = 200; stop < 1500; stop += 7)
            {
                c = Config(Abyss()); c.List.Gaps = TabletLayout.Scroll;
                FakeTabletGame g = Game(c, 90, 6); g.StopAtClick = stop;
                TabletRunner r = Runner(c, g);
                if (Try(r, true, true) == "") break;
                int mine = g.Inv.Count(x => x != null && x.Orb == null && x.Id < 90000);
                stops++; if (mine > 0) onTheWay++;
                if (g.Shift || mine > 0 && r.InInventory == 0) Check(false, "scrolls, stopped at " + stop + ": " + mine + " tablets in the inventory, said " + r.InInventory);
                g.StopAtClick = int.MaxValue; g.HeldOrb = null; g.Closing = false; g.Open = "source";
                // the player puts everything back
                FakeTabletGame.Item[] s = g.Tabs["source"];
                if (g.OnCursor != null) { if (g.OnCursor.Orb == null) s[Array.IndexOf(s, null)] = g.OnCursor; g.OnCursor = null; }
                for (int i = 0; i < 60; i++) if (g.Inv[i] != null && (g.Inv[i].Orb == Orbs.Wisdom || g.Inv[i].Orb == null && g.Inv[i].Id < 90000)) { if (g.Inv[i].Orb == null) s[Array.IndexOf(s, null)] = g.Inv[i]; g.Inv[i] = null; }
                string end = Try(Runner(c, g), true, true), bad = Wrong(c, g, 90);
                if (end != "" || bad != "") Check(false, "scrolls, restart after click " + stop + ": " + end + " " + bad);
            }
            Check(fails == before, "a sort with scrolls can be stopped and started again: " + stops + " stops, " + onTheWay + " with tablets in the inventory");

            // stopped anywhere, then started again
            for (int stop = 20; stop < 700; stop += 23)
            {
                c = Config(Abyss());
                FakeTabletGame g = Game(c, 60, stop); g.StopAtClick = stop;
                Try(Runner(c, g), true, true);
                if (g.Shift) Check(false, "Shift still down after a stop");
                g.StopAtClick = int.MaxValue; g.HeldOrb = null; g.Closing = false;
                // the player puts the tablet on the cursor back
                if (g.OnCursor != null) { g.Tabs["source"][Array.IndexOf(g.Tabs["source"], null)] = g.OnCursor; g.OnCursor = null; }
                g.Open = "source";
                string end = Try(Runner(c, g), true, true), bad = Wrong(c, g, 60);
                if (end != "" || bad != "") Check(false, "restart after click " + stop + ": " + end + " " + bad);
            }
            Check(fails == 0, "a run stopped at any point can be started again");

            // sorting alone uses no currency, crafting alone moves nothing
            c = Config(Abyss()); FakeTabletGame s1 = Game(c, 80, 11);
            TabletRunner only = Runner(c, s1);
            Check(Try(only, false, true) == "" && only.Used == 0 && s1.Tabs["source"].Count(x => x != null) == 80 && s1.OnCursor == null, "sort only: no currency, " + only.Totals());
            s1 = Game(c, 80, 12); only = new TabletRunner(c, mods, s1, delegate { });
            Check(Try(only, true, false) == "" && Wrong(c, s1, 80, false) == "" && only.Groups.Sum(x => x.Count) == 80, "craft only: nothing moves, " + only.Totals());

            RollTests();

            // small batches: the limit counts tablets with work left, so a second run takes the next ones
            c = Config(Abyss()); c.StoneLimit = 5;
            FakeTabletGame h = Game(c, 40, 3);
            for (int i = 0; i < 2; i++)
            {
                TabletRunner r = Runner(c, h);
                string e = Try(r, true, true);
                Check(e == "" && r.Crafted == (i == 0 ? 5 : 0) && r.Left == 0, "the limit holds, and finished ones count too: " + r.Totals());
            }
            c.StoneLimit = 0;
            Check(Try(Runner(c, h), true, true) == "" && Wrong(c, h, 40) == "", "and a run for all sorts it " + Wrong(c, h, 40));
            ReadTests();

            c = Config(Abyss()); h = Game(c, 60, 4); h.Bank[TabletOrbs.Augment].Count = 7;
            string msg = Try(Runner(c, h), true, true);
            Check(msg == "Out of currency: Orb of Augmentation." && !h.Shift && h.Tabs["source"].Count(x => x != null) == 60, "stops when a currency runs out: " + msg);
            c = Config(Abyss()); h = Game(c, 60, 4); h.MaxPerAffix = 1;
            msg = Try(Runner(c, h), true, true);
            Check(msg.Contains("atlas passives"), "explains missing atlas passives: " + msg);
            foreach (int jam in new[] { 1, 2, 5, 13, 14, 40, 90 })
            {
                c = Config(Abyss()); h = Game(c, 60, 4); h.JamAt = jam;
                msg = Try(Runner(c, h), true, true);
                Check(msg == "" && Wrong(c, h, 60) == "", "currency that does nothing is picked up again, click " + jam + ": " + msg + Wrong(c, h, 60));
            }
            // an unidentified tablet whose text does not say so
            c = Config(Abyss()); h = Game(c, 60, 4); foreach (FakeTabletGame.Item x in h.Tabs["source"].Where(x => x != null && x.Unid)) x.Silent = true;
            msg = Try(Runner(c, h), true, true);
            Check(msg == "" && Wrong(c, h, 60) == "" && h.Tabs["source"].Count(x => x != null && x.Unid && x.Type == "Abyss" && x.Uses == 10) == 0, "no modifiers in the text: identified first " + msg + Wrong(c, h, 60));
            c = Config(Abyss()); h = Game(c, 60, 4); h.Jammed = h.Tabs["source"].First(x => x != null && x.Unid && x.Type == "Abyss" && x.Uses == 10);
            msg = Try(Runner(c, h), true, true);
            Check(msg == "" && h.Jammed.Unid && h.OnCursor == null && h.Tabs["source"].Count(x => x != null) == 60 && h.Tabs["source"].Count(x => x != null && x.Uses == 10 && x.Type == "Abyss" && c.Next(Parsed(x), mods) != null) == 1, "one that can't be identified doesn't hold up the others " + msg);
            c = Config(Abyss()); h = Game(c, 60, 4); h.Tabs["source"][61] = new FakeTabletGame.Item { Orb = "Exalted Orb", Count = 1 };
            msg = Try(Runner(c, h), true, true);
            Check(msg.Contains("not a tablet") && h.Order.Count == 0, "stops before any craft when something else is in the tab: " + msg);

            Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            return fails;
        }
    }
}
