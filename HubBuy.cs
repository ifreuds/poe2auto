// The trade search of the mod book: one click on a tier picks the modifier, the bar below opens the search on the trade site.
// The book itself stays as it is until "Find one to buy" is pressed. The search is made in Price.cs, with the rules of the price check.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub
    {
        bool buying;
        readonly Dictionary<string, List<PickedMod>> buyPicks = new Dictionary<string, List<PickedMod>>(); // by item type
        readonly Dictionary<string, GearBase> buyBases = new Dictionary<string, GearBase>();                // not there = any
        int buyLevel, buyTier = 2;                              // lowest item level, 0 = any; the tier of the last pick
        HashSet<string> buyAlike = new HashSet<string>();       // modifiers that count too, because any element is allowed
        readonly List<Action> buySee = new List<Action>();      // the lines on the page
        ContentControl buyBar;

        const int BuyTiers = 5;                                 // nobody looks for a lower one by its number, "Any" has them all
        static readonly Brush TierBack = Ui.Hex("#2b2628"), TierLit = Ui.Hex("#6d2a20"), TierLitInk = Ui.Hex("#ffd9d1"), TickLit = Ui.Hex("#5a2a23");

        List<PickedMod> BuyNow()
        {
            List<PickedMod> l;
            if (!buyPicks.TryGetValue(bookKind, out l)) buyPicks[bookKind] = l = new List<PickedMod>();
            return l;
        }
        GearBase BuyBase() { GearBase b; return buyBases.TryGetValue(bookKind, out b) ? b : null; }

        PriceSearch BuySearch() { return PriceSearch.Of(jewelMods.Kind(bookKind), BuyNow(), !app.BookExact, BuyBase(), buyLevel, jewelMods, tradeStats); }

        void BuyFindAlike()
        {
            var own = new HashSet<string>(BuyNow().Select(p => p.Id()));
            buyAlike = new HashSet<string>(BuySearch().Rows.Where(r => r.Similar).SelectMany(r => r.Family).Select(m => m.Id()).Where(id => !own.Contains(id)));
        }

        void BuyChanged()
        {
            BuyFindAlike();
            foreach (Action see in buySee.ToList()) see();
            BuyDrawBar();
        }

        // tier: 0 = any roll, -1 = a click on the line itself
        void BuyPick(JewelMod m, int tier)
        {
            List<PickedMod> l = BuyNow();
            PickedMod p = l.FirstOrDefault(x => x.Id() == m.Id());
            if (p != null && (tier < 0 || p.Tier == tier)) l.Remove(p);
            else
            {
                if (p == null) l.Add(p = new PickedMod { Mod = m });
                p.Tier = tier < 0 ? Math.Min(buyTier, m.Tiers.Count) : tier;
                if (tier > 0) buyTier = tier;
            }
            BuyChanged();
        }

        // ---------- the lists ----------

        static Border BuyTick(out Action<bool, bool> set)
        {
            FrameworkElement mark = Ui.Line(Ui.Check, 12, Brushes.White);
            var t = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(5), Child = mark, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            set = (on, too) => { t.Background = on ? Ui.Main : too ? TickLit : Ui.Track; mark.Visibility = on || too ? Visibility.Visible : Visibility.Hidden; mark.Opacity = on ? 1 : 0.6; };
            return t;
        }

        FrameworkElement BuyList(bool prefix, ModSet set)
        {
            string side = prefix ? "Prefix" : "Suffix";
            List<ModLine> all = set.Themes(prefix).SelectMany(g => g).ToList();
            TextBlock title = Ui.Text(side, 18, SideColor(prefix), true);
            title.Inlines.Add(new Run("\u2002" + all.Count) { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Ui.Dim });
            Grid head = Ui.Columns(new double[] { 0, 150 }, title, Words("This tier or better", 13, Ui.Dim));
            var rows = new StackPanel();
            FillRows(rows, "mods-" + side, 24, all.Select((l, i) => (Func<UIElement>)(() => BuyRow(l.Mod, i % 2 == 0))).ToList());
            if (all.Count == 0) rows.Children.Add(Ui.Hint(find.Length > 0 ? "Nothing found on this side." : "None").At(10, 14));
            ScrollViewer s = Keep("mods-" + side, rows.At(0, 3, 0, 4));
            Action edge = () => head.Margin = new Thickness(38, 6, s.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 22 : 12, 4);
            edge(); s.ScrollChanged += delegate { edge(); };
            return Page(new Border { BorderBrush = Ui.Hover, BorderThickness = new Thickness(0, 0, 0, 1), Child = head }, s);
        }

        FrameworkElement BuyRow(JewelMod m, bool band)
        {
            string id = m.Id(), name = Book.Plain(m.Text);
            Brush color = SideColor(m.IsPrefix()), rest = band ? LineBand : Ui.None;
            Action<bool, bool> tick;
            Border box = BuyTick(out tick);
            var text = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            Button line = Ui.Raw(Ui.Columns(new double[] { 26, 0 }, box, text), () => BuyPick(m, -1), Ui.None, Ui.Hover, Ui.Picked, 3, 24, 5);
            line.HorizontalAlignment = HorizontalAlignment.Stretch; line.HorizontalContentAlignment = HorizontalAlignment.Stretch;

            var tiers = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var paint = new List<Action<int>>();
            for (int i = 1; i <= BuyTiers + 1; i++)
            {
                int t = i > BuyTiers ? 0 : i;
                if (t > m.Tiers.Count) { tiers.Children.Add(new Border { Width = 33 }); continue; }
                TextBlock say = Ui.Text(t == 0 ? "Any" : "T" + t, 12, Ui.Dim);
                say.TextWrapping = TextWrapping.NoWrap;
                Button b = Ui.Raw(say, () => BuyPick(m, t), TierBack, Ui.MainDown, Ui.MainDown, 5, 20, 0);
                b.Width = 30; b.Height = 20;
                b.ToolTip = t == 0 ? "Any roll" : (t == 1 ? "T1: " : "T" + t + " or better: ") + m.Tiers[t - 1].Text + "\nNeeds " + Needs(m.Tiers[t - 1]);
                System.Windows.Automation.AutomationProperties.SetName(b, (t == 0 ? "Any roll of " : "T" + t + " of ") + name);
                paint.Add(now =>
                {
                    bool at = now == t, lit = now == 0 || t > 0 && t < now;
                    b.Background = at ? Ui.Main : lit ? TierLit : TierBack;
                    say.Foreground = at ? Brushes.White : lit ? TierLitInk : Ui.Dim;
                });
                tiers.Children.Add(b.At(3));
            }
            DockPanel.SetDock(tiers, Dock.Right);
            var d = new DockPanel(); d.Children.Add(tiers); d.Children.Add(line);
            var all = new Border { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(3), Child = d };
            int shown = -1;
            Action see = () =>
            {
                PickedMod p = BuyNow().FirstOrDefault(x => x.Id() == id);
                bool too = p == null && buyAlike.Contains(id);
                int of = p != null && p.Tier > 0 ? p.Tier : 1;
                if (of != shown)
                {
                    TextBlock words = GameLine(m.Tiers[of - 1].Text, GameWords, Ui.Ink);
                    text.Content = bookWide > 1400 ? AddTags(words, TagOrder(m.Tags), false) : words; // the buttons need the room in a small window
                    shown = of;
                }
                tick(p != null, too);
                all.BorderBrush = p != null ? color : Ui.None;
                all.Background = p != null ? Ui.Hover : rest;
                foreach (Action<int> x in paint) x(p == null ? -1 : p.Tier);
                line.ToolTip = too ? "Counts too, because any element or damage type is allowed" : m.Tags.Count > 0 ? string.Join(", ", m.Tags.ToArray()) : null;
                System.Windows.Automation.AutomationProperties.SetName(line, name + (p != null ? ", picked" : ", pick"));
            };
            see(); buySee.Add(see);
            return all.At(0, 0, 4);
        }

        const double BuyTickWide = 26;

        // A line of the other lists, like the desecrated modifiers: it has one tier, so the whole line is the button.
        UIElement BuyExtra(LibraryMod e, Border row)
        {
            if (!buying) return row;
            if (e.Affix.Length == 0 || !PriceSearch.CanAsk(e.Text, jewelMods.Kind(bookKind), tradeStats)) { row.Padding = new Thickness(row.Padding.Left + BuyTickWide, row.Padding.Top, row.Padding.Right, row.Padding.Bottom); return row; }
            var pick = new PickedMod { Extra = e };
            string id = pick.Id();
            Action<bool, bool> tick;
            Border box = BuyTick(out tick);
            Brush rest = row.Background;
            row.Background = Ui.None;
            Button b = Ui.Raw(Ui.Columns(new double[] { BuyTickWide - 6, 0 }, box, row), () =>
            {
                List<PickedMod> l = BuyNow();
                if (l.RemoveAll(p => p.Id() == id) == 0) l.Add(pick);
                BuyChanged();
            }, rest, Ui.Hover, Ui.Picked, 3, 24, 4);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Action see = () =>
            {
                bool on = BuyNow().Any(p => p.Id() == id);
                tick(on, false);
                b.Background = on ? Ui.Hover : rest;
                System.Windows.Automation.AutomationProperties.SetName(b, Book.Plain(e.Text) + (on ? ", picked" : ", pick"));
            };
            see(); buySee.Add(see);
            return b;
        }

        // ---------- the bar ----------

        // "T2 Maximum Life", "2 × T3 Resistance (any element)"
        List<string> BuyWords()
        {
            var l = new List<string>();
            foreach (PickedMod p in BuyNow().OrderBy(p => !p.IsPrefix()))
            {
                string id = p.Id(), name = Book.Plain(p.Text());
                PriceRow r = p.Mod == null ? null : BuySearch().Rows.FirstOrDefault(x => x.Roll.Mod != null && x.Roll.Mod.Id() == id);
                if (r != null && r.Similar)
                {
                    name = Regex.Replace(Regex.Replace(name, "\\b" + r.Word + "\\b", "", RegexOptions.IgnoreCase), " +", " ").Trim();
                    name = char.ToUpperInvariant(name[0]) + name.Substring(1) + " (" + r.Any.ToLowerInvariant() + ")";
                }
                l.Add((p.Mod == null ? "" : p.Tier == 0 ? "Any " : "T" + p.Tier + " ") + name);
            }
            return l.GroupBy(x => x).Select(g => (g.Count() > 1 ? g.Count() + " \u00d7 " : "") + g.Key).ToList();
        }

        void BuyDrawBar()
        {
            if (buyBar == null) return;
            List<PickedMod> now = BuyNow();
            GearBase at = BuyBase();
            bool wide = bookWide > 1400;
            int pre = now.Count(p => p.IsPrefix()), suf = now.Count - pre;
            var say = new TextBlock { FontSize = 14, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = wide ? TextWrapping.Wrap : TextWrapping.NoWrap, MaxHeight = wide ? 40 : 20 };
            if (now.Count == 0) say.Inlines.Add(new Run(bookSection < 0 ? "Click a tier to pick a modifier." : "Click a modifier to pick it.") { Foreground = Ui.Dim });
            if (pre > 3 || suf > 3) say.Inlines.Add(new Run("An item has at most 3 " + (pre > 3 ? "prefixes" : "suffixes") + ".  ") { Foreground = Ui.Amber });
            bool first = true;
            foreach (string w in BuyWords())
            {
                if (!first) say.Inlines.Add(new Run("  +  ") { Foreground = Muted });
                say.Inlines.Add(new Run(w));
                first = false;
            }
            if (now.Count > 0) say.ToolTip = string.Join("\n", BuyWords().ToArray());

            FrameworkElement same = Ui.Seg(app.BookExact, v => { app.BookExact = v; Save(); BuyChanged(); }, false, "Any element", true, "Exactly these");
            same.ToolTip = "Any element: fire, cold and lightning of the same tier count as the same modifier, and so do the types of added damage.";
            same.VerticalAlignment = VerticalAlignment.Center;

            Button which = null;
            which = Ui.Raw(Ui.Row(Ui.Limit(Ui.Text(at == null ? "Any base" : at.Name, 15), 170), Ui.Line("M6,9.5 L12,15.5 L18,9.5", 16, Ui.Dim).At(7)), () => BuyBases(which), Ui.Raised, Ui.Hover, Ui.Picked, 12, 42, 12);
            which.ToolTip = at == null ? "Search one base only" : "Only " + at.Name;
            System.Windows.Automation.AutomationProperties.SetName(which, "Base: " + (at == null ? "any" : at.Name));

            TextBlock any = Ui.Text("Any", 15, Ui.Dim).Center(); any.IsHitTestVisible = false;
            TextBox level = null;
            level = Ui.Input(buyLevel > 0 ? buyLevel.ToString() : "", s =>
            {
                string digits = new string(s.Where(char.IsDigit).ToArray());
                if (digits != s) { level.Text = digits; level.CaretIndex = digits.Length; return; }
                int v;
                int.TryParse(s, out v);
                buyLevel = Math.Min(v, MaxLevel);
                any.Visibility = s.Length > 0 ? Visibility.Hidden : Visibility.Visible;
            }, 15, true);
            any.Visibility = buyLevel > 0 ? Visibility.Hidden : Visibility.Visible;
            level.Width = 52; level.Height = 42; level.MaxLength = 3; level.TextAlignment = TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(level, "Lowest item level");
            var field = new Grid(); field.Children.Add(level); field.Children.Add(any);
            var levels = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Height = 42, ToolTip = "The lowest item level of the item you want to buy. Empty = any.", Child = Ui.Row(Ui.Text("Item level", 14, Ui.Dim).At(12, 0, 2), field) };

            Button clear = Ui.Ghost("Clear", () => { now.Clear(); buyBases.Remove(bookKind); buyLevel = 0; BuyChanged(); });
            clear.MinHeight = 42;
            bool league = app.League.Length > 0;
            Button go = Ui.Primary(league ? "Search trade site" : "Choose your league first", () => { if (league) OpenLink(TradeSite.Link(app.League, BuySearch().Query())); else { settingsAt = "league"; Go("settings"); } });
            go.MinHeight = 42; go.IsEnabled = !league || now.Count > 0 || at != null;
            foreach (FrameworkElement e in new FrameworkElement[] { which, clear, go }) e.VerticalAlignment = VerticalAlignment.Center;

            FrameworkElement right = Ui.Row(same, which.At(10), levels.At(8), clear.At(4, 0, 6), go);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            buyBar.Content = new Border
            {
                Background = Ui.Panel, BorderBrush = Ui.Picked, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 0, 9, 0), Margin = new Thickness(0, 10, 0, 0), Height = wide ? 62 : 86,
                Child = wide ? (UIElement)Ui.Split(say, right.At(16)) : Ui.Col(say.At(0, 8, 0, 3), right)
            };
        }

        void BuyBases(Button at)
        {
            var pop = new Popup { PlacementTarget = at, Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true, VerticalOffset = -6 };
            var l = new StackPanel();
            Action<GearBase> add = b =>
            {
                GearBase of = b;
                TextBlock name = Ui.Text(b == null ? "Any base" : b.Name, 15, BuyBase() == b ? Ui.Ember : Ui.Ink);
                name.TextWrapping = TextWrapping.NoWrap;
                Button x = Ui.Raw(Ui.Columns(new double[] { 0, 60 }, name, b == null ? null : Words("level " + b.Level, 13, Ui.Dim)), () =>
                {
                    pop.IsOpen = false;
                    if (of == null) buyBases.Remove(bookKind); else buyBases[bookKind] = of;
                    BuyDrawBar();
                }, Ui.None, Ui.Hover, Ui.Picked, 8, 32, 10);
                x.HorizontalAlignment = HorizontalAlignment.Stretch; x.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                if (b != null && b.Implicit.Length > 0) x.ToolTip = b.Implicit;
                l.Children.Add(x);
            };
            add(null);
            foreach (GearBase b in jewelMods.Bases(bookKind).OrderByDescending(b => b.Level).ThenBy(b => b.Name, StringComparer.Ordinal)) add(b);
            ScrollViewer s = Ui.Scroll(l);
            s.MaxHeight = 380;
            pop.Child = new Border { Background = Ui.Raised, BorderBrush = Ui.Picked, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Width = 300, Child = s, Resources = Ui.Shared() };
            TextElement.SetFontFamily(pop.Child, Ui.Font);
            pop.IsOpen = true;
        }

        // Part of the check on Windows: picks like a player and looks at the search.
        void CheckBuying(Action<string> take)
        {
            Action<bool, string> must = (ok, what) => { if (!ok) throw new Exception("trade search in the mod book: " + what); };
            Func<string> json = () => new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(BuySearch().Query());
            string league = app.League;
            app.League = "Standard"; bookKind = "Ring"; bookSection = -1; bookItem = null; bookBase = null; Render();
            Press(this, "Find one to buy"); take("68-buy-empty");
            Press(this, "T2 of Maximum Life"); Press(this, "T2 of Adds Physical Damage to Attacks"); Press(this, "T3 of Fire Resistance"); Press(this, "Cold Resistance, pick");
            must(BuyNow().Count == 4 && BuyNow().Last().Tier == 3, "a click on the line does not take the last tier");
            must(buyAlike.Contains("suffix: +#% to Lightning Resistance"), "lightning does not count for any element");
            must(json().Contains("\"value\":{\"min\":2}") && json().Contains("accessory.ring"), "two resistances: " + json());
            take("68-buy-ring");
            Press(this, "Exactly these"); must(!json().Contains("count") && buyAlike.Count == 0, "exactly these: " + json()); Press(this, "Any element");
            UpdateLayout();
            TextBox box = Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Lowest item level");
            box.Text = "8a0"; must(buyLevel == 80 && json().Contains("\"ilvl\":{\"min\":80}"), "item level: " + json());
            Press(this, "T2 of Maximum Life"); must(BuyNow().Count == 3, "the same tier again does not take it away");
            Press(this, "Any roll of Maximum Life");
            buyBases["Ring"] = jewelMods.Base("Sapphire Ring"); BuyDrawBar(); must(json().Contains("\"type\":\"Sapphire Ring\""), "base: " + json());
            root.Width = 1920; root.Height = 1010; take("68-buy-ring-big");
            bookKind = "Body armour Str Dex"; Render(); Press(this, "T1 of Maximum Life"); take("68-buy-body-big");
            must(json().Contains("armour.chest") && json().Contains("\"ar\":{\"min\":1}") && json().Contains("\"ev\":{\"min\":1}"), "body armour: " + json());
            bookKind = "Amulet"; bookSection = library.Sections.FindIndex(s => s.Name == "Desecrated"); Render(); UpdateLayout();
            Button lord = Buttons(this).First(b => System.Windows.Automation.AutomationProperties.GetName(b).EndsWith(", pick"));
            lord.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); must(BuyNow().Count == 1 && json().Contains("stat_"), "a desecrated modifier: " + json());
            take("68-buy-desecrated-big");
            root.Width = MenuWidth + PageWidth; root.Height = 740; take("68-buy-desecrated");
            bookSection = -1; root.Width = FoldedWidth + SmallPage; root.Height = 600; bookKind = "Ring"; take("68-buy-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            Render(); Press(this, "Close trade search"); must(!buying, "it does not close");
            buyPicks.Clear(); buyBases.Clear(); buyLevel = 0; app.League = league;
        }
    }
}
