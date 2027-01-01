// Which materials could have changed an item from one snapshot to the next. Used by the crafting log.
// The rules come from what the materials say they do (materials.json) and from the modifiers of special ways (gear-library.json).
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    // One way to get from the item before to the item after.
    public class CraftWay
    {
        public List<CraftUse> Uses = new List<CraftUse>();
        public string Why = "";
        public bool Several; // the count is only the least it can be
        public bool Likely;  // made for exactly this change, so it comes first
    }

    public class CraftFit
    {
        // A modifier of a snapshot, "P T1 +159 to maximum Life (fractured)" taken apart.
        public class Line
        {
            public bool Prefix;
            public int Tier;
            public string Text = "", Kind = "", Key = "", Source = "";

            public static Line Of(string mod)
            {
                Match m = Regex.Match(mod ?? "", "^([PS]) (?:T(\\d+) )?(.*?)(?: \\(((?:(?:fractured|desecrated|crafted|unrevealed)\\s*)+)\\))?$");
                var l = new Line { Source = mod ?? "", Prefix = m.Groups[1].Value == "P", Text = m.Groups[3].Value, Kind = m.Groups[4].Value.Trim() };
                int.TryParse(m.Groups[2].Value, out l.Tier);
                l.Key = m.Groups[1].Value + string.Join("/", l.Text.Split(new[] { " / " }, StringSplitOptions.None).Select(s => CraftParser.Normalize(s)).ToArray());
                return l;
            }

            public bool Hidden { get { return Text.IndexOf("nrevealed", StringComparison.OrdinalIgnoreCase) >= 0 || Kind.Contains("unrevealed") || Regex.IsMatch(Text, "^Desecrated (Prefix|Suffix)$"); } }
            public bool Marked { get { return Regex.IsMatch(Text, "(Forge|Blood)mark", RegexOptions.IgnoreCase); } }
        }

        readonly Materials materials;
        readonly JewelMods mods;
        readonly GearLibrary library;

        public readonly CraftShot Before, After;
        public readonly List<Line> Gone = new List<Line>(), Came = new List<Line>();
        public int Values;                       // modifiers with only another value
        public readonly Dictionary<string, Line> Was = new Dictionary<string, Line>(); // these modifiers now, and what they were
        public bool Fractured;                   // a modifier was locked
        public readonly List<Line[]> Kept = new List<Line[]>(); // modifiers that stayed: before, after
        public readonly List<string> Anoint = new List<string>(); // passive skills that an anoint added: "Bestial Rage"
        public string NoRecipe = "";             // the one of them whose liquids are not known
        public readonly List<CraftWay> Ways = new List<CraftWay>();

        // The lowest modifier level that these orbs add (poe2db.tw, December 2026).
        static readonly Dictionary<string, int> Least = new Dictionary<string, int>
        {
            { "Greater Orb of Transmutation", 44 }, { "Perfect Orb of Transmutation", 70 }, { "Greater Orb of Augmentation", 44 }, { "Perfect Orb of Augmentation", 70 },
            { "Greater Regal Orb", 35 }, { "Perfect Regal Orb", 50 }, { "Greater Exalted Orb", 35 }, { "Perfect Exalted Orb", 50 }, { "Greater Chaos Orb", 35 }, { "Perfect Chaos Orb", 50 }
        };

        public CraftFit(CraftShot before, CraftShot after, Materials materials, JewelMods mods, GearLibrary library)
        {
            Before = before; After = after; this.materials = materials; this.mods = mods; this.library = library;
            if (before == null || after == null) return;
            Compare();
            Find();
        }

        CraftFit(CraftShot before, CraftShot after) { Before = before; After = after; }

        // Only what changed, without looking for the materials.
        public static CraftFit Changes(CraftShot before, CraftShot after)
        {
            var f = new CraftFit(before, after);
            if (before != null && after != null) f.Compare();
            return f;
        }

        // ---------- what changed ----------

        const string Allocates = "^(?:\\{[^}\\n]*\\}\\s*\\n)?Allocates ([^\\n]+?)(?:\\s*\\((?:enchant|augmented)\\))*[ \\t]*$";

        static List<string> Allocated(CraftShot s) { return s.Class == "Jewels" ? new List<string>() : Regex.Matches(s.Text.Replace("\r\n", "\n"), Allocates, RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).ToList(); }

        // The item without its anoint and its price note.
        static string Bare(CraftShot s) { return Regex.Replace(Regex.Replace(s.Text.Replace("\r\n", "\n"), Allocates, "", RegexOptions.Multiline), "^(Note: .*|-+|\\s*)$\\n?", "", RegexOptions.Multiline).Trim(); }

        void Compare()
        {
            if (Before.Text.Length > 0)
            {
                Anoint.AddRange(Allocated(After));
                foreach (string x in Allocated(Before)) Anoint.Remove(x);
            }
            Came.AddRange(After.Mods.Select(Line.Of));
            foreach (Line b in Before.Mods.Select(Line.Of))
            {
                Line same = Came.FirstOrDefault(c => c.Key == b.Key && c.Text == b.Text) ?? Came.FirstOrDefault(c => c.Key == b.Key && c.Tier == b.Tier);
                if (same == null) { Gone.Add(b); continue; }
                Came.Remove(same);
                Kept.Add(new[] { b, same });
                if (same.Text != b.Text) { Values++; Was[same.Source] = b; }
                if (same.Kind.Contains("fractured") && !b.Kind.Contains("fractured")) Fractured = true;
            }
        }

        // "+1 suffix, -1 prefix", for the line over the game
        public string Short()
        {
            var l = new List<string>();
            Action<string, IEnumerable<Line>> say = (sign, lines) =>
            {
                foreach (bool p in new[] { true, false })
                {
                    int n = lines.Count(x => x.Prefix == p);
                    if (n > 0) l.Add(sign + n + (p ? " prefix" : " suffix") + (n == 1 ? "" : "es"));
                }
            };
            say("+", Came); say("-", Gone);
            if (Before != null && Before.Rarity != After.Rarity && Before.Rarity.Length > 0) l.Insert(0, "now " + After.Rarity.ToLowerInvariant());
            if (Fractured) l.Add("fractured");
            if (l.Count == 0 && Values > 0) l.Add("new values");
            if (After != null && After.Corrupted && (Before == null || !Before.Corrupted)) l.Add("corrupted");
            if (l.Count == 0 && Before != null && Quality(Before) != Quality(After)) l.Add("quality " + Regex.Match(Quality(After), "\\+?\\d+%").Value);
            if (Anoint.Count > 0) l.Add("anoint " + string.Join(" and ", Anoint.ToArray()));
            return l.Count == 0 ? "changed" : string.Join(", ", l.ToArray());
        }

        static string Pick(string text, string pattern) { Match m = Regex.Match(text ?? "", pattern, RegexOptions.Multiline); return m.Success ? m.Groups[1].Value.Trim() : ""; }

        // ---------- which materials fit ----------

        static readonly string[] Words = { "amulet", "ring", "belt", "armour", "quiver", "jewel", "martial weapon", "caster weapon", "weapon", "wand", "staff", "sceptre" };

        // "Desecrates a Rare Armour" is only for armour. Without a word like that it is for everything.
        public static bool ForItem(Material m, GearKind kind, string itemClass)
        {
            string d = m.Does.ToLowerInvariant();
            int at = d.IndexOf("replaces other"); if (at >= 0) d = d.Substring(0, at);
            at = d.LastIndexOf(" modifiers on "); if (at >= 0) d = d.Substring(at);
            var need = new List<string>();
            foreach (string w in Words) if (Regex.IsMatch(d, "\\b" + w + "\\b")) { need.Add(w); if (w.EndsWith(" weapon")) d = d.Replace(w, ""); }
            if (need.Count == 0) return true;
            var has = new List<string>();
            if (kind == null) { if (itemClass != "Jewels") return true; has.Add("jewel"); }
            else if (kind.Group == "Jewellery" || kind.Type == "Quiver") has.Add(kind.Type.ToLowerInvariant());
            else if (kind.Group == "Armour" || kind.Group == "Off-hand") has.Add("armour");
            else
            {
                bool caster = kind.Type == "Wand" || kind.Type == "Staff" || kind.Type == "Sceptre";
                has.Add("weapon"); has.Add(caster ? "caster weapon" : "martial weapon");
                if (caster) has.Add(kind.Type.ToLowerInvariant());
            }
            return need.Any(has.Contains);
        }

        bool Here(Material m) { return m != null && ForItem(m, mods.Kind(After.Kind), After.Class); }

        // The level of a modifier's tier, 0 = not known.
        int LevelOf(Line l)
        {
            if (l.Tier <= 0 || l.Kind.Length > 0 && l.Kind != "fractured") return 0;
            JewelMod m = mods.For(After.Kind).FirstOrDefault(x => x.IsPrefix() == l.Prefix && Line.Of((x.IsPrefix() ? "P " : "S ") + x.Text).Key == l.Key);
            return m == null || l.Tier > m.Tiers.Count ? 0 : m.Tiers[l.Tier - 1].Level;
        }

        bool High(string orb, IEnumerable<Line> came)
        {
            int least;
            return !Least.TryGetValue(orb, out least) || came.All(l => { int v = LevelOf(l); return v == 0 || v >= least; });
        }

        // Does this modifier of an essence, alloy, ... look like the new one on the item?
        static bool Gives(LibraryMod e, Line l)
        {
            if (e.Affix.Length > 0 && (e.Affix == "prefix") != l.Prefix) return false;
            if (Line.Of((l.Prefix ? "P " : "S ") + Filled(e.Text)).Key != l.Key) return false;
            return InRange(e.Text, l.Text);
        }

        // "+(20-29) to maximum Life" -> "+20 to maximum Life"
        static string Filled(string text) { return Regex.Replace(text, "\\((\\d+(?:\\.\\d+)?)-\\d+(?:\\.\\d+)?\\)", "$1"); }

        static bool InRange(string can, string has)
        {
            const string number = "\\d+(?:\\.\\d+)?";
            Func<string, double> num = s => double.Parse(s, CultureInfo.InvariantCulture);
            List<Match> c = Regex.Matches(can, "\\((" + number + ")-(" + number + ")\\)|" + number).Cast<Match>().ToList();
            List<double> v = Regex.Matches(has, number).Cast<Match>().Select(m => num(m.Value)).ToList();
            return c.Count == v.Count && c.Zip(v, (a, b) => a.Groups[1].Success ? b >= Math.Min(num(a.Groups[1].Value), num(a.Groups[2].Value)) && b <= Math.Max(num(a.Groups[1].Value), num(a.Groups[2].Value)) : b == num(a.Value)).All(x => x);
        }

        CraftUse One(string name, int count = 1) { Material m = materials.Named(name); return m == null ? null : new CraftUse { Id = m.Id, Name = m.Name, Count = count }; }

        void Add(string why, bool several, params CraftUse[] uses)
        {
            if (uses.Any(u => u == null)) return; // not in materials.json any more
            Ways.Add(new CraftWay { Uses = uses.ToList(), Why = why, Several = several });
        }

        static readonly string[] Ranks = { "", "Greater ", "Perfect " };

        // The normal, greater and perfect orb. The better ones only when the new modifiers are high enough for them.
        void Orbs(string name, string why, int count = 1, bool several = false, params CraftUse[] with)
        {
            foreach (string rank in Ranks) if (High(rank + name, Came)) Add(why, several, new[] { One(rank + name, count) }.Concat(with).ToArray());
        }

        void Guaranteed(Func<Material, bool> which, Line came, string why)
        {
            var names = new HashSet<string>(library.For(After.Kind).Where(e => e.Affix.Length > 0 && Gives(e, came)).Select(e => e.Name));
            foreach (Material m in materials.All.Where(x => names.Contains(x.Name) && which(x) && Here(x))) Add(why, false, One(m.Name));
        }

        static bool Upgrades(Material m) { return m.Does.StartsWith("Upgrades a Magic item to a Rare item, adding a guaranteed"); }
        static bool Replaces(Material m) { return Regex.IsMatch(m.Does, "^Removes a random modifi?er and augments .*guaranteed", RegexOptions.IgnoreCase); }

        void Find()
        {
            bool more = Anoint.Count == 0 || Bare(Before) != Bare(After);
            if (more) Look();
            if (Anoint.Count > 0) Liquids(more && Ways.Count == 0 && Gone.Count + Came.Count + Values > 0);
        }

        // Every passive skill has its own three liquids. They are added to what else happened in this step.
        void Liquids(bool open)
        {
            var sets = new List<List<Material>> { new List<Material>() };
            foreach (string skill in Anoint)
            {
                List<List<Material>> known = materials.Liquids(skill);
                if (known.Count == 0) { NoRecipe = skill; foreach (CraftWay w in Ways) w.Several = true; return; }
                sets = sets.SelectMany(s => known.Select(k => s.Concat(k).ToList())).ToList();
            }
            List<CraftWay> other = Ways.ToList();
            if (other.Count == 0) other.Add(new CraftWay { Several = open });
            Ways.Clear();
            foreach (CraftWay w in other) foreach (List<Material> set in sets)
                Ways.Add(new CraftWay
                {
                    Uses = w.Uses.Select(u => u.Copy()).Concat(set.GroupBy(m => m.Id).Select(g => new CraftUse { Id = g.Key, Name = g.First().Name, Count = g.Count() })).ToList(),
                    Why = (w.Why.Length > 0 ? w.Why + ", " : "") + "anoints " + string.Join(" and ", Anoint.ToArray()) + (open ? ", without the other changes" : ""), Several = w.Several, Likely = w.Likely
                });
        }

        void Look()
        {
            Special();
            string was = Before.Rarity, now = After.Rarity;
            int g = Gone.Count, c = Came.Count;
            Func<string, bool> text = s => Regex.IsMatch(After.Text, "^" + s + "$", RegexOptions.Multiline), had = s => Regex.IsMatch(Before.Text, "^" + s + "$", RegexOptions.Multiline);
            bool both = Before.Text.Length > 0 && After.Text.Length > 0;

            if (both && text("Mirrored") && !had("Mirrored")) { Add("makes a copy", false, One("Mirror of Kalandra")); return; }
            if (both && had("Unidentified") && !text("Unidentified")) { Add("shows the modifiers", false, One("Scroll of Wisdom")); return; }
            if (After.Corrupted && !Before.Corrupted)
            {
                Add("corrupts the item", false, One("Vaal Orb"));
                if (Came.Any(l => l.Hidden)) foreach (Material m in materials.All.Where(x => x.Group == "Bones" && Here(x))) Add("replaces everything and corrupts", false, One(m.Name), One("Omen of Putrefaction"));
                if (both && Quality(Before) != Quality(After)) foreach (Material m in materials.All.Where(x => x.Does.Contains("chance of Corrupting") && Here(x))) Add("better quality, can corrupt", false, One(m.Name));
                return;
            }
            if (Before.Corrupted)
            {
                Add("changes a corrupted item", false, One("Architect's Orb"));
                foreach (Material m in materials.All.Where(x => x.Does.StartsWith("Upgrades a Corruption Enchantment") && Here(x))) if (g > 0) Add("upgrades the corruption, takes a modifier", false, One(m.Name));
                return;
            }
            if (Gone.Count(l => l.Hidden) > 0 && Gone.All(l => l.Hidden) && c == g)
            {
                Ways.Add(new CraftWay { Why = "costs nothing", Uses = { new CraftUse { Id = Materials.OtherId, Name = CraftUse.Reveal, Free = true } } });
                return;
            }
            if (Gone.Count(l => l.Marked) == 1 && g == 1 && c == 1)
            {
                Ways.Add(new CraftWay { Why = "turns the mark into a modifier", Uses = { new CraftUse { Id = Materials.OtherId, Name = "Reforged", Free = true } } });
                return;
            }
            if (Fractured && g == 0 && c == 0) { Add("locks a modifier", false, One("Fracturing Orb")); return; }

            if (now == "Unique" && was != "Unique") Add("makes it unique", false, One("Orb of Chance"));
            else if (was == "Normal" && now == "Magic")
            {
                if (c == 1) Orbs("Orb of Transmutation", "magic with 1 modifier");
                if (c == 2) Add("magic, then a second modifier", false, One("Orb of Transmutation"), One("Orb of Augmentation"));
            }
            else if (was == "Normal" && now == "Rare")
            {
                if (c == 4) Add("rare with 4 modifiers", false, One("Orb of Alchemy"));
                if (c > 4) Add("rare, then more modifiers", false, One("Orb of Alchemy"), One("Exalted Orb", c - 4));
                if (c == 3) Add("three steps in a row", false, One("Orb of Transmutation"), One("Orb of Augmentation"), One("Regal Orb"));
                if (c == 2) Add("magic, then rare", false, One("Orb of Transmutation"), One("Regal Orb"));
            }
            else if (was == "Magic" && now == "Rare")
            {
                if (g == 0 && c == 1)
                {
                    if (!Came[0].Kind.Contains("crafted")) Orbs("Regal Orb", "rare, adds 1 modifier");
                    Guaranteed(Upgrades, Came[0], "rare, adds exactly this modifier");
                }
                if (g == 0 && c > 1) Add("rare, then more modifiers", false, One("Regal Orb"), One("Exalted Orb", c - 1));
                if (After.Mods.Count == 4 && (g > 0 || c == 4)) Add("rare with 4 new modifiers", false, One("Orb of Alchemy"));
            }
            else if (was == "Magic" && now == "Magic") Magic(g, c);
            else if (was == "Rare" && now == "Rare") Rare(g, c);
            if (Ways.Count > 0 || g + c > 0) return;
            if (both && Quality(Before) != Quality(After)) Rest();
            if (Values > 0) { Add("new values", true, One("Divine Orb")); return; }
            if (both && Ways.Count == 0) Rest();
        }

        void Magic(int g, int c)
        {
            if (g == 0 && c == 1) Orbs("Orb of Augmentation", "adds a modifier");
            else if (c == 0 && g > 0) Add(g == 1 ? "takes a modifier" : "takes " + g + " modifiers", false, One("Orb of Annulment", g));
            else if (g > 0 && c > 0) Add("take one, add one, again and again", true, One("Orb of Annulment", g), One("Orb of Augmentation", c));
        }

        // ---------- materials that turn a modifier into its twin of another element ----------

        const string Elements = "Fire|Cold|Lightning";

        // The elements a modifier is about: "+15% to Fire and Chaos Resistances" -> Fire, Chaos
        static List<string> ElementsOf(string text) { return Regex.Matches(text, "\\b(" + Elements + "|Chaos)\\b").Cast<Match>().Select(m => m.Value).Distinct().ToList(); }

        // The same words without the elements: "+#% to Resistance"
        static string Twin(Line l) { return l.Key.Substring(0, 1) + Regex.Replace(Regex.Replace(CraftParser.Normalize(l.Text), "\\b(" + Elements + "|Chaos)\\b( and (" + Elements + "|Chaos)\\b)?", "*", RegexOptions.IgnoreCase), "resistances", "resistance"); }

        // Could this one have become that one? A hybrid like "Fire and Chaos Resistances" becomes the full modifier.
        static bool Turned(Line a, Line b, List<string> from, string to)
        {
            List<string> was = ElementsOf(a.Text), now = ElementsOf(b.Text);
            return now.Count == 1 && now[0] == to && was.Any(from.Contains) && was.All(x => x == to || from.Contains(x)) && Twin(a) == Twin(b);
        }

        bool AllTurned(List<string> from, string to)
        {
            List<Line> left = Came.ToList();
            foreach (Line a in Gone)
            {
                Line b = left.FirstOrDefault(x => Turned(a, x, from, to));
                if (b == null) return false;
                left.Remove(b);
            }
            return left.Count == 0;
        }

        // A flux turns a resistance, Aldur's runes turn all elemental modifiers of a weapon. Nobody hits that by chance, so they come first.
        void Special()
        {
            if (Gone.Count == 0 || Gone.Count != Came.Count || After.Corrupted || Before.Corrupted || Before.Rarity != After.Rarity) return;
            if (Gone.All(l => Regex.IsMatch(l.Text, "Resistances?$")))
                foreach (Material m in materials.All)
                {
                    Match x = Regex.Match(m.Does, "^Transforms a random (.*?) Resistance modifier .* equivalent (\\w+) resistance", RegexOptions.IgnoreCase);
                    if (x.Success && AllTurned(ElementsOf(x.Groups[1].Value), x.Groups[2].Value)) Likely(Gone.Count == 1 ? "turns this resistance into " + x.Groups[2].Value.ToLowerInvariant() : "turns one resistance each", One(m.Name, Gone.Count));
                }
            foreach (LibraryMod e in library.For(After.Kind).Where(e => e.Affix.Length == 0))
            {
                Match x = Regex.Match(e.Text, "transforms all (.*?) modifiers .*equivalent (\\w+) modifiers", RegexOptions.IgnoreCase);
                Material m = x.Success ? materials.Named(e.Name) : null;
                if (m != null && Here(m) && !Ways.Any(w => w.Uses[0].Id == m.Id) && AllTurned(ElementsOf(x.Groups[1].Value), x.Groups[2].Value)) Likely("turns all of them into " + x.Groups[2].Value.ToLowerInvariant(), One(m.Name));
            }
        }

        void Likely(string why, CraftUse use) { int n = Ways.Count; Add(why, false, use); if (Ways.Count > n) Ways[n].Likely = true; }

        void Rare(int g, int c)
        {
            Line came = c == 1 ? Came[0] : null;
            if (c > 0 && Came.All(l => l.Hidden || l.Kind.Contains("desecrated")) && g <= 1)
            {
                foreach (Material m in materials.All.Where(x => x.Group == "Bones" && Here(x))) Add(g == 0 ? "adds a desecrated modifier" : "puts a desecrated modifier in place", false, One(m.Name));
                return;
            }
            if (came != null && came.Marked)
            {
                string mark = Regex.Match(came.Text, "((Greater|Perfect|Upgrading) )?(Forge|Blood)mark", RegexOptions.IgnoreCase).Value; // "a Forgemark", "a Greater Forgemark"
                foreach (Material m in materials.All.Where(x => x.Group == "Forgemarks" && Regex.IsMatch(x.Does, "\\ban? " + mark + "\\b", RegexOptions.IgnoreCase) && Here(x))) Add("marks a modifier", false, One(m.Name));
                return;
            }
            bool made = Came.Any(l => l.Kind.Contains("crafted"));
            if (g == 0 && c == 1 && !made) Orbs("Exalted Orb", "adds a modifier");
            else if (g == 0 && c == 2 && !made)
            {
                Orbs("Exalted Orb", "adds two at once", 1, false, One("Omen of Greater Exaltation"));
                Orbs("Exalted Orb", "one after the other", 2);
            }
            else if (g == 0 && c > 2 && !made) Orbs("Exalted Orb", "one after the other", c);
            else if (c == 0 && g > 0) Add(g == 1 ? "takes a modifier" : "takes " + g + " modifiers", false, One("Orb of Annulment", g));
            else if (g == 1 && c == 1)
            {
                Guaranteed(Replaces, came, "takes one, adds exactly this modifier");
                if (!made)
                {
                    var exact = Ways.Where(w => !w.Likely).ToList(); Ways.RemoveAll(w => !w.Likely);
                    Orbs("Chaos Orb", "takes one, adds one");
                    Ways.AddRange(exact);
                    Add("two steps", false, One("Orb of Annulment"), One("Exalted Orb"));
                }
            }
            else if (g > 0 && c > 0 && !made)
            {
                // a rolling session: every orb changes one modifier, so this many at least
                int n = Math.Min(g, c);
                if (g == c) Orbs("Chaos Orb", "many in a row, type how many", n, true);
                else if (c > g) Orbs("Chaos Orb", "chaos rolling, then a slam", n, true, One("Exalted Orb", c - g));
                else Add("chaos rolling, then annul", true, One("Chaos Orb", n), One("Orb of Annulment", g - c));
            }
        }

        static string Quality(CraftShot s) { return Pick(s.Text, "^(Quality.*)$"); }

        // Not the modifiers: quality, sockets, runes, implicits.
        void Rest()
        {
            if (Quality(Before) != Quality(After))
            {
                string kind = Pick(Quality(After), "^Quality \\((.*?) Modifiers\\)");
                foreach (Material m in materials.All.Where(x => x.Group == "Quality" && Here(x) && (kind.Length == 0 || x.Does.Contains(" " + kind) || x.Does.StartsWith("Improves")))) Add("better quality", true, One(m.Name));
                return;
            }
            JewelItem a = JewelItem.Parse(Before.Text, mods), b = JewelItem.Parse(After.Text, mods);
            List<string> fresh = b.Fixed.ToList();
            foreach (string s in a.Fixed) fresh.Remove(s);
            fresh.RemoveAll(s => Anoint.Any(x => s == "Allocates " + x));
            if (fresh.Count > 0)
            {
                foreach (LibraryMod e in library.For(After.Kind).Where(e => e.Affix.Length == 0 && e.Text.Split(new[] { " / " }, StringSplitOptions.None).Any(t => fresh.Any(f => CraftParser.Normalize(f) == CraftParser.Normalize(Filled(t)) && InRange(t, f)))))
                {
                    Material m = materials.Named(e.Name);
                    if (m != null && m.Group == "Runes" && !Ways.Any(w => w.Uses[0].Id == m.Id)) Add("goes into a socket", false, One(m.Name));
                }
                if (Ways.Count == 0 && a.Fixed.Count == b.Fixed.Count) Add("new values", true, One("Divine Orb"));
                return;
            }
            string sa = Pick(Before.Text, "^Sockets: (.*)$"), sb = Pick(After.Text, "^Sockets: (.*)$");
            if (sb.Length > sa.Length && Here(materials.Named("Artificer's Orb"))) Add("adds a socket", false, One("Artificer's Orb"));
        }

        // Omens that go with the materials and with what happened.
        public List<Material> Omens(IEnumerable<CraftUse> uses) { return materials.OmensFor(uses).Where(Could).ToList(); }

        bool Could(Material omen)
        {
            string d = omen.Does.ToLowerInvariant();
            if (Before == null || After == null) return true;
            if (d.Contains("add only suffix")) return Came.Count > 0 && Came.All(l => !l.Prefix);
            if (d.Contains("add only prefix")) return Came.Count > 0 && Came.All(l => l.Prefix);
            if (d.Contains("remove only suffix")) return Gone.Count > 0 && Gone.All(l => !l.Prefix);
            if (d.Contains("remove only prefix")) return Gone.Count > 0 && Gone.All(l => l.Prefix);
            if (d.Contains("remove only desecrated")) return Gone.Count > 0 && Gone.All(l => l.Kind.Contains("desecrated"));
            if (d.Contains("reroll the options")) return Came.Any(l => l.Kind.Contains("desecrated") && !l.Hidden); // only the reveal uses it up
            if (d.Contains("add two random")) return Came.Count == 2;
            if (d.Contains("sanctify")) return After.Text.Contains("Sanctified");
            if (d.Contains("only reroll implicit")) return Values == 0;
            if (d.Contains("replace all modifiers")) return After.Corrupted;
            if (d.Contains("lowest level"))
            {
                if (Gone.Count != 1) return false;
                List<int> all = Before.Mods.Select(Line.Of).Where(l => !l.Kind.Contains("fractured")).Select(LevelOf).ToList();
                int mine = LevelOf(Gone[0]);
                return mine == 0 || all.All(v => v == 0 || v >= mine);
            }
            return true;
        }
    }
}
