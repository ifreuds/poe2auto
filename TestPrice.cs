// Console test for the price check: from a copied item to the search on the trade site. Not part of AutoCraft.exe.
// Build: see .github/workflows/build.yml.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class PriceTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }

        static JewelMods mods;
        static TradeStats stats;
        static readonly JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        const string Fire = "3372524247", Cold = "4220027924", Lightning = "1671376347";

        static string Block(string affix, int tier, string line) { return "{ " + affix + " Modifier \"x\" (Tier: " + tier + ") }\r\n" + line + "\r\n"; }
        static PriceSearch Read(string itemClass, string name, params string[] blocks)
        {
            PriceSearch s = PriceSearch.Of("Item Class: " + itemClass + "\r\nRarity: Rare\r\nTest Name\r\n" + name + "\r\n--------\r\nItem Level: 82\r\n--------\r\n" + string.Concat(blocks), mods, stats, new List<string>()).With(stats);
            foreach (PriceRow r in s.Rows) r.On = true;
            return s;
        }

        static string Json(PriceSearch s) { return ser.Serialize(s.Query()); }

        // ---- a tiny trade site: does a listing fit the search? A listing is "explicit.stat_1" -> value. ----
        static bool Fits(PriceSearch s, Dictionary<string, double> listing)
        {
            var q = (Dictionary<string, object>)ser.DeserializeObject(Json(s));
            foreach (Dictionary<string, object> g in (object[])q["stats"])
            {
                var f = ((object[])g["filters"]).Cast<Dictionary<string, object>>().ToList();
                if ((string)g["type"] == "weight")
                {
                    double sum = f.Sum(x => { double v; return listing.TryGetValue((string)x["id"], out v) ? v * Convert.ToDouble(((Dictionary<string, object>)x["value"])["weight"]) : 0; });
                    if (sum < Convert.ToDouble(((Dictionary<string, object>)g["value"])["min"])) return false;
                    continue;
                }
                int hits = f.Count(x =>
                {
                    double v;
                    if (!listing.TryGetValue((string)x["id"], out v)) return false;
                    if (!x.ContainsKey("value")) return true;
                    var r = (Dictionary<string, object>)x["value"];
                    return (!r.ContainsKey("min") || v >= Convert.ToDouble(r["min"])) && (!r.ContainsKey("max") || v <= Convert.ToDouble(r["max"]));
                });
                int need = (string)g["type"] == "and" ? f.Count : Convert.ToInt32(((Dictionary<string, object>)g["value"])["min"]);
                if (hits < need) return false;
            }
            return true;
        }
        static Dictionary<string, double> Has(params object[] idsAndValues)
        {
            var d = new Dictionary<string, double>();
            for (int i = 0; i < idsAndValues.Length; i += 2)
            {
                // the site has a fractured (F) or desecrated (D) modifier as an explicit one too; P, Q = the site's own totals, elemental and chaos
                string id = (string)idsAndValues[i], stat = "stat_" + id.Substring(1);
                double v = Convert.ToDouble(idsAndValues[i + 1]);
                if (id == "P" || id == "Q") { d["pseudo.pseudo_total_" + (id == "P" ? "elemental" : "chaos") + "_resistance"] = v; continue; }
                d["explicit." + stat] = v;
                if (id[0] == 'F') d["fractured." + stat] = v;
                if (id[0] == 'D') d["desecrated." + stat] = v;
            }
            return d;
        }

        public static int Main()
        {
            mods = new JewelMods(ser.Deserialize<GearData>(File.ReadAllText("gear-data.json", Encoding.UTF8)));
            stats = new TradeStats(ser.Deserialize<Dictionary<string, string>>(File.ReadAllText("trade-stats.json", Encoding.UTF8)));

            List<string> none = mods.Kinds.SelectMany(k => mods.For(k.Id)).SelectMany(m => m.Text.Split(new[] { " / " }, StringSplitOptions.None)).Distinct().Where(l => stats.Find(l) == null).ToList();
            Check(stats.Count > 2000 && none.Count == 0, stats.Count + " texts of the trade site, gear lines without one: " + string.Join("; ", none.ToArray()));
            Check(stats.Find("+45(41-45)% to Fire Resistance").Ids.Single() == Fire && stats.Find("+#% to Cold Resistance").Ids.Single() == Cold && stats.Find("+#% to Lightning Resistance").Ids.Single() == Lightning, "the three resistances");
            Check(PriceSearch.Number("Adds 38 to 83 Physical Damage") == 60.5 && PriceSearch.Number("+45% to Fire Resistance") == 45 && PriceSearch.Number("+1.5% x") == 1.5, "the number the site compares");

            // one resistance, exact and similar
            PriceSearch s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"));
            PriceRow fire = s.Rows[0];
            Check(fire.Similar && !fire.ByTier && fire.Family.Count == 3 && fire.Any == "Any element" && fire.Lines[0].Min == 41, "a resistance: any element, by number, from " + fire.Lines[0].Min);
            Check(Fits(s, Has("E" + Cold, 41)) && Fits(s, Has("E" + Fire, 45)) && !Fits(s, Has("E" + Lightning, 40)), "41% of any element");
            fire.Similar = false;
            Check(Fits(s, Has("E" + Fire, 41)) && !Fits(s, Has("E" + Cold, 45)), "exact: only fire");
            s.SetAll(PriceSearch.ThisRoll);
            Check(!Fits(s, Has("E" + Fire, 44)) && Fits(s, Has("E" + Fire, 45)), "this roll: 45");
            s.SetAll(PriceSearch.AnyRoll);
            Check(Fits(s, Has("E" + Fire, 6)) && !Fits(s, Has("E" + Cold, 45)), "any roll");

            // two resistances: one listing must have two
            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Suffix", 5, "+22(21-25)% to Cold Resistance"));
            Check(Fits(s, Has("E" + Lightning, 43, "E" + Fire, 21)) && Fits(s, Has("E" + Lightning, 43, "E" + Fire, 44)), "41 and 21 of any two elements");
            Check(!Fits(s, Has("E" + Lightning, 45)) && !Fits(s, Has("E" + Lightning, 30, "E" + Fire, 30)), "one resistance never counts for two, and one must be 41");
            s.Rows[0].Similar = false;
            Check(Fits(s, Has("E" + Fire, 41, "E" + Lightning, 21)) && !Fits(s, Has("E" + Fire, 45)) && !Fits(s, Has("E" + Lightning, 45, "E" + Cold, 45)), "fire exact, the other of any element: fire does not count for both");

            // fractured
            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Fractured Suffix", 5, "+22(21-25)% to Cold Resistance"));
            Check(s.Rows[1].CanFracture && s.Rows[1].OnlyFractured && !s.Rows[0].CanFracture, "the fractured one is found");
            Check(Fits(s, Has("F" + Lightning, 25, "E" + Cold, 42)) && !Fits(s, Has("E" + Lightning, 25, "E" + Cold, 42)) && !Fits(s, Has("F" + Lightning, 45)), "fractured and of any element");
            Check(Fits(s, Has("F" + Lightning, 45, "E" + Cold, 41)) && !Fits(s, Has("F" + Lightning, 45, "E" + Cold, 40)), "the fractured one never counts for the other one too");
            s.Rows[1].OnlyFractured = false;
            Check(Fits(s, Has("F" + Lightning, 25, "E" + Cold, 42)) && Fits(s, Has("E" + Lightning, 25, "E" + Cold, 42)) && !Fits(s, Has("F" + Lightning, 45)), "fractured or not");
            s.Rows[1].Similar = false; s.Rows[1].OnlyFractured = true; s.Rows[0].On = false;
            Check(Json(s).Contains("\"type\":\"and\",\"filters\":[{\"id\":\"fractured.stat_" + Cold) && Fits(s, Has("F" + Cold, 21)), "a single exact one is a plain filter, easy to change on the site");

            // added damage: same tier, other numbers
            JewelMod hot = mods.For("Two-hand sword").First(m => m.Text == "Adds # to # Fire Damage"), phys = mods.For("Two-hand sword").First(m => m.Text == "Adds # to # Physical Damage"), bolt = mods.For("Two-hand sword").First(m => m.Text == "Adds # to # Lightning Damage"), ice = mods.For("Two-hand sword").First(m => m.Text == "Adds # to # Cold Damage");
            string idF = stats.Find(hot.Text).Ids[0], idP = stats.Find(phys.Text).Ids[0], idL = stats.Find(bolt.Text).Ids[0], idC = stats.Find(ice.Text).Ids[0];
            s = Read("Two Hand Swords", "Greatsword", Block("Fractured Prefix", 1, "Adds 38(34-51) to 83(58-86) Physical Damage"), Block("Prefix", 5, "Adds 39(36-49) to 67(54-74) Fire Damage"));
            Check(s.Rows.All(r => r.Similar && r.ByTier && r.Family.Count == 4 && r.Any == "Any damage type") && s.Rows[0].Tier == 1 && s.Rows[1].Tier == 5, "added damage goes by tier: " + string.Join(", ", s.Rows[1].Family.Select(m => m.Text + " " + PriceSearch.FloorOf(m, 5)).ToArray()));
            Check(PriceSearch.FloorOf(phys, 1) == 46 && PriceSearch.FloorOf(hot, 1) == 155, "T1 is 46 physical and 155 fire");
            Check(Fits(s, Has("F" + idL, PriceSearch.FloorOf(bolt, 1), "E" + idC, PriceSearch.FloorOf(ice, 5))) && !Fits(s, Has("F" + idL, PriceSearch.FloorOf(bolt, 2), "E" + idC, PriceSearch.FloorOf(ice, 5))), "T1 fractured lightning and T5 cold fit, T2 fractured does not");
            s.Rows[0].OnlyFractured = false;
            Check(Fits(s, Has("E" + idC, PriceSearch.FloorOf(ice, 1), "E" + idP, PriceSearch.FloorOf(phys, 5))) && !Fits(s, Has("E" + idC, 9999)) && !Fits(s, Has("E" + idC, PriceSearch.FloorOf(ice, 5), "E" + idP, PriceSearch.FloorOf(phys, 5))), "T1 and T5 of any two types, never one for two, never two T5");
            s.Rows[1].Tier = 1;
            Check(((object[])((Dictionary<string, object>)ser.DeserializeObject(Json(s)))["stats"]).Length == 1, "two of the same tier are one group on the site");

            // one modifier by itself, one tier lower
            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Suffix", 5, "+22(21-25)% to Cold Resistance"));
            s.Rows[0].Set(PriceSearch.OneLower);
            Check(s.Rows[0].Lines[0].Min == 36 && s.Rows[1].Lines[0].Min == 21 && s.Rows[0].Lower == 2, "one tier lower for one modifier only: " + s.Rows[0].Lines[0].Min);
            s.SetAll(PriceSearch.OneLower);
            Check(s.Rows[1].Lines[0].Min == 16 && s.Total.Min == 52, "one tier lower for all, the total too: " + s.Total.Min);

            // the total of the elemental resistances
            Check(PriceSearch.Elements("+45% to Fire Resistance") == 1 && PriceSearch.Elements("+12% to all Elemental Resistances") == 3 && PriceSearch.Elements("+9% to Fire and Chaos Resistances") == 1 && PriceSearch.Elements("+9% to Chaos Resistance") == 0 && PriceSearch.Elements("+2% to Maximum Fire Resistance") == 0, "what counts for the total");
            string imp = "{ Implicit Modifier }\r\n+25(20-30)% to Cold Resistance\r\n--------\r\n";
            s = Read("Rings", "Sapphire Ring", imp, Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Suffix", 5, "+22(21-25)% to Lightning Resistance"));
            s.AsTotal = true;
            Check(s.Total.Fixed == 25 && s.Total.Min == 87 && s.Total.Of(PriceSearch.ThisRoll) == 92, "with the implicit: 41 + 21 + 25 = " + s.Total.Min);
            Check(Json(s).Contains("\"min\":87}") && Fits(s, Has("P", 87)) && !Fits(s, Has("P", 86)) && Fits(s, Has("P", 61, "Q", 13)) && !Json(s).Contains("stat_"), "the total replaces the single resistances, chaos counts double");
            s.Total.WithImplicit = false; s.Total.Set(PriceSearch.ThisTier);
            Check(s.Total.Min == 62 && Json(s).Contains("\"type\":\"weight\",\"value\":{\"min\":62}") && Json(s).Contains("explicit.stat_2901986750\",\"value\":{\"weight\":3}") && !Json(s).Contains("pseudo") && !Json(s).Contains("implicit.") && !Json(s).Contains("desecrated.") && !Json(s).Contains("fractured.") && !Json(s).Contains("crafted."), "without the implicit: a sum of the modifiers, 41 + 21 = " + s.Total.Min);
            s = Read("Rings", "Sapphire Ring", Block("Fractured Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Suffix", 5, "+22(21-25)% to Lightning Resistance"));
            s.AsTotal = true;
            Check(Json(s).Contains("pseudo_total") && Json(s).Contains("fractured.stat_" + Fire) && !Json(s).Contains("explicit.stat_"), "a fractured resistance can be asked for next to the total");
            Check(Read("Rings", "Sapphire Ring", Block("Prefix", 1, "+100 to maximum Life")).Total == null, "no resistance, no total");

            // two lines, a negative one, a crafted one, the type
            s = Read("Two Hand Swords", "Greatsword", Block("Suffix", 1, "+48(41-60) to Accuracy Rating\r\n15% increased Light Radius"), Block("Crafted Suffix", 1, "+3 to Level of all Attack Skills"), Block("Suffix", 1, "35% reduced Attribute Requirements"));
            Check(s.Rows.Count == 3 && s.Rows[0].Lines.Count == 2 && s.Rows[0].Lines[0].Min <= 48 && s.Rows[2].Lines[0].Stat.Minus && s.Unknown == 0, "two lines, a crafted and a reduced one: " + string.Join("; ", s.Rows[0].Lines.Select(x => x.Text + " from " + x.Min).ToArray()));
            Check(Json(s).Contains("\"max\":-") && Json(s).Contains("crafted.stat_") && Json(s).Contains("weapon.twosword") && !Json(s).Contains("\"type\":\"Greatsword\""), "reduced is a negative number, any two-hand sword");
            s.SameBase = true;
            Check(Json(s).Contains("\"type\":\"Greatsword\""), "only this base");
            // a magic item has its modifiers in the name
            s = PriceSearch.Of("Item Class: Rings\r\nRarity: Magic\r\nSapphire Ring of the Magma\r\n--------\r\nItem Level: 82\r\n--------\r\n" + Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), mods, stats, new[] { "suffix: +#% to @ resistance" });
            Check(s.Base != null && s.Base.Name == "Sapphire Ring" && s.Rows.Count == 1 && s.Rows[0].Family.Count == 3 && !s.Rows[0].Similar, "a magic ring, and \"only fire\" is remembered");
            s = PriceSearch.Of("Item Class: Rings\r\nRarity: Unique\r\nThe Test\r\nSapphire Ring\r\n--------\r\nItem Level: 82\r\n", mods, stats, new string[0]).With(stats);
            Check(Json(s).Contains("\"name\":\"The Test\"") && Json(s).Contains("\"type\":\"Sapphire Ring\"") && !Json(s).Contains("rarity"), "a unique item by its name");

            // a unique by what it rolled
            Func<string, string, string, string, PriceSearch> uniq = (cls, name, on, says) => PriceSearch.Of("Item Class: " + cls + "\r\nRarity: Unique\r\n" + name + "\r\n" + on + "\r\n--------\r\nLimited to: 1\r\nRadius: Small\r\n--------\r\nItem Level: 82\r\n--------\r\n" + says + "--------\r\nSome words about it.\r\n--------\r\nPlace into an allocated Jewel Socket on the Passive Skill Tree.\r\n--------\r\nCorrupted\r\n", mods, stats, new string[0]).With(stats);
            const string bond = "explicit.stat_2422708892|45202";
            foreach (string says in new[] { "{ Unique Modifier }\r\nPassives in Radius of Ancestral Bond() can be Allocated without being connected to your tree \u2014 Unscalable Value\r\n", "{ Unique Modifier }\r\nPassives in Radius of Ancestral Bond can be Allocated\r\nwithout being connected to your tree\r\n", "Passives in Radius of Ancestral Bond can be Allocated without being connected to your tree\r\n" })
            {
                s = uniq("Jewels", "From Nothing", "Diamond", says);
                Check(s.Rows.Count == 1 && s.Rows[0].On && s.Unknown == 0 && Json(s).Contains("{\"id\":\"" + bond + "\"}") && Json(s).Contains("\"name\":\"From Nothing\"") && Json(s).Contains("\"type\":\"Diamond\""), "From Nothing with its passive: " + Json(s));
            }
            Check(s.Key().Contains("ancestral bond") && Fits(s, Has("E2422708892|45202", 1.0)) && !Fits(s, Has("E2422708892|51749", 1.0)), "another passive is another price");
            s.Rows[0].On = false;
            Check(!Json(s).Contains("stat_"), "without the passive only the name");
            s = uniq("Jewels", "Megalomaniac", "Diamond", "Allocates Ruin (enchant)\r\nAllocates Devastation (enchant)\r\n");
            Check(s.Rows.Count == 2 && s.Rows.All(r => r.On) && Json(s).Contains("enchant.stat_2954116742|8483") && Json(s).Contains("enchant.stat_2954116742|1155") && Json(s).Contains("enchant.stat_2954116742|48006") && !Json(s).Contains("explicit"), "two passive skills, one of them a name that two have: " + Json(s));
            s = uniq("Jewels", "Undying Hate", "Timeless Jewel", "{ Unique Modifier }\r\nGlorifying the defilement of 5045(79-30977) souls in tribute to Kulemak\r\nPassives in radius are Conquered by the Abyssals\r\nDesecration makes this item unstable\r\n{ Unique Modifier }\r\nHistoric\r\n");
            Check(s.Rows.Count == 1 && s.Unknown == 0 && Json(s).Contains("{\"id\":\"explicit.stat_3418580811|25\"}"), "a timeless jewel by its name: " + Json(s));
            s.Rows[0].Set(PriceSearch.ThisRoll);
            Check(Json(s).Contains("\"value\":{\"min\":5045,\"max\":5045}"), "or by its number too");
            s = uniq("Jewels", "Against the Darkness", "Time-Lost Diamond", "{ Unique Modifier }\r\nSmall Passive Skills in Radius also grant 1% increased maximum Life\r\n{ Unique Modifier }\r\nNotable Passive Skills in Radius also grant +7(6-8) to Spirit\r\n");
            Check(s.Rows.Count == 2 && s.Unknown == 0 && s.Rows.All(r => r.On) && s.Rows[1].Note == "Rolls 6 to 8", "random modifiers of a unique jewel: " + Json(s));
            s = uniq("Jewels", "The Adorned", "Diamond", "{ Unique Modifier }\r\n73(0-100)% increased Effect of Jewel Socket Passive Skills containing Corrupted Magic Jewels\r\n");
            Check(s.Rows.Count == 1 && Json(s).Contains("\"value\":{\"min\":73}"), "the only roll makes the price: " + Json(s));
            s = uniq("Rings", "The Test", "Sapphire Ring", "{ Implicit Modifier }\r\n+25(20-30)% to Cold Resistance\r\n--------\r\n{ Unique Modifier }\r\n+45(40-50) to maximum Life\r\n{ Unique Modifier }\r\n+20% to Fire Resistance\r\n{ Desecrated Suffix Modifier \"x\" (Tier: 1) }\r\n+45(41-45)% to Lightning Resistance\r\n");
            Check(s.Rows.Count == 2 && !s.Rows[0].On && s.Rows[1].On && s.Total == null && Json(s).Contains(Lightning) && !Json(s).Contains(Cold), "a unique ring: its rolls are off, an added modifier is on: " + Json(s));
            s.Rows[0].On = true; s.Rows[0].Set(PriceSearch.ThisRoll);
            Check(Json(s).Contains("\"value\":{\"min\":45}"), "and a roll can be asked for");

            // sockets: one more than normal makes the price
            Func<string, string, string, PriceSearch> holes = (cls, on, sockets) => PriceSearch.Of("Item Class: " + cls + "\r\nRarity: Rare\r\nTest Name\r\n" + on + "\r\n--------\r\nSockets: " + sockets + " \r\n--------\r\nItem Level: 82\r\n--------\r\n" + Block("Prefix", 1, "+100 to maximum Life"), mods, stats, new string[0]).With(stats);
            s = holes("Helmets", "Fierce Greathelm", "S S");
            Check(Json(s).Contains("\"equipment_filters\":{\"filters\":{\"rune_sockets\":{\"min\":2}},\"disabled\":false}") && s.Key().Contains("Sockets 2"), "two sockets on a helmet: " + Json(s));
            s.SetAll(PriceSearch.AnyRoll);
            Check(Json(s).Contains("\"rune_sockets\":{\"min\":2}"), "any roll leaves the sockets alone");
            Check(!Json(holes("Helmets", "Fierce Greathelm", "S")).Contains("rune_sockets") && !Json(holes("Body Armours", "Full Plate", "S S")).Contains("rune_sockets") && Json(holes("Body Armours", "Full Plate", "S S S")).Contains("\"rune_sockets\":{\"min\":3}"), "the normal number is not asked for");
            s.SameCorrupted = true;
            Check(Json(s).Contains("\"corrupted\":{\"option\":\"false\"}"), "only ones that are not corrupted");
            s = PriceSearch.Of("Item Class: Helmets\r\nRarity: Unique\r\nBlood Price\r\nFierce Greathelm\r\n--------\r\nSockets: S S \r\n--------\r\nItem Level: 81\r\n--------\r\n{ Unique Modifier }\r\n74(80-100)% increased Armour\r\n{ Unique Modifier }\r\n+200(180-220) to maximum Life\r\n{ Unique Modifier }\r\nBlood Magic\r\n--------\r\nCorrupted\r\n", mods, stats, new string[0]).With(stats);
            Check(s.Rows.Count == 3 && s.Rows.All(r => !r.On) && s.Rows[0].Note == "Rolls 80 to 100, changed by corruption" && s.Rows[1].Note == "Rolls 180 to 220" && s.Rows[2].Note == "Unique modifier" && Json(s).Contains("\"rune_sockets\":{\"min\":2}") && !Json(s).Contains("stat_"), "a corrupted unique with two sockets: " + Json(s));

            // a catalyst: the game copies +3 and shows +4
            Func<string, int, string, PriceSearch> rich = (type, n, blocks) => PriceSearch.Of("Item Class: Amulets\r\nRarity: Rare\r\nSpirit Collar\r\nAmber Amulet\r\n--------\r\nQuality (" + type + " Modifiers): +" + n + "% (augmented)\r\n--------\r\nItem Level: 82\r\n--------\r\n" + blocks, mods, stats, new string[0]).With(stats);
            s = rich("Attack", 34, Block("Suffix", 1, "+3 to Level of all Melee Skills") + Block("Prefix", 2, "+139(120-149) to maximum Life"));
            PriceRow melee = s.Rows[0], life = s.Rows[1];
            Check(s.HasQuality && melee.Lines[0].Min == 4 && melee.OwnTier == 1 && life.Lines[0].Value == 139 && life.Lines[0].Min < 139 && s.Asked().Any(a => a.StartsWith("+4 ")), "quality makes +4 of +3, and leaves life alone: " + Json(s));
            s.SetAll(PriceSearch.ThisRoll);
            Check(melee.Lines[0].Min == 4, "this roll is the one with quality too");
            s.SetQuality(false);
            Check(melee.Lines[0].Min == 3 && melee.Way == PriceSearch.ThisRoll && s.Asked().Any(a => a.StartsWith("+3 ")), "without it +3");
            Check(rich("Attack", 33, Block("Suffix", 1, "+3 to Level of all Melee Skills")).Rows[0].Lines[0].Min == 3, "33% is not enough for +4");
            s = rich("Life", 20, Block("Prefix", 2, "+139(120-149) to maximum Life"));
            double low = s.Rows[0].Lines[0].Min; s.SetQuality(false);
            Check(s.Rows[0].Lines[0].Min > 0 && low == Math.Floor(s.Rows[0].Lines[0].Min * 1.2), "the lowest roll of the tier gets the quality too: " + s.Rows[0].Lines[0].Min + ", " + low);
            Check(!Read("Amulets", "Amber Amulet", Block("Suffix", 1, "+3 to Level of all Melee Skills")).HasQuality, "no catalyst, no choice");

            // local or global: the same text, another id
            Func<string, string, string, string> asks = (cls, on, line) => { PriceSearch q = Read(cls, on, Block("Prefix", 1, line)); foreach (PriceRow r in q.Rows) r.On = true; return Json(q); };
            Check(asks("Boots", "Vaal Greaves", "98% increased Armour").Contains("explicit.stat_1062208444") && asks("Amulets", "Gold Amulet", "30% increased Armour").Contains("explicit.stat_2866361420"), "increased armour on boots is local, on an amulet global");
            Check(stats.Find("+#% to Fire Resistance", "Boots").Ids.Single() == Fire && stats.Find("#% increased Attack Speed", "Gloves").Ids.Single() == "681332047" && stats.Find("#% increased Attack Speed", "Bows").Ids.Single() == "210067635", "attack speed: global on gloves, local on a bow");
            Check(stats.Find("+# to Accuracy Rating", "Rings").Ids.Single() == "803737631" && stats.Find("+# to Accuracy Rating", "Spears").Ids.Single() == "691932474" && stats.Find("+# to maximum Energy Shield", "Foci").Ids.Single() == "4052037485" && stats.Find("+# to Evasion Rating", "Helmets").Ids.Single() == "53045048", "accuracy, energy shield and evasion too");

            // armour: 268 base, 98% increased, a rune with 20% more of it, no quality yet
            string greaves = "Item Class: Boots\r\nRarity: Rare\r\nTest Name\r\nVaal Greaves\r\n--------\r\n{Q}Armour: {A} (augmented)\r\n--------\r\nItem Level: 80\r\n--------\r\n20% increased Armour, Evasion and Energy Shield (rune)\r\n--------\r\n" + Block("Prefix", 1, "98(92-100)% increased Armour") + Block("Suffix", 1, "+26(24-27)% to Chaos Resistance");
            s = PriceSearch.Of(greaves.Replace("{Q}", "").Replace("{A}", "584"), mods, stats, new List<string>()).With(stats);
            Check(s.Values.Count == 1 && s.Values[0].On && Math.Abs(s.Values[0].At(PriceSearch.ThisRoll) - 268 * 1.98 * 1.2) < 1.5 && Math.Abs(s.Values[0].Min - 268 * 1.92 * 1.2) < 5, "armour at 20% quality without the rune: " + s.Values[0].Say() + ", at least " + s.Values[0].Min);
            Check(!s.Rows[0].On && s.Inside(s.Rows[0]) == s.Values[0] && s.Rows[1].On && Json(s).Contains("\"equipment_filters\":{\"filters\":{\"ar\":{\"min\":" + s.Values[0].Min + "}},\"disabled\":false}") && !Json(s).Contains("1062208444"), "the armour stands for its modifier");
            double bare = s.Values[0].At(PriceSearch.ThisRoll);
            s = PriceSearch.Of(greaves.Replace("{Q}", "Quality: +10% (augmented)\r\n").Replace("{A}", "643"), mods, stats, new List<string>()).With(stats);
            Check(Math.Abs(s.Values[0].At(PriceSearch.ThisRoll) - bare) < 1.5, "the same item with 10% quality gives the same");
            s = PriceSearch.Of(greaves.Replace("{Q}", "Quality: +28% (augmented)\r\n").Replace("{A}", "748"), mods, stats, new List<string>()).With(stats);
            Check(Math.Abs(s.Values[0].At(PriceSearch.ThisRoll) - bare / 1.2 * 1.28) < 1.5, "more than 20% quality stays");

            // damage per second: a real greatsword, base 81-190, no quality
            string blade = "Item Class: Two Hand Swords\r\nRarity: Rare\r\nRapture Razor\r\nGreatsword\r\n--------\r\nPhysical Damage: 293-672 (augmented)\r\nFire Damage: 39-67 (fire)\r\nCritical Hit Chance: 7.50%\r\nAttacks per Second: 1.00\r\n--------\r\nItem Level: 80\r\n--------\r\n" + Block("Fractured Prefix", 1, "Adds 38(34-51) to 83(58-86) Physical Damage") + Block("Prefix", 3, "146(135-154)% increased Physical Damage") + Block("Prefix", 5, "Adds 39(36-49) to 67(54-74) Fire Damage");
            s = PriceSearch.Of(blade, mods, stats, new List<string>()).With(stats);
            Func<string, PriceValue> val = id => s.Values.First(v => v.Id == id);
            Check(Math.Abs(val("pdps").At(PriceSearch.ThisRoll) - 482.5 * 1.2) < 1 && Math.Abs(val("edps").At(PriceSearch.ThisRoll) - 53) < 0.1 && Math.Abs(val("dps").At(PriceSearch.ThisRoll) - 632) < 1, "damage per second: " + val("dps").Say() + " = " + val("pdps").Say() + " + " + val("edps").Say());
            Check(Math.Abs(val("pdps").Of(PriceSearch.ThisTier) - (135.5 + 46) * 2.35 * 1.2) < 4 && val("pdps").On && !val("dps").On, "with the lowest rolls of the tiers: " + val("pdps").Of(PriceSearch.ThisTier));
            Check(!s.Rows[0].On && s.Rows[0].CanFracture && !s.Rows[1].On && s.Inside(s.Rows[2]) == null, "what is part of the damage starts off, fractured or not, fire is not part of it");
            s = PriceSearch.Of(blade.Replace("Fire Damage: 39-67 (fire)", "Fire Damage: 39-67 (fire)\r\nCold Damage: 10-20 (cold)").Replace("Item Level: 80\r\n--------\r\n", "Item Level: 80\r\n--------\r\nAdds 10 to 20 Cold Damage (rune)\r\n--------\r\n"), mods, stats, new List<string>()).With(stats);
            Check(Math.Abs(val("edps").At(PriceSearch.ThisRoll) - 53) < 0.1, "damage from a rune does not count");
            Check(Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance")).Values.Count == 0, "a ring has no such number");

            // chaos resistance: by itself, or like an elemental one
            string Chaos = stats.Find("+#% to Chaos Resistance").Ids.Single();
            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+26(24-27)% to Chaos Resistance"));
            PriceRow dark = s.Rows[0];
            Check(!dark.Similar && dark.Chaos && dark.Family.Count == 4 && Fits(s, Has("E" + Chaos, 24)) && !Fits(s, Has("E" + Fire, 45)), "chaos: only chaos at first");
            dark.Similar = true;
            Check(Fits(s, Has("E" + Chaos, 24)) && Fits(s, Has("E" + Fire, 41)) && !Fits(s, Has("E" + Fire, 40)) && !Fits(s, Has("E" + Chaos, 23)), "or an elemental one of the same tier");
            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+26(24-27)% to Chaos Resistance"), Block("Suffix", 1, "+45(41-45)% to Fire Resistance"));
            s.Rows[0].Similar = true;
            Check(!Fits(s, Has("E" + Lightning, 45)) && !Fits(s, Has("E" + Chaos, 27)) && Fits(s, Has("E" + Lightning, 45, "E" + Cold, 41)) && Fits(s, Has("E" + Chaos, 24, "E" + Cold, 41)), "with fire next to it: always two, and one is elemental");
            s.AsTotal = true; s.Total.WithImplicit = false;
            Check(Json(s).Contains("\"type\":\"weight\",\"value\":{\"min\":89}") && Json(s).Contains("explicit.stat_" + Chaos + "\",\"value\":{\"weight\":2}") && !Json(s).Contains("\"count\""), "in the total chaos counts double: 41 + 2 x 24");
            s.Rows[0].Similar = false;
            Check(!Fits(s, Has("E" + Chaos, 30)) && Fits(s, Has("E" + Chaos, 24, "E" + Cold, 41)), "chaos by itself does not count for the total again");

            s.Total.WithImplicit = true;
            Check(!Json(s).Contains("total_chaos") && Json(s).Contains("explicit.stat_" + stats.Find("+#% to Fire and Chaos Resistances").Ids[0] + "\",\"value\":{\"weight\":2}"), "then the site's own total of chaos is left out");
            s = Read("Rings", "Amethyst Ring", "{ Implicit Modifier }\r\n+10(7-13)% to Chaos Resistance\r\n--------\r\n", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"));
            s.AsTotal = true;
            Check(s.Total.Min == 61 && Fits(s, Has("P", 41, "Q", 10)), "a chaos implicit counts double too: " + s.Total.Min);
            s.Total.Min = 50;
            Check(s.Total.Way == PriceSearch.Typed && Json(s).Contains("\"min\":50}"), "a typed total is asked for as it is");

            // Freud's boots: 83% total, and a listing with one desecrated resistance of 39%, which the site had counted twice
            s = Read("Boots", "Vaal Greaves", Block("Suffix", 1, "+43(41-45)% to Cold Resistance"), Block("Suffix", 2, "+40(36-40)% to Lightning Resistance"));
            s.AsTotal = true; s.Total.WithImplicit = false; s.Total.Set(PriceSearch.ThisTier);
            string Hybrid = stats.Find("+#% to Fire and Chaos Resistances").Ids.Single();
            Check(s.Total.Min == 77 && !Fits(s, Has("D" + Cold, 39)) && !Fits(s, Has("F" + Cold, 45)) && Fits(s, Has("D" + Cold, 39, "F" + Fire, 38)), "a desecrated or fractured resistance counts once: " + s.Total.Min);
            Check(Fits(s, Has("E" + Cold, 38, "E" + Hybrid, 13)) && !Fits(s, Has("E" + Cold, 38, "E" + Hybrid, 12)) && Fits(s, Has("E" + Chaos, 20, "E" + Cold, 37)), "fire and chaos counts three times, chaos twice");
            Check(PriceSearch.Worth("+13% to Fire and Chaos Resistances") == 3 && PriceSearch.Worth("+13% to all Elemental Resistances") == 3 && PriceSearch.Worth("+13% to Fire Resistance") == 1 && PriceSearch.Worth("+13% to Chaos Resistance") == 0, "what each one is worth");
            Check(PriceSearch.Of("Item Class: Rings\r\nRarity: Rare\r\nTest Name\r\nSapphire Ring\r\n--------\r\nItem Level: 82\r\n--------\r\n" + Block("Suffix", 1, "+26(24-27)% to Chaos Resistance"), mods, stats, new[] { dark.Group }).Rows[0].Similar, "the choice for chaos is remembered");

            // a fractured resistance next to the total
            s = Read("Rings", "Sapphire Ring", Block("Fractured Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Suffix", 5, "+22(21-25)% to Lightning Resistance"));
            s.SetTotal(true); bool off = !s.Rows[0].On && !Json(s).Contains("fractured."); s.SetTotal(false);
            Check(off && s.Rows[0].On, "a fractured resistance starts off next to the total, and on when they are asked for one by one");

            // tablets, waystones, flasks, charms, relics, gems
            var tabs = TabletMods.Load(File.ReadAllText("tablet-mods.json", Encoding.UTF8));
            Func<string, string, string, string, PriceSearch> other = (cls, rarity, name, rest) => PriceSearch.Of("Item Class: " + cls + "\r\nRarity: " + rarity + "\r\n" + name + "\r\n--------\r\n" + rest, mods, stats, new List<string>(), tabs).With(stats);
            s = other("Tablet", "Magic", "Breeding Abyss Tablet of Hollows", "Item Level: 80\r\n--------\r\n{ Implicit Modifier }\r\nAdds Abysses to a Map\r\n9 uses remaining\r\n--------\r\n" + Block("Prefix", 1, "6(5-7)% increased Pack Size in Map").Replace("\"x\"", "\"Breeding\"") + Block("Suffix", 1, "Map contains an additional Abyss").Replace("\"x\"", "\"of Hollows\""));
            Check(s.Known && s.Unknown == 0 && s.Rows.Count == 2 && s.Rows[0].Lines[0].Min == 5 && s.Rows[1].Lines[0].Value == 0, "a magic tablet, from 5%");
            Check(Json(s).Contains("\"type\":\"Abyss Tablet\"") && Json(s).Contains("map.tablet") && Json(s).Contains("\"rarity\":{\"option\":\"magic\"}") && Json(s).Contains("remaining\",\"value\":{\"min\":9}") && Json(s).Contains("explicit.stat_2017682521\",\"value\":{\"min\":5}") && Json(s).Contains("explicit.stat_1070816711") && Json(s).Contains("explicit.stat_3490187949"), "its search: " + Json(s));
            foreach (string type in TabletMods.Types)
                foreach (TabletMod m in tabs.For(type))
                {
                    PriceSearch one = other("Tablet", "Rare", "Test\r\n" + type + " Tablet", "5 uses remaining\r\n--------\r\n" + Block(m.IsPrefix ? "Prefix" : "Suffix", 1, System.Text.RegularExpressions.Regex.Replace(m.Text, "\\(\\d+-\\d+\\)", m.Highest + "$0")).Replace("\"x\"", "\"" + m.Name + "\""));
                    if (one.Rows.Count != 1 || !Json(one).Contains("explicit.stat_" + m.Trade[0]) || one.Rows[0].Lines[0].Min != m.Lowest) Check(false, "tablet modifier " + m.Text);
                }
            string way = "Pack Size: +16%\r\nMonster Effectiveness: +43%\r\nMonster Rarity: +22%\r\nItem Rarity: +14%\r\nWaystone Drop Chance: +117%\r\n--------\r\n" + Block("Prefix", 1, "Monsters deal 17(15-19)% of Damage as Extra Fire") + Block("Suffix", 1, "-7(8-6)% maximum Player Resistances");
            s = other("Waystones", "Rare", "Test\r\nWaystone (Tier 15)", way + "--------\r\nCorrupted\r\n");
            Check(s.Unknown == 0 && s.Rows.Count == 2 && s.Rows.All(r => !r.On) && Json(s).Contains("map.waystone") && Json(s).Contains("\"map_tier\":{\"min\":15,\"max\":15}") && Json(s).Contains("\"map_bonus\":{\"min\":110}") && Json(s).Contains("\"corrupted\":{\"option\":\"true\"}") && !Json(s).Contains("stat_") && !Json(s).Contains("map_iir") && !Json(s).Contains("\"type\":\"Waystone"), "a waystone: " + Json(s));
            foreach (PriceValue v in s.Values) v.On = true;
            Check(Json(s).Contains("\"map_packsize\":{\"min\":15}") && Json(s).Contains("\"map_iir\":{\"min\":10}") && Json(s).Contains("\"map_magic_monsters\":{\"min\":40}") && Json(s).Contains("\"map_rare_monsters\":{\"min\":20}"), "all numbers of a waystone can be asked for");
            s.Rows[1].On = true; s.SameCorrupted = false;
            Check(Json(s).Contains("explicit.stat_3376488707\",\"value\":{\"max\":-") && !Json(s).Contains("misc_filters"), "less maximum resistance is a negative number");
            string waystones = string.Join("; ", new JavaScriptSerializer().Deserialize<List<WaystoneMod>>(File.ReadAllText("waystone-mods.json", Encoding.UTF8)).Where(m => m.Text.Split(';').All(l => stats.Find(l.Trim().Replace("(", "1("), "Waystones") == null)).Select(m => m.Text).ToArray());
            Check(waystones == "", "every waystone modifier has a filter, except: " + waystones);
            s = other("Life Flasks", "Magic", "Doctor's Ultimate Life Flask of the Test", Block("Prefix", 2, "60(56-60)% increased Recovery rate"));
            Check(Json(s).Contains("\"type\":\"Ultimate Life Flask\"") && !Json(s).Contains("category"), "a flask by its base: " + Json(s));
            s = other("Charms", "Magic", "Analyst's Ruby Charm", Block("Prefix", 2, "23(21-25)% increased Duration"));
            Check(Json(s).Contains("\"type\":\"Ruby Charm\"") && Json(s).Contains("flask.charm") && Json(s).Contains("explicit.stat_2541588185\",\"value\":{\"min\":21}"), "a charm, with its own duration");
            s = other("Relics", "Magic", "Brightening Urn Relic", Block("Prefix", 1, "27(25-29)% increased Honour restored"));
            Check(Json(s).Contains("\"type\":\"Urn Relic\"") && Json(s).Contains("sanctum.stat_1583320325\",\"value\":{\"min\":25}"), "a relic: " + Json(s));
            s = other("Skill Gems", "Gem", "Ice Nova", "Spell, Cold\r\nLevel: 19\r\nQuality: +20% (augmented)\r\n");
            Check(Json(s).Contains("\"type\":\"Ice Nova\"") && Json(s).Contains("\"gem_level\":{\"min\":19}") && Json(s).Contains("\"quality\":{\"min\":20}") && !Json(s).Contains("rarity"), "a gem: " + Json(s));
            Check(!other("Stackable Currency", "Currency", "Chaos Orb", "Stack Size: 5/20\r\n").Known, "currency has no search here");

            // unidentified: the game shows only the base
            Func<string, string, string, string, PriceSearch> unid = (cls, rarity, name, says) => PriceSearch.Of("Item Class: " + cls + "\r\nRarity: " + rarity + "\r\n" + name + "\r\n--------\r\nQuality: +5% (augmented)\r\nArmour: 100\r\n--------\r\nItem Level: 81\r\n--------\r\n" + says, mods, stats, new List<string>(), tabs).With(stats);
            s = unid("Belts", "Unique", "Superior Heavy Belt", "Unidentified\r\n");
            Check(s.Unidentified && s.Item.Name == "" && s.BaseName == "Heavy Belt" && Json(s).Contains("\"type\":\"Heavy Belt\"") && Json(s).Contains("\"rarity\":{\"option\":\"unique\"}") && !Json(s).Contains("\"name\"") && !Json(s).Contains("identified"), "an unidentified unique: every unique of its base: " + Json(s));
            s.Item.Name = "Headhunter"; s.Item.Unidentified = true;
            Check(Json(s).Contains("\"name\":\"Headhunter\"") && Json(s).Contains("\"type\":\"Heavy Belt\"") && !Json(s).Contains("rarity"), "and by its name once the player says which one it is");
            s.OnlyUnidentified = true;
            Check(Json(s).Contains("\"misc_filters\":{\"filters\":{\"identified\":{\"option\":\"false\"}},\"disabled\":false}"), "only unidentified ones");
            Check(unid("Belts", "Unique", "Heavy Belt", "").Unidentified && !PriceSearch.Of("Item Class: Belts\r\nRarity: Unique\r\nHeadhunter\r\nHeavy Belt\r\n--------\r\nItem Level: 81\r\n", mods, stats, new string[0]).Unidentified, "a unique without a name is not identified, also when the text does not say so");
            s = unid("Boots", "Rare", "Superior Vaal Greaves", "Unidentified (Tier 4)\r\n");
            Check(Json(s).Contains("\"type\":\"Vaal Greaves\"") && Json(s).Contains("\"rarity\":{\"option\":\"rare\"}") && Json(s).Contains("\"ilvl\":{\"min\":81}") && Json(s).Contains("\"unidentified_tier\":{\"min\":4}") && Json(s).Contains("\"identified\":{\"option\":\"false\"}") && !Json(s).Contains("equipment_filters"), "an unidentified rare one: base, item level and tier: " + Json(s));
            s = unid("Waystones", "Magic", "Waystone (Tier 15)", "Unidentified\r\n");
            Check(Json(s).Contains("\"map_tier\":{\"min\":15,\"max\":15}") && Json(s).Contains("\"corrupted\":{\"option\":\"false\"}") && Json(s).Contains("\"identified\":{\"option\":\"false\"}"), "an unidentified waystone keeps its tier: " + Json(s));

            // every modifier of every type can be read and asked for
            int bad = 0;
            foreach (GearKind k in mods.Kinds)
                foreach (JewelMod m in mods.For(k.Id))
                {
                    GearBase b = mods.Bases(k.Id).FirstOrDefault();
                    if (b == null) continue;
                    string line = System.Text.RegularExpressions.Regex.Replace(m.Tiers[0].Text, "\\((-?[\\d.]+)-(-?[\\d.]+)\\)", "$2").Replace(" / ", "\r\n");
                    PriceSearch one = Read(k.Class, b.Name, Block(m.IsPrefix() ? "Prefix" : "Suffix", 1, line));
                    if (one.Rows.Count != 1 || one.Rows[0].Roll.Mod == null || one.Rows[0].Lines.Any(x => x.Min > x.Value) || !Json(one).Contains("stat_")) { bad++; if (bad < 6) Console.WriteLine("      " + k.Id + ": " + line); }
                }
            Check(bad == 0, "every modifier of every gear type gives a search, problems: " + bad);

            s = Read("Rings", "Sapphire Ring", Block("Suffix", 1, "+45(41-45)% to Fire Resistance"), Block("Fractured Suffix", 5, "+22(21-25)% to Cold Resistance"));
            // picked in the mod book
            GearLibrary library = ser.Deserialize<GearLibrary>(File.ReadAllText("gear-library.json", Encoding.UTF8));
            Func<string, string, int, PickedMod> pick = (kind, text, tier) => new PickedMod { Mod = mods.For(kind).First(m => m.Text == text), Tier = tier };
            Func<string, bool, string, int, PickedMod[], PriceSearch> book = (kind, like, b, level, l) => PriceSearch.Of(mods.Kind(kind), l, like, b.Length > 0 ? mods.Base(b) : null, level, mods, stats);
            PriceSearch own = book("Ring", true, "", 0, new[] { pick("Ring", "+#% to Fire Resistance", 3), pick("Ring", "+#% to Cold Resistance", 1) });
            Check(Fits(own, Has("E" + Cold, 31, "E" + Lightning, 41)) && !Fits(own, Has("E" + Cold, 31, "E" + Lightning, 40)) && !Fits(own, Has("E" + Lightning, 45)), "mod book: T3 and T1 of any element need two resistances, one of them T1: " + Json(own));
            own = book("Ring", false, "", 0, new[] { pick("Ring", "+#% to Fire Resistance", 3) });
            Check(Fits(own, Has("E" + Fire, 31)) && !Fits(own, Has("E" + Fire, 30)) && !Fits(own, Has("E" + Cold, 45)), "mod book: exactly fire, T3 or better");
            own = book("Ring", true, "", 0, new[] { pick("Ring", "+#% to Fire Resistance", 0) });
            Check(Fits(own, Has("E" + Lightning, 6)) && !Fits(own, Has("E" + Fire + "0", 6)), "mod book: any roll");
            own = book("Ring", true, "", 0, new[] { pick("Ring", "Adds # to # Fire damage to Attacks", 2) });
            Check(Json(own).Contains("\"min\":26.5") && Json(own).Contains("\"min\":14}"), "mod book: added damage goes by tier, each type with its own number: " + Json(own));
            own = book("Ring", true, "Sapphire Ring", 80, new[] { pick("Ring", "+#% to Chaos Resistance", 1) });
            Check(Json(own).Contains("\"type\":\"Sapphire Ring\"") && Json(own).Contains("\"ilvl\":{\"min\":80}") && !Json(own).Contains("count"), "mod book: base, item level, and chaos resistance by itself: " + Json(own));
            own = book("Boots Str Int", true, "", 0, new PickedMod[0]);
            Check(Json(own).Contains("\"ar\":{\"min\":1}") && Json(own).Contains("\"es\":{\"min\":1}") && !Json(own).Contains("\"ev\""), "mod book: armour of two attributes: " + Json(own));
            own = book("Body armour Str", true, "", 0, new[] { new PickedMod { Mod = mods.For("Body armour Str").First(m => m.Text.Contains("reduced Poison Duration")), Tier = 1 } });
            Check(Json(own).Contains("{\"max\":-56}") && !Json(own).Contains("-60"), "mod book: a range written the other way round starts from its lower number: " + Json(own));
            int silent = 0, extras = 0, unknown = 0;
            foreach (GearKind k in mods.Kinds)
            {
                foreach (JewelMod m in mods.For(k.Id))
                    for (int t = 0; t <= m.Tiers.Count; t++)
                    {
                        PriceSearch one = book(k.Id, true, "", 0, new[] { new PickedMod { Mod = m, Tier = t } });
                        if (one.Rows.Count != 1 || one.Category.Length == 0 || !Json(one).Contains("stat_") || t > 0 && one.Rows[0].Lines.Any(x => x.Value > 0 && x.Min <= 0)) { silent++; if (silent < 6) Console.WriteLine("      " + k.Id + ": T" + t + " " + m.Text); }
                    }
                foreach (LibraryMod e in library.For(k.Id).Where(e => e.Affix.Length > 0))
                {
                    extras++;
                    bool can = PriceSearch.CanAsk(e.Text, k, stats);
                    if (!can) { unknown++; if (unknown < 9) Console.WriteLine("      not on the site's list: " + k.Id + ": " + e.Text); }
                    else if (!Json(book(k.Id, true, "", 0, new[] { new PickedMod { Extra = e } })).Contains("stat_")) silent++;
                }
            }
            Check(silent == 0, "mod book: every tier of every modifier gives a search, problems: " + silent);
            Check(unknown * 10 < extras, "mod book: modifiers from other ways that the site does not know: " + unknown + " of " + extras);

            string link = TradeSite.Link("Standard", s.Query());
            Check(link.Length < 2000, "the link is " + link.Length + " characters");
            Console.WriteLine(link);
            Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
            return failed == 0 ? 0 : 1;
        }
    }
}
