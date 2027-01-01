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
using System.Windows.Threading;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        string bookKind = "";                                        // "" = the first page
        string bookLord = "";                                        // desecrated modifiers of this lord only, "" = all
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
        }

        // A type at an item level, maybe with the item itself.
        class ModSet
        {
            public string Kind;
            public int Level;
            public GearOdds Pool;
            public List<ModLine> Lines;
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

        // A name with small coloured words and then its tags behind it. What does not fit goes on a second line, nothing is left out.
        static TextBlock OneLine(string name, double size, Brush color, IEnumerable<KeyValuePair<string, Brush>> words, IEnumerable<string> tags, bool off)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = size, Foreground = color };
            t.Inlines.Add(new Run(name));
            foreach (KeyValuePair<string, Brush> w in words) t.Inlines.Add(new Run("\u2002" + w.Key) { Foreground = w.Value, FontSize = 12 });
            bool first = true;
            foreach (string s in tags) { t.Inlines.Add(ModTags.Inline(s, off, first ? 9 : 4)); first = false; }
            return t;
        }

        static KeyValuePair<string, Brush> Word(string s, Brush b) { return new KeyValuePair<string, Brush>(s, b); }

        // The telling ones first.
        static IEnumerable<string> TagOrder(List<string> tags) { return tags.OrderBy(t => Array.IndexOf(new[] { "Elemental", "Attack", "Damage" }, t)); }

        // A modifier with what is special about it on this item, then its tags.
        static TextBlock LineName(ModLine l, bool picked = false)
        {
            var must = new List<KeyValuePair<string, Brush>>();
            if (l.On.Length > 0) must.Add(Word(l.On.Replace("On the item: ", "has "), Ui.Ember));
            if (l.Off) must.Add(Word(l.Why.Replace("Can't roll: ", "").Split(',')[0], Ui.Amber));
            return OneLine((picked ? "\u2713 " : "") + l.Name, 14, l.Off ? Muted : Ui.Ink, must, TagOrder(l.Mod.Tags), l.Off);
        }

        // A modifier as it stands on an item: the numbers bright, the words in the colour of modifiers. Two effects are two lines, everything behind it follows on the last one.
        static readonly Regex GameNumber = new Regex("\\+?(\\(-?[\\d.]+-[\\d.]+\\)|(?<![\\w.])\\d+(\\.\\d+)?)%?");
        static readonly Brush GameWords = Ui.Hex("#b7b2dc"), GameLow = Ui.Hex("#918dad");

        static TextBlock GameLine(string text, Brush words, Brush numbers)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = 14, Foreground = words, LineHeight = RowHigh, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            bool first = true;
            foreach (string part in text.Split(new[] { " / " }, StringSplitOptions.None))
            {
                if (!first) t.Inlines.Add(new LineBreak());
                first = false;
                int at = 0;
                foreach (Match m in GameNumber.Matches(part))
                {
                    if (m.Index > at) t.Inlines.Add(new Run(part.Substring(at, m.Index - at)));
                    t.Inlines.Add(new Run(m.Value.Replace("-", "\u2011")) { Foreground = numbers, FontWeight = FontWeights.Medium });
                    at = m.Index + m.Length;
                }
                if (at < part.Length) t.Inlines.Add(new Run(part.Substring(at)));
            }
            return t;
        }

        static TextBlock AddTags(TextBlock t, IEnumerable<string> tags, bool off)
        {
            bool first = true;
            foreach (string s in tags)
            {
                if (first) t.Inlines.Add(new Run("  "));
                first = false;
                InlineUIContainer c = ModTags.Inline(s, off, 0);
                ((Border)c.Child).Margin = new Thickness(0, 0, 3, 0); // behind it, so that a second line begins at the edge
                t.Inlines.Add(c);
            }
            return t;
        }

        // The line of a list: its highest tier, what is special about it on this item, its tags.
        static TextBlock GameName(ModLine l, bool picked)
        {
            TextBlock t = GameLine(l.Mod.Tiers[0].Text, l.Off ? Muted : GameWords, l.Off ? Muted : Ui.Ink);
            if (picked) t.Inlines.InsertBefore(t.Inlines.FirstInline, new Run("\u2713 ") { Foreground = Ui.Ink });
            if (l.On.Length > 0) t.Inlines.Add(new Run("\u2002" + l.On.Replace("On the item: ", "has ")) { Foreground = Ui.Ember, FontSize = 12 });
            if (l.Off) t.Inlines.Add(new Run("\u2002" + l.Why.Replace("Can't roll: ", "").Split(',')[0]) { Foreground = Ui.Amber, FontSize = 12 });
            return AddTags(t, TagOrder(l.Mod.Tags), l.Off);
        }

        const double RowHigh = 20; // every line in the lists, open tiers too, with 2 above and below

        // A number in such a line: the same line height, so that it stands exactly beside the text.
        static TextBlock Cell(string s, double size, Brush color, bool bold = false) { TextBlock t = Words(s, size, color, bold); t.LineHeight = RowHigh; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; return t; }

        // every second line stands on a lighter ground, so that the eye keeps the line
        static readonly Brush LineBand = Ui.Hex("#231e20");

        static string Tip(ModLine l) { return l.Mod.Text + (l.Known && !l.Off ? "\nWeight " + l.Weight + ", " + l.AllPart + " of all" : "") + (l.Mod.Tags.Count > 0 ? "\n" + string.Join(", ", l.Mod.Tags.ToArray()) : "") + (l.Off ? "\n" + l.Why : "") + (l.On.Length > 0 ? "\n" + l.On : ""); }

        // ---------- the list: prefixes left, suffixes right, tiers open below a line ----------

        // Widths of a line: arrow or number of the tier, text with tags, item level of its highest tier, weight, % of its side. Where the room is small the weight goes, it is in the tooltip.
        static double[] ListCells(double wide) { return new double[] { 28, 0, 40, wide > 620 ? 58 : 0.01, 64 }; }

        static TextBlock Num(string s, Brush color, double size = 14, bool bold = false)
        {
            TextBlock t = Ui.Text(s, size, color, bold);
            t.HorizontalAlignment = HorizontalAlignment.Right; t.TextAlignment = TextAlignment.Right;
            return t.At(6);
        }

        static TextBlock Words(string s, double size, Brush color, bool bold = false) { TextBlock t = Num(s, color, size, bold); t.TextWrapping = TextWrapping.NoWrap; return t; }

        // The name, its tags, and what is special about it on this item.
        static TextBlock NameOf(string name, List<string> tags, bool off, string extra, string why, double size = 15)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = size, Foreground = off ? Muted : Ui.Ink };
            t.Inlines.Add(new Run(name));
            Action<string, Brush> small = (s, c) => t.Inlines.Add(new Run(s) { Foreground = c, FontSize = 12.5 });
            if (tags.Count > 0) t.Inlines.Add(new LineBreak());
            foreach (string s in tags) t.Inlines.Add(ModTags.Inline(s, off, s == tags[0] ? 0 : 4));
            if (extra.Length > 0) { t.Inlines.Add(new LineBreak()); small(extra, Ui.Ember); }
            if (why.Length > 0) { t.Inlines.Add(new LineBreak()); small(why, Ui.Amber); }
            return t;
        }

        // One side with its headline. pick = null: a click opens the tiers, or shows them on the side. Otherwise it picks, and the arrow opens the tiers.
        FrameworkElement ModList(bool prefix, ModSet set, double wide, Func<JewelMod, bool> isOn, Action<JewelMod> pick, Action<JewelMod> show)
        {
            string side = prefix ? "Prefix" : "Suffix";
            double[] w = ListCells(wide);
            double before = pick != null ? 46 : 12; // the arrows stand before the lines
            if (pick != null || show != null) w[0] = 0.01;
            TextBlock title = Ui.Text(side, 18, SideColor(prefix), true);
            title.Inlines.Add(new Run("\u2002" + set.Lines.Count(l => l.Mod.IsPrefix() == prefix)) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Ui.Dim });
            Grid head = Ui.Columns(w, null, title, Words("Level", 13, Ui.Dim), w[3] < 1 ? null : Words("Weight", 13, Ui.Dim), Words(side + " %", 13, Ui.Dim));
            string[] tips = { "", "", "The item level that the highest tier needs. Open a line for the other tiers. Yellow: too high for this item.", "How often it comes, next to the others", "Its part of all " + (prefix ? "prefixes" : "suffixes") };
            foreach (FrameworkElement e in head.Children) e.ToolTip = tips[Grid.GetColumn(e)].Length > 0 ? tips[Grid.GetColumn(e)] : null;
            var rows = new StackPanel();
            var lines = new List<Func<UIElement>>();
            int count = 0;
            foreach (IGrouping<int, ModLine> g in set.Themes(prefix))
            {
                foreach (ModLine x in g)
                {
                    ModLine l = x;
                    bool band = count++ % 2 == 0;
                    lines.Add(() => ModRow(l, set, w, band, isOn, pick, show));
                }
            }
            ModLine any = set.Lines.FirstOrDefault(l => l.Mod.IsPrefix() == prefix && l.Side > 0);
            if (any != null && find.Length == 0) lines.Add(() => new Border
            {
                BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 5, 4, 0), Padding = new Thickness(before, 5, 12, 3),
                Child = Ui.Columns(w, null, Ui.Text("Total", 14, Ui.Dim), null, w[3] < 1 ? null : Words(Weigh(any.Side), 14, Ui.Dim), Words("100%", 14, Ui.Dim))
            });
            FillRows(rows, "mods-" + side, 24, lines);
            if (rows.Children.Count == 0) rows.Children.Add(Ui.Hint(find.Length > 0 ? "Nothing found on this side." : "None").At(10, 14));
            ScrollViewer s = Keep("mods-" + side, rows.At(0, 3, 0, 4));
            Action edge = () => head.Margin = new Thickness(before, 6, s.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 26 : 16, 4);
            edge(); s.ScrollChanged += delegate { edge(); };
            return Page(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Child = head }, s);
        }

        FrameworkElement ModRow(ModLine l, ModSet set, double[] w, bool band, Func<JewelMod, bool> isOn, Action<JewelMod> pick, Action<JewelMod> show)
        {
            string key = l.Mod.Id();
            bool picked = isOn != null && isOn(l.Mod), chosen = show != null && bookMod == key;
            Brush color = SideColor(l.Mod.IsPrefix());
            var arrow = new RotateTransform(0, 8, 8);
            var turn = new Grid { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = arrow };
            turn.Children.Add(Ui.Line(Ui.Next, 16, Ui.Dim));
            TextBlock chance = Cell(l.SidePart, l.Known ? 14 : 13, l.Known && !l.Off ? Ui.Ink : Muted, l.Known);
            JewelTier t1 = l.Mod.Tiers[0];
            TextBlock first = Cell(t1.Level.ToString(), 14, set.Level > 0 && t1.Level > set.Level ? Ui.Amber : l.Off ? Muted : Soft);
            first.ToolTip = "T1 needs " + Needs(t1) + (set.Level > 0 && t1.Level > set.Level ? ", too high for this item" : "");
            Grid box = Ui.Columns(w, pick != null || show != null ? null : turn, GameName(l, picked).At(0, 0, 4), first, w[3] < 1 ? null : Cell(l.Weight, 14, Ui.Dim), chance);
            chance.ToolTip = !l.Known && !l.Off ? "Nobody has published a weight for all of its tiers." : l.Borrowed && !l.Off ? "An estimate, taken from a similar item type or modifier" : null;
            var edge = new Border { BorderBrush = Ui.None, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(7, 0, 10, 0), Child = box };
            var tiers = new ContentControl { Focusable = false };
            Button b = null;
            Brush rest = band ? LineBand : Ui.None;
            Action see = () =>
            {
                bool open = show == null && modsOpen.Contains(key);
                tiers.Content = open ? TierLines(l, set, new[] { 28, 0, w[2], w[3], w[4] }, pick != null ? 13 : 9) : null;
                arrow.Angle = open ? 90 : 0;
                edge.BorderBrush = open || chosen ? color : Ui.None;
                if (b != null) b.Background = open || chosen || picked ? Ui.Hover : rest;
            };
            Action flip = () => { if (!modsOpen.Remove(key)) modsOpen.Add(key); see(); };
            b = Ui.Raw(edge, () => { if (pick != null) { if (!l.Off || picked) pick(l.Mod); } else if (show != null) show(l.Mod); else flip(); }, rest, Ui.Hover, Ui.Picked, 3, 24, 0);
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

        // Every tier in the same columns as its line, its number under the arrow. Tiers that can't come are muted.
        FrameworkElement TierLines(ModLine l, ModSet set, double[] w, double indent = 9)
        {
            var p = new StackPanel();
            for (int i = 0; i < l.Mod.Tiers.Count; i++)
            {
                JewelTier t = l.Mod.Tiers[i];
                double x = library.Weight(set.Kind, l.Mod, i + 1);
                bool comes = !l.Off && l.Can.Contains(i + 1), high = set.Level > 0 && t.Level > set.Level;
                string mark = x < 0 ? "~" : "";
                TextBlock tier = Cell("T" + (i + 1), 12, comes ? Ui.Dim : Muted); tier.HorizontalAlignment = HorizontalAlignment.Left; tier.Margin = new Thickness(0);
                Grid line = Ui.Columns(w, tier, GameLine(t.Text, comes ? GameLow : Muted, comes ? Ui.Ink : Muted).At(0, 0, 4), Cell(t.Level.ToString(), 14, high ? Ui.Amber : comes ? Soft : Muted),
                    w[3] < 1 ? null : Cell(x == 0 ? "" : mark + Weigh(x), 14, Ui.Dim), Cell(comes && x != 0 ? mark + Book.Percent(Math.Abs(x) / l.Side) : comes ? "no data" : "", comes && x == 0 ? 13 : 14, comes && x != 0 ? Soft : Muted));
                line.ToolTip = (t.Name.Length > 0 ? "\"" + t.Name + "\", " : "") + Needs(t) + (x != 0 ? "\nWeight " + mark + Weigh(x) + (comes ? ", " + mark + Book.Percent(Math.Abs(x) / l.All) + " of all" : "") : "");
                p.Children.Add(new Border { Padding = new Thickness(indent, 2, 12, 2), Child = line });
            }
            FrameworkElement ways = AlsoFrom(l.Mod, set.Kind);
            if (ways != null) p.Children.Add(ways.At((w[0] < 1 ? 0 : w[0]) + indent, 2, 12, 1));
            return new Border { BorderBrush = SideColor(l.Mod.IsPrefix()), BorderThickness = new Thickness(3, 0, 0, 0), Background = Ui.Bg, Child = p };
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
            }).Renews();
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

        static readonly Dictionary<string, string> Lights = new Dictionary<string, string> { { "Str", "c43a26" }, { "Dex", "349654" }, { "Int", "3e68d6" }, { "Jewellery", "c48c30" }, { "Off-hand", "787080" }, { "One-handed", "b0402c" }, { "Two-handed", "b0402c" } };

        // The shared background: flat angled planes like a cut gem, in the given colours from left to right. seed = which cut, so that neighbours differ.
        static readonly Dictionary<string, Brush> Cuts = new Dictionary<string, Brush>();

        static Brush Planes(string[] colors, int seed)
        {
            string key = string.Join(" ", colors) + " " + seed;
            Brush made;
            if (Cuts.TryGetValue(key, out made)) return made;
            const int Across = 7, Down = 6;
            const double W = 4, H = 3; // the seen part goes from 0,0 to W,H
            var r = new Random(1000 + seed);
            var p = new Point[Across, Down];
            for (int x = 0; x < Across; x++) for (int y = 0; y < Down; y++) p[x, y] = new Point(x - 1 + r.NextDouble() * 0.76 - 0.38, y - 1 + r.NextDouble() * 0.76 - 0.38);
            Color[] c = colors.Select(x => (Color)ColorConverter.ConvertFromString("#" + x)).ToArray();
            var all = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, W, H)) };
            Action<Point, Point, Point> plane = (k, l, m) =>
            {
                double cx = (k.X + l.X + m.X) / 3 / W, cy = (k.Y + l.Y + m.Y) / 3 / H;
                double light = Math.Pow(0.1 + 0.9 * r.NextDouble(), 1.4) * Math.Exp(-Math.Pow((cx - 0.55) / 0.6, 2) - Math.Pow((cy - 0.45) / 0.75, 2)), part = 0.02 + 0.4 * light;
                double at = Math.Max(0, Math.Min(1, (cx - 0.12) / 0.76)) * (c.Length - 1);
                int n = Math.Max(0, Math.Min(c.Length - 2, (int)at));
                Color from = c[n], to = c[Math.Min(n + 1, c.Length - 1)];
                double f = at - n;
                f = f * f * (3 - 2 * f);
                Func<double, byte, byte, double, byte> mix = (dark, u, v, more) => (byte)Math.Min(255, dark + (u * (1 - f) + v * f) * part + more);
                Func<double, SolidColorBrush> shade = more => new SolidColorBrush(Color.FromRgb(mix(18, from.R, to.R, more), mix(16, from.G, to.G, more), mix(17.5, from.B, to.B, more)));
                var shape = new StreamGeometry();
                using (StreamGeometryContext g = shape.Open()) { g.BeginFigure(k, true, true); g.LineTo(l, true, true); g.LineTo(m, true, true); }
                all.Children.Add(new GeometryDrawing(shade(0), new Pen(shade(16 * light), 0.012) { LineJoin = PenLineJoin.Round }, shape)); // the edge catches a little light
            };
            for (int x = 0; x + 1 < Across; x++)
                for (int y = 0; y + 1 < Down; y++)
                {
                    Point a = p[x, y], b = p[x + 1, y], d = p[x, y + 1], e = p[x + 1, y + 1];
                    if (r.Next(2) == 0) { plane(a, b, d); plane(b, e, d); } else { plane(a, b, e); plane(a, e, d); }
                }
            made = new DrawingBrush(all) { Stretch = Stretch.UniformToFill, Viewbox = new Rect(0, 0, W, H), ViewboxUnits = BrushMappingMode.Absolute };
            made.Freeze();
            return Cuts[key] = made;
        }

        static readonly Brush TileBack = Ui.Hex("#171415"), Shade = Shade_();
        static Brush Shade_() { var b = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#000b0a0b"), (Color)ColorConverter.ConvertFromString("#d90b0a0b"), 90); b.Freeze(); return b; }

        // A type as a picture, on planes in the colours of its attributes. name = "" for pictures in a table that says what they are.
        Button Tile(GearKind k, string name, double height, Action click)
        {
            string[] lit = k.Variant.Split(' ').Where(Lights.ContainsKey).ToArray();
            if (lit.Length == 0) lit = new[] { Lights.ContainsKey(k.Group) ? k.Group : "Off-hand" };
            var g = new Grid { Height = height };
            g.Children.Add(new Border { Background = Planes(lit.Select(l => Lights[l]).ToArray(), k.Id.Sum(x => x) % 97) });
            bool zoom = Icons.Zooms(k.Type), low = name.Length > 0;
            Image i = Icons.Gear(Book.Face(jewelMods, k.Id).Art, k.Type, height);
            i.Width = double.NaN;
            if (!zoom)
            {
                // in the middle of the room that the name leaves
                double air = height * 0.07;
                i.Height = double.NaN; i.VerticalAlignment = VerticalAlignment.Stretch;
                i.Margin = new Thickness(8, air, 8, low ? Math.Min(32, height * 0.27) : air);
            }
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

        // The headline of a section: a bar in its colour, the name, and a line that fades out.
        static FrameworkElement Section(string name, string color)
        {
            Color c = (Color)ColorConverter.ConvertFromString(color);
            var line = new LinearGradientBrush(Color.FromArgb(150, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 0); line.Freeze();
            var bar = new Border { Width = 4, Height = 20, CornerRadius = new CornerRadius(2), Background = Ui.Hex(color), HorizontalAlignment = HorizontalAlignment.Left };
            TextBlock t = Ui.Text(name, 19, null, true); t.TextWrapping = TextWrapping.NoWrap;
            var g = new Grid { Height = 26 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            t.VerticalAlignment = VerticalAlignment.Center;
            var rest = new Border { Height = 1, Background = line, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 2, 0, 0) };
            Grid.SetColumn(t, 1); Grid.SetColumn(rest, 2);
            g.Children.Add(bar); g.Children.Add(t); g.Children.Add(rest);
            return g.At(0, 0, 0, 6);
        }

        FrameworkElement BookTypes()
        {
            double a = Math.Max(56, Math.Min(104, (bookHigh - 184) / 6.7)), t = 2 * a - 5, low = Math.Max(78, Math.Min(150, a * 1.35));
            Func<GearKind, string, double, UIElement> tile = (k, name, high) => { string id = k.Id; return Tile(k, name, high, () => { string keep = find; BookType(id); find = keep; }); };
            Func<string, int, double, FrameworkElement> group = (name, columns, high) => Even(columns, jewelMods.Kinds.Where(k => k.Group == name).GroupBy(k => k.Type).OrderBy(g => g.Key == "Trap").Select(g => tile(g.First(), Book.Short(g.Key), high)));

            var armour = new List<UIElement> { new Border() };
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
            var right = Ui.Col(Section("Jewellery", "#efb955"), group("Jewellery", 3, t - 4), Section("Off-hand", "#a9a3b5").At(0, 10, 0, 6), group("Off-hand", 6, t - 4));
            return Ui.Col(Ui.Columns(new double[] { 0, bookWide > 1300 ? 48 : 28, bookWide * 0.4 }, Ui.Col(Section("Armour", "#ff7a61"), left).Top(), null, right.Top()),
                Section("One-handed weapons", "#ff7a61").At(0, 10, 0, 6), group("One-handed", 9, low), Section("Two-handed weapons", "#ff7a61").At(0, 10, 0, 6), group("Two-handed", 9, low)).At(0, 0, 8);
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
            buyBar = buying ? new ContentControl { Focusable = false } : null;
            Action<ContentControl> fill = c => { buySee.Clear(); if (buying) BuyFindAlike(); c.Content = BookBody(k, extras); BuyDrawBar(); };
            body = Sized(fill);
            Action again = () => fill(body);

            // the type, and the ones next to it
            Button buy = Ui.Raw(Ui.Row(Ui.Line(buying ? Ui.Cross : PriceIcon, 18, Ui.Ember).At(0, 0, 8), Ui.Text(buying ? "Close trade search" : "Find one to buy", 15)), () => { buying = !buying; Render(); }, Ui.Raised, Ui.Hover, Ui.Picked, 12, 38, 12);
            buy.VerticalAlignment = VerticalAlignment.Center;
            buy.ToolTip = buying ? null : "Pick modifiers and tiers, then search the trade site for them";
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
            var head = Ui.Split(Ui.Row(all, pic.At(16, 0, 12), name, buy.At(20)), near.At(16));

            // search, item level, how to see it
            bool list = bookSection < 0 && app.BookView != "tiers" && app.BookView != "levels";
            var tools = new DockPanel { LastChildFill = true };
            var right = Ui.Seg(bookSection >= 0 ? "" : list ? "list" : app.BookView, v => { app.BookView = v; bookSection = -1; Changed(); }, "list", "List", "tiers", "Tiers", "levels", "Item levels").At(12);
            if (!buying) { DockPanel.SetDock(right, Dock.Right); tools.Children.Add(right); }
            if (list && !buying)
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
            Grid first = Ui.Columns(new double[] { 0, 12, 214 }, BookSearch("Search", again), null, buying ? null : BookLevel(again));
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

            string from, note = bookSection >= 0 ? "A yellow level is too high for this item." : jewelMods.For(k.Id).Any(m => library.Weight(k.Id, m, 1) < 0) ? "~ is an estimate from similar items or modifiers. A yellow level is too high for this item." : "Prefix % and Suffix % count one side. Hover over a line for its part of all modifiers. A yellow level is too high.";
            if (bookSection >= 0 && library.Borrowed.TryGetValue(k.Id, out from)) note = "There is no list for exactly this type, so it is the one of similar items. A few may not fit.";
            return Page(Ui.Col(head.At(0, 0, 0, 6), tools.At(0, 0, 0, 7), tabs.At(0, 0, 0, 3)), WithFoot(body, Ui.Col(buyBar, BookFoot(buying ? "A faded tick counts too, because any element is allowed." : note))));
        }

        const int MaxLevel = 100;

        FrameworkElement BookLevel(Action again)
        {
            TextBox b = null;
            Action<int> step = by => b.Text = Math.Max(1, Math.Min(MaxLevel, app.BookLevel + by)).ToString();
            b = Ui.Input(app.BookLevel > 0 ? app.BookLevel.ToString() : "", s =>
            {
                int v;
                int.TryParse(s.Trim(), out v);
                if (v < 0 || v > MaxLevel || s.Trim().Length > 0 && !s.Trim().All(char.IsDigit)) { b.Text = app.BookLevel > 0 ? app.BookLevel.ToString() : ""; b.SelectAll(); return; } // not a level: the old one comes back
                if (v == app.BookLevel) return;
                app.BookLevel = v;
                again();
            }, 17, true);
            b.Width = 52; b.MaxLength = 3; b.TextAlignment = TextAlignment.Center;
            b.LostFocus += delegate { Save(); };
            // here every click selects the number, also the second one
            b.PreviewMouseLeftButtonDown += (o, e) => { if (!e.Handled && b.IsKeyboardFocusWithin) { b.SelectAll(); e.Handled = true; } };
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
            if (bookSection >= 0) return Ui.Box(Keep("book-extras-" + k.Id + bookSection + bookLord + (find.Length > 0 ? "?" : ""), BookExtras(extras)), 0, null, 16);
            string search = find.Trim().Length > 1 ? find : ""; // one letter would find nearly everything
            ModSet set = buying ? SetOf(k.Id, 0, null, null, "", search) : SetOf(k.Id, app.BookLevel, bookBase, bookItem, "", search); // another item can have what this one can't
            Func<UIElement, Border> box = e => { Border b = Ui.Box(e, 0, null, 16); b.Padding = new Thickness(6, 0, 4, 6); return b; };
            if (buying) return Ui.Columns(new double[] { 0, 14, 0 }, box(BuyList(true, set)), null, box(BuyList(false, set)));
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
            foreach (string s in l.Mod.Tags) tags.Inlines.Add(ModTags.Inline(s, false, s == l.Mod.Tags[0] ? 0 : 4));
            return Ui.Col(Ui.Text((l.Mod.IsPrefix() ? "Prefix, " : "Suffix, ") + Book.Themes[Book.Theme(l.Mod)].ToLowerInvariant(), 13, SideColor(l.Mod.IsPrefix())), Ui.Text(l.Mod.Text, 19, null, true).At(0, 2, 0, 4), tags,
                l.Why.Length > 0 ? Ui.Text(l.Why, 14, Ui.Amber).At(0, 6) : null, l.On.Length > 0 ? Ui.Text(l.On, 14, Ui.Ember).At(0, 6) : null,
                Ui.Columns(new double[] { 0, 0 }, big(l.SidePart, l.Mod.IsPrefix() ? "of prefixes" : "of suffixes"), big(l.AllPart, "of all modifiers")).At(0, 14, 0, 12),
                TierLines(l, set, new double[] { 28, 0, 34, 0.01, 50 }).At(-8, 0, -4));
        }

        // ---------- all tiers side by side ----------

        // Lines under a fixed headline. Every line has the same columns.
        FrameworkElement Table(string key, Grid head, UIElement rows)
        {
            ScrollViewer s = Keep(key, rows);
            Action edge = () => head.Margin = new Thickness(10, 8, s.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 18 : 8, 6);
            edge(); s.ScrollChanged += delegate { edge(); };
            return Page(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Child = head }, s);
        }

        FrameworkElement TableRows(string key, ModSet set, double[] w, Func<ModLine, int, FrameworkElement> cell)
        {
            var p = new StackPanel();
            var lines = new List<Func<UIElement>>();
            foreach (bool prefix in new[] { true, false })
            {
                List<ModLine> l = set.Themes(prefix).SelectMany(g => g).ToList();
                if (l.Count == 0) continue;
                bool first = prefix;
                lines.Add(() => Ui.Text(first ? "Prefix" : "Suffix", 17, SideColor(first), true).At(10, 6, 0, 1));
                lines.AddRange(l.Select((x, at) => (Func<UIElement>)(() =>
                {
                    var cells = new UIElement[w.Length];
                    TextBlock name = LineName(x); name.ToolTip = Tip(x);
                    cells[0] = name.At(0, 0, 6);
                    cells[1] = Words(x.SidePart, 14, x.Known ? Ui.Ink : Muted, x.Known).At(0, 0, 6);
                    cells[2] = Words(x.AllPart, 13, Soft).At(0, 0, 6);
                    for (int i = 3; i < w.Length; i++) cells[i] = cell(x, i - 3);
                    return new Border { Background = at % 2 == 0 ? LineBand : Ui.None, CornerRadius = new CornerRadius(6), Child = Ui.Columns(w, cells).At(10, 2, 8, 2) };
                })));
            }
            FillRows(p, key, 26, lines);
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
            return Table("book-tiers", Ui.Columns(w, head), TableRows("book-tiers", set, w, (l, i) =>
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
            return Table("book-levels", Ui.Columns(w, head), TableRows("book-levels", set, w, (l, i) =>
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
                if (g.Any(e => e.Lord().Length > 0)) { p.Children.Add(LordList(g.Key, g.ToList())); continue; }
                p.Children.Add(Ui.Text(library.Sections[g.Key].Name, 16, null, true).At(0, p.Children.Count > 0 ? 12 : 0, 0, 0));
                p.Children.Add(Ui.Hint(library.Sections[g.Key].How).At(0, 0, 0, 6));
                List<LibraryMod> l = g.ToList(), a = l.Where(e => e.Affix == "prefix").ToList(), b = l.Where(e => e.Affix != "prefix").ToList();
                if (a.Count == 0 && b.All(e => e.Affix.Length == 0)) { int half = (l.Count + 1) / 2; a = l.Take(half).ToList(); b = l.Skip(half).ToList(); }
                p.Children.Add(Ui.Columns(new double[] { 0, 32, 0 }, Ui.Col(a.Select((e, i) => ExtraRow(e, i % 2 == 0)).ToArray()).Top(), null, Ui.Col(b.Select((e, i) => ExtraRow(e, i % 2 == 0)).ToArray()).Top()));
            }
            if (p.Children.Count == 0) p.Children.Add(Ui.Hint("Nothing found in this list."));
            return p.At(18, 8, 14, 8);
        }

        // Strong colours, apart from the soft ones of the tags and of prefix and suffix.
        static readonly Dictionary<string, Brush> LordColors = new Dictionary<string, Brush> { { "Amanamu", Ui.Hex("#2fd46f") }, { "Kurgal", Ui.Hex("#ff5fa8") }, { "Ulaman", Ui.Hex("#ffbe1a") } };

        // Desecrated modifiers: the lord in a column of its own, prefixes left, suffixes right, and a choice to see one lord only.
        FrameworkElement LordList(int section, List<LibraryMod> all)
        {
            var who = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (string s in new[] { "" }.Concat(LibraryMod.Lords))
            {
                string lord = s;
                bool on = bookLord == lord;
                string say = lord.Length > 0 ? lord : "All";
                int n = all.Count(e => lord.Length == 0 || e.Lord() == lord);
                Button b = Ui.Raw(Ui.Row(lord.Length > 0 ? Ui.Dot(LordColors[lord]).At(0, 0, 7) : null, Ui.Text(say, 14, on ? Brushes.White : Soft), Ui.Text(n.ToString(), 12, Ui.Dim).At(6)), () => { bookLord = on ? "" : lord; Render(); }, on ? Ui.Picked : Ui.Raised, on ? Ui.Picked : Ui.Hover, Ui.Picked, 10, 32, 10);
                System.Windows.Automation.AutomationProperties.SetName(b, (lord.Length > 0 ? "Only " + lord : "All lords") + ", " + n + (on ? ", selected" : ""));
                who.Children.Add(b.At(5));
            }
            List<LibraryMod> l = all.Where(e => bookLord.Length == 0 || e.Lord() == bookLord).OrderBy(e => e.Lord(), StringComparer.Ordinal).ToList();
            return Ui.Col(
                Ui.Split(Ui.Col(Ui.Text(library.Sections[section].Name, 16, null, true), Ui.Hint(library.Sections[section].How)), who.At(12)).At(0, 0, 0, 4),
                Ui.Columns(new double[] { 0, 20, 0 }, LordSide(true, l).Top(), null, LordSide(false, l).Top()));
        }

        FrameworkElement LordSide(bool prefix, List<LibraryMod> all)
        {
            List<LibraryMod> l = all.Where(e => e.Affix == "prefix" == prefix).ToList();
            double[] w = { 90, 0, 44 };
            TextBlock title = Ui.Text(prefix ? "Prefix" : "Suffix", 18, SideColor(prefix), true);
            title.Inlines.Add(new Run("\u2002" + l.Count) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Ui.Dim });
            var p = new StackPanel();
            p.Children.Add(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(buying ? 8 + BuyTickWide : 8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 3), Child = Ui.Columns(w, Ui.Text("Lord", 13, Ui.Dim), title, Words("Level", 13, Ui.Dim)) });
            int count = 0;
            foreach (LibraryMod e in l)
            {
                bool low = !buying && app.BookLevel > 0 && e.Level > app.BookLevel;
                TextBlock lord = Cell(e.Lord(), 14, low ? Muted : LordColors[e.Lord()], true);
                lord.HorizontalAlignment = HorizontalAlignment.Left; lord.Margin = new Thickness(0);
                TextBlock t = AddTags(GameLine(e.Text, low ? Muted : GameWords, low ? Muted : Ui.Ink), TagOrder(e.Tags), low);
                p.Children.Add(BuyExtra(e, new Border { Background = count++ % 2 == 0 ? LineBand : Ui.None, Padding = new Thickness(8, 2, 8, 2), Child = Ui.Columns(w, lord, t, Cell(e.Level.ToString(), 14, low ? Ui.Amber : Soft)) }));
            }
            if (l.Count == 0) p.Children.Add(Ui.Hint(bookLord.Length > 0 ? "None from " + bookLord : "None").At(8, 6));
            return p;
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

        UIElement ExtraRow(LibraryMod e, bool band)
        {
            bool low = !buying && app.BookLevel > 0 && e.Level > app.BookLevel;
            TextBlock t = GameLine(e.Text, low ? Muted : GameWords, low ? Muted : Ui.Ink);
            t.Inlines.Add(new Run("\u2002" + e.Name) { Foreground = low ? Muted : Soft, FontSize = 12 });
            AddTags(t, TagOrder(e.Tags), low);
            bool prefix = e.Affix == "prefix";
            return BuyExtra(e, new Border { Background = band ? LineBand : Ui.None, Padding = new Thickness(8, 2, 8, 2), Child = Ui.Columns(new double[] { 0, 46, 58 }, t, e.Affix.Length == 0 ? null : Words(prefix ? "Prefix" : "Suffix", 13, SideColor(prefix)), Words(e.Level > 1 ? "level " + e.Level : "", 13, low ? Ui.Amber : Ui.Dim)) });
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

        static Brush Weak(Brush b, byte alpha) { Color c = ((SolidColorBrush)b).Color; var w = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, c.R, c.G, c.B)); w.Freeze(); return w; }

        // A tag as a chip in its colour, grey for a modifier that can't come.
        public static Border Chip(string tag, bool off = false)
        {
            Brush c = off ? Ui.Quiet : Color(tag);
            TextBlock t = Ui.Text(tag, 11, c);
            t.TextWrapping = TextWrapping.NoWrap;
            t.LineHeight = double.NaN; t.LineStackingStrategy = LineStackingStrategy.MaxHeight; // not those of the line around it
            return new Border { Background = Weak(c, 34), BorderBrush = Weak(c, 80), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(4, 0, 4, 1), Child = t, VerticalAlignment = VerticalAlignment.Center };
        }

        public static InlineUIContainer Inline(string tag, bool off, double before)
        {
            Border b = Chip(tag, off);
            b.Margin = new Thickness(before, 0, 0, 0);
            return new InlineUIContainer(b) { BaselineAlignment = BaselineAlignment.Center };
        }
    }
}
