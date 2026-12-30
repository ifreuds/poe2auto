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
            for (int i = 0; i < idsAndValues.Length; i += 2) d[((string)idsAndValues[i]).Replace("E", "explicit.stat_").Replace("F", "fractured.stat_")] = Convert.ToDouble(idsAndValues[i + 1]);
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
            Check(Json(s).Contains("\"id\":\"pseudo.pseudo_total_elemental_resistance\",\"value\":{\"min\":87}") && !Json(s).Contains("stat_"), "the total replaces the single resistances");
            s.Total.WithImplicit = false; s.Total.Set(PriceSearch.ThisTier);
            Check(s.Total.Min == 62 && Json(s).Contains("\"type\":\"weight\",\"value\":{\"min\":62}") && Json(s).Contains("explicit.stat_2901986750\",\"value\":{\"weight\":3}") && !Json(s).Contains("pseudo") && !Json(s).Contains("implicit."), "without the implicit: a sum of the modifiers, 41 + 21 = " + s.Total.Min);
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
            string link = TradeSite.Link("Standard", s.Query());
            Check(link.Length < 2000, "the link is " + link.Length + " characters");
            Console.WriteLine(link);
            Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
            return failed == 0 ? 0 : 1;
        }
    }
}
