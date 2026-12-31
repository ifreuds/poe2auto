// Tablet lists: what combinations are worth, which currency pays best for each tablet, and where the finished ones lie in the tab.
// Nothing here touches the game. TestTablet.cs checks the numbers against simulated tablets.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AutoCraft
{
    // What a tablet with these modifiers sells for. Typed in by the player.
    public class TabletPrice
    {
        public const int Most = 4;
        public List<WantedMod> Mods { get; set; }
        public bool Magic { get; set; }      // looked up for a magic tablet. It counts for a rare one too, unless that has its own price
        public double Price { get; set; }
        public string Coin { get; set; }
        public string Date { get; set; }     // yyyy-MM-dd
        public string League { get; set; }

        public TabletPrice() { Mods = new List<WantedMod>(); Coin = TabletConfig.Chaos; Date = ""; League = ""; }

        public string Key() { return string.Join("|", Mods.Select(m => m.Mod + ">" + m.Min).OrderBy(m => m, StringComparer.Ordinal).ToArray()); }

        public bool Old(string league, DateTime now)
        {
            DateTime d;
            return Price > 0 && (League != league || !DateTime.TryParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || (now.Date - d).TotalDays > 7);
        }

        // Can one tablet have all of them? A magic one has room for one prefix and one suffix, a rare one for two of each.
        public string Problem(TabletMods mods)
        {
            List<TabletMod> l = Mods.Select(m => mods.Get(m.Mod)).Where(m => m != null).ToList();
            int side = Magic ? 1 : 2, pre = l.Count(m => m.IsPrefix), suf = l.Count - pre;
            if (l.Count == 0) return "Tick 1 to 4 modifiers first.";
            if (pre > side || suf > side) return Magic ? "A magic tablet has one prefix and one suffix at most." : "A rare tablet has two prefixes and two suffixes at most.";
            if (l.Where(m => m.Group.Length > 0).GroupBy(m => m.Group).Any(g => g.Count() > 1)) return "Two of these can never be on one tablet.";
            return "";
        }
    }

    // One group of finished tablets in the tab.
    public class TabletGroup
    {
        public string Name { get; set; }     // "" = the name comes from Key
        public List<WantedMod> Mods { get; set; }
        public int Count { get; set; }
        public int Made { get; set; }        // of these, crafted in the last run
        public int Start { get; set; }       // first slot, column by column from the top left
        public double Chaos { get; set; }    // price of one

        public TabletGroup() { Name = ""; Mods = new List<WantedMod>(); }

        public const string Nothing = "Nothing good", Rest = "Not crafted";
    }

    // The last run of a list.
    public class TabletOutcome
    {
        public string When { get; set; }
        public string Time { get; set; }
        public int Crafted { get; set; }
        public double Normal { get; set; }   // chaos for all of them if they had been sold as normal tablets
        public double Orbs { get; set; }     // chaos for the orbs
        public double Expected { get; set; } // what the plan said for all of them, orbs already paid
        public List<TabletGroup> Groups { get; set; }
        public int Rows { get; set; }        // of the tab
        public string Note { get; set; }
        public bool Few { get; set; }        // a run for some of them: the groups are only those

        public TabletOutcome() { Note = ""; When = ""; Time = ""; Groups = new List<TabletGroup>(); }

        public double Worth() { return Groups.Sum(g => g.Made * g.Chaos); }
        public double More() { return Worth() - Orbs - Normal; }
    }

    // Everything for one kind of tablet. A run uses only the open list.
    public class TabletList
    {
        public string Name { get; set; }
        public string Type { get; set; }     // one of TabletMods.Types
        public List<TabletPrice> Prices { get; set; }
        public TabletPrice Normal { get; set; }  // an uncrafted tablet with 10 uses
        public TabletPrice Nothing { get; set; } // a rare one without anything listed
        public bool StopMagic { get; set; }      // a good magic tablet may stay magic
        public Dictionary<string, string> Own { get; set; } // what the player decided against the plan: hits of the magic tablet, choice
        public string Gaps { get; set; }         // see TabletLayout
        public string Seen { get; set; }         // the prices when the plan was accepted
        public string ShowIn { get; set; }       // the currency of averages, "" = the one of the normal tablet
        public TabletOutcome Last { get; set; }

        public TabletList() { Name = ""; Type = "Ritual"; Prices = new List<TabletPrice>(); Normal = new TabletPrice(); Nothing = new TabletPrice(); Own = new Dictionary<string, string>(); Gaps = TabletLayout.Auto; Seen = ""; ShowIn = ""; }

        // Changes when a price changes, so the plan is only shown again when it can be different.
        public string Stamp() { return StopMagic + ";" + string.Join(";", Prices.Concat(new[] { Normal, Nothing }).Select(p => (p.Magic ? "m" : "r") + p.Key() + "=" + p.Price.ToString("0.###", CultureInfo.InvariantCulture) + p.Coin).OrderBy(s => s, StringComparer.Ordinal).ToArray()); }

        // Adds a price, or replaces the one for the same modifiers.
        public void Put(TabletPrice p) { Prices.RemoveAll(x => x.Magic == p.Magic && x.Key() == p.Key()); Prices.Add(p); }
    }

    // What the app does with each tablet, and why.
    public class TabletPlan
    {
        public const string Keep = "keep", Regal = "regal", Alchemy = "alchemy";

        // One kind of magic tablet: which of the listed modifiers it has.
        public class Row
        {
            public ulong Has;
            public string Key = "";
            public List<WantedMod> Mods = new List<WantedMod>(); // empty = nothing listed
            public double Share;                                 // of all magic tablets with two modifiers
            public Dictionary<string, double> Worth = new Dictionary<string, double>(); // chaos on average, orbs already paid
            public Dictionary<int, double> Ends = new Dictionary<int, double>(); // after regal and exalt: how often each price comes out (its place in Prices, -1 = nothing good)
            public string Best = "", Choice = "";                // Choice = Best, or what the player decided
        }

        class Roll { public TabletMod Mod; public ulong Has; public double Part; }

        public readonly List<TabletPrice> Prices;  // the highest first
        public readonly List<Row> Rows;            // the most valuable first
        public readonly double AlchemyWorth, TransmuteWorth, NormalWorth, NothingWorth;
        public readonly bool Guess;                // no weights: every modifier counts as equally likely
        public readonly Dictionary<int, double> AlchemyEnds = new Dictionary<int, double>();
        public double CraftWorth { get { return Math.Max(AlchemyWorth, TransmuteWorth); } }

        readonly TabletList list;
        readonly TabletMods mods;
        readonly Func<TabletPrice, double> chaos;
        readonly List<WantedMod> hits;             // every listed modifier with its minimum, one bit each
        readonly ulong[] need;                     // by price
        readonly double[] worth;
        readonly Dictionary<TabletMod, double> weight = new Dictionary<TabletMod, double>();
        readonly List<Roll>[] rolls = new List<Roll>[2]; // suffixes, prefixes
        readonly double[] total = new double[2];
        readonly Dictionary<ulong, int> bestRare = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, Row> rowOf = new Dictionary<ulong, Row>();
        readonly Dictionary<string, double> cost;

        // What the orbs cost when there is no price from the game's exchange yet (chaos, 2026-12-30).
        public static Dictionary<string, double> OrbCost()
        {
            return new Dictionary<string, double> { { Orbs.Wisdom, 0 }, { TabletOrbs.Transmute, 0.013 }, { TabletOrbs.Augment, 0.012 }, { TabletOrbs.Regal, 0.056 }, { Orbs.Exalted, 0.024 }, { Orbs.Alchemy, 0.044 } };
        }

        public TabletPlan(TabletList list, TabletMods mods, TabletOdds odds, Func<TabletPrice, double> chaos, Dictionary<string, double> cost = null)
        {
            this.list = list; this.mods = mods; this.chaos = chaos; this.cost = cost ?? OrbCost();
            Prices = list.Prices.Where(p => p.Price > 0 && p.Mods.Count > 0 && p.Mods.All(m => mods.Get(m.Mod) != null)).OrderByDescending(p => chaos(p)).ThenByDescending(p => p.Mods.Count).ToList();
            hits = Prices.SelectMany(p => p.Mods).GroupBy(m => m.Mod + ">" + m.Min).Select(g => g.First()).Take(64).ToList();
            need = Prices.Select(p => p.Mods.Aggregate(0ul, (all, m) => all | Bit(m))).ToArray();
            worth = Prices.Select(p => chaos(p)).ToArray();
            NormalWorth = list.Normal.Price > 0 ? chaos(list.Normal) : 0;
            NothingWorth = list.Nothing.Price > 0 ? chaos(list.Nothing) : 0;

            Guess = odds == null || odds.Total(mods, list.Type, true) <= 0 || odds.Total(mods, list.Type, false) <= 0;
            foreach (TabletMod m in mods.For(list.Type)) weight[m] = Guess ? 1 : odds.Weight(m);
            for (int s = 0; s < 2; s++)
            {
                List<TabletMod> side = weight.Keys.Where(m => m.IsPrefix == (s == 1)).ToList();
                total[s] = side.Sum(m => weight[m]);
                rolls[s] = side.SelectMany(m => Levels(m)).ToList();
            }

            AlchemyWorth = Worth(Two(1), Two(0), 0, 1, AlchemyEnds) - Cost(Orbs.Alchemy);
            Rows = MagicRows();
            foreach (Row r in Rows) rowOf[r.Has] = r;
            double sum = 0;
            for (int s = 0; s < 2; s++) foreach (Roll a in rolls[s]) sum += weight[a.Mod] * a.Part * Math.Max(AugmentWorth(a.Has, s == 1), AlchemyWorth);
            TransmuteWorth = sum / (total[0] + total[1]) - Cost(TabletOrbs.Transmute);
        }

        public double Cost(string orb) { double c; return cost.TryGetValue(orb, out c) ? c : 0; }

        ulong Bit(WantedMod w) { int i = hits.FindIndex(h => h.Mod == w.Mod && h.Min == w.Min); return i < 0 ? 0 : 1ul << i; }

        // Every whole number in the range of a modifier is as likely as the others.
        IEnumerable<Roll> Levels(TabletMod m)
        {
            List<WantedMod> mine = hits.Where(h => h.Mod == m.Text).OrderBy(h => h.Min).ToList();
            double left = 1;
            ulong has = 0;
            foreach (WantedMod h in mine)
            {
                double over = !m.HasRange || h.Min <= m.Lowest ? 1 : Math.Max(0, m.Highest - h.Min + 1.0) / (m.Highest - m.Lowest + 1.0);
                if (left > over) yield return new Roll { Mod = m, Has = has, Part = left - over };
                left = over; has |= Bit(h);
            }
            if (left > 0) yield return new Roll { Mod = m, Has = has, Part = left };
        }

        static void Add(Dictionary<ulong, double> to, ulong key, double p) { double was; to.TryGetValue(key, out was); to[key] = was + p; }

        // The second modifier of a side, when this one is there already.
        Dictionary<ulong, double> Second(int side, TabletMod first)
        {
            var d = new Dictionary<ulong, double>();
            Func<TabletMod, bool> open = m => m != first && (first == null || first.Group.Length == 0 || m.Group != first.Group);
            double all = weight.Where(w => w.Key.IsPrefix == (side == 1) && open(w.Key)).Sum(w => w.Value);
            foreach (Roll r in rolls[side]) if (open(r.Mod)) Add(d, r.Has, weight[r.Mod] * r.Part / all);
            return d;
        }

        // Both modifiers of a side, as an alchemy gives them.
        Dictionary<ulong, double> Two(int side)
        {
            var d = new Dictionary<ulong, double>();
            foreach (IGrouping<TabletMod, Roll> g in rolls[side].GroupBy(r => r.Mod))
            {
                Dictionary<ulong, double> second = Second(side, g.Key);
                foreach (Roll a in g) foreach (KeyValuePair<ulong, double> b in second) Add(d, a.Has | b.Key, weight[a.Mod] * a.Part / total[side] * b.Value);
            }
            return d;
        }

        // The average price. ends: how often each price comes out, times share.
        double Worth(Dictionary<ulong, double> pre, Dictionary<ulong, double> suf, ulong has, double share, Dictionary<int, double> ends)
        {
            double sum = 0;
            foreach (KeyValuePair<ulong, double> p in pre)
                foreach (KeyValuePair<ulong, double> s in suf)
                {
                    int i = RareAt(has | p.Key | s.Key);
                    double part = p.Value * s.Value, was;
                    sum += part * PriceAt(i);
                    ends.TryGetValue(i, out was); ends[i] = was + part * share;
                }
            return sum;
        }

        public double PriceAt(int i) { return i < 0 ? NothingWorth : worth[i]; }

        // The price that fits a finished tablet, or -1.
        int Fits(ulong has, bool magic)
        {
            int best = -1;
            for (int i = 0; i < need.Length; i++)
            {
                if ((need[i] & has) != need[i] || magic && !Prices[i].Magic) continue;
                if (!magic && Prices[i].Magic && Enumerable.Range(0, need.Length).Any(j => !Prices[j].Magic && need[j] == need[i])) continue; // the rare one has its own price
                if (best < 0 || worth[i] > worth[best]) best = i;
            }
            return best;
        }

        int RareAt(ulong has)
        {
            int i;
            if (bestRare.TryGetValue(has, out i)) return i;
            i = Fits(has, false);
            return bestRare[has] = i >= 0 && worth[i] < NothingWorth ? -1 : i;
        }

        double Rare(ulong has) { return PriceAt(RareAt(has)); }

        List<Row> MagicRows()
        {
            var rows = new Dictionary<ulong, Row>();
            var sums = new Dictionary<ulong, double>();
            Dictionary<TabletMod, Dictionary<ulong, double>> second = weight.Keys.ToDictionary(m => m, m => Second(m.IsPrefix ? 1 : 0, m));
            foreach (Roll p in rolls[1])
                foreach (Roll s in rolls[0])
                {
                    if (p.Mod.Group.Length > 0 && p.Mod.Group == s.Mod.Group) continue;
                    ulong has = p.Has | s.Has;
                    double share = weight[p.Mod] * p.Part / total[1] * weight[s.Mod] * s.Part / total[0];
                    Row r;
                    if (!rows.TryGetValue(has, out r)) { rows[has] = r = new Row { Has = has, Mods = Named(has) }; sums[has] = 0; }
                    r.Share += share;
                    sums[has] += share * Worth(second[p.Mod], second[s.Mod], has, share, r.Ends);
                }
            foreach (Row r in rows.Values)
            {
                r.Key = string.Join("|", r.Mods.Select(m => m.Mod + ">" + m.Min).ToArray());
                r.Worth[Regal] = sums[r.Has] / r.Share - Cost(TabletOrbs.Regal) - Cost(Orbs.Exalted);
                foreach (int i in r.Ends.Keys.ToList()) r.Ends[i] /= r.Share;
                r.Worth[Alchemy] = AlchemyWorth;
                int magic = Fits(r.Has, true);
                if (list.StopMagic && magic >= 0) r.Worth[Keep] = worth[magic];
                r.Best = r.Worth.OrderByDescending(w => w.Value).First().Key;
                string own;
                r.Choice = list.Own.TryGetValue(r.Key, out own) && r.Worth.ContainsKey(own) ? own : r.Best;
            }
            return rows.Values.OrderByDescending(r => r.Mods.Count > 0).ThenByDescending(r => r.Worth[r.Best]).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        }

        // Of two minimums for one modifier only the higher one is named.
        List<WantedMod> Named(ulong has)
        {
            return hits.Where(h => (Bit(h) & has) != 0).GroupBy(h => h.Mod).Select(g => g.OrderByDescending(h => h.Min).First()).OrderBy(h => h.Mod, StringComparer.Ordinal).ToList();
        }

        // One modifier is there: what an augment brings on average, with the best choice after it.
        double AugmentWorth(ulong has, bool prefix)
        {
            int other = prefix ? 0 : 1;
            double sum = 0;
            foreach (Roll r in rolls[other])
            {
                Row row;
                if (!rowOf.TryGetValue(has | r.Has, out row)) row = null;
                sum += weight[r.Mod] * r.Part / total[other] * (row == null ? AlchemyWorth : row.Worth[row.Choice]);
            }
            return sum - Cost(TabletOrbs.Augment);
        }

        ulong Has(TabletItem it)
        {
            ulong has = 0;
            for (int i = 0; i < hits.Count; i++) { TabletMod m = mods.Get(hits[i].Mod); RolledMod r = it.Has(m); if (r != null && r.Roll >= hits[i].Min) has |= 1ul << i; }
            return has;
        }

        // The currency this tablet needs next, or null when it is done.
        public string Next(TabletItem it)
        {
            if (it.Type != list.Type || it.Corrupted || Prices.Count == 0) return null;
            if (it.Unidentified) return Orbs.Wisdom;
            if (it.Rarity == "Normal") return TransmuteWorth >= AlchemyWorth ? TabletOrbs.Transmute : Orbs.Alchemy;
            ulong has = Has(it);
            if (it.Rarity == "Magic")
            {
                if (it.Mods.Count < 2) return it.Mods.Count == 0 || AugmentWorth(has, it.Mods[0].IsPrefix) >= AlchemyWorth ? TabletOrbs.Augment : Orbs.Alchemy;
                Row r;
                string go = rowOf.TryGetValue(has, out r) ? r.Choice : Fits(has, false) >= 0 ? Regal : Alchemy;
                return go == Keep ? null : go == Regal ? TabletOrbs.Regal : Orbs.Alchemy;
            }
            // a rare one always gets all its modifiers, also when the regal missed (the player wants no tablet with 3)
            return it.Rarity == "Rare" && it.Mods.Count < TabletConfig.FullMods ? Orbs.Exalted : null;
        }

        // For the order inside a group, higher is better. First how high the priced modifiers of its group rolled, then the other
        // listed modifiers, then the rest. A rarer modifier counts more. Without a price only the listed modifiers count.
        public long Quality(TabletItem it)
        {
            int price = PriceOf(it);
            var mine = new HashSet<string>(price < 0 ? new string[0] : Prices[price].Mods.Select(m => m.Mod));
            double rolled = 0, most = 0, listed = 0, other = 0;
            foreach (RolledMod r in it.Mods.Where(m => m.Mod != null))
            {
                double rare = Rarity(r.Mod), part = r.Mod.HasRange ? Math.Max(0, Math.Min(1, (r.Roll - r.Mod.Lowest) / Math.Max(1.0, r.Mod.Highest - r.Mod.Lowest))) : 0;
                if (mine.Contains(r.Mod.Text)) { if (r.Mod.HasRange) { rolled += rare * part; most += rare; } }
                else if (hits.Any(h => h.Mod == r.Mod.Text)) listed += rare * (1 + part);
                else if (price >= 0) other += rare * (1 + part);
            }
            if (most > 0) rolled /= most;
            Func<double, long> small = v => Math.Min(999, (long)Math.Round(v * 10));
            // one step of the first number is a twentieth of the range: closer ones count as equal
            return (((long)Math.Round(rolled * 20) * 1000 + small(listed)) * 1000 + small(other)) * 1000 + (long)Math.Round(rolled * 999);
        }

        // 1 = as common as the average of its side, more = rarer.
        double Rarity(TabletMod m)
        {
            double w;
            if (!weight.TryGetValue(m, out w) || w <= 0) return 1;
            int side = m.IsPrefix ? 1 : 0;
            return Math.Max(0.33, Math.Min(3, total[side] / weight.Keys.Count(k => k.IsPrefix == m.IsPrefix) / w));
        }

        // Which price a finished tablet has: its place in Prices, or -1 for nothing good.
        public int PriceOf(TabletItem it) { return Fits(Has(it), it.Rarity == "Magic"); }
    }

    // Where the groups lie in the tab: column by column from the top left, the highest price first.
    public static class TabletLayout
    {
        public const string Auto = "auto", One = "one", None = "none";
        public const string Scroll = "scroll"; // one empty slot, filled with a Scroll of Wisdom. The tablets go through the inventory then

        // The first slot of each group. Auto: a new column for each group when there is room, or else one empty slot between them.
        // When even that is too much, the cheapest groups lose their gap first.
        // most: not more gaps than this.
        public static int[] Starts(IList<int> counts, int slots, int rows, string gaps, int most = int.MaxValue)
        {
            var start = new int[counts.Count];
            int all = counts.Sum(), at = 0;
            if (all > slots) throw new ArgumentException("more tablets than slots");
            List<int> used = Enumerable.Range(0, counts.Count).Where(i => counts[i] > 0).ToList();
            bool columns = gaps == Auto && used.Sum(i => (counts[i] + rows - 1) / rows) <= slots / rows;
            int free = gaps == None ? 0 : Math.Min(slots - all, most);
            for (int i = 0; i < counts.Count; i++)
            {
                start[i] = at;
                if (counts[i] == 0) continue;
                at += counts[i];
                if (columns) at = (at + rows - 1) / rows * rows;
                else if (free > 0) { at++; free--; }
            }
            return start;
        }

        // The slots between two groups.
        public static List<int> Between(IList<int> counts, int[] start)
        {
            var l = new List<int>();
            int end = -1;
            for (int i = 0; i < counts.Count; i++)
            {
                if (counts[i] == 0) continue;
                if (end >= 0) for (int s = end; s < start[i]; s++) l.Add(s);
                end = start[i] + counts[i];
            }
            return l;
        }
    }
}
