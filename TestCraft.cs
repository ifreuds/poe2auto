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

            // what could have made a change
            var lib = ser.Deserialize<GearLibrary>(File.ReadAllText("gear-library.json", Encoding.UTF8));
            Func<string, string, string, CraftShot> item = (rarity, m, end) => CraftShot.Read(Item(rarity, rarity == "Rare" ? "Dusk Loop\r\nSolar Amulet" : "Solar Amulet", m, end), mods, day);
            Func<CraftShot, CraftShot, CraftFit> fits = (x, y) => new CraftFit(x, y, mats, mods, lib);
            Func<CraftFit, string> names = f => string.Join("; ", f.Ways.Select(w => CraftRecord.Say(w.Uses)).ToArray());
            Action<string, CraftFit, string> gives = (what, f, want) => { string got = names(f); Check(got == want, "fits: " + what + " (" + f.Short() + ") = " + got + (got == want ? "" : "   but should be " + want)); };
            string topLife = Block("Prefix", 1, "+124(120-134) to maximum Life"), topFire = Block("Suffix", 1, "+43(41-45)% to Fire Resistance"), low = Block("Suffix", 8, "+7(6-10)% to Fire Resistance"), spirit = Block("Prefix", 1, "+48(46-50) to Spirit");
            CraftShot normal = item("Normal", "", ""), magic1 = item("Magic", life, ""), magic2 = item("Magic", life + topFire, ""), rare2 = item("Rare", life + topFire, ""), rare1 = item("Rare", life, "");
            gives("normal to magic, low tier", fits(normal, item("Magic", low, "")), "Orb of Transmutation");
            gives("normal to magic, best tier", fits(normal, item("Magic", topFire, "")), "Orb of Transmutation; Greater Orb of Transmutation; Perfect Orb of Transmutation");
            gives("magic, 1 to 2 modifiers", fits(magic1, magic2), "Orb of Augmentation; Greater Orb of Augmentation; Perfect Orb of Augmentation");
            Check(!names(fits(magic1, magic2)).Contains("Regal"), "a Regal Orb never fits while the item stays magic");
            gives("magic loses one", fits(magic2, magic1), "Orb of Annulment");
            CraftFit regal = fits(magic1, item("Rare", life + low, ""));
            Check(names(regal).StartsWith("Regal Orb") && !names(regal).Contains("Augmentation") && !names(regal).Contains("Perfect Regal") && !names(regal).Contains("Exalted"), "fits: magic to rare = " + names(regal));
            gives("normal to rare with 4", fits(normal, item("Rare", life + spirit + cold + low, "")), "Orb of Alchemy");
            gives("a slam", fits(rare1, rare2), "Exalted Orb; Greater Exalted Orb; Perfect Exalted Orb");
            gives("a slam with a low tier", fits(rare1, item("Rare", life + low, "")), "Exalted Orb");
            gives("two at once", fits(item("Rare", spirit, ""), item("Rare", spirit + topLife + topFire, "")), "Exalted Orb + Omen of Greater Exaltation; Greater Exalted Orb + Omen of Greater Exaltation; Perfect Exalted Orb + Omen of Greater Exaltation; 2 x Exalted Orb; 2 x Greater Exalted Orb; 2 x Perfect Exalted Orb");
            gives("an annulment", fits(rare2, rare1), "Orb of Annulment");
            CraftFit one = fits(item("Rare", life + low, ""), item("Rare", life + cold, ""));
            Check(names(one).StartsWith("Chilling Flux; Chaos Orb") && names(one).Contains("Orb of Annulment + Exalted Orb") && !names(one).Contains("Regal"), "fits: one for another = " + names(one));
            CraftFit many = fits(item("Rare", spirit + low, ""), item("Rare", life + topFire + cold, ""));
            Check(many.Ways.Count > 0 && many.Ways.All(w => w.Several) && many.Ways[0].Uses[0].Name == "Chaos Orb" && many.Ways[0].Uses[0].Count == 2, "fits: a rolling session, at least 2 orbs = " + names(many));
            gives("new values", fits(item("Rare", life + fire, ""), item("Rare", life + fire2, "")), "Divine Orb");
            gives("corrupted", fits(rare2, item("Rare", life + topFire, "--------\r\nCorrupted\r\n")), "Vaal Orb");
            gives("fractured", fits(rare2, item("Rare", life + topFire.Replace("{ Suffix", "{ Fractured Suffix"), "")), "Fracturing Orb");
            gives("desecrated", fits(rare1, item("Rare", life + topFire.Replace("{ Suffix", "{ Desecrated Suffix"), "")), "Altered Collarbone; Gnawed Collarbone; Preserved Collarbone; Ancient Collarbone");
            gives("quality on an amulet", fits(rare1, item("Rare", life, "--------\r\nQuality (Life Modifiers): +5% (augmented)\r\n")), "Flesh Catalyst; Vaal Catalysing Infuser");
            gives("nothing", fits(rare1, rare1), "");
            // a flux: Freud's hybrid that became plain chaos resistance (2026-12-31), and the plain ones
            Func<int, string, string> res = (tier, line) => Block("Suffix", tier, line);
            string hybrid = res(1, "+15(13-17)% to Fire and Chaos Resistances"), fullChaos = res(1, "+26(24-27)% to Chaos Resistance"), ice = res(1, "+43(41-45)% to Cold Resistance"), spark = res(1, "+42(41-45)% to Lightning Resistance");
            Func<string, string, CraftFit> turn = (x, y) => fits(item("Rare", life + x, ""), item("Rare", life + y, ""));
            gives("a hybrid resistance becomes chaos resistance", turn(hybrid, fullChaos), "Void Flux; Chaos Orb; Greater Chaos Orb; Perfect Chaos Orb; Orb of Annulment + Exalted Orb");
            Check(turn(hybrid, fullChaos).Ways[0].Likely && !turn(hybrid, fullChaos).Ways[1].Likely, "fits: the flux is the likely one, also before what is used often");
            foreach (string[] x in new[] { new[] { topFire, fullChaos, "Void Flux" }, new[] { topFire, ice, "Chilling Flux" }, new[] { ice, spark, "Crackling Flux" }, new[] { spark, topFire, "Blazing Flux" } })
                Check(turn(x[0], x[1]).Ways[0].Uses[0].Name == x[2] && turn(x[0], x[1]).Ways[0].Likely, "fits: " + x[2] + " first = " + names(turn(x[0], x[1])));
            Check(turn(topFire + ice, fullChaos + fullChaos.Replace("+26", "+25")).Ways[0].Uses[0].Name == "Void Flux" && turn(topFire + ice, fullChaos + fullChaos.Replace("+26", "+25")).Ways[0].Uses[0].Count == 2, "fits: two resistances, two fluxes");
            gives("a desecrated hybrid", turn(hybrid.Replace("{ Suffix", "{ Desecrated Suffix"), fullChaos.Replace("{ Suffix", "{ Desecrated Suffix")), "Void Flux; Altered Collarbone; Gnawed Collarbone; Preserved Collarbone; Ancient Collarbone");
            Check(!turn(fullChaos, topFire).Ways.Any(w => w.Likely) && !turn(topFire, spirit).Ways.Any(w => w.Likely) && !turn(res(1, "+3% to Maximum Fire Resistance"), fullChaos).Ways.Any(w => w.Likely), "fits: no flux from chaos, for another modifier, or from maximum to normal");
            gives("identified", fits(item("Magic", "", "--------\r\nUnidentified\r\n"), magic1), "Scroll of Wisdom");
            LibraryMod ess = lib.For("Amulet").First(e => e.Name == "Lesser Essence of the Body");
            CraftFit by = fits(item("Magic", low, ""), item("Rare", low + Block("Prefix", 7, "+25(20-29) to maximum Life"), ""));
            Check(names(by).Contains(ess.Name) && names(by).StartsWith("Regal Orb"), "fits: an essence whose modifier it is = " + names(by));
            Func<CraftFit, string, string> omens = (f, orb) => string.Join("; ", f.Omens(new[] { use(mats.Named(orb)) }).Select(m => m.Name).ToArray());
            Check(omens(fits(rare1, rare2), "Exalted Orb") == "Omen of Catalysing Exaltation; Omen of Dextral Exaltation", "a new suffix: " + omens(fits(rare1, rare2), "Exalted Orb"));
            Check(omens(fits(rare2, rare1), "Orb of Annulment") == "Omen of Dextral Annulment", "a lost suffix: " + omens(fits(rare2, rare1), "Orb of Annulment"));
            Check(mats.All.Where(m => m.Group == "Bones" && CraftFit.ForItem(m, mods.Kind("Bow"), "Bows")).All(m => m.Name.Contains("Jawbone")) && !CraftFit.ForItem(mats.Named("Armourer's Scrap"), mods.Kind("Bow"), "Bows") && CraftFit.ForItem(mats.Named("Armourer's Scrap"), mods.Kind("Boots Str"), "Boots"), "bones and quality only for their own item types");
            Check(fits(null, rare1).Ways.Count == 0, "nothing to compare with: nothing is offered");
            // two real items, copied in the game on 31 December 2026
            string sword = @"Item Class: Two Hand Swords
Rarity: Rare
Tempest Fang
Greatsword
--------
Physical Damage: 103-234 (augmented)
Lightning Damage: 2-126 (lightning)
Critical Hit Chance: 7.50%
Attacks per Second: 1.00
--------
Requires: Level 73, 274 (augmented) Str, 98 (augmented) Dex
--------
Sockets: S S 
--------
Item Level: 80
--------
{ Implicit Modifier {D} Attack }
25% increased Melee Strike Range with this weapon
--------
{ Prefix Modifier """" (Tier: 1) }
Greater Forgemark {D} Unscalable Value
{ Desecrated Prefix Modifier ""Shocking"" (Tier: 4) {D} Damage, Elemental, Lightning, Attack }
Adds 2(1-8) to 126(117-149) Lightning Damage
{ Crafted Prefix Modifier ""Razor-sharp"" (Tier: 3) {D} Damage, Physical, Attack }
Adds 22(21-32) to 44(36-54) Physical Damage
{ Suffix Modifier ""of Frenzy"" (Tier: 1) }
41(30-50)% chance when you gain a Frenzy Charge to gain an additional Frenzy Charge
".Replace("{D}", "\u2014"), gloves = @"Item Class: Gloves
Rarity: Rare
Rapture Touch
Ornate Mitts
--------
Armour: 171
--------
Requires: Level 70, 87 Str
--------
Item Level: 82
--------
{ Prefix Modifier ""Opalescent"" (Tier: 3) {D} Mana }
+87(80-89) to maximum Mana
{ Suffix Modifier ""of Haast"" (Tier: 1) {D} Elemental, Cold, Resistance }
+43(41-45)% to Cold Resistance
{ Suffix Modifier ""of the Vampire"" (Tier: 1) {D} Life, Physical, Attack }
Leech 9.41(9-9.9)% of Physical Attack Damage as Life
{ Suffix Modifier ""of the Titan"" (Tier: 1) {D} Attribute }
+32(31-33) to Strength
{ Prefix Modifier ""Veiled"" }
Desecrated Prefix
".Replace("{D}", "\u2014");
            CraftShot blade = CraftShot.Read(sword, mods, day), mitts = CraftShot.Read(gloves, mods, day);
            Check(blade.Kind == mods.KindOf("Two Hand Swords", "Greatsword", "") && blade.Mods.Count == 4 && blade.Mods[0] == "P T1 Greater Forgemark" && blade.Mods[1] == "P T4 Adds 2 to 126 Lightning Damage (desecrated)" && blade.Mods[2] == "P T3 Adds 22 to 44 Physical Damage (crafted)" && blade.Mods[3].StartsWith("S T1 41% chance"), "a marked sword: " + string.Join("; ", blade.Mods.ToArray()));
            Check(mitts.Mods.Count == 5 && mitts.Mods[4] == "P Desecrated Prefix (unrevealed desecrated)" && CraftFit.Line.Of(mitts.Mods[4]).Hidden && mitts.Mods[0] == "P T3 +87 to maximum Mana", "gloves with a hidden modifier: " + string.Join("; ", mitts.Mods.ToArray()));
            string veil = "{ Prefix Modifier \"Veiled\" }", open = "{ Desecrated Prefix Modifier \"Hale\" (Tier: 9) }", mark = "{ Prefix Modifier \"\" (Tier: 1) }", life3 = "+25(20-29) to maximum Life";
            CraftShot bare = CraftShot.Read(gloves.Substring(0, gloves.IndexOf(veil)), mods, day), shown = CraftShot.Read(gloves.Replace(veil, open).Replace("Desecrated Prefix" + gloves.Substring(gloves.Length - (gloves.EndsWith("\r\n") ? 2 : 1)), life3 + "\n"), mods, day);
            gives("a bone on gloves", fits(bare, mitts), "Gnawed Rib; Preserved Rib; Ancient Rib");
            gives("revealed at the Well of Souls", fits(mitts, shown), "Revealed at the Well of Souls");
            CraftShot plain = CraftShot.Read(sword.Replace(mark, "{ Prefix Modifier \"Heavy\" (Tier: 8) }").Replace("Greater Forgemark \u2014 Unscalable Value", "45(40-49)% increased Physical Damage"), mods, day);
            gives("a Greater Forgemark on a sword", fits(plain, blade), "Sanguine Iron");
            CraftShot fireSword = CraftShot.Read(sword.Replace(mark, "{ Prefix Modifier \"x\" (Tier: 3) }").Replace("Greater Forgemark \u2014 Unscalable Value", "Adds 40 to 60 Fire Damage"), mods, day), chaosSword = CraftShot.Read(fireSword.Text.Replace("40 to 60 Fire", "30 to 50 Chaos"), mods, day);
            Check(fits(fireSword, chaosSword).Ways[0].Uses[0].Name == "Betrayal of Aldur" && fits(fireSword, chaosSword).Ways[0].Likely, "fits: a rune that turns the elements of a weapon = " + names(fits(fireSword, chaosSword)));
            gives("the mark is reforged", fits(blade, plain), "Reforged");

            // anoints
            {
                mats.Anoints = ser.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText("anoints.json", Encoding.UTF8));
                Check(mats.Anoints.Count > 900 && mats.Anoints.All(a => mats.Liquids(a.Key).Count == a.Value.Count && mats.Liquids(a.Key).All(l => l.Count == 3)), mats.Anoints.Count + " anoints, and every liquid is a material");
                Func<string, string, string, string, CraftShot> torc = (skill, top, stat, end) => CraftShot.Read("Item Class: Amulets\r\nRarity: Rare\r\nDemon Torc\r\nAmber Amulet\r\n--------\r\n" + top + "Item Level: 78\r\n--------\r\n" + (skill.Length > 0 ? skill + "\r\n--------\r\n" : "") + "{ Implicit Modifier }\r\n+15(10-15) to Strength\r\n--------\r\n" + Block("Prefix", 3, stat) + end, mods, day);
                const string hp = "+111(100-119) to maximum Life", rage = "Allocates Bestial Rage", liquids = "Diluted Liquid Ire + Liquid Disgust + Concentrated Liquid Fear";
                CraftShot clean = torc("", "", hp, ""), raging = torc(rage + " (enchant)", "", hp, "");
                gives("Freud's anoint", fits(clean, raging), liquids);
                Check(!fits(clean, raging).Ways[0].Several && fits(clean, raging).Short() == "anoint Bestial Rage", "it is filled in by itself: " + fits(clean, raging).Short());
                gives("an anoint with a header line", fits(clean, torc("{ Enchant Modifier }\r\n" + rage, "", hp, "")), liquids);
                gives("another anoint in its place", fits(torc("Allocates Acceleration (enchant)", "", hp, ""), raging), liquids);
                gives("the same item with a new price note", fits(clean, torc(rage, "", hp, "--------\r\nNote: ~price 110 divine\r\n")), liquids);
                gives("a corrupted amulet", fits(torc("", "", hp, "--------\r\nCorrupted\r\n"), torc(rage, "", hp, "--------\r\nCorrupted\r\n")), liquids);
                CraftFit twice = fits(clean, torc("Allocates Adaptable Assault (enchant)", "", hp, ""));
                Check(twice.Ways.Count == 1 && twice.Ways[0].Uses.Count == 2 && twice.Ways[0].Uses[0].Count == 2, "a liquid that is needed twice: " + names(twice));
                gives("two skills with one name", fits(clean, torc("Allocates Devastation (enchant)", "", hp, "")), "Liquid Paranoia + Liquid Envy + Liquid Despair; 2 x Diluted Liquid Ire + Liquid Despair");
                CraftFit strange = fits(clean, torc("Allocates Not a Skill (enchant)", "", hp, ""));
                Check(strange.Ways.Count == 0 && strange.NoRecipe == "Not a Skill", "an unknown skill is asked, not guessed");
                CraftFit mixed = fits(clean, torc(rage, "", "+105(100-119) to maximum Life", ""));
                Check(mixed.Ways.Count == 1 && mixed.Ways[0].Several && mixed.Ways[0].Uses[0].Name == "Divine Orb" && mixed.Ways[0].Uses.Count == 4, "an anoint and new values in one step: " + names(mixed));
                Check(fits(raging, clean).Anoint.Count == 0 && fits(raging, raging).Ways.Count == 0, "no new anoint, no liquids");
            }

            // the omen belongs to the reveal
            {
                Material bone = mats.Named("Preserved Rib"), echo = mats.Get(CraftUse.Echo);
                Check(echo != null && echo.Name == "Omen of Abyssal Echoes" && !fits(bare, mitts).Omens(new[] { use(bone) }).Contains(echo) && fits(bare, mitts).Omens(new[] { use(bone) }).Count > 0, "the bone does not offer the omen of the reveal");
                Check(fits(bare, shown).Omens(new[] { use(bone) }).Contains(echo), "but it does when the modifier was revealed in the same step");
                Func<CraftRecord> made = () => new CraftRecord { First = bare, Steps = { new CraftStep { After = mitts, Uses = { at(bone, 1, 1) } }, new CraftStep { After = shown, Uses = { new CraftUse { Id = Materials.OtherId, Name = CraftUse.Reveal, Free = true } } } } };
                CraftRecord x = made(); CraftStep rev = x.Steps[1];
                Check(rev.IsReveal() && x.AsksEcho(rev) && !x.AsksEcho(x.Steps[0]) && x.EchoElsewhere(rev) == null, "a reveal asks");
                rev.NoEcho = true; Check(!x.AsksEcho(rev) && !ser.Deserialize<CraftRecord>(ser.Serialize(x)).AsksEcho(x.Steps[1]), "no is an answer, also after saving");
                x = made(); x.Steps.Add(new CraftStep { Uses = { at(echo, 2.88, 1) } }); rev = x.Steps[1];
                double was = x.Spent();
                Check(x.EchoElsewhere(rev) == x.Steps[2] && !x.AsksEcho(rev), "the omen as its own step after the reveal");
                x.MoveEcho(rev);
                Check(x.Steps.Count == 2 && rev.HasEcho() && Near(x.Spent(), was) && Near(rev.Cost(), 2.88) && !x.AsksEcho(rev) && x.EchoElsewhere(rev) == null, "moved with its price, and counted once");
                x = made(); x.Steps[0].Uses.Add(at(echo, 2, 1)); was = x.Spent(); rev = x.Steps[1];
                Check(x.EchoElsewhere(rev) == x.Steps[0], "the omen with the bone"); x.MoveEcho(rev);
                Check(x.Steps.Count == 2 && x.Steps[0].Uses.Count == 1 && rev.HasEcho() && Near(x.Spent(), was), "the bone stays");
                x = made(); x.Steps.Add(new CraftStep { Uses = { at(bone, 1, 1), at(echo, 2, 1) } });
                Check(x.EchoElsewhere(x.Steps[1]) == null, "the omen of the next bone is not taken");
            }

            var rolling = new CraftRecord { RollCount = 5 }; rolling.Log(new List<CraftUse> { at(annul, 0.3, 1) }, day);
            Check(rolling.Number(rolling.Steps[0]) == 2 && new CraftRecord { Steps = { new CraftStep { Uses = { new CraftUse { Free = true } } } } }.NoPrice() == 0, "rolling is step 1, and a free step needs no price");

            // the summary: every modifier keeps its place, the file has no note and no price unless wanted
            {
                Func<string, string, string, CraftShot> snap = (rarity, stats, m) => CraftShot.Read("Item Class: Amulets\nRarity: " + rarity + "\n" + (rarity == "Rare" ? "Dusk Loop\n" : "") + "Solar Amulet\n--------\n" + stats + "Item Level: 82\n--------\n" + m + "--------\nNote: ~price 320 divine\n", mods, day);
                string p1 = Block("Prefix", 3, "+124 to maximum Life"), p2 = Block("Prefix", 2, "+45 to Spirit"), s1 = Block("Suffix", 1, "+3 to Level of all Projectile Skills"), s2 = Block("Suffix", 4, "+22% to Cold Resistance"), p1b = Block("Prefix", 3, "+130 to maximum Life"), s3 = Block("Suffix", 1, "39% increased Critical Damage Bonus");
                var sr = new CraftRecord { Name = "Solar Amulet", Kind = "Amulet", Cost = 10, Note = "secret", Status = CraftRecord.ForSale, Worth = 320, First = snap("Rare", "", p1 + p2 + s1 + s2) };
                Action<CraftShot, double> add = (x, cost) => sr.Steps.Add(new CraftStep { After = x, Uses = { at(annul, cost, 1) } });
                add(snap("Rare", "", p2 + s1 + s2), 1); add(snap("Rare", "", p2 + s1 + s3), 2); add(null, 3); add(snap("Rare", "", p2 + p1 + s1 + s3), 4); add(snap("Rare", "", p2 + p1b + s1 + s3), 5); add(snap("Rare", "Quality (Life Modifiers): +20%\n--------\n", p2 + p1b + s1 + s3), 6);
                Story st = Story.Of(sr, mods);
                Check(string.Join("; ", st.Steps.Select(x => x.Title).ToArray()) == "The starting item; Remove a prefix; Swap a suffix; Not saved in the game; Add a prefix; New values; Change the quality", "summary titles: " + string.Join("; ", st.Steps.Select(x => x.Title).ToArray()));
                Check(st.Steps.All(x => x.Prefix.Count == 3 && x.Suffix.Count == 3) && st.Steps[1].Prefix[0].Mark == Mark.Gone && st.Steps[1].Prefix[1].Now.Text.Contains("Spirit") && st.Steps[2].Prefix[0].Mark == Mark.Empty && st.Steps[4].Prefix[0].Mark == Mark.New && st.Steps[5].Prefix[0].Mark == Mark.Changed && st.Steps[5].Prefix[0].Was.Text.Contains("124"), "a modifier keeps its place, a new one takes a free one");
                Check(st.Steps[2].Suffix[1].Mark == Mark.New && st.Steps[2].Suffix[1].Was.Text.Contains("Cold") && !st.Steps[3].Seen && st.Steps[3].Suffix.All(x => x.Mark == Mark.Same || x.Mark == Mark.Empty), "the new one says what it replaced; a step without F7 shows the item before");
                Check(Near(st.Last.Total, 31) && Near(st.Last.Total, sr.Spent()) && st.Last.Stats.Count == 1 && st.Last.Stats[0].Changed && st.Last.Stats[0].Value == "+20%" && st.Steps[0].Stats[0].Value == "", "running cost and quality");
                string file = StoryFile.Write(sr, true, false), noCosts = StoryFile.Write(sr, false, true);
                StoryFile f1 = StoryFile.Read(file), f2 = StoryFile.Read(noCosts);
                Check(!file.Contains("secret") && !file.Contains("320") && f1 != null && f1.Craft.Worth == 0 && Near(f1.Craft.Spent(), 31) && f1.Craft.Steps[0].After.Text.Contains("Spirit"), "shared file: no note, no price, not even the one in the item text");
                Check(!noCosts.Contains("secret") && f2 != null && f2.Craft.Worth == 320 && f2.Craft.Spent() == 0 && noCosts.Contains("~price"), "shared file without costs, with the price");
                Check(StoryFile.Read(null) == null && StoryFile.Read("") == null && StoryFile.Read("{}") == null && StoryFile.Read("[1,2") == null && StoryFile.Read("{\"App\":\"AutoCraft craft\",\"Craft\":{\"Steps\":[null]}}") == null, "other files are refused");
                StoryFile odd = StoryFile.Read("{\"App\":\"AutoCraft craft\",\"Costs\":true,\"Craft\":{\"Name\":null,\"Cost\":-5,\"Steps\":[null,{\"Uses\":[null,{\"Id\":null,\"Count\":-3,\"Each\":1e99}],\"After\":{\"Mods\":[null,\"x\"],\"Text\":null}},{\"Uses\":null}]}}");
                Check(odd != null && odd.Craft.Steps.Count == 2 && odd.Craft.Spent() == 0 && odd.Craft.Steps[0].Uses[0].Count == 1 && Story.Of(odd.Craft, mods).Steps.Count == 3, "a file made by hand cannot break the app");
                // a catalyst: the game copies +3, and shows +4 from 34% on
                {
                    string melee = Block("Suffix", 1, "+3 to Level of all Melee Skills"), venom = Block("Suffix", 1, "+27% to Chaos Resistance"), regen = Block("Suffix", 1, "33(29.1-33) Life Regeneration per second");
                    Func<string, string, string, string> shows = (stats, m, find) => mods.Rolls("Amulet", snap("Rare", stats, m).Text).First(o => o.Text.Contains(find)).Seen;
                    Func<string, int, string> q = (type, n) => "Quality (" + type + " Modifiers): +" + n + "% (augmented)\n--------\n";
                    Check(shows(q("Attack", 33), melee, "Melee").StartsWith("+3 ") && shows(q("Attack", 34), melee, "Melee").StartsWith("+4 ") && shows(q("Attack", 35), melee + venom, "Chaos") == "+27% to Chaos Resistance", "quality lifts only its own kind, rounded down");
                    Check(shows(q("Life", 20), p1 + melee, "Life").StartsWith("+148 ") && shows(q("Life", 20), p1 + melee, "Melee").StartsWith("+3 ") && shows(q("Life", 35), regen, "Regen").StartsWith("44.5 "), "life quality: " + shows(q("Life", 20), p1, "Life") + ", " + shows(q("Life", 35), regen, "Regen"));
                    string es = Block("Prefix", 1, "50% increased maximum Energy Shield");
                    Check(new[] { "Defence", "Defences", "Armour, Evasion and Energy Shield" }.All(k => shows(q(k, 20), es + p1, "Energy").StartsWith("60%") && shows(q(k, 20), es + p1, "Life").StartsWith("+124 ")) && shows(q("Attack", 20), es, "Energy").StartsWith("50%") && shows("Quality: +20%\n--------\n", p1, "Life").StartsWith("+124 "), "defence quality, and normal quality");
                    string told = melee.Replace(" }", " \u2014 Attack \u2014 35% Increased }"), not = p1.Replace(" }", " \u2014 Life }");
                    Check(shows(q("Attack", 35), told + not, "Melee").StartsWith("+4 ") && shows(q("Attack", 35), told + not, "Life").StartsWith("+124 "), "the game's own word on what quality adds");
                    JewelItem im = JewelItem.Parse("Item Class: Amulets\nRarity: Rare\nA\nAmber Amulet\n--------\n" + q("Attribute", 20) + "Item Level: 82\n--------\n{ Implicit Modifier \u2014 Attribute }\n+15(10-15) to Strength\n--------\n", mods);
                    Check(im.Fixed[0] == "+15 to Strength" && im.FixedShown[0] == "+18 to Strength", "an implicit with quality: " + im.FixedShown[0]);
                    var braid = new CraftRecord { Name = "Solar Amulet", Kind = "Amulet", First = snap("Rare", "", p1 + melee) };
                    braid.Steps.Add(new CraftStep { After = snap("Rare", q("Attack", 35), p1 + melee), Uses = { at(annul, 1, 1) } }); braid.Steps.Add(new CraftStep { After = snap("Rare", q("Attack", 35), p1 + melee + venom), Uses = { at(annul, 1, 1) } });
                    foreach (Story b in new[] { Story.Of(braid, mods), Story.Of(StoryFile.Read(StoryFile.Write(braid, true, true)).Craft, mods) })
                        Check(b.Steps[1].Title == "Change the quality" && b.Steps[1].Suffix[0].Mark == Mark.Changed && b.Steps[1].Suffix[0].Was.Text.StartsWith("+3 ") && b.Last.Suffix[0].Mark == Mark.Same && b.Last.Suffix[0].Now.Text.StartsWith("+4 ") && b.Steps[1].Prefix[0].Mark == Mark.Same, "the summary shows +4 and where it came from");
                }
                var rolledOne = new CraftRecord { Name = "Solar Amulet", Kind = "Amulet", RollCount = 74, RollCost = 4, RollOrb = "Chaos Orb", First = snap("Rare", "", p1 + s1) };
                Story ro = Story.Of(rolledOne, mods);
                Check(ro.Steps.Count == 2 && ro.Steps[1].Label == "Step 1 of 1" && ro.Steps[1].Prefix[0].Mark == Mark.New && ro.Steps[0].Prefix.All(x => x.Mark == Mark.Empty), "rolling is step 1 of the summary");
            }

            // the GIF is written here; that Windows can read one is checked with the pictures of the pages
            using (FileStream g = File.Create("test.gif"))
            {
                const int W = 320, H = 200;
                var gif = new GifWriter(g, W, H);
                for (int n = 0; n < 4; n++)
                {
                    var px = new byte[W * H * 4];
                    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int o = (y * W + x) * 4; bool box = n > 0 && n < 3 && x >= 50 * n && x < 50 * n + 60 && y > 40 && y < 90; px[o] = (byte)(box ? 40 : (x * 7 + y * 13) % 256); px[o + 1] = (byte)(box ? 200 : y); px[o + 2] = (byte)(box ? 60 * n : x * 255 / W); }
                    gif.Add(px, n == 3 ? 1000 : 200);
                }
                gif.End();
            }
            Check(new FileInfo("test.gif").Length > 1000, "a GIF was written");

            // totals
            var log = new List<CraftRecord> { new CraftRecord { Cost = 2, Worth = 10, Status = CraftRecord.Sold }, new CraftRecord { Cost = 3, Worth = 9, Status = CraftRecord.Failed }, new CraftRecord { Cost = 4, Worth = 20, Status = CraftRecord.ForSale }, new CraftRecord { Cost = 5 }, new CraftRecord { Cost = 6, Status = CraftRecord.Kept }, new CraftRecord { Cost = 7, Status = CraftRecord.Sold } };
            CraftTotals t = CraftTotals.Of(log);
            Check(Near(t.Profit, 5) && t.Sold == 2 && t.Failed == 1 && t.NoWorth == 1 && Near(t.SpentOpen, 9) && Near(t.Asking, 20), "profit = 10 - 2 sold, - 3 failed; the rest is not counted");
            Check(Near(t.Hope, 16) && Near(new CraftRecord { Cost = 10, RollCost = 3, Steps = { new CraftStep { Uses = { at(annul, 0.5, 2) } } } }.StepCost(), 4), "for sale: 20 - 4 if it sells; the steps cost 4 without the item");

            // folders
            var folders = new List<CraftFolder>();
            var mineNow = new CraftRecord { League = "New" }; var past = new CraftRecord { League = "Old" };
            CraftFolder home = CraftFolder.Of(mineNow, folders);
            Check(home.Name == "New" && home.IsHome() && CraftFolder.Of(past, folders).Name == "Old" && CraftFolder.Of(mineNow, folders) == home && folders.Count == 2, "items without a folder are in the one of their league");
            CraftFolder session = CraftFolder.Make("Session", "New", folders);
            mineNow.Folder = past.Folder = session.Id;
            Check(CraftFolder.Of(mineNow, folders) == session && CraftFolder.Of(past, folders) == session && string.Join(",", CraftFolder.Sorted(folders, "New").Select(x => x.Name).ToArray()) == "New,Session,Old", "moved, and this league stands first");
            var saved = ser.Deserialize<List<CraftFolder>>(ser.Serialize(folders)); var again = ser.Deserialize<CraftRecord>(ser.Serialize(mineNow));
            Check(saved.Count == 3 && CraftFolder.Of(again, saved).Name == "Session", "folders survive saving");
            folders.Remove(session);
            Check(CraftFolder.Of(mineNow, folders) == home && CraftFolder.Of(past, folders).Name == "Old", "a deleted folder gives its items back to their leagues");
            string before = "[{\"Start\":\"2026-12-30T10:00:00\",\"Name\":\"Heavy Belt\",\"League\":\"New\",\"Cost\":2}]";
            Check(CraftFolder.Of(ser.Deserialize<List<CraftRecord>>(before)[0], folders) == home, "a log from an older version");
            Check(Near(t.Spent, 27), "everything spent");

            // modifier levels
            Func<string, int> level = m => lib.LevelOf("Amulet", mods.Rolls("Amulet", m)[0], mods);
            Check(level("{ Prefix Modifier \"Virile\" (Tier: 2) }\n+124(120-139) to maximum Life") == 54, "the level of a tier");
            Check(level("{ Crafted Prefix Modifier \"x\" (Tier: 1) }\n+20% to Maximum Quality") == 72 && level("{ Desecrated Suffix Modifier \"of Ulaman\" (Tier: 1) }\n+15(13-17)% to Lightning and Chaos Resistances") == 65, "levels of essences and desecrated modifiers");
            Check(lib.LevelOf("Amulet", new JewelRoll { IsPrefix = true, Tier = 2, Text = "+124 to maximum Life" }, mods) == 54 && level("{ Suffix Modifier \"x\" (Tier: 1) }\n+5 to Nothing Known") == 0, "a rolled item without its text, and an unknown modifier");

            Func<string[], string> whittled = l => { List<JewelRoll> w = lib.Whittled("Amulet", l.SelectMany(m => mods.Rolls("Amulet", m)), mods); return w == null ? "?" : string.Join(", ", w.Select(m => m.Text).ToArray()); };
            string life54 = "{ Prefix Modifier \"Virile\" (Tier: 2) }\n+124(120-139) to maximum Life", fire12 = "{ Suffix Modifier \"x\" (Tier: 7) }\n+12(11-15)% to Fire Resistance", quality72 = "{ Crafted Prefix Modifier \"x\" (Tier: 1) }\n+20% to Maximum Quality";
            Check(whittled(new[] { life54, quality72 }) == "+124 to maximum Life" && whittled(new[] { life54, fire12, quality72 }).StartsWith("+12%"), "Whittling takes the lowest level: " + whittled(new[] { life54, fire12, quality72 }));
            Check(whittled(new[] { life54, "{ Prefix Modifier \"x\" (Tier: 1) }\n+50(47-50) to Spirit", quality72 }) == "+124 to maximum Life, +50 to Spirit", "the same level: one of them by chance");
            Check(whittled(new[] { life54, fire12.Replace("{ ", "{ Fractured ") }) == "+124 to maximum Life", "a fractured modifier stays");
            Check(whittled(new[] { life54, "{ Suffix Modifier \"x\" (Tier: 1) }\n+5 to Nothing Known" }) == "?", "an unknown level: no mark");
            Check(whittled(new[] { life54, fire12, "{ Suffix Modifier \"x\" (Tier: 1) }\n+31(31-33) to Strength" }).StartsWith("+12%"), "tier and level are not the same");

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
