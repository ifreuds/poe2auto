// Console test for the crafting log: prices, reading a copied item, steps and totals. Not part of AutoCraft.exe.
// Build: see .github/workflows/build.yml.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class CraftTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }
        static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-9; }

        static string Block(string affix, int tier, string line, string name = "x") { return "{ " + affix + " Modifier \"" + name + "\" (Tier: " + tier + ") \u2014 Life }\r\n" + line + "\r\n"; }
        static string Item(string rarity, string names, string mods, string end = "") { return "Item Class: Amulets\r\nRarity: " + rarity + "\r\n" + names + "\r\n--------\r\nItem Level: 82\r\n--------\r\n" + mods + end; }

        public static int Main()
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var mods = new JewelMods(ser.Deserialize<GearData>(File.ReadAllText("gear-data.json", Encoding.UTF8)));
            var mats = new Materials(ser.Deserialize<List<Material>>(File.ReadAllText("materials.json", Encoding.UTF8)));
            var day = new DateTime(2026, 12, 31, 1, 0, 0);

            // materials
            Material exalt = mats.Named("Perfect Exalted Orb"), dextral = mats.Named("Omen of Dextral Exaltation"), annul = mats.Named("Orb of Annulment"), essence = mats.Named("Perfect Essence of the Body");
            Check(exalt != null && dextral != null && annul != null && essence != null && mats.Groups().Count == 9 && mats.Groups()[0] == "Orbs", mats.All.Count + " materials in 9 groups");
            Check(mats.All.Select(m => m.Name).Distinct().Count() == mats.All.Count, "every material has its own name");
            Func<Material, CraftUse> use = m => new CraftUse { Id = m.Id, Name = m.Name };
            List<Material> fit = mats.OmensFor(new[] { use(exalt) });
            Check(fit.Contains(dextral) && fit.All(m => m.Name.Contains("Exaltation")), "an Exalted Orb offers its omens: " + string.Join(", ", fit.Select(m => m.Name).ToArray()));
            Check(!mats.OmensFor(new[] { use(exalt), use(dextral) }).Contains(dextral) && mats.OmensFor(new[] { use(mats.Named("Transmutation") ?? mats.Named("Orb of Transmutation")) }).Count == 0, "an omen is offered once, and never for the wrong orb");
            Check(mats.OmensFor(new[] { use(essence) }).Any(m => m.Name.Contains("Crystallisation")) && mats.OmensFor(new[] { use(mats.Named("Ancient Rib")) }).Any(m => m.Name.Contains("Necromancy")), "essences and bones have omens too");
            Check(dextral.Effect() == "add only suffix modifiers", "what an omen does: " + dextral.Effect());
            Check(mats.Search("perf exalt").First() == exalt && mats.Search("only suffix").Contains(dextral) && mats.Search("nothing at all").Count == 0, "search by name and by effect");

            // prices
            const string I = "Metadata/Items/", C = I + "Currency/";
            Func<string, string, double, double, string> pair = (a, b, x, y) => "{\"league\":\"Big\",\"volume_traded\":{\"" + a + "\":" + x + ",\"" + b + "\":" + y + "}}";
            string div = C + "CurrencyModValues", ex = C + "CurrencyAddModToRare", chaos = C + "CurrencyRerollRare";
            Market.Rates rates = Market.Read("{\"markets\":[" + string.Join(",", new[] { pair(div, chaos, 10, 150), pair(div, ex, 10, 3000), pair(I + annul.Id, ex, 100, 9000), pair(div, I + annul.Id, 5, 1),
                pair(I + dextral.Id, chaos, 40, 300), pair(I + "SoulCores/RuneFire", ex, 0, 0), pair(I + "SoulCores/RuneFire", I + annul.Id, 1, 1) }) + "]}").Single();
            Check(Near(rates.Prices[annul.Id], 0.3) && Near(rates.Prices[dextral.Id], 0.5) && rates.Prices["Currency/CurrencyModValues"] == 1 && Near(rates.Prices["Currency/CurrencyAddModToRare"], 1 / 300.0), "prices in Divine Orbs, from the kind of trade with the most pieces");
            Check(!rates.Prices.ContainsKey("SoulCores/RuneFire") && !rates.Prices.ContainsKey(exalt.Id), "no trades: no price");
            Check(rates.PerDivine[ChaosOrbs.Normal] == 15 && rates.Exalted == 300, "the old rates are still the same");
            var book = new PriceBook();
            book.Take(rates, mats, day);
            var later = new Market.Rates { League = "Big", Exalted = 200 };
            later.Prices[dextral.Id] = 0.7;
            book.Take(later, mats, day.AddHours(1));
            Check(book.Of(annul.Id) == rates.Prices[annul.Id] && book.Of(dextral.Id) == 0.7 && book.Of(exalt.Id) == 0 && book.Prices.Count < 10, "an hour without trades keeps the last price");
            Check(book.Say(12.345) == "12.3 div" && book.Say(0.05) == "0.05 div" && book.Say(0) == "0 div" && book.Say(0.0001) == "<0.001 div" && PriceBook.Text(250.4, 0, true) == "+250 div", "prices in divine");
            Check(PriceBook.Text(2, 16.6) == "33.2 chaos" && PriceBook.Text(-20, 16.6, true) == "-332 chaos" && PriceBook.Text(0.0001, 16.6) == "<0.01 chaos", "the same prices in chaos, never a mix");
            book.Take(new Market.Rates { League = "Other" }, mats, day);
            Check(book.Prices.Count == 0 && book.League == "Other", "another league starts with its own prices");

            // reading
            string life = Block("Prefix", 3, "+124(120-134) to maximum Life"), cold = Block("Suffix", 4, "+22(21-25)% to Cold Resistance"), fire = Block("Suffix", 2, "+38(36-40)% to Fire Resistance"), fire2 = Block("Suffix", 2, "+40(36-40)% to Fire Resistance");
            CraftShot s = CraftShot.Read(Item("Rare", "Dusk Loop\r\nSolar Amulet", life + cold), mods, day);
            Check(s != null && s.Base == "Solar Amulet" && s.Kind == "Amulet" && s.Level == 82 && s.Mods.Count == 2 && s.Mods[0] == "P T3 +124 to maximum Life", "a rare item: " + string.Join("; ", s.Mods.ToArray()));
            s = CraftShot.Read(Item("Magic", "Glowing Solar Amulet of the Fox", life), mods, day);
            Check(s.Base == "Solar Amulet" && s.Kind == "Amulet" && s.Mods.Count == 1, "a magic item: its base is found in its name");
            s = CraftShot.Read(Item("Normal", "Superior Solar Amulet", ""), mods, day);
            Check(s.Base == "Solar Amulet" && s.Mods.Count == 0, "a normal item");
            s = CraftShot.Read("Item Class: Jewels\r\nRarity: Rare\r\nGlyph Eye\r\nSapphire\r\n--------\r\nItem Level: 80\r\n--------\r\n" + Block("Prefix", 1, "12(10-15)% increased Damage"), mods, day);
            Check(s.Base == "Sapphire" && s.Kind == "" && s.Mods.Count == 1 && s.Mods[0].Contains("12% increased Damage"), "a jewel, which the rolling part does not know: " + s.Mods[0]);
            Check(CraftShot.Read("hello", mods, day) == null && CraftShot.Read(null, mods, day) == null && CraftShot.Read("Item Class: Stackable Currency\r\nRarity: Currency\r\nChaos Orb\r\n--------\r\nStack Size: 5/20\r\n", mods, day) == null, "other text and currency are no items");

            // steps
            Func<string, CraftShot> shot = m => CraftShot.Read(Item("Rare", "Dusk Loop\r\nSolar Amulet", m), mods, day);
            var r = new CraftRecord { Cost = 2 };
            var none = new List<CraftUse>();
            Func<Material, double, int, CraftUse> at = (m, each, n) => new CraftUse { Id = m.Id, Name = m.Name, Each = each, Count = n };
            Check(r.Take(shot(life + cold), none, day) == CraftRecord.Snap.First && r.Name == "Solar Amulet" && r.Kind == "Amulet" && r.Steps.Count == 0, "the first look at a new item");
            Check(r.Take(shot(life + cold), none, day) == CraftRecord.Snap.Same && r.Steps.Count == 0, "nothing changed: nothing is logged");
            r.Log(new List<CraftUse> { at(annul, 0.3, 1) }, day);
            Check(r.Take(shot(life), none, day) == CraftRecord.Snap.Attached && r.Steps.Count == 1, "log first, look after");
            Check(r.Take(shot(life + fire), new List<CraftUse> { at(exalt, 2, 1), at(dextral, 0.5, 1) }, day) == CraftRecord.Snap.Logged && r.Steps.Count == 2 && Near(r.Spent(), 4.8), "F7 logs what is picked: 2 + 0.3 + 2.5 = 4.8");
            Check(r.Take(shot(life + fire), new List<CraftUse> { at(exalt, 2, 1) }, day) == CraftRecord.Snap.Same && r.Steps.Count == 2, "picked but not used yet: not logged");
            Check(r.Take(shot(life + fire2), none, day) == CraftRecord.Snap.Open && r.Steps.Count == 3 && r.Steps[2].Uses.Count == 0, "changed without a material: a step that asks for it");
            r.Log(new List<CraftUse> { at(mats.Named("Divine Orb"), 1, 2) }, day);
            Check(r.Steps.Count == 3 && r.Steps[2].After != null && Near(r.Spent(), 6.8), "the material goes into that step, two pieces count twice");
            Check(r.Take(CraftShot.Read(Item("Rare", "Dusk Loop\r\nStellar Amulet", life), mods, day), none, day) == CraftRecord.Snap.OtherItem && r.Steps.Count == 3, "another item is refused");
            r.Log(new List<CraftUse> { at(annul, 0.3, 1) }, day); r.Log(new List<CraftUse> { at(annul, 0.3, 1) }, day);
            Check(r.Steps.Count == 5 && r.Steps.Last().After == null, "steps without a look are fine");
            r.Steps.RemoveRange(3, 2);

            CraftDiff d = CraftDiff.Of(r.Before(r.Steps[0]), r.Steps[0].After);
            Check(d.Gone.Count == 1 && d.Gone[0].Contains("Cold") && d.Came.Count == 0, "the annulment took cold resistance");
            d = CraftDiff.Of(r.Before(r.Steps[1]), r.Steps[1].After);
            Check(d.Came.Count == 1 && d.Came[0].Contains("Fire") && d.Gone.Count == 0, "the slam added fire resistance");
            d = CraftDiff.Of(r.Before(r.Steps[2]), r.Steps[2].After);
            Check(d.Changed.Count == 1 && d.Came.Count == 0 && d.Gone.Count == 0 && d.Changed[0][1].Contains("+40%"), "the Divine Orb changed a value");
            CraftShot vaal = CraftShot.Read(Item("Rare", "Dusk Loop\r\nSolar Amulet", life + fire2, "--------\r\nCorrupted\r\n"), mods, day);
            d = CraftDiff.Of(r.Now(), vaal);
            Check(d.Other.Single() == "Corrupted" && r.Take(vaal, none, day) == CraftRecord.Snap.Open, "corrupted without a change is still a step");
            Check(CraftDiff.Of(shot(life + life), shot(life)).Gone.Count == 1, "the same modifier twice");

            // from the rolling log
            var roll = new JewelRecord { Start = "2026-12-31T00:10:00", Kind = "Amulet", Base = "Solar Amulet", Level = 82, Orb = ChaosOrbs.Normal, Spent = 30, SpentDivine = 2, Cost = 0.5, League = "Big", Result = "hit", Mods = new List<string> { "P T3 +124 to maximum Life", "S T4 +22% to Cold Resistance" } };
            CraftRecord c = CraftRecord.From(roll, day);
            Check(Near(c.Spent(), 2.5) && c.RollCount == 30 && c.Of(roll) && c.First.Mods.Count == 2, "a rolled item brings its base cost and its orbs");
            Check(c.Take(shot(life + cold), none, day) == CraftRecord.Snap.First && c.Steps.Count == 0 && c.First.Text.Length > 0, "a first look at it only completes the text");
            roll.Spent = 45; roll.SpentDivine = 3; c.Sync(roll);
            Check(Near(c.Spent(), 3.5), "rolled further: the cost follows");

            // totals
            var log = new List<CraftRecord> { new CraftRecord { Cost = 2, Worth = 10, Status = CraftRecord.Sold }, new CraftRecord { Cost = 3, Worth = 9, Status = CraftRecord.Failed }, new CraftRecord { Cost = 4, Worth = 20, Status = CraftRecord.ForSale }, new CraftRecord { Cost = 5 }, new CraftRecord { Cost = 6, Status = CraftRecord.Kept }, new CraftRecord { Cost = 7, Status = CraftRecord.Sold } };
            CraftTotals t = CraftTotals.Of(log);
            Check(Near(t.Profit, 5) && t.Sold == 2 && t.Failed == 1 && t.NoWorth == 1 && Near(t.SpentOpen, 9) && Near(t.Asking, 20), "profit = 10 - 2 sold, - 3 failed; the rest is not counted");
            var both = new List<CraftRecord> { r, c };
            c.Log(new List<CraftUse> { at(dextral, 0.5, 1), at(exalt, 2, 1) }, day.AddMinutes(5));
            List<List<CraftUse>> recent = CraftLog.Recent(both, 4);
            Check(recent.Count == 3 && recent[0].Count == 2 && recent[0][0].Id == dextral.Id, "used together lately: the newest first, each once");
            Check(CraftLog.Often(both, 2).Count == 2, "used most");
            var back = ser.Deserialize<List<CraftRecord>>(ser.Serialize(both));
            Check(back.Count == 2 && Near(back[0].Spent(), r.Spent()) && back[0].Steps[1].After.Mods.Count == 2 && back[1].Of(roll) && back[0].Steps.Last().Uses.Count == 0, "survives saving");
            if (File.Exists("market.json"))
            {
                Market.Rates live = Market.Read(File.ReadAllText("market.json"))[0];
                Console.WriteLine("      " + live.League + ": no price for " + mats.All.Count(m => !live.Prices.ContainsKey(m.Id)) + " of " + mats.All.Count + "; " + string.Join(", ", new[] { exalt, annul, dextral, essence }.Select(m => m.Name + " " + live.Prices[m.Id].ToString("0.####")).ToArray()));
            }

            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }
    }
}
