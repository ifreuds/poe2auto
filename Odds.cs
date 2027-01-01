// The modifier library (gear-library.json) and the odds of Chaos Orbs.
//
// The game does not publish weights. These are community estimates from poe2db, see the file's Credit. A weight below zero
// was taken from a similar item type, zero means that nobody has published one.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    public class LibrarySection
    {
        public string Name { get; set; }  // "Essences"
        public string How { get; set; }   // how these modifiers get on an item
    }

    // A modifier that does not come from Chaos Orbs.
    public class LibraryMod
    {
        public int Section { get; set; }
        public string Affix { get; set; }  // "" = neither, for example a corruption or a rune
        public string Name { get; set; }   // the essence, rune, ...
        public int Level { get; set; }
        public string Text { get; set; }
        public List<string> Groups { get; set; } // as in JewelMod, only for prefixes and suffixes

        public List<string> Tags { get; set; }   // as in JewelMod

        public static readonly string[] Lords = { "Amanamu", "Kurgal", "Ulaman" };

        // The lord of the Well a desecrated modifier belongs to ("of Kurgal", "Kurgal's"), "" for all the others.
        public string Lord() { return Lords.FirstOrDefault(l => Name == "of " + l || Name == l + "'s") ?? ""; }

        public LibraryMod() { Affix = ""; Name = ""; Text = ""; Groups = new List<string>(); Tags = new List<string>(); }
    }

    // gear-library.json, made by tools/make-gear-library.py.
    public class GearLibrary
    {
        public string Credit { get; set; }
        public List<LibrarySection> Sections { get; set; }
        public Dictionary<string, Dictionary<string, List<double>>> Weights { get; set; } // type, JewelMod.Id(), one for every tier
        public List<LibraryMod> Extras { get; set; }
        public Dictionary<string, List<int>> Lists { get; set; }       // type, places in Extras
        public Dictionary<string, string> Borrowed { get; set; }       // types whose list is from another type

        public GearLibrary()
        {
            Credit = ""; Sections = new List<LibrarySection>(); Extras = new List<LibraryMod>(); Weights = new Dictionary<string, Dictionary<string, List<double>>>();
            Lists = new Dictionary<string, List<int>>(); Borrowed = new Dictionary<string, string>();
        }

        public double Weight(string kind, JewelMod m, int tier)
        {
            Dictionary<string, List<double>> k; List<double> l;
            return Weights.TryGetValue(kind, out k) && k.TryGetValue(m.Id(), out l) && tier >= 1 && tier <= l.Count ? l[tier - 1] : 0;
        }

        // The modifier of another way that an item has: an essence, a desecrated one, ...
        public LibraryMod Find(string kind, JewelRoll r)
        {
            string mine = Key(r.Text);
            return For(kind).FirstOrDefault(e => e.Affix == (r.IsPrefix ? "prefix" : "suffix") && Key(e.Text) == mine);
        }

        // The level of a modifier: the item level that its tier needs. 0 = unknown.
        public int LevelOf(string kind, JewelRoll r, JewelMods mods)
        {
            JewelMod m = r.Mod ?? mods.For(kind).FirstOrDefault(x => x.IsPrefix() == r.IsPrefix && Key(x.Text) == Key(r.Text));
            if (m != null && r.Tier > 0 && r.Tier <= m.Tiers.Count) return m.Tiers[r.Tier - 1].Level;
            string mine = Key(r.Text);
            List<LibraryMod> l = For(kind).Where(e => e.Affix == (r.IsPrefix ? "prefix" : "suffix") && Key(e.Text) == mine).ToList();
            if (l.Count == 0) return 0;
            int at = JewelMods.TierByValue(new JewelMod { Tiers = l.Select(e => new JewelTier { Text = e.Text }).ToList() }, r.Text);
            return at > 0 ? l[at - 1].Level : l.All(e => e.Level == l[0].Level) ? l[0].Level : 0;
        }

        // The modifiers with the lowest level: an Omen of Whittling makes the next Chaos Orb take that one, or one of them by chance.
        // Fractured ones stay on the item. Null = not sure, because a level is unknown.
        public List<JewelRoll> Whittled(string kind, IEnumerable<JewelRoll> item, JewelMods mods)
        {
            var l = item.Where(r => !r.Kind.Contains("fractured")).Select(r => new { Roll = r, Level = LevelOf(kind, r, mods) }).ToList();
            if (l.Any(x => x.Level <= 0)) return null;
            return l.Where(x => x.Level == l.Min(y => y.Level)).Select(x => x.Roll).ToList();
        }

        static string Key(string s) { return string.Join("/", s.Split(new[] { " / " }, StringSplitOptions.None).Select(l => CraftParser.Normalize(Regex.Replace(l, "\\((-?[\\d.]+)-[\\d.]+\\)", "$1"))).OrderBy(l => l, StringComparer.Ordinal).ToArray()); }

        public List<LibraryMod> For(string kind) { List<int> l; return Lists.TryGetValue(kind, out l) ? l.Select(i => Extras[i]).ToList() : new List<LibraryMod>(); }
    }

    // What one Chaos Orb can do to an item: it takes away one random modifier that is not fractured, then adds one by weight
    // from those that still fit: side with room, group not on the item yet, item level high enough.
    public class GearOdds
    {
        public class Line
        {
            public JewelMod Mod;
            public List<int> Tiers = new List<int>();        // that can come, 1 = best
            public List<double> Weights = new List<double>(); // of these tiers, always above zero
            public double All, Hit;                          // sums; Hit = the wanted tiers
            public int Wanted = -1;                          // place in the wanted list
            public bool Missing, HitMissing, Borrowed;       // a weight nobody published; one from another type
        }

        public readonly List<Line> Lines = new List<Line>();
        public double Chance;                     // of one orb to hit anything wanted, on average
        public double[] Each = new double[0];     // the same for every wanted modifier, 0 = can't come, below zero = no weight
        public int Unknown, Tiers;                // tiers that can come on the sides that matter, and how many have no weight
        public bool Estimated;                    // the numbers are mostly from similar item types

        // All weights of one side, or of both together.
        public double Sum(bool prefix) { return Lines.Where(l => l.Mod.IsPrefix() == prefix).Sum(l => l.All); }
        public double Sum() { return Lines.Sum(l => l.All); }
        public bool Rounded(bool prefix) { return Lines.Any(l => l.Mod.IsPrefix() == prefix && (l.Missing || l.Borrowed)); } // the sum is not exact
        public Line Of(JewelMod m) { return Lines.FirstOrDefault(l => l.Mod == m); }

        public bool Known { get { return Chance > 0; } }
        public double Rolls { get { return Chance > 0 ? 1 / Chance : 0; } }
        public bool Rough { get { return Unknown * 10 > Tiers; } }   // more than one in ten has no weight

        // The chance that so many orbs are enough.
        public double Within(int orbs) { return 1 - Math.Pow(1 - Chance, orbs); }

        // How much each side can hold on this base: normally 3 and 3, some bases change it.
        public static int Room(GearBase b, bool prefix)
        {
            int n = 3;
            if (b != null) foreach (Match m in Regex.Matches(b.Implicit, "([+-]\\d+) " + (prefix ? "Prefix" : "Suffix") + " Modifiers? allowed")) n += int.Parse(m.Groups[1].Value);
            return Math.Max(0, n);
        }

        // Greater and Perfect orbs leave out the low tiers, but never the best tier an item can have.
        public static int LowestLevel(string orb) { return orb == ChaosOrbs.Greater ? 35 : orb == ChaosOrbs.Perfect ? 50 : 0; }

        public static List<int> TiersAt(JewelMod m, int level, string orb = "")
        {
            var can = new List<int>();
            for (int i = 0; i < m.Tiers.Count; i++)
                if ((level <= 0 || m.Tiers[i].Level <= level) && (can.Count == 0 || m.Tiers[i].Level >= LowestLevel(orb))) can.Add(i + 1);
            return can;
        }

        // What can come on this type at this item level. level 0 = not known, so every tier counts.
        public static GearOdds Pool(JewelMods mods, GearLibrary lib, string kind, int level, string orb, List<JewelWanted> wanted)
        {
            var o = new GearOdds();
            foreach (JewelMod m in mods.For(kind))
            {
                var x = new Line { Mod = m, Tiers = TiersAt(m, level, orb), Wanted = wanted.FindIndex(w => w.Mod == m.Id()) };
                if (x.Tiers.Count == 0) continue;
                x.Weights = x.Tiers.Select(t => lib.Weight(kind, m, t)).ToList();
                o.Lines.Add(x);
            }
            // a missing weight counts as a middle one, so that it does not make the others look too likely
            foreach (bool prefix in new[] { true, false })
            {
                List<double> known = o.Lines.Where(l => l.Mod.IsPrefix() == prefix).SelectMany(l => l.Weights).Where(w => w != 0).Select(w => Math.Abs(w)).OrderBy(w => w).ToList();
                double middle = known.Count == 0 ? 0 : known[known.Count / 2];
                foreach (Line x in o.Lines.Where(l => l.Mod.IsPrefix() == prefix))
                    for (int i = 0; i < x.Weights.Count; i++)
                    {
                        double w = x.Weights[i];
                        bool hit = x.Wanted >= 0 && x.Tiers[i] <= wanted[x.Wanted].Lowest(x.Mod);
                        if (w < 0) { x.Borrowed = true; w = -w; }
                        if (w == 0) { x.Missing = true; x.HitMissing |= hit; w = middle; }
                        x.Weights[i] = w;
                        x.All += w;
                        if (hit) x.Hit += w;
                    }
            }
            return o;
        }

        class Slot { public int Line = -1; public bool Prefix, Fixed; public List<string> Groups = new List<string>(); } // Line -1 = not from Chaos Orbs

        // item = null: a full item of this type.
        public static GearOdds For(JewelMods mods, GearLibrary lib, string kind, GearBase b, int level, string orb, List<JewelWanted> wanted, JewelItem item, int steps = 3000)
        {
            GearOdds o = Pool(mods, lib, kind, level, orb, wanted);
            List<Line> all = o.Lines;
            int n = all.Count;
            o.Each = new double[wanted.Count];
            foreach (Line x in all) if (x.Wanted >= 0 && x.HitMissing) { o.Each[x.Wanted] = -1; x.Hit = 0; }
            var sides = new HashSet<bool>(all.Where(x => x.Hit > 0).Select(x => x.Mod.IsPrefix()));
            foreach (Line x in all.Where(x => sides.Contains(x.Mod.IsPrefix())))
            {
                o.Tiers += x.Tiers.Count;
                o.Unknown += x.Tiers.Count(t => lib.Weight(kind, x.Mod, t) == 0);
            }
            o.Estimated = all.Any(x => x.Hit > 0 && x.Borrowed) || all.Count(x => x.Borrowed) * 2 > n;
            if (sides.Count == 0) return o;

            // which ones can't be on an item together
            var against = new bool[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) against[i, j] = i == j || all[i].Mod.Groups.Any(g => all[j].Mod.Groups.Contains(g));

            var rng = new Random(7); // the same item always gives the same number
            int[] room = { Room(b, true), Room(b, false) };
            var on = new List<Slot>();
            var blocked = new int[n];
            Func<Slot, int, bool> stops = (s, j) => s.Line >= 0 ? against[s.Line, j] : s.Groups.Count > 0 && all[j].Mod.Groups.Any(g => s.Groups.Contains(g));
            Action<Slot, int> put = (s, by) => { for (int j = 0; j < n; j++) if (stops(s, j)) blocked[j] += by; };
            // one that fits and is not a hit; without = the one that was just taken away
            Func<bool, bool, Slot> draw = (pre, suf) =>
            {
                double sum = 0;
                for (int j = 0; j < n; j++) if (blocked[j] == 0 && (all[j].Mod.IsPrefix() ? pre : suf)) sum += all[j].All - all[j].Hit;
                double at = rng.NextDouble() * sum;
                for (int j = 0; j < n; j++)
                {
                    if (blocked[j] != 0 || !(all[j].Mod.IsPrefix() ? pre : suf)) continue;
                    at -= all[j].All - all[j].Hit;
                    if (at < 0) return new Slot { Line = j, Prefix = all[j].Mod.IsPrefix() };
                }
                return null;
            };
            if (item != null)
                foreach (JewelRoll r in item.Mods)
                {
                    var s = new Slot { Line = r.Mod == null ? -1 : all.FindIndex(x => x.Mod == r.Mod), Prefix = r.IsPrefix, Fixed = r.Kind == "fractured" };
                    LibraryMod other = r.Mod == null ? lib.Find(kind, r) : null;
                    if (s.Line < 0) s.Groups = r.Mod != null ? r.Mod.Groups : other != null ? other.Groups : s.Groups;
                    on.Add(s); put(s, 1);
                }
            else
                foreach (bool pre in new[] { true, false })
                    for (int i = 0; i < room[pre ? 0 : 1]; i++) { Slot s = draw(pre, !pre); if (s != null) { on.Add(s); put(s, 1); } }
            if (on.All(s => s.Fixed)) return o; // nothing a Chaos Orb could take away

            // Many short runs from this very item, because what is on it now matters at first; then the average of a long run.
            const int length = 60;
            int runs = Math.Max(4, steps / length), late = 0;
            var each = new double[wanted.Count];
            var part = new double[wanted.Count];
            var first = new double[length]; // the chance at the 1st, 2nd, ... orb
            double after = 0;
            List<Slot> start = on.ToList();
            var startBlocked = (int[])blocked.Clone();
            for (int run = 0; run < runs; run++)
            {
                on = start.ToList();
                Array.Copy(startBlocked, blocked, n);
                bool stuck = false; // nothing but hits is left
                for (int at = 0; at < length; at++)
                {
                    int p = on.Count(s => s.Prefix), q = on.Count - p, free = on.Count(s => !s.Fixed);
                    double chance = 0;
                    foreach (Slot s in on.Where(x => !x.Fixed))
                    {
                        bool pre = p - (s.Prefix ? 1 : 0) < room[0], suf = q - (s.Prefix ? 0 : 1) < room[1];
                        double sum = 0;
                        Array.Clear(part, 0, part.Length);
                        for (int j = 0; j < n; j++)
                        {
                            if (blocked[j] - (blocked[j] > 0 && stops(s, j) ? 1 : 0) > 0 || !(all[j].Mod.IsPrefix() ? pre : suf)) continue;
                            sum += all[j].All;
                            if (all[j].Hit > 0) part[all[j].Wanted] += all[j].Hit;
                        }
                        if (sum > 0) for (int w = 0; w < part.Length; w++) { each[w] += part[w] / sum / free; chance += part[w] / sum / free; }
                    }
                    first[at] += chance / runs;
                    if (at >= length / 2) { after += chance; late++; }
                    if (stuck) continue;
                    // the item after a roll that did not hit
                    List<Slot> can = on.Where(x => !x.Fixed).ToList();
                    Slot gone = can[rng.Next(can.Count)];
                    on.Remove(gone); put(gone, -1);
                    Slot add = draw(on.Count(s => s.Prefix) < room[0], on.Count(s => !s.Prefix) < room[1]);
                    if (add == null) { stuck = true; add = gone; }
                    on.Add(add); put(add, 1);
                }
            }
            if (after <= 0) return o;
            double left = 1, orbs = 0; // left = runs that still have no hit
            foreach (double c in first) { orbs += left; left *= 1 - Math.Min(1, c); }
            orbs += left * late / after;
            o.Chance = 1 / orbs;
            double whole = each.Sum();
            for (int w = 0; w < each.Length; w++) if (o.Each[w] == 0) o.Each[w] = each[w] / whole * o.Chance;
            return o;
        }
    }
}
