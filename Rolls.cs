// What tablets really roll: counted per orb and modifier, kept on this PC, and next to it the
// estimates of the POE2_HTC project. Those are not part of AutoCraft: the app reads them from the author's own page.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public class RollGot
    {
        public string Mod { get; set; }     // TabletMod.Text, or the line itself when it is not in the list
        public bool Prefix { get; set; }
    }

    // What one orb added to one tablet.
    public class TabletRoll
    {
        public string Type { get; set; }
        public string Orb { get; set; }
        public List<string> Had { get; set; }   // the modifiers that were there and stayed: they could not come again
        public List<RollGot> Got { get; set; }

        static string Id(RolledMod r) { return r.Mod != null ? r.Mod.Text : r.Line; }

        public static TabletRoll Of(string orb, TabletItem before, TabletItem after)
        {
            // alchemy throws the old modifiers away, so all of them are new
            List<string> had = orb == Orbs.Alchemy ? new List<string>() : before.Mods.Select(Id).ToList();
            return new TabletRoll
            {
                Type = after.Type, Orb = orb, Had = had,
                Got = after.Mods.Where(r => !had.Contains(Id(r))).Select(r => new RollGot { Mod = Id(r), Prefix = r.IsPrefix }).ToList()
            };
        }
    }

    public class TabletRolls
    {
        // The three ways a modifier comes, which can't be thrown together.
        public const string First = "first", Alchemy = "alchemy", Later = "later";

        public static string WayOf(string orb)
        {
            return orb == TabletOrbs.Transmute || orb == TabletOrbs.Augment ? First : orb == Orbs.Alchemy ? Alchemy : orb == TabletOrbs.Regal || orb == Orbs.Exalted ? Later : "";
        }

        // Counts only, so the file stays small however many tablets you craft.
        public class OrbCount { public string Type { get; set; } public string Orb { get; set; } public int Count { get; set; } }
        public class ModCount { public string Type { get; set; } public string Orb { get; set; } public string Mod { get; set; } public bool Prefix { get; set; } public int Count { get; set; } }

        public List<OrbCount> Used { get; set; }
        public List<ModCount> Mods { get; set; }

        public TabletRolls() { Used = new List<OrbCount>(); Mods = new List<ModCount>(); }

        public void Add(TabletRoll r)
        {
            OrbCount o = Used.FirstOrDefault(x => x.Type == r.Type && x.Orb == r.Orb);
            if (o == null) Used.Add(o = new OrbCount { Type = r.Type, Orb = r.Orb });
            o.Count++;
            foreach (RollGot g in r.Got)
            {
                ModCount m = Mods.FirstOrDefault(x => x.Type == r.Type && x.Orb == r.Orb && x.Mod == g.Mod && x.Prefix == g.Prefix);
                if (m == null) Mods.Add(m = new ModCount { Type = r.Type, Orb = r.Orb, Mod = g.Mod, Prefix = g.Prefix });
                m.Count++;
            }
        }

        public int Count(string type) { return Used.Where(o => o.Type == type && WayOf(o.Orb).Length > 0).Sum(o => o.Count); }

        // How often each modifier came this way.
        public Dictionary<string, int> Got(string type, string way, bool prefix)
        {
            return Mods.Where(m => m.Type == type && WayOf(m.Orb) == way && m.Prefix == prefix).GroupBy(m => m.Mod).ToDictionary(g => g.Key, g => g.Sum(m => m.Count));
        }

        // From 10 in 100 seen: the real chance is most likely between 5.5% and 17.4% (Wilson, 95%).
        public static double[] Likely(int seen, int of)
        {
            if (of <= 0) return new double[] { 0, 1 };
            double z = 1.96, p = (double)seen / of, d = 1 + z * z / of, mid = (p + z * z / (2 * of)) / d, half = z * Math.Sqrt(p * (1 - p) / of + z * z / (4.0 * of * of)) / d;
            return new[] { Math.Max(0, mid - half), Math.Min(1, mid + half) };
        }

        // ---------- runs from before version 1.10 ----------

        static readonly Regex LogRe = new Regex("^\\d{4}-\\d\\d-\\d\\d \\[\\d\\d:\\d\\d:\\d\\d\\] (.*)$");
        static readonly Regex ItemRe = new Regex("^(column \\d+, row \\d+)(?:, ([^:]+))?: (Normal|Magic|Rare) (" + string.Join("|", TabletMods.Types) + ")[^:]*?, \\d+ use\\(s\\)(?:: (.*?))?(?:  \\[next: [^\\]]*\\])?$");
        static readonly Regex RolledRe = new Regex("\\d+(?:\\.\\d+)?(?=\\(\\d+-\\d+\\))");

        // The log has the lines of a tablet but not which are prefixes, so each is looked up. The range next to the roll
        // tells two modifiers with the same words apart.
        static RolledMod Look(TabletMods mods, string type, string line)
        {
            string ranged = CraftParser.Normalize(line);
            List<TabletMod> can = mods.For(type).Where(m => ranged.Contains(m.Norm())).ToList();
            if (can.Count > 1) { List<TabletMod> same = can.Where(m => m.HasRange && RolledRe.Replace(line, "").Contains(m.Text)).ToList(); if (same.Count > 0) can = same; }
            if (can.Count > 1) { int longest = can.Max(m => m.Norm().Length); can = can.Where(m => m.Norm().Length == longest).ToList(); }
            if (can.Count != 1) return null;
            return new RolledMod { Mod = can[0], IsPrefix = can[0].IsPrefix, Line = line };
        }

        // Reads tablet.log. A roll that isn't certain is left out.
        public static List<TabletRoll> FromLog(IEnumerable<string> lines, TabletMods mods)
        {
            var found = new List<TabletRoll>();
            var there = new Dictionary<string, TabletItem>(); // per slot, in this run
            foreach (string raw in lines)
            {
                Match l = LogRe.Match(raw.TrimEnd());
                if (!l.Success) continue;
                if (l.Groups[1].Value.StartsWith("=== START")) { there.Clear(); continue; }
                Match m = ItemRe.Match(l.Groups[1].Value);
                if (!m.Success) continue;
                var it = new TabletItem { IsTablet = true, Rarity = m.Groups[3].Value, Type = m.Groups[4].Value };
                bool sure = true;
                if (m.Groups[5].Success)
                    foreach (string part in m.Groups[5].Value.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        RolledMod r = Look(mods, it.Type, part);
                        if (r == null) sure = false; else it.Mods.Add(r);
                    }
                string slot = m.Groups[1].Value, orb = m.Groups[2].Value;
                TabletItem was;
                bool known = there.TryGetValue(slot, out was);
                if (sure) there[slot] = it; else there.Remove(slot);
                if (!sure || orb.Length == 0 || !known && orb != Orbs.Alchemy || known && was.Type != it.Type) continue;
                if (WayOf(orb).Length == 0 && orb != Orbs.Wisdom) continue;
                TabletRoll roll = TabletRoll.Of(orb, known ? was : new TabletItem(), it);
                if (roll.Got.Count > 0 && (WayOf(orb) != Later && orb != TabletOrbs.Augment || roll.Got.Count == 1)) found.Add(roll);
            }
            return found;
        }
    }

    // The estimates of POE2_HTC, as they are saved on this PC after the download.
    public class TabletOdds
    {
        public const string Home = "https://github.com/Dboire9/POE2_HTC";
        const string Raw = "https://raw.githubusercontent.com/Dboire9/POE2_HTC/main/data/";

        public string Source { get; set; }
        public string Patch { get; set; }
        public string Read { get; set; }    // yyyy-MM-dd
        public Dictionary<string, double> Weights { get; set; } // by TabletMod.Text

        public TabletOdds() { Source = Home + " by Dboire9, roll counts by Morce Faster, AGPL-3.0"; Patch = ""; Read = ""; Weights = new Dictionary<string, double>(); }

        // Nobody has counted the suffixes that only come on these: the author worked them out from what is for sale.
        static readonly string[] FromListings = { "Abyss", "Breach", "Delirium", "Expedition" };
        public static bool Rough(string type, bool prefix) { return !prefix && FromListings.Contains(type); }

        public double Weight(TabletMod m) { double w; return Weights.TryGetValue(m.Text, out w) ? w : 0; }

        // What a whole side weighs, 0 when one of its weights is missing: then no chance can be worked out.
        public double Total(TabletMods mods, string type, bool prefix)
        {
            List<TabletMod> side = mods.For(type).Where(m => m.IsPrefix == prefix).ToList();
            return side.Any(m => Weight(m) <= 0) ? 0 : side.Sum(m => Weight(m));
        }

        public bool Old() { DateTime d; return !DateTime.TryParseExact(Read, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || (DateTime.Now - d).TotalDays > 7; }

        static readonly Regex RangeRe = new Regex("\\(\\d+-\\d+\\)");
        static string Key(string affix, string text) { return affix + "|" + RangeRe.Replace(text, "#").Trim().ToLowerInvariant(); }

        // json = data/patches/<patch>/mods.json of that project. Its tablet modifiers are found by their words.
        public static TabletOdds From(string json, string patch, TabletMods mods)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            var weights = new Dictionary<string, double>();
            foreach (Dictionary<string, object> m in ((object[])root["mods"]).OfType<Dictionary<string, object>>().Where(m => ("" + m["id"]).StartsWith("Tablets/")))
                foreach (Dictionary<string, object> t in ((object[])m["tiers"]).OfType<Dictionary<string, object>>())
                {
                    string k = Key("" + m["type"], "" + m["text"]);
                    double w = Convert.ToDouble(t["weight"], CultureInfo.InvariantCulture), sum;
                    weights[k] = weights.TryGetValue(k, out sum) ? sum + w : w;
                }
            var odds = new TabletOdds { Patch = patch, Read = DateTime.Now.ToString("yyyy-MM-dd") };
            foreach (TabletMod m in mods.All) { double w; if (weights.TryGetValue(Key(m.Affix, m.Text), out w) && w > 0) odds.Weights[m.Text] = w; }
            if (odds.Weights.Count == 0) throw new Exception("No tablet weights in that file.");
            return odds;
        }

        public static TabletOdds Download(TabletMods mods)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient { Encoding = Encoding.UTF8 })
            {
                web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                Match m = Regex.Match(web.DownloadString(Raw + "shipped-patch.json"), "\"patch\"\\s*:\\s*\"([0-9.]+)\"");
                if (!m.Success) throw new Exception("The page has changed.");
                web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                return From(web.DownloadString(Raw + "patches/" + m.Groups[1].Value + "/mods.json"), m.Groups[1].Value, mods);
            }
        }
    }
}
