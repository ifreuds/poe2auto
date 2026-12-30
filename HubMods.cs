// The modifier library of the hub: everything an item type can get, from Chaos Orbs and from every other way.
// Nothing is hidden: what this item can't have is muted, with the reason next to it.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        int modSection = -1;                                         // -1 = the normal modifiers, else a place in library.Sections
        readonly HashSet<string> modsOpen = new HashSet<string>();  // whose tiers are shown

        // Its part of all prefixes or suffixes at this item level, or "" without a weight.
        static string ShareText(GearOdds pool, JewelMod m)
        {
            GearOdds.Line x = pool.Lines.FirstOrDefault(l => l.Mod == m);
            if (x == null || x.Missing) return "";
            double all = pool.Lines.Where(l => l.Mod.IsPrefix() == m.IsPrefix()).Sum(l => l.All);
            return all <= 0 ? "" : (x.Borrowed ? "~" : "") + Percent(x.All / all);
        }

        FrameworkElement LibraryPage()
        {
            string kind = jewel.Kind;
            List<LibraryMod> extras = library.For(kind);
            if (modSection >= 0 && extras.All(e => e.Section != modSection)) modSection = -1;

            var rows = new ContentControl { Focusable = false };
            Action fill = () => rows.Content = Keep("library-" + kind + modSection + (find.Trim().Length > 1 ? "?" : ""), LibraryRows(extras));
            var left = Ui.Col(ItemCard(fill).At(0, 4, 0, 14));
            Action<int, string, int> entry = (at, name, n) => left.Children.Add(Ui.ListRow(Ui.Split(Ui.Text(name, 16, null, at == modSection), Ui.Hint(n.ToString())), at == modSection, () => { modSection = at; find = ""; Render(); }, 40).At(0, 0, 0, 2));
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
            string how = modSection < 0 ? "From Chaos, Exalted, Regal and similar orbs. Click one to see its tiers and weights." : library.Sections[modSection].How;
            string from;
            if (modSection >= 0 && library.Borrowed.TryGetValue(kind, out from)) how += " There is no list for exactly this type, so it is the one of similar items. A few may not fit.";
            var head = Ui.Col(Ui.Columns(new double[] { 0, 20, 0 }, title, null, search), Ui.Hint(how).At(0, 8, 0, 14));
            fill();
            var foot = Ui.Hint("Weights and special modifiers from poe2db.tw (CC BY-NC-SA 3.0). They are community estimates; ~ marks one taken from a similar item type.").At(0, 12);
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
                    p.Children.Add(Sides(l.Where(m => m.IsPrefix()).Select(m => ModRow(m, pool)).ToList(), l.Where(m => !m.IsPrefix()).Select(m => ModRow(m, pool)).ToList(), "Prefix", "Suffix"));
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
                if (name.Length > 0) s.Children.Add(Ui.Hint(name).At(12, 0, 0, 4));
                foreach (FrameworkElement e in l) s.Children.Add(e);
                if (l.Count == 0 && name.Length > 0) s.Children.Add(Ui.Hint("None").At(12, 4));
                return s;
            };
            return Halves(side(a, left), side(b, right)).At(0, 0, 10);
        }

        FrameworkElement ModRow(JewelMod m, GearOdds pool)
        {
            string why = WhyNot(m), on = OnNow(m), share = ShareText(pool, m), key = m.Id();
            var body = new StackPanel();
            var tiers = new StackPanel();
            List<int> can = GearOdds.TiersAt(m, jewel.Level());
            double all = pool.Lines.Where(l => l.Mod.IsPrefix() == m.IsPrefix()).Sum(l => l.All);
            Action see = () =>
            {
                tiers.Children.Clear();
                if (!modsOpen.Contains(key)) return;
                for (int i = 0; i < m.Tiers.Count; i++)
                {
                    JewelTier t = m.Tiers[i];
                    double w = library.Weight(jewel.Kind, m, i + 1);
                    bool comes = why.Length == 0 && can.Contains(i + 1);
                    Brush color = comes ? Ui.Ink : Ui.Quiet;
                    var level = Ui.Text("level " + t.Level, 14, jewel.Level() > 0 && t.Level > jewel.Level() ? Ui.Amber : color);
                    level.ToolTip = jewel.Level() > 0 && t.Level > jewel.Level() ? "Your item has level " + jewel.Level() + ", so it can't roll this tier." : "Item level it needs";
                    var weight = Ui.Text(w == 0 ? "-" : (w < 0 ? "~" : "") + Math.Abs(w).ToString("0", CultureInfo.InvariantCulture), 14, color);
                    weight.ToolTip = w == 0 ? "Nobody has published this weight." : "Weight" + (comes && all > 0 ? ", " + Percent(Math.Abs(w) / all) + " of all " + m.Affix + "es" : "") + (w < 0 ? ". Taken from a similar item type." : "");
                    weight.HorizontalAlignment = HorizontalAlignment.Right;
                    tiers.Children.Add(Ui.Columns(new double[] { 34, 0, 62, 48 }, Ui.Text("T" + (i + 1), 14, color, true), Ui.Text(t.Text, 14, color), level, weight).At(14, 3, 12, 3));
                }
                tiers.Children.Add(new Border { Height = 8 });
            };
            JewelTier top = m.Tiers[can.Count > 0 ? can[0] - 1 : 0];
            var words = Ui.Col(Ui.Text(m.Text, 16, why.Length > 0 ? Ui.Quiet : Ui.Ink), why.Length > 0 ? Ui.Text(why, 14, Ui.Amber) : Ui.Hint((can[0] > 1 ? "Best now T" + can[0] + " " : "Best ") + top.Text), on.Length > 0 ? Ui.Text(on, 14, Ui.Ember) : null);
            var part = Ui.Text(why.Length > 0 ? "" : share.Length > 0 ? share : "no weight", 14, share.Length > 0 ? Ui.Ink : Ui.Dim);
            part.HorizontalAlignment = HorizontalAlignment.Right;
            part.ToolTip = share.Length > 0 ? "Its part of all " + m.Affix + "es at this item level" : "Nobody has published a weight for all of its tiers.";
            Button b = Ui.ListRow(Ui.Columns(new double[] { 0, 74 }, words.At(0, 6, 0, 6), part), false, () => { if (!modsOpen.Remove(key)) modsOpen.Add(key); see(); }, 46);
            System.Windows.Automation.AutomationProperties.SetName(b, m.Text + ", show tiers");
            see();
            body.Children.Add(b); body.Children.Add(tiers);
            return body;
        }

        FrameworkElement ExtraRow(LibraryMod e)
        {
            JewelItem it = Seen();
            bool low = jewel.Level() > 0 && e.Level > jewel.Level();
            string small = e.Name + (e.Level > 1 ? ", level " + e.Level : "");
            return Ui.Col(Ui.Text(e.Text, 16, low ? Ui.Quiet : Ui.Ink), Ui.Hint(small), low ? Ui.Text("Not on this item: needs item level " + e.Level + ", it has " + jewel.Level(), 14, Ui.Amber) : null).At(12, 6, 0, 8);
        }
    }
}
