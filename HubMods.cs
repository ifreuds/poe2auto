// The mod book: everything an item type can get, from Chaos Orbs and from every other way.
// First page: all types as pictures. One type: its modifiers as a list, by tier, or by item level.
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
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        string bookKind = "";                                        // "" = the first page
        int bookSection = -1;                                        // -1 = the normal modifiers, else a place in library.Sections
        JewelItem bookItem;                                          // the item it was opened for, null = any item of the type
        GearBase bookBase;                                           // its base, null = not known
        string bookMod = "";                                         // whose tiers are on the side
        double bookWide = 1132, bookHigh = 560;                      // the free space of the page, known after the first look
        readonly HashSet<string> modsOpen = new HashSet<string>();  // whose tiers are shown in a list

        static readonly Brush Warm = Ui.Hex("#f0b27a"), Cool = Ui.Hex("#8fc7f2"), WarmBox = Ui.Hex("#47301c"), CoolBox = Ui.Hex("#1d3245"), Muted = Ui.Hex("#8f8889"), Soft = Ui.Hex("#d6cfd0");
        static Brush SideColor(bool prefix) { return prefix ? Warm : Cool; }

        static string Weigh(double w) { return Math.Abs(w).ToString("#,0", CultureInfo.InvariantCulture); }
        static string Side(JewelMod m) { return m.IsPrefix() ? "prefixes" : "suffixes"; }
        static string Part(double w, double sum) { return sum <= 0 ? "" : (100 * w / sum).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }

        // The same shares in words, for the cards on the page Roll.
        static string Shares(GearOdds pool, JewelMod m, double w) { return Part(w, pool.Sum(m.IsPrefix())) + " of " + Side(m) + ", " + Part(w, pool.Sum()) + " of all"; }

        // ---------- what a line says ----------

        class ModLine
        {
            public JewelMod Mod;
            public string Name, Why, On;      // why it can't come, or ""; where it is on the item, or ""
            public List<int> Can;             // tiers that can come, 1 = best
            public double Sum, Side, All;     // weights: its own, of its side, of both sides
            public bool Known, Borrowed;
            public bool Off { get { return Why.Length > 0; } }
            public string Mark { get { return Borrowed ? "~" : ""; } }
            public string SidePart { get { return Off ? "" : Known ? Mark + Book.Percent(Sum / Side) : "no data"; } }
            public string AllPart { get { return Off || !Known ? "" : Mark + Book.Percent(Sum / All); } }
            public string Weight { get { return Known ? Mark + Weigh(Sum) : ""; } }
            public string Best { get { return Book.Roll(Mod.Text, Mod.Tiers[Can.Count > 0 ? Can[0] - 1 : 0].Text); } }
        }

        // A type at an item level, maybe with the item itself.
        class ModSet
        {
            public string Kind;
            public int Level;
            public GearOdds Pool;
            public List<ModLine> Lines;
            public double Top(bool prefix) { return Lines.Where(l => l.Mod.IsPrefix() == prefix && l.Known).Select(l => l.Sum).DefaultIfEmpty(1).Max(); }
            // grouped by theme, the most likely first
            public List<IGrouping<int, ModLine>> Themes(bool prefix) { return Lines.Where(l => l.Mod.IsPrefix() == prefix).GroupBy(l => Book.Theme(l.Mod)).OrderBy(g => g.Key).ToList(); }
        }

        ModSet SetOf(string kind, int level, GearBase b, JewelItem it, string orb, string search)
        {
            var s = new ModSet { Kind = kind, Level = level, Pool = GearOdds.Pool(jewelMods, library, kind, level, orb, new List<JewelWanted>()) };
            double all = s.Pool.Sum(), pre = s.Pool.Sum(true), suf = s.Pool.Sum(false);
            s.Lines = jewelMods.For(kind).Where(m => Fits(search, m.Text, Book.Plain(m.Text), string.Join(" ", m.Tags.ToArray()), string.Join(" ", m.Tiers.Select(t => t.Name).ToArray()))).Select(m =>
            {
                GearOdds.Line x = s.Pool.Of(m);
                JewelRoll has = it == null ? null : it.Mods.FirstOrDefault(r => r.Mod == m);
                return new ModLine
                {
                    Mod = m, Name = Book.Plain(m.Text), Why = WhyNot(m, level, b, it), Can = x == null ? new List<int>() : x.Tiers, Sum = x == null ? 0 : x.All, Known = x != null && !x.Missing && x.All > 0, Borrowed = x != null && x.Borrowed,
                    Side = m.IsPrefix() ? pre : suf, All = all, On = has == null ? "" : "On the item: " + (has.Tier > 0 ? "T" + has.Tier : "yes") + (has.Kind.Length > 0 ? ", " + has.Kind : "")
                };
            }).OrderBy(l => l.Off).ThenByDescending(l => l.Known ? l.Sum : 0).ToList();
            return s;
        }

        static bool Fits(string search, params string[] texts)
        {
            string all = string.Join(" ", texts);
            return search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => all.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ---------- one line of words ----------

        static readonly Dictionary<string, double> wordWidths = new Dictionary<string, double>();

        static double WidthOf(string s, double size)
        {
            string key = size + s;
            double w;
            if (wordWidths.TryGetValue(key, out w)) return w;
            var t = new TextBlock { Text = s, FontSize = size, FontFamily = Ui.Font };
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return wordWidths[key] = t.DesiredSize.Width;
        }

        // A name with small coloured words behind it, on one line if at all possible. The first "must" words are always there, on a second line if needed; the others only while they fit.
        static TextBlock OneLine(string name, double size, Brush color, double room, int must, IEnumerable<KeyValuePair<string, Brush>> words)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = size, Foreground = color };
            t.Inlines.Add(new Run(name));
            double left = room - WidthOf(name, size) - 2;
            int at = 0;
            foreach (KeyValuePair<string, Brush> w in words)
            {
                double wide = WidthOf(w.Key, 12) + 9;
                if (wide > left && at >= must) break;
                t.Inlines.Add(new Run("\u2002" + w.Key) { Foreground = w.Value, FontSize = 12 });
                left -= wide; at++;
            }
            return t;
        }

        static KeyValuePair<string, Brush> Word(string s, Brush b) { return new KeyValuePair<string, Brush>(s, b); }

        // The telling ones first, because the last ones may not fit.
        static IEnumerable<string> TagOrder(List<string> tags) { return tags.OrderBy(t => Array.IndexOf(new[] { "Elemental", "Attack", "Damage" }, t)); }

        // A modifier with what is special about it on this item, then its tags.
        static TextBlock LineName(ModLine l, double room, bool picked = false)
        {
            var must = new List<KeyValuePair<string, Brush>>();
            if (l.On.Length > 0) must.Add(Word(l.On.Replace("On the item: ", "has "), Ui.Ember));
            if (l.Off) must.Add(Word(l.Why.Replace("Can't roll: ", "").Split(',')[0], Ui.Amber));
            return OneLine((picked ? "\u2713 " : "") + l.Name, 14, l.Off ? Muted : Ui.Ink, room, must.Count, must.Concat(TagOrder(l.Mod.Tags).Select(s => Word(s, l.Off ? Ui.Quiet : ModTags.Color(s)))));
        }

        static string Tip(ModLine l) { return l.Mod.Text + (l.Mod.Tags.Count > 0 ? "\n" + string.Join(", ", l.Mod.Tags.ToArray()) : "") + (l.Off ? "\n" + l.Why : "") + (l.On.Length > 0 ? "\n" + l.On : ""); }

        // ---------- the list: prefixes left, suffixes right, tiers open below a line ----------

        // Widths of a line: arrow, name, best roll, weight, % of its side, % of all.
        static double[] ListCells(double wide, bool side)
        {
            return side ? new double[] { 0.01, 0, wide > 520 ? 130 : 100, 0.01, 52, 44 } : wide > 620 ? new double[] { 22, 0, 156, 74, 72, 60 } : wide > 500 ? new double[] { 20, 0, 114, 54, 56, 46 } : new double[] { 20, 0, 108, 0.01, 54, 44 };
        }

        static TextBlock Num(string s, Brush color, double size = 14, bool bold = false)
        {
            TextBlock t = Ui.Text(s, size, color, bold);
            t.HorizontalAlignment = HorizontalAlignment.Right; t.TextAlignment = TextAlignment.Right;
            return t.At(6);
        }

        static TextBlock Words(string s, double size, Brush color, bool bold = false) { TextBlock t = Num(s, color, size, bold); t.TextWrapping = TextWrapping.NoWrap; return t; }

        // The name, its tags as coloured words, and what is special about it on this item.
        static TextBlock NameOf(string name, List<string> tags, bool off, string extra, string why, double size = 15)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = size, Foreground = off ? Muted : Ui.Ink };
            t.Inlines.Add(new Run(name));
            Action<string, Brush> small = (s, c) => t.Inlines.Add(new Run(s) { Foreground = c, FontSize = 12.5 });
            if (tags.Count > 0) t.Inlines.Add(new LineBreak());
            foreach (string s in tags) small(s + "   ", off ? Ui.Quiet : ModTags.Color(s));
            if (extra.Length > 0) { t.Inlines.Add(new LineBreak()); small(extra, Ui.Ember); }
            if (why.Length > 0) { t.Inlines.Add(new LineBreak()); small(why, Ui.Amber); }
            return t;
        }

        // One side with its headline. pick = null: a click opens the tiers, or shows them on the side. Otherwise it picks, and the arrow opens the tiers.
        FrameworkElement ModList(bool prefix, ModSet set, double wide, Func<JewelMod, bool> isOn, Action<JewelMod> pick, Action<JewelMod> show)
        {
            string side = prefix ? "Prefix" : "Suffix";
            double[] w = ListCells(wide, show != null);
            double before = pick != null ? 44 : 10; // the arrows stand before the lines
            if (pick != null) w[0] = 0.01;
            Grid head = Ui.Columns(w, null, Ui.Text(side, 18, SideColor(prefix), true), Words("Best roll", 13, Ui.Dim), w[3] < 1 ? null : Words("Weight", 13, Ui.Dim), Words(side + " %", 13, Ui.Dim), Words("All %", 13, Ui.Dim));
            string[] tips = { "", "", "The best roll this item can get", "How often it comes, next to the others", "Its part of all " + (prefix ? "prefixes" : "suffixes"), "Its part of prefixes and suffixes together" };
            foreach (FrameworkElement e in head.Children) e.ToolTip = tips[Grid.GetColumn(e)].Length > 0 ? tips[Grid.GetColumn(e)] : null;
            var rows = new StackPanel();
            double top = set.Top(prefix);
            foreach (IGrouping<int, ModLine> g in set.Themes(prefix))
            {
                if (rows.Children.Count > 0) rows.Children.Add(new Border { Height = 1, Background = Ui.Raised }.At(10, 3, 14, 3)); // the themes are only kept apart, a headline for each would cost too much room
                foreach (ModLine l in g) rows.Children.Add(ModRow(l, set, w, wide - 16 - w.Sum(), top, isOn, pick, show));
            }
            if (rows.Children.Count == 0) rows.Children.Add(Ui.Hint(find.Length > 0 ? "Nothing found on this side." : "None").At(10, 14));
            ScrollViewer s = Keep("mods-" + side, rows.At(0, 3, 0, 4));
            Action edge = () => head.Margin = new Thickness(before, 6, s.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 26 : 16, 4);
            edge(); s.ScrollChanged += delegate { edge(); };
            return Page(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Child = head }, s);
        }

        FrameworkElement ModRow(ModLine l, ModSet set, double[] w, double room, double top, Func<JewelMod, bool> isOn, Action<JewelMod> pick, Action<JewelMod> show)
        {
            string key = l.Mod.Id();
            bool picked = isOn != null && isOn(l.Mod), chosen = show != null && bookMod == key;
            Brush color = SideColor(l.Mod.IsPrefix());
            var arrow = new RotateTransform(0, 8, 8);
            var turn = new Grid { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = arrow };
            turn.Children.Add(Ui.Line(Ui.Next, 16, Ui.Dim));
            // the chance as a number on a bar, next to the most likely one
            var chance = new Grid { Height = 18, VerticalAlignment = VerticalAlignment.Center };
            if (l.Known && !l.Off) chance.Children.Add(new Border { Background = color, Opacity = 0.3, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Right, Width = Math.Max(3, (w[4] - 6) * l.Sum / top) });
            chance.Children.Add(Words(l.SidePart, l.Known ? 14 : 12.5, l.Known ? Ui.Ink : Muted, l.Known).At(0, 0, l.Known ? 4 : 0));
            TextBlock best = Num(l.Best.Replace("-", "\u2011"), l.Off ? Muted : Soft, 13);
            if (WidthOf(l.Best, 13) <= w[2] - 7) best.TextWrapping = TextWrapping.NoWrap;
            Grid line = Ui.Columns(w, pick != null || show != null ? null : turn, LineName(l, room, picked).At(0, 0, 4), best, w[3] < 1 ? null : Words(l.Weight, 13, Ui.Dim), chance, Words(l.AllPart, 13, Soft));
            ((FrameworkElement)line.Children[line.Children.Count - 2]).ToolTip = !l.Known && !l.Off ? "Nobody has published a weight for all of its tiers." : l.Borrowed && !l.Off ? "An estimate, taken from a similar item type" : null;
            var box = new Grid { MinHeight = 20 };
            box.Children.Add(line.At(0, 1, 0, 1));
            var edge = new Border { BorderBrush = Ui.None, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(7, 0, 10, 0), Child = box };
            var tiers = new ContentControl { Focusable = false };
            Button b = null;
            Action see = () =>
            {
                bool open = show == null && modsOpen.Contains(key);
                tiers.Content = open ? TierLines(l, set, w, pick != null ? 41 : 9) : null;
                arrow.Angle = open ? 90 : 0;
                edge.BorderBrush = open || chosen ? color : Ui.None;
                if (b != null) b.Background = open || chosen || picked ? Ui.Raised : Ui.None;
            };
            Action flip = () => { if (!modsOpen.Remove(key)) modsOpen.Add(key); see(); };
            b = Ui.Raw(edge, () => { if (pick != null) { if (!l.Off || picked) pick(l.Mod); } else if (show != null) show(l.Mod); else flip(); }, Ui.None, Ui.Hover, Ui.Picked, 6, 24, 0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.ToolTip = Tip(l);
            System.Windows.Automation.AutomationProperties.SetName(b, l.Name + (pick == null ? ", show tiers" : picked ? ", picked" : ""));
            see();
            FrameworkElement row = b;
            if (pick != null)
            {
                Button more = Ui.Raw(turn, flip, Ui.None, Ui.Hover, Ui.Picked, 6, 24, 7);
                more.ToolTip = "Show or hide the tiers"; more.Width = 34;
                System.Windows.Automation.AutomationProperties.SetName(more, "Tiers of " + l.Name);
                DockPanel.SetDock(more, Dock.Left);
                var d = new DockPanel(); d.Children.Add(more); d.Children.Add(b); row = d;
            }
            return Ui.Col(row, tiers).At(0, 0, 4);
        }

        static string Needs(JewelTier t) { return "item level " + t.Level; }

        // Every tier in the same columns as its line. Tiers that can't come are muted.
        FrameworkElement TierLines(ModLine l, ModSet set, double[] w, double indent = 9)
        {
            var p = new StackPanel();
            for (int i = 0; i < l.Mod.Tiers.Count; i++)
            {
                JewelTier t = l.Mod.Tiers[i];
                double x = library.Weight(set.Kind, l.Mod, i + 1);
                bool comes = !l.Off && l.Can.Contains(i + 1), high = set.Level > 0 && t.Level > set.Level;
                Brush c = comes ? Ui.Ink : Muted;
                string mark = x < 0 ? "~" : "", roll = Book.Roll(l.Mod.Text, t.Text);
                var words = new TextBlock { FontSize = 13, Foreground = c, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                words.Inlines.Add(new Run("T" + (i + 1)) { FontWeight = FontWeights.SemiBold });
                words.Inlines.Add(new Run((w[2] < 100 ? "  lvl " + t.Level : "   " + Needs(t))) { Foreground = high ? Ui.Amber : comes ? Ui.Dim : Muted });
                Grid line = Ui.Columns(w, null, words, Num((roll.Length > 0 ? roll : "yes").Replace("-", "\u2011"), c, 13, true), w[3] < 1 ? null : Words(x == 0 ? "" : mark + Weigh(x), 13, Ui.Dim), Words(comes && x != 0 ? mark + Book.Percent(Math.Abs(x) / l.Side) : comes ? "no data" : "", 13, c), Words(comes && x != 0 ? mark + Book.Percent(Math.Abs(x) / l.All) : "", 13, comes ? Soft : Muted));
                line.ToolTip = t.Name.Length > 0 ? t.Text + "\n\"" + t.Name + "\"" : t.Text;
                p.Children.Add(line.At(0, 1, 0, 1));
            }
            FrameworkElement ways = AlsoFrom(l.Mod, set.Kind);
            if (ways != null) p.Children.Add(ways.At(w[0] < 1 ? 0 : w[0], 2, 0, 1));
            return new Border { BorderBrush = SideColor(l.Mod.IsPrefix()), BorderThickness = new Thickness(3, 0, 0, 0), Background = Ui.Bg, CornerRadius = new CornerRadius(0, 0, 8, 8), Padding = new Thickness(indent, 2, 12, 3), Margin = new Thickness(0, 0, 0, 3), Child = p };
        }

        // Essences and other ways that give the same modifier for certain.
        List<string> WaysTo(JewelMod m, string kind)
        {
            string key = Book.Key(m.Text);
            return library.For(kind).Where(e => e.Affix == m.Affix && Book.Key(e.Text) == key).Select(e => { string r = Book.Roll(m.Text, e.Text); return e.Name + (r.Length > 0 ? " (" + r + ")" : ""); }).Distinct().Take(6).ToList();
        }

        FrameworkElement AlsoFrom(JewelMod m, string kind)
        {
            List<string> l = WaysTo(m, kind);
            if (l.Count == 0) return null;
            var t = new TextBlock { FontSize = 13, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };
            t.Inlines.Add("Also from: ");
            t.Inlines.Add(new Run(string.Join(", ", l.ToArray())) { Foreground = Ui.Ink });
            return t;
        }

        // ---------- the page ----------

        // Opens the book at a type, with the item if there is one.
        void OpenBook(string kind, int level, GearBase b, JewelItem it)
        {
            if (jewelMods.Kinds.Count == 0) { Toast("gear-data.json is missing. Keep the .json files next to AutoCraft.exe.", null, null); return; }
            bookKind = kind; bookItem = it; bookBase = b; bookSection = -1; bookMod = "";
            if (level > 0) app.BookLevel = level;
            Go("mods");
        }

        void OpenBook() { OpenBook("", 0, null, null); }

        // Another type: the item no longer counts.
        void BookType(string kind) { bookKind = kind; bookItem = null; bookBase = null; bookSection = -1; bookMod = ""; Render(); }

        // The content under the title.
        FrameworkElement ModBook()
        {
            FrameworkElement p = jewelMods.Kind(bookKind) == null ? BookFind() : BookPage(jewelMods.Kind(bookKind));
            p.MaxWidth = 1580; p.IsEnabled = !running;
            return p.At(24, 2, 24, 12);
        }

        static FrameworkElement BookFoot(string left)
        {
            return Ui.Split(Ui.Text(left, 13, Ui.Dim), Ui.Text("Weights: poe2db.tw, CC BY-NC-SA 3.0, community estimates", 13, Ui.Dim)).At(0, 8);
        }

        static Grid WithFoot(UIElement body, UIElement foot)
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(foot, 1);
            g.Children.Add(body); g.Children.Add(foot);
            return g;
        }

        // Builds its content again when the window has another size.
        ContentControl Sized(Action<ContentControl> fill)
        {
            var c = new ContentControl { Focusable = false };
            c.SizeChanged += delegate
            {
                if (Math.Abs(c.ActualWidth - bookWide) < 24 && Math.Abs(c.ActualHeight - bookHigh) < 24) return;
                bookWide = c.ActualWidth; bookHigh = c.ActualHeight;
                fill(c);
            };
            fill(c);
            return c;
        }

        // Fills a little after the last key, so that typing stays quick.
        FrameworkElement BookSearch(string words, Action fill)
        {
            DispatcherTimer wait = null;
            TextBox box = Ui.Input(find, s =>
            {
                find = s;
                if (wait != null) wait.Stop();
                wait = After(120, fill);
            });
            System.Windows.Automation.AutomationProperties.SetName(box, words);
            box.Loaded += delegate { box.Focus(); box.CaretIndex = box.Text.Length; };
            var hint = Ui.Text(words, 16, Ui.Dim).At(16); hint.IsHitTestVisible = false; hint.TextWrapping = TextWrapping.NoWrap;
            Button clear = Ui.Icon(Ui.Cross, "Clear the search", () => { box.Text = ""; box.Focus(); });
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            Action see = () => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; clear.Visibility = box.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden; };
            box.TextChanged += delegate { see(); }; see();
            var g = new Grid();
            g.Children.Add(box); g.Children.Add(hint); g.Children.Add(clear);
            return g;
        }

        // ---------- first page: find an item ----------

        static readonly Dictionary<string, string> Lights = new Dictionary<string, string> { { "Str", "6b2418" }, { "Dex", "1f5a34" }, { "Int", "223c7a" }, { "Jewellery", "553c16" }, { "Off-hand", "3d3335" }, { "One-handed", "4d2118" }, { "Two-handed", "4d2118" } };

        // The shared background: old carved stone, lit in the given colours from left to right.
        // scenes/stone.jpg keeps the stone in red, the carved lines in green and the smoke in blue.
        static readonly Dictionary<string, Brush> Stones = new Dictionary<string, Brush>();

        static Brush Stone(string[] colors, bool turned)
        {
            string key = string.Join(" ", colors) + turned;
            Brush made;
            if (Stones.TryGetValue(key, out made)) return made;
            BitmapSource s = Scene("stone");
            if (s == null) return TileBack;
            var f = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int w = f.PixelWidth, h = f.PixelHeight, row = w * 4;
            byte[] from = new byte[row * h], to = new byte[row * h];
            f.CopyPixels(from, row, 0);
            Color[] c = colors.Select(x => (Color)ColorConverter.ConvertFromString("#" + x)).ToArray();
            double[] at = c.Length == 1 ? new[] { 0.5 } : c.Length == 2 ? new[] { 0.15, 0.85 } : new[] { 0.05, 0.5, 0.95 };
            double wide = c.Length == 1 ? 0.62 : 0.5;
            Func<double, double, double, double, double> spot = (dx, dy, rx, ry) => dx * dx / (rx * rx) + dy * dy / (ry * ry);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * row + x * 4, o = y * row + (turned ? w - 1 - x : x) * 4;
                    double px = x / (double)w, py = y / (double)h, r = 0, g = 0, b = 0;
                    for (int n = 0; n < c.Length; n++)
                    {
                        double l = Math.Exp(-1.5 * spot(px - at[n], py - 0.6, wide, 0.75));
                        r += c[n].R * l; g += c[n].G * l; b += c[n].B * l;
                    }
                    double lit = Math.Exp(-1.3 * spot(px - 0.5, py - 0.5, 0.62, 0.7));
                    double calm = 1 - 0.6 * Math.Exp(-1.2 * spot(px - 0.5, py - 0.47, 0.34, 0.4)); // darker right behind the item
                    double rough = (1 + (from[o + 2] / 127.5 - 1) * 0.7) * (0.5 + 0.5 * lit) * calm, tint = 0.48 + 0.62 * from[o] / 255, line = from[o + 1] / 255.0 * lit * 0.42;
                    to[i + 2] = Shine((22 + r * tint) * rough + (r * 1.5 + 10) * line);
                    to[i + 1] = Shine((20 + g * tint) * rough + (g * 1.5 + 10) * line);
                    to[i] = Shine((20.8 + b * tint) * rough + (b * 1.5 + 10) * line);
                    to[i + 3] = 255;
                }
            made = new ImageBrush(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, to, row)) { Stretch = Stretch.UniformToFill };
            made.Freeze();
            return Stones[key] = made;
        }

        static Border StoneBack(string[] colors, bool turned, double corner)
        {
            var b = new Border { Background = Stone(colors, turned), CornerRadius = new CornerRadius(corner) };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality); // the carving stays clean on small tiles
            return b;
        }

        static byte Shine(double v) { return (byte)Math.Max(0, Math.Min(255, v)); }

        static readonly Brush TileBack = Ui.Hex("#171415"), Shade = Shade_();
        static Brush Shade_() { var b = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#000b0a0b"), (Color)ColorConverter.ConvertFromString("#d90b0a0b"), 90); b.Freeze(); return b; }

        // A type as a picture, on stone lit in the colours of its attributes. name = "" for pictures in a table that says what they are.
        Button Tile(GearKind k, string name, double height, Action click)
        {
            string[] lit = k.Variant.Split(' ').Where(Lights.ContainsKey).ToArray();
            if (lit.Length == 0) lit = new[] { Lights.ContainsKey(k.Group) ? k.Group : "Off-hand" };
            var g = new Grid { Height = height };
            g.Children.Add(StoneBack(lit.Select(l => Lights[l]).ToArray(), k.Id.Sum(x => x) % 2 == 1, 12));
            bool zoom = Icons.Zooms(k.Type), low = name.Length > 0;
            double size = zoom ? height : height * (low ? 0.74 : 0.86);
            Image i = Icons.Gear(Book.Face(jewelMods, k.Id).Art, k.Type, size);
            i.Width = double.NaN; i.MaxWidth = zoom ? double.PositiveInfinity : height * 1.5;
            i.VerticalAlignment = zoom || !low ? VerticalAlignment.Center : VerticalAlignment.Top;
            if (!zoom && low) i.Margin = new Thickness(4, height * 0.05, 4, 0);
            var grow = new ScaleTransform(1, 1);
            i.RenderTransform = grow; i.RenderTransformOrigin = new Point(0.5, 0.5);
            g.Children.Add(i);
            if (low)
            {
                TextBlock t = Ui.Text(name, 14).Center();
                t.VerticalAlignment = VerticalAlignment.Bottom;
                g.Children.Add(new Border { Background = Shade, VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(4, 18, 4, 6), Child = t });
            }
            g.SizeChanged += delegate { g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 12, 12); };
            Button button = Ui.Raw(g, click, Ui.None, Ui.Picked, Ui.Picked, 14, 0, 0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch; button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.MouseEnter += delegate { grow.ScaleX = grow.ScaleY = 1.08; };
            button.MouseLeave += delegate { grow.ScaleX = grow.ScaleY = 1; };
            button.ToolTip = Book.Name(k);
            System.Windows.Automation.AutomationProperties.SetName(button, Book.Name(k));
            return button;
        }

        static Grid Even(int columns, IEnumerable<UIElement> items)
        {
            var g = new Grid { Margin = new Thickness(-2, 0, -2, 0) };
            for (int i = 0; i < columns; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            int at = 0;
            foreach (UIElement e in items)
            {
                while (g.RowDefinitions.Count <= at / columns) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(e, at % columns); Grid.SetRow(e, at / columns);
                g.Children.Add(e); at++;
            }
            return g;
        }

        static readonly string[] Stats = { "Str", "Dex", "Int", "Str Dex", "Str Int", "Dex Int", "Str Dex Int" };

        FrameworkElement BookFind()
        {
            ContentControl body = null;
            Action<ContentControl> fill = c => c.Content = find.Trim().Length > 1 ? Keep("book-found?", BookHits()) : Keep("book-find", BookTypes());
            body = Sized(fill);
            Button read = Ui.Primary("Read item from game", ReadItem);
            read.ToolTip = "Open the currency tab in the game and put the item in the middle slot. The mouse only moves there and copies it, it does not click.";
            var bar = Ui.Split(BookSearch("Search a modifier in all items", () => fill(body)), read.At(24));
            ((FrameworkElement)bar.Children[1]).HorizontalAlignment = HorizontalAlignment.Left;
            ((FrameworkElement)bar.Children[1]).Width = 440;
            return Page(bar.At(0, 0, 0, 12), WithFoot(body, BookFoot("Click a picture to see everything it can get. " + K("start") + " reads the item in the middle slot of the currency tab.")));
        }

        FrameworkElement BookTypes()
        {
            double a = Math.Max(56, Math.Min(104, (bookHigh - 150) / 6.7)), t = 2 * a - 13, low = Math.Max(82, Math.Min(150, a * 1.35));
            Func<string, TextBlock> title = s => Ui.Text(s, 16, null, true).At(4, 0, 0, 4);
            Func<GearKind, string, double, UIElement> tile = (k, name, high) => { string id = k.Id; return Tile(k, name, high, () => { string keep = find; BookType(id); find = keep; }); };
            Func<string, int, double, FrameworkElement> group = (name, columns, high) => Even(columns, jewelMods.Kinds.Where(k => k.Group == name).GroupBy(k => k.Type).OrderBy(g => g.Key == "Trap").Select(g => tile(g.First(), Book.Short(g.Key), high)));

            var armour = new List<UIElement> { title("Armour") };
            foreach (string s in Stats)
            {
                TextBlock n = Ui.Text(s == "Str Dex Int" ? "All three" : s.Replace(" ", ", "), 14, s == "Str" ? Ui.Hex("#ff8f78") : s == "Dex" ? Ui.Hex("#86d69a") : s == "Int" ? Ui.Hex("#8fb4ff") : Soft).Center();
                armour.Add(n);
            }
            foreach (string type in new[] { "Helmet", "Body armour", "Gloves", "Boots" })
            {
                armour.Add(Ui.Text(Book.Many(type), 15).At(4));
                foreach (string s in Stats)
                {
                    GearKind k = jewelMods.Kind(type + " " + s);
                    armour.Add(k == null ? new Border() : tile(k, "", a));
                }
            }
            Grid left = Even(8, armour);
            left.ColumnDefinitions[0].Width = new GridLength(bookWide > 1300 ? 128 : 104);
            var right = Ui.Col(title("Jewellery"), group("Jewellery", 3, t - 4), title("Off-hand").At(4, 12, 0, 4), group("Off-hand", 6, t - 4));
            return Ui.Col(Ui.Columns(new double[] { 0, bookWide > 1300 ? 48 : 28, bookWide * 0.4 }, left.Top(), null, right.Top()),
                title("One-handed weapons").At(4, 12, 0, 4), group("One-handed", 9, low), title("Two-handed weapons").At(4, 12, 0, 4), group("Two-handed", 9, low)).At(0, 0, 8);
        }

        class Hit { public JewelMod Mod; public List<GearKind> On = new List<GearKind>(); }
        List<Hit> everyMod;

        // The search over all types: one line per modifier, with the types that can have it.
        FrameworkElement BookHits()
        {
            if (everyMod == null)
            {
                var all = new Dictionary<string, Hit>();
                foreach (GearKind k in jewelMods.Kinds)
                    foreach (JewelMod m in jewelMods.For(k.Id))
                    {
                        Hit h;
                        if (!all.TryGetValue(m.Id(), out h)) all[m.Id()] = h = new Hit { Mod = m };
                        if (!h.On.Contains(k)) h.On.Add(k);
                    }
                everyMod = all.Values.OrderByDescending(h => h.On.Count).ToList();
            }
            const int Most = 20;
            List<Hit> hits = everyMod.Where(h => Fits(find, h.Mod.Text, Book.Plain(h.Mod.Text), string.Join(" ", h.Mod.Tags.ToArray()))).ToList();
            var p = new StackPanel();
            foreach (Hit h in hits.Take(Most))
            {
                Hit hit = h;
                var on = new WrapPanel();
                foreach (IGrouping<string, GearKind> g in h.On.GroupBy(k => k.Type))
                {
                    GearKind first = g.First();
                    Button b = Ui.Raw(Icons.Gear(Book.Face(jewelMods, first.Id).Art, first.Type, 27), () => { string keep = find; BookType(first.Id); find = keep; Render(); }, Ui.Raised, Ui.Hover, Ui.Picked, 8, 34, 0);
                    b.Width = 42;
                    b.ToolTip = Book.Many(g.Key) + (g.Count() > 1 ? ": " + string.Join(", ", g.Select(k => k.Part()).ToArray()) : "");
                    System.Windows.Automation.AutomationProperties.SetName(b, Book.Many(g.Key));
                    on.Children.Add(b.At(0, 1, 3, 1));
                }
                p.Children.Add(new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 0, 0, 1), Child = Ui.Columns(new double[] { bookWide * 0.32, 80, 0 }, NameOf(Book.Plain(h.Mod.Text), h.Mod.Tags, false, "", "", 14).At(0, 0, 12), Ui.Text(h.Mod.IsPrefix() ? "Prefix" : "Suffix", 15, SideColor(h.Mod.IsPrefix())), on).At(16, 3, 10, 3) });
            }
            p.Children.Add(Ui.Hint(hits.Count == 0 ? "Nothing found. Try a shorter word, or a tag like life or speed." : hits.Count > Most ? (hits.Count - Most) + " more. Type more words to find them." : "Click an item to open its modifiers.").At(16, 12, 0, 12));
            return new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Child = p, VerticalAlignment = VerticalAlignment.Top };
        }

        // ---------- one type ----------

        FrameworkElement BookPage(GearKind k)
        {
            List<LibraryMod> extras = library.For(k.Id);
            if (bookSection >= 0 && extras.All(e => BookSectionOf(e) != bookSection)) bookSection = -1;
            ContentControl body = null;
            Action<ContentControl> fill = c => c.Content = BookBody(k, extras);
            body = Sized(fill);
            Action again = () => fill(body);

            // the type, and the ones next to it
            Button all = Ui.Raw(Ui.Row(Ui.Line(Ui.Back, 18).At(0, 0, 6), Ui.Text("All items", 15)), () => { BookType(""); find = ""; Render(); }, Ui.Raised, Ui.Hover, Ui.Picked, 12, 38, 12);
            GearBase face = bookBase ?? Book.Face(jewelMods, k.Id);
            Image pic = Icons.Gear(face.Art, k.Type, 38);
            var name = Ui.Col(Ui.Text(Book.Name(k), 20, null, true), bookBase == null ? null : Ui.Text(face.Name + (bookItem != null ? ", your item" : ""), 12, Ui.Dim));
            name.VerticalAlignment = VerticalAlignment.Center;
            var near = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            bool wide = bookWide > 1400, parts = k.Variant.Length > 0 && k.Group != "Jewellery" && k.Group != "Off-hand";
            foreach (GearKind o in jewelMods.Kinds.Where(x => parts ? x.Type == k.Type : x.Group == k.Group && (x.Variant == "" || x.Variant == "Any" || x.Variant == "Normal")).OrderBy(x => x.Type == "Trap"))
            {
                string id = o.Id;
                bool on = o == k;
                string say = parts ? (o.Variant == "Any" ? "Any" : o.Part()) : Book.Short(o.Type);
                Image small = parts && !wide ? null : Icons.Gear(Book.Face(jewelMods, id).Art, o.Type, 30);
                TextBlock words = small != null && !wide ? null : Ui.Text(say, 14, on ? Brushes.White : Ui.Dim).At(small == null ? 0 : 6);
                Button b = Ui.Raw(Ui.Row(small, words), () => { string keep = find; BookType(id); find = keep; }, on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Hover, Ui.Picked, 10, 36, 9);
                b.ToolTip = Book.Name(o);
                System.Windows.Automation.AutomationProperties.SetName(b, Book.Name(o) + (on ? ", selected" : ""));
                near.Children.Add(b.At(1, 0, 1));
            }
            var head = Ui.Split(Ui.Row(all, pic.At(16, 0, 12), name), near.At(16));

            // search, item level, how to see it
            bool list = bookSection < 0 && app.BookView != "tiers" && app.BookView != "levels";
            var tools = new DockPanel { LastChildFill = true };
            var right = Ui.Seg(bookSection >= 0 ? "" : list ? "list" : app.BookView, v => { app.BookView = v; bookSection = -1; Changed(); }, "list", "List", "tiers", "Tiers", "levels", "Item levels").At(12);
            DockPanel.SetDock(right, Dock.Right); tools.Children.Add(right);
            if (list)
            {
                Func<bool> any = () => jewelMods.For(k.Id).Any(m => modsOpen.Contains(m.Id()));
                Button open = null;
                open = Ui.Raw(Ui.Text("Open or close all", 15), () =>
                {
                    bool close = any();
                    foreach (JewelMod m in jewelMods.For(k.Id)) { if (close) modsOpen.Remove(m.Id()); else modsOpen.Add(m.Id()); }
                    again();
                }, Ui.Raised, Ui.Hover, Ui.Picked, 12, 44, 14);
                var how = Ui.Seg(app.BookSide, v => { app.BookSide = v; Changed(); }, false, "Tiers in the list", true, "On the side").At(12);
                if (!app.BookSide) { DockPanel.SetDock(open, Dock.Right); tools.Children.Add(open.At(8)); }
                DockPanel.SetDock(how, Dock.Right); tools.Children.Add(how);
            }
            Grid first = Ui.Columns(new double[] { 0, 12, 214 }, BookSearch("Search", again), null, BookLevel(again));
            first.ColumnDefinitions[0].MaxWidth = 460;
            tools.Children.Add(first);

            // where the modifiers come from
            var tabs = new WrapPanel();
            Action<int, string, int> tab = (at, say, n) =>
            {
                bool on = at == bookSection;
                Button b = Ui.Raw(Ui.Row(SectionIcon(at, 20).At(0, 0, 6), Ui.Text(say, 14, on ? Brushes.White : Soft), Ui.Text(n.ToString(), 12, Ui.Dim).At(6)), () => { bookSection = at; Render(); }, on ? Ui.Picked : Ui.Panel, on ? Ui.Picked : Ui.Hover, Ui.Picked, 10, 32, 8);
                System.Windows.Automation.AutomationProperties.SetName(b, say + ", " + n + (on ? ", selected" : ""));
                tabs.Children.Add(b.At(0, 0, 5, 5));
            };
            tab(-1, "Normal", jewelMods.For(k.Id).Count);
            foreach (IGrouping<int, LibraryMod> g in extras.GroupBy(BookSectionOf).OrderBy(g => g.Key)) tab(g.Key, g.Key == Sockets ? "Socketables" : library.Sections[g.Key].Name, g.Count());

            string from, note = bookSection >= 0 ? "A yellow level is too high for this item." : jewelMods.For(k.Id).Any(m => library.Weight(k.Id, m, 1) < 0) ? "~ is an estimate from similar items. A yellow level is too high for this item." : "Prefix % and Suffix % count one side, All % counts both. A yellow level is too high.";
            if (bookSection >= 0 && library.Borrowed.TryGetValue(k.Id, out from)) note = "There is no list for exactly this type, so it is the one of similar items. A few may not fit.";
            return Page(Ui.Col(head.At(0, 0, 0, 6), tools.At(0, 0, 0, 7), tabs.At(0, 0, 0, 3)), WithFoot(body, BookFoot(note)));
        }

        FrameworkElement BookLevel(Action again)
        {
            TextBox b = null;
            Action<int> step = by => b.Text = Math.Max(1, Math.Min(100, app.BookLevel + by)).ToString();
            b = Ui.Input(app.BookLevel > 0 ? app.BookLevel.ToString() : "", s =>
            {
                int v;
                int.TryParse(s.Trim(), out v);
                v = Math.Max(0, Math.Min(100, v));
                if (v == app.BookLevel) return;
                app.BookLevel = v;
                again();
            }, 17, true);
            b.Width = 52; b.MaxLength = 3; b.TextAlignment = TextAlignment.Center;
            b.LostFocus += delegate { Save(); };
            b.ToolTip = "Decides which modifiers and tiers can come. Empty = all of them.";
            System.Windows.Automation.AutomationProperties.SetName(b, "Item level");
            bookLevelBox = b;
            Button less = Ui.Raw(Ui.Text("\u2212", 20), () => step(-1), Ui.None, Ui.Hover, Ui.Picked, 9, 40, 0), more = Ui.Raw(Ui.Text("+", 20), () => step(1), Ui.None, Ui.Hover, Ui.Picked, 9, 40, 0);
            less.Width = more.Width = 36;
            System.Windows.Automation.AutomationProperties.SetName(less, "Lower item level"); System.Windows.Automation.AutomationProperties.SetName(more, "Higher item level");
            return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Height = 44, Child = Ui.Row(Ui.Text("Item level", 14, Ui.Dim).At(14, 0, 4), less, b, more) };
        }

        TextBox bookLevelBox;

        const int Sockets = 9; // the first of the sections that go into sockets: they share one tab, and so do both kinds of essences

        static int BookSectionOf(LibraryMod e) { return e.Section >= Sockets ? Sockets : e.Section == 1 ? 0 : e.Section; }

        FrameworkElement BookBody(GearKind k, List<LibraryMod> extras)
        {
            if (bookSection >= 0) return Ui.Box(Keep("book-extras-" + k.Id + bookSection + (find.Length > 0 ? "?" : ""), BookExtras(extras)), 0, null, 16);
            string search = find.Trim().Length > 1 ? find : ""; // one letter would find nearly everything
            ModSet set = SetOf(k.Id, app.BookLevel, bookBase, bookItem, "", search);
            Func<UIElement, Border> box = e => { Border b = Ui.Box(e, 0, null, 16); b.Padding = new Thickness(6, 0, 4, 6); return b; };
            if (app.BookView == "tiers" || app.BookView == "levels") return box(app.BookView == "tiers" ? TierTable(set) : LevelTable(set));
            if (!app.BookSide)
            {
                double each = (bookWide - 14) / 2 - 34;
                return Ui.Columns(new double[] { 0, 14, 0 }, box(ModList(true, set, each, null, null, null)), null, box(ModList(false, set, each, null, null, null)));
            }
            double panel = bookWide > 1300 ? 420 : 366;
            if (set.Lines.All(l => l.Mod.Id() != bookMod)) { ModLine first = set.Lines.FirstOrDefault(l => l.Mod.Text == "+# to maximum Life") ?? set.Lines.FirstOrDefault(); bookMod = first == null ? "" : first.Mod.Id(); }
            var g = new Grid();
            Action draw = null;
            Action<JewelMod> show = m => { bookMod = m.Id(); draw(); };
            draw = () =>
            {
                g.Children.Clear();
                double each = (bookWide - panel - 28) / 2 - 34;
                ModLine now = set.Lines.FirstOrDefault(l => l.Mod.Id() == bookMod);
                g.Children.Add(Ui.Columns(new double[] { 0, 14, 0, 14, panel }, box(ModList(true, set, each, null, null, show)), null, box(ModList(false, set, each, null, null, show)), null, box(now == null ? (UIElement)Ui.Hint("Nothing found").At(14, 14) : Ui.Scroll(ModDetail(now, set).At(16, 14, 12, 12)))));
            };
            draw();
            return g;
        }

        // One modifier on the side.
        FrameworkElement ModDetail(ModLine l, ModSet set)
        {
            Func<string, string, FrameworkElement> big = (n, of) => Ui.Col(Ui.Text(n.Length > 0 ? n : "0%", n == "no data" ? 18 : 24, null, true), Ui.Text(of, 13, Ui.Dim));
            var tags = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap };
            foreach (string s in l.Mod.Tags) tags.Inlines.Add(new Run(s + "   ") { Foreground = ModTags.Color(s) });
            return Ui.Col(Ui.Text((l.Mod.IsPrefix() ? "Prefix, " : "Suffix, ") + Book.Themes[Book.Theme(l.Mod)].ToLowerInvariant(), 13, SideColor(l.Mod.IsPrefix())), Ui.Text(l.Mod.Text, 19, null, true).At(0, 2, 0, 4), tags,
                l.Why.Length > 0 ? Ui.Text(l.Why, 14, Ui.Amber).At(0, 6) : null, l.On.Length > 0 ? Ui.Text(l.On, 14, Ui.Ember).At(0, 6) : null,
                Ui.Columns(new double[] { 0, 0 }, big(l.SidePart, l.Mod.IsPrefix() ? "of prefixes" : "of suffixes"), big(l.AllPart, "of all modifiers")).At(0, 14, 0, 12),
                TierLines(l, set, new double[] { 0.01, 0, 92, 48, 48, 44 }).At(-8, 0, -4));
        }

        // ---------- all tiers side by side ----------

        static readonly Brush Rule = Ui.Raised;

        // Lines under a fixed headline. Every line has the same columns.
        FrameworkElement Table(string key, Grid head, UIElement rows)
        {
            ScrollViewer s = Keep(key, rows);
            Action edge = () => head.Margin = new Thickness(10, 8, s.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 18 : 8, 6);
            edge(); s.ScrollChanged += delegate { edge(); };
            return Page(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Child = head }, s);
        }

        FrameworkElement TableRows(ModSet set, double[] w, Func<ModLine, int, FrameworkElement> cell)
        {
            var p = new StackPanel();
            foreach (bool prefix in new[] { true, false })
            {
                List<ModLine> l = set.Themes(prefix).SelectMany(g => g).ToList();
                if (l.Count == 0) continue;
                p.Children.Add(Ui.Text(prefix ? "Prefix" : "Suffix", 17, SideColor(prefix), true).At(10, 6, 0, 1));
                foreach (ModLine x in l)
                {
                    var cells = new UIElement[w.Length];
                    TextBlock name = LineName(x, w[0] - 8); name.ToolTip = Tip(x);
                    cells[0] = name.At(0, 0, 6);
                    cells[1] = Words(x.SidePart, 14, x.Known ? Ui.Ink : Muted, x.Known).At(0, 0, 6);
                    cells[2] = Words(x.AllPart, 13, Soft).At(0, 0, 6);
                    for (int i = 3; i < w.Length; i++) cells[i] = cell(x, i - 3);
                    p.Children.Add(new Border { BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = Ui.Columns(w, cells).At(10, 2, 8, 2) });
                }
            }
            if (p.Children.Count == 0) p.Children.Add(Ui.Hint("Nothing found").At(10, 14));
            return p;
        }

        static UIElement[] TableHead(string first, int more)
        {
            var h = new UIElement[more + 3];
            h[0] = Ui.Text(first, 13, Ui.Dim); h[1] = Num("Prefix\nSuffix %", Ui.Dim, 13).At(0, 0, 6); h[2] = Num("All %", Ui.Dim, 13).At(0, 0, 6);
            return h;
        }

        static string Broken(string roll) { return (roll.Length > 0 ? roll : "yes").Replace("-", "\u2011").Replace(" to ", "\n").Replace(" / ", "\n"); }

        FrameworkElement TierTable(ModSet set)
        {
            double name = bookWide > 1300 ? 380 : 236;
            int most = set.Lines.Select(l => l.Mod.Tiers.Count).DefaultIfEmpty(1).Max(), n = Math.Max(1, Math.Min(most, (int)((bookWide - name - 160) / 106)));
            double[] w = new[] { name, 74, 58.0 }.Concat(Enumerable.Repeat(0.0, n)).ToArray();
            UIElement[] head = TableHead("Best tier first. The small number\nis the item level it needs.", n);
            for (int i = 0; i < n; i++) head[i + 3] = Num("T" + (i + 1), Ui.Dim, 14, true);
            return Table("book-tiers", Ui.Columns(w, head), TableRows(set, w, (l, i) =>
            {
                if (i >= l.Mod.Tiers.Count) return null;
                JewelTier t = l.Mod.Tiers[i];
                bool ok = !l.Off && l.Can.Contains(i + 1), high = set.Level > 0 && t.Level > set.Level;
                int rest = i == n - 1 ? l.Mod.Tiers.Count - n : 0;
                string roll = Book.Roll(l.Mod.Text, t.Text);
                TextBlock c = Num((roll.Length > 0 ? roll : "yes").Replace("-", "\u2011"), ok ? Ui.Ink : Muted, 13);
                c.Inlines.Add(new Run("\u2002" + t.Level + (rest > 0 ? " +" + rest : "")) { FontSize = 11.5, Foreground = high ? Ui.Amber : ok ? Ui.Dim : Muted });
                c.ToolTip = t.Text + "\n" + Needs(t) + (rest > 0 ? "\n" + rest + " lower tiers are in the view List." : "");
                return c;
            }));
        }

        // ---------- which item level brings what ----------

        FrameworkElement LevelTable(ModSet set)
        {
            const int From = 65; // nobody looks for a base below this
            List<int> cuts = jewelMods.For(set.Kind).SelectMany(m => m.Tiers).Select(t => t.Level).Where(l => l >= From).Distinct().OrderBy(l => l).ToList();
            double name = bookWide > 1300 ? 340 : 216;
            int room = Math.Max(3, (int)((bookWide - name - 150) / 62)) - 1;
            if (cuts.Count > room) cuts = cuts.Skip(cuts.Count - room).ToList(); // the highest ones matter most
            int from = cuts.Count > 0 && cuts[0] > From ? cuts[0] : From, here = cuts.Where(l => l <= set.Level).DefaultIfEmpty(0).Last();
            double[] w = new[] { name, 74, 54.0 }.Concat(Enumerable.Repeat(0.0, cuts.Count + 1)).ToArray();
            UIElement[] head = TableHead("Click a level to set it. Boxes are\nnew tiers, coloured = the best.", cuts.Count + 1);
            Func<int, string, string, Button> level = (at, big, small) =>
            {
                bool on = at == here && at > 0, reach = set.Level == 0 || at <= set.Level;
                Button b = Ui.Raw(Ui.Col(Ui.Text(big, 16, reach ? Ui.Ink : Muted, true).Center(), Ui.Text(small, 12, reach ? Soft : Ui.Amber).Center()), () => bookLevelBox.Text = (at > 0 ? at : from - 1).ToString(), on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Hover, Ui.Picked, 9, 42, 0);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                System.Windows.Automation.AutomationProperties.SetName(b, "Item level " + (at > 0 ? at : from - 1));
                return b.At(1, 0, 1);
            };
            head[3] = level(0, "Lower", "under " + from);
            for (int i = 0; i < cuts.Count; i++) { int at = cuts[i]; head[i + 4] = level(at, at.ToString(), jewelMods.For(set.Kind).Sum(m => m.Tiers.Count(t => t.Level == at)) + " new"); }
            return Table("book-levels", Ui.Columns(w, head), TableRows(set, w, (l, i) =>
            {
                int at = l.Mod.Tiers.FindIndex(t => i == 0 ? t.Level < from : t.Level == cuts[i - 1]);
                if (at < 0) return null;
                JewelTier tier = l.Mod.Tiers[at];
                bool ok = !l.Off && l.Can.Contains(at + 1), best = at == 0;
                Brush c = SideColor(l.Mod.IsPrefix());
                string roll = Book.Roll(l.Mod.Text, tier.Text);
                bool wide = (bookWide - name - 150) / (cuts.Count + 1) > 118; // then the tier and both numbers of a damage range fit on one line
                TextBlock x = Ui.Text(wide ? (roll.Length > 0 ? roll : "yes").Replace("-", "\u2011") : Broken(roll), 12.5, ok ? Ui.Ink : Muted).Center();
                if (wide) x.Inlines.InsertBefore(x.Inlines.FirstInline, new Run("T" + (at + 1) + "\u2002") { FontSize = 11.5, Foreground = ok ? (best ? c : Ui.Dim) : Muted });
                if (best && ok && i == 0) x.Foreground = c;
                return new Border { Background = i == 0 ? Ui.None : !ok ? TileBack : best ? (l.Mod.IsPrefix() ? WarmBox : CoolBox) : Ui.Hover, CornerRadius = new CornerRadius(5), Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(1, 1, 1, 1), Child = x, ToolTip = "T" + (at + 1) + ": " + tier.Text + "\n" + Needs(tier) };
            }));
        }

        // ---------- essences, runes and all the other ways ----------

        FrameworkElement BookExtras(List<LibraryMod> extras)
        {
            var p = new StackPanel();
            string search = find.Trim().Length > 1 ? find : "";
            foreach (IGrouping<int, LibraryMod> g in extras.Where(e => BookSectionOf(e) == bookSection && Fits(search, e.Text, Book.Plain(e.Text), e.Name, string.Join(" ", e.Tags.ToArray()))).GroupBy(e => e.Section).OrderBy(g => g.Key))
            {
                p.Children.Add(Ui.Text(library.Sections[g.Key].Name, 16, null, true).At(0, p.Children.Count > 0 ? 12 : 0, 0, 0));
                p.Children.Add(Ui.Hint(library.Sections[g.Key].How).At(0, 0, 0, 6));
                List<LibraryMod> l = g.ToList(), a = l.Where(e => e.Affix == "prefix").ToList(), b = l.Where(e => e.Affix != "prefix").ToList();
                if (a.Count == 0 && b.All(e => e.Affix.Length == 0)) { int half = (l.Count + 1) / 2; a = l.Take(half).ToList(); b = l.Skip(half).ToList(); }
                p.Children.Add(Ui.Columns(new double[] { 0, 32, 0 }, Ui.Col(a.Select(ExtraRow).ToArray()).Top(), null, Ui.Col(b.Select(ExtraRow).ToArray()).Top()));
            }
            if (p.Children.Count == 0) p.Children.Add(Ui.Hint("Nothing found in this list."));
            return p.At(18, 8, 14, 8);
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

        UIElement ExtraRow(LibraryMod e)
        {
            bool low = app.BookLevel > 0 && e.Level > app.BookLevel;
            double room = (bookWide - 32 - 32 - 32) / 2 - 104;
            TextBlock t = OneLine(e.Text, 14, low ? Muted : Ui.Ink, room, 1, new[] { Word(e.Name, low ? Muted : Soft) }.Concat(TagOrder(e.Tags).Select(s => Word(s, low ? Ui.Quiet : ModTags.Color(s)))));
            bool prefix = e.Affix == "prefix";
            return new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 0, 0, 1), Child = Ui.Columns(new double[] { 0, 46, 58 }, t, e.Affix.Length == 0 ? null : Words(prefix ? "Prefix" : "Suffix", 13, SideColor(prefix)), Words(e.Level > 1 ? "level " + e.Level : "", 13, low ? Ui.Amber : Ui.Dim)).At(0, 2, 0, 2) };
        }
    }

    // The colours of the tags behind a modifier.
    public static class ModTags
    {
        static readonly Dictionary<string, Brush> Colors = new Dictionary<string, Brush>
        {
            { "Life", Ui.Hex("#ff7d8a") }, { "Mana", Ui.Hex("#7fa8ff") }, { "Armour", Ui.Hex("#d3b49a") }, { "Evasion", Ui.Hex("#8bd99a") }, { "Energy Shield", Ui.Hex("#86dfe0") }, { "Runic Ward", Ui.Hex("#86dfe0") }, { "Block", Ui.Hex("#d3b49a") },
            { "Attribute", Ui.Hex("#c6e06a") }, { "Damage", Ui.Hex("#f08a6c") }, { "Physical", Ui.Hex("#d9b48c") }, { "Elemental", Ui.Hex("#efc96a") }, { "Fire", Ui.Hex("#ff9152") }, { "Cold", Ui.Hex("#7cc8ff") }, { "Lightning", Ui.Hex("#ffe05c") },
            { "Chaos", Ui.Hex("#c58bff") }, { "Attack", Ui.Hex("#f0a35c") }, { "Caster", Ui.Hex("#d79bff") }, { "Minion", Ui.Hex("#f0b6cf") }, { "Speed", Ui.Hex("#5fe0b4") }, { "Critical", Ui.Hex("#d4e65a") }, { "Gem", Ui.Hex("#9fe3c4") }
        };
        static readonly Brush Rest = Ui.Hex("#d6d0d1");

        public static Brush Color(string tag) { Brush c; return Colors.TryGetValue(tag, out c) ? c : Rest; }

        public static Border Chip(string tag)
        {
            TextBlock t = Ui.Text(tag, 12, Color(tag));
            t.TextWrapping = TextWrapping.NoWrap;
            return new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 2, 4, 2), Child = t, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
