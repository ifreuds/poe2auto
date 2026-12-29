// Console test for the waystone crafter, run against a simulated stash. Not part of AutoCraft.exe.
// Build: csc /target:exe /main:AutoCraft.WaystoneTest /out:WaystoneTest.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TabletForm.cs TestWaystone.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    // A small stash: tabs, an inventory and a cursor that can hold an orb or an item.
    public class FakeGame : IGame
    {
        public class Item
        {
            public string Orb; public int Count;
            public int Tier = 15; public string Rarity = "Rare"; public bool Unid, Corr; public int Mods = 4, Id, Bonus = 15, Eff;
            public string Text()
            {
                if (Orb != null) return "Item Class: Stackable Currency\r\nRarity: Currency\r\n" + Orb + "\r\n--------\r\nStack Size: " + Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "/5,000\r\n";
                string t = "Item Class: Waystones\r\nRarity: " + Rarity + "\r\n" + (Unid ? "" : "Stone " + Id + "\r\n") + "Waystone (Tier " + Tier + ")\r\n--------\r\n";
                if (Unid) return t + "Item Level: 82\r\n--------\r\nUnidentified\r\n";
                t += "Monster Effectiveness: +" + Eff + "% (augmented)\r\nWaystone Drop Chance: +" + Mods * Bonus + "% (augmented)\r\n--------\r\n";
                for (int i = 0; i < Mods; i++) t += "{ " + (i % 2 == 0 ? "Prefix" : "Suffix") + " Modifier \"M" + i + "\" (Tier: 1) }\r\n" + (Id + i) + "% thing " + i + "\r\n";
                return t + (Corr ? "--------\r\nCorrupted\r\n" : "");
            }
        }

        public readonly WaystoneConfig Cfg;
        public readonly Dictionary<string, Item[]> Tabs = new Dictionary<string, Item[]>();
        public readonly Item[] Inv = new Item[60];
        public readonly Dictionary<string, Item> Bank = new Dictionary<string, Item>();
        public string Open = "source";
        public string HeldOrb; public bool Shift;
        public readonly List<string> Order = new List<string>();
        public int FullAfter = int.MaxValue, StaleReads, InvReads, LastSlot, StopAtClick = int.MaxValue, Clicks;
        public bool StaleHover;
        public int LoseEvery, LoseMovesEvery, SameStoneMs, Uses, Moves, Lost; // clicks that the game ignores
        Item lastUsed; long lastUse = -9999;
        public Item OnCursor; public bool Closing; public int MoveMs; // Closing: item clicks are allowed
        readonly Random rng = new Random(7);
        Point hover; long now;

        public FakeGame(WaystoneConfig c)
        {
            Cfg = c;
            Tabs["source"] = new Item[c.GridSize * c.GridSize];
            foreach (string t in c.Targets.Keys) Tabs[t] = new Item[576];
        }

        Item At(Point p, out Item[] box, out int idx)
        {
            for (int i = 0; i < 60; i++) if (Cfg.InvSlot(i) == p) { box = Inv; idx = i; return Inv[i]; }
            if (Open == "currency")
            {
                box = null; idx = -1;
                foreach (var k in Cfg.OrbSlots) if (k.Value.P == p) return Bank.ContainsKey(k.Key) ? Bank[k.Key] : null;
                return null;
            }
            box = Tabs[Open];
            for (int i = 0; i < Cfg.GridSize * Cfg.GridSize; i++) if (Cfg.GridSlot(i) == p) { idx = i; return box[i]; }
            idx = -1; return null;
        }

        public long NowMs { get { return now; } }
        public void Pause(int ms) { now += ms; }

        public int SourceReads;

        public void HoldShift(bool down) { if (Shift && !down) HeldOrb = null; Shift = down; }

        public string Read(Point p, ReadMode mode)
        {
            now += 100;
            for (int s = 0; s < 60; s++) if (Cfg.InvSlot(s) == p) InvReads++;
            if (Open == "source") for (int s = 0; s < Cfg.GridSize * Cfg.GridSize; s++) if (Cfg.GridSlot(s) == p) SourceReads++;
            if (Open == "source") for (int s = 0; s < Cfg.GridSize * Cfg.GridSize; s++) if (Cfg.GridSlot(s) == p) LastSlot = Math.Max(LastSlot, s);
            Item[] b; int i;
            Item it;
            if (StaleHover && p != hover) { it = At(hover, out b, out i); hover = p; if (it != null) { StaleReads++; return it.Text(); } }
            hover = p;
            it = At(p, out b, out i);
            return it == null ? null : it.Text();
        }

        public void Click(Point p, ClickKind k)
        {
            now += 90;
            if (++Clicks > StopAtClick) throw new StopRun("F9", false);
            hover = p;
            // without Shift, a click on a tab would lose the orb
            if (k == ClickKind.Left && !Shift && (p == Cfg.Source.Tab.P || p == Cfg.Currency.Tab.P)) HeldOrb = null;
            if (p == Cfg.Source.Folder.P && Cfg.Source.Folder.Set) return;
            if (p == Cfg.Source.Tab.P) { Open = "source"; return; }
            if (p == Cfg.Currency.Tab.P) { Open = "currency"; return; }
            foreach (var t in Cfg.Targets) if (t.Value.Tab.P == p) { Open = t.Key; return; }
            Item[] box; int idx;
            Item it = At(p, out box, out idx);
            if (k == ClickKind.Right && it == null) throw new Exception("right click on an empty slot");
            if ((k == ClickKind.Ctrl || k == ClickKind.CtrlShift) && HeldOrb != null) throw new Exception("moved an item with " + HeldOrb + " on the cursor");
            if (k == ClickKind.Right) { if (box == Inv || it.Orb == null) throw new Exception("right click on something of the player"); if (HeldOrb != null) throw new Exception("picked up " + it.Orb + " with " + HeldOrb + " still on the cursor"); HeldOrb = it.Orb; return; }
            if (k == ClickKind.Left)
            {
                if (HeldOrb == null)
                {
                    // moving an item: pick up, put down or swap, only when sorting is done
                    if (!Closing || Open != "source" || box == Inv) throw new Exception("left click with empty cursor would pick up the item");
                    if (LoseMovesEvery > 0 && ++Moves % LoseMovesEvery == 0 || now - lastUse < MoveMs) { Lost++; return; }
                    lastUse = now;
                    box[idx] = OnCursor; OnCursor = it;
                    return;
                }
                if (it == null) throw new Exception("clicked an empty slot");
                bool lossy = LoseEvery > 0 || SameStoneMs > 0;
                bool lost = LoseEvery > 0 && ++Uses % LoseEvery == 0 || it == lastUsed && now - lastUse < SameStoneMs;
                lastUsed = it; lastUse = now;
                if (lost) { Lost++; return; }
                if (lossy && !Accepts(HeldOrb, it)) return; // the game refuses it and keeps the orb
                Use(HeldOrb, it);
                if (Order.Count == 0 || Order[Order.Count - 1] != HeldOrb) Order.Add(HeldOrb);
                bool empty = --Bank[HeldOrb].Count == 0;
                if (empty) Bank.Remove(HeldOrb);
                if (empty || !Shift) HeldOrb = null;
                return;
            }
            if (it == null) return;
            if (LoseMovesEvery > 0 && ++Moves % LoseMovesEvery == 0) { Lost++; return; }
            if (box == Inv)
            {
                if (it.Orb != null) throw new Exception("deposited currency");
                int f = Array.IndexOf(Tabs[Open], null);
                if (f < 0 || f >= FullAfter) return;
                Tabs[Open][f] = it; Inv[idx] = null; return;
            }
            int slot = Array.IndexOf(Inv, null);
            if (slot < 0) return;
            if (Open == "currency") throw new Exception("moved currency into the inventory");
            Inv[slot] = it; box[idx] = null;
        }

        static bool Accepts(string orb, Item it)
        {
            if (it.Corr) return false;
            return orb == Orbs.Wisdom ? it.Unid : orb == Orbs.Alchemy ? it.Rarity != "Rare" : orb == Orbs.Exalted ? it.Rarity == "Rare" && it.Mods < 6 : true;
        }

        void Use(string orb, Item it)
        {
            if (it.Corr) throw new Exception("used " + orb + " on a corrupted stone");
            if (orb == Orbs.Wisdom) { if (!it.Unid) throw new Exception("wisdom on identified"); it.Unid = false; }
            else if (orb == Orbs.Alchemy) { if (it.Rarity == "Rare") throw new Exception("alchemy on rare"); it.Rarity = "Rare"; it.Mods = 4; }
            else if (orb == Orbs.Exalted) { if (it.Rarity != "Rare") throw new Exception("exalt on " + it.Rarity); if (it.Mods >= 6) throw new Exception("exalt on full"); it.Mods++; }
            else
            {
                if (it.Unid || it.Mods < 6) throw new Exception("corrupted an unfinished stone");
                it.Corr = true;
                switch (rng.Next(4)) { case 0: break; case 1: it.Tier += rng.Next(2) * 2 - 1; it.Id += 1000; break; case 2: it.Id += 1000; break; default: it.Mods += rng.Next(5); break; }
            }
        }
    }

    public static class WaystoneTest
    {
        static int fails;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }

        const string Unid = "Item Class: Waystones\r\nRarity: Rare\r\nWaystone (Tier 15)\r\n--------\r\nItem Level: 82\r\n--------\r\nUnidentified\r\n--------\r\nCan be used in a Map Device, allowing you to enter a Map. Waystones can only be used once.\r\n";
        const string Corrupt = "Item Class: Waystones\r\nRarity: Rare\r\nCruel Frontier\r\nWaystone (Tier 15)\r\n--------\r\nMonster Level: 79\r\nRevives Available: 0 (augmented)\r\nItem Rarity: +14% (augmented)\r\nPack Size: +29% (augmented)\r\nMonster Rarity: +18% (augmented)\r\nMonster Effectiveness: +13% (augmented)\r\nWaystone Drop Chance: +85% (augmented)\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Prefix Modifier \"Destructive\" (Tier: 1) }\r\nMonsters have 222(200-240)% increased Critical Hit Chance\r\nMonsters have +24(21-25)% Critical Damage Bonus\r\n{ Prefix Modifier \"Venomous\" (Tier: 1) }\r\nMonsters have 27(27-33)% chance to Poison on Hit\r\n{ Prefix Modifier \"Precise\" (Tier: 1) }\r\nMonsters have 39(30-40)% increased Accuracy Rating\r\n{ Prefix Modifier \"Puncturing\" (Tier: 1) }\r\nMonsters have 15(15-20)% chance to inflict Bleeding on Hit\r\n{ Suffix Modifier \"of Enduring\" (Tier: 1) }\r\nMonsters are Armoured\r\n{ Suffix Modifier \"of Evasion\" (Tier: 1) }\r\nMonsters are Evasive\r\n{ Suffix Modifier \"of the Prism\" (Tier: 1) }\r\n+33(30-34)% Monster Elemental Resistances\r\n--------\r\nCan be used in a Map Device, allowing you to enter a Map. Waystones can only be used once.\r\n--------\r\nCorrupted\r\n";

        static WaystoneConfig Config(int size)
        {
            var c = new WaystoneConfig { GridSize = size };
            c.Rules = new List<SortRule>
            {
                new SortRule { Target = "T16 sell", Tier = 16, MinDrop = 140, MinEffectiveness = 40 },
                new SortRule { Target = "T16", Tier = 16 },
                new SortRule { Target = "T14", Tier = 14 },
                new SortRule { Target = "T15 bossing", Tier = 15, MinDrop = 140 },
                new SortRule { Target = "T15 juiced", Tier = 15, MinEffectiveness = 40 },
                new SortRule { Target = "T15 8-mod", Tier = 15, MinMods = 8 },
                new SortRule { Target = "T15 corrupt", Tier = 15 }
            };
            c.Source.Folder = new Pt(750, 128); c.Source.Tab = new Pt(73, 145);
            c.Currency.Tab = new Pt(750, 104);
            int y = 0;
            foreach (string o in Orbs.All) c.OrbSlots[o] = new Pt(700, 500 + 60 * y++);
            foreach (SortRule r in c.Rules) c.Targets[r.Target] = new TabRef { Tab = new Pt(1000, 100 + 20 * y++) };
            return c;
        }

        static FakeGame Game(WaystoneConfig c, int stones, int orbsEach)
        {
            var g = new FakeGame(c);
            for (int i = 0; i < stones; i++) g.Tabs["source"][i] = new FakeGame.Item { Id = i, Unid = i % 5 != 4, Rarity = i % 5 == 4 ? "Normal" : "Rare", Mods = i % 5 == 4 ? 0 : 4, Eff = i % 11 == 0 ? 45 : 0, Bonus = 14 + i % 4 };
            foreach (string o in Orbs.All) g.Bank[o] = new FakeGame.Item { Orb = o, Count = orbsEach };
            // things of the player that must never move
            for (int i = 0; i < 12; i++) g.Inv[i * 4] = new FakeGame.Item { Id = 90000 + i, Corr = true };
            g.Inv[1] = new FakeGame.Item { Orb = "Greater Exalted Orb", Count = 3 };
            g.Inv[2] = new FakeGame.Item { Orb = Orbs.Vaal, Count = 5 };
            return g;
        }

        static string Try(WaystoneRunner r, bool craft, bool sort)
        {
            try { r.Run(craft, sort); return ""; } catch (StopRun s) { return s.Message; }
        }

        public static int Main()
        {
            WaystoneItem u = WaystoneItem.Parse(Unid), k = WaystoneItem.Parse(Corrupt);
            Check(u.IsWaystone && u.Unidentified && u.Rarity == "Rare" && u.Tier == 15 && u.ModCount == 0, "reads the unidentified stone");
            Check(k.Corrupted && k.ModCount == 7 && k.Drop == 85 && k.Effectiveness == 13 && k.ItemRarity == 14 && k.PackSize == 29 && k.MonsterRarity == 18, "reads the corrupted 7-mod stone");
            Check(k.ModLines.Count == 8, "two-line modifier counts once");
            var c = Config(24);
            Check(CraftRules.CanUse(Orbs.Wisdom, u, c) && !CraftRules.CanUse(Orbs.Alchemy, u, c) && !Orbs.All.Any(o => CraftRules.CanUse(o, k, c)), "unidentified takes wisdom only first, corrupted takes nothing");
            var six = new WaystoneItem { IsWaystone = true, Rarity = "Rare", Tier = 15, ModCount = 6, Effectiveness = 45 };
            Check(CraftRules.CanUse(Orbs.Vaal, six, c) && !CraftRules.CanUse(Orbs.Exalted, six, c) && !CraftRules.Finished(six, c), "good stones are still corrupted by default");
            c.SkipVaalAtEffectiveness = 40;
            Check(!CraftRules.CanUse(Orbs.Vaal, six, c) && CraftRules.Finished(six, c), "the skip option works when turned on");
            c.SkipVaalAtEffectiveness = 0;
            Check(c.Route(k).Target == "T15 corrupt", "7-mod T15 goes to T15 corrupt");
            k.ModCount = 8; Check(c.Route(k).Target == "T15 8-mod", "8-mod T15 goes to T15 8-mod");
            k.Drop = 140; Check(c.Route(k).Target == "T15 bossing", "140% drop goes to T15 bossing");
            k.Tier = 16; Check(c.Route(k).Target == "T16 sell", "good T16 goes to T16 sell");
            k.Drop = 100; Check(c.Route(k).Target == "T16", "other T16 goes to T16");
            Check(!new SortRule { Target = "x", Avoid = "chance to Poison on Hit" }.Matches(k), "a rule can avoid a modifier");
            Check(!new SortRule { Target = "x", MinDrop = 90, MinMods = 9, NeedAll = true }.Matches(k), "need-all requires every limit");
            Check(StackItem.Parse("Item Class: Stackable Currency\nRarity: Currency\nExalted Orb\n--------\nStack Size: 1,357/5,000").Count == 1357, "reads a stack of 1,357");
            Check(c.GridSlot(0) == new Point(31, 175) && c.GridSlot(1).X == 31 && c.GridSlot(575) == new Point(634, 778), "grid runs down columns");

            c.ChangeGridSize(12);
            Check(c.GridSlot(0) == new Point(44, 188) && c.GridSlot(143) == new Point(621, 765), "normal tab grid fills the same area: " + c.GridSlot(0) + c.GridSlot(143));
            c.ChangeGridSize(24);
            Check(Math.Abs(c.GridFirst.X - 31) <= 1 && Math.Abs(c.GridLast.Y - 778) <= 1, "switching back to quad restores the grid");

            // full quad tab, from start to finish, with stale hover answers
            foreach (bool stale in new[] { false, true })
            {
                c = Config(24);
                FakeGame g = Game(c, 576, 2000); g.StaleHover = stale;
                string own = string.Join("|", g.Inv.Select(x => x != null ? x.Text() : "").ToArray());
                var r = new WaystoneRunner(c, g, delegate { });
                string end = Try(r, true, true);
                Check(end == "", "full tab finishes" + (stale ? ", stale hover" : "") + " " + end);
                Check(r.Crafted == 576 && r.Sorted == 576 && r.Outcomes.Values.Sum() == 576, "all 576 crafted and sorted: " + r.Totals());
                Check(g.Tabs["source"].All(x => x == null), "source tab is empty");
                bool right = true;
                foreach (string t in c.Targets.Keys) foreach (FakeGame.Item x in g.Tabs[t]) if (x != null && (!x.Corr || c.Route(WaystoneItem.Parse(x.Text())).Target != t)) right = false;
                Check(right && c.Targets.Keys.Sum(t => g.Tabs[t].Count(x => x != null)) == 576, "every stone is in the right tab");
                Check(own == string.Join("|", g.Inv.Select(x => x != null ? x.Text() : "").ToArray()), "the player's own inventory is untouched");
                Check(g.HeldOrb == null && !g.Shift, "cursor is empty and Shift is up at the end");
                Check(string.Join(",", g.Order.ToArray()) == "Scroll of Wisdom,Orb of Alchemy,Exalted Orb,Vaal Orb", "one full pass per currency, in order");
                if (!stale) Console.WriteLine("      simulated clicks: " + g.Clicks);
            }

            // the game loses clicks: every stone must still end up complete and in the right tab
            foreach (int lose in new[] { 0, 7, 13, 50 })
            {
                c = Config(24);
                FakeGame g = Game(c, 300, 2000); g.LoseEvery = lose; g.LoseMovesEvery = lose; g.SameStoneMs = lose == 0 ? 280 : 0; g.StaleHover = lose == 13;
                string own = string.Join("|", g.Inv.Select(x => x != null ? x.Text() : "").ToArray());
                var r = new WaystoneRunner(c, g, delegate { });
                string end = Try(r, true, true);
                bool right = true;
                foreach (string t in c.Targets.Keys) foreach (FakeGame.Item x in g.Tabs[t]) if (x != null && (!x.Corr || c.Route(WaystoneItem.Parse(x.Text())).Target != t)) right = false;
                // two lost moves in a row can leave a finished stone behind, but never in a wrong tab
                int stay = g.Tabs["source"].Count(x => x != null && x.Corr);
                Check(end == "" && right && stay <= 1 && c.Targets.Keys.Sum(t => g.Tabs[t].Count(x => x != null)) + stay == 300 && r.Crafted == 300 && r.Outcomes.Values.Sum() == 300
                    && own == string.Join("|", g.Inv.Select(x => x != null ? x.Text() : "").ToArray()), "lost clicks are repaired (" + g.Lost + " lost, " + stay + " stone(s) left behind): " + r.Totals() + end);
            }

            c = Config(12); FakeGame h = Game(c, 144, 2000); h.Bank[Orbs.Exalted].Count = 41;
            string m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m == "Out of currency: Exalted Orb." && !h.Tabs["source"].Any(x => x.Corr) && !h.Bank.ContainsKey(Orbs.Exalted), "stops between two exalts on one stone, before any Vaal: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.Bank[Orbs.Vaal].Count = 40;
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m == "Out of currency: Vaal Orb." && !h.Shift && h.Tabs["source"].Count(x => x.Corr) == 40, "stops when a currency runs out: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.Tabs["source"][17] = null;
            var so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, true);
            Check(m == "" && so.Crafted == 17 && so.Sorted == 17, "the first empty slot ends the stones: " + so.Totals() + m);
            h.SourceReads = 0; so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, true);
            Check(m.StartsWith("No stone in the first slot") && h.SourceReads < 12, "an empty start stops at once instead of reading the whole tab: " + m);
            c = Config(12); h = Game(c, 144, 2000); h.Tabs["source"][17] = null; c.SkipGaps = true;
            so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, true);
            Check(m == "" && so.Crafted == 143, "the option reads past a gap: " + so.Totals() + m);

            c = Config(24); h = Game(c, 7, 2000); so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, true);
            Check(m == "" && so.Sorted == 7 && h.LastSlot == 7, "with 7 stones, slot 8 is the last one read: " + so.Totals() + m);

            // 5 full columns and 7 stones in the sixth, and the count is not given
            c = Config(24); h = Game(c, 127, 2000); var lines = new List<string>();
            so = new WaystoneRunner(c, h, lines.Add);
            m = Try(so, true, true);
            Check(m == "" && so.Crafted == 127 && so.Sorted == 127, "finds a partly filled tab: " + so.Totals() + m);
            Check(lines.Any(l => l.Contains("127 stone(s) found") && l.Contains("column 6, row 7")) && !lines.Any(l => l.Contains("between stones")), "reports the last stone, and no gaps after it");

            // stones without a rule stay, and close up at the start of the tab
            foreach (int mode in new[] { 0, 1, 2, 3, 4, 5 })
            {
                c = Config(24); h = Game(c, 300, 2000); lines.Clear();
                c.Rules = c.Rules.Where(x => x.Target != "T15 corrupt").ToList();
                c.CloseGaps = mode != 1;
                if (mode == 2) h.MoveMs = 200;      // the game needs longer between two clicks
                if (mode == 3) h.MoveMs = 100000000;   // moving does not work at all
                if (mode == 5) h.StaleHover = true;
                FakeGame g = h; int lose = mode == 4 ? 9 : 0;
                Action<string> watch = l => { lines.Add(l); };
                so = new WaystoneRunner(c, h, watch);
                so.OnProgress = p => { if (p.StartsWith("Closing")) { g.Closing = true; g.LoseMovesEvery = lose; } };
                so.OnSortUntil = v => c.SortUntil = v;
                m = Try(so, true, true);
                FakeGame.Item[] tab = h.Tabs["source"];
                int stay = tab.Count(x => x != null), last = Array.FindLastIndex(tab, x => x != null);
                bool tidy = last == stay - 1;
                Check(m == "" && h.OnCursor == null && stay == so.Left && stay > 50 && tidy == (mode == 0 || mode == 2 || mode == 5) && (mode != 3 || lines.Any(l => l.Contains("could not be closed"))),
                    "closing gaps, case " + mode + ": " + stay + " stones stay, last one in slot " + (last + 1) + " " + m);
                if (mode == 0)
                {
                    h.Closing = false; so = new WaystoneRunner(c, h, delegate { });
                    m = Try(so, true, true);
                    Check(m == "" && so.Left == stay, "the next run reads all " + stay + " and has no gaps to close " + m);
                }
            }

            // whichever click gets lost while closing gaps, no stone may stay on the cursor
            var bad = new List<int>();
            for (int n = 4; n < 60; n++)
            {
                c = Config(12); h = Game(c, 60, 2000);
                c.Rules = c.Rules.Where(x => x.Target != "T15 corrupt").ToList();
                FakeGame g = h; int lose = n;
                so = new WaystoneRunner(c, h, delegate { });
                so.OnProgress = p => { if (p.StartsWith("Closing")) { g.Closing = true; g.LoseMovesEvery = lose; } };
                m = Try(so, true, true);
                if (m != "" || h.OnCursor != null || h.Tabs["source"].Count(x => x != null) != so.Left) bad.Add(n);
            }
            Check(bad.Count == 0, "a lost click never leaves a stone on the cursor " + string.Join(",", bad));

            // stop halfway through crafting and through sorting, then only press start again
            foreach (int stop in new[] { 100, 300, 500, 530, 560, 600, 650, 700, 750 })
            {
                c = Config(24); h = Game(c, 127, 2000); h.StopAtClick = stop;
                so = new WaystoneRunner(c, h, delegate { });
                so.OnSortUntil = v => c.SortUntil = v;
                Try(so, true, true);
                int moved = c.Targets.Keys.Sum(t => h.Tabs[t].Count(x => x != null));
                int carried = h.Inv.Count(x => x != null && x.Orb == null) - 12;
                h.StopAtClick = int.MaxValue; h.HeldOrb = null;
                so = new WaystoneRunner(c, h, delegate { });
                so.OnSortUntil = v => c.SortUntil = v;
                m = Try(so, true, true);
                int inTabs = c.Targets.Keys.Sum(t => h.Tabs[t].Count(x => x != null));
                Check(h.Tabs["source"].All(x => x == null) && inTabs + carried == 127 && (m == "" || (m.StartsWith("No stone") && inTabs == moved)),
                    "stopped after " + stop + " clicks (" + moved + " sorted, " + carried + " in the inventory), a restart finishes the rest " + m);
            }

            // stones left only at the far end of the tab
            c = Config(24); h = Game(c, 576, 2000);
            for (int i = 0; i < 500; i++) h.Tabs["source"][i] = null;
            c.SkipGaps = true;
            so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, true);
            Check(m == "" && so.Crafted == 76, "finds stones after many empty columns: " + so.Totals() + m);

            c = Config(12); h = Game(c, 144, 2000); c.StoneLimit = 3;
            so = new WaystoneRunner(c, h, delegate { });
            m = Try(so, true, false);
            Check(m == "" && so.Crafted == 3 && h.Tabs["source"].Count(x => x.Corr) == 3, "a 3-stone test touches 3 stones: " + so.Totals() + m);
            Check(h.InvReads == 0, "crafting never looks at the inventory");
            Check(h.LastSlot == 2, "the limit ends the reading: last slot read is " + (h.LastSlot + 1));
            so = new WaystoneRunner(c, h, delegate { }); so.OnSortUntil = v => c.SortUntil = v;
            m = Try(so, false, true);
            Check(m == "" && so.Sorted == 3, "sort only then moves those 3: " + so.Totals() + m);
            c.StoneLimit = 0; so = new WaystoneRunner(c, h, delegate { }); so.OnSortUntil = v => c.SortUntil = v;
            m = Try(so, true, true);
            Check(m == "" && so.Sorted == 141, "a full run then does the rest: " + so.Totals() + m);

            // the limit counts stones of any kind, in every mode
            foreach (bool craft in new[] { true, false })
            {
                c = Config(24); h = Game(c, 30, 2000); c.StoneLimit = 7;
                foreach (FakeGame.Item x in h.Tabs["source"]) if (x != null) { x.Unid = false; x.Rarity = "Rare"; x.Mods = 6; x.Corr = craft; }
                m = Try(new WaystoneRunner(c, h, delegate { }), craft, true);
                Check(m == "" && h.LastSlot == 6, (craft ? "craft with corrupted stones" : "sort only with uncrafted stones") + " also ends at the limit " + m);
            }

            c = Config(12); h = Game(c, 144, 2000); for (int i = 0; i < 60; i++) h.Inv[i] = new FakeGame.Item { Id = 90000 + i, Corr = true };
            m = Try(new WaystoneRunner(c, h, delegate { }), true, false);
            Check(m == "" && h.Tabs["source"].All(x => x.Corr), "crafting works with a full inventory " + m);
            m = Try(new WaystoneRunner(c, h, delegate { }), false, true);
            Check(m == "No free inventory slot to move stones." && h.Tabs["source"].All(x => x != null), "sorting with a full inventory stops: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.FullAfter = 10;
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m.Contains("probably full"), "stops when a target tab is full: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.Tabs["source"][3].Tier = 14; h.Tabs["source"][3].Unid = false;
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m.Contains("is tier 14, not 15"), "stops on a wrong tier: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.Bank[Orbs.Vaal].Orb = "Chaos Orb";
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m.Contains("holds Chaos Orb") && h.HeldOrb == null, "stops on a wrong currency slot before crafting: " + m);

            c = Config(12); h = Game(c, 144, 2000); h.StopAtClick = 200;
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m == "F9" && h.Clicks == 201 && h.HeldOrb == null && !h.Shift, "a stop in the middle of a pass ends the run at once and releases Shift");
            h.StopAtClick = int.MaxValue; h.HeldOrb = null;
            m = Try(new WaystoneRunner(c, h, delegate { }), true, true);
            Check(m == "", "a stopped run can be started again " + m);

            c = Config(12); c.Targets.Remove("T14");
            m = Try(new WaystoneRunner(c, new FakeGame(c), delegate { }), true, true);
            Check(m == "Set these first: tab \"T14\"", "lists missing setup: " + m);

            var ser = new JavaScriptSerializer();
            WaystoneConfig back = ser.Deserialize<WaystoneConfig>(ser.Serialize(Config(24)));
            Check(back.Rules.Count == 7 && back.OrbSlots.Count == 4 && back.Targets["T16"].Tab.Set && back.Source.Folder.X == 750, "settings survive saving and loading");

            Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
            return fails;
        }
    }
}
