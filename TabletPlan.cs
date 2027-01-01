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

    // Tablets with the same marked modifiers.
    public class TabletKind
    {
        public ulong Has;                    // 0 = nothing good
        public bool Magic;
        public List<WantedMod> Mods = new List<WantedMod>();
        public TabletPrice Own, Low, High;   // typed in for exactly these; the best one it contains; the cheapest one that needs more than these
        public double Worth;                 // chaos. Without a price of its own this is a guess: good enough for the order and for the choice of the orb
        public double Sure;                  // chaos that follows from typed prices, 0 = unknown
        public List<TabletPrice> Same = new List<TabletPrice>(); // prices of higher rolls that equal its own: those tablets are in this group too
        public bool Good { get { return Has != 0; } }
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
            public ulong Has;
            public string Key = "";
            public List<WantedMod> Mods = new List<WantedMod>(); // empty = nothing listed
            public double Share;                                 // of all magic tablets with two modifiers
            public Dictionary<string, double> Worth = new Dictionary<string, double>(); // chaos on average, orbs already paid
            public Dictionary<TabletKind, double> Ends = new Dictionary<TabletKind, double>(); // after regal and exalt: how often each kind comes out
            public string Best = "", Choice = "";                // Choice = Best, or what the player decided
        }

        class Roll { public TabletMod Mod; public ulong Has; public double Part; }

        public readonly List<TabletPrice> Prices;  // the ones that count, the highest first: all their modifiers are marked
        public readonly List<Row> Rows;            // the most valuable first
        public readonly double AlchemyWorth, TransmuteWorth, NormalWorth, MagicWorth, NothingWorth;
        public readonly bool Guess;                // no weights: every modifier counts as equally likely
        public readonly Dictionary<TabletKind, double> AlchemyEnds = new Dictionary<TabletKind, double>();
        public double CraftWorth { get { return Math.Max(AlchemyWorth, TransmuteWorth); } }

        readonly TabletList list;
        readonly TabletMods mods;
        readonly Func<TabletPrice, double> chaos;
        readonly List<WantedMod> hits;             // every marked modifier with its minimum, one bit each. A higher minimum always comes with the lower ones
        readonly int[] level;                      // by hit
        readonly ulong[] need;                     // by price
        readonly double[] worth;
        readonly Dictionary<TabletMod, double> weight = new Dictionary<TabletMod, double>();
        readonly List<Roll>[] rolls = new List<Roll>[2]; // suffixes, prefixes
        readonly double[] total = new double[2];
        readonly Dictionary<ulong, TabletKind>[] kinds = { new Dictionary<ulong, TabletKind>(), new Dictionary<ulong, TabletKind>() }; // rare, magic
        readonly Dictionary<ulong, Row> rowOf = new Dictionary<ulong, Row>();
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
                .Select(w => new WantedMod { Mod = w.Mod, Min = Least(w) }).GroupBy(w => w.Mod + ">" + w.Min).Select(g => g.First()).Take(64).ToList();
            level = hits.Select(h => list.LevelOf(h.Mod)).ToArray();
            for (int i = 0; i < hits.Count; i++)
            {
                TabletMark m = marks.FirstOrDefault(x => x.Mod == hits[i].Mod);
                if (level[i] >= TabletMark.Good) good |= 1ul << i;
                if (m != null && hits[i].Min > 0 && hits[i].Min == Least(new WantedMod { Mod = m.Mod, Min = m.High })) high |= 1ul << i;
                if (m == null || hits[i].Min > 0 && hits[i].Min != Least(new WantedMod { Mod = m.Mod, Min = m.High })) extra |= 1ul << i;
            }
            Prices = can.Where(p => p.Mods.All(w => hits.Any(h => h.Mod == w.Mod && h.Min == Least(w)))).ToList();
            need = Prices.Select(p => p.Mods.Aggregate(0ul, (all, w) => all | Bits(w))).ToArray();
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

        readonly ulong good;                       // the hits that make a tablet good without another one
        readonly TabletKind nothing;
        readonly ulong high;                       // hits of high rolls that the player split off
        readonly ulong extra;                      // hits that only a price asks for, not a mark: they count when the whole combination is there

        bool Pays(TabletPrice p) { return NormalWorth > 0 ? chaos(p) > NormalWorth : p.ByHand; }

        // Without the parts of combinations that are not complete, so they make no groups of their own.
        ulong Clean(ulong has)
        {
            if ((has & extra) == 0) return has;
            ulong whole = 0;
            foreach (ulong n in need) if ((n & has) == n) whole |= n;
            return has & (~extra | whole);
        }

        int Least(WantedMod w) { return w.Min <= mods.Get(w.Mod).Lowest ? 0 : w.Min; }

        // The modifier with this minimum and every lower one.
        ulong Bits(WantedMod w)
        {
            ulong all = 0; int min = Least(w);
            for (int i = 0; i < hits.Count; i++) if (hits[i].Mod == w.Mod && hits[i].Min <= min) all |= 1ul << i;
            return all;
        }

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
                left = over; has |= Bits(h);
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
        double Worth(Dictionary<ulong, double> pre, Dictionary<ulong, double> suf, ulong has, double share, Dictionary<TabletKind, double> ends)
        {
            double sum = 0;
            foreach (KeyValuePair<ulong, double> p in pre)
                foreach (KeyValuePair<ulong, double> s in suf)
                {
                    TabletKind k = KindOf(has | p.Key | s.Key, false);
                    double part = p.Value * s.Value, was;
                    sum += part * k.Worth;
                    ends.TryGetValue(k, out was); ends[k] = was + part * share;
                }
            return sum;
        }

        static int Many(ulong bits) { int n = 0; for (; bits != 0; bits &= bits - 1) n++; return n; }

        // Good: a Top or Good modifier, or a combination that sells for more than a normal tablet, whatever its marks are.
        bool IsGood(ulong has, bool magic)
        {
            if ((has & good) != 0) return true;
            for (int i = 0; i < need.Length; i++) if (Pays(Prices[i]) && (need[i] & has) == need[i] && (!magic || Prices[i].Magic)) return true;
            return false;
        }

        // The group of a finished tablet and what it is worth.
        TabletKind KindOf(ulong has, bool magic)
        {
            has = Clean(has);
            if (!IsGood(has, magic)) return nothing;
            // high rolls are only a group of their own when they sell for something else
            TabletKind k = Any(has, magic);
            ulong low = has & ~high;
            if (low == has || k.Own == null) return k;
            TabletKind all = Any(low, magic);
            return all.Own != null && Math.Abs(all.Sure - k.Sure) < 0.0001 ? all : k;
        }

        // The same without a look at the marks.
        TabletKind Any(ulong has, bool magic)
        {
            TabletKind k;
            Dictionary<ulong, TabletKind> known = kinds[magic ? 1 : 0];
            if (known.TryGetValue(has, out k)) return k;
            k = new TabletKind { Has = has, Magic = magic, Mods = Named(has) };
            int own = -1, low = -1, above = -1, near = -1; // near: the one with the most modifiers of those it contains
            for (int i = 0; i < need.Length; i++)
            {
                bool inside = (need[i] & has) == need[i];
                if (!magic && Prices[i].Magic && Enumerable.Range(0, need.Length).Any(j => !Prices[j].Magic && need[j] == need[i])) continue; // the rare one has its own price
                // a rare tablet sells for at least the price of a magic one, not the other way round
                if (need[i] == has && Prices[i].Magic == magic) { if (own < 0) own = i; }
                else if (inside && (!magic || Prices[i].Magic))
                {
                    if (low < 0) low = i;
                    if (near < 0 || Many(need[i]) > Many(need[near])) near = i;
                }
                else if ((need[i] & has) == has && need[i] != has && Prices[i].Magic == magic) above = i;
            }
            double v = near < 0 ? NothingWorth > 0 ? NothingWorth : 1 : worth[near];
            ulong more = near < 0 ? has : has & ~need[near];
            for (int i = 0; i < hits.Count; i++) if ((more >> i & 1) != 0) v *= hits[i].Min > 0 ? 1.1 : level[i] == 0 ? 1 : level[i] == TabletMark.Top ? 8 : level[i] == TabletMark.Good ? 2 : 1.5;
            if (above >= 0) v = Math.Min(v, worth[above]);
            if (low >= 0) v = Math.Max(v, worth[low]);
            if (own >= 0) v = worth[own];
            k.Own = own < 0 ? null : Prices[own]; k.Low = low < 0 ? null : Prices[low]; k.High = above < 0 || low >= 0 && worth[above] < worth[low] ? null : Prices[above];
            k.Worth = v; k.Sure = own >= 0 ? v : low >= 0 ? worth[low] : 0;
            if (own >= 0 && (has & high) == 0) k.Same = Prices.Where((p, i) => i != own && p.Magic == magic && need[i] != has && (need[i] & ~high) == has && Math.Abs(worth[i] - v) < 0.0001).ToList();
            return known[has] = k;
        }

        public TabletKind Kind(TabletItem it) { return KindOf(Has(it), it.Rarity == "Magic"); }

        // Chaos it brings for sure: its price, also when its modifiers count for nothing by now, or else the lowest price of such a tablet.
        public double Least(TabletItem it)
        {
            bool magic = it.Rarity == "Magic";
            double floor = magic ? MagicWorth : NothingWorth;
            ulong has = Clean(Has(it));
            if (has == 0) return floor;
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
            List<ulong> has = seen.Where(t => t.Rarity == "Rare").Select(t => Clean(Has(t))).ToList();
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
                l.Add(new TabletAdvice { Mod = mark.Mod, From = mark.Level, To = to, Alone = why != noTop, Lose = why.Count(i => worth[i] < NormalWorth), Pay = why.Count(i => worth[i] >= NormalWorth), Tablets = has.Count(h => why.Any(i => need[i] == h)), Magic = why.Count == 0 });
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
                foreach (TabletKind k in r.Ends.Keys.ToList()) r.Ends[k] /= r.Share;
                r.Worth[Alchemy] = AlchemyWorth;
                double magic = KindOf(r.Has, true).Sure;
                if (list.StopMagic && magic > 0 && IsGood(r.Has, true)) r.Worth[Keep] = magic;
                r.Best = r.Worth.OrderByDescending(w => w.Value).First().Key;
                string own;
                r.Choice = list.Own.TryGetValue(r.Key, out own) && r.Worth.ContainsKey(own) ? own : r.Best;
            }
            return rows.Values.OrderByDescending(r => r.Mods.Count > 0).ThenByDescending(r => r.Worth[r.Best]).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        }

        // Of two minimums for one modifier only the higher one is named.
        List<WantedMod> Named(ulong has)
        {
            return hits.Where(h => (Bits(h) & ~has) == 0).GroupBy(h => h.Mod).Select(g => g.OrderByDescending(h => h.Min).First()).OrderBy(h => h.Mod, StringComparer.Ordinal).ToList();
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
            if (it.Type != list.Type || it.Corrupted || good == 0 && !Prices.Any(Pays)) return null;
            if (it.Unidentified) return Orbs.Wisdom;
            if (it.Rarity == "Normal") return TransmuteWorth >= AlchemyWorth ? TabletOrbs.Transmute : Orbs.Alchemy;
            ulong has = Has(it);
            if (it.Rarity == "Magic")
            {
                if (it.Mods.Count < 2) return it.Mods.Count == 0 || AugmentWorth(has, it.Mods[0].IsPrefix) >= AlchemyWorth ? TabletOrbs.Augment : Orbs.Alchemy;
                Row r;
                string go = rowOf.TryGetValue(has, out r) ? r.Choice : IsGood(has, false) ? Regal : Alchemy;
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
