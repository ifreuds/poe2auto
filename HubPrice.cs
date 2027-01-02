// Price check in the hub: a key (F10) reads the item under the mouse, a small window shows its modifiers,
// and one click opens the search in the browser. The search itself is in Price.cs.
// Things from the currency exchange show their price at once.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Rect_ = System.Drawing.Rectangle;

namespace AutoCraft
{
    // A small window over the game, next to the mouse. Esc closes it.
    public class OverGame : Window
    {
        protected readonly Border box;
        protected readonly ScrollViewer list;
        readonly Rect_ screen;
        readonly System.Drawing.Point mouse;

        public OverGame(Rect_ screen, System.Drawing.Point mouse, double width)
        {
            this.screen = screen; this.mouse = mouse;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = "AutoCraft price check"; Resources = Ui.Shared();
            FontFamily = Ui.Font; FontSize = 14; Foreground = Ui.Ink; UseLayoutRounding = true;
            SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual;
            Left = screen.Left; Top = screen.Top;
            list = Ui.Scroll(null);
            box = new Border { Width = width, Background = Ui.Panel, CornerRadius = new CornerRadius(16), BorderBrush = Ui.Track, BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 12, 12) };
            Content = box;
            PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            box.MouseLeftButtonDown += (o, e) => { if (!OnPage && e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };
            Loaded += delegate { Place(); };
        }

        // Next to the mouse, on the side with more room, and never over the edge of the screen. In real pixels.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.RECT r;
            if (h == IntPtr.Zero) return;
            PresentationSource s = PresentationSource.FromVisual(this);
            double scale = s != null && s.CompositionTarget != null ? s.CompositionTarget.TransformToDevice.M22 : 1;
            list.MaxHeight = Math.Max(160, screen.Height / scale - 340);
            UpdateLayout();
            if (!Win32.GetWindowRect(h, out r)) return;
            int w = r.Right - r.Left, high = r.Bottom - r.Top, gap = 40;
            int x = mouse.X - screen.Left > screen.Width / 2 ? mouse.X - gap - w : mouse.X + gap, y = mouse.Y - high / 2;
            x = Math.Max(screen.Left + 8, Math.Min(x, screen.Right - w - 8));
            y = Math.Max(screen.Top + 8, Math.Min(y, screen.Bottom - high - 100)); // room for the price row that comes later
            Win32.SetWindowPos(h, IntPtr.Zero, x, Math.Max(screen.Top + 8, y), 0, 0, 0x1 | 0x4 | 0x10);
        }

        // Its content, to show it on a page of the hub instead of over the game.
        public bool OnPage;
        public FrameworkElement TakeOut()
        {
            OnPage = true;
            Content = null;
            var was = box.Parent as Decorator;
            if (was != null) was.Child = null;
            return box;
        }

        protected FrameworkElement Head(string name, string under)
        {
            if (OnPage) return Ui.Col(Ui.Text(name, 16, null, true), Ui.Text(under, 12, Ui.Dim)).At(6, 4, 0, 8);
            Button x = Ui.Icon(Ui.Cross, "Close (Esc)", Close);
            x.Width = 34; x.MinHeight = 34;
            return Ui.Split(Ui.Col(Ui.Text(name, 16, null, true), Ui.Text(under, 12, Ui.Dim)), x.Top()).At(6, 0, 0, 6);
        }
    }

    // Something from the currency exchange: its price is known, so there is nothing to search.
    public class ExchangeWindow : OverGame
    {
        public ExchangeWindow(MarketLeague l, MarketItem i, int count, string unit, Rect_ screen, System.Drawing.Point mouse) : base(screen, mouse, 320)
        {
            var q = new Quote(l, i, unit);
            var p = Ui.Col(Head(i.Name, "Currency exchange, " + l.Name));
            p.Children.Add(Ui.Row(Ui.Text(q.Price, 24, null, true), q.Moved.Length > 0 ? Ui.Text(q.Moved + " in 24 hours", 12, Ui.Dim).At(10, 6) : null).At(6, 0, 0, 6));
            Action<string, string> line = (a, b) => p.Children.Add(Ui.Split(Ui.Text(a, 14, Ui.Dim), Ui.Text(b, 14, null, true)).At(6, 2, 6, 2));
            if (count > 1) line("This stack of " + count.ToString("#,0", CultureInfo.InvariantCulture), MarketList.Number(q.Now * count) + MarketList.After(unit));
            foreach (string u in MarketList.Units.Where(u => u != unit)) line("In " + u, new Quote(l, i, u).Price);
            line("Traded in 24 hours", MarketList.Volume(i));
            if (i.Unsure) p.Children.Add(Ui.Text("Few trades, so the price can be off.", 12, Ui.Amber).At(6, 4));
            box.Child = p;
        }
    }

    // An unidentified unique: the game shows only its base, so the player picks the one that looks the same.
    public class UniquesWindow : OverGame
    {
        public UniquesWindow(MarketLeague l, List<MarketItem> can, string on, string unit, Action<MarketItem> pick, Rect_ screen, System.Drawing.Point mouse) : base(screen, mouse, 440)
        {
            var p = Ui.Col(Head("Which " + on + " is it?", "Unidentified unique. Click the picture that looks the same to open its trade search."));
            var rows = new StackPanel();
            foreach (MarketItem i in can)
            {
                MarketItem one = i;
                FrameworkElement price = Ui.Text(new Quote(l, i, unit).Price, 15, null, true);
                price.VerticalAlignment = VerticalAlignment.Center;
                FrameworkElement name = Ui.Col(Ui.Text(i.Name, 15, null, true), Ui.Text(MarketList.Volume(i), 12, i.Unsure ? Ui.Amber : Ui.Dim));
                name.VerticalAlignment = VerticalAlignment.Center;
                Button b = Ui.Raw(Ui.Split(Ui.Columns(new double[] { 76, 0 }, Picture(i, 56), name), price.At(8)), () => pick(one), Ui.Raised, Ui.Hover, Ui.Picked, 12, 68, 10);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                System.Windows.Automation.AutomationProperties.SetName(b, i.Name);
                rows.Children.Add(b.At(0, 0, 0, 6));
            }
            list.Content = rows;
            p.Children.Add(list);
            p.Children.Add(Ui.Text("Asking prices from poe.ninja", 12, Ui.Dim).At(6, 2));
            p.Children.Add(Ui.Ghost("None of these", () => pick(null)).At(0, 4));
            box.Child = p;
        }

        internal static FrameworkElement Picture(MarketItem i, double height)
        {
            Image pic = Icons.Art(i.Art, height);
            pic.MaxWidth = 64; pic.HorizontalAlignment = HorizontalAlignment.Center; pic.VerticalAlignment = VerticalAlignment.Center;
            return new Border { Width = 64, Height = height, Child = pic, HorizontalAlignment = HorizontalAlignment.Left };
        }
    }

    // The search window. Everything it changes is in the PriceSearch, so it can be drawn again at any time.
    // Each modifier is one line: what it is on the left, all its choices on the right.
    public class PriceWindow : OverGame
    {
        public readonly PriceSearch Search;
        public Func<string> League = () => "";
        public Func<PriceNote> Last = () => null;
        public Func<string> Market = () => "";           // what the price list says about it
        public Action Open = () => { }, PickLeague = () => { };
        public Action<PriceRow> Chose = r => { };       // exact or similar was changed
        public Action ChoseTotal = () => { };           // total or single resistances, with or without the implicit
        public Action<double, string> Keep = (price, coin) => { };
        public bool Opened;
        public MarketItem Picked;                        // an unidentified unique: which one it is
        public Action NotThis;                           // it is another one after all
        string coin = "divine", typed = "";

        public PriceWindow(PriceSearch search, Rect_ screen, System.Drawing.Point mouse) : base(screen, mouse, 520)
        {
            Search = search;
            Draw();
        }

        static string Say(double v) { return v <= 0 ? "" : v.ToString("0.##", CultureInfo.InvariantCulture); }
        internal static double Number(string s) { double v; return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0; }

        public void Draw()
        {
            JewelItem it = Search.Item;
            var p = Ui.Col(Head(it.Name.Length > 0 ? it.Name : it.Base, (it.Name.Length > 0 ? it.Base + ", " : "") + (it.Level > 0 ? "item level " + it.Level : it.Rarity.ToLowerInvariant())));
            if (Search.Rows.Count > 0 || Search.Total != null || Search.Values.Count > 0)
            {
                if (Picked != null) p.Children.Add(Which());
                if (Search.Unidentified && !Search.Other) { }
                else if (Search.Unique)
                {
                    if (Search.Rows.Count(r => r.HasNumber) > 1) p.Children.Add(Ui.Split(Ui.Text("Set all to at least", 13, Ui.Dim).At(6), Small(AllWay(), v => { foreach (PriceRow r in Search.Rows) r.Set(v); Draw(); }, PriceSearch.ThisRoll, "This roll", PriceSearch.AnyRoll, "Any roll")).At(0, 0, 0, 4));
                }
                else if (!Search.Other) p.Children.Add(Ui.Split(Ui.Text("Set all to at least", 13, Ui.Dim).At(6), Small(AllWay(), v => { Search.SetAll(v); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 tier lower", PriceSearch.ThisRoll, "This roll", PriceSearch.AnyRoll, "Any roll")).At(0, 0, 0, 4));
                else if (Search.Rows.Count > 0) p.Children.Add(Ui.Split(Ui.Text("Set all to at least", 13, Ui.Dim).At(6), Small(AllWay(), v => { foreach (PriceRow r in Search.Rows) r.Set(v); Draw(); }, PriceSearch.ThisTier, "Lowest of the tier", PriceSearch.ThisRoll, "This roll", PriceSearch.AnyRoll, "Any roll")).At(0, 0, 0, 4));
                var rows = new StackPanel();
                if (Search.Values.Count > 0)
                {
                    foreach (PriceValue v in Search.Values.Where(x => !x.Exactly)) rows.Children.Add(Value(v));
                    if (Search.Values.Any(v => !v.Plain)) rows.Children.Add(Ui.Text("Counted at 20% quality, without runes.", 12, Ui.Dim).At(38, 0, 0, 4));
                }
                foreach (PriceValue v in Search.Values.Where(x => x.Exactly)) rows.Children.Add(Value(v));
                if (Search.Total != null && (Search.AsTotal || Search.Total.From.Count > 0)) rows.Children.Add(Resistances());
                foreach (PriceRow r in Search.Rows.Where(x => !Search.InTotal(x))) rows.Children.Add(Row(r));
                list.Content = null;
                var was = list.Parent as Panel;
                if (was != null) was.Children.Remove(list);
                if (OnPage) p.Children.Add(rows); // the page scrolls
                else { list.Content = rows; p.Children.Add(list); }
            }
            else if (Picked != null) p.Children.Add(Which());
            else p.Children.Add(Ui.Text(Search.Unique && it.Name.Length == 0 ? "The price list has no name for it, so every unique " + Search.BaseName + " is searched." : Search.Unique ? "Searched by its name. No modifier of it was found that differs from copy to copy." : "This item has no modifiers to search for.", 14, Ui.Dim).At(6, 0, 0, 6));
            if (Search.Unknown > 0) p.Children.Add(Ui.Text(Search.Unknown == 1 ? "1 modifier is left out: the trade site has no filter for it, or it is not revealed." : Search.Unknown + " modifiers are left out: the trade site has no filter for them, or they are not revealed.", 12, Ui.Dim).At(6, 4));
            if (Search.AnyBase && Search.BaseName.Length > 0)
                p.Children.Add(Ui.Row(Ui.Text("Base", 13, Ui.Dim).At(6, 0, 10), Small(Search.SameBase, v => { Search.SameBase = v; Draw(); }, false, "Any " + Kind(it.ItemClass), true, Search.BaseName)).At(0, 6));
            if (Search.HasQuality)
                p.Children.Add(Ui.Row(Ui.Text("Catalyst quality", 13, Ui.Dim).At(6, 0, 10), Small(Search.WithQuality, v => { Search.SetQuality(v); Draw(); }, true, "Counted", false, "Left out")).At(0, 6));
            if (Search.CanCorrupt)
                p.Children.Add(Ui.Row(Ui.Text("Corrupted", 13, Ui.Dim).At(6, 0, 10), Small(Search.SameCorrupted, v => { Search.SameCorrupted = v; Draw(); }, true, it.Corrupted ? "Yes, like this one" : "No, like this one", false, "Any")).At(0, 6));
            if (Search.Unidentified)
                p.Children.Add(Ui.Row(Ui.Text("Listings", 13, Ui.Dim).At(6, 0, 10), Small(Search.OnlyUnidentified, v => { Search.OnlyUnidentified = v; Draw(); }, true, "Only unidentified", false, "All")).At(0, 6));
            string market = Market();
            if (market.Length > 0) p.Children.Add(Ui.Text(market, 13, Ui.Dim).At(6, 6));

            string league = League();
            Button go = league.Length > 0 ? Ui.Primary("Open trade search", () => { Open(); Opened = true; Draw(); }) : Ui.Primary("Choose your league first", () => { PickLeague(); Close(); });
            go.HorizontalAlignment = HorizontalAlignment.Stretch;
            go.MinHeight = 42;
            p.Children.Add(go.At(0, 10));
            if (Opened && !OnPage)
            {
                TextBox price = Ui.Input(typed, v => typed = v);
                price.Width = 80; price.Height = 36;
                System.Windows.Automation.AutomationProperties.SetName(price, "Price you found");
                Action keep = () => { if (Number(typed) <= 0) return; Keep(Number(typed), coin); typed = ""; Draw(); };
                price.KeyDown += (o, e) => { if (e.Key == Key.Enter) keep(); };
                Button save = Ui.Second("Save", keep); save.MinHeight = 36;
                p.Children.Add(Ui.Split(Ui.Row(Ui.Text("Price found", 13, Ui.Dim).At(6, 0, 10), price, Small(coin, v => { coin = v; Draw(); }, "exalted", "ex", "chaos", "chaos", "divine", "div").At(8)), save).At(0, 8));
            }
            PriceNote last = Last();
            if (last != null) p.Children.Add(Ui.Row(Ui.Text("Your last price for this search: ", 13, Ui.Dim).At(6), Ui.Text(last.Say(), 13, null, true), Ui.Text(", " + last.Day() + (last.League == league ? "" : ", " + last.League), 13, Ui.Dim)).At(0, 8));
            box.Child = p;
        }

        FrameworkElement Which() { return Ui.Row(UniquesWindow.Picture(Picked, 72), NotThis == null ? null : Ui.Ghost("It is another one", NotThis).At(10)).At(6, 0, 0, 6); }

        // "Two Hand Swords" -> "two hand sword"
        static string Kind(string itemClass)
        {
            string s = itemClass.ToLowerInvariant();
            return s == "staves" ? "staff" : s == "quarterstaves" ? "quarterstaff" : s == "foci" ? "focus" : s == "gloves" || s == "boots" ? s : s.TrimEnd('s');
        }

        FrameworkElement Row(PriceRow r)
        {
            string tier = (r.Roll.Tier > 0 ? "T" + r.Roll.Tier + " " : "") + (r.Roll.IsPrefix ? "prefix" : "suffix");
            bool chip = r.On && r.CanFracture; // the chip says it then
            string kind = chip ? r.Roll.Kind.Replace("fractured", "").Trim() : r.Roll.Kind;
            WrapPanel note = Search.Unique ? Ui.Wrap(Ui.Text(r.Note, 12, Ui.Dim)) : Ui.Wrap(Ui.Text(r.Roll.Tier > 0 ? tier : char.ToUpperInvariant(tier[0]) + tier.Substring(1), 12, Ui.Dim), kind.Length > 0 ? Ui.Text(", " + kind, 12, kind.Contains("fractured") ? Ui.Amber : Ui.Dim) : null);
            if (r.Roll.More > 0) note.Children.Add(Ui.Text(", " + string.Join(" and ", r.Lines.Select(l => Say(Search.WithQuality ? l.Plain : l.Lifted)).ToArray()) + (Search.WithQuality ? " without quality" : " with quality"), 12, Ui.Dim));
            PriceValue inside = Search.Inside(r);
            if (inside != null) note.Children.Add(Ui.Text(", part of " + inside.Name, 12, Ui.Dim));
            else if (Search.AsElement(r)) note.Children.Add(Ui.Text(", counts for the total", 12, Ui.Dim));
            else if (r.CanFracture && r.Resist > 0 && Search.AsTotal && Search.Total != null && Search.Total.On) note.Children.Add(Ui.Text(", in the total", 12, Ui.Dim));
            if (chip) note.Children.Add(Chip("Fractured", r.OnlyFractured, "Only fractured ones", Ui.Amber, () => { r.OnlyFractured = !r.OnlyFractured; Draw(); }));
            if (r.On && r.Family.Count > 1) note.Children.Add(Chip(r.Any, r.Similar, "Off: only " + r.Word.ToLowerInvariant(), Brushes.White, () => { r.Similar = !r.Similar; Chose(r); Draw(); }));
            FrameworkElement right = null;
            if (r.On && r.HasNumber)
            {
                var quick = new Border();
                bool tiers = r.CanTier && r.Similar && r.ByTier;
                Action ways = () => quick.Child = tiers ? Small(r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisTier, "T" + r.OwnTier, PriceSearch.OneLower, "T" + r.Lower, PriceSearch.AnyRoll, "Any")
                    : r.CanTier ? Small(r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisTier, "T" + r.OwnTier, PriceSearch.OneLower, "T" + r.Lower, PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any")
                    : r.HasFloor ? Small(r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisTier, r.Roll.Tier > 0 ? "T" + r.Roll.Tier : "Low", PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any")
                    : Small(r.Way == PriceSearch.ThisTier || r.Way == PriceSearch.OneLower ? PriceSearch.ThisRoll : r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
                ways(); typedNow[r] = ways;
                right = Ui.Row(quick, Least(r));
            }
            Button left = Ticked(r.On, Search.WithQuality ? r.Roll.Seen : r.Roll.Text, () => { r.On = !r.On; Draw(); });
            return Line(r.On, left, note, right);
        }

        // A small switch behind the tier of a modifier.
        static Button Chip(string name, bool on, string tip, Brush color, Action click)
        {
            Button b = Ui.Raw(Ui.Row(on ? Ui.Line(Ui.Check, 11, color).At(0, 0, 3) : null, Ui.Text(name, 12, on ? color : Ui.Dim)), click, on ? Ui.Picked : Ui.Track, Ui.Hover, Ui.Picked, 7, 20, 7);
            b.ToolTip = tip; b.Margin = new Thickness(6, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(b, name + (on ? ", on" : ", off"));
            return b;
        }

        // Redraws only the quick choices of a modifier, so typing a number does not lose the cursor.
        readonly Dictionary<PriceRow, Action> typedNow = new Dictionary<PriceRow, Action>();

        static int WayOf(PriceRow r) { return r.Tier == r.OwnTier ? PriceSearch.ThisTier : r.Tier == r.Lower ? PriceSearch.OneLower : r.Tier == r.Roll.Mod.Tiers.Count ? PriceSearch.AnyRoll : PriceSearch.Typed; }

        // The choice that all of them have now, or none.
        int AllWay()
        {
            if (Search.Unique) { List<int> u = Search.Rows.Where(r => r.HasNumber).Select(r => r.Way).Distinct().ToList(); return u.Count == 1 ? u[0] : PriceSearch.Typed; }
            List<int> l = Search.Rows.Where(r => !Search.InTotal(r)).Select(r => r.Way).Concat(Search.Values.Where(v => !v.Plain).Select(v => v.Way)).Concat(Search.Total != null && Search.AsTotal ? new[] { Search.Total.Way } : new int[0]).Distinct().ToList();
            return l.Count == 1 ? l[0] : PriceSearch.Typed;
        }

        // Armour or damage per second, as one number.
        FrameworkElement Value(PriceValue v)
        {
            Button left = Ticked(v.On, v.Name, () => { v.On = !v.On; Draw(); });
            TextBlock note = Ui.Text(v.Same ? "Only " + v.Say() : v.Say() + (v.Name.EndsWith("chance") || v.Group == "map_filters" ? "%" : "") + " on this item" + v.Note, 12, Ui.Dim);
            if (!v.On || v.Same) return Line(v.On, left, note, null);
            var quick = new Border();
            Action ways = () => quick.Child = v.Plain ? null : Search.Unique ? Small(v.Way == PriceSearch.ThisTier ? PriceSearch.ThisRoll : v.Way, x => { v.Set(x); Draw(); }, PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any") : Small(v.Way, x => { v.Set(x); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 lower", PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
            ways();
            TextBox b = Box(v.Min, "At least, " + v.Name, x => { if (x == v.Min) return; v.Min = x; v.Way = PriceSearch.Typed; ways(); });
            return Line(true, left, note, Ui.Row(quick, b));
        }

        // Elemental resistance: one total, or each modifier by itself.
        FrameworkElement Resistances()
        {
            PriceTotal t = Search.Total;
            FrameworkElement which = Small(Search.AsTotal, v => { Search.SetTotal(v); ChoseTotal(); Draw(); }, true, "Total", false, "One by one");
            if (!Search.AsTotal) return Ui.Split(Ui.Text("Elemental resistance", 13, Ui.Dim).At(8), which).At(0, 0, 6, 3);
            Button left = Ticked(t.On, "+" + Say(t.Of(PriceSearch.ThisRoll)) + "% total resistance", () => { t.On = !t.On; Draw(); });
            TextBlock note = Ui.Text(t.From.Count == 0 ? "Only from the implicit and runes" : t.Fixed > 0 ? "Modifiers " + Say(t.Of(PriceSearch.ThisRoll) - (t.WithImplicit ? t.Fixed : 0)) + "%, implicit and runes " + Say(t.Fixed) + "%. Chaos counts double." : "Chaos counts double", 12, Ui.Dim);
            var quick = new Border();
            Action ways = () => quick.Child = Small(t.Way, v => { t.Set(v); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 lower", PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
            ways();
            TextBox b = Box(t.Min, "At least, total resistance", v => { if (v == t.Min) return; t.Min = v; ways(); });
            var all = (Border)Line(t.On, left, note, t.On ? Ui.Row(quick, b) : null);
            if (t.From.Count == 0) return all; // nothing to choose one by one
            var one = (FrameworkElement)all.Child; all.Child = null;
            all.Child = Ui.Col(one, Ui.Wrap(which.At(0, 0, 6, 0), t.On && t.Fixed > 0 ? Small(t.WithImplicit, v => { t.WithImplicit = v; if (t.Way != PriceSearch.Typed) t.Set(t.Way); ChoseTotal(); Draw(); }, true, "With implicit", false, "Without") : null).At(34, 2, 0, 2));
            return all;
        }

        // One line of the list. The whole text switches it on and off, not only the small box.
        static FrameworkElement Line(bool on, Button left, FrameworkElement note, FrameworkElement right)
        {
            if (right != null) { right.VerticalAlignment = VerticalAlignment.Center; right.Margin = new Thickness(6, 0, 0, 0); }
            return new Border { Background = on ? Ui.Raised : Ui.None, CornerRadius = new CornerRadius(10), Padding = new Thickness(2, 3, 6, 4), Margin = new Thickness(0, 0, 0, 3), Child = Ui.Split(Ui.Col(left, note.At(34)), right) };
        }

        static Button Ticked(bool on, string text, Action click)
        {
            var tick = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = on ? Ui.Main : Ui.Track, Child = on ? Ui.Line(Ui.Check, 12, Brushes.White) : null, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            Button left = Ui.Raw(Ui.Columns(new double[] { 26, 0 }, tick, Ui.Text(text, 14, on ? Ui.Ink : Ui.Dim)), click, Ui.None, Ui.Hover, Ui.Picked, 8, 24, 6);
            left.HorizontalAlignment = HorizontalAlignment.Stretch; left.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(left, text + (on ? ", on" : ", off"));
            return left;
        }

        static TextBox Box(double min, string name, Action<double> changed)
        {
            TextBox b = Ui.Input(Say(min), v => changed(Number(v)), 13, false, Ui.Panel);
            b.Width = 58; b.Height = 28; b.TextAlignment = TextAlignment.Center;
            b.ToolTip = "At least. Empty = any roll";
            b.GotKeyboardFocus += delegate { b.Dispatcher.BeginInvoke((Action)b.SelectAll); }; // type over it at once
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        static FrameworkElement Small<T>(T now, Action<T> pick, params object[] valuesAndNames)
        {
            var s = (Border)Ui.Seg(now, pick, valuesAndNames);
            s.Background = Ui.Panel;
            foreach (Button b in ((Panel)s.Child).Children) { b.MinHeight = 24; b.Padding = new Thickness(7, 0, 7, 0); ((TextBlock)b.Content).FontSize = 12.5; }
            s.Padding = new Thickness(2); s.CornerRadius = new CornerRadius(9); s.VerticalAlignment = VerticalAlignment.Center;
            return s.At(0, 0, 4, 0);
        }

        // The lowest roll or tier that is still good.
        FrameworkElement Least(PriceRow r)
        {
            if (r.Similar && r.ByTier)
            {
                int worst = r.Roll.Mod.Tiers.Count;
                Button less = Ui.Icon(Ui.Down, "Also a lower tier", () => { r.Tier = Math.Min(worst, r.Tier + 1); r.Way = WayOf(r); Draw(); }), more = Ui.Icon(Ui.Up, "Only a higher tier", () => { r.Tier = Math.Max(1, r.Tier - 1); r.Way = WayOf(r); Draw(); });
                foreach (Button b in new[] { less, more }) { b.Width = 22; b.MinHeight = 26; ((FrameworkElement)b.Content).Width = 14; ((FrameworkElement)b.Content).Height = 14; }
                less.IsEnabled = r.Tier < worst; more.IsEnabled = r.Tier > 1;
                TextBlock t = Ui.Text(r.Tier == 1 ? "T1" : "T" + r.Tier + "+", 13, null, true);
                t.Width = 28; t.ToolTip = "This tier or better"; t.TextAlignment = TextAlignment.Center;
                return Ui.Row(less, t, more);
            }
            StackPanel p = Ui.Col();
            foreach (PriceLine l in r.Lines)
            {
                PriceLine line = l;
                if (line.Value <= 0) continue; // a modifier without a number
                TextBox b = Box(line.Min, "At least, " + line.Text, v => { if (v == line.Min) return; line.Min = v; r.Way = PriceSearch.Typed; Action a; if (typedNow.TryGetValue(r, out a)) a(); });
                if (line.Same) b.ToolTip = "Exactly this number. Empty = any number";
                else if (line.Text.StartsWith("Adds ")) b.ToolTip = "At least, the middle of both numbers";
                p.Children.Add(b.At(0, p.Children.Count > 0 ? 3 : 0));
            }
            return p;
        }
    }

    public partial class Hub
    {
        TradeStats tradeStats = new TradeStats(new Dictionary<string, string>());
        List<PriceNote> priceNotes = new List<PriceNote>();
        OverGame priceWindow;

        // Reads the item under the mouse, one press = one item. The mouse stays where it is and nothing is clicked.
        void ReadUnderMouse(string key, Action<string, string, System.Drawing.Point> then)
        {
            if (running || demo || snapping) return;
            POINT c;
            if (!Native.GetCursorPos(out c)) return;
            snapping = true;
            var cfg = new WaystoneConfig();
            app.Apply(cfg, new string[0], GameScreen());
            IntPtr own = handle, second = priceWindow == null ? handle : new WindowInteropHelper(priceWindow).Handle;
            var at = new System.Drawing.Point(c.X, c.Y);
            new Thread(() =>
            {
                string text = null, problem = null, how = "";
                Inp.Humanize = false;
                try
                {
                    var game = new RealGame(cfg, () => false);
                    game.Attach(at, second, own);
                    text = game.ReadOne(at, out how);
                }
                catch (StopRun) { problem = "Hover the item in the game, then press " + key; }
                catch (Exception ex) { problem = "Could not read the item: " + ex.Message; }
                OnUi(delegate { snapping = false; LogRead(problem ?? (string.IsNullOrEmpty(text) ? "Nothing copied at " + at.X + ", " + at.Y : "Read with " + how)); then(text, problem, at); });
            }) { IsBackground = true }.Start();
        }

        // How the game answered, to find out why an item was not read. The item itself is not in it.
        void LogRead(string s)
        {
            try { System.IO.File.AppendAllText(FilePath("read.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine); } catch { }
        }

        void PriceCheck() { ReadUnderMouse(K("price"), ShowPrice); }

        void ShowPrice(string text, string problem, System.Drawing.Point at)
        {
            if (problem == null && string.IsNullOrEmpty(text)) problem = "The game copied no item. Point at it and press " + K("price") + " again";
            PriceSearch s = null;
            if (problem == null)
            {
                s = PriceSearch.Of(text, jewelMods, tradeStats, app.PriceExact, tabMods).With(tradeStats);
                MarketItem x = OnExchange(s.Item);
                if (x != null) { ShowOver(new ExchangeWindow(Prices(), x, StackItem.Parse(text).Count, Unit, System.Windows.Forms.Screen.FromPoint(at).Bounds, at)); return; }
                if (s.Unique && s.Unidentified) { ShowUnique(text, s, at); return; }
                if (!s.Known) problem = Prices() == null ? "The market prices are not loaded yet" : "No price for " + s.Item.Base + " on the exchange";
                else if (!s.Unidentified && s.Rows.Count == 0 && s.Unknown == 0 && !s.Unique && (s.Item.Rarity == "Magic" || s.Item.Rarity == "Rare")) problem = "No modifiers in the copied text";
            }
            if (problem != null) { Flash(problem, "", Ui.Amber); return; }
            ShowOver(PriceWindowFor(s, System.Windows.Forms.Screen.FromPoint(at).Bounds, at));
        }

        // The game does not say which unique it is. One possible name: that is it. More: the player picks. None: all uniques of the base.
        void ShowUnique(string text, PriceSearch s, System.Drawing.Point at)
        {
            Rect_ screen = System.Windows.Forms.Screen.FromPoint(at).Bounds;
            MarketLeague l = Prices();
            List<MarketItem> can = l == null ? new List<MarketItem>() : l.UniquesOn(s.BaseName);
            if (can.Count > 1) ShowOver(new UniquesWindow(l, can, s.BaseName, Unit, i => ShowNamed(text, i, at, true, true), screen, at));
            else ShowNamed(text, can.FirstOrDefault(), at, false, false);
        }

        // i: null = any unique of the base
        void ShowNamed(string text, MarketItem i, System.Drawing.Point at, bool open, bool more)
        {
            PriceWindow w = Named(text, i, at, more);
            if (open && app.League.Length > 0) { w.Open(); w.Opened = true; w.Draw(); }
            ShowOver(w);
        }

        PriceWindow Named(string text, MarketItem i, System.Drawing.Point at, bool more)
        {
            PriceSearch s = PriceSearch.Of(text, jewelMods, tradeStats, app.PriceExact, tabMods).With(tradeStats);
            if (i != null) { s.Item.Unidentified = true; s.Item.Name = i.Name; }
            PriceWindow w = PriceWindowFor(s, System.Windows.Forms.Screen.FromPoint(at).Bounds, at);
            w.Picked = i;
            if (more) w.NotThis = () => ShowUnique(text, s, at);
            else if (i != null) w.NotThis = () => ShowNamed(text, null, at, false, false);
            w.Draw();
            return w;
        }

        // Currency, runes, omens, uncut gems and so on. Null = it is not traded there, or the list is not loaded.
        MarketItem OnExchange(JewelItem it)
        {
            MarketLeague l = Prices();
            if (l == null || it.Name.Length > 0) return null;
            string level = System.Text.RegularExpressions.Regex.Match(it.Text, "^Level: (\\d+)", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value;
            return l.Items.FirstOrDefault(i => i.Exchange && i.Name == it.Base) ?? (level.Length > 0 ? l.Items.FirstOrDefault(i => i.Exchange && i.Name == it.Base + " (Level " + level + ")") : null);
        }

        // Uniques and tablets have an asking price in the list.
        string MarketSays(PriceSearch s)
        {
            MarketLeague l = Prices();
            if (l == null || !s.Unique && !s.Tablet) return "";
            MarketItem i = l.Items.FirstOrDefault(x => !x.Exchange && (s.Unique ? x.Kind == MarketList.Uniques && x.Name == s.Item.Name && x.Base == s.BaseName : x.Kind == MarketList.Tablets && x.Name == s.BaseName && x.Base == s.Item.Rarity));
            return i == null ? "" : (s.Unique ? s.Rows.Any(r => r.Lines.Any(x => x.Stat.Choice)) ? "Any " + s.Item.Name + ": " : "" : "Any " + s.Item.Rarity.ToLowerInvariant() + " " + s.BaseName + ": ") + "about " + new Quote(l, i, Unit).Price + " on poe.ninja, " + MarketList.Volume(i);
        }

        void ShowOver(OverGame w)
        {
            if (priceWindow != null) priceWindow.Close();
            w.Closed += delegate { if (priceWindow == w) priceWindow = null; };
            priceWindow = w;
            w.Show(); w.Activate();
        }

        PriceWindow PriceWindowFor(PriceSearch s, Rect_ screen, System.Drawing.Point at)
        {
            var w = new PriceWindow(s, screen, at);
            w.League = () => app.League;
            w.Market = () => MarketSays(s);
            w.Last = () => priceNotes.LastOrDefault(n => n.Key == s.Key());
            w.Open = () => OpenLink(TradeSite.Link(app.League, s.Query()));
            w.PickLeague = () => { settingsAt = "league"; if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Go("settings"); Activate(); };
            w.Chose = r =>
            {
                app.PriceExact.Remove(r.Group);
                if (r.Similar == r.Chaos) app.PriceExact.Add(r.Group);
                if (!demo) Save();
            };
            s.SetTotal(app.PriceTotal);
            if (s.Total != null) { s.Total.WithImplicit = app.PriceImplicit; s.Total.Set(PriceSearch.ThisTier); }
            w.ChoseTotal = () => { app.PriceTotal = s.AsTotal; if (s.Total != null) app.PriceImplicit = s.Total.WithImplicit; if (!demo) Save(); };
            w.Keep = (price, coin) =>
            {
                priceNotes.Add(new PriceNote { Time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League, Key = s.Key(), Item = (s.Item.Name.Length > 0 ? s.Item.Name + ", " : "") + (s.BaseName.Length > 0 ? s.BaseName : s.Item.Base), Asked = s.Asked(), Price = price, Coin = coin });
                SaveNotes();
            };
            w.Draw();
            return w;
        }

        void SaveNotes()
        {
            if (!demo) try { Write("price-notes.json", priceNotes); } catch (Exception ex) { Toast("Could not save the price: " + ex.Message, null, null); }
            if (page == "price") Render();
        }

        void OpenLink(string link)
        {
            if (demo) return;
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception ex) { Toast("Could not open the browser: " + ex.Message, null, null); }
        }

        const string ExampleItem = "Item Class: Boots\r\nRarity: Rare\r\nVengeance Track\r\nVaal Greaves\r\n--------\r\nArmour: 531 (augmented)\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Prefix Modifier \"x\" (Tier: 1) }\r\n98(92-100)% increased Armour\r\n{ Prefix Modifier \"x\" (Tier: 2) }\r\n+139(120-149) to maximum Life\r\n"
            + "{ Fractured Suffix Modifier \"x\" (Tier: 1) }\r\nImmune to Chill\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+26(24-27)% to Chaos Resistance\r\n";
        PriceWindow priceExample; // made once, and keeps what the player tried
        bool priceHelp;           // the example, although there are saved prices

        static readonly Brush ToolColor = Ui.Hex("#6fd0c0"); // its section on the home page has it too

        // "Ctrl+D" as two keys to press.
        static FrameworkElement KeyCap(string keys)
        {
            StackPanel p = Ui.Row();
            foreach (string k in keys.Split('+'))
            {
                if (p.Children.Count > 0) p.Children.Add(Ui.Text("+", 18, Ui.Dim).At(8, 0, 8));
                p.Children.Add(new Border
                {
                    Background = Ui.Picked, BorderBrush = ToolColor, BorderThickness = new Thickness(1.5, 1.5, 1.5, 5), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 5, 16, 5), MinWidth = 56,
                    VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(k, 22, Brushes.White, true).Center()
                });
            }
            System.Windows.Automation.AutomationProperties.SetName(p, keys);
            return p;
        }

        static FrameworkElement HowTo(int n, string title, string text)
        {
            var dot = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Ui.Raised, BorderBrush = ToolColor, BorderThickness = new Thickness(1.5), Child = Ui.Text(n.ToString(), 15, ToolColor, true).Center(), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            return Ui.Columns(new double[] { 48, 0 }, dot, Ui.Col(Ui.Text(title, 17, null, true).At(0, 4, 0, 4), Ui.Text(text, 15, Ui.Dim))).At(0, 0, 0, 22);
        }

        // How it works, next to an example that can be tried.
        FrameworkElement PriceHelp()
        {
            if (priceExample == null)
            {
                priceExample = new PriceWindow(PriceSearch.Of(ExampleItem, jewelMods, tradeStats, new List<string>()).With(tradeStats), new Rect_(0, 0, 1920, 1080), new System.Drawing.Point(0, 0));
                priceExample.League = () => app.League;
                priceExample.Open = () => OpenLink(TradeSite.Link(app.League, priceExample.Search.Query()));
                priceExample.PickLeague = () => { settingsAt = "league"; Go("settings"); };
                priceExample.TakeOut();
                priceExample.Close(); // it is never shown as a window
            }
            FrameworkElement example = priceExample.TakeOut();
            priceExample.Draw();
            var steps = Ui.Box(Ui.Col(Ui.Text("How it works", 20, null, true).At(0, 0, 0, 20),
                HowTo(1, "Press " + K("price") + " on an item", "A small window opens next to it, like the example here. Currency, runes and omens show their price at once."),
                HowTo(2, "Tick what makes it valuable", "Pick a lower tier or any roll to find more items."),
                HowTo(3, "Open the trade search", "Your browser opens it, filled in. You must be signed in on the trade site."),
                HowTo(4, "Save the price you found", "It is listed on this page, and you see it again when you check a similar item.")), 28).Top();
            var side = new Border { Child = example, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            return Keep("price-help", Ui.Columns(new double[] { 0, 20, 520 }, steps, null, Ui.Col(side, Ui.Hint("This is an example. Click around, nothing is saved.").At(8, 8))));
        }

        // The page in the hub: what to press, then how it works or the prices that were saved.
        FrameworkElement PricePage()
        {
            Button league = Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { settingsAt = "league"; Go("settings"); });
            league.ToolTip = "The league to search in";
            var act = Ui.Wrap(Ui.Text("Hover an item in the game, then press", 20, null, true).At(0, 0, 16), KeyCap(K("price")));
            act.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement top = Ui.Box(Ui.Split(act, Ui.Row(Ui.Ghost("Change key", () => { settingsAt = "keys"; Go("settings"); }).At(12, 0, 8), league)), 22).At(24, 4, 24, 16);
            if (priceNotes.Count == 0) return Page(top, PriceHelp().At(24, 0, 24, 24));
            if (priceHelp) return Page(top, Page(Ui.Second("Back to your saved prices", () => { priceHelp = false; Render(); }).At(24, 0, 0, 12), PriceHelp().At(24, 0, 24, 24)));
            var l = new StackPanel();
            foreach (PriceNote n in Enumerable.Reverse(priceNotes).Take(100))
            {
                PriceNote note = n;
                l.Children.Add(Ui.Box(Ui.Split(Ui.Col(Ui.Text(n.Item, 16, null, true), Ui.Hint(string.Join(", ", n.Asked.ToArray())).At(0, 2)),
                    Ui.Row(Ui.Col(Ui.Text(n.Say(), 16, Ui.Ember, true), Ui.Hint(n.Day())).At(20, 0, 8), Ui.Icon(Ui.Bin, "Delete this price", () =>
                    {
                        int place = priceNotes.IndexOf(note);
                        priceNotes.Remove(note); SaveNotes();
                        Toast("Price deleted: " + note.Item, "Undo", () => { priceNotes.Insert(Math.Min(place, priceNotes.Count), note); SaveNotes(); });
                    }))), 16, Ui.Raised, 14).At(0, 0, 0, 8));
            }
            return Page(top, Ui.Box(Page(Ui.Split(Ui.Text("Your saved prices", 20, null, true), Ui.Ghost("How it works", () => { priceHelp = true; Render(); })).At(0, 0, 0, 12), Keep("price", l)), 24).At(24, 0, 24, 24));
        }

        // Made-up items, only for the pictures and as a check that the window can draw them.
        void DemoPrice(Action<string> take, Action<string, Window> shot, string sword)
        {
            const string ring = "Item Class: Rings\r\nRarity: Rare\r\nGloom Loop\r\nSapphire Ring\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Implicit Modifier }\r\n+25(20-30)% to Cold Resistance\r\n--------\r\n{ Prefix Modifier \"Flaming\" (Tier: 3) }\r\nAdds 15(13-19) to 30(27-32) Fire damage to Attacks\r\n"
                + "{ Suffix Modifier \"of the Magma\" (Tier: 1) }\r\n+45(41-45)% to Fire Resistance\r\n{ Fractured Suffix Modifier \"of the Test\" (Tier: 5) }\r\n+22(21-25)% to Cold Resistance\r\n";
            const string boots = "Item Class: Boots\r\nRarity: Rare\r\nVengeance Track\r\nVaal Greaves\r\n--------\r\nArmour: 584 (augmented)\r\n--------\r\nItem Level: 80\r\n--------\r\n+12% to Fire Resistance (rune)\r\n20% increased Armour, Evasion and Energy Shield (rune)\r\n--------\r\n{ Fractured Prefix Modifier \"x\" (Tier: 1) }\r\n98(92-100)% increased Armour\r\n{ Prefix Modifier \"x\" (Tier: 2) }\r\n+139(120-149) to maximum Life\r\n{ Crafted Prefix Modifier \"x\" (Tier: 2) }\r\n30% increased Movement Speed\r\n{ Fractured Suffix Modifier \"x\" (Tier: 1) }\r\nImmune to Chill\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+40(38-43)% of Armour also applies to Elemental Damage\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+26(24-27)% to Chaos Resistance\r\n";
            const string tablet = "Item Class: Tablet\r\nRarity: Rare\r\nVoidtouched Mandate\r\nAbyss Tablet\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Implicit Modifier }\r\nAdds Abysses to a Map\r\n10 uses remaining\r\n--------\r\n{ Prefix Modifier \"Breeding\" (Tier: 1) }\r\n6(5-7)% increased Pack Size in Map\r\n{ Prefix Modifier \"Brimming\" (Tier: 1) }\r\nMap has 33(25-35)% increased number of Rare Monsters\r\n{ Suffix Modifier \"of the Horde\" (Tier: 1) }\r\nAbysses in Map spawn 28(20-30)% increased Monsters\r\n{ Suffix Modifier \"of Hollows\" (Tier: 1) }\r\nMap contains an additional Abyss\r\n";
            const string stone = "Item Class: Waystones\r\nRarity: Rare\r\nDread Path\r\nWaystone (Tier 15)\r\n--------\r\nPack Size: +16%\r\nItem Rarity: +14%\r\nMonster Effectiveness: +43%\r\nMonster Rarity: +22%\r\nWaystone Drop Chance: +117%\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Prefix Modifier \"Infernal\" (Tier: 1) }\r\nMonsters deal 17(15-19)% of Damage as Extra Fire\r\n{ Suffix Modifier \"of Smothering\" (Tier: 1) }\r\nPlayers have 38(40-36)% less Recovery Rate of Life and Energy Shield\r\n--------\r\nCorrupted\r\n";
            const string nothing = "Item Class: Jewels\r\nRarity: Unique\r\nFrom Nothing\r\nDiamond\r\n--------\r\nLimited to: 1\r\nRadius: Small\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Unique Modifier }\r\nPassives in Radius of Ancestral Bond() can be Allocated without being connected to your tree \u2014 Unscalable Value\r\n--------\r\nCorrupted\r\n";
            const string helmet = "Item Class: Helmets\r\nRarity: Unique\r\nBlood Price\r\nFierce Greathelm\r\n--------\r\nArmour: 452 (augmented)\r\n--------\r\nSockets: S S \r\n--------\r\nItem Level: 81\r\n--------\r\n{ Unique Modifier }\r\n74(80-100)% increased Armour\r\n{ Unique Modifier }\r\n+226(180-220) to maximum Life\r\n{ Unique Modifier }\r\nBlood Magic\r\n--------\r\nCorrupted\r\n";
            const string collar = "Item Class: Amulets\r\nRarity: Rare\r\nSpirit Collar\r\nBloodstone Amulet\r\n--------\r\nQuality (Attack Modifiers): +34% (augmented)\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Implicit Modifier }\r\n+39(30-40) to maximum Life\r\n--------\r\n{ Prefix Modifier \"x\" (Tier: 2) }\r\n+139(120-149) to maximum Life\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+32(31-33) to Strength\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+3 to Level of all Melee Skills\r\n{ Desecrated Suffix Modifier \"x\" (Tier: 1) }\r\n+27(24-27)% to Chaos Resistance\r\n";
            const string rolled = "Item Class: Jewels\r\nRarity: Unique\r\nAgainst the Darkness\r\nTime-Lost Diamond\r\n--------\r\nRadius: Large\r\n--------\r\nItem Level: 80\r\n--------\r\n{ Unique Modifier }\r\nSmall Passive Skills in Radius also grant 1% increased maximum Life\r\n{ Unique Modifier }\r\nNotable Passive Skills in Radius also grant +7(6-8) to Spirit\r\n";
            foreach (string text in new[] { ring, sword, boots, tablet, stone, nothing, rolled, helmet, collar })
            {
                PriceSearch s = PriceSearch.Of(text, jewelMods, tradeStats, app.PriceExact, tabMods).With(tradeStats);
                if (s.Rows.Count == 0 || s.Unknown > 0) throw new Exception("the price check does not know a modifier of " + s.Item.Base);
                PriceWindow w = PriceWindowFor(s, new Rect_(0, 0, 1920, 1080), new System.Drawing.Point(300, 500));
                string name = text == ring ? "ring" : text == boots ? "boots" : text == tablet ? "tablet" : text == stone ? "waystone" : text == nothing ? "unique" : text == helmet ? "unique-sockets" : text == collar ? "quality" : text == rolled ? "unique-rolls" : "sword";
                if (text == boots) s.Rows.Last().Similar = true;
                w.Draw(); w.Show(); shot("80-price-" + name, w);
                w.Opened = true; w.Keep(text == ring ? 3 : 12.5, "divine"); w.Draw(); shot("81-price-" + name + "-saved", w);
                s.SetAll(PriceSearch.OneLower); s.SetTotal(false); w.Draw(); shot("82-price-" + name + "-lower", w); s.SetTotal(true);
                s.Rows[0].On = false; s.SetAll(PriceSearch.AnyRoll); w.Draw(); shot("82-price-" + name + "-any", w);
                w.Close();
            }
            MarketList before = list;
            if (System.IO.File.Exists(FilePath(MarketSample)))
            {
                list = MarketList.Read(System.IO.File.ReadAllBytes(FilePath(MarketSample)));
                MarketItem div = list.Leagues[0].Items.First(i => i.Exchange && i.Traded > 5);
                if (OnExchange(JewelItem.Parse("Item Class: Stackable Currency\r\nRarity: Currency\r\n" + div.Name + "\r\n--------\r\nStack Size: 12/20\r\n", jewelMods)) != div) throw new Exception("the price check does not find " + div.Name);
                var ex = new ExchangeWindow(list.Leagues[0], div, 12, Unit, new Rect_(0, 0, 1920, 1080), new System.Drawing.Point(300, 500));
                ex.Show(); shot("83-price-exchange", ex); ex.Close();

                // unidentified: a unique that can be several, one that can be only one, one that is not in the list, a rare one
                var at = new System.Drawing.Point(300, 500);
                Func<string, string, string, string> unknown = (cls, rarity, name) => "Item Class: " + cls + "\r\nRarity: " + rarity + "\r\n" + name + "\r\n--------\r\nItem Level: 82\r\n--------\r\nUnidentified\r\n";
                List<MarketItem> can = list.Leagues[0].UniquesOn("Irradiated Tablet");
                if (can.Count < 3) throw new Exception("the price check does not find the unique tablets");
                MarketItem said = null;
                var which = new UniquesWindow(list.Leagues[0], can, "Irradiated Tablet", Unit, i => said = i, new Rect_(0, 0, 1920, 1080), at);
                which.Show(); shot("84-price-unidentified", which); which.Close();
                foreach (string[] x in new[] { new[] { "picked", "Tablet", "Unique", "Irradiated Tablet" }, new[] { "one", "Belts", "Unique", "Utility Belt" }, new[] { "none", "Belts", "Unique", "Superior Long Belt" }, new[] { "rare", "Boots", "Rare", "Superior Vaal Greaves" } })
                {
                    string copied = unknown(x[1], x[2], x[3]);
                    PriceWindow one = Named(copied, x[2] == "Unique" ? list.Leagues[0].UniquesOn(x[3]).FirstOrDefault() : null, at, x[0] == "picked");
                    if (x[0] == "picked") one.Opened = true;
                    one.Draw(); one.Show(); shot("84-price-unidentified-" + x[0], one); one.Close();
                }
            }
            list = before;
            page = "price"; take("83-price-page");
            priceHelp = true; take("83-price-page-help"); priceHelp = false;
            var keep = priceNotes; priceNotes = new List<PriceNote>(); take("83-price-page-empty");
            if (priceExample.Search.Rows.Count != 4 || priceExample.Search.Unknown > 0) throw new Exception("the example of the price check is not complete");
            app.Keys["price"] = "Ctrl+D"; priceExample.Search.Rows[1].On = false; root.Width = FoldedWidth + SmallPage; root.Height = 600; take("83-price-page-small"); app.Keys.Clear();
            root.Width = 1920; root.Height = 1010; take("83-price-page-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            priceNotes = keep;
            page = "jewel";
        }
    }
}
