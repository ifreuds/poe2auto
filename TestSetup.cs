// Console test for the shared settings and the rule check. Not part of AutoCraft.exe.
// Build: csc /target:exe /main:AutoCraft.SetupTest /out:SetupTest.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs Setup.cs TestSetup.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class SetupTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }
        static readonly Rectangle Hd = new Rectangle(0, 0, 1920, 1080), Qhd = new Rectangle(1920, 0, 2560, 1440), Wide = new Rectangle(0, 0, 3440, 1440);

        class Stash : IGame
        {
            public readonly Dictionary<Point, string> Slots = new Dictionary<Point, string>();
            public readonly List<ClickKind> Clicks = new List<ClickKind>();
            long now;
            public string Read(Point p, ReadMode m) { string t; return Slots.TryGetValue(p, out t) ? t : null; }
            public void Click(Point p, ClickKind k) { Clicks.Add(k); }
            public void HoldShift(bool d) { }
            public void Pause(int ms) { now += ms; }
            public long NowMs { get { return now; } }
        }

        static string Stack(string name, int n) { return "Item Class: Stackable Currency\r\nRarity: Currency\r\n" + name + "\r\n--------\r\nStack Size: " + n + "/40\r\n"; }

        static SortRule R(string tab, int tier, Action<SortRule> more = null) { var r = new SortRule { Target = tab, Tier = tier }; if (more != null) more(r); return r; }

        public static int Main()
        {
            // positions
            Check(Layout.Currency.Select(c => c.Name).Distinct().Count() == Layout.Currency.Length, "every currency is listed once");
            Check(Orbs.All.Concat(TabletOrbs.Passes).All(x => Layout.Find(x) != null), "every currency the crafters use has a pre-set slot");
            Check(Layout.Currency.All(x => Layout.Currency.All(y => x == y || Math.Abs(x.X - y.X) > 50 || Math.Abs(x.Y - y.Y) > 50)), "no two slots overlap");
            Check(Layout.CurrencyPoint("Exalted Orb", Hd, false).P == new Point(63, 382), "1080p: as in the screenshot");
            Check(Layout.CurrencyPoint(Layout.Item.Name, Hd, false).P == new Point(333, 446) && Layout.CurrencyPoint(Layout.Item.Name, Hd, true).P == new Point(333, 481), "the slot for the item in the middle of the tab");
            Check(ChaosOrbs.All.All(x => Layout.Find(x) != null), "every Chaos Orb has a pre-set slot");
            Check(Layout.CurrencyPoint("Exalted Orb", Hd, true).P == new Point(63, 417), "a currency tab inside a folder sits lower");
            Check(Layout.CurrencyPoint("Exalted Orb", Qhd, false).P == new Point(1920 + 84, 509), "1440p on a second screen");
            Check(Layout.BagLast(Wide).P == new Point(3440 - 57, 1103), "the bag stays at the right edge on a wide screen");
            Pt a, b;
            Layout.StashGrid(24, Hd, true, out a, out b);
            Check(a.P == new Point(31, 175) && b.P == new Point(634, 778), "quad tab inside a folder");
            Layout.StashGrid(24, Hd, false, out a, out b);
            Check(a.P == new Point(31, 140) && b.P == new Point(634, 743), "quad tab without a folder sits higher");

            // sharing
            var s = new AppSettings();
            s.Currency.Tab = new Pt(750, 104);
            s.Slots["Vaal Orb"] = new Pt(5, 6);
            var w = new WaystoneConfig(); var t = new TabletConfig { GridManual = true, GridFirst = new Pt(1, 2), GridLast = new Pt(3, 4) };
            s.Apply(w, Orbs.All, Hd); s.Apply(t, TabletOrbs.Passes, Hd);
            Check(w.Currency.Tab.X == 750 && t.Currency.Tab.X == 750 && w.OrbSlots.Count == 4 && t.OrbSlots.Count == 6, "both crafters get the currency tab");
            Check(w.OrbSlots["Vaal Orb"].X == 5 && w.OrbSlots["Exalted Orb"].X == 63, "a slot set by hand wins, the rest is pre-set");
            Check(w.GridFirst.Y == 140 && t.GridFirst.X == 1, "the stash grid is calculated unless it was set by hand");

            // taking over old settings
            var o = new WaystoneConfig { TabWaitMs = 700 };
            o.Currency.Tab = new Pt(750, 104);
            o.OrbSlots["Exalted Orb"] = new Pt(66, 380); o.OrbSlots["Vaal Orb"] = new Pt(900, 900);
            AppSettings m = AppSettings.TakeOver(new[] { o }, Hd);
            Check(m.Currency.Tab.X == 750 && m.TabWaitMs == 700 && !m.ByHand("Exalted Orb") && m.ByHand("Vaal Orb") && !m.BagFirst.Set && !o.GridManual, "old settings: near = pre-set, far away = set by hand");
            o.GridFirst = new Pt(50, 300); AppSettings.TakeOver(new[] { o }, Hd);
            Check(o.GridManual, "old settings: a stash grid set by hand is kept");
            var ser = new JavaScriptSerializer();
            AppSettings back = ser.Deserialize<AppSettings>(ser.Serialize(m));
            Check(back.ByHand("Vaal Orb") && back.Currency.Tab.X == 750, "settings survive saving and loading");
            WaystoneConfig oldFile = ser.Deserialize<WaystoneConfig>("{\"Rules\":[{\"Enabled\":true,\"Target\":\"T16\",\"Tier\":16,\"Corrupted\":\"Any\",\"Avoid\":\"\"}]}");
            Check(oldFile.Rules[0].Must.Count == 0 && oldFile.Rules[0].Never.Count == 0, "rules from the old window still load");

            // slot check
            var g = new Stash();
            foreach (CurrencySlot c in Layout.Currency) g.Slots[new Point(c.X, c.Y)] = Stack(c.Name, 7);
            g.Slots[new Point(5, 6)] = Stack("Chaos Orb", 3);
            g.Slots.Remove(new Point(300, 315));
            List<SlotCheck.Answer> res = SlotCheck.Run(s, Hd, g, x => { });
            Check(res.Count(x => x.Ok) == Layout.Currency.Length - 2, "slot check: finds the right slots");
            Check(res.Single(x => x.Name == "Vaal Orb").Found == "Chaos Orb" && res.Single(x => x.Name == "Mirror of Kalandra").Found == null, "slot check: names a wrong slot and an empty one");
            Check(g.Clicks.Count == 1 && g.Clicks[0] == ClickKind.Left, "slot check: only opens the tab, uses nothing");

            // picked modifiers
            WaystoneItem it = WaystoneItem.Parse("Item Class: Waystones\r\nRarity: Rare\r\nX\r\nWaystone (Tier 15)\r\n--------\r\n{ Prefix Modifier \"Infernal\" (Tier: 1) — Damage }\r\nMonsters deal 17(15-19)% of Damage as Extra Fire\r\n{ Suffix Modifier \"of Smothering\" (Tier: 1) }\r\nPlayers have 38% less Recovery Rate\r\n--------\r\nCorrupted\r\n");
            Check(it.ModNames.SequenceEqual(new[] { "Infernal", "of Smothering" }) && it.ModCount == 2, "reads modifier names");
            Check(R("a", 15, r => r.Must.Add("Infernal")).Matches(it) && !R("a", 15, r => r.Must.Add("Profane")).Matches(it), "must have");
            Check(!R("a", 15, r => r.Never.Add("of Smothering")).Matches(it), "never");
            Check(R("a", 0, r => { r.Must.Add("Infernal"); r.Must.Add("Profane"); }).Matches(it) && !R("a", 0, r => { r.Must.Add("Infernal"); r.Must.Add("Profane"); r.MustAll = true; }).Matches(it), "any one or all of them");

            // rule order, compared with every combination of a small set of rules and stones
            var rules = new List<SortRule>();
            foreach (int tier in new[] { 0, 15 }) foreach (int drop in new[] { 0, 100, 140 }) foreach (int eff in new[] { 0, 40 }) foreach (bool all in new[] { false, true })
                foreach (string must in new[] { "", "A", "A,B" }) foreach (bool mustAll in new[] { false, true }) foreach (string never in new[] { "", "C" }) foreach (string corr in new[] { "Any", "Yes" })
                    rules.Add(new SortRule { Target = "t", Tier = tier, MinDrop = drop, MinEffectiveness = eff, NeedAll = all, MustAll = mustAll, Corrupted = corr, Must = must.Split(',').Where(x => x != "").ToList(), Never = never.Split(',').Where(x => x != "").ToList() });
            var stones = new List<WaystoneItem>();
            foreach (int tier in new[] { 14, 15 }) foreach (int drop in new[] { 50, 100, 140 }) foreach (int eff in new[] { 0, 40 }) foreach (string mods in new[] { "", "A", "B", "A,B", "A,C", "A,B,C", "B,C", "C" }) foreach (bool corr in new[] { false, true })
                stones.Add(new WaystoneItem { Tier = tier, Drop = drop, Effectiveness = eff, Corrupted = corr, ModNames = mods.Split(',').ToList() });
            var fits = rules.Select(r => stones.Select(x => r.Matches(x)).ToArray()).ToList();
            int wrong = 0, missed = 0, found = 0;
            for (int i = 0; i < rules.Count; i++) for (int j = 0; j < rules.Count; j++)
            {
                bool really = true;
                for (int k = 0; k < stones.Count && really; k++) really = !fits[j][k] || fits[i][k];
                bool says = rules[i].Covers(rules[j]);
                if (says && !really) wrong++;
                if (says) found++; else if (really) missed++;
            }
            Check(wrong == 0, "rule order: never warns without a reason (" + found + " warnings, " + missed + " missed of " + rules.Count * rules.Count + " pairs)");
            Check(R("T16", 16).Covers(R("T16 sell", 16, r => r.MinDrop = 140)) && !R("T16 sell", 16, r => r.MinDrop = 140).Covers(R("T16", 16)), "rule order: T16 above T16 sell gets a warning");

            // files next to the exe
            var modsFile = ser.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText("waystone-mods.json"));
            Check(modsFile.Count == 32 && modsFile.Select(x => x["Name"]).Distinct().Count() == 32, "waystone modifier list loads");
            Check(modsFile.All(x => ((string)x["Group"]).Length > 0), "every waystone modifier has a group");
            var withLeague = new AppSettings { League = "My League (PL1)" }; var tablets = new TabletConfig();
            withLeague.Apply(tablets, TabletOrbs.Passes, new Rectangle(0, 0, 1920, 1080));
            Check(tablets.League == "My League (PL1)", "every crafter gets the shared league");
            List<SortRule> start = WaystoneConfig.DefaultRules();
            Check(start.Count == 3 && new[] { 14, 15, 16 }.All(n => start.Count(r => r.Matches(new WaystoneItem { Tier = n, Corrupted = true })) == 1), "a new start has one rule each for T14, T15 and T16");
            var icons = ser.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText("icons.json"));
            Check(Layout.Currency.All(c => icons.ContainsKey(c.Name)) && icons.Values.All(l => l.Count > 0 && l.All(x => x.StartsWith("https://"))), "every currency has an icon link");

            // keys
            var keys = new Dictionary<string, string>(); KeyAction swapped;
            Func<string, string> now = id => KeyAction.KeyOf(keys, id).ToString();
            Func<string, HotKey> hot = HotKey.Parse;
            Check(now("price") == "F10" && now("start") == "F8" && now("stop") == "F9" && now("item") == "F7" && now("save") == "F6", "keys: the pre-set ones stay F6 to F10");
            Check(new[] { "F1", "Ctrl+D", "Ctrl+Alt+Shift+Num 5", "Shift+Page Up", "Alt+1" }.All(x => hot(x).ToString() == x) && hot("") == null && hot("Win+D") == null && hot("Ctrl+") == null, "keys: written and read again");
            Check(hot("Ctrl+Shift+D").Mods == 6 && hot("Alt+D").Mods == 1 && hot("F10").Vk == 0x79, "keys: numbers for Windows");
            Check(new[] { "D", "Shift+D", "5", "Num 5", "Ctrl+C", "Ctrl+Shift+C", "Ctrl+Alt+C", "Ctrl+V", "Alt+F4", "F12" }.All(x => hot(x).Problem() != null), "keys: refuses keys that are needed elsewhere");
            Check(new[] { "F5", "Ctrl+D", "Alt+D", "Insert", "Ctrl+Shift+V" }.All(x => hot(x).Problem() == null), "keys: takes the others");
            Check(KeyAction.Choose(keys, "price", hot("Ctrl+D"), out swapped) == null && swapped == null && now("price") == "Ctrl+D" && keys.Count == 1, "keys: a free key");
            Check(KeyAction.Choose(keys, "price", hot("F8"), out swapped) == null && swapped.Id == "start" && now("price") == "F8" && now("start") == "Ctrl+D", "keys: a used key is swapped");
            Check(KeyAction.Choose(keys, "price", hot("Ctrl+F9"), out swapped) != null && KeyAction.Choose(keys, "stop", hot("Ctrl+F8"), out swapped) != null && now("price") == "F8" && now("stop") == "F9", "keys: nothing shares a key with stop");
            Check(KeyAction.Choose(keys, "stop", hot("F8"), out swapped) == null && now("stop") == "F8" && now("price") == "F9", "keys: stop can be swapped too");
            Check(ser.Deserialize<AppSettings>(ser.Serialize(new AppSettings { Keys = keys })).Keys["stop"] == "F8" && ser.Deserialize<AppSettings>("{}").Keys.Count == 0, "keys: saved, and old settings have the pre-set ones");
            keys["save"] = "nonsense"; keys["item"] = "D";
            Check(now("save") == "F6" && now("item") == "F7", "keys: a broken key in the file is the pre-set one");
            Check(RealGame.HasTiers("Rarity: Rare\r\n{ Prefix Modifier") && !RealGame.HasTiers("Rarity: Rare\r\n+10 to Life") && RealGame.HasTiers("Rarity: Currency\r\nChaos Orb"), "one item: knows a copy without tiers");

            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }
    }
}
