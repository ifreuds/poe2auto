// The public feed of the in-game currency exchange: leagues, and what the Chaos Orbs cost. And links to the trade site.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class ChaosOrbs
    {
        public const string Normal = "Chaos Orb", Greater = "Greater Chaos Orb", Perfect = "Perfect Chaos Orb", Divine = "Divine Orb";
        public static readonly string[] All = { Normal, Greater, Perfect };
    }

    public static class Market
    {
        public class Rates { public string League; public double Traded, Exalted; /* Exalted Orbs per Divine Orb, 0 = not traded */ public Dictionary<string, double> PerDivine = new Dictionary<string, double>();
            public Dictionary<string, double> Prices = new Dictionary<string, double>(); /* everything traded, in Divine Orbs, by id without "Metadata/Items/" */ internal List<Trade> Trades = new List<Trade>(); }

        const string Items = "Metadata/Items/", Path = Items + "Currency/";
        static readonly string[] Ids = { "CurrencyRerollRare", "CurrencyRerollRare2", "CurrencyRerollRare3" }; // as ChaosOrbs.All
        const string DivineId = "CurrencyModValues", ExaltedId = "CurrencyAddModToRare";

        public static long Hour(DateTime utc, int back) { return (long)Math.Floor((utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalHours - back) * 3600; }
        public static string Url(long hour) { return "https://web.poecdn.com/api/currency-exchange/poe2/" + hour; }

        // The league with the most trades comes first.
        public static List<Rates> Read(string json)
        {
            var root = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            var trades = new Dictionary<string, List<Trade>>();
            var volume = new Dictionary<string, Dictionary<string, double[]>>(); // league, "a|b", traded a and b
            foreach (Dictionary<string, object> m in ((IEnumerable)root["markets"]).OfType<Dictionary<string, object>>())
            {
                var v = m["volume_traded"] as Dictionary<string, object>;
                if (v == null || v.Count != 2) continue;
                Note(trades, (string)m["league"], v);
                string[] ids = v.Keys.Where(k => k.StartsWith(Path)).Select(k => k.Substring(Path.Length)).ToArray();
                if (ids.Length != 2 || !ids.All(i => i == DivineId || i == ExaltedId || Ids.Contains(i))) continue;
                double a = Convert.ToDouble(v[Path + ids[0]], CultureInfo.InvariantCulture), b = Convert.ToDouble(v[Path + ids[1]], CultureInfo.InvariantCulture);
                if (a <= 0 || b <= 0) continue;
                string league = (string)m["league"];
                if (!volume.ContainsKey(league)) volume[league] = new Dictionary<string, double[]>();
                volume[league][ids[0] + "|" + ids[1]] = new[] { a, b };
                volume[league][ids[1] + "|" + ids[0]] = new[] { b, a };
            }
            var all = new List<Rates>();
            foreach (KeyValuePair<string, Dictionary<string, double[]>> l in volume)
            {
                Func<string, string, double> per = (what, one) => { double[] x; return l.Value.TryGetValue(what + "|" + one, out x) ? x[0] / x[1] : 0; };
                var r = new Rates { League = l.Key };
                double chaos = per(Ids[0], DivineId);
                for (int i = 0; i < Ids.Length; i++)
                {
                    double n = per(Ids[i], DivineId);
                    if (n <= 0 && i > 0) n = per(Ids[i], Ids[0]) * chaos; // nobody traded it for Divine Orbs
                    if (n > 0) r.PerDivine[ChaosOrbs.All[i]] = Math.Round(n, n < 10 ? 2 : 1);
                }
                r.Exalted = Math.Round(per(ExaltedId, DivineId), 1);
                double[] t;
                if (l.Value.TryGetValue(DivineId + "|" + Ids[0], out t)) r.Traded = t[0];
                if (trades.ContainsKey(l.Key)) r.Trades = trades[l.Key];
                if (trades.ContainsKey(l.Key)) Fill(r.Prices, trades[l.Key], per(ExaltedId, DivineId), chaos);
                if (r.PerDivine.Count > 0) all.Add(r);
            }
            return all.OrderByDescending(r => r.Traded).ToList();
        }

        // ---------- the price of everything ----------

        // The prices of several hours together, in Divine Orbs. Empty when the league has too few trades.
        public static Dictionary<string, double> Together(IEnumerable<List<Rates>> hours, string league)
        {
            List<Trade> all = hours.SelectMany(h => h.Where(r => r.League == league)).SelectMany(r => r.Trades).GroupBy(t => t.What + "|" + t.For)
                .Select(g => new Trade { What = g.First().What, For = g.First().For, Units = g.Sum(t => t.Units), Paid = g.Sum(t => t.Paid) }).ToList();
            Func<string, double> per = id => all.Where(t => t.What == "Currency/" + id && t.For == DivineId).Select(t => t.Units / t.Paid).FirstOrDefault();
            var prices = new Dictionary<string, double>();
            double exalted = per(ExaltedId), chaos = per(Ids[0]);
            if (exalted > 0 && chaos > 0) Fill(prices, all, exalted, chaos);
            return prices;
        }

        internal struct Trade { public string What, For; public double Units, Paid; }

        static void Note(Dictionary<string, List<Trade>> trades, string league, Dictionary<string, object> v)
        {
            string[] ids = v.Keys.ToArray();
            double[] n = ids.Select(k => Convert.ToDouble(v[k], CultureInfo.InvariantCulture)).ToArray();
            if (n[0] <= 0 || n[1] <= 0 || !ids.All(i => i.StartsWith(Items))) return;
            List<Trade> l;
            if (!trades.TryGetValue(league, out l)) trades[league] = l = new List<Trade>();
            for (int i = 0; i < 2; i++)
                if (ids[1 - i] == Path + DivineId || ids[1 - i] == Path + ExaltedId || ids[1 - i] == Path + Ids[0])
                    l.Add(new Trade { What = ids[i].Substring(Items.Length), For = ids[1 - i].Substring(Path.Length), Units = n[i], Paid = n[1 - i] });
        }

        // Most things are traded for Exalted, Chaos and Divine Orbs. The coin that most of the value is paid in counts,
        // because one odd trade must not decide the price.
        static void Fill(Dictionary<string, double> prices, List<Trade> trades, double exalted, double chaos)
        {
            var worth = new Dictionary<string, double> { { DivineId, 1 } };
            if (exalted > 0) worth[ExaltedId] = 1 / exalted;
            if (chaos > 0) worth[Ids[0]] = 1 / chaos;
            foreach (IGrouping<string, Trade> g in trades.Where(t => worth.ContainsKey(t.For)).GroupBy(t => t.What))
            {
                Trade best = g.OrderByDescending(t => t.Paid * worth[t.For]).First();
                prices[g.Key] = best.Paid / best.Units * worth[best.For];
            }
            foreach (KeyValuePair<string, double> w in worth) prices["Currency/" + w.Key] = w.Value;
        }
    }

    // Links that open the trade site with a search filled in. The app never asks the site for anything itself.
    public static class TradeSite
    {
        // The site takes the search as the last part of the address: JSON, packed with gzip, in base64 for addresses.
        public static string Link(string league, object query)
        {
            var to = new MemoryStream();
            using (var zip = new GZipStream(to, CompressionMode.Compress))
            {
                byte[] b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(query));
                zip.Write(b, 0, b.Length);
            }
            return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + Convert.ToBase64String(to.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        internal static Dictionary<string, object> Obj(params object[] namesAndValues)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i < namesAndValues.Length; i += 2) d[(string)namesAndValues[i]] = namesAndValues[i + 1];
            return d;
        }

        static IEnumerable<object> Stat(TabletMod m, int min)
        {
            foreach (long id in m.Trade ?? new List<long>())
                yield return min <= 0 ? Obj("id", "explicit.stat_" + id) : Obj("id", "explicit.stat_" + id, "value", m.Lower ? Obj("max", -min) : Obj("min", min));
        }

        // One unique, buyout only.
        public static object Unique(string name, string type) { return Obj("status", Obj("option", "securable"), "name", name, "type", type, "stats", new[] { Obj("type", "and", "filters", new object[0]) }); }

        // Tablets of one kind, buyout only, with all of these modifiers and at least this many uses left. rarity: normal, magic or rare.
        public static object Tablets(string type, IEnumerable<WantedMod> wanted, TabletMods mods, int minUses, string rarity)
        {
            var stats = new List<object> { Obj("type", "and", "filters", new[] { Obj("id", "pseudo.pseudo_number_of_uses_remaining", "value", Obj("min", minUses)) }) };
            // a modifier with two numbers on the site has to match one of them only, so each modifier is its own group
            foreach (WantedMod w in wanted) { TabletMod m = mods.Get(w.Mod); if (m != null) stats.Add(Obj("type", "count", "value", Obj("min", 1), "filters", Stat(m, w.Min).ToArray())); }
            Dictionary<string, object> q = Obj("status", Obj("option", "securable"), "stats", stats,
                "filters", Obj("type_filters", Obj("filters", Obj("category", Obj("option", "map.tablet"), "rarity", Obj("option", rarity)))));
            if (type.Length > 0) q["type"] = type + " Tablet"; // empty = any type
            return q;
        }
    }
}
