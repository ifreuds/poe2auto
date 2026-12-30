// The modifier library of the hub: everything an item type can get, from Chaos Orbs and from every other way.
// Nothing is hidden: what this item can't have is muted, with the reason next to it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        int modSection = -1;                                         // -1 = the normal modifiers, else a place in library.Sections
        readonly HashSet<string> modsOpen = new HashSet<string>();  // whose tiers are shown

        static string Weigh(double w) { return Math.Abs(w).ToString("#,0", CultureInfo.InvariantCulture); }
        static string Side(JewelMod m) { return m.IsPrefix() ? "prefixes" : "suffixes"; }

        // The share of a weight: of its own side and of everything.
        static string Shares(GearOdds pool, JewelMod m, double w)
        {
            double side = pool.Sum(m.IsPrefix()), all = pool.Sum();
            return side <= 0 ? "" : Percent(w / side) + " of " + Side(m) + ", " + Percent(w / all) + " of all";
        }

        // "Weight 1,000 of 14,250", or why there is none.
        string WeightText(GearOdds pool, JewelMod m)
        {
            GearOdds.Line x = pool.Of(m);
            if (x == null) return "";
            if (x.Missing) return x.Tiers.All(t => library.Weight(jewel.Kind, m, t) == 0) ? "No published weight" : "Weight not published for every tier";
            return "Weight " + (x.Borrowed ? "~" : "") + Weigh(x.All) + " of " + (pool.Rounded(m.IsPrefix()) ? "~" : "") + Weigh(pool.Sum(m.IsPrefix()));
        }

        // The right end of a row: the chance on its own side, and among all.
        FrameworkElement ShareView(GearOdds pool, JewelMod m)
        {
            GearOdds.Line x = pool.Of(m);
            if (x == null || x.Missing || x.All <= 0) return null;
            string about = x.Borrowed ? "~" : "";
            var p = Ui.Col(Ui.Text(about + Percent(x.All / pool.Sum(m.IsPrefix())), 16, SideColor(m.IsPrefix()), true), Ui.Text(about + Percent(x.All / pool.Sum()) + " all", 13, Ui.Dim));
            foreach (TextBlock t in p.Children) { t.TextWrapping = TextWrapping.NoWrap; t.HorizontalAlignment = HorizontalAlignment.Right; }
            p.VerticalAlignment = VerticalAlignment.Center;
            p.ToolTip = "Top: its part of all " + Side(m) + ". Below: its part of prefixes and suffixes together." + (x.Borrowed ? " Estimated from a similar item type." : "");
            return p;
        }

        // How likely it is next to the most likely one of its side.
        static FrameworkElement ShareBar(GearOdds pool, JewelMod m, Brush color)
        {
            GearOdds.Line x = pool.Of(m);
            if (x == null || x.Missing || x.All <= 0) return null;
            double part = x.All / pool.Lines.Where(l => l.Mod.IsPrefix() == m.IsPrefix()).Max(l => l.All);
            var g = new Grid { Height = 4 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - part), GridUnitType.Star) });
            var back = new Border { Background = Ui.Track, CornerRadius = new CornerRadius(2) };
            Grid.SetColumnSpan(back, 2);
            g.Children.Add(back); g.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(2) });
            return g;
        }

        static Brush SideColor(bool prefix) { return prefix ? ModLook.Warm : ModLook.Cool; }

        // "Prefix" and what all of them weigh.
        static FrameworkElement SideHead(GearOdds pool, bool prefix)
        {
            double side = pool.Sum(prefix), all = pool.Sum();
            return Ui.Col(Ui.Text(prefix ? "Prefix" : "Suffix", 18, SideColor(prefix), true), side <= 0 ? null : Ui.Hint("Total weight " + (pool.Rounded(prefix) ? "~" : "") + Weigh(side) + ", " + Percent(side / all) + " of all"));
        }

        // Every tier with its item level, its weight and its share. can = the tiers that can come.
        FrameworkElement TierLines(JewelMod m, GearOdds pool, bool blocked)
        {
            var p = new StackPanel();
            GearOdds.Line line = pool.Of(m);
            for (int i = 0; i < m.Tiers.Count; i++)
            {
                JewelTier t = m.Tiers[i];
                double w = library.Weight(jewel.Kind, m, i + 1);
                bool comes = !blocked && line != null && line.Tiers.Contains(i + 1), low = jewel.Level() > 0 && t.Level > jewel.Level();
                Brush color = comes ? Ui.Ink : Ui.Quiet;
                var weight = Ui.Text(w == 0 ? "no weight" : (w < 0 ? "~" : "") + Weigh(w), 14, color, w != 0);
                weight.HorizontalAlignment = HorizontalAlignment.Right; weight.VerticalAlignment = VerticalAlignment.Top;
                weight.ToolTip = w == 0 ? "Nobody has published this weight." : "Weight" + (w < 0 ? ", estimated from a similar item type" : "");
                string share = comes && w != 0 ? Shares(pool, m, Math.Abs(w)) : "";
                p.Children.Add(Ui.Columns(new double[] { 34, 0, 76 }, Ui.Text("T" + (i + 1), 14, i == 0 && comes ? Ui.Amber : color, true).Top(),
                    Ui.Col(Ui.Text(t.Text, 14, color), Ui.Text("Item level " + t.Level + (low ? ", too high for this item" : share.Length > 0 ? ". " + share : ""), 13, low ? Ui.Amber : Ui.Dim)), weight).At(0, 4, 0, 4));
            }
            return p;
        }

        FrameworkElement LibraryPage()
        {
            string kind = jewel.Kind;
            List<LibraryMod> extras = library.For(kind);
            if (modSection >= 0 && extras.All(e => e.Section != modSection)) modSection = -1;

            var rows = new ContentControl { Focusable = false };
            Action fill = () => rows.Content = Keep("library-" + kind + modSection + (find.Trim().Length > 1 ? "?" : ""), LibraryRows(extras));
            var left = Ui.Col(ItemCard(fill).At(0, 4, 0, 14));
            Action<int, string, int> entry = (at, name, n) => left.Children.Add(Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 40, 0 }, SectionIcon(at, 30).At(-4), Ui.Text(name, 16, null, at == modSection)), Ui.Hint(n.ToString())), at == modSection, () => { modSection = at; find = ""; Render(); }, 40).At(0, 0, 0, 2));
            entry(-1, "Normal modifiers", jewelMods.For(kind).Count);
            for (int i = 0; i < library.Sections.Count; i++)
            {
                int n = extras.Count(e => e.Section == i);
                if (n > 0) entry(i, library.Sections[i].Name, n);
            }

            TextBox box = Ui.Input(find, s => { find = s; fill(); });
            System.Windows.Automation.AutomationProperties.SetName(box, "Search all modifiers");
            var hint = Ui.Text("Search in all lists", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search = new Grid();
            search.Children.Add(box); search.Children.Add(hint);
            var title = Ui.Text(modSection < 0 ? "Normal modifiers" : library.Sections[modSection].Name, 24, null, true);
            string how = modSection < 0 ? "From Chaos, Exalted, Regal and similar orbs. The weight says how often one comes. Click one to see all of its tiers." : library.Sections[modSection].How;
            string from;
            if (modSection >= 0 && library.Borrowed.TryGetValue(kind, out from)) how += " There is no list for exactly this type, so it is the one of similar items. A few may not fit.";
            var head = Ui.Col(Ui.Columns(new double[] { 0, 20, 0 }, title, null, search), Ui.Hint(how).At(0, 8, 0, 14));
            fill();
            var foot = Ui.Hint("Weights and special modifiers from poe2db.tw (CC BY-NC-SA 3.0). The game does not publish weights, so these are community estimates.").At(0, 12);
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(foot, 1);
            g.Children.Add(rows); g.Children.Add(foot);
            return TwoParts(Keep("library-left", left), Ui.Box(Page(head, g), 24));
        }

        FrameworkElement LibraryRows(List<LibraryMod> extras)
        {
            string[] words = find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool search = find.Trim().Length > 1; // one letter would find nearly everything
            Func<string, bool> fits = s => !search || words.All(w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            var p = new StackPanel();
            if (!search && modSection < 0 && Seen() != null) p.Children.Add(ItemSheet(Seen()).At(0, 0, 8, 20));
            if (search || modSection < 0)
            {
                GearOdds pool = GearOdds.Pool(jewelMods, library, jewel.Kind, jewel.Level(), "", new List<JewelWanted>());
                List<JewelMod> l = jewelMods.For(jewel.Kind).Where(m => fits(m.Text + " " + string.Join(" ", m.Tiers.Select(t => t.Name).ToArray()))).ToList();
                if (l.Count > 0)
                {
                    if (search) p.Children.Add(Ui.Text("Normal modifiers", 18, null, true).At(12, 4, 0, 8));
                    if (jewelMods.For(jewel.Kind).Any(m => pool.Of(m) != null && pool.Of(m).Borrowed)) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(12, 0, 10), Ui.Hint("~ is an estimate, taken from a similar item type.")).At(0, 0, 0, 10));
                    p.Children.Add(Halves(Ui.Col(SideHead(pool, true).At(12, 0, 0, 8)), Ui.Col(SideHead(pool, false).At(12, 0, 0, 8))).At(0, 0, 10));
                    p.Children.Add(Sides(l.Where(m => m.IsPrefix()).Select(m => ModRow(m, pool)).ToList(), l.Where(m => !m.IsPrefix()).Select(m => ModRow(m, pool)).ToList(), "", ""));
                }
            }
            for (int i = 0; i < library.Sections.Count; i++)
            {
                if (!search && i != modSection) continue;
                List<LibraryMod> l = extras.Where(e => e.Section == i && fits(e.Text + " " + e.Name)).ToList();
                if (l.Count == 0) continue;
                if (search) p.Children.Add(Ui.Text(library.Sections[i].Name, 18, null, true).At(12, 16, 0, 8));
                List<LibraryMod> none = l.Where(e => e.Affix.Length == 0).ToList();
                if (none.Count < l.Count) p.Children.Add(Sides(l.Where(e => e.Affix == "prefix").Select(ExtraRow).ToList(), l.Where(e => e.Affix == "suffix").Select(ExtraRow).ToList(), "Prefix", "Suffix"));
                if (none.Count > 0) p.Children.Add(Sides(none.Take((none.Count + 1) / 2).Select(ExtraRow).ToList(), none.Skip((none.Count + 1) / 2).Select(ExtraRow).ToList(), "", ""));
            }
            if (p.Children.Count == 0) p.Children.Add(Ui.Text("Nothing found", 16, Ui.Dim).At(14, 6));
            return p;
        }

        static UIElement Sides(List<FrameworkElement> a, List<FrameworkElement> b, string left, string right)
        {
            Func<List<FrameworkElement>, string, StackPanel> side = (l, name) =>
            {
                var s = new StackPanel();
                if (name.Length > 0) s.Children.Add(Ui.Text(name, 18, SideColor(name == "Prefix"), true).At(12, 0, 0, 6));
                foreach (FrameworkElement e in l) s.Children.Add(e);
                if (l.Count == 0 && name.Length > 0) s.Children.Add(Ui.Hint("None").At(12, 4));
                return s;
            };
            return Halves(side(a, left), side(b, right)).At(0, 0, 10);
        }

        FrameworkElement ModRow(JewelMod m, GearOdds pool)
        {
            string why = WhyNot(m), on = OnNow(m), key = m.Id();
            var body = new StackPanel();
            var tiers = new ContentControl { Focusable = false };
            List<int> can = GearOdds.TiersAt(m, jewel.Level());
            Action see = () => tiers.Content = modsOpen.Contains(key) ? TierLines(m, pool, why.Length > 0).At(56, 0, 12, 10) : null;
            JewelTier top = m.Tiers[can.Count > 0 ? can[0] - 1 : 0];
            string weight = WeightText(pool, m);
            FrameworkElement look = ModLook.Tag(m.Text, 34);
            var words = Ui.Col(Ui.Text(m.Text, 16, why.Length > 0 ? Ui.Quiet : Ui.Ink), why.Length > 0 ? Ui.Text(why, 14, Ui.Amber) : Ui.Hint((can[0] > 1 ? "Best now T" + can[0] + " " : "Best ") + top.Text),
                weight.Length > 0 ? Ui.Hint(weight) : null, on.Length > 0 ? Ui.Text(on, 14, Ui.Ember) : null);
            FrameworkElement bar = why.Length > 0 ? null : ShareBar(pool, m, ModLook.Of(m.Text).Color);
            if (bar != null) words.Children.Add(bar.At(0, 6, 0, 0));
            if (why.Length > 0) look.Opacity = 0.4;
            Button b = Ui.ListRow(Ui.Columns(new double[] { 44, 0, 78 }, look.Top().At(0, 8), words.At(0, 7, 0, 7), why.Length > 0 ? null : ShareView(pool, m)), false, () => { if (!modsOpen.Remove(key)) modsOpen.Add(key); see(); }, 46);
            System.Windows.Automation.AutomationProperties.SetName(b, m.Text + ", show tiers");
            see();
            body.Children.Add(b); body.Children.Add(tiers);
            return body;
        }

        // What stands for a way to get modifiers, by the place of its section. -1 = the normal ones.
        FrameworkElement SectionIcon(int at, double size) { return at < 0 ? Icons.Get(ChaosOrbs.Normal, size) : Icons.Art(SectionArt(at), size); }

        string SectionArt(int at)
        {
            string name = library.Sections[at].Name;
            string pick = name == "Desecrated" ? "Preserved Collarbone" : name == "Breach" ? "Altered Collarbone" : name == "Bloodmarks" ? "Bloodvial of Sevira" : name == "Orbs of Sacrifice" ? "Kamasa's Orb of Sacrifice" : name == "Essences" ? "Greater Essence of the Body" : "";
            Material m = materials.Named(pick) ?? library.Extras.Where(e => e.Section == at).Select(e => materials.Named(e.Name)).FirstOrDefault(x => x != null);
            return m == null ? "" : m.Art;
        }

        FrameworkElement ExtraRow(LibraryMod e)
        {
            JewelItem it = Seen();
            bool low = jewel.Level() > 0 && e.Level > jewel.Level();
            string small = e.Name + (e.Level > 1 ? ", level " + e.Level : "");
            Material own = materials.Named(e.Name);
            FrameworkElement look = Icons.Art(own != null ? own.Art : SectionArt(e.Section), 38), kind = ModLook.Tag(e.Text, 24);
            if (low) { look.Opacity = 0.4; kind.Opacity = 0.4; }
            var words = Ui.Col(Ui.Columns(new double[] { 32, 0 }, kind.Top(), Ui.Text(e.Text, 16, low ? Ui.Quiet : Ui.Ink)), Ui.Hint(small).At(32), low ? Ui.Text("Not on this item: needs item level " + e.Level + ", it has " + jewel.Level(), 14, Ui.Amber).At(32) : null);
            return Ui.Columns(new double[] { 50, 0 }, look.Top().At(-10), words).At(12, 7, 0, 9);
        }
    }

    // A small coloured picture for what a modifier does, found from its text: a flame for fire damage, a blue shield for cold resistance.
    public class ModLook
    {
        public static readonly Brush Warm = Ui.Hex("#f0b27a"), Cool = Ui.Hex("#8fc7f2");
        public string Path;
        public Brush Color;

        const string Flame = "M12,3 C13,7 18,9 18,14.5 A6,6 0 0 1 6,14.5 C6,12 7.5,10.5 8.5,9 C9,11 10,11.5 11,11 C11.5,8.5 10.5,6 12,3 Z", Flake = "M12,3 V21 M4.2,7.5 L19.8,16.5 M19.8,7.5 L4.2,16.5 M9.5,4.5 L12,7 L14.5,4.5 M9.5,19.5 L12,17 L14.5,19.5",
            Bolt = "M13,3 L5,13.5 H11 L10,21 L19,10 H12.5 Z", Swirl = "M12,12 A2,2 0 0 1 16,12 A5,5 0 0 1 6,12 A7.2,7.2 0 0 1 20,10", Sword = "M20,4 L9.5,14.5 M20,4 L18.5,9 L11.5,16 M6.5,11.5 L12.5,17.5 M9,15 L4.5,19.5",
            Heart = "M12,20 C4,14.5 3.5,10.5 3.5,8.8 A4.3,4.3 0 0 1 12,7 A4.3,4.3 0 0 1 20.5,8.8 C20.5,10.5 20,14.5 12,20 Z", Drop = "M12,3.5 C15,8 18,11 18,14.5 A6,6 0 0 1 6,14.5 C6,11 9,8 12,3.5 Z", Shield = "M12,3.5 L19,6 V11.5 C19,16 16,19 12,20.5 C8,19 5,16 5,11.5 V6 Z",
            Wind = "M4,9 H14 A2.5,2.5 0 1 0 11.5,6.5 M4,13 H18 A2.5,2.5 0 1 1 15.5,15.5 M4,17 H10", Fast = "M5,6 L11,12 L5,18 M12,6 L18,12 L12,18", Aim = "M12,5 A7,7 0 1 1 11.99,5 M12,2.5 V8 M12,16 V21.5 M2.5,12 H8 M16,12 H21.5",
            Rise = "M6,12 L12,6 L18,12 M6,18 L12,12 L18,18", Arrow = "M12,19.5 V5 M6,11 L12,5 L18,11", Star = "M12,4 L14.4,9.3 L20,10 L15.8,13.8 L17,19.5 L12,16.6 L7,19.5 L8.2,13.8 L4,10 L9.6,9.3 Z",
            Sun = "M12,8 A4,4 0 1 1 11.99,8 M12,3 V5 M12,19 V21 M3,12 H5 M19,12 H21 M5.6,5.6 L7,7 M17,17 L18.4,18.4 M18.4,5.6 L17,7 M7,17 L5.6,18.4", Person = "M12,5 A3,3 0 1 1 11.99,5 M5.5,20 C5.5,15.5 8,13.5 12,13.5 C16,13.5 18.5,15.5 18.5,20",
            Flask = "M10,3.5 H14 M10.5,3.5 V8 L6.5,16 A3,3 0 0 0 9,20.5 H15 A3,3 0 0 0 17.5,16 L13.5,8 V3.5 M8,14 H16", Hammer = "M7,5 H17 V10 H7 Z M12,10 V20", Wand = "M5,19 L13,11 M16,3 L17.2,6.8 L21,8 L17.2,9.2 L16,13 L14.8,9.2 L11,8 L14.8,6.8 Z", Gem = "M12,5 L19,12 L12,19 L5,12 Z";
        static readonly Brush Red = Ui.Hex("#ff6b6b"), Orange = Ui.Hex("#ff9152"), Ice = Ui.Hex("#7cc8ff"), Yellow = Ui.Hex("#ffd84d"), Purple = Ui.Hex("#c58bff"), Steel = Ui.Hex("#d3b49a"), Blue = Ui.Hex("#6f9dff"), Green = Ui.Hex("#7ddb8c"), Cyan = Ui.Hex("#7be3e0"), Gold = Ui.Hex("#efb955"), Pink = Ui.Hex("#ff9ecb"), Grey = Ui.Hex("#a8a1a2");

        // The first that fits counts, so the special ones stand before the general ones. null = the colour of the element.
        static readonly object[][] Rules =
        {
            new object[] { "minion", Person, Green }, new object[] { "allies in your presence|presence area", Person, Gold }, new object[] { "to level of all", Rise, null },
            new object[] { "all.*elemental resistances", Shield, Gold }, new object[] { "resistance", Shield, null }, new object[] { "reduced.*(duration|penalty)", Shield, null }, new object[] { "flask|charm", Flask, Pink },
            new object[] { "critical", Aim, Red }, new object[] { "attack speed|cast speed|movement speed|cooldown|projectile speed", Fast, Green }, new object[] { "accuracy", Aim, Steel },
            new object[] { "thorns|stun|slam|break|warcr|aftershock|rage", Hammer, Steel }, new object[] { "to (strength|dexterity|intelligence|all attributes)|attribute|(strength|dexterity|intelligence)$", Arrow, null }, new object[] { "rarity|quantity", Star, Gold },
            new object[] { "life", Heart, Red }, new object[] { "mana\\b", Drop, Blue }, new object[] { "spirit", Sun, Purple },
            new object[] { "fire|ignite|flammab|burn", Flame, Orange }, new object[] { "cold|freeze|chill", Flake, Ice }, new object[] { "lightning|shock", Bolt, Yellow }, new object[] { "chaos|poison|curse|wither|decay", Swirl, Purple },
            new object[] { "energy shield|runic ward", Shield, Cyan }, new object[] { "evasion|deflect", Wind, Green }, new object[] { "armour|block|defence", Shield, Steel },
            new object[] { "elemental", Flame, Gold }, new object[] { "spell", Wand, Purple }, new object[] { "physical|bleed|melee|attack|bow|projectile|pierce|bolt|damage", Sword, Steel }, new object[] { "", Gem, Grey }
        };

        static Brush Element(string s)
        {
            return s.Contains("fire") || s.Contains("ignite") || s.Contains("strength") ? Orange : s.Contains("cold") || s.Contains("chill") || s.Contains("freeze") ? Ice : s.Contains("lightning") || s.Contains("shock") ? Yellow
                : s.Contains("chaos") || s.Contains("poison") || s.Contains("spell") ? Purple : s.Contains("dexterity") || s.Contains("projectile") ? Green : s.Contains("intelligence") ? Blue : s.Contains("attributes") ? Gold : Steel;
        }

        public static ModLook Of(string text)
        {
            string s = (text ?? "").ToLowerInvariant();
            object[] r = Rules.First(x => Regex.IsMatch(s, (string)x[0]));
            return new ModLook { Path = (string)r[1], Color = (Brush)r[2] ?? Element(s) };
        }

        public static Border Tag(string text, double size)
        {
            ModLook l = Of(text);
            Color c = ((SolidColorBrush)l.Color).Color;
            var back = new SolidColorBrush(System.Windows.Media.Color.FromArgb(38, c.R, c.G, c.B));
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Background = back, Child = Ui.Line(l.Path, size * 0.62, l.Color).Center(), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
