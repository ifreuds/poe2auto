// Price check: turns a copied item into a search on the trade site. The app never asks the site itself:
// it only makes a link, and the player's browser opens it. The window is in HubPrice.cs.
//
// "Exact" looks for the same modifier, "similar" for any element or damage type of the same tier
// (or the same number, where all of them have the same ranges, like resistances).
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    // What the trade site calls a line of an item.
    public class TradeStat
    {
        public List<string> Ids = new List<string>();
        public string Kinds = ""; // e explicit, f fractured, d desecrated, c crafted, s sanctum (relics), n enchant
        public bool Minus;        // the site has it as the opposite, "reduced" as a negative "increased"

        static readonly Dictionary<char, string> Names = new Dictionary<char, string> { { 'e', "explicit" }, { 'f', "fractured" }, { 'd', "desecrated" }, { 'c', "crafted" }, { 's', "sanctum" }, { 'n', "enchant" } };

        public bool Choice { get { return Ids.Any(i => i.Contains("|")); } } // the site has one filter for each name, like the passive skill of a jewel

        // One filter for each id and kind that is asked for. min 0 = any roll.
        public IEnumerable<object> Filters(string kinds, double min, bool same = false)
        {
            foreach (char k in kinds.Where(c => Kinds.IndexOf(c) >= 0))
                foreach (string id in Ids)
                {
                    string name = Names[k] + ".stat_" + id;
                    yield return min <= 0 ? TradeSite.Obj("id", name) : TradeSite.Obj("id", name, "value", same ? TradeSite.Obj("min", min, "max", min) : Minus ? TradeSite.Obj("max", -min) : TradeSite.Obj("min", min));
                }
        }
    }

    // trade-stats.json, made by tools/make-trade-stats.py.
    public class TradeStats
    {
        readonly Dictionary<string, string> all;
        readonly List<KeyValuePair<Regex, string>> named = new List<KeyValuePair<Regex, string>>(); // "allocates @": any passive skill
        public TradeStats(Dictionary<string, string> all)
        {
            this.all = all;
            foreach (var p in all.Where(p => p.Key.Contains("@"))) named.Add(new KeyValuePair<Regex, string>(new Regex("^" + Regex.Escape(p.Key).Replace("@", "(.+)") + "$"), p.Value));
        }
        public int Count { get { return all.Count; } }

        // line: from an item, "+45(41-45)% to Fire Resistance", or from a list, "+#% to Fire Resistance"
        // itemClass: "Boots". Armour and weapons have "local" modifiers with the same text and another id.
        public TradeStat Find(string line, string itemClass = "")
        {
            string v, text = CraftParser.Normalize(line);
            if (!all.TryGetValue(itemClass.ToLowerInvariant() + ": " + text, out v) && !all.TryGetValue(text, out v) && (v = Passive(text)) == null) return null;
            string[] p = v.Split(' ');
            string kinds = p[p.Length - 1];
            return new TradeStat { Ids = p.Take(p.Length - 1).ToList(), Kinds = kinds.TrimEnd('-'), Minus = kinds.EndsWith("-") };
        }

        // "allocates ruin": the id of the line and the number of the passive skill, "2954116742|8483 en"
        string Passive(string text)
        {
            foreach (var n in named)
            {
                Match m = n.Key.Match(text);
                string ids;
                if (!m.Success || !all.TryGetValue("passive: " + m.Groups[1].Value, out ids)) continue;
                string[] line = n.Value.Split(' ');
                return string.Join(" ", ids.Trim().Split(' ').Select(i => line[0] + "|" + i).ToArray()) + " " + line[1];
            }
            return null;
        }
    }

    // A modifier picked in the mod book: a normal one from this tier on (0 = any roll), or one of the other ways, which has a single tier.
    public class PickedMod
    {
        public JewelMod Mod;
        public LibraryMod Extra;
        public int Tier;
        public bool IsPrefix() { return Mod != null ? Mod.IsPrefix() : Extra.Affix == "prefix"; }
        public string Text() { return Mod != null ? Mod.Text : Extra.Text; }
        public string Id() { return Mod != null ? Mod.Id() : "extra " + Extra.Affix + ": " + Extra.Text; }
    }

    public class PriceLine
    {
        public string Text;
        public TradeStat Stat;
        public bool Same;                // another number is another item, like the one of a timeless jewel
        public double Plain, Lifted;     // the roll without and with the quality of a catalyst; Value is one of them
        public double Floor, Value, Min; // the lowest roll of the tier, the roll of the item, what the search asks for
    }

    // One modifier of the item, and how to look for it.
    public class PriceRow
    {
        public JewelRoll Roll;
        public bool On, Similar;
        public bool OnlyFractured;       // the listing must have it fractured too
        public bool ByTier;              // similar ones have other numbers, so the search goes by tier
        public int Tier;                 // for ByTier: this tier or better
        public int OwnTier;              // 0 = its tiers are not known
        public int Way = PriceSearch.ThisTier; // the quick choice for the lowest roll, or Typed
        public List<PriceLine> Lines = new List<PriceLine>();
        public List<JewelMod> Family = new List<JewelMod>(); // this modifier and the ones like it; empty = nothing is like it
        public string Group = "", Word = "";                 // "suffix: +#% to @ resistance", "Fire"

        public string Note = "";         // of a unique: "Rolls 50 to 100"
        public bool Enchant;             // the site has it as an enchantment

        public bool HasNumber { get { return Lines.Any(l => l.Value > 0); } }
        public bool CanFracture { get { return Roll.Kind.Contains("fractured") && Lines.All(l => l.Stat.Kinds.IndexOf('f') >= 0); } }
        public bool Chaos;               // chaos resistance: its family are the elements, and by itself is the normal choice
        public string Any { get { return Chaos ? "Or elemental" : Family.Any(m => Regex.IsMatch(m.Text, "Physical|Chaos")) ? "Any damage type" : "Any element"; } }

        public bool HasFloor { get { return !CanTier && Lines.Any(l => l.Floor > 0 && l.Floor < l.Value); } } // its tier is known only from the item
        public bool CanTier { get { return Roll.Mod != null && OwnTier > 0; } }
        public int Lower { get { return CanTier ? Math.Min(OwnTier + 1, Roll.Mod.Tiers.Count) : 0; } }
        public int Resist { get { return Lines.Count == 1 ? PriceSearch.Worth(Lines[0].Text) : 0; } } // how often it counts for the total

        // One of the quick choices for this modifier.
        public void Set(int way)
        {
            Way = way;
            Tier = !CanTier ? 0 : way == PriceSearch.AnyRoll ? Roll.Mod.Tiers.Count : way == PriceSearch.OneLower ? Lower : OwnTier;
            foreach (PriceLine l in Lines) l.Min = way == PriceSearch.AnyRoll ? 0 : way == PriceSearch.ThisRoll ? l.Value : way == PriceSearch.OneLower && CanTier ? FloorAt(l, Lower) : l.Floor;
        }

        // The lowest roll this line has in a tier, or its own roll if that is not known.
        internal double FloorAt(PriceLine l, int tier)
        {
            if (!CanTier) return l.Value;
            string f = PriceSearch.Split(PriceSearch.Lows(Roll.Mod.Tiers[tier - 1].Text)).FirstOrDefault(x => CraftParser.Normalize(x) == CraftParser.Normalize(l.Text));
            double v = f == null ? 0 : PriceSearch.Number(f);
            return v <= 0 || v > (Up > 0 ? l.Plain : l.Value) ? l.Value : Raised(f);
        }

        internal int Up;                 // what a catalyst adds, in percent; 0 = nothing, or the player left it out
        double Raised(string line) { return PriceSearch.Number(Up > 0 ? CatalystQuality.Raise(line, Up, Roll.Tenths) : line); }
        internal double Low(int tier) { return Raised(PriceSearch.Lows(Roll.Mod.Tiers[Math.Max(1, Math.Min(tier, Roll.Mod.Tiers.Count)) - 1].Text)); }

        // The rows of one cluster can be met by the same modifiers of a listing.
        internal string Cluster { get { return Group.Replace(PriceSearch.OrChaos, ""); } }

        internal bool Fractured { get { return OnlyFractured && CanFracture; } }

        // The kinds a listing may have it as. On the site a fractured or desecrated modifier is an explicit one too, so "explicit" finds
        // them all. Two kinds of one modifier must never be added up or counted: it would count twice. Nobody has confirmed it for crafted ones.
        internal string Kinds()
        {
            if (Fractured) return "f";
            if (Enchant) return "n";
            return Lines.All(l => l.Stat.Kinds.IndexOf('e') >= 0) ? "e" + (Roll.Kind.Contains("crafted") ? "c" : "") : "efdcs";
        }

        // What the search asks from another modifier of the family.
        internal double MinOf(JewelMod m) { return ByTier ? m.Text == Roll.Mod.Text ? Low(Tier) : PriceSearch.FloorOf(m, Tier) : Lines[0].Min; }

        public string Key() { return Similar ? Group : Roll.IsPrefix + ": " + string.Join(" / ", Lines.Select(l => CraftParser.Normalize(l.Text)).ToArray()); }
    }

    // All resistance of the item together, as players compare it: 1% chaos is worth 2% of an element.
    public class PriceTotal
    {
        public bool On, WithImplicit = true; // with: also from implicits and runes, the way the site adds it up
        internal double Elements, Chaos;     // what the implicits and runes of this item give
        internal PriceSearch Search;
        public int Way = PriceSearch.ThisTier;
        public List<PriceRow> From = new List<PriceRow>();
        double typed;

        // Of the implicits and runes. Chaos resistance that is asked for by itself does not count here again.
        public double Fixed { get { return Elements + (Search.ChaosAlone ? 0 : PriceSearch.ChaosWorth * Chaos); } }
        public double Min { get { return Way == PriceSearch.Typed ? typed : Of(Way); } set { typed = value; Way = PriceSearch.Typed; } }

        public double Of(int way)
        {
            if (way == PriceSearch.AnyRoll) return 0;
            return From.Sum(r => r.Resist * (way == PriceSearch.ThisRoll ? r.Lines[0].Value : r.FloorAt(r.Lines[0], way == PriceSearch.OneLower ? r.Lower : r.OwnTier)))
                + Search.Rows.Where(Search.AsElement).Sum(r => PriceSearch.ChaosWorth * (way == PriceSearch.ThisRoll ? r.Lines[0].Value : r.Low(r.Tier)))
                + (WithImplicit ? Fixed : 0);
        }
        public void Set(int way) { Way = way; }
    }

    // Armour, evasion, energy shield or damage per second, the way items are compared: at 20% quality and without runes.
    public class PriceValue
    {
        public string Id, Name;          // Id: what the site calls it
        public bool On;
        public double Min;
        public int Way = PriceSearch.ThisTier;
        public List<PriceRow> From = new List<PriceRow>(); // the modifiers it holds completely
        internal Func<int, double> At;   // with the rolls of the item, or the lowest ones of a tier
        public string Group = "equipment_filters"; // where the site has it; "pseudo" = with the modifiers
        public bool Plain;               // printed on the item as it is, so there are no tiers and no quality
        public bool Same;                // the listing must have exactly this number
        public string Note = "";         // what the window says behind the number
        public bool Exactly;             // a saved price is only for this number
        public double Step = 1;          // the search starts from a round number: 117 -> 110

        public double Of(int way)
        {
            if (Same) return At(way);
            if (Plain) return way == PriceSearch.AnyRoll ? 0 : way == PriceSearch.ThisRoll ? At(way) : Math.Max(Math.Min(1, At(way)), Math.Floor(At(way) / Step) * Step);
            return Sheet(way);
        }
        double Sheet(int way) { return way == PriceSearch.AnyRoll ? 0 : Math.Max(0, Math.Floor(At(way) * 0.995)); } // the game rounds, so the item itself must still fit
        public void Set(int way) { Way = way; Min = Of(way); }
        public string Say() { return Math.Round(At(PriceSearch.ThisRoll)).ToString("#,0", CultureInfo.InvariantCulture); }
    }

    // Works out a line like "Armour: 171" again from its parts: (base + added) x increased x quality.
    static class PriceSheet
    {
        class Part { public double Flat, More; public PriceRow Row; public PriceLine Line; public bool Rune; }

        const string Defences = "Armour|Evasion Rating|Evasion|Energy Shield";

        static double Two(string s) // "293-672" or "39-67, 2-126": the average, added up
        {
            double sum = 0;
            foreach (Match m in Regex.Matches(Regex.Replace(s, "(?<=\\d),(?=\\d{3})", ""), "([\\d.]+)-([\\d.]+)")) sum += (PriceSearch.Num(m.Groups[1].Value) + PriceSearch.Num(m.Groups[2].Value)) / 2;
            return sum;
        }

        static double Stat(JewelItem it, string name)
        {
            string s = it.Stats.FirstOrDefault(x => x.StartsWith(name + ": "));
            return s == null ? 0 : PriceSearch.Number(s.Substring(name.Length + 2).Replace(",", ""));
        }

        // Every line of the item that changes this number. more: "#% increased ...", flat: "+# to ..." or "Adds # to # ..."
        static List<Part> Parts(PriceSearch s, Func<string, bool> more, Func<string, bool> flat)
        {
            var l = new List<Part>();
            Action<string, PriceRow, PriceLine, bool> add = (text, row, line, rune) =>
            {
                Match inc = Regex.Match(text, "^([\\d.]+)% (increased|reduced) (.+)$");
                if (inc.Success) { if (more(inc.Groups[3].Value)) l.Add(new Part { More = PriceSearch.Num(inc.Groups[1].Value) * (inc.Groups[2].Value == "reduced" ? -1 : 1), Row = row, Line = line, Rune = rune }); }
                else if (flat(text)) l.Add(new Part { Flat = PriceSearch.Number(text), Row = row, Line = line, Rune = rune });
            };
            foreach (JewelRoll r in s.Item.Mods)
            {
                PriceRow row = s.Rows.FirstOrDefault(x => x.Roll == r);
                foreach (string line in PriceSearch.Split(r.Text)) add(line, row, row == null ? null : row.Lines.FirstOrDefault(x => x.Text == line), false);
            }
            var runes = s.Item.Runes.ToList();
            foreach (string line in s.Item.Fixed) add(line, null, null, runes.Remove(line));
            return l;
        }

        // The number of a part with the rolls of the item, or with the lowest ones of a tier.
        static double Now(Part p, double own, int way)
        {
            if (p.Row == null || p.Line == null || way == PriceSearch.ThisRoll || own < 0) return own;
            return p.Row.FloorAt(p.Line, way == PriceSearch.OneLower ? p.Row.Lower : p.Row.OwnTier);
        }
        static double Flat(IEnumerable<Part> l, int way) { return l.Where(p => p.Flat != 0).Sum(p => Now(p, p.Flat, way)); }
        static double More(IEnumerable<Part> l, int way) { return 1 + l.Where(p => p.More != 0).Sum(p => Now(p, p.More, way)) / 100; }

        // shown: what the game prints, with the item's own quality and runes
        static Func<int, double> Again(double shown, List<Part> parts, double quality, double best)
        {
            List<Part> own = parts.Where(p => !p.Rune).ToList();
            double start = shown / quality / More(parts, PriceSearch.ThisRoll) - Flat(parts, PriceSearch.ThisRoll);
            return way => (start + Flat(own, way)) * More(own, way) * best;
        }

        public static List<PriceValue> Of(PriceSearch s)
        {
            var values = new List<PriceValue>();
            JewelItem it = s.Item;
            double quality = 1 + Stat(it, "Quality") / 100, best = Math.Max(1.2, quality);
            Action<string, string, Func<int, double>, List<Part>> add = (id, name, at, parts) =>
            {
                List<PriceLine> lines = parts.Select(p => p.Line).ToList();
                var v = new PriceValue { Id = id, Name = name, At = at, From = parts.Where(p => p.Row != null && p.Row.Lines.All(x => lines.Contains(x))).Select(p => p.Row).Distinct().ToList() };
                v.Set(PriceSearch.ThisTier);
                values.Add(v);
            };
            foreach (string[] d in new[] { new[] { "ar", "Armour", "Armour" }, new[] { "ev", "Evasion Rating", "Evasion" }, new[] { "es", "Energy Shield", "Energy Shield" } })
            {
                double shown = Math.Max(Stat(it, d[1]), Stat(it, d[2]));
                if (shown <= 0) continue;
                string word = d[2];
                List<Part> parts = Parts(s, x => Regex.IsMatch(x, "^(" + Defences + ")((, | and )(" + Defences + "))*$") && x.Contains(word), x => Regex.IsMatch(x, "^\\+[\\d.]+ to (maximum )?" + d[1] + "$"));
                add(d[0], word, Again(shown, parts, quality, best), parts);
            }

            double speed = Stat(it, "Attacks per Second");
            if (speed > 0)
            {
                List<Part> fast = Parts(s, x => x == "Attack Speed", x => false);
                Func<int, double> rate = Again(speed, fast, 1, 1);
                Func<string, double> damage = kind => it.Stats.Where(x => Regex.IsMatch(x, "^(" + kind + ") Damage: ")).Sum(x => Two(x));
                double phys = damage("Physical"), other = damage("Fire|Cold|Lightning|Elemental");
                List<Part> hit = Parts(s, x => x == "Physical Damage", x => Regex.IsMatch(x, "^Adds [\\d.]+ to [\\d.]+ Physical Damage$")), burn = Parts(s, x => false, x => Regex.IsMatch(x, "^Adds [\\d.]+ to [\\d.]+ (Fire|Cold|Lightning) Damage$"));
                Func<int, double> physical = Again(phys, hit, quality, best), elemental = Again(other, burn, 1, 1);
                bool some = other > 0 && elemental(PriceSearch.ThisRoll) > 0.5; // not only from runes
                if (phys > 0 && some) add("dps", "Total DPS", w => (physical(w) + elemental(w)) * rate(w), hit.Concat(burn).Concat(fast).ToList());
                if (phys > 0) add("pdps", "Physical DPS", w => physical(w) * rate(w), hit.Concat(fast).ToList());
                if (some) add("edps", "Elemental DPS", w => elemental(w) * rate(w), burn.Concat(fast).ToList());
            }

            // What players compare first: the defences, or the kind of damage that matters.
            if (it.Rarity == "Rare" || it.Rarity == "Magic")
            {
                PriceValue all = values.FirstOrDefault(v => v.Id == "dps"), p = values.FirstOrDefault(v => v.Id == "pdps");
                double part = all == null || all.At(PriceSearch.ThisRoll) <= 0 ? 1 : p.At(PriceSearch.ThisRoll) / all.At(PriceSearch.ThisRoll);
                foreach (PriceValue v in values) v.On = all == null || v.Id == (part >= 0.75 ? "pdps" : part <= 0.25 ? "edps" : "dps");
            }
            return values;
        }
    }

    public class PriceSearch
    {
        public List<PriceValue> Values = new List<PriceValue>(); // armour, damage per second and so on; empty for jewellery
        public PriceValue Inside(PriceRow r) { return Values.FirstOrDefault(v => v.On && v.From.Contains(r)); } // this value already asks for the modifier

        internal const string OrChaos = " or chaos";

        // Chaos resistance that may also be an elemental one is added to the total, where it counts double.
        public bool AsElement(PriceRow r) { return r.Chaos && r.Similar && r.On && AsTotal && Total != null && Total.On; }

        public PriceTotal Total;         // null = the item has no elemental resistance
        public bool AsTotal;             // search the total instead of the single resistances

        // Fire, cold and lightning in this line: 1 for "+45% to Fire Resistance", 3 for "to all Elemental Resistances", 0 for anything else.
        public static int Elements(string line)
        {
            Match m = Regex.Match(CraftParser.Normalize(line), "^\\+#% to (all elemental|(?:fire|cold|lightning|chaos)(?: and (?:fire|cold|lightning|chaos))?) resistances?$");
            return !m.Success ? 0 : m.Groups[1].Value == "all elemental" ? 3 : Regex.Matches(m.Groups[1].Value, "fire|cold|lightning").Count;
        }

        internal const int ChaosWorth = 2;
        // How often a modifier with elemental resistance counts for the total: "to Fire and Chaos Resistances" as much as "to all Elemental Resistances".
        public static int Worth(string line) { int n = Elements(line); return n > 0 && line.ToLowerInvariant().Contains("chaos") ? n + ChaosWorth : n; }

        // Chaos resistance is asked for by itself, so it must not count for the total again.
        internal bool ChaosAlone { get { return Rows.Any(r => r.On && !AsElement(r) && r.Lines.Any(l => CraftParser.Normalize(l.Text) == PlainChaos)); } }
        const string PlainChaos = "+#% to chaos resistance";

        // A single resistance is part of the total. A fractured one can still be asked for by itself.
        public bool InTotal(PriceRow r) { return AsTotal && Total != null && r.Resist > 0 && !r.CanFracture; }
        // The total or the single ones. A fractured one starts off next to the total, because the total has it already.
        public void SetTotal(bool total)
        {
            AsTotal = total;
            foreach (PriceRow r in Rows.Where(r => r.Resist > 0 && r.CanFracture)) r.On = !(total && Total != null && Total.On);
        }
        IEnumerable<PriceRow> Asking { get { return Rows.Where(r => r.On && !InTotal(r)); } }

        public JewelItem Item;
        public GearBase Base;            // null = not in the list
        public bool SameBase;
        public List<PriceRow> Rows = new List<PriceRow>();
        public int Unknown;              // modifiers the site's list does not have

        const string Words = "\\b(Fire|Cold|Lightning|Chaos|Physical)\\b";

        // Item Class -> what the site calls it. The others are searched by their base.
        static readonly Dictionary<string, string> Categories = new Dictionary<string, string>
        {
            { "Rings", "accessory.ring" }, { "Amulets", "accessory.amulet" }, { "Belts", "accessory.belt" },
            { "Gloves", "armour.gloves" }, { "Boots", "armour.boots" }, { "Body Armours", "armour.chest" }, { "Helmets", "armour.helmet" },
            { "Bucklers", "armour.buckler" }, { "Foci", "armour.focus" }, { "Quivers", "armour.quiver" },
            { "Wands", "weapon.wand" }, { "Staves", "weapon.staff" }, { "Sceptres", "weapon.sceptre" }, { "Quarterstaves", "weapon.warstaff" },
            { "Bows", "weapon.bow" }, { "Crossbows", "weapon.crossbow" }, { "Spears", "weapon.spear" }, { "Flails", "weapon.flail" }, { "Claws", "weapon.claw" }, { "Daggers", "weapon.dagger" }, { "Talismans", "weapon.talisman" },
            { "One Hand Maces", "weapon.onemace" }, { "Two Hand Maces", "weapon.twomace" }, { "One Hand Swords", "weapon.onesword" }, { "Two Hand Swords", "weapon.twosword" }, { "One Hand Axes", "weapon.oneaxe" }, { "Two Hand Axes", "weapon.twoaxe" },
            { "Jewels", "jewel" }
        };

        // Everything else the trade site can search. Their name is always asked for, except for waystones.
        static readonly Dictionary<string, string> Others = new Dictionary<string, string>
        {
            { "Tablet", "map.tablet" }, { "Tablets", "map.tablet" }, { "Waystones", "map.waystone" }, { "Charms", "flask.charm" }, { "Relics", "sanctum.relic" }, { "Life Flasks", "" }, { "Mana Flasks", "" },
            { "Trial Coins", "" }, { "Inscribed Ultimatum", "" }, { "Expedition Logbook", "" }, { "Expedition Logbooks", "" }, { "Skill Gems", "" }, { "Support Gems", "" }, { "Meta Gems", "" }
        };
        public bool Other { get { return Others.ContainsKey(Item.ItemClass); } }
        public bool Known { get { return Category.Length > 0 || Item.Kind.Length > 0 || Other; } }
        public bool Tablet { get { return Item.ItemClass.StartsWith("Tablet"); } }
        public bool Waystone { get { return Item.ItemClass == "Waystones"; } }
        public bool Unidentified { get { return Item.Unidentified || Unique && Item.Name.Length == 0; } } // a unique without its own name is not identified
        public bool OnlyUnidentified;    // only listings that are not identified either
        public bool SameCorrupted;       // waystones: only corrupted ones, or only the others, like this one
        bool named;                      // Item.Base was found in the name of a magic item

        // "" = a magic item whose base is not known
        public string BaseName { get { return Base != null ? Base.Name : named || Unidentified || Item.Rarity != "Magic" ? Item.Base : ""; } }

        public string Category { get { string c; return Categories.TryGetValue(Item.ItemClass, out c) || Others.TryGetValue(Item.ItemClass, out c) || fromBook && BookOnly.TryGetValue(Item.ItemClass, out c) ? c : ""; } }
        public bool Unique { get { return Item.Rarity == "Unique"; } }
        bool Shield { get { return Regex.IsMatch(Item.ItemClass, "Shields$|^Targes$"); } }
        public bool CanCorrupt { get { return Waystone || !Other && !Unidentified; } }
        public bool AnyBase { get { return Categories.ContainsKey(Item.ItemClass) && !Unique; } }

        // ---------------- from the item ----------------

        // From modifiers picked in the mod book. similar: any element or damage type of the same tier. b: null = any base, level: 0 = any.
        public static PriceSearch Of(GearKind k, IEnumerable<PickedMod> picks, bool similar, GearBase b, int level, JewelMods mods, TradeStats stats)
        {
            var s = new PriceSearch { fromBook = true, Item = new JewelItem { ItemClass = k.Class, Kind = k.Id, Rarity = "Rare", Base = b == null ? "" : b.Name, Level = level }, Base = b, SameBase = b != null }.With(stats);
            foreach (PickedMod p in picks)
            {
                int tier = p.Mod == null ? 0 : p.Tier == 0 ? p.Mod.Tiers.Count : p.Tier;
                PriceRow row = Row(new JewelRoll { Mod = p.Mod, IsPrefix = p.IsPrefix(), Tier = tier, Text = Lows(p.Mod == null ? p.Extra.Text : p.Mod.Tiers[tier - 1].Text) }, k.Id, k.Class, mods, stats);
                if (row == null) { s.Unknown++; continue; }
                row.On = true; row.Similar = similar && !row.Chaos && row.Family.Count > 1;
                if (p.Mod != null && p.Tier == 0) row.Set(AnyRoll);
                s.Rows.Add(row);
            }
            Action<string, string, string, int> add = (group, id, name, min) => { var v = new PriceValue { Group = group, Id = id, Name = name, At = way => min, Plain = true, On = true }; v.Set(ThisTier); s.Values.Add(v); };
            if (level > 0) add("type_filters", "ilvl", "Item level", level);
            // the site has no filter for the attributes of armour, but only armour of that kind has the defence
            if (b == null && k.Group == "Armour")
                foreach (string part in k.Variant.Split(' '))
                    if (part == "Str") add("equipment_filters", "ar", "Armour", 1); else if (part == "Dex") add("equipment_filters", "ev", "Evasion", 1); else if (part == "Int") add("equipment_filters", "es", "Energy shield", 1);
            return s;
        }

        bool fromBook;
        // What the site calls the other types. From the open source tool Exiled Exchange 2, not confirmed on the site, so only the mod book uses them.
        static readonly Dictionary<string, string> BookOnly = new Dictionary<string, string> { { "Tower Shields", "armour.towershield" }, { "Targes", "armour.targe" }, { "Crest Shields", "armour.crestshield" }, { "Traps", "weapon.trap" } };

        // Does the site know this modifier of the mod book?
        public static bool CanAsk(string text, GearKind k, TradeStats stats) { return Split(Lows(text)).All(l => stats.Find(l, k.Class) != null); }

        // exact: the groups the player last searched as "exact"
        public static PriceSearch Of(string text, JewelMods mods, TradeStats stats, ICollection<string> exact, TabletMods tablets = null)
        {
            JewelItem it = JewelItem.Parse(text, mods);
            var s = new PriceSearch { Item = it };
            if (s.Unidentified) it.Base = Regex.Replace(it.Base, "^(Superior|Exceptional) ", "");
            s.Base = BaseOf(it, mods);
            // a magic item has its modifiers in its name, so its type was only a guess
            if (s.Base != null) it.Kind = s.Base.Kind;
            if (s.Base != null || it.Kind.Length == 0) it.Mods = mods.Rolls(it.Kind, it.Text);
            s.SameBase = (!s.AnyBase || s.Unidentified) && !s.Waystone;
            s.OnlyUnidentified = s.Unidentified && !s.Unique; // nobody knows its modifiers, so identified ones have other prices; a unique is known by its name
            s.SameCorrupted = s.Waystone;
            if (s.Other) s.FindName();
            List<AffixBlock> blocks = s.Other ? CraftParser.Parse(it.Text) : null;
            if (s.Unique) s.Rolled(stats);
            for (int i = 0; i < it.Mods.Count && !s.Unique; i++)
            {
                JewelRoll r = it.Mods[i];
                PriceRow row = s.Other ? Row(r, blocks[i], s, tablets, stats) : Row(r, it.Kind, it.ItemClass, mods, stats);
                if (row == null) { s.Unknown++; continue; }
                row.Similar = row.Family.Count > 1 && exact.Contains(row.Group) == row.Chaos; // the list holds what is not the normal choice
                row.On = r.Tier > 0 && r.Tier <= 3 || r.Kind.Contains("fractured") || r.Kind.Contains("crafted");
                if (s.Waystone) row.On = false; // what they are worth is in their numbers
                row.OnlyFractured = row.CanFracture;
                s.Rows.Add(row);
            }
            s.Values = s.Other ? s.Numbers() : s.Unidentified ? s.Levels() : PriceSheet.Of(s);
            s.Sockets();
            foreach (PriceRow r in s.Rows) if (s.Inside(r) != null) r.On = false; // the armour or the damage asks for it already, fractured or not
            var total = new PriceTotal { From = s.Rows.Where(r => r.Resist > 0).ToList(), Search = s };
            s.FixedResistance(total);
            if (!s.Unique && (total.From.Count > 0 || total.Elements > 0)) { total.On = total.From.Count > 0; total.Set(ThisTier); s.Total = total; }
            s.SetQuality(true);
            return s;
        }

        // A catalyst makes some modifiers stronger. The game copies them without it, but shows them with it, and so does the trade site.
        public bool WithQuality = true;
        public bool HasQuality { get { return Rows.Any(r => r.Roll.More > 0) || Total != null && !Item.Fixed.SequenceEqual(Item.FixedShown); } }
        public void SetQuality(bool with)
        {
            WithQuality = with;
            foreach (PriceRow r in Rows.Where(r => r.Roll.More > 0))
            {
                r.Up = with ? r.Roll.More : 0;
                foreach (PriceLine l in r.Lines) l.Value = with ? l.Lifted : l.Plain;
                foreach (PriceLine l in r.Lines) l.Floor = r.FloorAt(l, r.OwnTier);
                if (r.Way != Typed) r.Set(r.Way);
            }
            if (Total != null) FixedResistance(Total);
        }

        void FixedResistance(PriceTotal t)
        {
            List<string> l = WithQuality ? Item.FixedShown : Item.Fixed;
            t.Elements = l.Sum(x => Elements(x) * Number(x));
            t.Chaos = l.Where(x => CraftParser.Normalize(x) == PlainChaos || Worth(x) > Elements(x)).Sum(x => Number(x));
        }

        // How many sockets Artificer's Orbs can make. An exceptional base and a lucky corruption have one more, and that makes the price.
        int NormalSockets()
        {
            return Regex.IsMatch(Item.ItemClass, "^(Body Armours|Two Hand .*|Bows|Crossbows|Quarterstaves|Staves|Talismans)$") ? 2 : Regex.IsMatch(Item.ItemClass, "^(Rings|Amulets|Belts|Quivers|Sceptres)$") ? 0 : 1;
        }

        void Sockets()
        {
            Match m = Regex.Match(Item.Text, "^Sockets: (.+)$", RegexOptions.Multiline);
            int n = m.Success ? Regex.Matches(m.Groups[1].Value, "\\S+").Count : 0, more = n - NormalSockets();
            if (n == 0 || !Categories.ContainsKey(Item.ItemClass) && !Shield || Item.ItemClass == "Jewels") return;
            var v = new PriceValue { Id = "rune_sockets", Name = n == 1 ? "Socket" : "Sockets", At = way => n, Plain = true, Exactly = true, On = more > 0, Note = more > 0 ? ", " + more + " more than normal" : "" };
            v.Set(ThisTier);
            Values.Add(v);
        }

        // What can differ between two copies of a unique item: rolls, the passive skill of a jewel, modifiers picked at random.
        // The game's text does not say which modifiers every copy has. On a jewel all of them are asked for with any roll:
        // that leaves out no copy if they are fixed, and finds the same kind of jewel if they are not.
        void Rolled(TradeStats stats)
        {
            bool jewel = Item.ItemClass == "Jewels", body = false, counted = false;
            string head = "";
            CatalystQuality quality = CatalystQuality.Of(Item.Text);
            string[] lines = Item.Text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToArray();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("Item Level: ")) { body = true; continue; }
                if (line.StartsWith("---")) { head = ""; continue; }
                if (line.StartsWith("{")) { head = line; counted = false; continue; }
                if (!body || line.Length == 0 || Regex.IsMatch(line, "^(Corrupted|Twice Corrupted|Mirrored|Historic|Note: .*)$")) continue;
                if (Regex.IsMatch(line, "\\((implicit|rune)\\)$") || Regex.IsMatch(head, "Implicit|Rune|Socket|Augment")) continue;
                bool enchant = line.EndsWith("(enchant)") || head.Contains("Enchant");

                // one modifier can be printed on up to three lines
                string raw = "";
                TradeStat st = null;
                int used = 0;
                for (int n = 3; n > 0 && st == null; n--)
                {
                    if (i + n > lines.Length || lines.Skip(i).Take(n).Any(l => l.Length == 0 || l.StartsWith("---") || l.StartsWith("{"))) continue;
                    raw = string.Join(" ", lines.Skip(i).Take(n).Select(l => Bare(l)).ToArray());
                    st = stats.Find(raw, Item.ItemClass);
                    used = n;
                }
                List<Match> ranges = Regex.Matches(raw, "(?<=\\d)\\((-?[\\d.]+)[-\u2013\u2014](-?[\\d.]+)\\)").Cast<Match>().Where(m => m.Groups[1].Value != m.Groups[2].Value).ToList();
                if (st == null)
                {
                    if (head.Length > 0 && !enchant && !counted && (jewel || ranges.Count > 0)) { Unknown++; counted = true; }
                    continue;
                }
                i += used - 1;
                counted = true;
                bool extra = Regex.IsMatch(head, "(Prefix|Suffix) Modifier"); // added to this copy, like a desecrated one
                if (enchant && !st.Choice || !jewel && !extra && !st.Choice && ranges.Count == 0) continue;

                string text = JewelMods.Clean(raw), kind = extra ? Regex.Match(head, "Desecrated|Fractured|Crafted", RegexOptions.IgnoreCase).Value.ToLowerInvariant() : "";
                bool seed = st.Choice && Number(text) > 0;
                // a keystone is the same on every copy, except on the one unique that gets a random one
                bool picked = st.Choice && !enchant && (jewel || Item.Name == "Flesh Crucible");
                var row = new PriceRow { Roll = new JewelRoll { Text = text, Kind = kind }, On = jewel || extra || picked };
                double own = Number(text);
                bool outside = ranges.Count == 1 && !Regex.IsMatch(text, "\\d to \\d") && (own < ranges.Min(r => Math.Min(Num(r.Groups[1].Value), Num(r.Groups[2].Value))) || own > ranges.Max(r => Math.Max(Num(r.Groups[1].Value), Num(r.Groups[2].Value))));
                row.Enchant = st.Kinds.IndexOf('n') >= 0 && (enchant || jewel); // the site has the passive skills of a jewel as enchantments too
                row.Lines.Add(new PriceLine { Text = text, Stat = st, Value = Number(text), Floor = Number(text), Same = seed });
                row.Note = seed ? "Each number is another jewel" : picked ? "Differs from copy to copy" : ranges.Count > 0 ? "Rolls " + string.Join(", ", ranges.Select(m => m.Groups[1].Value + " to " + m.Groups[2].Value).ToArray()) + (outside && Item.Corrupted ? ", changed by corruption" : "") : extra ? "Added to this one" : "Unique modifier";
                if (kind.Length > 0) row.Note += ", " + kind;
                string shown = quality.Show(raw, head, new string[0], false);
                if (shown != text)
                {
                    row.Roll.Shown = shown; row.Roll.More = quality.For(head, new string[0]);
                    row.Lines[0].Plain = Number(text); row.Lines[0].Lifted = Number(shown);
                }
                row.Set(AnyRoll);
                Rows.Add(row);
            }
            // the only thing that differs is a roll, so that one makes the price
            List<PriceRow> rolls = Rows.Where(r => r.Note.StartsWith("Rolls ")).ToList();
            if (jewel && rolls.Count == 1 && Rows.Count == 1) rolls[0].Set(ThisRoll);
        }

        // "Ancestral Bond()": the game prints an empty range behind a name
        static string Bare(string line) { return CraftParser.FixedRe.Replace(Regex.Replace(line, "\\s*\\((enchant|desecrated|fractured|crafted|augmented)\\)$", ""), "").Replace("()", ""); }

        // "Breeding Abyss Tablet of Shrines" -> "Abyss Tablet"
        void FindName()
        {
            Match m = Regex.Match(Item.Base, Tablet ? "\\b(" + string.Join("|", TabletMods.Types) + ") Tablet\\b" : "\\b(\\w+ (Life|Mana) Flask|Anemic Flask|\\w+ Charm|\\w+ Relic)\\b");
            if (Unique || !m.Success) return;
            Item.Base = m.Value; named = true;
        }

        // What an unidentified item is worth depends on its base and what it can still become.
        List<PriceValue> Levels()
        {
            var l = new List<PriceValue>();
            if (Unique) return l;
            Match tier = Regex.Match(Item.Text, "^Unidentified\\b.*?(\\d+)", RegexOptions.Multiline);
            foreach (PriceValue v in new[] { new PriceValue { Group = "type_filters", Id = "ilvl", Name = "Item level", At = way => Item.Level }, new PriceValue { Group = "misc_filters", Id = "unidentified_tier", Name = "Tier of the unidentified item", At = way => tier.Success ? Num(tier.Groups[1].Value) : 0 } })
            {
                if (v.At(ThisRoll) <= 0) continue;
                v.Plain = true; v.On = true; v.Set(ThisTier);
                l.Add(v);
            }
            return l;
        }

        // The numbers printed on tablets, waystones, gems and the like.
        List<PriceValue> Numbers()
        {
            var l = new List<PriceValue>();
            Func<string, double> read = p => { Match m = Regex.Match(Item.Text, "^" + p, RegexOptions.Multiline); return m.Success ? Num(m.Groups[1].Value) : 0; };
            Action<string, string, string, double, double, bool, bool> add = (group, id, name, value, step, same, on) =>
            {
                if (value <= 0) return;
                var v = new PriceValue { Group = group, Id = id, Name = name, At = way => value, Plain = true, Same = same, Step = step, On = on };
                v.Set(ThisTier);
                l.Add(v);
            };
            if (Unique) return l;
            if (Tablet) add("pseudo", "pseudo.pseudo_number_of_uses_remaining", "Uses left", read("(\\d+) uses? remaining"), 1, false, true);
            else if (Waystone)
            {
                add("map_filters", "map_tier", "Tier", read("Waystone \\(Tier (\\d+)\\)"), 1, true, true);
                add("map_filters", "map_bonus", "Waystone drop chance", read("Waystone Drop Chance: \\+?(\\d+)%"), 10, false, true);
                add("map_filters", "map_packsize", "Pack size", read("Pack Size: \\+?(\\d+)%"), 5, false, false);
                add("map_filters", "map_iir", "Item rarity", read("Item Rarity: \\+?(\\d+)%"), 5, false, false);
                // the site still has the names from before the game renamed them
                add("map_filters", "map_magic_monsters", "Monster effectiveness", read("Monster Effectiveness: \\+?(\\d+)%"), 5, false, false);
                add("map_filters", "map_rare_monsters", "Monster rarity", read("Monster Rarity: \\+?(\\d+)%"), 5, false, false);
            }
            else if (Item.ItemClass.EndsWith("Gems"))
            {
                add("misc_filters", "gem_level", "Level", read("Level: (\\d+)"), 1, false, true);
                add("type_filters", "quality", "Quality", read("Quality: \\+?(\\d+)%"), 1, false, true);
            }
            else add("misc_filters", "area_level", "Area level", read("Area Level: (\\d+)"), 1, false, true);
            return l;
        }

        // A modifier of something that is not gear. The app has no list of their tiers, so the lowest roll comes from the text.
        static PriceRow Row(JewelRoll r, AffixBlock b, PriceSearch s, TabletMods tablets, TradeStats stats)
        {
            var row = new PriceRow { Roll = r };
            TabletMod t = s.Tablet && tablets != null ? tablets.Find(s.Item.Base.Replace(" Tablet", ""), b) : null;
            if (t != null && t.Trade != null && t.Trade.Count > 0)
            {
                double value = t.HasRange ? Math.Max(t.Lowest, Number(r.Text)) : 0; // a roll of 1 can be written as a word
                row.Lines.Add(new PriceLine { Text = r.Text, Value = value, Floor = t.HasRange ? t.Lowest : 0, Stat = new TradeStat { Ids = t.Trade.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList(), Kinds = "e", Minus = t.Lower } });
            }
            else foreach (string raw in b.Lines)
            {
                TradeStat st = stats.Find(raw, s.Item.ItemClass);
                if (st == null) continue; // the second line of a waystone modifier only repeats the numbers at the top
                string text = JewelMods.Clean(raw);
                Match range = Regex.Match(raw, "\\((-?[\\d.]+)[-\u2013\u2014](-?[\\d.]+)\\)");
                double value = Number(text), low = range.Success ? Math.Min(Num(range.Groups[1].Value), Num(range.Groups[2].Value)) : value;
                row.Lines.Add(new PriceLine { Text = text, Stat = st, Value = value, Floor = low > 0 && low < value ? low : value });
            }
            if (row.Lines.Count == 0) return null;
            row.Set(ThisTier);
            return row;
        }

        static GearBase BaseOf(JewelItem it, JewelMods mods)
        {
            return mods.Base(it.Base) ?? mods.Kinds.Where(k => k.Class == it.ItemClass).SelectMany(k => mods.Bases(k.Id)).Where(b => (" " + it.Base + " ").Contains(" " + b.Name + " ")).OrderByDescending(b => b.Name.Length).FirstOrDefault();
        }

        static PriceRow Row(JewelRoll r, string kind, string itemClass, JewelMods mods, TradeStats stats)
        {
            if (r.Kind.StartsWith("unrevealed")) return null;
            var row = new PriceRow { Roll = r };
            string[] seen = Split(r.Seen);
            foreach (string line in Split(r.Text))
            {
                TradeStat st = stats.Find(line, itemClass);
                if (st == null) return null;
                row.Lines.Add(new PriceLine { Text = line, Stat = st, Value = Number(line), Plain = Number(line), Lifted = Number(seen[Math.Min(row.Lines.Count, seen.Length - 1)]) });
            }
            if (r.Mod != null)
            {
                row.OwnTier = r.Tier > 0 && r.Tier <= r.Mod.Tiers.Count ? r.Tier : TierFor(r.Mod, row.Lines[0].Value);
                FindFamily(row, kind, mods, stats);
            }
            foreach (PriceLine l in row.Lines) l.Floor = row.FloorAt(l, row.OwnTier);
            row.Set(ThisTier);
            return row;
        }

        // The same modifier for the other elements or damage types. Types that only differ in their stats or their element count too: any wand is searched.
        static void FindFamily(PriceRow row, string kind, JewelMods mods, TradeStats stats)
        {
            JewelMod own = row.Roll.Mod;
            Match w = Regex.Match(own.Text, Words);
            GearKind k = mods.Kind(kind);
            if (!w.Success || row.Lines.Count != 1 || k == null) return;
            bool resist = own.Text.Contains("Resistance");
            row.Chaos = resist && w.Value == "Chaos"; // worth something else, so it is only compared with the elements when the player wants that
            string like = Like(own);
            var l = new List<JewelMod> { own };
            foreach (JewelMod m in mods.For(kind).Concat(mods.Kinds.Where(x => x.Type == k.Type).SelectMany(x => mods.For(x.Id))))
                if (Like(m) == like && l.All(x => x.Text != m.Text) && !(resist && !row.Chaos && m.Text.Contains("Chaos")) && stats.Find(m.Text) != null) l.Add(m);
            if (l.Count < 2) { row.Chaos = false; return; }
            row.Family = l; row.Group = like + (row.Chaos ? OrChaos : ""); row.Word = w.Value;
            row.ByTier = l.Any(m => m.Tiers.Count != own.Tiers.Count || Enumerable.Range(1, own.Tiers.Count).Any(t => FloorOf(m, t) != FloorOf(own, t)));
        }

        static string Like(JewelMod m) { return m.Affix + ": " + Regex.Replace(m.Text, Words, "@").ToLowerInvariant(); }

        internal static string[] Split(string s) { return s.Split(new[] { " / " }, StringSplitOptions.None); }
        // The lowest rolls of a tier. "(60-56)% reduced" has the better roll first.
        internal static string Lows(string tier) { return Regex.Replace(tier, "\\((-?[\\d.]+)-(-?[\\d.]+)\\)", m => m.Groups[1].Value[0] != '-' && Num(m.Groups[2].Value) < Num(m.Groups[1].Value) ? m.Groups[2].Value : m.Groups[1].Value); }

        // The number the site compares: for "Adds 38 to 83" the middle, otherwise the first one.
        public static double Number(string line)
        {
            Match two = Regex.Match(line, "([\\d.]+) to ([\\d.]+)");
            if (two.Success) return (Num(two.Groups[1].Value) + Num(two.Groups[2].Value)) / 2;
            Match one = Regex.Match(line, "\\d+(\\.\\d+)?");
            return one.Success ? Num(one.Value) : 0;
        }

        internal static double Num(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }

        // The lowest roll of a tier. A type with fewer tiers gives its lowest one.
        public static double FloorOf(JewelMod m, int tier) { return Number(Lows(m.Tiers[Math.Max(1, Math.Min(tier, m.Tiers.Count)) - 1].Text)); }

        static int TierFor(JewelMod m, double value)
        {
            for (int t = 1; t <= m.Tiers.Count; t++) if (FloorOf(m, t) <= value) return t;
            return m.Tiers.Count;
        }

        // ---------------- all rolls at once ----------------

        public const int ThisTier = 0, ThisRoll = 1, AnyRoll = 2, OneLower = 3, Typed = -1;

        public void SetAll(int way)
        {
            foreach (PriceRow r in Rows) r.Set(way);
            foreach (PriceValue v in Values.Where(v => !v.Plain)) v.Set(way);
            if (Total != null) Total.Set(way);
        }

        // ---------------- the search ----------------

        static object Count(int need, List<object> filters) { return TradeSite.Obj("type", "count", "value", TradeSite.Obj("min", need), "filters", filters.ToArray()); }

        public object Query()
        {
            var and = new List<object>();
            var groups = new List<object>();
            List<PriceRow> on = Asking.Where(r => !AsElement(r)).ToList();
            if (AsTotal && Total != null && Total.On)
            {
                groups.Add(TradeSite.Obj("type", "weight", "value", TradeSite.Obj("min", Math.Max(1, Total.Min)), "filters", Weights(!ChaosAlone).ToArray()));
            }
            foreach (PriceValue v in Values.Where(v => v.On && v.Min > 0 && v.Group == "pseudo")) and.Add(TradeSite.Obj("id", v.Id, "value", TradeSite.Obj("min", v.Min)));
            foreach (PriceRow r in on.Where(r => !r.Similar))
                foreach (PriceLine l in r.Lines)
                {
                    List<object> f = l.Stat.Filters(r.Kinds(), l.Min, l.Same).ToList();
                    if (f.Count == 1) and.Add(f[0]); else if (f.Count > 1) groups.Add(Count(1, f));
                }
            foreach (var g in on.Where(r => r.Similar).GroupBy(r => r.Cluster)) groups.AddRange(Alike(g.ToList(), on.Where(r => !r.Similar && r.Roll.Mod != null).Select(r => r.Roll.Mod.Id()).ToList()));
            var stats = new List<object>();
            if (and.Count > 0 || groups.Count == 0) stats.Add(TradeSite.Obj("type", "and", "filters", and.ToArray()));
            stats.AddRange(groups);

            var type = TradeSite.Obj();
            if (Tablet && !Unique) type["rarity"] = TradeSite.Obj("option", Item.Rarity.ToLowerInvariant()); // a magic one can still become rare, so it has its own price
            else if (!Unique && Regex.IsMatch(Item.Rarity, "Normal|Magic|Rare")) type["rarity"] = TradeSite.Obj("option", "nonunique");
            else if (Unique && Item.Name.Length == 0) type["rarity"] = TradeSite.Obj("option", "unique"); // any unique of this base
            if (OnlyUnidentified && !Unique) type["rarity"] = TradeSite.Obj("option", Item.Rarity.ToLowerInvariant());
            if (!Unique && Category.Length > 0) type["category"] = TradeSite.Obj("option", Category);
            Dictionary<string, object> q = TradeSite.Obj("status", TradeSite.Obj("option", "securable"), "stats", stats);
            var filters = TradeSite.Obj();
            foreach (PriceValue v in Values.Where(v => v.On && v.Min > 0 && v.Group == "type_filters")) type[v.Id] = TradeSite.Obj("min", v.Min);
            if (type.Count > 0) filters["type_filters"] = TradeSite.Obj("filters", type);
            foreach (var g in Values.Where(v => v.On && v.Min > 0 && v.Group != "pseudo" && v.Group != "type_filters").GroupBy(v => v.Group))
            {
                var some = TradeSite.Obj();
                foreach (PriceValue v in g) some[v.Id] = v.Same ? TradeSite.Obj("min", v.Min, "max", v.Min) : TradeSite.Obj("min", v.Min);
                filters[g.Key] = TradeSite.Obj("filters", some, "disabled", false); // the site leaves such a group off unless it is told
            }
            if (SameCorrupted || OnlyUnidentified)
            {
                if (!filters.ContainsKey("misc_filters")) filters["misc_filters"] = TradeSite.Obj("filters", TradeSite.Obj(), "disabled", false);
                var misc = (Dictionary<string, object>)((Dictionary<string, object>)filters["misc_filters"])["filters"];
                if (SameCorrupted) misc["corrupted"] = TradeSite.Obj("option", Item.Corrupted ? "true" : "false");
                if (OnlyUnidentified) misc["identified"] = TradeSite.Obj("option", "false");
            }
            if (filters.Count > 0) q["filters"] = filters;
            if (Unique && Item.Name.Length > 0) q["name"] = Item.Name;
            if (SameBase && BaseName.Length > 0) q["type"] = BaseName;
            return q;
        }

        // Min: the lowest roll that fits. Broken: the same for a fractured one, which is lower if only a fractured one is asked for.
        class Fit { public JewelMod Mod; public double Min, Broken; }
        class Need { public int Count; public List<Fit> Fits; }

        // Each row needs a modifier of its own in the listing, so one never counts for two. That is possible exactly when any
        // group of n rows finds n modifiers that fit at least one of them (Hall's theorem).
        // exact: modifiers that are asked for by themselves, they must not count as "similar" for another one.
        IEnumerable<object> Alike(List<PriceRow> rows, List<string> exact)
        {
            const double never = double.PositiveInfinity;
            bool crafted = rows.Any(r => r.Kinds().Contains("c"));
            var needs = new List<Need>();
            for (int set = 1; set < 1 << rows.Count; set++)
            {
                List<PriceRow> some = rows.Where((r, i) => (set >> i & 1) == 1).ToList();
                var n = new Need { Count = some.Count, Fits = new List<Fit>() };
                foreach (JewelMod m in some.SelectMany(r => r.Family).GroupBy(m => m.Text).Select(x => x.First()).Where(m => !exact.Contains(m.Id())))
                {
                    List<PriceRow> fit = some.Where(r => r.Family.Any(x => x.Text == m.Text)).ToList();
                    n.Fits.Add(new Fit { Mod = m, Min = fit.Where(r => !r.Fractured).Select(r => r.MinOf(m)).DefaultIfEmpty(never).Min(), Broken = fit.Min(r => r.MinOf(m)) });
                }
                needs.Add(n);
            }
            // Leave out what another one already makes sure of.
            Func<Need, Need, bool> covers = (a, b) => a.Count >= b.Count && a.Fits.All(x => b.Fits.Any(y => y.Mod.Text == x.Mod.Text && y.Min <= x.Min && y.Broken <= x.Broken));
            for (int i = needs.Count - 1; i >= 0; i--)
                if (needs.Where((n, j) => j != i).Any(n => covers(n, needs[i]))) needs.RemoveAt(i);
            return needs.OrderBy(n => n.Count).Select(n => Count(n.Count, n.Fits.SelectMany(f => Filters(f, n.Count, crafted)).ToList())).ToList();
        }

        // One filter for a modifier, or two that never fit the same roll, because a fractured modifier is an explicit one too.
        IEnumerable<object> Filters(Fit f, int count, bool crafted)
        {
            TradeStat st = Stat(f.Mod);
            var l = new List<object>();
            bool whole = !double.IsInfinity(f.Min);
            if (whole) l.AddRange(st.Filters(st.Kinds.IndexOf('e') < 0 ? "fdcs" : crafted && count == 1 ? "ec" : "e", f.Min));
            if (f.Broken < f.Min)
                foreach (Dictionary<string, object> x in st.Filters("f", f.Broken))
                {
                    if (whole)
                    {
                        Dictionary<string, object> range = f.Broken > 0 ? TradeSite.Obj("min", f.Broken) : TradeSite.Obj();
                        range["max"] = Math.Round(f.Min - 0.01, 2);
                        x["value"] = range;
                    }
                    l.Add(x);
                }
            return l;
        }

        // What adds up to the total. Only "explicit" ones: that finds fractured and desecrated modifiers too, and each of them once.
        // With the implicit, the site's own totals do it: the elements once and chaos twice, so "Fire and Chaos" counts three times.
        // chaos: also count the modifiers with nothing but chaos resistance
        IEnumerable<object> Weights(bool chaos)
        {
            if (Total.WithImplicit)
            {
                yield return TradeSite.Obj("id", "pseudo.pseudo_total_elemental_resistance", "value", TradeSite.Obj("weight", 1));
                if (chaos) { yield return TradeSite.Obj("id", "pseudo.pseudo_total_chaos_resistance", "value", TradeSite.Obj("weight", ChaosWorth)); yield break; }
            }
            foreach (string what in new[] { "Fire Resistance", "Cold Resistance", "Lightning Resistance", "all Elemental Resistances", "Fire and Chaos Resistances", "Cold and Chaos Resistances", "Lightning and Chaos Resistances", "Chaos Resistance" })
            {
                string line = "+#% to " + what;
                TradeStat st = list.Find(line);
                int weight = what == "Chaos Resistance" ? chaos ? ChaosWorth : 0 : Worth(line) - (Total.WithImplicit ? Elements(line) : 0);
                if (st == null || weight <= 0) continue;
                foreach (Dictionary<string, object> f in st.Filters("e", 0)) { f["value"] = TradeSite.Obj("weight", weight); yield return f; }
            }
        }

        TradeStats list;
        TradeStat Stat(JewelMod m) { return list.Find(m.Text, Item.ItemClass); }
        public PriceSearch With(TradeStats stats) { list = stats; return this; }

        // Two items with the same key were searched for the same things, whatever the rolls.
        public string Key() { return (Unique ? Item.Name.Length > 0 ? Item.Name : "any unique " + BaseName : Item.ItemClass + (Other && SameBase ? ", " + BaseName : "") + (Tablet ? ", " + Item.Rarity : "") + (SameCorrupted ? Item.Corrupted ? ", corrupted" : ", not corrupted" : "") + (OnlyUnidentified ? ", " + Item.Rarity + (SameBase ? " " + BaseName : "") : "")) + (OnlyUnidentified ? ", unidentified" : "") + " | " + string.Join(" | ", Asking.Select(r => r.Key()).Concat(AsTotal && Total != null && Total.On ? new[] { "total resistance" + (Total.WithImplicit ? "" : ", explicit") } : new string[0]).Concat(Values.Where(v => v.On).Select(v => v.Same || v.Exactly ? v.Name + " " + v.Min.ToString("0.##", CultureInfo.InvariantCulture) : v.Name)).OrderBy(k => k, StringComparer.Ordinal).ToArray()); }

        public List<string> Asked()
        {
            var total = AsTotal && Total != null && Total.On ? new[] { Total.Min.ToString("0.##", CultureInfo.InvariantCulture) + "%+ total resistance" + (Total.WithImplicit ? "" : " without implicits") } : new string[0];
            return (OnlyUnidentified ? new[] { "unidentified" } : new string[0]).Concat(Values.Where(v => v.On).Select(v => v.Same ? v.Name + " " + v.Say() : (v.Min > 0 ? v.Min.ToString("0.##", CultureInfo.InvariantCulture) + "+ " : "any ") + v.Name)).Concat(total).Concat(Asking.Select(r => (r.Similar ? (r.ByTier ? "T" + r.Tier + "+ " : r.Lines[0].Min > 0 ? r.Lines[0].Min.ToString("0.##", CultureInfo.InvariantCulture) + "+ " : "") + Regex.Replace(r.Roll.Mod.Text, Words, r.Chaos ? "chaos or elemental" : r.Any == "Any element" ? "any-element" : "any-type").Replace("+#% to ", "").Replace("Adds # to # ", "added ") : WithQuality ? r.Roll.Seen : r.Roll.Text) + (r.OnlyFractured && r.CanFracture ? " (fractured)" : ""))).ToList();
        }
    }

    // A price the player found, price-notes.json.
    public class PriceNote
    {
        public string Time { get; set; }
        public string League { get; set; }
        public string Key { get; set; }   // PriceSearch.Key()
        public string Item { get; set; }
        public List<string> Asked { get; set; }
        public double Price { get; set; }
        public string Coin { get; set; }

        public PriceNote() { Time = ""; League = ""; Key = ""; Item = ""; Coin = ""; Asked = new List<string>(); }

        public string Say() { return Price.ToString("0.##", CultureInfo.InvariantCulture) + " " + Coin; }
        public string Day() { DateTime d; return DateTime.TryParse(Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("d MMM", CultureInfo.InvariantCulture) : ""; }
    }
}
