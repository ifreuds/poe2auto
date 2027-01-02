// Gear rolling (jewellery, armour, weapons): gear types, modifier list, item reader, the chaos loop and the profit log. The odds are in Odds.cs.
// Nothing here touches Windows input directly, see IGame in Waystone.cs. TestJewel.cs runs the loop
// against a simulated currency tab.
//
// The item lies in the middle slot of the currency tab, so a run never leaves that tab. A Chaos Orb
// takes one modifier away and adds a new one.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    // ---------------- modifiers ----------------

    public class JewelTier
    {
        public string Name { get; set; }  // "of the Titan"
        public int Level { get; set; }    // item level it needs
        public string Text { get; set; }  // "+(31-33) to Strength"
    }

    // A line of "Mods" in gear-data.json. The first tier is the best one, T1. Gear types share it when all tiers are the same.
    public class JewelMod
    {
        public string Affix { get; set; }
        public string Text { get; set; }  // "+# to Strength"
        public List<JewelTier> Tiers { get; set; }
        public List<string> Groups { get; set; } // an item has at most one modifier of a group

        public List<string> Tags { get; set; }   // the game's own: "Life", "Attack", ..., they decide for example which catalyst helps

        public JewelMod() { Groups = new List<string>(); Tags = new List<string>(); }

        List<string> norm;
        public string Id() { return Affix + ": " + Text; }
        public bool IsPrefix() { return Affix == "prefix"; }

        // A modifier with two lines only fits when both are there.
        public bool Fits(AffixBlock b)
        {
            if (norm == null) norm = Text.Split(new[] { " / " }, StringSplitOptions.None).Select(l => CraftParser.Normalize(l)).ToList();
            return b.Affix == Affix && b.Norm.Count == norm.Count && norm.All(n => b.Norm.Contains(n));
        }
    }

    // A gear type with its own modifiers: "Ring", "Gloves Str Dex", "Wand Fire".
    public class GearKind
    {
        public string Id { get; set; }
        public string Type { get; set; }     // "Gloves"
        public string Variant { get; set; }  // "Str Dex", "Fire", "Any" (wands and staves of all spells), "Normal", or ""
        public string Group { get; set; }    // "Armour"
        public string Class { get; set; }    // "Gloves", the Item Class the game prints
        public List<int> Mods { get; set; }  // places in GearData.Mods

        public string Part() { return Variant == "Any" ? "Any element" : Variant.Replace(' ', '/'); }
        public string Name() { return Variant == "" || Variant == "Any" || Variant == "Normal" ? Type : Type + " (" + Part() + ")"; }

        // "a ring", "gloves (Str/Dex)"
        public string Phrase()
        {
            string n = char.ToLowerInvariant(Type[0]) + Name().Substring(1);
            return (Type == "Gloves" || Type == "Boots" ? "" : "aeiou".IndexOf(n[0]) >= 0 && !n.StartsWith("one") ? "an " : "a ") + n;
        }
    }

    public class GearBase
    {
        public string Name { get; set; }
        public string Kind { get; set; }     // GearKind.Id
        public int Level { get; set; }       // the character level it needs
        public int Str { get; set; }
        public int Dex { get; set; }
        public int Int { get; set; }
        public string Stats { get; set; }    // "Armour 244, Block 26%"
        public string Implicit { get; set; }
        public string Art { get; set; }      // the picture, see Icons.Art

        public GearBase() { Name = ""; Kind = ""; Stats = ""; Implicit = ""; Art = ""; }

        public string Rune() { return Name.StartsWith("Runeforged ") ? "Runeforged" : Name.StartsWith("Runemastered ") ? "Runemastered" : ""; }

        // "Level 65, 104 Str, 52 Dex"
        public string Needs() { return "Level " + Level + (Str > 0 ? ", " + Str + " Str" : "") + (Dex > 0 ? ", " + Dex + " Dex" : "") + (Int > 0 ? ", " + Int + " Int" : ""); }
    }

    // gear-data.json, made by tools/make-gear-data.py from the game data.
    public class GearData
    {
        public List<GearKind> Kinds { get; set; }
        public List<JewelMod> Mods { get; set; }
        public List<GearBase> Bases { get; set; }

        public GearData() { Kinds = new List<GearKind>(); Mods = new List<JewelMod>(); Bases = new List<GearBase>(); }
    }

    public class JewelMods
    {
        public readonly List<GearKind> Kinds;
        readonly Dictionary<string, List<JewelMod>> mods = new Dictionary<string, List<JewelMod>>();
        readonly Dictionary<string, GearBase> bases = new Dictionary<string, GearBase>();
        readonly Dictionary<string, List<GearBase>> basesOf = new Dictionary<string, List<GearBase>>(); // the highest level first, runeforged ones last

        public JewelMods(GearData d)
        {
            Kinds = d.Kinds;
            foreach (GearKind k in Kinds) mods[k.Id] = k.Mods.Select(i => d.Mods[i]).ToList();
            foreach (GearBase b in d.Bases) bases[b.Name] = b;
            foreach (GearKind k in Kinds) basesOf[k.Id] = d.Bases.Where(b => b.Kind == k.Id).OrderBy(b => b.Rune()).ThenByDescending(b => b.Level).ToList();
        }

        public GearKind Kind(string id) { return Kinds.FirstOrDefault(k => k.Id == id); }
        public string Name(string id) { GearKind k = Kind(id); return k == null ? id : k.Name(); }
        public List<JewelMod> For(string kind) { List<JewelMod> l; return mods.TryGetValue(kind, out l) ? l : new List<JewelMod>(); }
        public List<GearBase> Bases(string kind) { List<GearBase> l; return basesOf.TryGetValue(kind, out l) ? l : new List<GearBase>(); }

        // Two lines of one modifier can change places when the game data is read again, so the order does not count.
        public JewelMod Get(string kind, string id) { return For(kind).FirstOrDefault(m => m.Id() == id) ?? For(kind).FirstOrDefault(m => Sorted(m.Id()) == Sorted(id)); }

        static string Sorted(string id)
        {
            int at = id.IndexOf(": ");
            return at < 0 ? id : id.Substring(0, at + 2) + string.Join(" / ", id.Substring(at + 2).Split(new[] { " / " }, StringSplitOptions.None).OrderBy(l => l, StringComparer.Ordinal).ToArray());
        }

        public GearBase Base(string name)
        {
            GearBase b;
            if (name.StartsWith("Superior ")) name = name.Substring(9);
            return bases.TryGetValue(name, out b) ? b : null;
        }

        // What an item is. Its base decides. A base that is newer than the list counts as the wanted type if the item class fits.
        public string KindOf(string itemClass, string name, string wanted)
        {
            GearBase b = Base(name);
            if (b != null) return b.Kind;
            List<GearKind> can = Kinds.Where(k => k.Class == itemClass || k.Class == itemClass + "s").ToList();
            return can.Any(k => k.Id == wanted) ? wanted : can.Count > 0 ? can[0].Id : "";
        }

        // By its text, or else by its name if only one modifier has it.
        // All modifiers of a copied item, with their values as the game shows them.
        public List<JewelRoll> Rolls(string kind, string text)
        {
            CatalystQuality q = CatalystQuality.Of(text);
            var all = new List<JewelRoll>();
            foreach (AffixBlock b in CraftParser.Parse(text))
            {
                JewelRoll r = Find(kind, b);
                all.Add(r);
                if (q.Percent == 0) continue;
                bool tenths = r.Mod != null && r.Mod.Tiers.Any(t => Regex.IsMatch(t.Text, "\\d\\.\\d"));
                string shown = string.Join(" / ", b.Lines.Select(l => q.Show(l, b.Head, r.Mod == null ? new List<string>() : r.Mod.Tags, tenths)).ToArray());
                if (shown == r.Text) continue;
                r.Shown = shown; r.Tenths = tenths;
                r.More = q.For(b.Head, r.Mod == null ? new List<string>() : r.Mod.Tags);
            }
            return all;
        }

        public JewelRoll Find(string kind, AffixBlock b)
        {
            var r = new JewelRoll { Name = b.Name, Range = string.Join(", ", b.Lines.Select(l => CraftParser.Ranges(l)).Where(x => x.Length > 0).ToArray()), Kind = b.Special, IsPrefix = b.Affix == "prefix", Tier = b.Tier, Text = string.Join(" / ", b.Lines.Select(l => Clean(l)).ToArray()) };
            if (Regex.IsMatch(r.Text, "^Desecrated (Prefix|Suffix)$")) { r.Kind = "unrevealed desecrated"; return r; } // the game calls it "Veiled"
            List<JewelMod> can = For(kind).Where(m => m.Affix == b.Affix).ToList();
            r.Mod = can.FirstOrDefault(m => m.Fits(b));
            if (r.Mod == null && b.Name.Length > 0)
            {
                List<JewelMod> named = can.Where(m => m.Tiers.Any(t => t.Name == b.Name)).ToList();
                if (named.Count == 1) r.Mod = named[0];
            }
            // the name tells which line of the list it is, and so what the player picked; the printed tier counts when the list has no such name
            int at = r.Mod == null ? -1 : r.Mod.Tiers.FindIndex(t => t.Name == b.Name);
            if (at >= 0) r.Tier = at + 1;
            else if (r.Kind.Length > 0 && r.Mod != null) r.Tier = TierByValue(r.Mod, r.Text); // an essence counts its own tiers
            return r;
        }

        // The tier whose ranges hold these numbers, or 0.
        internal static int TierByValue(JewelMod m, string text)
        {
            const string number = "\\d+(?:\\.\\d+)?";
            Func<string, double> num = s => double.Parse(s, CultureInfo.InvariantCulture);
            List<double> has = Regex.Matches(text, number).Cast<Match>().Select(x => num(x.Value)).ToList();
            for (int i = 0; i < m.Tiers.Count; i++)
            {
                List<Match> can = Regex.Matches(m.Tiers[i].Text, "\\((" + number + ")-(" + number + ")\\)|" + number).Cast<Match>().ToList();
                if (can.Count == has.Count && can.Zip(has, (c, v) => c.Groups[1].Success ? v >= Math.Min(num(c.Groups[1].Value), num(c.Groups[2].Value)) && v <= Math.Max(num(c.Groups[1].Value), num(c.Groups[2].Value)) : v == num(c.Value)).All(x => x)) return i + 1;
            }
            return 0;
        }

        // "+32(31-33) to Strength" -> "+32 to Strength"
        public static string Clean(string line) { return Regex.Replace(CraftParser.FixedRe.Replace(line, ""), "(?<=\\d)\\(-?[\\d.]+\\s*[-\\u2013\\u2014]\\s*-?[\\d.]+\\)", ""); }
    }

    public class JewelRoll
    {
        public JewelMod Mod;   // null = not in gear-data.json
        public bool IsPrefix;
        public int Tier;       // 0 = unknown
        public string Name = "", Range = ""; // "Cruel" and "135 to 154", as the game prints them
        public string Text, Kind = ""; // Kind: "fractured", "desecrated", "crafted" or ""
        public string Shown = "";      // Text with the quality of a catalyst, as the game shows it on the item; "" = the same as Text
        public int More;               // for Shown: what the quality adds, in percent
        public bool Tenths;            // for Shown: the game counts it in tenths
        public string Seen { get { return Shown.Length > 0 ? Shown : Text; } }
        public override string ToString() { return (Tier > 0 ? "T" + Tier + " " : "") + Text + (Kind.Length > 0 ? " (" + Kind + ")" : ""); }
    }

    // "Quality (Attack Modifiers): +35%", from a catalyst. The game copies the values without it, but shows them with it.
    public class CatalystQuality
    {
        const string Defences = "armour evasion energy shield";
        public int Percent;
        string type = "";
        bool named; // the game itself writes "35% Increased" at the modifiers it helps

        public static CatalystQuality Of(string text)
        {
            Match m = Regex.Match(text ?? "", "^Quality \\((.+?) Modifiers?\\): \\+?(\\d{1,3})%", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            var q = new CatalystQuality { named = Regex.IsMatch(text ?? "", "^\\{.*\\d+% Increased\\s*\\}", RegexOptions.Multiline) };
            if (m.Success) { q.type = Words(m.Groups[1].Value); q.Percent = int.Parse(m.Groups[2].Value); }
            return q;
        }

        // " attack ", or for "Defence" the three kinds it stands for
        static string Words(string s) { return " " + Regex.Replace(Regex.Replace(s.ToLowerInvariant(), "\\bdefen[cs]es?\\b", Defences), "attributes", "attribute") + " "; }

        // What quality adds to a modifier with this "{ ... }" line, in percent.
        public int For(string head, IEnumerable<string> tags)
        {
            if (Percent == 0) return 0;
            Match own = Regex.Match(head, "(\\d{1,3})% Increased\\s*\\}$");
            if (named) return own.Success ? int.Parse(own.Groups[1].Value) : 0;
            string[] parts = Regex.Split(head.Trim('{', '}', ' '), "\\s[\u2014\u2013]\\s");
            string all = Words(string.Join(", ", parts.Skip(1).Concat(tags).ToArray()));
            return Regex.Split(all, ",").Select(t => t.Trim()).Any(t => t == Defences ? type.Contains("armour") : t.Length > 0 && Regex.IsMatch(type, "\\b" + Regex.Escape(t) + "\\b")) ? Percent : 0;
        }

        // "+3 to Level of all Melee Skills" with 35% -> "+4 ...": the game cuts what is behind the last digit it shows
        public string Show(string line, string head, IEnumerable<string> tags, bool tenths)
        {
            int more = CraftParser.FixedRe.IsMatch(line) ? 0 : For(head, tags);
            string clean = JewelMods.Clean(line);
            if (more == 0) return clean;
            return Raise(clean, more, tenths || Regex.IsMatch(line, "\\d\\.\\d"));
        }

        // Every number of a line with that much more, cut like in the game.
        public static string Raise(string clean, int more, bool tenths)
        {
            int scale = tenths ? 10 : 1;
            return Regex.Replace(clean, "\\d+(?:\\.\\d+)?", m => (Math.Floor(decimal.Parse(m.Value, CultureInfo.InvariantCulture) * (100 + more) / 100 * scale) / scale).ToString("0.#", CultureInfo.InvariantCulture));
        }
    }

    // ---------------- reading the item ----------------

    public class JewelItem
    {
        public string Kind = "", Rarity = "", Base = "", Text = "", ItemClass = "", Name = "", Requires = ""; // Name only on a rare or unique item
        public List<string> Stats = new List<string>(), Fixed = new List<string>(); // damage, armour and so on; implicits, runes and enchantments
        public List<string> FixedShown = new List<string>(); // Fixed with the quality of a catalyst
        public List<string> Runes = new List<string>(); // the part of Fixed that comes from the sockets
        public int Level;
        public bool Corrupted, Unidentified, Mirrored;
        public List<JewelRoll> Mods = new List<JewelRoll>();

        public static JewelItem Parse(string text, JewelMods mods, string wanted = "")
        {
            var it = new JewelItem { Text = text ?? "" };
            string[] lines = it.Text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToArray();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("Item Class: ")) it.ItemClass = line.Substring(12);
                else if (line.StartsWith("Rarity: "))
                {
                    it.Rarity = line.Substring(8);
                    // a rare item has its own name first, then the base
                    string next = i + 1 < lines.Length ? lines[i + 1] : "", after = i + 2 < lines.Length ? lines[i + 2] : "";
                    it.Base = after.Length > 0 && !after.StartsWith("---") ? after : next;
                    if (it.Base != next) it.Name = next;
                }
                else if (line.StartsWith("Item Level: ")) int.TryParse(line.Substring(12), out it.Level);
                else if (line == "Corrupted" || line == "Twice Corrupted") it.Corrupted = true;
                else if (line == "Mirrored") it.Mirrored = true;
                else if (line.StartsWith("Unidentified")) it.Unidentified = true;
            }
            it.ReadSheet(lines);
            it.Kind = mods.KindOf(it.ItemClass, it.Base, wanted);
            if (it.Kind.Length > 0) it.Mods = mods.Rolls(it.Kind, it.Text);
            return it;
        }

        // Only the other lines, without the modifiers.
        public static JewelItem Sheet(string text)
        {
            var it = new JewelItem { Text = text ?? "" };
            it.ReadSheet(it.Text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToArray());
            return it;
        }

        // The other lines the game shows on the item, for the picture of it in the app.
        void ReadSheet(string[] lines)
        {
            bool head = true, fixedNow = false, runeNow = false; // head: before the item level
            int part = 0;
            string under = ""; // the "{ ... }" line above
            CatalystQuality quality = CatalystQuality.Of(string.Join("\n", lines));
            foreach (string line in lines)
            {
                if (line.StartsWith("---")) { part++; fixedNow = runeNow = false; under = ""; continue; }
                if (line.StartsWith("Item Level: ")) head = false;
                if (part == 0 || line.Length == 0) continue;
                if (line.StartsWith("{")) { under = line; fixedNow = !Regex.IsMatch(line, "(Prefix|Suffix) Modifier"); runeNow = fixedNow && Regex.IsMatch(line, "Rune|Socket|Augment"); continue; }
                Match tag = Regex.Match(line, "\\s*\\((implicit|rune|enchant)\\)$");
                if (fixedNow || tag.Success)
                {
                    string bare = tag.Success ? line.Substring(0, tag.Index) : line;
                    Fixed.Add(JewelMods.Clean(bare));
                    FixedShown.Add(quality.Show(bare, under, new string[0], false));
                    if (runeNow || tag.Groups[1].Value == "rune") Runes.Add(Fixed[Fixed.Count - 1]);
                }
                else if (line.StartsWith("Requires: ")) Requires = Plain(line.Substring(10));
                else if (head && line.Contains(": ") && !line.StartsWith("Sockets: ")) Stats.Add(Plain(line));
            }
        }

        static string Plain(string line) { return Regex.Replace(line, "\\s*\\((augmented|unmet|fire|cold|lightning|chaos|physical)\\)", ""); }

        // The same item in the same state, so a second run on it belongs to the first one in the log.
        public string Key() { return Base + " | " + Level + " | " + string.Join(" | ", Mods.Select(m => m.ToString()).ToArray()); }

        public string Summary() { return Rarity + " " + Base + ", item level " + Level + ": " + string.Join("; ", Mods.Select(m => m.ToString()).ToArray()); }
    }

    // ---------------- settings ----------------

    public class JewelWanted
    {
        public string Mod { get; set; }     // JewelMod.Id()
        public int MaxTier { get; set; }    // 0 = any tier, 1 = only the best

        public int Lowest(JewelMod m) { return MaxTier <= 0 ? m.Tiers.Count : Math.Min(MaxTier, m.Tiers.Count); }
        public bool Fits(JewelRoll r) { return r.Mod != null && r.Mod.Id() == Mod && (MaxTier <= 0 || r.Tier > 0 && r.Tier <= MaxTier); }
        public string Title(JewelMod m) { int n = Lowest(m); return m.Text + (n == m.Tiers.Count ? ", any tier" : n == 1 ? ", T1" : ", T" + n + " or better"); }
    }

    public class JewelConfig
    {
        public string Kind { get; set; }
        public string Orb { get; set; }
        public int Limit { get; set; }      // most orbs for one start, 0 = no limit
        public Dictionary<string, List<JewelWanted>> Wanted { get; set; } // per kind
        public Dictionary<string, string> Bases { get; set; }             // per kind, the base that was picked or rolled last
        public Dictionary<string, int> Levels { get; set; }               // per kind, the item level; none = not known
        public string League { get; set; }                                // the league these rates are from
        public Dictionary<string, double> PerDivine { get; set; }         // how many of each orb one Divine Orb buys
        public string RateTime { get; set; }  // when the market data is from
        public bool RateByHand { get; set; }
        public int StallMs { get; set; }      // a click that shows nothing for this long gets checked

        public JewelConfig()
        {
            Kind = "Amulet"; Orb = ChaosOrbs.Normal; Limit = 100; League = ""; RateTime = ""; StallMs = 1200;
            Wanted = new Dictionary<string, List<JewelWanted>>();
            Bases = new Dictionary<string, string>();
            Levels = new Dictionary<string, int>();
            PerDivine = new Dictionary<string, double>();
        }

        public List<JewelWanted> Now()
        {
            List<JewelWanted> l;
            if (!Wanted.TryGetValue(Kind, out l) || l == null) Wanted[Kind] = l = new List<JewelWanted>();
            return l;
        }

        public double Rate() { double r; return PerDivine.TryGetValue(Orb, out r) ? r : 0; }
        public int Level() { int l; return Levels.TryGetValue(Kind, out l) ? l : 0; }

        // The picked modifiers of the old amulet window, config.json.
        public void TakeOver(AppConfig old, JewelMods mods)
        {
            if (old == null || old.Rules == null) return;
            var l = new List<JewelWanted>();
            foreach (ModRule r in old.Rules.Where(r => !r.Unarmed))
            {
                string id = (r.Affix ?? "").ToLowerInvariant() + ": " + r.Mod;
                if (mods.Get("Amulet", id) != null && l.All(w => w.Mod != id)) l.Add(new JewelWanted { Mod = id, MaxTier = r.MaxTier });
            }
            if (l.Count > 0) Wanted["Amulet"] = l;
        }
    }

    // ---------------- the run ----------------

    public class JewelRunner
    {
        public const int MostSame = 3; // clicks in a row without a visible change before the run stops

        readonly JewelConfig cfg;
        readonly JewelMods mods;
        readonly IGame game;
        readonly Action<string> log;
        readonly TabRef tab;
        readonly Point orbAt, itemAt;
        readonly int tabWait;
        int left, first; // orbs in the tab

        public int Spent, SameRolls;
        public string Result = "stopped";  // hit, limit, out, stopped, error, ready (nothing to do)
        public JewelItem Before, Item;
        public JewelRoll Hit;
        public JewelWanted HitWanted;
        public Action<int> OnRoll;

        public JewelRunner(JewelConfig cfg, JewelMods mods, IGame game, Action<string> log, TabRef tab, Point orbAt, Point itemAt, int tabWait)
        {
            this.cfg = cfg; this.mods = mods; this.game = game; this.log = log; this.tab = tab; this.orbAt = orbAt; this.itemAt = itemAt; this.tabWait = tabWait;
        }

        StopRun Error(string text) { Result = "error"; return new StopRun(text, true); }

        public void Run()
        {
            if (cfg.Now().Count == 0) throw Error("Pick at least one modifier first.");
            OpenTab();

            StackItem s = StackItem.Parse(game.Read(orbAt, ReadMode.Sure));
            if (s == null || s.Count <= 0) { Result = "out"; throw new StopRun("No " + cfg.Orb + " in the currency tab.", true); }
            if (s.Name != cfg.Orb) throw Error("The slot of " + cfg.Orb + " holds " + s.Name + ". Check the slot in Settings.");
            left = first = s.Count;
            log(cfg.Orb + ": " + left + " in the currency tab");

            Before = Item = ReadItem();
            log(Item.Summary());
            foreach (JewelRoll r in Item.Mods.Where(r => r.Mod == null)) log("Not in the modifier list: " + r.Text);
            CheckItem();
            CheckLevels();
            if (FindHit(Item)) { Result = "ready"; throw new StopRun("The item already has " + Hit.Text + ". Nothing was used.", false); }

            try
            {
                game.Click(orbAt, ClickKind.Right);
                game.HoldShift(true); // keeps the orb on the cursor after every click
                int same = 0;
                while (true)
                {
                    if (cfg.Limit > 0 && Spent >= cfg.Limit) { Result = "limit"; break; }
                    if (left <= 0) { Result = "out"; break; } // a click without an orb would pick the item up
                    if (OnRoll != null) OnRoll(Spent);
                    if (Roll()) same = 0;
                    else if (++same >= MostSame) throw Error(same + " clicks in a row changed nothing. The item is still in its slot. Check that the orb can be used on it, then continue.");
                    if (same == 0 && FindHit(Item) && StillThere()) { Result = "hit"; break; }
                }
            }
            finally { game.HoldShift(false); }
            CountAgain();
            log(Spent + " x " + cfg.Orb + " used, " + left + " left." + (SameRolls > 0 ? " " + SameRolls + " of them gave exactly the same item." : ""));
            if (Result == "limit") throw new StopRun("Stopped after " + Spent + " orbs, as you set.", false);
            if (Result == "out") throw new StopRun("Out of currency: " + cfg.Orb + ".", true);
        }

        // Only looks at the item in the middle slot: the mouse moves there and the text is copied. It never clicks, not even on
        // the tab: a click that the game handles late would pick the item up. cfg.Kind does not matter.
        public JewelItem ReadOnly()
        {
            return Item = ReadItem("Nothing to read in the middle slot. Open the currency tab in the game and put your item there.");
        }

        void OpenTab()
        {
            if (tab.Folder.Set) { game.Click(tab.Folder.P, ClickKind.Left); game.Pause(tabWait); }
            game.Click(tab.Tab.P, ClickKind.Left);
            game.Pause(tabWait);
        }

        JewelItem ReadItem(string empty = "The middle slot of the currency tab is empty. Put your item there.")
        {
            // right after the cursor moves, the game can still answer with the orb
            for (int i = 0; i < 3; i++)
            {
                string text = game.Read(itemAt, ReadMode.Sure);
                if (text == null) throw Error(empty);
                JewelItem it = JewelItem.Parse(text, mods, cfg.Kind);
                StackItem s = it.Kind.Length == 0 ? StackItem.Parse(text) : null;
                if (s != null && s.Name == cfg.Orb) { game.Pause(80); continue; }
                return it;
            }
            throw Error("Could not read the item in the middle slot.");
        }

        void CheckItem()
        {
            string what = mods.Kind(cfg.Kind).Phrase();
            if (Item.Kind != cfg.Kind)
            {
                GearKind real = mods.Kind(Item.Kind);
                throw Error("The item in the middle slot is not " + what + ". It is " + (real == null ? "from the class " + Item.ItemClass : Item.Base + ", " + real.Phrase()) + ".");
            }
            if (Item.Unidentified) throw Error("The item is not identified yet.");
            if (Item.Corrupted || Item.Mirrored) throw Error("The item is " + (Item.Corrupted ? "corrupted" : "mirrored") + ", so it can't be changed.");
            if (Item.Rarity != "Rare") throw Error("The item is " + Item.Rarity.ToLowerInvariant() + ". Chaos Orbs only work on rare items.");
            if (mods.Base(Item.Base) == null) log("Not in the list of bases: " + Item.Base + ". It is taken as " + what + ".");
            if (Item.Mods.Count == 0) throw Error("The copied text shows no prefixes or suffixes. In Settings > Keys and speed, choose the copy keys that show the modifier details.");
        }

        // A modifier that the item level does not allow would never come.
        void CheckLevels()
        {
            if (Item.Level <= 0) return;
            int lowest = GearOdds.LowestLevel(cfg.Orb);
            if (Item.Level < lowest) throw Error("A " + cfg.Orb + " needs an item of level " + lowest + " or higher, this one has " + Item.Level + ". Nothing was used.");
            int possible = 0;
            foreach (JewelWanted w in cfg.Now())
            {
                JewelMod m = mods.Get(cfg.Kind, w.Mod);
                if (m == null) continue;
                int need = m.Tiers[w.Lowest(m) - 1].Level;
                if (need <= Item.Level) possible++;
                else log("Can't come on this item: " + w.Title(m) + ". It needs item level " + need + ", this one has " + Item.Level + ".");
            }
            if (possible == 0) throw Error("This item is level " + Item.Level + ", too low for every modifier you picked. Nothing was used.");
        }

        bool FindHit(JewelItem it)
        {
            foreach (JewelRoll r in it.Mods)
            {
                JewelWanted w = cfg.Now().FirstOrDefault(x => x.Fits(r));
                if (w == null) continue;
                Hit = r; HitWanted = w;
                return true;
            }
            Hit = null; HitWanted = null;
            return false;
        }

        // Looks a second time before the run ends.
        bool StillThere()
        {
            game.Pause(150);
            string text = game.Read(itemAt, ReadMode.Sure);
            if (text == null) return true;
            if (text != Item.Text) Item = JewelItem.Parse(text, mods, cfg.Kind);
            return FindHit(Item);
        }

        // One click, then nothing else until its result is known. False = nothing changed.
        bool Roll()
        {
            game.Click(itemAt, ClickKind.Left);
            long start = game.NowMs;
            do
            {
                if (Look()) { Used(1); Say(""); return true; }
                game.Pause(10);
            } while (game.NowMs - start < cfg.StallMs);

            // Nothing to see. The number of orbs tells if the click was lost or gave the same modifier and value again.
            StackItem s = StackItem.Parse(game.Read(orbAt, ReadMode.Sure));
            int used = s != null && s.Name == cfg.Orb ? left - s.Count : left == 1 && s == null ? 1 : 0;
            // the game may just have been slow
            if (Look()) { Used(Math.Max(1, used)); Say(" (slow answer)"); return true; }
            if (used > 0) { Used(used); SameRolls++; log(Spent + ": exactly the same item again"); }
            else log("A click did nothing, trying again.");
            return false;
        }

        void Used(int n) { Spent += n; left -= n; }

        void Say(string more) { log(Spent + ": " + string.Join("; ", Item.Mods.Select(m => m.ToString()).ToArray()) + more); }

        // Reads the item. True when it is different now.
        bool Look()
        {
            string text = game.Read(itemAt, ReadMode.Sure);
            if (text == null) throw Error("Could not read the item after a click. Check your cursor: it may hold the item or the orb.");
            if (text == Item.Text) return false;
            JewelItem now = JewelItem.Parse(text, mods, cfg.Kind);
            if (now.Kind.Length == 0)
            {
                StackItem s = StackItem.Parse(text);
                if (s != null && s.Name == cfg.Orb) return false; // still the answer for the orb slot
            }
            if (now.Kind != Item.Kind || now.Base != Item.Base || now.Rarity != "Rare" || now.Corrupted) throw Error("The middle slot shows another item than before: " + now.Summary());
            Item = now;
            return true;
        }

        // The stack knows best how many orbs were used.
        void CountAgain()
        {
            game.Pause(100);
            StackItem s = StackItem.Parse(game.Read(orbAt, ReadMode.Sure));
            if (s == null || s.Name != cfg.Orb || Math.Abs(s.Count - left) > 5) return;
            Spent = first - s.Count; left = s.Count;
        }
    }

    // ---------------- the log ----------------

    // One item, from the first orb to the last one.
    public class JewelRecord
    {
        public string Start { get; set; }      // 2026-12-29T18:05:00
        public string Kind { get; set; }
        public string Base { get; set; }
        public int Level { get; set; }
        public string Orb { get; set; }
        public int Spent { get; set; }         // orbs, which is also the number of rolls
        public double SpentDivine { get; set; }
        public double PerDivine { get; set; }  // rate of the last run, 0 = unknown
        public string League { get; set; }
        public int Seconds { get; set; }
        public string Result { get; set; }     // as in JewelRunner
        public string End { get; set; }        // the message, when it was not a hit
        public string Hit { get; set; }
        public List<string> Wanted { get; set; }
        public List<string> Mods { get; set; } // how the item ended, "P T1 +159 to maximum Life"
        public string Key { get; set; }
        public string Status { get; set; }     // Missing, Unsold, Sold or Kept: typed in after the run, like the two prices
        public double Cost { get; set; }       // of the item before the run, in Divine Orbs
        public double Worth { get; set; }      // sold for, or asked for
        public int OddsSpent { get; set; }     // orbs whose odds were known
        public double OddsHits { get; set; }   // hits these orbs should bring on average
        public string OddsFrom { get; set; }   // "published" or "estimated"
        public string Note { get; set; }

        public JewelRecord() { Kind = ""; Base = ""; Orb = ""; League = ""; Result = ""; End = ""; Hit = ""; Key = ""; Note = ""; OddsFrom = ""; Wanted = new List<string>(); Mods = new List<string>(); }

        public bool IsHit() { return Result == "hit"; }
        public const string Missing = "", Unsold = "unsold", Sold = "sold", Kept = "kept";

        // Entries from before version 1.7 have no status. A price in them was only a guess.
        public string Now() { return Status ?? (Worth > 0 ? Unsold : Missing); }
        public static string NameOf(string status) { return status == Sold ? "Sold" : status == Unsold ? "Not sold yet" : status == Kept ? "Kept" : "Input missing"; }
        public double Income() { return Now() == Kept ? 0 : Worth; }
        public double Profit() { return Income() - Cost - SpentDivine; } // for Unsold: if it sells for that
        public bool Done() { return Now() == Sold || Now() == Kept; }
        public double Expected() { return OddsHits > 0 ? OddsSpent / OddsHits : 0; } // orbs for one hit
        public bool NoRate() { return Spent > 0 && SpentDivine <= 0; }
        public DateTime Time() { DateTime t; return DateTime.TryParse(Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
    }

    public class JewelTotals
    {
        public int Items, Hits, Spent, Done, Unsold, Missing, Moved, NoRate, OddsSpent;
        public double SpentDivine, Cost, Worth, Asked, Profit, OddsHits;
        public double PerItem { get { return Done == 0 ? 0 : Profit / Done; } }
        public double Expected { get { return OddsHits > 0 ? OddsSpent / OddsHits : 0; } } // orbs for one hit

        // Profit only counts what is finished: sold, or kept. Items that went on in the crafting log have their prices there.
        public static JewelTotals Of(IEnumerable<JewelRecord> l, Func<JewelRecord, bool> moved = null)
        {
            var t = new JewelTotals();
            foreach (JewelRecord r in l)
            {
                t.Items++; t.Spent += r.Spent; t.SpentDivine += r.SpentDivine; t.OddsSpent += r.OddsSpent; t.OddsHits += r.OddsHits; t.Cost += r.Cost;
                if (r.IsHit()) t.Hits++;
                if (r.NoRate()) t.NoRate++;
                if (moved != null && moved(r)) t.Moved++;
                else if (r.Now() == JewelRecord.Missing) t.Missing++;
                else if (r.Now() == JewelRecord.Unsold) { t.Unsold++; t.Asked += r.Worth; }
                else { t.Done++; t.Worth += r.Income(); t.Profit += r.Profit(); }
            }
            return t;
        }
    }

    public static class JewelLog
    {
        // Adds a run. Going on with the item that was rolled last continues its entry.
        public static JewelRecord Add(List<JewelRecord> log, JewelRunner x, JewelConfig cfg, JewelMods mods, DateTime start, int seconds, string end, GearOdds odds = null)
        {
            if (x.Item == null || x.Spent == 0) return null;
            JewelRecord r = log.Count > 0 ? log[log.Count - 1] : null;
            if (r == null || r.Kind != x.Item.Kind || r.Orb != cfg.Orb || r.Key != x.Before.Key())
                log.Add(r = new JewelRecord { Status = JewelRecord.Missing, Start = start.ToString("yyyy-MM-ddTHH:mm:ss"), Kind = x.Item.Kind, Base = x.Item.Base, Level = x.Item.Level, Orb = cfg.Orb });
            r.Spent += x.Spent;
            if (odds != null && odds.Known) { r.OddsSpent += x.Spent; r.OddsHits += x.Spent * odds.Chance; r.OddsFrom = odds.Estimated || odds.Rough ? "estimated" : "published"; }
            r.Seconds += seconds;
            r.PerDivine = cfg.Rate();
            r.League = cfg.League;
            if (r.PerDivine > 0) r.SpentDivine += x.Spent / r.PerDivine;
            r.Result = x.Result;
            bool hit = x.Result == "hit";
            r.End = hit ? "" : end ?? "";
            r.Hit = hit ? x.Hit.ToString() : "";
            r.Wanted = cfg.Now().Select(w => new { w, m = mods.Get(cfg.Kind, w.Mod) }).Where(y => y.m != null).Select(y => y.w.Title(y.m)).ToList();
            r.Mods = x.Item.Mods.Select(m => (m.IsPrefix ? "P " : "S ") + m).ToList();
            r.Key = x.Item.Key();
            return r;
        }
    }
}
