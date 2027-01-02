// The price list of the market page: everything on the currency exchange with its last 7 days, and uniques and tablets from poe.ninja.
// tools/make-market.py makes the file on GitHub every hour. The app only downloads it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public class MarketItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Base { get; set; }          // item base of a unique, rarity of a tablet
        public string Kind { get; set; }
        public string Sub { get; set; }           // only uniques: Weapons, Armour, ...
        public string Art { get; set; }           // place in the game files
        public double Price { get; set; }         // in Divine Orbs, like all below
        public double Traded { get; set; }        // on the exchange in 24 hours
        public int Listed { get; set; }           // on the trade site, only for items from poe.ninja
        public List<double?> Days { get; set; }   // oldest first; null = no trades

        public MarketItem() { Id = ""; Name = ""; Base = ""; Kind = ""; Sub = ""; Art = ""; Days = new List<double?>(); }

        public bool Exchange { get { return Listed == 0 && !Id.StartsWith("ninja/"); } }
        public bool Unsure { get { return Exchange ? Traded < 5 : Listed < 10; } } // a few odd offers can decide the price

        public bool Has(string[] words) { return words.All(w => (Name + " " + Base).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0); }
    }

    public class MarketLeague
    {
        public string Name { get; set; }
        public List<double?> Chaos { get; set; }   // Chaos Orbs per Divine Orb, a point every 6 hours
        public List<double?> Exalted { get; set; }
        public List<MarketItem> Items { get; set; }

        public MarketLeague() { Name = ""; Chaos = new List<double?>(); Exalted = new List<double?>(); Items = new List<MarketItem>(); }

        // Which uniques an item with this base can be, the most expensive first. A base with a rune has the same uniques.
        public List<MarketItem> UniquesOn(string on)
        {
            Func<string, string> plain = b => b.StartsWith("Runeforged ") ? b.Substring(11) : b.StartsWith("Runemastered ") ? b.Substring(13) : b;
            return Items.Where(i => i.Kind == MarketList.Uniques && plain(i.Base) == plain(on)).GroupBy(i => i.Name).Select(g => g.OrderByDescending(i => i.Base == on).ThenByDescending(i => i.Base == plain(on)).First()).OrderByDescending(i => i.Price).ToList();
        }

        public MarketItem Get(string id) { return Items.FirstOrDefault(i => i.Id == id); }

        // How much of a unit one Divine Orb was worth, this many points ago. A gap takes the closest point.
        public double Rate(string unit, int back)
        {
            if (unit == MarketList.Divine) return 1;
            List<double?> l = unit == MarketList.Chaos ? Chaos : Exalted;
            int at = Math.Max(0, l.Count - 1 - back);
            for (int far = 0; far < l.Count; far++)
                foreach (int i in new[] { at + far, at - far })
                    if (i >= 0 && i < l.Count && l[i].HasValue && l[i].Value > 0) return l[i].Value;
            return 0;
        }
    }

    // One item in one unit.
    public class Quote
    {
        public readonly MarketItem Item;
        public readonly string Unit;
        public readonly double Now;
        public readonly double?[] Days;
        public readonly double? Change;  // in 24 hours: 0.1 = 10% more
        public readonly int Hours;       // between two points

        public Quote(MarketLeague l, MarketItem i, string unit)
        {
            Item = i; Unit = unit;
            Hours = i.Exchange ? MarketList.Step : 24;
            bool per = unit == MarketList.PerDivine; // turned round: how many of it for 1 Divine Orb
            Now = per ? (i.Price > 0 ? 1 / i.Price : 0) : i.Price * l.Rate(unit, 0);
            int n = i.Days.Count, each = Hours / MarketList.Step, day = 24 / Hours;
            Days = i.Days.Select((v, k) => per ? (v > 0 ? 1 / v : null) : v.HasValue ? v.Value * l.Rate(unit, (n - 1 - k) * each) : (double?)null).ToArray();
            bool same = i.Id == "Currency/" + (unit == MarketList.Divine || per ? "CurrencyModValues" : unit == MarketList.Chaos ? "CurrencyRerollRare" : "CurrencyAddModToRare");
            if (!same && n > day && Days[n - 1 - day].HasValue && Days[n - 1 - day].Value > 0) Change = Now / Days[n - 1 - day].Value - 1;
        }

        public string Price { get { return MarketList.Number(Now) + MarketList.After(Unit); } }

        // for the narrow menu: 3.7k div
        public string Tiny { get { return (Now >= 1e6 ? (Now / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + "M" : Now >= 9999.5 ? (Now / 1e3).ToString("0", CultureInfo.InvariantCulture) + "k" : Now >= 999.5 ? (Now / 1e3).ToString("0.0", CultureInfo.InvariantCulture) + "k" : MarketList.Number(Now)) + MarketList.After(Unit); } }

        public string Moved
        {
            get
            {
                if (!Change.HasValue) return "";
                double p = Math.Round(Change.Value * 100);
                return p > 999 ? "> +999%" : (p > 0 ? "+" : "") + p.ToString("0", CultureInfo.InvariantCulture) + "%";
            }
        }

        public int Way { get { double p = Change.HasValue ? Math.Round(Change.Value * 100) : 0; return p > 0 ? 1 : p < 0 ? -1 : 0; } }
    }

    public class MarketList
    {
        public const string Chaos = "chaos", Divine = "divine", Exalted = "exalted", File = "market.json.gz", Uniques = "Uniques", Tablets = "Tablets";
        public const string Url = "https://raw.githubusercontent.com/ifreuds/poe2auto/market-data/" + File;
        public const string PerDivine = "per"; // only for pins: how many for 1 Divine Orb
        public const int Step = 6; // hours between two points
        public static readonly string[] Units = { Chaos, Divine, Exalted };

        public int Format { get; set; }
        public long Time { get; set; } // the trades end here, unix time
        public List<MarketLeague> Leagues { get; set; }

        public static MarketList Read(byte[] gz)
        {
            using (var z = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress))
            using (var r = new StreamReader(z, Encoding.UTF8))
            {
                var l = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<MarketList>(r.ReadToEnd());
                if (l == null || l.Leagues == null || l.Leagues.Count == 0) throw new InvalidDataException("The price list is empty.");
                if (l.Format != 1) throw new InvalidDataException("The price list needs a newer version of AutoCraft.");
                return l;
            }
        }

        // A private league trades like the biggest one, which comes first.
        public MarketLeague For(string league) { return Leagues.FirstOrDefault(l => l.Name == league) ?? Leagues[0]; }

        static DateTime At(long unix) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix); }
        public DateTime Until() { return At(Time); }

        // Uniques and tablets are only as new as the file itself.
        long made;
        public DateTime Made() { return At(made > 0 ? made : Time); }

        // GitHub does not make the file every hour. In between, the exchange prices come from the newest hours of GGG's feed;
        // the older points and everything from poe.ninja stay as they are. hours: newest first, end: when the newest one closed.
        public void Renew(List<List<Market.Rates>> hours, long end)
        {
            if (hours.Count == 0 || end <= Time) return;
            int shift = (int)Math.Round((end - Time) / 3600.0 / Step); // new points; 0 = only the last one moves
            foreach (MarketLeague l in Leagues)
            {
                Dictionary<string, double> seen = Market.Together(hours, l.Name);
                Func<string, double> now = id => { double p; return seen.TryGetValue(id, out p) ? p : 0; };
                double chaos = now("Currency/CurrencyRerollRare"), exalted = now("Currency/CurrencyAddModToRare");
                if (chaos <= 0 || exalted <= 0) continue;
                Next(l.Chaos, 1 / chaos, shift);
                Next(l.Exalted, 1 / exalted, shift);
                foreach (MarketItem i in l.Items.Where(i => i.Exchange))
                {
                    double p = now(i.Id);
                    if (p > 0) i.Price = p;
                    Next(i.Days, i.Price, shift);
                }
            }
            if (made == 0) made = Time;
            Time = end;
        }

        static void Next(List<double?> points, double now, int shift)
        {
            int n = points.Count;
            if (n == 0) return;
            if (shift == 0) { points[n - 1] = now; return; }
            for (int k = 1; k < shift; k++) points.Add(null);
            points.Add(now);
            points.RemoveRange(0, points.Count - n);
        }

        // A list comes out every hour, some minutes after the hour is over.
        public bool Old(DateTime utc) { return (utc - Until()).TotalMinutes > 80; }

        public static string Short(string unit) { return unit == Divine ? "div" : unit == Exalted ? "ex" : "c"; }

        public static string After(string unit) { return unit == PerDivine ? "/div" : " " + Short(unit); }

        // The unit of a pin nobody chose one for: Divine Orbs in chaos, small change as how many for 1 divine, expensive things in divine.
        public static string AutoUnit(MarketItem i)
        {
            return i.Id == "Currency/CurrencyModValues" ? Chaos : i.Id == "Currency/CurrencyAddModToRare" || i.Id == "Currency/CurrencyRerollRare" ? PerDivine : i.Price >= 1 ? Divine : Chaos;
        }

        // Puts a pin in the place of another one. Pins without a price in this league are not on the screen, but keep their place.
        public static void Move(List<string> pins, string id, string to)
        {
            int a = pins.IndexOf(id), b = pins.IndexOf(to);
            if (a < 0 || b < 0 || a == b) return;
            pins.RemoveAt(a);
            pins.Insert(b, id);
        }

        public static string Number(double v)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            if (v <= 0) return "0";
            if (v < 0.001) return "<0.001";
            return v.ToString(v >= 100 ? "#,0" : v >= 10 ? "0.0" : v >= 1 ? "0.00" : v >= 0.1 ? "0.##" : v >= 0.01 ? "0.###" : "0.####", c);
        }

        public static string Volume(MarketItem i)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            if (!i.Exchange) return i.Listed.ToString("#,0", c) + " listed";
            double v = i.Traded;
            return (v >= 1e6 ? (v / 1e6).ToString("0.0", c) + "M" : v >= 1e4 ? (v / 1e3).ToString("0", c) + "k" : v >= 1e3 ? (v / 1e3).ToString("0.0", c) + "k" : v >= 1 ? v.ToString("0", c) : "<1") + " div";
        }

        // sort: name, price, change or traded
        public static List<Quote> Sorted(IEnumerable<Quote> all, string sort, bool up)
        {
            List<Quote> l = sort == "name" ? all.OrderBy(q => q.Item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(q => q.Item.Base).ToList()
                : sort == "price" ? all.OrderByDescending(q => q.Now).ToList()
                : sort == "change" ? all.OrderByDescending(q => q.Change ?? (up ? double.MaxValue : double.MinValue)).ToList() // unknown always at the end
                : all.OrderByDescending(q => q.Item.Traded).ThenByDescending(q => q.Item.Listed).ToList();
            if (up) l.Reverse();
            return l;
        }
    }
}
