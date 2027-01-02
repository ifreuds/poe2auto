// Tablet lists: which modifiers are good, what combinations are worth, which currency pays best for each tablet, and where the finished ones lie in the tab.
// A group is every marked modifier of a tablet. Its price is typed in by the player. Until then the marks and the other prices only decide the order.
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
        public bool ByHand { get; set; }     // a combination the player added without crafting it. It counts without marks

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

    // How much the player likes one modifier.
    public class TabletMark
    {
        public const int Top = 3, Good = 2, With = 1; // sells alone, better together, counts only next to one of the others
        public string Mod { get; set; }
        public int Level { get; set; }
        public int High { get; set; }        // from this roll on it is a group of its own, 0 = all rolls together
    }

    // A set of numbers, as large as it has to be: which modifiers, with which minimum, are there. It never changes.
    public sealed class Hits : IEquatable<Hits>, IComparable<Hits>, IComparable
    {
        public static readonly Hits None = new Hits(new ulong[0]);
        readonly ulong[] bits; // 64 each, and the last one is never empty
        readonly int hash;

        Hits(ulong[] l)
        {
            int n = l.Length;
            while (n > 0 && l[n - 1] == 0) n--;
            if (n < l.Length) Array.Resize(ref l, n);
            bits = l;
            ulong h = 17;
            foreach (ulong b in l) { h = (h ^ b) * 0x9E3779B97F4A7C15ul; h ^= h >> 29; }
            hash = (int)(h ^ h >> 32);
        }

        public static Hits Of(int i) { var l = new ulong[i / 64 + 1]; l[i / 64] = 1ul << i % 64; return new Hits(l); }
        public static Hits Of(IEnumerable<int> all) { return all.Aggregate(None, (h, i) => h.With(Of(i))); }

        public bool Any { get { return bits.Length > 0; } }
        public int Count { get { int n = 0; foreach (ulong x in bits) for (ulong b = x; b != 0; b &= b - 1) n++; return n; } }
        public bool Has(int i) { return i / 64 < bits.Length && (bits[i / 64] >> i % 64 & 1) != 0; }
        public bool HasAll(Hits o)
        {
            if (o.bits.Length > bits.Length) return false;
            for (int i = 0; i < o.bits.Length; i++) if ((o.bits[i] & ~bits[i]) != 0) return false;
            return true;
        }
        public bool Meets(Hits o) { for (int i = Math.Min(bits.Length, o.bits.Length) - 1; i >= 0; i--) if ((bits[i] & o.bits[i]) != 0) return true; return false; }
        public Hits With(Hits o)
        {
            if (HasAll(o)) return this;
            if (o.HasAll(this)) return o;
            var l = new ulong[Math.Max(bits.Length, o.bits.Length)];
            for (int i = 0; i < l.Length; i++) l[i] = (i < bits.Length ? bits[i] : 0) | (i < o.bits.Length ? o.bits[i] : 0);
            return new Hits(l);
        }
        public Hits Without(Hits o)
        {
            if (!Meets(o)) return this;
            var l = (ulong[])bits.Clone();
            for (int i = Math.Min(l.Length, o.bits.Length) - 1; i >= 0; i--) l[i] &= ~o.bits[i];
            return new Hits(l);
        }
        public List<int> Numbers()
        {
            var l = new List<int>();
            for (int i = 0; i < bits.Length; i++) for (int k = 0; k < 64; k++) if ((bits[i] >> k & 1) != 0) l.Add(i * 64 + k);
            return l;
        }

        public bool Equals(Hits o)
        {
            if (ReferenceEquals(o, null) || o.hash != hash || o.bits.Length != bits.Length) return false;
            for (int i = 0; i < bits.Length; i++) if (bits[i] != o.bits[i]) return false;
            return true;
        }
        public override bool Equals(object o) { return Equals(o as Hits); }
        public override int GetHashCode() { return hash; }
        public int CompareTo(Hits o)
        {
            if (o.bits.Length != bits.Length) return bits.Length.CompareTo(o.bits.Length);
            for (int i = bits.Length - 1; i >= 0; i--) if (bits[i] != o.bits[i]) return bits[i].CompareTo(o.bits[i]);
            return 0;
        }
        public int CompareTo(object o) { return CompareTo((Hits)o); }
    }

    // Tablets with the same marked modifiers.
    public class TabletKind
    {
        public Hits Has = Hits.None;         // none = nothing good
        public bool Magic;
        public List<WantedMod> Mods { get { return mods ?? (mods = Names == null ? new List<WantedMod>() : Names(Has)); } }
        List<WantedMod> mods;
        internal Func<Hits, List<WantedMod>> Names;
        public TabletPrice Own, Low, High;   // typed in for exactly these; the best one it contains; the cheapest one that needs more than these
        public double Worth;                 // chaos. Without a price of its own this is a guess: good enough for the order and for the choice of the orb
        public double Sure;                  // chaos that follows from typed prices, 0 = unknown
        public List<TabletPrice> Same = new List<TabletPrice>(); // prices of higher rolls that equal its own: those tablets are in this group too
        public bool Good { get { return Has.Any; } }
    }

    // One group of finished tablets in the tab.
    public class TabletGroup
    {
        public string Name { get; set; }     // "" = the name comes from Key
        public List<WantedMod> Mods { get; set; }
        public int Count { get; set; }
        public int Made { get; set; }        // of these, crafted in the last run
        public int Start { get; set; }       // first slot, column by column from the top left
        public double Chaos { get; set; }    // price of one, or the least it is worth
        public bool Priced { get; set; }     // it has a price of its own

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
        public List<string> Names { get; set; } // the modifiers in Found
        public List<string> Found { get; set; } // one tablet each: slot, what it was before this run crafted it (n m r, 1 = not known, 0 = not crafted), m r or x (magic, rare, not finished), then modifier:roll
        public int WasMagic { get; set; }    // typed in by the player when Found does not know it: how many were magic
        public int WasRare { get; set; }     // or rare before the crafting
        public double Now { get; set; }      // chaos, what they are worth with the prices of the last look
        public string Run { get; set; }      // when the tablets were crafted, if they were sorted again since then
        [System.Web.Script.Serialization.ScriptIgnore] public string Born { get { return string.IsNullOrEmpty(Run) ? When : Run; } }

        public TabletOutcome() { Note = ""; When = ""; Run = ""; Time = ""; Groups = new List<TabletGroup>(); Names = new List<string>(); Found = new List<string>(); }

        public static string Letter(string rarity) { return rarity == "Normal" ? "n" : rarity == "Magic" ? "m" : "r"; }

        // from: what it was before the crafting, see Found. Empty = not crafted.
        public void Add(TabletItem it, int slot, string from, bool finished)
        {
            Found.Add(slot + " " + (from.Length > 0 ? from : "0") + " " + (!finished ? "x" : it.Rarity == "Magic" ? "m" : "r") + string.Join("", it.Mods.Where(m => m.Mod != null).Select(m =>
            {
                int i = Names.IndexOf(m.Mod.Text);
                if (i < 0) { i = Names.Count; Names.Add(m.Mod.Text); }
                return " " + i + ":" + m.Roll.ToString("0.##", CultureInfo.InvariantCulture);
            }).ToArray()));
        }

        // The tablets as they were after the run.
        public List<TabletSeen> Read(string type, TabletMods mods)
        {
            var l = new List<TabletSeen>();
            foreach (string f in Found)
            {
                string[] p = f.Split(' ');
                var it = new TabletItem { IsTablet = true, Type = type, Rarity = p[2] == "m" ? "Magic" : "Rare" };
                foreach (string m in p.Skip(3))
                {
                    TabletMod mod = mods.Get(Names[int.Parse(m.Split(':')[0])]);
                    if (mod != null) it.Mods.Add(new RolledMod { Mod = mod, IsPrefix = mod.IsPrefix, Roll = double.Parse(m.Split(':')[1], CultureInfo.InvariantCulture) });
                }
                l.Add(new TabletSeen { Slot = int.Parse(p[0]), From = p[1] == "0" ? "" : p[1], Finished = p[2] != "x", Item = it });
            }
            return l;
        }

        // Sorting alone crafts nothing. What the run before it made and paid stays.
        public void SortedOnly(TabletOutcome before)
        {
            if (before == null || before.Found.Count == 0 || Few != before.Few) return;
            Run = before.Born; Time = before.Time; Crafted = before.Crafted; Normal = before.Normal; Orbs = before.Orbs; Expected = before.Expected;
            Func<TabletOutcome, string, string> same = (o, f) => string.Join(" ", f.Split(' ').Skip(3).Select(m => o.Names[int.Parse(m.Split(':')[0])] + m.Substring(m.IndexOf(':'))).ToArray());
            WasMagic = before.WasMagic; WasRare = before.WasRare;
            var made = before.Found.Where(f => f.Split(' ')[1] != "0").Select(f => new { Text = same(before, f), From = f.Split(' ')[1] }).ToList();
            for (int i = 0; i < Found.Count; i++)
            {
                int at = made.FindIndex(m => m.Text == same(this, Found[i]));
                if (at < 0) continue;
                string[] p = Found[i].Split(' '); p[1] = made[at].From; Found[i] = string.Join(" ", p);
                made.RemoveAt(at);
            }
        }

        public double Worth() { return Now > 0 ? Now : Groups.Sum(g => g.Made * g.Chaos); }
        public double More() { return Worth() - Orbs - Normal; }
    }

    // One run of the past, with the prices it was last seen with. All values in chaos.
    public class TabletPast
    {
        public string When { get; set; }
        public string Time { get; set; }
        public string Name { get; set; }     // of the list
        public string Type { get; set; }
        public string League { get; set; }
        public string Coin { get; set; }     // the currency it is shown in
        public int Count { get; set; }       // crafted
        public int Rows { get; set; }
        public int Normal { get; set; }      // how they were at the start
        public int Magic { get; set; }
        public int Rare { get; set; }
        public int Open { get; set; }        // good ones without a price of their own
        public double Start { get; set; }    // if they had been sold as they were, 0 = not known
        public double Now { get; set; }
        public double Orbs { get; set; }
        public List<TabletPastGroup> Groups { get; set; }

        public TabletPast() { When = ""; Time = ""; Name = ""; Type = ""; League = ""; Coin = TabletConfig.Chaos; Groups = new List<TabletPastGroup>(); }

        [System.Web.Script.Serialization.ScriptIgnore] public bool Known { get { return Start > 0; } }
        [System.Web.Script.Serialization.ScriptIgnore] public double More { get { return Now - Orbs - Start; } }
        [System.Web.Script.Serialization.ScriptIgnore] public DateTime Day { get { DateTime d; return DateTime.TryParse(When, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; } }
    }

    public class TabletPastGroup
    {
        public List<WantedMod> Mods { get; set; }
        public bool Good { get; set; }
        public bool Magic { get; set; }
        public bool Priced { get; set; }     // it had a price of its own
        public int Made { get; set; }        // crafted in this run
        public double Chaos { get; set; }    // one of them, or the least it is worth
        public List<int> Slots { get; set; } // where they lay in the tab

        public TabletPastGroup() { Mods = new List<WantedMod>(); Slots = new List<int>(); }
    }

    public class TabletSeen { public int Slot; public string From = ""; public bool Finished; public TabletItem Item; public bool Made { get { return From.Length > 0; } } }

    // The tablets of the last run: what they were worth before it and what they are worth now, in chaos.
    public class TabletTotal
    {
        public int Count, Normal, Magic, Rare; // how they were at the start
        public int Open;        // good ones without a price of their own
        public bool Counted;    // the app saw them at the start. If not, the player says how many were magic and rare
        public bool Crafted;    // the orbs are known
        public double Start, Now, Orbs;
        public double More { get { return Now - Orbs - Start; } }
    }

    // A better mark for one modifier, learned from the typed prices.
    public class TabletAdvice
    {
        public string Mod;
        public int From, To;    // levels, see TabletMark
        public bool Alone;      // the price without any other good modifier decided it
        public int Lose, Pay;   // combinations below and from the price of a normal tablet
        public int Tablets;     // of the last run, in these combinations
        public bool Magic;      // the price of a magic tablet with only this decided it
        public bool Few { get { return !Magic && Math.Max(Tablets, Lose + Pay) < 3; } } // too few to be sure
    }

    // Everything for one kind of tablet. A run uses only the open list.
    public class TabletList
    {
        public string Name { get; set; }
        public string Type { get; set; }     // one of TabletMods.Types
        public List<TabletMark> Marks { get; set; }
        public List<TabletPrice> Prices { get; set; }
        public List<TabletPrice> Alone { get; set; } // magic tablets with one modifier and a good roll. Only to see what it is worth alone, the groups don't use them
        public TabletPrice Normal { get; set; }  // an uncrafted tablet with 10 uses
        public TabletPrice Nothing { get; set; } // a rare one without anything listed
        public TabletPrice Magic { get; set; }   // a magic one, before crafting
        public bool StopMagic { get; set; }      // a good magic tablet may stay magic
        public Dictionary<string, string> Own { get; set; } // what the player decided against the plan: hits of the magic tablet, choice
        public string Gaps { get; set; }         // see TabletLayout
        public string ShowIn { get; set; }       // the currency of averages, "" = the one of the normal tablet
        public TabletOutcome Last { get; set; }

        public TabletList() { Name = ""; Type = "Ritual"; Marks = new List<TabletMark>(); Prices = new List<TabletPrice>(); Alone = new List<TabletPrice>(); Normal = new TabletPrice(); Nothing = new TabletPrice(); Magic = new TabletPrice(); Own = new Dictionary<string, string>(); Gaps = TabletLayout.Auto; ShowIn = ""; }

        // Something to look for: a modifier that is good without another one, or a combination of the player.
        public bool Ready { get { return Marks.Any(m => m.Level >= TabletMark.Good) || Prices.Any(p => p.ByHand && p.Price > 0); } }

        public int LevelOf(string mod) { TabletMark m = Marks.FirstOrDefault(x => x.Mod == mod); return m == null ? 0 : m.Level; }

        // The same level again takes the mark away.
        public void Mark(string mod, int level)
        {
            TabletMark m = Marks.FirstOrDefault(x => x.Mod == mod);
            if (m == null) Marks.Add(new TabletMark { Mod = mod, Level = level });
            else if (m.Level == level) Marks.Remove(m);
            else m.Level = level;
        }

        // Lists from before version 1.25 only had prices: a modifier with its own price is a top one, the others are good.
        public void MarkFromPrices(TabletMods mods)
        {
            foreach (TabletPrice p in Prices.Where(p => p.Price > 0).OrderBy(p => p.Mods.Count))
                foreach (WantedMod w in p.Mods.Where(w => mods.Get(w.Mod) != null))
                {
                    TabletMark m = Marks.FirstOrDefault(x => x.Mod == w.Mod);
                    if (m == null) Marks.Add(m = new TabletMark { Mod = w.Mod, Level = p.Mods.Count == 1 ? TabletMark.Top : TabletMark.Good });
                    if (w.Min > mods.Get(w.Mod).Lowest) m.High = Math.Max(m.High, w.Min);
                }
        }

        public TabletPrice AloneOf(string mod) { return Alone.FirstOrDefault(p => p.Mods.Count == 1 && p.Mods[0].Mod == mod); }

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
            public Hits Has;
            public string Key = "";
            public List<WantedMod> Mods = new List<WantedMod>(); // empty = nothing listed
            public double Share;                                 // of all magic tablets with two modifiers
            public Dictionary<string, double> Worth = new Dictionary<string, double>(); // chaos on average, orbs already paid
            public Dictionary<TabletKind, double> Ends { get { return ends ?? (ends = Find(this)); } } // after regal and exalt: how often each kind comes out
            Dictionary<TabletKind, double> ends;
            internal Func<Row, Dictionary<TabletKind, double>> Find; // only worked out when somebody looks
            public string Best = "", Choice = "";                // Choice = Best, or what the player decided
        }

        class Roll { public TabletMod Mod; public Hits Has; public double Part; public int At; } // At: in the rolls of its side
        // A modifier that this type can have. Steps: the rolls where a mark says something new
        class Side { public TabletMod Mod; public double Weight, Rest; public List<Roll> Rolls; public List<int> Steps; public Hits Me; } // Rest: what can come next to it

        public readonly List<TabletPrice> Prices;  // the ones that count, the highest first: all their modifiers are marked
        public readonly List<Row> Rows;            // the most valuable first
        public readonly double AlchemyWorth, TransmuteWorth, NormalWorth, MagicWorth, NothingWorth;
        public readonly bool Guess;                // no weights: every modifier counts as equally likely
        public readonly Dictionary<TabletKind, double> AlchemyEnds = new Dictionary<TabletKind, double>();
        public double CraftWorth { get { return Math.Max(AlchemyWorth, TransmuteWorth); } }

        readonly TabletList list;
        readonly TabletMods mods;
        readonly Func<TabletPrice, double> chaos;
        readonly List<WantedMod> hits;             // every marked modifier with its minimum, a number each. A higher minimum always comes with the lower ones
        readonly int[] level;                      // by hit
        readonly Hits[] need;                      // by price
        readonly bool[] pays, hidden;              // by price. hidden: a magic price, but the rare one has its own
        readonly Dictionary<string, int> modAt = new Dictionary<string, int>(); // a number for each modifier of the hits
        readonly int[] modOf;                      // by hit
        readonly Dictionary<Hits, List<int>> byMods = new Dictionary<Hits, List<int>>(); // the prices for exactly these modifiers
        readonly int longest;                      // modifiers in the price with the most of them
        readonly List<int>[] withMod;              // the prices that ask for this modifier
        readonly double[] worth;
        readonly Dictionary<TabletMod, double> weight = new Dictionary<TabletMod, double>();
        readonly List<Roll>[] rolls = new List<Roll>[2]; // suffixes, prefixes
        readonly double[] total = new double[2];
        readonly List<Side>[] sides = new List<Side>[2];
        readonly Dictionary<Hits, TabletKind>[] kinds = { new Dictionary<Hits, TabletKind>(), new Dictionary<Hits, TabletKind>() }; // rare, magic
        readonly Dictionary<Hits, Row> rowOf = new Dictionary<Hits, Row>();
        readonly Dictionary<string, double> cost;

        // What the orbs cost when there is no price from the game's exchange yet (chaos, 2026-12-30).
        public static Dictionary<string, double> OrbCost()
        {
            return new Dictionary<string, double> { { Orbs.Wisdom, 0 }, { TabletOrbs.Transmute, 0.013 }, { TabletOrbs.Augment, 0.012 }, { TabletOrbs.Regal, 0.056 }, { Orbs.Exalted, 0.024 }, { Orbs.Alchemy, 0.044 } };
        }

        public TabletPlan(TabletList list, TabletMods mods, TabletOdds odds, Func<TabletPrice, double> chaos, Dictionary<string, double> cost = null, List<TabletPrice> prices = null)
        {
            this.list = list; this.mods = mods; this.chaos = chaos; this.cost = cost ?? OrbCost();
            List<TabletMark> marks = list.Marks.Where(m => m.Level > 0 && mods.Get(m.Mod) != null).ToList();
            NormalWorth = list.Normal.Price > 0 ? chaos(list.Normal) : 0;
            // a price counts when its modifiers are marked, or when it pays: then marks are not needed
            List<TabletPrice> known = (prices ?? list.Prices).Where(p => p.Price > 0 && p.Mods.Count > 0 && p.Mods.All(w => mods.Get(w.Mod) != null)).ToList();
            var named = new HashSet<string>(marks.Select(m => m.Mod).Concat(known.Where(Pays).SelectMany(p => p.Mods).Select(w => w.Mod)));
            List<TabletPrice> can = known.Where(p => p.Mods.All(w => named.Contains(w.Mod))).OrderByDescending(p => chaos(p)).ThenByDescending(p => p.Mods.Count).ToList();
            hits = marks.Select(m => new WantedMod { Mod = m.Mod }).Concat(marks.Select(m => new WantedMod { Mod = m.Mod, Min = m.High })).Concat(can.SelectMany(p => p.Mods))
                .Select(w => new WantedMod { Mod = w.Mod, Min = Least(w) }).GroupBy(w => w.Mod + ">" + w.Min).Select(g => g.First()).ToList();
            level = hits.Select(h => list.LevelOf(h.Mod)).ToArray();
            foreach (WantedMod h in hits) if (!modAt.ContainsKey(h.Mod)) modAt[h.Mod] = modAt.Count;
            modOf = hits.Select(h => modAt[h.Mod]).ToArray();
            List<int> goods = new List<int>(), highs = new List<int>(), extras = new List<int>();
            for (int i = 0; i < hits.Count; i++)
            {
                TabletMark m = marks.FirstOrDefault(x => x.Mod == hits[i].Mod);
                if (level[i] >= TabletMark.Good) goods.Add(i);
                if (m != null && hits[i].Min > 0 && hits[i].Min == Least(new WantedMod { Mod = m.Mod, Min = m.High })) highs.Add(i);
                if (m == null || hits[i].Min > 0 && hits[i].Min != Least(new WantedMod { Mod = m.Mod, Min = m.High })) extras.Add(i);
            }
            good = Hits.Of(goods); high = Hits.Of(highs); extra = Hits.Of(extras);
            Prices = can;
            var bits = new Dictionary<string, Hits>();
            foreach (WantedMod h in hits) bits[h.Mod + ">" + h.Min] = Bits(h);
            need = Prices.Select(p => p.Mods.Aggregate(Hits.None, (all, w) => all.With(bits[w.Mod + ">" + Least(w)]))).ToArray();
            pays = Prices.Select(p => Pays(p)).ToArray();
            var rare = new HashSet<Hits>(need.Where((n, i) => !Prices[i].Magic));
            hidden = Prices.Select((p, i) => p.Magic && rare.Contains(need[i])).ToArray();
            longest = Prices.Select(p => p.Mods.Select(w => w.Mod).Distinct().Count()).DefaultIfEmpty(0).Max();
            withMod = modAt.Select(m => new List<int>()).ToArray();
            for (int i = 0; i < need.Length; i++)
            {
                Hits who = ModsOf(need[i]);
                List<int> l;
                if (!byMods.TryGetValue(who, out l)) byMods[who] = l = new List<int>();
                l.Add(i);
                foreach (int m in who.Numbers()) withMod[m].Add(i);
            }
            worth = Prices.Select(p => chaos(p)).ToArray();
            MagicWorth = list.Magic.Price > 0 ? chaos(list.Magic) : 0;
            NothingWorth = list.Nothing.Price > 0 ? chaos(list.Nothing) : 0;
            nothing = new TabletKind { Worth = NothingWorth, Sure = NothingWorth };

            Guess = odds == null || odds.Total(mods, list.Type, true) <= 0 || odds.Total(mods, list.Type, false) <= 0;
            foreach (TabletMod m in mods.For(list.Type)) weight[m] = Guess ? 1 : odds.Weight(m);
            for (int s = 0; s < 2; s++)
            {
                List<TabletMod> side = weight.Keys.Where(m => m.IsPrefix == (s == 1)).ToList();
                total[s] = side.Sum(m => weight[m]);
                sides[s] = side.Select(m => new Side { Mod = m, Weight = weight[m], Rolls = Levels(m).ToList(), Rest = Math.Max(1e-9, side.Where(o => Fit(m, o)).Sum(o => weight[o])), Me = modAt.ContainsKey(m.Text) ? Hits.Of(modAt[m.Text]) : Hits.None }).ToList();
                rolls[s] = sides[s].SelectMany(m => m.Rolls).ToList();
                for (int i = 0; i < rolls[s].Count; i++) rolls[s][i].At = i;
                foreach (Side m in sides[s]) m.Steps = Enumerable.Range(0, m.Rolls.Count).Where(i => i == 0 || !m.Rolls[i].Has.Without(extra).Equals(m.Rolls[i - 1].Has.Without(extra))).ToList();
            }

            var after = new double[rolls[1].Count, rolls[0].Count];
            AlchemyWorth = Four(after) - Cost(Orbs.Alchemy);
            Rows = MagicRows(after);
            foreach (Row r in Rows) rowOf[r.Has] = r;
            double sum = 0;
            for (int s = 0; s < 2; s++) foreach (Roll a in rolls[s]) sum += weight[a.Mod] * a.Part * Math.Max(AugmentWorth(a.Has, s == 1), AlchemyWorth);
            TransmuteWorth = sum / (total[0] + total[1]) - Cost(TabletOrbs.Transmute);
        }

        public double Cost(string orb) { double c; return cost.TryGetValue(orb, out c) ? c : 0; }

        readonly Hits good;                        // the hits that make a tablet good without another one
        readonly TabletKind nothing;
        readonly Hits high;                        // hits of high rolls that the player split off
        readonly Hits extra;                       // hits that only a price asks for, not a mark: they count when the whole combination is there

        bool Pays(TabletPrice p) { return NormalWorth > 0 ? chaos(p) > NormalWorth : p.ByHand; }

        // Without the parts of combinations that are not complete, so they make no groups of their own.
        Hits Clean(Hits has) { return Clean(has, Inside(ModsOf(has))); }
        Hits Clean(Hits has, List<int> inside)
        {
            if (!has.Meets(extra)) return has;
            Hits rest = extra;
            foreach (int i in inside) if (has.HasAll(need[i])) rest = rest.Without(need[i]);
            return has.Without(rest);
        }

        Hits ModsOf(Hits has) { Hits l = Hits.None; foreach (int i in has.Numbers()) l = l.With(Hits.Of(modOf[i])); return l; }

        // The prices that ask only for these modifiers, the highest first.
        readonly Dictionary<Hits, List<int>> insides = new Dictionary<Hits, List<int>>();
        List<int> Inside(Hits who)
        {
            List<int> l;
            if (insides.TryGetValue(who, out l)) return l;
            l = new List<int>();
            List<int> n = who.Numbers(), some;
            if (n.Count > 6) l = Enumerable.Range(0, need.Length).Where(i => who.HasAll(ModsOf(need[i]))).ToList();
            else
            {
                for (int pick = 1; pick < 1 << n.Count; pick++) if (byMods.TryGetValue(Hits.Of(n.Where((m, i) => (pick >> i & 1) != 0)), out some)) l.AddRange(some);
                l.Sort();
            }
            return insides[who] = l;
        }

        int Least(WantedMod w) { return w.Min <= mods.Get(w.Mod).Lowest ? 0 : w.Min; }

        // The modifier with this minimum and every lower one.
        Hits Bits(WantedMod w)
        {
            int min = Least(w);
            return Hits.Of(Enumerable.Range(0, hits.Count).Where(i => hits[i].Mod == w.Mod && hits[i].Min <= min));
        }

        // Every whole number in the range of a modifier is as likely as the others.
        IEnumerable<Roll> Levels(TabletMod m)
        {
            List<WantedMod> mine = hits.Where(h => h.Mod == m.Text).OrderBy(h => h.Min).ToList();
            double left = 1;
            Hits has = Hits.None;
            foreach (WantedMod h in mine)
            {
                double over = !m.HasRange || h.Min <= m.Lowest ? 1 : Math.Max(0, m.Highest - h.Min + 1.0) / (m.Highest - m.Lowest + 1.0);
                if (left > over) yield return new Roll { Mod = m, Has = has, Part = left - over };
                left = over; has = has.With(Bits(h));
            }
            if (left > 0) yield return new Roll { Mod = m, Has = has, Part = left };
        }

        // Can both be on one tablet?
        static bool Fit(TabletMod a, TabletMod b) { return a != b && (a.Group.Length == 0 || a.Group != b.Group); }

        // All sets of four modifiers, each one only once. Of the rolls only those matter that a mark or a price for these modifiers
        // asks for, so a long list of prices costs little. each: gets the chance of every outcome among the tablets with this set.
        // step: for each of the four, which roll starts there.
        void Outcomes(Side a, Side b, Side c, Side d, Action<int, int, int, int, double, TabletKind> each, List<int>[] step)
        {
            Side[] four = { a, b, c, d };
            List<int> inside = Inside(a.Me.With(b.Me).With(c.Me).With(d.Me));
            for (int i = 0; i < 4; i++)
            {
                Side m = four[i];
                step[i] = m.Steps;
                if (m.Rolls.Count == 1 || inside.Count == 0) continue;
                List<int> l = null;
                foreach (int p in inside)
                {
                    int at = StartOf(m, p);
                    if (at <= 0 || (l ?? m.Steps).Contains(at)) continue;
                    if (l == null) l = m.Steps.ToList();
                    l.Add(at);
                }
                if (l != null) { l.Sort(); step[i] = l; }
            }
            double[][] part = four.Select((m, i) => step[i].Select((from, k) => { double sum = 0; for (int r = from; r < (k + 1 < step[i].Count ? step[i][k + 1] : m.Rolls.Count); r++) sum += m.Rolls[r].Part; return sum; }).ToArray()).ToArray();
            for (int i = 0; i < part[0].Length; i++) for (int j = 0; j < part[1].Length; j++)
            {
                Hits pre = a.Rolls[step[0][i]].Has.With(b.Rolls[step[1][j]].Has);
                for (int k = 0; k < part[2].Length; k++) for (int l = 0; l < part[3].Length; l++)
                    each(i, j, k, l, part[0][i] * part[1][j] * part[2][k] * part[3][l], KindOf(pre.With(c.Rolls[step[2][k]].Has).With(d.Rolls[step[3][l]].Has), false, inside));
            }
        }

        // The first roll of this modifier that is high enough for a price, 0 = the price does not ask for more.
        readonly Dictionary<long, int> starts = new Dictionary<long, int>();
        int StartOf(Side m, int price)
        {
            if (!m.Me.Any) return 0;
            int who = modAt[m.Mod.Text], at;
            long key = (long)price << 32 | (uint)who;
            if (starts.TryGetValue(key, out at)) return at;
            List<int> mine = need[price].Numbers().Where(i => modOf[i] == who).ToList();
            Hits all = Hits.Of(mine);
            at = mine.Count == 0 ? 0 : m.Rolls.FindIndex(r => r.Has.HasAll(all));
            return starts[key] = at;
        }

        // The average price after an alchemy. after: gets the average for each pair of first rolls, as a regal and an exalt make it.
        double Four(double[,] after)
        {
            double all = 0;
            var step = new List<int>[4];
            List<Side> pre = sides[1], suf = sides[0];
            for (int a = 0; a < pre.Count; a++) for (int b = a + 1; b < pre.Count; b++) if (Fit(pre[a].Mod, pre[b].Mod))
                for (int c = 0; c < suf.Count; c++) for (int d = c + 1; d < suf.Count; d++) if (Fit(suf[c].Mod, suf[d].Mod))
                {
                    Side[] four = { pre[a], pre[b], suf[c], suf[d] };
                    // next to b comes a with this chance, and so on
                    double ab = pre[a].Weight / pre[b].Rest, ba = pre[b].Weight / pre[a].Rest, cd = suf[c].Weight / suf[d].Rest, dc = suf[d].Weight / suf[c].Rest;
                    double chance = (pre[a].Weight * ba + pre[b].Weight * ab) / total[1] * (suf[c].Weight * dc + suf[d].Weight * cd) / total[0];
                    double sum = 0;
                    double[][,] with = null;
                    Outcomes(pre[a], pre[b], suf[c], suf[d], (i, j, k, l, part, kind) =>
                    {
                        if (with == null) with = new[] { new double[step[0].Count, step[2].Count], new double[step[0].Count, step[3].Count], new double[step[1].Count, step[2].Count], new double[step[1].Count, step[3].Count] };
                        double v = part * kind.Worth, was;
                        sum += v;
                        with[0][i, k] += v; with[1][i, l] += v; with[2][j, k] += v; with[3][j, l] += v;
                        AlchemyEnds.TryGetValue(kind, out was); AlchemyEnds[kind] = was + part * chance;
                    }, step);
                    all += chance * sum;
                    for (int n = 0; n < 4; n++)
                    {
                        Side p = four[n / 2], s = four[2 + n % 2];
                        List<int> ps = step[n / 2], ss = step[2 + n % 2];
                        double other = (n / 2 == 0 ? ba : ab) * (n % 2 == 0 ? dc : cd);
                        for (int i = 0; i < ps.Count; i++)
                        {
                            int pEnd = i + 1 < ps.Count ? ps[i + 1] : p.Rolls.Count;
                            double pPart = 0; for (int x = ps[i]; x < pEnd; x++) pPart += p.Rolls[x].Part;
                            for (int k = 0; k < ss.Count; k++)
                            {
                                int sEnd = k + 1 < ss.Count ? ss[k + 1] : s.Rolls.Count;
                                double sPart = 0; for (int y = ss[k]; y < sEnd; y++) sPart += s.Rolls[y].Part;
                                double v = other * with[n][i, k] / (pPart * sPart);
                                for (int x = ps[i]; x < pEnd; x++) for (int y = ss[k]; y < sEnd; y++) after[p.Rolls[x].At, s.Rolls[y].At] += v;
                            }
                        }
                    }
                }
            return all;
        }

        // What becomes of a magic tablet after a regal and an exalt, for the page that explains it.
        Dictionary<TabletKind, double> EndsOf(Row row)
        {
            var ends = new Dictionary<TabletKind, double>();
            double all = 0;
            var step = new List<int>[4];
            foreach (Side p in sides[1]) foreach (Roll x in p.Rolls) foreach (Side s in sides[0]) foreach (Roll y in s.Rolls)
            {
                if (p.Mod.Group.Length > 0 && p.Mod.Group == s.Mod.Group || !x.Has.With(y.Has).Equals(row.Has)) continue;
                double share = p.Weight * x.Part * s.Weight * y.Part;
                all += share;
                Side one = new Side { Mod = p.Mod, Me = p.Me, Rolls = new List<Roll> { new Roll { Mod = p.Mod, Has = x.Has, Part = 1 } }, Steps = new List<int> { 0 } };
                Side two = new Side { Mod = s.Mod, Me = s.Me, Rolls = new List<Roll> { new Roll { Mod = s.Mod, Has = y.Has, Part = 1 } }, Steps = new List<int> { 0 } };
                foreach (Side p2 in sides[1].Where(o => Fit(p.Mod, o.Mod))) foreach (Side s2 in sides[0].Where(o => Fit(s.Mod, o.Mod)))
                {
                    double chance = share * p2.Weight / p.Rest * s2.Weight / s.Rest;
                    Outcomes(one, p2, two, s2, (i, j, k, l, part, kind) => { double was; ends.TryGetValue(kind, out was); ends[kind] = was + part * chance; }, step);
                }
            }
            foreach (TabletKind k in ends.Keys.ToList()) ends[k] /= all;
            return ends;
        }

        // Good: a Top or Good modifier, or a combination that sells for more than a normal tablet, whatever its marks are.
        bool IsGood(Hits has, bool magic, List<int> inside)
        {
            if (has.Meets(good)) return true;
            foreach (int i in inside) if (pays[i] && (!magic || Prices[i].Magic) && has.HasAll(need[i])) return true;
            return false;
        }

        // The group of a finished tablet and what it is worth.
        TabletKind KindOf(Hits has, bool magic) { return KindOf(has, magic, Inside(ModsOf(has))); }
        TabletKind KindOf(Hits has, bool magic, List<int> inside)
        {
            has = Clean(has, inside);
            if (!IsGood(has, magic, inside)) return nothing;
            // high rolls are only a group of their own when they sell for something else
            TabletKind k = Any(has, magic);
            if (k.Own == null || !has.Meets(high)) return k;
            TabletKind all = Any(Clean(has.Without(high), inside), magic);
            return all.Own != null && Math.Abs(all.Sure - k.Sure) < 0.0001 ? all : k;
        }

        // The same without a look at the marks.
        TabletKind Any(Hits has, bool magic)
        {
            TabletKind k;
            Dictionary<Hits, TabletKind> known = kinds[magic ? 1 : 0];
            if (known.TryGetValue(has, out k)) return k;
            k = new TabletKind { Has = has, Magic = magic, Names = Named };
            Hits mine = ModsOf(has);
            List<int> who = mine.Numbers(), inside = Inside(mine);
            int own = -1, low = -1, above = -1, near = -1; // near: the one with the most modifiers of those it contains
            foreach (int i in inside)
            {
                if (!magic && hidden[i] || !has.HasAll(need[i])) continue;
                // a rare tablet sells for at least the price of a magic one, not the other way round
                if (need[i].Equals(has) && Prices[i].Magic == magic) { if (own < 0) own = i; }
                else if (!magic || Prices[i].Magic)
                {
                    if (low < 0) low = i;
                    if (near < 0 || need[i].Count > need[near].Count) near = i;
                }
            }
            // prices that ask for more: for other modifiers too, or only for higher rolls when no price has that many
            IEnumerable<int> more = who.Count >= longest ? inside : who.Count == 0 ? Enumerable.Range(0, need.Length) : withMod[who.OrderBy(m => withMod[m].Count).First()];
            foreach (int i in more) if (Prices[i].Magic == magic && need[i].HasAll(has) && !need[i].Equals(has)) above = i;
            double v = near < 0 ? NothingWorth > 0 ? NothingWorth : 1 : worth[near];
            foreach (int i in (near < 0 ? has : has.Without(need[near])).Numbers()) v *= hits[i].Min > 0 ? 1.1 : level[i] == 0 ? 1 : level[i] == TabletMark.Top ? 8 : level[i] == TabletMark.Good ? 2 : 1.5;
            if (above >= 0) v = Math.Min(v, worth[above]);
            if (low >= 0) v = Math.Max(v, worth[low]);
            if (own >= 0) v = worth[own];
            k.Own = own < 0 ? null : Prices[own]; k.Low = low < 0 ? null : Prices[low]; k.High = above < 0 || low >= 0 && worth[above] < worth[low] ? null : Prices[above];
            k.Worth = v; k.Sure = own >= 0 ? v : low >= 0 ? worth[low] : 0;
            if (own >= 0 && !has.Meets(high)) k.Same = more.Where(i => i != own && Prices[i].Magic == magic && !need[i].Equals(has) && Math.Abs(worth[i] - v) < 0.0001 && Clean(need[i].Without(high)).Equals(has)).Select(i => Prices[i]).ToList();
            return known[has] = k;
        }

        public TabletKind Kind(TabletItem it) { return KindOf(Has(it), it.Rarity == "Magic"); }

        // Chaos it brings for sure: its price, also when its modifiers count for nothing by now, or else the lowest price of such a tablet.
        public double Least(TabletItem it)
        {
            bool magic = it.Rarity == "Magic";
            double floor = magic ? MagicWorth : NothingWorth;
            Hits has = Clean(Has(it));
            if (!has.Any) return floor;
            TabletKind k = Any(has, magic);
            return k.Own != null ? k.Sure : Math.Max(k.Sure, floor);
        }

        // Is this combination known to sell for less than a normal tablet?
        public bool Below(TabletKind k)
        {
            return NormalWorth > 0 && k.Good && (k.Own != null ? k.Sure < NormalWorth : k.Low == null && k.High != null && chaos(k.High) <= NormalWorth);
        }

        // The last run: before and after. A tablet that was sorted only does not count when others were crafted.
        public TabletTotal Total(TabletOutcome o)
        {
            List<TabletSeen> l = o.Read(list.Type, mods).Where(t => t.Finished).ToList();
            var s = new TabletTotal { Crafted = o.Crafted > 0 && l.Any(t => t.Made) };
            if (s.Crafted) l = l.Where(t => t.Made).ToList();
            s.Count = l.Count; s.Counted = s.Crafted && l.All(t => t.From != "1");
            s.Magic = s.Counted ? l.Count(t => t.From == "m") : Math.Max(0, Math.Min(o.WasMagic, s.Count));
            s.Rare = s.Counted ? l.Count(t => t.From == "r") : Math.Max(0, Math.Min(o.WasRare, s.Count - s.Magic));
            s.Normal = s.Count - s.Magic - s.Rare;
            s.Start = s.Normal * NormalWorth + s.Magic * MagicWorth + s.Rare * NothingWorth;
            s.Orbs = s.Crafted ? o.Orbs : 0;
            s.Now = l.Sum(t => Least(t.Item));
            s.Open = l.Count(t => { TabletKind k = Kind(t.Item); return k.Good && k.Own == null; });
            return s;
        }

        // A magic tablet with only this one brings clearly more than a normal one. The opposite says little: it can still pay next to others.
        bool Sells(string mod, Func<TabletPrice, bool> use) { TabletPrice p = list.AloneOf(mod); return p != null && p.Price > 0 && use(p) && chaos(p) > NormalWorth * 1.2; }

        // Marks that fit the typed prices better. seen: the tablets of the last run, use: does this price still count?
        // A modifier that is only worth it next to a Top one is no good one, and one that sells alone is a Top one.
        public List<TabletAdvice> Advice(IEnumerable<TabletItem> seen, Func<TabletPrice, bool> use)
        {
            var l = new List<TabletAdvice>();
            if (NormalWorth <= 0) return l;
            List<int> all = Enumerable.Range(0, Prices.Count).Where(i => !Prices[i].Magic && use(Prices[i])).ToList();
            List<Hits> has = seen.Where(t => t.Rarity == "Rare").Select(t => Clean(Has(t))).ToList();
            foreach (TabletMark mark in list.Marks.Where(m => m.Level > 0))
            {
                List<int> mine = all.Where(i => Prices[i].Mods.Any(w => w.Mod == mark.Mod)).ToList();
                Func<int, int> others = i => Prices[i].Mods.Where(w => w.Mod != mark.Mod).Select(w => list.LevelOf(w.Mod)).DefaultIfEmpty(0).Max();
                List<int> single = mine.Where(i => Prices[i].Mods.Count == 1).ToList(), noTop = mine.Where(i => others(i) < TabletMark.Top).ToList(), alone = mine.Where(i => others(i) < TabletMark.Good).ToList(), why = null;
                int to = mark.Level;
                if (mark.Level == TabletMark.Top)
                {
                    if (alone.Count > 0 && alone.All(i => worth[i] < NormalWorth)) { why = alone; to = noTop.Any(i => worth[i] >= NormalWorth) ? TabletMark.Good : TabletMark.With; }
                }
                else if (single.Count > 0 && single.All(i => worth[i] > NormalWorth * 1.2)) { why = single; to = TabletMark.Top; }
                else if (single.Count == 0 && Sells(mark.Mod, use)) { why = new List<int>(); to = TabletMark.Top; }
                else if (mark.Level == TabletMark.Good && noTop.Count(i => worth[i] < NormalWorth) > noTop.Count(i => worth[i] >= NormalWorth)) { why = noTop; to = TabletMark.With; }
                if (why == null) continue;
                l.Add(new TabletAdvice { Mod = mark.Mod, From = mark.Level, To = to, Alone = why != noTop, Lose = why.Count(i => worth[i] < NormalWorth), Pay = why.Count(i => worth[i] >= NormalWorth), Tablets = has.Count(h => why.Any(i => need[i].Equals(h))), Magic = why.Count == 0 });
            }
            // something to look for has to stay
            if (list.Marks.All(m => m.Level < TabletMark.Good || l.Any(a => a.Mod == m.Mod && a.To < TabletMark.Good)))
            {
                int best = all.OrderByDescending(i => worth[i]).FirstOrDefault();
                TabletAdvice keep = all.Count == 0 ? null : l.Where(a => a.From >= TabletMark.Good && Prices[best].Mods.Any(w => w.Mod == a.Mod)).OrderByDescending(a => a.From).ThenBy(a => a.Lose).FirstOrDefault();
                l.Remove(keep ?? l.FirstOrDefault(a => a.From >= TabletMark.Good));
            }
            return l.OrderBy(a => a.Few).ThenByDescending(a => a.Lose + a.Pay).ToList();
        }

        // 0 = worth a price, 1 = known to sell below a normal tablet, 2 = only one good modifier and no price, 3 = nothing good.
        public int Part(TabletKind k)
        {
            return !k.Good ? 3 : Below(k) ? 1 : k.Own != null || k.Sure > 0 || k.Mods.Count > 1 || k.Mods.Any(m => list.LevelOf(m.Mod) == TabletMark.Top) ? 0 : 2;
        }

        // The one order for the tab, its picture and the list next to it: the best first, nothing good at the end.
        public List<TabletKind> InOrder(IEnumerable<TabletKind> l) { return ByWorth(l).OrderBy(k => Part(k)).ToList(); }

        // Typed in with the same price: they lie in one piece, so a whole column can be listed at once.
        public static bool SamePrice(TabletKind a, TabletKind b) { return a.Own != null && b.Own != null && a.Own.Price == b.Own.Price && a.Own.Coin == b.Own.Coin; }

        static List<TabletKind> ByWorth(IEnumerable<TabletKind> l)
        {
            return l.Distinct().OrderByDescending(k => k.Good).ThenByDescending(k => k.Worth).ThenByDescending(k => k.Own != null).ThenBy(k => k.Own == null ? "" : k.Own.Coin, StringComparer.Ordinal).ThenByDescending(k => k.Mods.Count).ThenBy(k => k.Has).ThenBy(k => k.Magic).ToList();
        }

        List<Row> MagicRows(double[,] after)
        {
            var rows = new Dictionary<Hits, Row>();
            var sums = new Dictionary<Hits, double>();
            foreach (Roll p in rolls[1])
                foreach (Roll s in rolls[0])
                {
                    if (p.Mod.Group.Length > 0 && p.Mod.Group == s.Mod.Group) continue;
                    Hits has = p.Has.With(s.Has);
                    double share = weight[p.Mod] * p.Part / total[1] * weight[s.Mod] * s.Part / total[0];
                    Row r;
                    if (!rows.TryGetValue(has, out r)) { rows[has] = r = new Row { Has = has, Mods = Named(has), Find = EndsOf }; sums[has] = 0; }
                    r.Share += share;
                    sums[has] += share * after[p.At, s.At];
                }
            foreach (Row r in rows.Values)
            {
                r.Key = string.Join("|", r.Mods.Select(m => m.Mod + ">" + m.Min).ToArray());
                r.Worth[Regal] = sums[r.Has] / r.Share - Cost(TabletOrbs.Regal) - Cost(Orbs.Exalted);
                r.Worth[Alchemy] = AlchemyWorth;
                if (list.StopMagic)
                {
                    double magic = KindOf(r.Has, true).Sure;
                    if (magic > 0 && IsGood(r.Has, true, Inside(ModsOf(r.Has)))) r.Worth[Keep] = magic;
                }
                r.Best = r.Worth.OrderByDescending(w => w.Value).First().Key;
                string own;
                r.Choice = list.Own.TryGetValue(r.Key, out own) && r.Worth.ContainsKey(own) ? own : r.Best;
            }
            return rows.Values.OrderByDescending(r => r.Mods.Count > 0).ThenByDescending(r => r.Worth[r.Best]).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        }

        // Of two minimums for one modifier only the higher one is named.
        List<WantedMod> Named(Hits has)
        {
            return has.Numbers().Select(i => hits[i]).GroupBy(h => h.Mod).Select(g => g.OrderByDescending(h => h.Min).First()).OrderBy(h => h.Mod, StringComparer.Ordinal).ToList();
        }

        // One modifier is there: what an augment brings on average, with the best choice after it.
        double AugmentWorth(Hits has, bool prefix)
        {
            int other = prefix ? 0 : 1;
            double sum = 0;
            foreach (Roll r in rolls[other])
            {
                Row row;
                if (!rowOf.TryGetValue(has.With(r.Has), out row)) row = null;
                sum += weight[r.Mod] * r.Part / total[other] * (row == null ? AlchemyWorth : row.Worth[row.Choice]);
            }
            return sum - Cost(TabletOrbs.Augment);
        }

        Hits Has(TabletItem it)
        {
            return Hits.Of(Enumerable.Range(0, hits.Count).Where(i => { RolledMod r = it.Has(mods.Get(hits[i].Mod)); return r != null && r.Roll >= hits[i].Min; }));
        }

        // The currency this tablet needs next, or null when it is done.
        public string Next(TabletItem it)
        {
            if (it.Type != list.Type || it.Corrupted || !good.Any && !pays.Any(p => p)) return null;
            if (it.Unidentified) return Orbs.Wisdom;
            if (it.Rarity == "Normal") return TransmuteWorth >= AlchemyWorth ? TabletOrbs.Transmute : Orbs.Alchemy;
            Hits has = Has(it);
            if (it.Rarity == "Magic")
            {
                if (it.Mods.Count < 2) return it.Mods.Count == 0 || AugmentWorth(has, it.Mods[0].IsPrefix) >= AlchemyWorth ? TabletOrbs.Augment : Orbs.Alchemy;
                Row r;
                string go = rowOf.TryGetValue(has, out r) ? r.Choice : IsGood(has, false, Inside(ModsOf(has))) ? Regal : Alchemy;
                return go == Keep ? null : go == Regal ? TabletOrbs.Regal : Orbs.Alchemy;
            }
            // a rare one always gets all its modifiers, also when the regal missed (the player wants no tablet with 3)
            return it.Rarity == "Rare" && it.Mods.Count < TabletConfig.FullMods ? Orbs.Exalted : null;
        }

        // For the order inside a group, higher is better. First how high the modifiers of its group rolled, then the
        // rest. A rarer modifier counts more. Without a good one only the marked modifiers count.
        public long Quality(TabletItem it)
        {
            TabletKind kind = Kind(it);
            var mine = new HashSet<string>(kind.Mods.Select(m => m.Mod));
            double rolled = 0, most = 0, listed = 0, other = 0;
            foreach (RolledMod r in it.Mods.Where(m => m.Mod != null))
            {
                double rare = Rarity(r.Mod), part = r.Mod.HasRange ? Math.Max(0, Math.Min(1, (r.Roll - r.Mod.Lowest) / Math.Max(1.0, r.Mod.Highest - r.Mod.Lowest))) : 0;
                if (mine.Contains(r.Mod.Text)) { if (r.Mod.HasRange) { rolled += rare * part; most += rare; } }
                else if (hits.Any(h => h.Mod == r.Mod.Text)) listed += rare * (1 + part);
                else if (kind.Good) other += rare * (1 + part);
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
