// Console test for jewellery rolling: runs the whole loop against a simulated currency tab. Not part of AutoCraft.exe.
// Build: see .github/workflows/build.yml.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class JewelTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }

        static readonly Point TabAt = new Point(750, 104), OrbAt = new Point(63, 450), ItemAt = new Point(333, 446);
        static JewelMods mods;

        class Rolled { public JewelMod Mod; public int Tier; public int Seed; }

        // The middle slot, one stack of orbs and a game that needs a moment to show a result.
        class Game : IGame
        {
            public string Kind = "Ring", Rarity = "Rare", Orb = ChaosOrbs.Normal, Extra = "";
            public int Level = 82, Orbs = 1000, Clicks, Applied, Lag = 40, LoseEvery, SameEvery, StopAtClick;
            public List<Rolled> Mods = new List<Rolled>();
            public Func<int, Rolled> Next;    // what a click brings
            public bool TabOpen, Held, Shift, Taken, OrbFirst, Dead;
            public Random Rng = new Random(5);
            long now, readyAt;
            string shown;

            public long NowMs { get { return now; } }
            public void Pause(int ms) { now += Math.Max(1, ms); }
            public void HoldShift(bool d) { Shift = d; if (!d) Held = false; }

            static string Line(string range, int seed)
            {
                // "(31-33)" -> "32(31-33)", as the game prints it
                return Regex.Replace(range, "\\(([\\d.]+)-([\\d.]+)\\)", m => (seed % 2 == 0 ? m.Groups[1].Value : m.Groups[2].Value) + m.Value);
            }

            public string Text()
            {
                var b = new StringBuilder("Item Class: " + Kind + "s\r\nRarity: " + Rarity + "\r\nDusk Loop\r\nSapphire " + Kind + "\r\n--------\r\nRequires: Level 60\r\n--------\r\nItem Level: " + Level + "\r\n--------\r\n");
                b.Append("{ Implicit Modifier — Elemental, Cold, Resistance }\r\n+25(20-30)% to Cold Resistance (implicit)\r\n--------\r\n");
                foreach (Rolled r in Mods)
                    b.Append("{ " + (r.Mod.IsPrefix() ? "Prefix" : "Suffix") + " Modifier \"" + r.Mod.Tiers[r.Tier - 1].Name + "\" (Tier: " + r.Tier + ") — Tag }\r\n" + Line(r.Mod.Tiers[r.Tier - 1].Text, r.Seed).Replace(" / ", "\r\n") + "\r\n");
                return b + Extra;
            }

            public string Read(Point p, ReadMode m)
            {
                now += 30;
                if (!TabOpen) return null;
                if (p == OrbAt) return Orbs > 0 ? "Item Class: Stackable Currency\r\nRarity: Currency\r\n" + Orb + "\r\n--------\r\nStack Size: " + Orbs.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "/5,000\r\n" : null;
                if (p != ItemAt || Taken) return null;
                if (OrbFirst) { OrbFirst = false; return Read(OrbAt, m); }
                if (shown == null || now >= readyAt) shown = Text();
                return shown;
            }

            public void Click(Point p, ClickKind k)
            {
                now += 60;
                if (p == TabAt) { TabOpen = true; return; }
                if (p == OrbAt && k == ClickKind.Right) { Held = Orbs > 0; return; }
                if (p != ItemAt || k != ClickKind.Left) throw new Exception("unexpected click at " + p);
                if (!Held) { Taken = true; return; }
                if (!Shift) throw new Exception("clicked without Shift");
                Clicks++;
                if (StopAtClick == Clicks) throw new StopRun("Stopped by you.", false);
                if (Dead || LoseEvery > 0 && Clicks % LoseEvery == 0) return;
                shown = Text(); readyAt = now + Lag;
                Applied++; Orbs--;
                if (Orbs == 0) Held = false;
                if (SameEvery > 0 && Applied % SameEvery == 0) return; // same modifier, same value
                string before = Text();
                do
                {
                    Rolled add = Next == null ? null : Next(Applied);
                    Mods.RemoveAt(Rng.Next(Mods.Count));
                    Mods.Add(add ?? Any());
                } while (Text() == before);
            }

            Rolled Any()
            {
                List<JewelMod> can = mods.For(Kind).Where(m => m.IsPrefix() && Mods.All(r => r.Mod != m)).ToList(); // prefixes only: tests ask for suffixes
                JewelMod x = can[Rng.Next(can.Count)];
                return new Rolled { Mod = x, Tier = Rng.Next(x.Tiers.Count) + 1, Seed = Rng.Next(100) };
            }

            public Game Fill() { while (Mods.Count < 4) Mods.Add(Any()); return this; }
        }

        class Out { public JewelRunner X; public string End; public bool Error; public List<string> Log = new List<string>(); }

        static Out Play(Game g, JewelConfig c)
        {
            var o = new Out();
            o.X = new JewelRunner(c, mods, g, o.Log.Add, new TabRef { Tab = new Pt(TabAt.X, TabAt.Y) }, OrbAt, ItemAt, 300);
            try { o.X.Run(); } catch (StopRun s) { o.End = s.Message; o.Error = s.IsError; }
            if (g.Shift) Check(false, "Shift is let go at the end");
            if (g.Taken) Check(false, "the item is never picked up");
            return o;
        }

        static JewelMod M(string kind, string text, string affix = "suffix") { JewelMod m = mods.Get(kind, affix + ": " + text); if (m == null) throw new Exception("no modifier " + text); return m; }

        static JewelConfig Want(string kind, string text, int tier, int limit = 0)
        {
            var c = new JewelConfig { Kind = kind, Limit = limit };
            c.Now().Add(new JewelWanted { Mod = M(kind, text).Id(), MaxTier = tier, Worth = 5 });
            return c;
        }

        const string Cold = "+#% to Cold Resistance", Mana = "#% increased Mana Regeneration Rate", Light = "#% increased Mana Regeneration Rate / #% increased Light Radius";

        public static int Main()
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            mods = new JewelMods(ser.Deserialize<List<JewelMod>>(File.ReadAllText("jewel-mods.json", Encoding.UTF8)));

            // the list
            Check(JewelMods.Kinds.All(k => mods.For(k).Any(m => m.IsPrefix()) && mods.For(k).Any(m => !m.IsPrefix())), "every kind has prefixes and suffixes");
            Check(mods.All.Select(m => m.Kind + m.Id()).Distinct().Count() == mods.All.Count, "no modifier is listed twice");
            Check(mods.All.All(m => m.Tiers.Zip(m.Tiers.Skip(1), (a, b) => a.Level > b.Level).All(x => x)), "T1 is the best tier everywhere");
            int wrong = 0, all = 0;
            foreach (JewelMod m in mods.All) for (int t = 1; t <= m.Tiers.Count; t++) for (int s = 0; s < 2; s++)
            {
                var g0 = new Game { Kind = m.Kind }; g0.Mods.Add(new Rolled { Mod = m, Tier = t, Seed = s });
                JewelItem it = JewelItem.Parse(g0.Text(), mods);
                all++;
                if (it.Mods.Count != 1 || it.Mods[0].Mod != m || it.Mods[0].Tier != t || it.Kind != m.Kind || it.Base != "Sapphire " + m.Kind || it.Level != 82) wrong++;
            }
            Check(wrong == 0, "every tier of every modifier is read back from an item (" + all + " items)");

            // a normal run
            JewelMod cold = M("Ring", Cold);
            var g = new Game { Next = n => n == 7 ? new Rolled { Mod = cold, Tier = 5 } : n == 20 ? new Rolled { Mod = cold, Tier = 2 } : null }.Fill();
            Out o = Play(g, Want("Ring", Cold, 2));
            Check(o.End == null && o.X.Result == "hit" && o.X.Spent == 20 && g.Applied == 20 && o.X.Hit.Tier == 2, "stops on the wanted tier at once, a worse tier does not count");
            Check(g.Mods.Any(m => m.Mod == cold && m.Tier == 2), "the hit is still on the item");
            g = new Game { Next = n => n == 7 ? new Rolled { Mod = cold, Tier = 5 } : null }.Fill();
            Check(Play(g, Want("Ring", Cold, 0)).X.Spent == 7, "any tier stops at the first one");
            g = new Game { Lag = 900, Next = n => n == 5 ? new Rolled { Mod = cold, Tier = 1 } : null }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "hit" && g.Clicks == 5 && g.Applied == 5, "a slow game gets no second click");
            g = new Game { Lag = 1230, Next = n => n == 5 ? new Rolled { Mod = cold, Tier = 1 } : null }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "hit" && g.Clicks == 5 && o.X.Spent == 5, "a very slow answer is seen before the next click");
            g = new Game { OrbFirst = true, Next = n => n == 2 ? new Rolled { Mod = cold, Tier = 1 } : null }.Fill();
            Check(Play(g, Want("Ring", Cold, 1)).X.Spent == 2, "a late answer for the orb slot is not taken for the item");

            // two modifiers that start with the same line
            g = new Game { Next = n => n == 3 ? new Rolled { Mod = M("Ring", Light), Tier = 1 } : n == 9 ? new Rolled { Mod = M("Ring", Mana), Tier = 3 } : null }.Fill();
            Check(Play(g, Want("Ring", Mana, 0)).X.Spent == 9, "mana regeneration with light radius is another modifier");
            // same text as prefix and as suffix
            const string rarity = "#% increased Rarity of Items found";
            g = new Game { Next = n => n == 3 ? new Rolled { Mod = M("Ring", rarity, "prefix"), Tier = 1 } : n == 6 ? new Rolled { Mod = M("Ring", rarity), Tier = 1 } : new Rolled { Mod = M("Ring", "+# to maximum Mana", "prefix"), Tier = n % 12 + 1, Seed = n } }.Fill();
            g.Mods.RemoveAll(m => m.Mod.Text == rarity); g.Fill();
            Check(Play(g, Want("Ring", rarity, 0)).X.Spent == 6, "rarity as prefix and as suffix are kept apart");

            // the ends
            g = new Game { Orbs = 12 }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "out" && o.X.Spent == 12 && g.Clicks == 12 && o.End.StartsWith("Out of currency"), "out of orbs: reports it, and never clicks without an orb");
            g = new Game { Orbs = 0 }.Fill();
            Check(Play(g, Want("Ring", Cold, 1)).X.Result == "out" && g.Clicks == 0, "no orbs at the start");
            g = new Game().Fill();
            o = Play(g, Want("Ring", Cold, 1, 25));
            Check(o.X.Result == "limit" && o.X.Spent == 25 && !o.Error, "stops at the limit");
            g = new Game { StopAtClick = 6 }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "stopped" && o.X.Spent == 5 && !o.Error, "F9: keeps what was used so far");

            // nothing changes
            g = new Game { SameEvery = 4 }.Fill();
            o = Play(g, Want("Ring", Cold, 1, 40));
            Check(o.X.Result == "limit" && o.X.Spent == 40 && g.Applied == 40 && o.X.SameRolls == 10, "exactly the same roll once: counted, and it goes on");
            g = new Game { SameEvery = 1 }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "error" && g.Clicks == 3 && o.X.Spent == 3, "3 times in a row the same: stops");
            g = new Game { LoseEvery = 5 }.Fill();
            o = Play(g, Want("Ring", Cold, 1, 40));
            Check(o.X.Result == "limit" && o.X.Spent == 40 && g.Applied == 40, "lost clicks are repeated and not counted");
            g = new Game { Dead = true }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "error" && g.Clicks == 3 && o.X.Spent == 0, "3 clicks without any effect: stops");
            g = new Game { Orbs = 1, SameEvery = 1 }.Fill();
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "out" && g.Clicks == 1 && o.X.Spent == 1, "the last orb gives the same roll: no click after it");

            // items that cannot be rolled: nothing is used
            Action<Game, JewelConfig, string, string> refuse = (x, c, part, what) => { Out q = Play(x, c); Check(q.X.Spent == 0 && x.Clicks == 0 && !x.Held && q.End != null && q.End.Contains(part), what + ": " + q.End); };
            refuse(new Game { Kind = "Amulet" }.Fill(), Want("Ring", Cold, 1), "not a ring", "wrong kind");
            refuse(new Game { Rarity = "Magic" }.Fill(), Want("Ring", Cold, 1), "rare", "magic item");
            refuse(new Game { Extra = "--------\r\nCorrupted\r\n" }.Fill(), Want("Ring", Cold, 1), "corrupted", "corrupted item");
            refuse(new Game { Level = 60 }.Fill(), Want("Ring", Cold, 1), "too low", "item level too low");
            refuse(new Game { Orb = "Vaal Orb" }.Fill(), Want("Ring", Cold, 1), "holds Vaal Orb", "another currency in the slot");
            refuse(new Game(), Want("Ring", Cold, 1), "no prefixes", "copy without modifier details");
            g = new Game().Fill(); g.Mods[0] = new Rolled { Mod = cold, Tier = 1 };
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "ready" && g.Clicks == 0 && !o.Error, "already has it: nothing is used");

            // log
            var log = new List<JewelRecord>();
            JewelConfig cfg = Want("Ring", Cold, 1, 30);
            cfg.PerDivine[ChaosOrbs.Normal] = 15; cfg.Cost["Ring"] = 0.5; cfg.League = "Test";
            g = new Game().Fill();
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            Check(log.Count == 1 && log[0].Spent == 30 && Math.Abs(log[0].Profit() + 2.5) < 1e-9 && log[0].Base == "Sapphire Ring", "log: 30 orbs at 15 each and an item for 0.5 is a loss of 2.5 Divine Orbs");
            g.Next = n => n == 45 ? new Rolled { Mod = cold, Tier = 1 } : null;
            cfg.PerDivine[ChaosOrbs.Normal] = 10;
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            Check(log.Count == 1 && log[0].Spent == 45 && log[0].IsHit() && Math.Abs(log[0].Profit() - (5 - 0.5 - 2 - 1.5)) < 1e-9, "log: going on with the same item continues its entry, each part at its own rate");
            g = new Game { Next = n => new Rolled { Mod = cold, Tier = 1 } }.Fill();
            cfg.Now()[0].Worth = 0;
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            JewelTotals t2 = JewelTotals.Of(log);
            Check(log.Count == 2 && t2.Hits == 2 && t2.NoPrice == 1 && t2.Items == 1 && t2.Spent == 46 && Math.Abs(t2.Profit - 1) < 1e-9, "log: a hit without a price is not counted as a loss");
            var back = ser.Deserialize<List<JewelRecord>>(ser.Serialize(log));
            Check(back.Count == 2 && back[0].Spent == 45 && back[0].Key == log[0].Key && back[0].Mods.Count == 4, "log: survives saving");
            Check(JewelLog.Add(log, Play(new Game { Orbs = 0 }.Fill(), cfg).X, cfg, mods, DateTime.Now, 1, "") == null && log.Count == 2, "log: a run without orbs is not written down");

            // settings of the old window
            var fresh = new JewelConfig();
            fresh.TakeOver(new AppConfig { Rules = new List<ModRule> { new ModRule { Affix = "suffix", Mod = "+# to Level of all Projectile Skills", MaxTier = 1 }, new ModRule { Affix = "prefix", Mod = "+# to Spirit", Unarmed = true }, new ModRule { Affix = "prefix", Mod = "gone" } } }, mods);
            Check(fresh.Now().Count == 1 && fresh.Now()[0].MaxTier == 1, "the picked amulet modifiers of the old window are taken over");

            // rate
            const string c0 = "Metadata/Items/Currency/";
            Func<string, string, string, double, double, string> pair = (league, a, b, x, y) => "{\"league\":\"" + league + "\",\"volume_traded\":{\"" + c0 + a + "\":" + x + ",\"" + c0 + b + "\":" + y + "}}";
            List<Market.Rates> r2 = Market.Read("{\"markets\":[" + string.Join(",", new[] { pair("Small", "CurrencyRerollRare", "CurrencyModValues", 40, 10), pair("Big", "CurrencyModValues", "CurrencyRerollRare", 1000, 16600),
                pair("Big", "CurrencyRerollRare2", "CurrencyRerollRare", 100, 300), pair("Big", "CurrencyRerollRare3", "CurrencyModValues", 0, 0), pair("Big", "Other", "CurrencyModValues", 1, 1) }) + "]}");
            Check(r2.Count == 2 && r2[0].League == "Big" && r2[0].PerDivine[ChaosOrbs.Normal] == 16.6 && r2[0].PerDivine[ChaosOrbs.Greater] == 5.53 && !r2[0].PerDivine.ContainsKey(ChaosOrbs.Perfect) && r2[1].PerDivine[ChaosOrbs.Normal] == 4, "exchange rate per league, also through Chaos Orbs");
            Check(Market.Hour(new DateTime(2026, 12, 29, 11, 14, 0, DateTimeKind.Utc), 1) == 1798538400, "the last full hour");
            if (File.Exists("market.json")) foreach (Market.Rates r in Market.Read(File.ReadAllText("market.json"))) Console.WriteLine("      " + r.League + ": " + string.Join(", ", r.PerDivine.Select(p => p.Value + " " + p.Key).ToArray()));

            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }
    }
}
