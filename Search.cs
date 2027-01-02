// Texts for the search box of the game's stash: what to look for, the text for it, and the saved ones.
// No window code here, TestSearch.cs checks it.
//
// The box takes 250 characters and looks through the text that Ctrl+C gives of an item, without caring about capitals.
// "a" "b" = both, "a|b" = one of them, "!a|b" = none of them, ^ and $ = start and end of a line, a dot never leaves its line.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    public class SearchMod
    {
        public string Text { get; set; }  // also the id
        public string Short { get; set; }
        public string Find { get; set; }  // finds this modifier and no other one
        public string Num { get; set; }   // where its number stands: "<" before Find, ">" after it, "#" in it, "" = no number to ask for
        public bool Prefix { get; set; }
        public bool Suffix { get; set; }  // gear lines can be both
        public List<string> Types { get; set; } // tablet types or item classes

        public string Name() { return string.IsNullOrEmpty(Short) ? Text : Short; }

        static readonly Regex Range = new Regex("\\((\\d+)-(\\d+)\\)");
        public string Rolls() { Match m = Range.Match(Text); return m.Success ? m.Groups[1].Value + "-" + m.Groups[2].Value : "any"; }
    }

    public class SearchProp
    {
        public string Text { get; set; }
        public string Find { get; set; }
    }

    // search-mods.json, made by tools/make-search-mods.js.
    public class SearchBook
    {
        public List<SearchProp> Props { get; set; } // of waystones: drop chance, pack size, ...
        public List<string> Classes { get; set; }
        public List<SearchMod> Way { get; set; }
        public List<SearchMod> Tab { get; set; }
        public List<SearchMod> Gear { get; set; }

        public SearchBook() { Props = new List<SearchProp>(); Classes = new List<string>(); Way = new List<SearchMod>(); Tab = new List<SearchMod>(); Gear = new List<SearchMod>(); }

        public List<SearchMod> For(string kind) { return kind == StashSearch.Tab ? Tab : kind == StashSearch.Gear ? Gear : Way; }
    }

    // One search, saved in searches.json. Modifiers are kept by their text, so a new list of modifiers does not mix them up.
    public class StashSearch
    {
        public const string Way = "way", Tab = "tab", Gear = "gear";
        public const int Most = 250;

        public string Id { get; set; }                     // stays the same when the search changes, for the quick wheel
        public string Name { get; set; }
        public string Kind { get; set; }
        public List<string> Want { get; set; }
        public List<string> Avoid { get; set; }
        public Dictionary<string, int> Min { get; set; }   // modifier -> lowest roll, only for wanted ones
        public bool All { get; set; }                      // every wanted modifier instead of one of them
        public Dictionary<string, int> Props { get; set; } // SearchProp.Text -> from %
        public List<int> Tiers { get; set; }
        public string Rarity { get; set; }                 // Normal, Magic, Rare or ""
        public string Corrupted { get; set; }              // Yes, No or ""
        public string Type { get; set; }                   // tablet type or item class, or ""

        public string Uses { get; set; }                   // of a tablet: Full, Part or ""
        public const string Full = "full", Part = "part";

        public StashSearch()
        {
            Id = ""; Name = ""; Kind = Way; Rarity = ""; Corrupted = ""; Type = ""; Uses = "";
            Want = new List<string>(); Avoid = new List<string>(); Min = new Dictionary<string, int>(); Props = new Dictionary<string, int>(); Tiers = new List<int>();
        }

        public StashSearch Copy()
        {
            return new StashSearch
            {
                Id = Id, Name = Name, Kind = Kind, All = All, Rarity = Rarity, Corrupted = Corrupted, Type = Type, Uses = Uses, Want = Want.ToList(), Avoid = Avoid.ToList(), Tiers = Tiers.ToList(),
                Min = new Dictionary<string, int>(Min), Props = new Dictionary<string, int>(Props)
            };
        }

        // Pressing the same choice again takes it back.
        public void Pick(string mod, bool want)
        {
            List<string> to = want ? Want : Avoid;
            bool had = to.Contains(mod);
            Want.Remove(mod); Avoid.Remove(mod);
            if (!had) to.Add(mod);
        }

        // Chosen modifiers that a newer version of the app no longer knows. The text can't ask for them.
        public int Lost(SearchBook book) { var known = new HashSet<string>(book.For(Kind).Select(m => m.Text)); return Want.Concat(Avoid).Count(m => !known.Contains(m)); }

        // ---------- the text ----------

        static string Digits(int n) { return string.Concat(Enumerable.Repeat("\\d", n)); }

        // "120 or more" is ([2-9]\d\d|1[2-9]\d). cap = how many digits the number can have.
        public static string AtLeast(int n, int cap = 3)
        {
            string full = n.ToString(), s = full.TrimEnd('0'), zeros = Digits(full.Length - s.Length);
            var parts = new List<string>();
            for (int i = 0; i < s.Length; i++)
            {
                int low = s[i] - '0' + (i == s.Length - 1 ? 0 : 1);
                if (low > 9) continue;
                parts.Add(s.Substring(0, i) + (low == 9 ? "9" : low == 0 ? "\\d" : "[" + low + "-9]") + Digits(s.Length - 1 - i) + zeros);
            }
            if (full.Length < cap) parts.Add(Digits(full.Length + 1) + (full.Length + 1 < cap ? "+" : ""));
            return parts.Count > 1 ? "(" + string.Join("|", parts.ToArray()) + ")" : parts[0];
        }

        static readonly Regex AnyNumber = new Regex("\\\\d\\+?");

        static string Piece(SearchMod m, int min)
        {
            if (min <= 0 || string.IsNullOrEmpty(m.Num)) return m.Find;
            string n = AtLeast(min);
            return m.Num == "#" ? AnyNumber.Replace(m.Find, x => n, 1) : m.Num == "<" ? n + ".*" + m.Find : m.Find + ".*" + n;
        }

        static string Quote(string s) { return "\"" + s + "\""; }

        public string Build(SearchBook book)
        {
            var all = new List<string>();
            if (Type.Length > 0 && Kind == Gear) all.Add(Quote("s: " + Type.ToLowerInvariant()));
            if (Type.Length > 0 && Kind == Tab) all.Add(Quote(Type.ToLowerInvariant() + " tab"));
            // the line is "10 uses remaining" or "1 use remaining", and 10 is a new tablet
            if (Kind == Tab && Uses == Full) all.Add(Quote("10 use"));
            if (Kind == Tab && Uses == Part) all.Add(Quote("(^|\\D)\\d use"));
            if (Rarity.Length > 0) all.Add(Quote("y: " + char.ToLowerInvariant(Rarity[0])));
            if (Kind == Way && Tiers.Count > 0)
            {
                string[] t = Tiers.OrderBy(x => x).Select(x => x.ToString()).ToArray();
                all.Add(Quote("er " + (t.Length > 1 ? "(" + string.Join("|", t) + ")" : t[0]) + "\\)"));
            }
            if (Corrupted == "Yes") all.Add("corrupted");
            if (Corrupted == "No") all.Add("!corrupted");
            int n;
            if (Kind == Way) foreach (SearchProp p in book.Props) if (Props.TryGetValue(p.Text, out n) && n > 0) all.Add(Quote(p.Find + ".*" + AtLeast(n) + "%"));
            List<SearchMod> mods = book.For(Kind);
            string[] want = mods.Where(m => Want.Contains(m.Text)).Select(m => Piece(m, Min.TryGetValue(m.Text, out n) ? n : 0)).ToArray(), avoid = mods.Where(m => Avoid.Contains(m.Text)).Select(m => m.Find).ToArray();
            if (All) all.AddRange(want.Select(Quote)); else if (want.Length > 0) all.Add(Quote(string.Join("|", want)));
            if (avoid.Length > 0) all.Add(Quote("!" + string.Join("|", avoid)));
            return string.Join(" ", all.ToArray());
        }

        // ---------- the first ones ----------

        // One that can really drop. The player adds the rest.
        public static List<StashSearch> Examples()
        {
            return new List<StashSearch> { new StashSearch { Name = "T15+ with 120% drop chance", Tiers = { 15, 16 }, Props = { { "Waystone Drop Chance", 120 } } } };
        }

        // Version 1.14 to 1.16 began with five examples. The ones that nobody changed make room for the new one.
        public static bool DropOld(List<StashSearch> all, SearchBook book)
        {
            List<StashSearch> old = Samples(book);
            if (all.RemoveAll(s => old.Any(o => o.Name == s.Name && o.Kind == s.Kind && o.Build(book) == s.Build(book))) == 0) return false;
            StashSearch first = Examples()[0];
            if (!all.Any(s => s.Name == first.Name)) all.Insert(0, first);
            return true;
        }

        // The five old examples, also for the pictures of the pages.
        public static List<StashSearch> Samples(SearchBook book)
        {
            Func<string, string, string> mod = (kind, start) => { SearchMod m = book.For(kind).FirstOrDefault(x => x.Text.StartsWith(start)); return m == null ? null : m.Text; };
            Func<StashSearch, string[], string[], StashSearch> with = (s, want, avoid) =>
            {
                s.Want = want.Select(x => mod(s.Kind, x)).Where(x => x != null).ToList(); s.Avoid = avoid.Select(x => mod(s.Kind, x)).Where(x => x != null).ToList();
                return s;
            };
            var none = new string[0];
            var all = new List<StashSearch>
            {
                new StashSearch { Name = "T15 with high drop chance", Tiers = { 15 }, Props = { { "Waystone Drop Chance", 120 } } },
                with(new StashSearch { Name = "T15 without bad modifiers", Tiers = { 15 } }, none, new[] { "Players have (40-36)% less Recovery", "-(8-6)% maximum", "Players are periodically Cursed with Temporal", "Monsters have (200-240)%" }),
                with(new StashSearch { Name = "Tablets with rare monsters", Kind = Tab }, new[] { "Map has (25-35)% increased number of Rare", "Unique Monsters have 1" }, none),
                with(new StashSearch { Name = "Rings with life and resistance", Kind = Gear, Type = "Rings", All = true }, new[] { "+# to maximum Life", "+#% to all Elemental" }, none),
                with(new StashSearch { Name = "Boots with movement speed", Kind = Gear, Type = "Boots" }, new[] { "#% increased Movement Speed" }, none)
            };
            foreach (string m in all[4].Want) all[4].Min[m] = 30;
            return all;
        }
    }
}
