// Console test for gear rolling: runs the whole loop against a simulated currency tab. Not part of AutoCraft.exe.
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
            public string Kind = "Ring", Base = "Sapphire Ring", Rarity = "Rare", Orb = ChaosOrbs.Normal, Extra = "";
            public int Level = 82, Orbs = 1000, Clicks, Applied, AnyClicks, Lag = 40, LoseEvery, SameEvery, StopAtClick;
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
                var b = new StringBuilder("Item Class: " + mods.Kind(Kind).Class + "\r\nRarity: " + Rarity + "\r\nDusk Loop\r\n" + Base + "\r\n--------\r\nRequires: Level 60\r\n--------\r\nItem Level: " + Level + "\r\n--------\r\n");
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
                now += 60; AnyClicks++;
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
            c.Now().Add(new JewelWanted { Mod = M(kind, text).Id(), MaxTier = tier });
            return c;
        }

        const string Cold = "+#% to Cold Resistance", Mana = "#% increased Mana Regeneration Rate", Light = "#% increased Mana Regeneration Rate / #% increased Light Radius";

        // An item as the game copies it: one modifier fractured, one desecrated, one from an essence.
        const string Sword = @"Item Class: Two Hand Swords
Rarity: Rare
Rapture Razor
Greatsword
--------
Physical Damage: 293-672 (augmented)
Fire Damage: 39-67 (fire)
--------
Requires: Level 73, 274 (augmented) Str, 98 (augmented) Dex
--------
Sockets: S S 
--------
Item Level: 80
--------
{ Implicit Modifier — Attack }
25% increased Melee Strike Range with this weapon
--------
{ Fractured Prefix Modifier ""Flaring"" (Tier: 1) — Damage, Physical, Attack }
Adds 38(34-51) to 83(58-86) Physical Damage
{ Prefix Modifier ""Cruel"" (Tier: 3) — Damage, Physical, Attack }
146(135-154)% increased Physical Damage
{ Desecrated Prefix Modifier ""Scorching"" (Tier: 5) — Damage, Elemental, Fire, Attack }
Adds 39(36-49) to 67(54-74) Fire Damage
{ Suffix Modifier ""of Devouring"" (Tier: 2) — Mana }
Gain 28(28-35) Mana per enemy killed
{ Suffix Modifier ""of Radiance"" (Tier: 1) — Attack }
+48(41-60) to Accuracy Rating
15% increased Light Radius
{ Crafted Suffix Modifier ""of the Essence"" (Tier: 1) — Attack }
+3 to Level of all Attack Skills
--------
Fractured Item
";

        // The short names and rolls of the mod book.
        static void Books(JewelMods mods)
        {
            Check(Book.Plain("+#% to Fire Resistance") == "Fire Resistance" && Book.Plain("Adds # to # Physical Damage to Attacks") == "Adds Physical Damage to Attacks" && Book.Plain("#% increased Light Radius / #% increased Mana Regeneration Rate") == "Increased Light Radius, Increased Mana Regeneration Rate", "book: names without numbers");
            Check(Book.Roll("Adds # to # Fire Damage", "Adds (12-19) to (22-32) Fire Damage") == "12-19 to 22-32" && Book.Roll("+#% to Fire Resistance", "+(41-45)% to Fire Resistance") == "41-45%" && Book.Roll("#% increased A / # to B", "15% increased A / (18-22) to B") == "15% / 18-22", "book: rolls");
            Check(Book.Key("+(41-45)% to Fire Resistance") == Book.Key("+#% to Fire Resistance"), "book: the same modifier from another way");
            Check(Book.Percent(0.123) == "12%" && Book.Percent(0.0786) == "7.9%" && Book.Percent(0.0001) == "<0.1%" && Book.Percent(0) == "", "book: percent");
            List<JewelMod> all = mods.Kinds.SelectMany(k => mods.For(k.Id)).Distinct().ToList();
            List<string> odd = all.Where(m => Book.Plain(m.Text).Contains("#") || Book.Plain(m.Text).Length < 4).Select(m => m.Text).ToList();
            Check(odd.Count == 0, "book: no numbers left in " + all.Count + " names" + (odd.Count > 0 ? ": " + string.Join("; ", odd.Take(5).ToArray()) : ""));
            odd = all.SelectMany(m => m.Tiers.Where(t => m.Text.Contains("#") && Book.Roll(m.Text, t.Text).Length == 0).Select(t => m.Text + " = " + t.Text)).ToList();
            Check(odd.Count == 0, "book: every tier has its roll" + (odd.Count > 0 ? ": " + string.Join("; ", odd.Take(5).ToArray()) : ""));
            Check(mods.Kinds.All(k => Book.Face(mods, k.Id).Art.Length > 0 && Book.Face(mods, k.Id).Kind == k.Id) && Book.Face(mods, "Ring").Name == "Gold Ring" && Book.Face(mods, "Two-hand sword").Name == "Ritual Sword", "book: a common picture for every type");
        }

        static void Odds(JavaScriptSerializer ser)
        {
            GearLibrary lib = ser.Deserialize<GearLibrary>(File.ReadAllText("gear-library.json", Encoding.UTF8));
            JewelItem s = JewelItem.Parse(Sword, mods);
            foreach (JewelRoll r in s.Mods) Console.WriteLine("      " + (r.IsPrefix ? "P " : "S ") + r + (r.Mod == null ? " ?" : ""));
            Check(s.Kind == "Two-hand sword" && s.Level == 80 && s.Mods.Count == 6 && s.Mods.Take(5).All(m => m.Mod != null) && string.Join(",", s.Mods.Select(m => m.Kind).ToArray()) == "fractured,,desecrated,,,crafted", "a real sword: all six modifiers, also the fractured, desecrated and crafted one");
            Check(s.Name == "Rapture Razor" && s.Base == "Greatsword" && s.Requires == "Level 73, 274 Str, 98 Dex" && string.Join("; ", s.Stats.ToArray()) == "Physical Damage: 293-672; Fire Damage: 39-67" && string.Join("; ", s.Fixed.ToArray()) == "25% increased Melee Strike Range with this weapon", "its name, stats and implicit, as the game shows them: " + s.Requires + "; " + string.Join("; ", s.Stats.Concat(s.Fixed).ToArray()));
            Check(s.Mods[0].Range == "34 to 51, 58 to 86" && s.Mods[1].Range == "135 to 154" && s.Mods[1].Name == "Cruel" && s.Mods[5].Range == "", "the ranges of its modifiers: " + s.Mods[0].Range);
            var e0 = lib.Find(s.Kind, s.Mods[5]);
            Check(s.Mods[5].Mod == null && e0 != null && e0.Groups.Count > 0, "the essence modifier is no normal one, the library knows it" + (e0 == null ? "" : ": " + e0.Name + ", " + string.Join(",", e0.Groups.ToArray())));
            // "+(20-29) to maximum Life" in the library is "+25 to maximum Life" on the item
            int found = 0, tried = 0;
            foreach (string kind in mods.Kinds.Select(k => k.Id))
                foreach (LibraryMod e in lib.For(kind).Where(x => x.Affix.Length > 0))
                {
                    tried++;
                    if (lib.Find(kind, new JewelRoll { IsPrefix = e.Affix == "prefix", Text = Regex.Replace(e.Text, "\\((-?[\\d.]+)-([\\d.]+)\\)", "$2") }) != null) found++;
                }
            Check(found == tried, "every essence, alloy and desecrated modifier is found again with a rolled number: " + found + " of " + tried);
            var worn = new Game { Kind = "Ring" }; worn.Mods.Add(new Rolled { Mod = M("Ring", Cold), Tier = 4 });
            Check(JewelItem.Parse(Regex.Replace(worn.Text(), "Suffix Modifier \"[^\"]+\" \\(Tier: 4\\)", "Crafted Suffix Modifier \"of the Essence\" (Tier: 1)"), mods).Mods[0].Tier == 4, "a crafted modifier gets the tier of its value, not the printed one");

            Check(mods.Kinds.All(k => lib.Weights.ContainsKey(k.Id) && mods.For(k.Id).All(m => lib.Weights[k.Id].ContainsKey(m.Id()) && lib.Weights[k.Id][m.Id()].Count == m.Tiers.Count)), "the weights fit the modifier list");
            Check(mods.Kinds.All(k => lib.For(k.Id).Count > 20) && lib.Extras.All(e => e.Text.Length > 0 && e.Section < lib.Sections.Count), "every type has modifiers from other ways (" + lib.Extras.Count + ")");
            Check(lib.Extras.All(e => (lib.Sections[e.Section].Name == "Desecrated") == (e.Lord().Length > 0)), "every desecrated modifier has its lord, no other has one");
            Check(mods.For("Ring").All(m => m.Groups.Count > 0), "every modifier has its group");

            // by hand: with a full item and one target the chance is half the share on its own side
            var want = new List<JewelWanted> { new JewelWanted { Mod = M("Ring", Cold).Id(), MaxTier = 1 } };
            GearOdds o = GearOdds.For(mods, lib, "Ring", mods.Base("Iron Ring"), 82, ChaosOrbs.Normal, want, null);
            double total = o.Lines.Where(l => !l.Mod.IsPrefix()).Sum(l => l.All), hit = lib.Weight("Ring", M("Ring", Cold), 1);
            Check(o.Known && o.Chance > hit / total / 2 * 0.7 && o.Chance < hit / total / 2 * 1.4, "odds of T1 cold resistance on a ring: 1 in " + Math.Round(o.Rolls) + ", near half its share of the suffixes (1 in " + Math.Round(2 * total / hit) + ")");
            Check(GearOdds.For(mods, lib, "Ring", null, 60, ChaosOrbs.Normal, want, null).Chance == 0, "a tier above the item level never comes");
            Check(GearOdds.For(mods, lib, "Ring", null, 82, ChaosOrbs.Perfect, want, null).Chance > o.Chance * 1.3, "Perfect orbs leave out the low tiers, so good ones come more often");
            JewelMod light = mods.Get("Ring", "suffix: " + Light);
            Check(GearOdds.TiersAt(new JewelMod { Tiers = new List<JewelTier> { new JewelTier { Level = 40 }, new JewelTier { Level = 10 } } }, 82, ChaosOrbs.Perfect).SequenceEqual(new[] { 1 }), "the best tier an item can have is never left out");
            Check(GearOdds.Room(mods.Base("Iron Ring"), true) == 3 && mods.Kinds.SelectMany(k => mods.Bases(k.Id)).Any(b => GearOdds.Room(b, true) == 4 && GearOdds.Room(b, false) == 2), "bases with another number of prefixes");

            // against real rolls, with the same rules played out one by one
            foreach (var test in new[] { new { kind = "Two-hand sword", text = "#% increased Physical Damage", affix = "prefix", tier = 6, item = s }, new { kind = "Ring", text = Cold, affix = "suffix", tier = 8, item = (JewelItem)null } })
            {
                want = new List<JewelWanted> { new JewelWanted { Mod = M(test.kind, test.text, test.affix).Id(), MaxTier = test.tier } };
                o = GearOdds.For(mods, lib, test.kind, null, 82, ChaosOrbs.Normal, want, test.item);
                double real = PlayedOut(lib, test.kind, want[0], test.item);
                Check(Math.Abs(real / o.Rolls - 1) < 0.08, test.kind + ": expected " + Math.Round(o.Rolls, 1) + " orbs, played out " + Math.Round(real, 1));
            }
            // filled in by tools/fill-weights.py: every tier has a number, below zero = an estimate
            foreach (string text in new[] { "#% increased Cast Speed", "+# to Level of all Trap Skills" })
            {
                JewelMod m = mods.For("Amulet").First(x => x.Text == text);
                Check(m.Tiers.Select((t, i) => lib.Weight("Amulet", m, i + 1)).All(w => w < 0), "an estimate on amulets: " + text);
            }

            // a modifier nobody published a weight for
            JewelMod spell = mods.For("Wand Any").First(m => lib.Weight("Wand Any", m, 1) == 0);
            want = new List<JewelWanted> { new JewelWanted { Mod = spell.Id() } };
            o = GearOdds.For(mods, lib, "Wand Any", null, 82, ChaosOrbs.Normal, want, null);
            Check(!o.Known && o.Each[0] < 0, "no weight: not available (" + spell.Text + ")");
            want.Add(new JewelWanted { Mod = M("Wand Any", "#% increased Cast Speed").Id() });
            o = GearOdds.For(mods, lib, "Wand Any", null, 82, ChaosOrbs.Normal, want, null);
            Check(o.Known && o.Each[0] < 0 && o.Each[1] > 0, "the other targets still get their odds");
            int all = 0, est = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (GearKind k in mods.Kinds)
            {
                JewelMod m = mods.For(k.Id).First(x => !x.IsPrefix() && lib.Weight(k.Id, x, 1) != 0);
                o = GearOdds.For(mods, lib, k.Id, mods.Bases(k.Id)[0], 82, ChaosOrbs.Normal, new List<JewelWanted> { new JewelWanted { Mod = m.Id() } }, null);
                if (o.Known) all++; if (o.Estimated) est++;
            }
            Check(all == mods.Kinds.Count, "every type has odds, " + est + " of them estimated, " + clock.ElapsedMilliseconds / mods.Kinds.Count + " ms each");
        }

        // The average number of orbs for a hit, rolled for real.
        static double PlayedOut(GearLibrary lib, string kind, JewelWanted want, JewelItem from)
        {
            var rng = new Random(3);
            var list = mods.For(kind).SelectMany(m => m.Tiers.Select((t, i) => new { m, tier = i + 1, w = Math.Abs(lib.Weight(kind, m, i + 1)) })).Where(x => x.m.Tiers[x.tier - 1].Level <= 82).ToList();
            var known = new Dictionary<bool, double>();
            foreach (bool p in new[] { true, false }) { List<double> l = list.Where(x => x.m.IsPrefix() == p && x.w > 0).Select(x => x.w).OrderBy(x => x).ToList(); known[p] = l[l.Count / 2]; }
            var pool = list.Select(x => new { x.m, x.tier, w = x.w > 0 ? x.w : known[x.m.IsPrefix()] }).ToList();
            JewelMod target = mods.Get(kind, want.Mod);
            long orbs = 0; const int runs = 2500;
            Func<List<JewelMod>, bool, bool, KeyValuePair<JewelMod, int>> draw = (on, p, q) =>
            {
                var can = pool.Where(x => (x.m.IsPrefix() ? p : q) && !on.Any(y => y.Groups.Any(g => x.m.Groups.Contains(g)))).ToList();
                double at = rng.NextDouble() * can.Sum(x => x.w);
                foreach (var x in can) { at -= x.w; if (at < 0) return new KeyValuePair<JewelMod, int>(x.m, x.tier); }
                return new KeyValuePair<JewelMod, int>(can.Last().m, can.Last().tier);
            };
            for (int r = 0; r < runs; r++)
            {
                var on = from != null ? from.Mods.Select(m => m.Mod ?? new JewelMod { Affix = "suffix", Groups = lib.Find(kind, m).Groups }).ToList() : new List<JewelMod>();
                if (from == null) while (on.Count < 6)
                {
                    KeyValuePair<JewelMod, int> x = draw(on, on.Count < 3, on.Count >= 3);
                    if (x.Key != target || x.Value > want.MaxTier) on.Add(x.Key);
                }
                while (true)
                {
                    orbs++;
                    on.RemoveAt(from != null ? 1 + rng.Next(on.Count - 1) : rng.Next(on.Count)); // the first one of the sword is fractured
                    KeyValuePair<JewelMod, int> x = draw(on, on.Count(m => m.IsPrefix()) < 3, on.Count(m => !m.IsPrefix()) < 3);
                    if (x.Key == target && x.Value <= want.MaxTier) break;
                    on.Add(x.Key);
                }
            }
            return orbs / (double)runs;
        }

        public static int Main()
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            GearData data = ser.Deserialize<GearData>(File.ReadAllText("gear-data.json", Encoding.UTF8));
            mods = new JewelMods(data);

            // the list
            Check(mods.Kinds.Count > 50 && mods.Kinds.All(k => mods.For(k.Id).Any(m => m.IsPrefix()) && mods.For(k.Id).Any(m => !m.IsPrefix())), "every gear type has prefixes and suffixes (" + mods.Kinds.Count + " types)");
            Check(mods.Kinds.All(k => mods.For(k.Id).Select(m => m.Id()).Distinct().Count() == k.Mods.Count), "no modifier is listed twice");
            Check(mods.Kinds.All(k => mods.Bases(k.Id).Count > 0 && mods.Bases(k.Id)[0].Rune() == "") && data.Bases.All(b => mods.Kind(b.Kind) != null && b.Art.Length > 0) && data.Bases.Select(b => b.Name).Distinct().Count() == data.Bases.Count, "every type has bases, every base has a type and a picture (" + data.Bases.Count + " bases)");
            Check(data.Mods.All(m => m.Tiers.Zip(m.Tiers.Skip(1), (a, b) => a.Level > b.Level).All(x => x)), "T1 is the best tier everywhere");
            int wrong = 0, all = 0;
            foreach (GearKind k in mods.Kinds) foreach (JewelMod m in mods.For(k.Id)) for (int t = 1; t <= m.Tiers.Count; t++) for (int s = 0; s < 2; s++)
            {
                string name = mods.Bases(k.Id)[(t + s) % mods.Bases(k.Id).Count].Name;
                var g0 = new Game { Kind = k.Id, Base = name }; g0.Mods.Add(new Rolled { Mod = m, Tier = t, Seed = s });
                JewelItem it = JewelItem.Parse(g0.Text(), mods);
                all++;
                if (it.Mods.Count != 1 || it.Mods[0].Mod != m || it.Mods[0].Tier != t || it.Kind != k.Id || it.Base != name || it.Level != 82) wrong++;
            }
            Check(wrong == 0, "every tier of every modifier is read back from an item (" + all + " items)");

            // the types: only the base tells Str gloves from Dex gloves
            Func<string, GearBase> any = k => mods.Bases(k)[0];
            Func<string, string, string, bool> has = (k, affix, text) => mods.Get(k, affix + ": " + text) != null;
            Check(has("Gloves Str", "prefix", "#% increased Armour") && !has("Gloves Dex", "prefix", "#% increased Armour") && has("Gloves Dex", "prefix", "#% increased Evasion Rating") && has("Gloves Str Int", "prefix", "#% increased Armour and Energy Shield"), "armour, evasion and energy shield only on the right gloves");
            Check(mods.Base("Grasping Mail").Kind == "Body armour Grasping" && has("Body armour Grasping", "prefix", "#% increased Rarity of Items found") && has("Body armour Grasping", "suffix", "+# to Strength") && !has("Body armour Str Dex Int", "prefix", "#% increased Rarity of Items found"), "Grasping Mail also has the ring modifiers");
            Check(has("Boots Int", "prefix", "#% increased Movement Speed") && !has("Gloves Int", "prefix", "#% increased Movement Speed"), "movement speed only on boots");
            Check(mods.Base("Superior Hewn Mask").Kind == "Helmet Dex Int" && mods.Base("Runeforged Stocky Mitts").Kind == "Gloves Str" && mods.Base("Iron Ring").Kind == "Ring" && mods.Base("Volatile Wand").Kind == "Wand Fire", "bases are found by name");
            Check(mods.KindOf("Gloves", "Brand New Gloves", "Gloves Dex") == "Gloves Dex" && mods.KindOf("Stackable Currency", "Chaos Orb", "Ring") == "", "a base newer than the list counts as the wanted type");
            Check(mods.Kind("Gloves Str Dex").Phrase() == "gloves (Str/Dex)" && mods.Kind("Amulet").Phrase() == "an amulet" && mods.Kind("One-hand mace").Phrase() == "a one-hand mace" && mods.Kind("Wand Any").Phrase() == "a wand", "names of the types");
            Check(mods.Get("Ring", "suffix: #% increased Mana Regeneration Rate / #% increased Light Radius") == mods.Get("Ring", "suffix: #% increased Light Radius / #% increased Mana Regeneration Rate"), "saved modifiers with two lines are found in any order");
            var worn = new Game { Kind = "Ring" }; worn.Mods.Add(new Rolled { Mod = M("Ring", Cold), Tier = 3 });
            Check(JewelItem.Parse(worn.Text().Replace("(Tier: 3)", "(Tier: 4)"), mods).Mods[0].Tier == 3 && JewelItem.Parse(worn.Text().Replace("of the Polar Bear", "of Something New"), mods).Mods[0].Tier == 3, "the tier comes from the modifier's name, and from the printed number when the name is new");
            int types = 0;
            foreach (GearKind k in mods.Kinds)
            {
                JewelMod top = mods.For(k.Id).First(m => !m.IsPrefix());
                var run = new Game { Kind = k.Id, Base = any(k.Id).Name, Next = n => n == 4 ? new Rolled { Mod = top, Tier = 1 } : null }.Fill();
                Out q = Play(run, Want(k.Id, top.Text, 1));
                if (q.X.Result == "hit" && q.X.Spent == 4) types++; else Console.WriteLine("      " + k.Id + ": " + q.End);
            }
            Check(types == mods.Kinds.Count, "a run hits on every gear type");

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
            g = new Game { Next = n => n == 3 ? new Rolled { Mod = mods.Get("Ring", "suffix: " + Light), Tier = 1 } : n == 9 ? new Rolled { Mod = M("Ring", Mana), Tier = 3 } : null }.Fill();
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

            // only reading: no click at all, because a click could pick the item up
            g = new Game { TabOpen = true }.Fill();
            Func<Game, JewelRunner> reader = x => new JewelRunner(new JewelConfig { Orb = "" }, mods, x, s => { }, new TabRef { Folder = new Pt(1, 1), Tab = new Pt(TabAt.X, TabAt.Y) }, ItemAt, ItemAt, 300);
            JewelItem look = reader(g).ReadOnly();
            Check(look.Base == "Sapphire Ring" && look.Level == 82 && look.Mods.Count == 4 && g.AnyClicks == 0 && !g.Taken, "reading an item never clicks");
            g = new Game().Fill();
            string told = "";
            try { reader(g).ReadOnly(); } catch (StopRun s) { told = s.Message; }
            Check(told.Contains("Open the currency tab") && g.AnyClicks == 0, "reading without the tab open: says so, no click either");

            // items that cannot be rolled: nothing is used
            Action<Game, JewelConfig, string, string> refuse = (x, c, part, what) => { Out q = Play(x, c); Check(q.X.Spent == 0 && x.Clicks == 0 && !x.Held && q.End != null && q.End.Contains(part), what + ": " + q.End); };
            refuse(new Game { Kind = "Gloves Dex", Base = "Suede Bracers" }.Fill(), Want("Gloves Str", "+# to Strength", 1), "Suede Bracers, gloves (Dex)", "gloves of another attribute");
            refuse(new Game { Kind = "Amulet", Base = "Solar Amulet" }.Fill(), Want("Ring", Cold, 1), "not a ring", "wrong kind");
            refuse(new Game { Rarity = "Magic" }.Fill(), Want("Ring", Cold, 1), "rare", "magic item");
            refuse(new Game { Extra = "--------\r\nCorrupted\r\n" }.Fill(), Want("Ring", Cold, 1), "corrupted", "corrupted item");
            refuse(new Game { Level = 60 }.Fill(), Want("Ring", Cold, 1), "too low", "item level too low");
            refuse(new Game { Orb = "Vaal Orb" }.Fill(), Want("Ring", Cold, 1), "holds Vaal Orb", "another currency in the slot");
            refuse(new Game(), Want("Ring", Cold, 1), "no prefixes", "copy without modifier details");
            g = new Game().Fill(); g.Mods[0] = new Rolled { Mod = cold, Tier = 1 };
            o = Play(g, Want("Ring", Cold, 1));
            Check(o.X.Result == "ready" && g.Clicks == 0 && !o.Error, "already has it: nothing is used");

            Odds(ser);
            Books(mods);

            // log
            var log = new List<JewelRecord>();
            JewelConfig cfg = Want("Ring", Cold, 1, 30);
            cfg.PerDivine[ChaosOrbs.Normal] = 15; cfg.League = "Test";
            g = new Game().Fill();
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            Check(log[0].Now() == JewelRecord.Missing && log[0].Cost == 0 && log[0].Worth == 0, "log: a new entry waits for its prices");
            log[0].Cost = 0.5; log[0].Status = JewelRecord.Kept;
            Check(log.Count == 1 && log[0].Spent == 30 && Math.Abs(log[0].Profit() + 2.5) < 1e-9 && log[0].Base == "Sapphire Ring", "log: 30 orbs at 15 each and an item for 0.5 is a loss of 2.5 Divine Orbs");
            g.Next = n => n == 45 ? new Rolled { Mod = cold, Tier = 1 } : null;
            cfg.PerDivine[ChaosOrbs.Normal] = 10;
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            log[0].Worth = 5; log[0].Status = JewelRecord.Sold;
            Check(log.Count == 1 && log[0].Spent == 45 && log[0].IsHit() && Math.Abs(log[0].Profit() - (5 - 0.5 - 2 - 1.5)) < 1e-9, "log: going on with the same item continues its entry, each part at its own rate");
            g = new Game { Next = n => new Rolled { Mod = cold, Tier = 1 } }.Fill();
            o = Play(g, cfg);
            JewelLog.Add(log, o.X, cfg, mods, new DateTime(2026, 12, 29), 10, o.End);
            JewelTotals t2 = JewelTotals.Of(log);
            Check(log.Count == 2 && t2.Hits == 2 && t2.Missing == 1 && t2.Done == 1 && t2.Items == 2 && t2.Spent == 46 && Math.Abs(t2.Profit - 1) < 1e-9, "log: an entry without prices is not counted as a loss");
            log[1].Status = JewelRecord.Unsold; log[1].Worth = 3; t2 = JewelTotals.Of(log, r => true);
            Check(t2.Moved == log.Count && t2.Done == 0 && t2.Missing == 0 && t2.Unsold == 0 && t2.Profit == 0, "log: items in the crafting log are not counted twice");
            t2 = JewelTotals.Of(log);
            Check(t2.Unsold == 1 && t2.Asked == 3 && t2.Missing == 0 && Math.Abs(t2.Profit - 1) < 1e-9, "log: an item that is not sold yet is no profit yet");
            Check(new JewelRecord { Worth = 2 }.Now() == JewelRecord.Unsold && new JewelRecord().Now() == JewelRecord.Missing && ser.Deserialize<List<JewelRecord>>("[{\"Base\":\"x\",\"Worth\":2,\"Cost\":1}]")[0].Now() == JewelRecord.Unsold, "log: entries of older versions get a status");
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
