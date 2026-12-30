// What the mod book (HubMods.cs) says about a modifier: a short name without numbers, the roll of a tier, a theme to group it by.
// Also the bases that stand for an item type in pictures. No window code here, TestJewel.cs checks it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AutoCraft
{
    public static class Book
    {
        // ---------- themes ----------

        public static readonly string[] Themes = { "Life and mana", "Defences", "Resistances", "Attributes", "Damage and attacks", "Speed and critical hits", "Skills and minions", "Other" };

        public static int Theme(JewelMod m)
        {
            string x = m.Text;
            Func<string[], bool> has = tags => tags.Any(t => m.Tags.Contains(t));
            if (has(new[] { "Resistance" })) return 2;
            if (has(new[] { "Attribute" }) || x.Contains("Attribute Req")) return 3;
            if (x.Contains("Flask") || x.Contains("Charm")) return 7;
            if (has(new[] { "Armour", "Evasion", "Energy Shield", "Block" })) return 1;
            if (has(new[] { "Gem", "Minion", "Aura", "Curse" }) || x.Contains("Level of")) return 6;
            if (has(new[] { "Speed", "Critical" })) return 5;
            bool life = has(new[] { "Life", "Mana" });
            if (has(new[] { "Damage" }) || x.Contains("Damage") && !life) return 4;
            if (life) return 0;
            if (Regex.IsMatch(x, "Stun Threshold|uration on [Yy]ou|of Bleeding on You")) return 1;
            return Regex.IsMatch(x, "Rarity|Spirit|Light|Darkness|Remnants") && !x.Contains("Accuracy") ? 7 : 4;
        }

        // ---------- words ----------

        static string[] Parts(string s) { return s.Split(new[] { " / " }, StringSplitOptions.None); }

        // "+#% to Fire Resistance" is "Fire Resistance". Two lines of one modifier are joined with a comma.
        public static string Plain(string text)
        {
            return string.Join(", ", Parts(text).Select(p =>
            {
                string q = p.Replace("# to # ", "");
                q = Regex.Replace(q, "^\\+?#%? to ", "");
                q = Regex.Replace(q, "^\\+?#%? (of )?", "");
                q = Regex.Replace(q, "(have) \\+?#%? to ", "$1 ");
                q = Regex.Replace(q, " \\+?#%? (of|to) (?=[A-Z])", " ");
                q = Regex.Replace(q, " \\+?#%?(?= |$)", "");
                return q.Length == 0 ? p : char.ToUpperInvariant(q[0]) + q.Substring(1);
            }).ToArray());
        }

        static readonly Regex Number = new Regex("\\((-?[\\d.]+)-(-?[\\d.]+)\\)|(?<![\\w.])(\\d+(?:\\.\\d+)?)");

        // The numbers of one tier: "(41-45)% to Fire Resistance" is "41-45%", two of them are "12-19 to 22-32". Empty when it has none.
        public static string Roll(string template, string text)
        {
            var all = new List<string>();
            string[] a = Parts(template), b = Parts(text);
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                List<string> units = Regex.Matches(a[i], "#(%?)").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
                List<string> n = Number.Matches(b[i]).Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value + "-" + m.Groups[2].Value : m.Groups[3].Value).Take(units.Count).ToList();
                string s = string.Join(" to ", n.Select((x, j) => x + units[j]).ToArray());
                if (s.Length > 0) all.Add(s);
            }
            return string.Join(" / ", all.ToArray());
        }

        // The same modifier has the same key wherever it comes from, whatever its numbers are.
        public static string Key(string text)
        {
            return string.Join(" / ", Parts(Number.Replace(text, "#").Replace("+", "").ToLowerInvariant()).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        }

        // "12%", "7.9%". Small ones keep a digit, so that they never look like nothing.
        public static string Percent(double part)
        {
            double p = part * 100;
            return p <= 0 ? "" : p < 0.05 ? "<0.1%" : p.ToString(p >= 9.95 ? "0" : "0.0", CultureInfo.InvariantCulture) + "%";
        }

        // Several of one type: "Rings", "Body armours, Str/Dex".
        public static string Name(GearKind k)
        {
            if (k.Variant == "Grasping") return "Grasping Mail";
            string t = Many(k.Type);
            return k.Variant == "" || k.Variant == "Any" || k.Variant == "Normal" ? t : t + ", " + k.Part();
        }

        public static string Many(string type)
        {
            return type == "Gloves" || type == "Boots" ? type : type == "Focus" ? "Foci" : type == "Staff" ? "Staves" : type == "Quarterstaff" ? "Quarterstaves" : type + "s";
        }

        // Without "One-hand", for lists that are only about those.
        public static string Short(string type)
        {
            string s = Regex.Replace(Many(type), "^(One|Two)-hand ", "");
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // ---------- pictures ----------

        // Common bases that everybody knows at a glance. Other types show their best normal one.
        static readonly Dictionary<string, string> Faces = new Dictionary<string, string>
        {
            { "Ring", "Gold Ring" }, { "Amulet", "Gold Amulet" }, { "Belt", "Ornate Belt" }, { "Quiver", "Broadhead Quiver" }, { "Focus", "Crystal Focus" }, { "Claw", "Plated Claw" }, { "Talisman", "Primal Talisman" }, { "Trap", "Clamping Trap" },
            { "Helmet Str", "Goliath Greathelm" }, { "Helmet Dex", "Hunter Hood" }, { "Helmet Int", "Twilight Tiara" }, { "Helmet Str Dex", "Gallant Helm" }, { "Helmet Str Int", "Archon Crown" }, { "Helmet Dex Int", "Death Mask" }, { "Helmet Str Dex Int", "Grand Visage" },
            { "Body armour Str", "Glorious Plate" }, { "Body armour Dex", "Serpentscale Coat" }, { "Body armour Int", "Havoc Raiment" }, { "Body armour Str Dex", "Rogue Armour" }, { "Body armour Str Int", "Pelt Mantle" }, { "Body armour Dex Int", "Waxed Jacket" }, { "Body armour Str Dex Int", "Sacrificial Regalia" }, { "Body armour Grasping", "Grasping Mail" },
            { "Gloves Str", "Destroyer Mitts" }, { "Gloves Dex", "Spined Bracers" }, { "Gloves Int", "Intricate Gloves" }, { "Gloves Str Dex", "Ringmail Gauntlets" }, { "Gloves Str Int", "Rope Cuffs" }, { "Gloves Dex Int", "Fists of Stone" }, { "Gloves Str Dex Int", "Grand Manchettes" },
            { "Boots Str", "Totemic Greaves" }, { "Boots Dex", "Featherweight Boots" }, { "Boots Int", "Feathered Sandals" }, { "Boots Str Dex", "Mail Sabatons" }, { "Boots Str Int", "Padded Leggings" }, { "Boots Dex Int", "Frayed Shoes" }, { "Boots Str Dex Int", "Grand Cuisses" },
            { "Tower shield", "Blacksteel Tower Shield" }, { "Targe", "Grand Targe" }, { "Crest shield", "Deified Crest Shield" }, { "Buckler", "Ringed Buckler" },
            { "One-hand mace", "Morning Star" }, { "One-hand sword", "Cutlass" }, { "One-hand axe", "Battle Axe" }, { "Spear", "Striking Spear" }, { "Dagger", "Parrying Dagger" }, { "Flail", "Great Flail" }, { "Sceptre", "Clasped Sceptre" }, { "Wand Any", "Dueling Wand" },
            { "Two-hand mace", "Giant Maul" }, { "Two-hand sword", "Ritual Sword" }, { "Two-hand axe", "Monument Greataxe" }, { "Quarterstaff", "Anima Quarterstaff" }, { "Bow", "Recurve Bow" }, { "Crossbow Normal", "Sturdy Crossbow" }, { "Staff Any", "Perching Staff" }
        };

        public static GearBase Face(JewelMods mods, string kind)
        {
            string name;
            GearBase b = Faces.TryGetValue(kind, out name) ? mods.Base(name) : null;
            return b != null && b.Kind == kind ? b : mods.Bases(kind).FirstOrDefault() ?? new GearBase();
        }
    }
}
