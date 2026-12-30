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
using System.Windows.Documents;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        int modSection = -1;                                         // -1 = the normal modifiers, else a place in library.Sections
        readonly HashSet<string> modsOpen = new HashSet<string>();  // whose tiers are shown

        static string Weigh(double w) { return Math.Abs(w).ToString("#,0", CultureInfo.InvariantCulture); }
        static string Side(JewelMod m) { return m.IsPrefix() ? "prefixes" : "suffixes"; }

        static readonly Brush Warm = Ui.Hex("#f0b27a"), Cool = Ui.Hex("#8fc7f2");
        static Brush SideColor(bool prefix) { return prefix ? Warm : Cool; }

        // ---------- the table: one line per modifier, prefixes left and suffixes right ----------

        static readonly double[] Cells = { 0, 38, 34, 56, 50, 44 }; // modifier, tiers, item level, weight, % of its side, % of all

        static TextBlock Cell(string s, Brush color, double size = 14, bool bold = false)
        {
            TextBlock t = Ui.Text(s, size, color, bold);
            t.TextWrapping = TextWrapping.NoWrap; t.HorizontalAlignment = HorizontalAlignment.Right;
            return t;
        }

        static Grid TableLine(UIElement what, string tiers, string level, string weight, string side, string all, Brush color, Brush levelColor = null, bool bold = false)
        {
            return Ui.Columns(Cells, what, Cell(tiers, color, 14, bold), Cell(level, levelColor ?? color, 14, bold), Cell(weight, color, 14, bold), Cell(side, color, 14, bold), Cell(all, color, 14, bold));
        }

        static Border Ruled(UIElement line) { return new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 0, 0, 1), Child = line }; }

        static string Part(double w, double sum) { return sum <= 0 ? "" : (100 * w / sum).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }

        // The modifiers of one side. pick = null: a click opens the tiers, as in the library. Otherwise a click picks it and the arrow opens the tiers.
        FrameworkElement ModTable(bool prefix, List<JewelMod> shown, GearOdds pool, Func<JewelMod, bool> isOn, Action<JewelMod> pick)
        {
            var p = new StackPanel();
            string side = prefix ? "Prefix" : "Suffix";
            Grid names = TableLine(Ui.Text(side, 18, SideColor(prefix), true), "Tiers", "iLvl", "Weight", side + " %", "All %", Ui.Dim);
            foreach (TextBlock t in names.Children.OfType<TextBlock>().Skip(1)) t.FontSize = 12;
            string[] tips = { "", "How many tiers it has, or how many of them this item can get", "Item level of the best tier this item can get", "How often it comes, next to the others", "Its part of all " + (prefix ? "prefixes" : "suffixes"), "Its part of prefixes and suffixes together" };
            for (int i = 1; i < names.Children.Count; i++) ((FrameworkElement)names.Children[i]).ToolTip = tips[i];
            double arrow = pick == null ? 0 : 36;
            p.Children.Add(Ruled(names.At(10, 0, 10 + arrow, 6)));
            foreach (JewelMod m in shown) p.Children.Add(ModRow(m, pool, isOn, pick));
            if (shown.Count == 0) p.Children.Add(Ui.Hint("None").At(10, 8));
            // the sums are always of the whole side, also while searching
            double sum = pool.Sum(prefix);
            List<GearOdds.Line> all = pool.Lines.Where(l => l.Mod.IsPrefix() == prefix).ToList();
            if (sum > 0) p.Children.Add(TableLine(Ui.Text("Total", 14, null, true), all.Sum(l => l.Tiers.Count).ToString(), "", Weigh(sum), "100%", Part(sum, pool.Sum()), Ui.Ink, null, true).At(10, 8, 10 + arrow, 8));
            return p;
        }

        FrameworkElement ModRow(JewelMod m, GearOdds pool, Func<JewelMod, bool> isOn, Action<JewelMod> pick)
        {
            JewelRoll has = Seen() == null ? null : Seen().Mods.FirstOrDefault(r => r.Mod == m);
            string why = WhyNot(m), on = has == null ? "" : "On the item: " + (has.Tier > 0 ? "T" + has.Tier : "yes") + (has.Kind.Length > 0 ? ", " + has.Kind : ""), key = m.Id();
            bool picked = isOn != null && isOn(m), off = why.Length > 0;
            GearOdds.Line x = pool.Of(m);
            List<int> can = x == null ? new List<int>() : x.Tiers;
            bool known = x != null && !x.Missing && x.All > 0;
            Brush color = off ? Ui.Quiet : Ui.Ink;
            var words = Ui.Col(NameAndTags(m.Text, m.Tags, off ? Ui.Quiet : Ui.Ink, off), off ? Ui.Text(why, 13, Ui.Amber) : null, on.Length > 0 ? Ui.Text(on, 13, Ui.Ember) : null);
            FrameworkElement what = picked ? Ui.Columns(new double[] { 24, 0 }, Ui.Line(Ui.Check, 16, Ui.Ember).At(0, 0, 8), words) : (FrameworkElement)words;
            Grid line = TableLine(what.At(0, 0, 6), can.Count == 0 || can.Count == m.Tiers.Count ? m.Tiers.Count.ToString() : can.Count + "/" + m.Tiers.Count, m.Tiers[can.Count > 0 ? can[0] - 1 : m.Tiers.Count - 1].Level.ToString(),
                known ? (x.Borrowed ? "~" : "") + Weigh(x.All) : "-", known && !off ? Part(x.All, pool.Sum(m.IsPrefix())) : "", known && !off ? Part(x.All, pool.Sum()) : "", color, off && can.Count == 0 ? Ui.Amber : null);
            ((FrameworkElement)line.Children[3]).ToolTip = !known ? "Nobody has published a weight for all of its tiers." : x.Borrowed ? "An estimate, taken from a similar item type" : null;
            var tiers = new ContentControl { Focusable = false };
            Action see = () => tiers.Content = modsOpen.Contains(key) ? TierLines(m, pool, off, pick == null ? 0 : 36) : null;
            Action open = () => { if (!modsOpen.Remove(key)) modsOpen.Add(key); see(); };
            Button b = Ui.Raw(line.At(0, 5, 0, 5), () => { if (pick == null) open(); else if (!off || picked) pick(m); }, picked ? Ui.Raised : Ui.None, picked ? Ui.Raised : Ui.Hover, Ui.Picked, 6, 32, 8);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(b, m.Text + (pick == null ? ", show tiers" : picked ? ", picked" : ""));
            see();
            FrameworkElement row = b;
            if (pick != null)
            {
                Button more = Ui.Icon("M6,9.5 L12,15.5 L18,9.5", "Show or hide the tiers of " + m.Text, open);
                more.Width = 36; more.MinHeight = 32;
                row = Ui.Split(b, more);
            }
            return Ruled(Ui.Col(row, tiers));
        }

        // Every tier in the same columns. Tiers that can't come are muted.
        FrameworkElement TierLines(JewelMod m, GearOdds pool, bool off, double arrow)
        {
            var p = new StackPanel();
            GearOdds.Line x = pool.Of(m);
            for (int i = 0; i < m.Tiers.Count; i++)
            {
                JewelTier t = m.Tiers[i];
                double w = library.Weight(jewel.Kind, m, i + 1);
                bool comes = !off && x != null && x.Tiers.Contains(i + 1), high = jewel.Level() > 0 && t.Level > jewel.Level();
                Brush color = comes ? Ui.Ink : Ui.Quiet;
                var words = new TextBlock { FontSize = 14, Foreground = color, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                words.Inlines.Add(new Run(t.Text));
                if (t.Name.Length > 0) words.Inlines.Add(new Run("  " + t.Name) { Foreground = comes ? Ui.Dim : Ui.Quiet, FontSize = 12 });
                Grid line = TableLine(words.At(0, 0, 8), "T" + (i + 1), t.Level.ToString(), w == 0 ? "-" : (w < 0 ? "~" : "") + Weigh(w), comes && w != 0 ? Part(Math.Abs(w), pool.Sum(m.IsPrefix())) : "", comes && w != 0 ? Part(Math.Abs(w), pool.Sum()) : "", color, high ? Ui.Amber : null);
                if (high) ((FrameworkElement)line.Children[2]).ToolTip = "Your item has level " + jewel.Level() + ", so it can't roll this tier.";
                p.Children.Add(line.At(0, 4, 0, 4));
            }
            return new Border { BorderBrush = SideColor(m.IsPrefix()), BorderThickness = new Thickness(3, 0, 0, 0), Background = Ui.Bg, Padding = new Thickness(9, 3, 10, 5), Margin = new Thickness(0, 0, arrow, 6), Child = p };
        }

        // The same shares in words, for the cards on the page Roll.
        static string Shares(GearOdds pool, JewelMod m, double w) { return Part(w, pool.Sum(m.IsPrefix())) + " of " + Side(m) + ", " + Part(w, pool.Sum()) + " of all"; }

        // The text of a modifier and its tags behind it.
        static FrameworkElement NameAndTags(string text, List<string> tags, Brush color, bool off)
        {
            var w = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            w.Children.Add(Ui.Text(text, 14, color).At(0, 1, 8, 1));
            foreach (string s in tags)
            {
                Border t = ModTags.Chip(s);
                if (off) t.Opacity = 0.4;
                w.Children.Add(t);
            }
            return w;
        }

        FrameworkElement LibraryPage()
        {
            string kind = jewel.Kind;
            List<LibraryMod> extras = library.For(kind);
            if (modSection >= 0 && extras.All(e => e.Section != modSection)) modSection = -1;

            var rows = new ContentControl { Focusable = false };
            Action fill = () => rows.Content = Keep("library-" + kind + modSection + (find.Trim().Length > 1 ? "?" : ""), LibraryRows(extras));
            var left = new StackPanel();
            Action<int, string, int> entry = (at, name, n) =>
            {
                Button b = Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 32, 0 }, SectionIcon(at, 26).At(-4), Ui.Text(name, 14, at == modSection ? Ui.Ink : Ui.Dim, at == modSection)), Ui.Text(n.ToString(), 13, Ui.Dim)), at == modSection, () => { modSection = at; find = ""; Render(); }, 36);
                b.Padding = new Thickness(8, 0, 8, 0);
                left.Children.Add(b.At(0, 0, 0, 1));
            };
            entry(-1, "Normal", jewelMods.For(kind).Count);
            for (int i = 0; i < library.Sections.Count; i++)
            {
                int n = extras.Count(e => e.Section == i);
                if (n > 0) entry(i, library.Sections[i].Name, n);
            }

            // the item on one line, so that the table gets the width
            GearBase now = BaseNow(kind);
            var name2 = Ui.Col(Ui.Limit(Ui.Text(now.Name, 16, null, true), 190), Ui.Hint(jewelMods.Name(kind)));
            name2.VerticalAlignment = VerticalAlignment.Center;
            Button read = Ui.Second("Auto detect", ReadItem), change = Ui.Second("Change base", () => { jewelPick = "gear"; find = ""; Render(); });
            read.ToolTip = "Open the currency tab in the game first. This copies the item in the middle slot: base, item level and modifiers.";
            var item = Ui.Row(Icons.Art(now.Art, 48).At(0, 0, 12), name2.At(0, 0, 24), Ui.Text("Item level", 14, Ui.Dim), LevelField(fill).At(10, 0, 20), read.At(0, 0, 8), change);
            TextBox box = Ui.Input(find, s => { find = s; fill(); }, 16, false, Ui.Panel);
            System.Windows.Automation.AutomationProperties.SetName(box, "Search all modifiers");
            var hint = Ui.Text("Search in all lists", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search = new Grid { VerticalAlignment = VerticalAlignment.Center };
            search.Children.Add(box); search.Children.Add(hint);
            var bar = new DockPanel();
            DockPanel.SetDock(item, Dock.Left);
            bar.Children.Add(item); bar.Children.Add(search.At(24));

            string how = modSection < 0 ? "From Chaos, Exalted, Regal and similar orbs. Click a line to see its tiers." : library.Sections[modSection].How, from;
            if (modSection >= 0 && library.Borrowed.TryGetValue(kind, out from)) how += " There is no list for exactly this type, so it is the one of similar items. A few may not fit.";
            if (modSection < 0 && jewelMods.For(kind).Any(m => library.Weight(kind, m, 1) < 0)) how += " Weights for this type are estimates from similar items.";
            fill();
            var panel = Ui.Box(Page(Ui.Hint(how).At(10, 0, 0, 12), rows), 14, null, 16);
            var foot = Ui.Text("Weights and special modifiers: poe2db.tw (CC BY-NC-SA 3.0). They are community estimates, the game does not publish any.", 13, Ui.Dim);
            var g = Page(bar.At(24, 4, 24, 14), Ui.Columns(new double[] { 172, 10, 0 }, Keep("library-left", left), null, panel).At(24, 0, 24, 0));
            var whole = new Grid();
            whole.RowDefinitions.Add(new RowDefinition()); whole.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(foot, 1);
            whole.Children.Add(g); whole.Children.Add(foot.At(206, 8, 24, 14));
            return whole;
        }

        FrameworkElement LibraryRows(List<LibraryMod> extras)
        {
            string[] words = find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool search = find.Trim().Length > 1; // one letter would find nearly everything
            Func<string, bool> fits = s => !search || words.All(w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            var p = new StackPanel();
            if (search || modSection < 0)
            {
                GearOdds pool = GearOdds.Pool(jewelMods, library, jewel.Kind, jewel.Level(), "", new List<JewelWanted>());
                List<JewelMod> l = jewelMods.For(jewel.Kind).Where(m => fits(m.Text + " " + string.Join(" ", m.Tags.Concat(m.Tiers.Select(t => t.Name)).ToArray()))).ToList();
                if (l.Count > 0)
                {
                    if (search) p.Children.Add(Ui.Text("Normal", 16, null, true).At(10, 0, 0, 8));
                    p.Children.Add(Halves(ModTable(true, l.Where(m => m.IsPrefix()).ToList(), pool, null, null), ModTable(false, l.Where(m => !m.IsPrefix()).ToList(), pool, null, null)).At(0, 0, 8));
                }
            }
            for (int i = 0; i < library.Sections.Count; i++)
            {
                if (!search && i != modSection) continue;
                List<LibraryMod> l = extras.Where(e => e.Section == i && fits(e.Text + " " + e.Name + " " + string.Join(" ", e.Tags.ToArray()))).ToList();
                if (l.Count == 0) continue;
                if (search) p.Children.Add(Ui.Text(library.Sections[i].Name, 16, null, true).At(10, 18, 0, 8));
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
                TextBlock level = Cell("iLvl", Ui.Dim, 12);
                s.Children.Add(Ruled(Ui.Columns(new double[] { 0, 38 }, name.Length > 0 ? Ui.Text(name, 18, SideColor(name == "Prefix"), true) : Ui.Text("Modifier", 14, Ui.Dim), level).At(10, 0, 10, 6)));
                foreach (FrameworkElement e in l) s.Children.Add(e);
                if (l.Count == 0 && name.Length > 0) s.Children.Add(Ui.Hint("None").At(12, 4));
                return s;
            };
            return Halves(side(a, left), side(b, right)).At(0, 0, 8);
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
            bool low = jewel.Level() > 0 && e.Level > jewel.Level();
            var words = Ui.Col(NameAndTags(e.Text, e.Tags, low ? Ui.Quiet : Ui.Ink, low), Ui.Text(e.Name, 13, low ? Ui.Quiet : Ui.Dim), low ? Ui.Text("Can't be on this item: needs item level " + e.Level + ", it has " + jewel.Level(), 13, Ui.Amber) : null);
            return Ruled(Ui.Columns(new double[] { 0, 38 }, words.At(0, 0, 8), Cell(e.Level > 1 ? e.Level.ToString() : "", low ? Ui.Amber : Ui.Ink)).At(10, 5, 10, 6));
        }
    }

    // The small coloured tags behind a modifier.
    public static class ModTags
    {
        static readonly Dictionary<string, Brush> Colors = new Dictionary<string, Brush>
        {
            { "Life", Ui.Hex("#ff7d8a") }, { "Mana", Ui.Hex("#7fa8ff") }, { "Armour", Ui.Hex("#d3b49a") }, { "Evasion", Ui.Hex("#8bd99a") }, { "Energy Shield", Ui.Hex("#86dfe0") }, { "Runic Ward", Ui.Hex("#86dfe0") }, { "Block", Ui.Hex("#d3b49a") },
            { "Attribute", Ui.Hex("#c6e06a") }, { "Damage", Ui.Hex("#f08a6c") }, { "Physical", Ui.Hex("#d9b48c") }, { "Elemental", Ui.Hex("#efc96a") }, { "Fire", Ui.Hex("#ff9152") }, { "Cold", Ui.Hex("#7cc8ff") }, { "Lightning", Ui.Hex("#ffe05c") },
            { "Chaos", Ui.Hex("#c58bff") }, { "Attack", Ui.Hex("#f0a35c") }, { "Caster", Ui.Hex("#d79bff") }, { "Minion", Ui.Hex("#f0b6cf") }, { "Speed", Ui.Hex("#5fe0b4") }, { "Critical", Ui.Hex("#d4e65a") }, { "Gem", Ui.Hex("#9fe3c4") }
        };
        static readonly Brush Rest = Ui.Hex("#d6d0d1");

        public static Border Chip(string tag)
        {
            Brush c;
            if (!Colors.TryGetValue(tag, out c)) c = Rest;
            TextBlock t = Ui.Text(tag, 12, c);
            t.TextWrapping = TextWrapping.NoWrap;
            return new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 2, 4, 2), Child = t, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
