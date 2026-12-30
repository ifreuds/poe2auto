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
        public string Kinds = ""; // e explicit, f fractured, d desecrated, c crafted
        public bool Minus;        // the site has it as the opposite, "reduced" as a negative "increased"

        static readonly Dictionary<char, string> Names = new Dictionary<char, string> { { 'e', "explicit" }, { 'f', "fractured" }, { 'd', "desecrated" }, { 'c', "crafted" } };

        // One filter for each id and kind that is asked for. min 0 = any roll.
        public IEnumerable<object> Filters(string kinds, double min)
        {
            foreach (char k in kinds.Where(c => Kinds.IndexOf(c) >= 0))
                foreach (string id in Ids)
                {
                    string name = Names[k] + ".stat_" + id;
                    yield return min <= 0 ? TradeSite.Obj("id", name) : TradeSite.Obj("id", name, "value", Minus ? TradeSite.Obj("max", -min) : TradeSite.Obj("min", min));
                }
        }
    }

    // trade-stats.json, made by tools/make-trade-stats.py.
    public class TradeStats
    {
        readonly Dictionary<string, string> all;
        public TradeStats(Dictionary<string, string> all) { this.all = all; }
        public int Count { get { return all.Count; } }

        // line: from an item, "+45(41-45)% to Fire Resistance", or from a list, "+#% to Fire Resistance"
        public TradeStat Find(string line)
        {
            string v;
            if (!all.TryGetValue(CraftParser.Normalize(line), out v)) return null;
            string[] p = v.Split(' ');
            string kinds = p[p.Length - 1];
            return new TradeStat { Ids = p.Take(p.Length - 1).ToList(), Kinds = kinds.TrimEnd('-'), Minus = kinds.EndsWith("-") };
        }
    }

    public class PriceLine
    {
        public string Text;
        public TradeStat Stat;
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

        public bool CanFracture { get { return Roll.Kind.Contains("fractured") && Lines.All(l => l.Stat.Kinds.IndexOf('f') >= 0); } }
        public string Any { get { return Family.Any(m => Regex.IsMatch(m.Text, "Physical|Chaos")) ? "Any damage type" : "Any element"; } }

        public bool CanTier { get { return Roll.Mod != null && OwnTier > 0; } }
        public int Lower { get { return CanTier ? Math.Min(OwnTier + 1, Roll.Mod.Tiers.Count) : 0; } }
        public int Resist { get { return Lines.Count == 1 ? PriceSearch.Elements(Lines[0].Text) : 0; } } // how many elements it adds to the total

        // One of the quick choices for this modifier.
        public void Set(int way)
        {
            Way = way;
            Tier = !CanTier ? 0 : way == PriceSearch.AnyRoll ? Roll.Mod.Tiers.Count : way == PriceSearch.OneLower ? Lower : OwnTier;
            foreach (PriceLine l in Lines) l.Min = way == PriceSearch.AnyRoll ? 0 : way == PriceSearch.ThisRoll ? l.Value : way == PriceSearch.OneLower ? FloorAt(l, Lower) : l.Floor;
        }

        // The lowest roll this line has in a tier, or its own roll if that is not known.
        internal double FloorAt(PriceLine l, int tier)
        {
            if (!CanTier) return l.Value;
            string f = PriceSearch.Split(PriceSearch.Lows(Roll.Mod.Tiers[tier - 1].Text)).FirstOrDefault(x => CraftParser.Normalize(x) == CraftParser.Normalize(l.Text));
            double v = f == null ? 0 : PriceSearch.Number(f);
            return v <= 0 || v > l.Value ? l.Value : v;
        }

        // The kinds a listing may have it as.
        internal string Kinds()
        {
            if (OnlyFractured && CanFracture) return "f";
            string own = (Roll.Kind.Contains("fractured") ? "f" : "") + (Roll.Kind.Contains("desecrated") ? "d" : "") + (Roll.Kind.Contains("crafted") ? "c" : "");
            string kinds = "e" + own;
            return Lines.All(l => l.Stat.Kinds.Any(k => kinds.IndexOf(k) >= 0)) ? kinds : "efdc";
        }

        // What the search asks from another modifier of the family.
        internal double MinOf(JewelMod m) { return ByTier ? PriceSearch.FloorOf(m, Tier) : Lines[0].Min; }

        public string Key() { return Similar ? Group : Roll.IsPrefix + ": " + string.Join(" / ", Lines.Select(l => CraftParser.Normalize(l.Text)).ToArray()); }
    }

    // All elemental resistance of the item together, as players compare it.
    public class PriceTotal
    {
        public bool On, WithImplicit = true; // with: also from implicits and runes, the way the site adds it up
        public double Fixed, Min;            // Fixed: what the implicits and runes of this item give
        public int Way = PriceSearch.ThisTier;
        public List<PriceRow> From = new List<PriceRow>();

        public double Of(int way)
        {
            if (way == PriceSearch.AnyRoll) return 0;
            return From.Sum(r => r.Resist * (way == PriceSearch.ThisRoll ? r.Lines[0].Value : r.FloorAt(r.Lines[0], way == PriceSearch.OneLower ? r.Lower : r.OwnTier))) + (WithImplicit ? Fixed : 0);
        }
        public void Set(int way) { Way = way; Min = Of(way); }
    }

    public class PriceSearch
    {
        public PriceTotal Total;         // null = the item has no elemental resistance
        public bool AsTotal;             // search the total instead of the single resistances

        // Fire, cold and lightning in this line: 1 for "+45% to Fire Resistance", 3 for "to all Elemental Resistances", 0 for anything else.
        public static int Elements(string line)
        {
            Match m = Regex.Match(CraftParser.Normalize(line), "^\\+#% to (all elemental|(?:fire|cold|lightning|chaos)(?: and (?:fire|cold|lightning|chaos))?) resistances?$");
            return !m.Success ? 0 : m.Groups[1].Value == "all elemental" ? 3 : Regex.Matches(m.Groups[1].Value, "fire|cold|lightning").Count;
        }

        // A single resistance is part of the total. A fractured one can still be asked for by itself.
        public bool InTotal(PriceRow r) { return AsTotal && Total != null && r.Resist > 0 && !r.Roll.Text.Contains("Chaos") && !r.CanFracture; }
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

        public string Category { get { string c; return Categories.TryGetValue(Item.ItemClass, out c) ? c : ""; } }
        public bool Unique { get { return Item.Rarity == "Unique"; } }
        public bool AnyBase { get { return Category.Length > 0 && !Unique; } }

        // ---------------- from the item ----------------

        // exact: the groups the player last searched as "exact"
        public static PriceSearch Of(string text, JewelMods mods, TradeStats stats, ICollection<string> exact)
        {
            JewelItem it = JewelItem.Parse(text, mods);
            var s = new PriceSearch { Item = it, Base = BaseOf(it, mods) };
            // a magic item has its modifiers in its name, so its type was only a guess
            if (s.Base != null) it.Kind = s.Base.Kind;
            if (s.Base != null || it.Kind.Length == 0) it.Mods = CraftParser.Parse(it.Text).Select(b => mods.Find(it.Kind, b)).ToList();
            s.SameBase = !s.AnyBase;
            foreach (JewelRoll r in it.Mods)
            {
                PriceRow row = Row(r, it.Kind, mods, stats);
                if (row == null) { s.Unknown++; continue; }
                row.Similar = row.Family.Count > 1 && !exact.Contains(row.Group);
                row.On = r.Tier > 0 && r.Tier <= 3 || r.Kind.Contains("fractured") || r.Kind.Contains("crafted");
                row.OnlyFractured = row.CanFracture;
                s.Rows.Add(row);
            }
            var total = new PriceTotal { From = s.Rows.Where(r => r.Resist > 0).ToList(), Fixed = it.Fixed.Sum(l => Elements(l) * Number(l)) };
            if (total.From.Count > 0 || total.Fixed > 0) { total.On = total.From.Count > 0; total.Set(ThisTier); s.Total = total; }
            return s;
        }

        static GearBase BaseOf(JewelItem it, JewelMods mods)
        {
            return mods.Base(it.Base) ?? mods.Kinds.Where(k => k.Class == it.ItemClass).SelectMany(k => mods.Bases(k.Id)).Where(b => (" " + it.Base + " ").Contains(" " + b.Name + " ")).OrderByDescending(b => b.Name.Length).FirstOrDefault();
        }

        static PriceRow Row(JewelRoll r, string kind, JewelMods mods, TradeStats stats)
        {
            if (r.Kind.StartsWith("unrevealed")) return null;
            var row = new PriceRow { Roll = r };
            foreach (string line in Split(r.Text))
            {
                TradeStat st = stats.Find(line);
                if (st == null) return null;
                row.Lines.Add(new PriceLine { Text = line, Stat = st, Value = Number(line) });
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
            if (resist && w.Value == "Chaos") return; // chaos resistance is worth something else
            string like = Like(own);
            var l = new List<JewelMod> { own };
            foreach (JewelMod m in mods.For(kind).Concat(mods.Kinds.Where(x => x.Type == k.Type).SelectMany(x => mods.For(x.Id))))
                if (Like(m) == like && l.All(x => x.Text != m.Text) && !(resist && m.Text.Contains("Chaos")) && stats.Find(m.Text) != null) l.Add(m);
            if (l.Count < 2) return;
            row.Family = l; row.Group = like; row.Word = w.Value;
            row.ByTier = l.Any(m => m.Tiers.Count != own.Tiers.Count || Enumerable.Range(1, own.Tiers.Count).Any(t => FloorOf(m, t) != FloorOf(own, t)));
        }

        static string Like(JewelMod m) { return m.Affix + ": " + Regex.Replace(m.Text, Words, "@").ToLowerInvariant(); }

        internal static string[] Split(string s) { return s.Split(new[] { " / " }, StringSplitOptions.None); }
        internal static string Lows(string tier) { return Regex.Replace(tier, "\\((-?[\\d.]+)-(-?[\\d.]+)\\)", "$1"); }

        // The number the site compares: for "Adds 38 to 83" the middle, otherwise the first one.
        public static double Number(string line)
        {
            Match two = Regex.Match(line, "([\\d.]+) to ([\\d.]+)");
            if (two.Success) return (Num(two.Groups[1].Value) + Num(two.Groups[2].Value)) / 2;
            Match one = Regex.Match(line, "\\d+(\\.\\d+)?");
            return one.Success ? Num(one.Value) : 0;
        }

        static double Num(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }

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
            if (Total != null) Total.Set(way);
        }

        // ---------------- the search ----------------

        static object Count(int need, List<object> filters) { return TradeSite.Obj("type", "count", "value", TradeSite.Obj("min", need), "filters", filters.ToArray()); }

        public object Query()
        {
            var and = new List<object>();
            var groups = new List<object>();
            List<PriceRow> on = Asking.ToList();
            if (AsTotal && Total != null && Total.On)
            {
                double min = Math.Max(1, Total.Min);
                if (Total.WithImplicit) and.Add(TradeSite.Obj("id", "pseudo.pseudo_total_elemental_resistance", "value", TradeSite.Obj("min", min)));
                else groups.Add(TradeSite.Obj("type", "weight", "value", TradeSite.Obj("min", min), "filters", Weights().ToArray()));
            }
            foreach (PriceRow r in on.Where(r => !r.Similar))
                foreach (PriceLine l in r.Lines)
                {
                    List<object> f = l.Stat.Filters(r.Kinds(), l.Min).ToList();
                    if (f.Count == 1) and.Add(f[0]); else if (f.Count > 1) groups.Add(Count(1, f));
                }
            foreach (var g in on.Where(r => r.Similar).GroupBy(r => r.Group + (r.Kinds() == "f" ? " fractured" : "")))
            {
                // A modifier that is asked for by itself must not count as "similar" for another one.
                List<PriceRow> exact = on.Where(r => !r.Similar && r.Group == g.First().Group).ToList();
                List<PriceRow> rows = g.OrderBy(r => r.ByTier ? r.Tier : -r.Lines[0].Min).ToList(); // the hardest first
                List<JewelMod> any = rows[0].Family.Where(m => exact.All(x => x.Roll.Mod.Text != m.Text)).ToList();
                string kinds = new string(g.SelectMany(r => r.Kinds()).Distinct().ToArray());
                // T1 and T3 of any type = at least 1 with T1, and at least 2 with T3. So one modifier never counts for two.
                for (int i = 0; i < rows.Count; i++)
                {
                    if (i + 1 < rows.Count && any.All(m => rows[i + 1].MinOf(m) == rows[i].MinOf(m))) continue;
                    groups.Add(Count(i + 1, any.SelectMany(m => Stat(m).Filters(kinds, rows[i].MinOf(m))).ToList()));
                }
            }
            var stats = new List<object>();
            if (and.Count > 0 || groups.Count == 0) stats.Add(TradeSite.Obj("type", "and", "filters", and.ToArray()));
            stats.AddRange(groups);

            var type = TradeSite.Obj();
            if (!Unique) type["rarity"] = TradeSite.Obj("option", "nonunique");
            if (!Unique && Category.Length > 0) type["category"] = TradeSite.Obj("option", Category);
            Dictionary<string, object> q = TradeSite.Obj("status", TradeSite.Obj("option", "securable"), "stats", stats);
            if (type.Count > 0) q["filters"] = TradeSite.Obj("type_filters", TradeSite.Obj("filters", type));
            if (Unique) q["name"] = Item.Name.Length > 0 ? Item.Name : Item.Base;
            if (SameBase && (Base != null || Item.Rarity != "Magic")) q["type"] = Base != null ? Base.Name : Item.Base;
            return q;
        }

        // Every modifier with elemental resistance, "all" counts for three.
        IEnumerable<object> Weights()
        {
            foreach (string what in new[] { "Fire Resistance", "Cold Resistance", "Lightning Resistance", "all Elemental Resistances", "Fire and Chaos Resistances", "Cold and Chaos Resistances", "Lightning and Chaos Resistances" })
            {
                TradeStat st = list.Find("+#% to " + what);
                if (st == null) continue;
                foreach (Dictionary<string, object> f in st.Filters("efdc", 0)) { f["value"] = TradeSite.Obj("weight", Elements("+#% to " + what)); yield return f; }
            }
        }

        TradeStats list;
        TradeStat Stat(JewelMod m) { return list.Find(m.Text); }
        public PriceSearch With(TradeStats stats) { list = stats; return this; }

        // Two items with the same key were searched for the same things, whatever the rolls.
        public string Key() { return (Unique ? Item.Name : Item.ItemClass) + " | " + string.Join(" | ", Asking.Select(r => r.Key()).Concat(AsTotal && Total != null && Total.On ? new[] { "total resistance" + (Total.WithImplicit ? "" : ", explicit") } : new string[0]).OrderBy(k => k, StringComparer.Ordinal).ToArray()); }

        public List<string> Asked()
        {
            var total = AsTotal && Total != null && Total.On ? new[] { Total.Min.ToString("0.##", CultureInfo.InvariantCulture) + "%+ total elemental resistance" + (Total.WithImplicit ? "" : " without implicits") } : new string[0];
            return total.Concat(Asking.Select(r => (r.Similar ? (r.ByTier ? "T" + r.Tier + "+ " : r.Lines[0].Min > 0 ? r.Lines[0].Min.ToString("0.##", CultureInfo.InvariantCulture) + "+ " : "") + Regex.Replace(r.Roll.Mod.Text, Words, r.Any == "Any element" ? "any-element" : "any-type").Replace("+#% to ", "").Replace("Adds # to # ", "added ") : r.Roll.Text) + (r.OnlyFractured && r.CanFracture ? " (fractured)" : ""))).ToList();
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
