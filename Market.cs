// The public feed of the in-game currency exchange: leagues, and what the Chaos Orbs cost.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        public class Rates { public string League; public double Traded; public Dictionary<string, double> PerDivine = new Dictionary<string, double>(); }

        const string Path = "Metadata/Items/Currency/";
        static readonly string[] Ids = { "CurrencyRerollRare", "CurrencyRerollRare2", "CurrencyRerollRare3" }; // as ChaosOrbs.All
        const string DivineId = "CurrencyModValues";

        public static long Hour(DateTime utc, int back) { return (long)Math.Floor((utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalHours - back) * 3600; }
        public static string Url(long hour) { return "https://web.poecdn.com/api/currency-exchange/poe2/" + hour; }

        // The league with the most trades comes first.
        public static List<Rates> Read(string json)
        {
            var root = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            var volume = new Dictionary<string, Dictionary<string, double[]>>(); // league, "a|b", traded a and b
            foreach (Dictionary<string, object> m in ((IEnumerable)root["markets"]).OfType<Dictionary<string, object>>())
            {
                var v = m["volume_traded"] as Dictionary<string, object>;
                if (v == null || v.Count != 2) continue;
                string[] ids = v.Keys.Where(k => k.StartsWith(Path)).Select(k => k.Substring(Path.Length)).ToArray();
                if (ids.Length != 2 || !ids.All(i => i == DivineId || Ids.Contains(i))) continue;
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
                double[] t;
                if (l.Value.TryGetValue(DivineId + "|" + Ids[0], out t)) r.Traded = t[0];
                if (r.PerDivine.Count > 0) all.Add(r);
            }
            return all.OrderByDescending(r => r.Traded).ToList();
        }
    }
}
