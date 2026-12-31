// Console test for the price list of the market page. Not part of AutoCraft.exe. Build: see .github/workflows/build.yml.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AutoCraft
{
    public static class MarketTest
    {
        static int failed;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) failed++; }
        static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-9; }

        static byte[] Zip(string s)
        {
            var m = new MemoryStream();
            using (var z = new GZipStream(m, CompressionMode.Compress)) { byte[] b = Encoding.UTF8.GetBytes(s); z.Write(b, 0, b.Length); }
            return m.ToArray();
        }

        static bool Fails(Action a) { try { a(); return false; } catch { return true; } }

        public static int Main()
        {
            // 5 points = 24 hours. Chaos got weaker: 10 per divine a day ago, 20 now, with a gap in between
            string one = "{\"Format\":1,\"Time\":1798671600,\"Leagues\":[{\"Name\":\"Big\",\"Chaos\":[10,null,15,18,20],\"Exalted\":[100,100,100,100,200],\"Items\":["
                + "{\"Id\":\"Currency/CurrencyRerollRare\",\"Name\":\"Chaos Orb\",\"Kind\":\"Currency\",\"Price\":0.05,\"Traded\":900,\"Days\":[0.1,0.1,0.066,0.055,0.05]},"
                + "{\"Id\":\"Currency/A\",\"Name\":\"Omen of Light\",\"Kind\":\"Omens\",\"Price\":2,\"Traded\":1234,\"Days\":[2,null,2,2,2]},"
                + "{\"Id\":\"Currency/B\",\"Name\":\"New Thing\",\"Kind\":\"Currency\",\"Price\":1,\"Traded\":0.5,\"Days\":[null,null,null,null,1]},"
                + "{\"Id\":\"ninja/T\",\"Name\":\"Temporalis\",\"Base\":\"Silk Robe\",\"Kind\":\"Uniques\",\"Sub\":\"Armour\",\"Price\":300,\"Listed\":64,\"Days\":[150,300]}]},"
                + "{\"Name\":\"Small\",\"Chaos\":[5],\"Exalted\":[50],\"Items\":[]}]}";
            MarketList list = MarketList.Read(Zip(one));
            MarketLeague big = list.For("Big");
            Check(list.Leagues.Count == 2 && big.Items.Count == 4 && list.For("Small").Name == "Small" && list.For("Friends (PL1)").Name == "Big", "a private league uses the biggest one");
            Quote light = new Quote(big, big.Get("Currency/A"), MarketList.Chaos), same = new Quote(big, big.Get("Currency/A"), MarketList.Divine), ex = new Quote(big, big.Get("Currency/A"), MarketList.Exalted);
            Check(light.Price == "40.0 c" && light.Moved == "+100%" && light.Way == 1 && same.Price == "2.00 div" && same.Moved == "0%" && same.Way == 0 && ex.Price == "400 ex", "price and change follow the unit");
            Check(light.Days.Length == 5 && light.Days[1] == null && Near(light.Days[0].Value, 20) && Near(light.Days[2].Value, 30), "the line uses the rate of its own time");
            Check(Near(big.Rate(MarketList.Chaos, 3), 15) && Near(big.Rate(MarketList.Chaos, 99), 10) && big.Rate(MarketList.Divine, 7) == 1, "a gap in the rate takes the closest point");
            Quote count = new Quote(big, big.Get("Currency/CurrencyRerollRare"), MarketList.PerDivine);
            Check(count.Price == "20.0/div" && count.Moved == "+100%" && Near(count.Days[0].Value, 10), "how many for 1 divine");
            Check(MarketList.AutoUnit(big.Get("Currency/CurrencyRerollRare")) == "per" && MarketList.AutoUnit(big.Get("Currency/A")) == "divine" && MarketList.AutoUnit(new MarketItem { Id = "Currency/CurrencyModValues", Price = 1 }) == "chaos" && MarketList.AutoUnit(new MarketItem { Price = 0.4 }) == "chaos", "the unit nobody chose");
            Check(new Quote(big, new MarketItem { Price = 3722 }, "divine").Tiny == "3.7k div" && new Quote(big, new MarketItem { Price = 3722 }, "chaos").Tiny == "74k c" && light.Tiny == "40.0 c", "short prices for the narrow menu");
            Func<string, string, string> move = (id, to) => { var pins = new List<string> { "a", "b", "c", "d" }; MarketList.Move(pins, id, to); return string.Join("", pins.ToArray()); };
            Check(move("a", "c") == "bcad" && move("d", "a") == "dabc" && move("b", "b") == "abcd" && move("x", "a") == "abcd", "moving a pin");
            Quote robe = new Quote(big, big.Get("ninja/T"), MarketList.Chaos);
            Check(robe.Hours == 24 && robe.Price == "6,000 c" && robe.Moved == "+300%" && MarketList.Volume(robe.Item) == "64 listed", "a unique has one point a day");
            Check(new Quote(big, big.Get("Currency/CurrencyRerollRare"), MarketList.Chaos).Moved == "" && new Quote(big, big.Get("Currency/CurrencyRerollRare"), MarketList.Divine).Moved == "-50%", "the unit itself has no change");
            Quote fresh = new Quote(big, big.Get("Currency/B"), MarketList.Chaos);
            Check(fresh.Change == null && fresh.Moved == "" && fresh.Item.Unsure && !light.Item.Unsure, "no old price: no change");
            var all = big.Items.Select(i => new Quote(big, i, MarketList.Chaos)).ToList();
            Func<string, bool, string> order = (s, up) => string.Join(",", MarketList.Sorted(all, s, up).Select(q => q.Item.Name.Substring(0, 1)).ToArray());
            Check(order("traded", false) == "O,C,N,T" && order("price", false) == "T,O,N,C" && order("price", true) == "C,N,O,T" && order("name", false) == "C,N,O,T", "sorting");
            Check(MarketList.Sorted(all, "change", false).Take(2).Select(q => q.Item.Name).SequenceEqual(new[] { "Temporalis", "Omen of Light" }) && MarketList.Sorted(all, "change", true).First().Item.Name == "Omen of Light", "without a change comes last, both ways");
            Check(MarketList.Number(12345.6) == "12,346" && MarketList.Number(54.23) == "54.2" && MarketList.Number(0.0471) == "0.047" && MarketList.Number(0.00004) == "<0.001" && MarketList.Number(0) == "0", "numbers");
            Check(MarketList.Volume(light.Item) == "1.2k div" && MarketList.Volume(fresh.Item) == "<1 div", "how much was traded");
            Check(robe.Item.Has(new[] { "silk", "tempo" }) && !robe.Item.Has(new[] { "silk", "omen" }), "search finds the base too");
            Check(!list.Old(new DateTime(2026, 12, 31, 0, 10, 0, DateTimeKind.Utc)) && list.Old(new DateTime(2026, 12, 31, 0, 30, 0, DateTimeKind.Utc)), "when to look for a new list");
            Check(Fails(() => MarketList.Read(Zip("{\"Format\":2,\"Leagues\":[{\"Name\":\"x\"}]}"))) && Fails(() => MarketList.Read(Zip("{\"Format\":1,\"Leagues\":[]}"))) && Fails(() => MarketList.Read(Encoding.UTF8.GetBytes("<html>"))), "a wrong file is refused");

            // between two files: GGG's feed
            // an omen for 3 divine; one odd hour has a single trade for exalted
            Func<string, string, double, double, string> trade = (a, b, x, y) => "{\"league\":\"Big\",\"volume_traded\":{\"Metadata/Items/Currency/" + a + "\":" + x + ",\"Metadata/Items/Currency/" + b + "\":" + y + "}}";
            Func<string, List<Market.Rates>> hour = more => Market.Read("{\"markets\":[" + trade("CurrencyRerollRare", "CurrencyModValues", 250, 10) + "," + trade("CurrencyAddModToRare", "CurrencyModValues", 2500, 10) + "," + more + "]}");
            var feed = new List<List<Market.Rates>> { hour(trade("A", "CurrencyModValues", 10, 25)), hour(trade("A", "CurrencyModValues", 10, 35)), hour(trade("A", "CurrencyAddModToRare", 50, 1)) };
            MarketList soon = MarketList.Read(Zip(one)), late = MarketList.Read(Zip(one));
            soon.Renew(feed, soon.Time + 2 * 3600); late.Renew(feed, late.Time + 12 * 3600);
            Func<MarketList, string, string> days = (x, id) => string.Join(" ", x.For("Big").Get(id).Days.Select(d => d.HasValue ? d.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-").ToArray());
            Check(soon.For("Big").Get("Currency/A").Price == 3 && days(soon, "Currency/A") == "2 - 2 2 3" && days(late, "Currency/A") == "2 2 2 - 3", "newer hours move the last point, or add points");
            Check(Near(soon.For("Big").Rate("chaos", 0), 25) && Near(late.For("Big").Rate("chaos", 2), 20) && days(late, "Currency/B") == "- - 1 - 1" && days(late, "ninja/T") == "150 300", "rates move too; no trade keeps the price; uniques stay");
            Check(soon.Until() == list.Until().AddHours(2) && soon.Made() == list.Until() && list.Made() == list.Until(), "both times are known");
            soon.Renew(feed, list.Time); Check(soon.Until() == list.Until().AddHours(2), "an older hour changes nothing");

            MarketList real = MarketList.Read(File.ReadAllBytes("tools/market-sample.json.gz"));
            MarketLeague l = real.Leagues[0];
            var quotes = l.Items.SelectMany(i => MarketList.Units.Select(u => new Quote(l, i, u))).ToList();
            Check(quotes.All(q => q.Now > 0 && q.Price.Length > 0) && l.Items.Select(i => i.Id).Distinct().Count() == l.Items.Count && l.Items.All(i => i.Art.StartsWith("Art/")), l.Items.Count + " real items, each with a price and a picture");
            Check(l.Items.Any(i => i.Kind == MarketList.Uniques) && l.Items.Any(i => i.Kind == MarketList.Tablets) && new Quote(l, l.Get("Currency/CurrencyModValues"), MarketList.Divine).Price == "1.00 div", "uniques and tablets are in the list");

            Console.WriteLine(failed == 0 ? "All good." : failed + " FAILED");
            return failed == 0 ? 0 : 1;
        }
    }
}
