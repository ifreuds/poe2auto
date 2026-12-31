// Price check in the hub: a key (F10) reads the item under the mouse, a small window shows its modifiers,
// and one click opens the search in the browser. The search itself is in Price.cs.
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
    // The window over the game. Everything it changes is in the PriceSearch, so it can be drawn again at any time.
    public class PriceWindow : Window
    {
        public readonly PriceSearch Search;
        public Func<string> League = () => "";
        public Func<PriceNote> Last = () => null;
        public Action Open = () => { }, PickLeague = () => { };
        public Action<PriceRow> Chose = r => { };       // exact or similar was changed
        public Action ChoseTotal = () => { };           // total or single resistances, with or without the implicit
        public Action<double, string> Keep = (price, coin) => { };
        public bool Opened;
        string coin = "divine", typed = "";
        readonly Border box;
        readonly Rect_ screen;
        readonly System.Drawing.Point mouse;
        readonly ScrollViewer list;
        const double W = 600;

        public PriceWindow(PriceSearch search, Rect_ screen, System.Drawing.Point mouse)
        {
            Search = search; this.screen = screen; this.mouse = mouse;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true; Title = "AutoCraft price check"; Resources = Ui.Shared();
            FontFamily = Ui.Font; FontSize = 16; Foreground = Ui.Ink; UseLayoutRounding = true;
            SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual;
            Left = screen.Left; Top = screen.Top;
            list = Ui.Scroll(null);
            box = new Border { Width = W, Background = Ui.Panel, CornerRadius = new CornerRadius(20), BorderBrush = Ui.Track, BorderThickness = new Thickness(1), Padding = new Thickness(20, 14, 20, 20) };
            Content = box;
            PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            box.MouseLeftButtonDown += (o, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };
            Loaded += delegate { Place(); };
            Draw();
        }

        // Next to the mouse, on the side with more room, and never over the edge of the screen. In real pixels.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.RECT r;
            if (h == IntPtr.Zero) return;
            PresentationSource s = PresentationSource.FromVisual(this);
            double scale = s != null && s.CompositionTarget != null ? s.CompositionTarget.TransformToDevice.M22 : 1;
            list.MaxHeight = Math.Max(160, screen.Height / scale - 420);
            UpdateLayout();
            if (!Win32.GetWindowRect(h, out r)) return;
            int w = r.Right - r.Left, high = r.Bottom - r.Top, gap = 40;
            int x = mouse.X - screen.Left > screen.Width / 2 ? mouse.X - gap - w : mouse.X + gap, y = mouse.Y - high / 2;
            x = Math.Max(screen.Left + 8, Math.Min(x, screen.Right - w - 8));
            y = Math.Max(screen.Top + 8, Math.Min(y, screen.Bottom - high - 100)); // room for the price row that comes later
            Win32.SetWindowPos(h, IntPtr.Zero, x, Math.Max(screen.Top + 8, y), 0, 0, 0x1 | 0x4 | 0x10);
        }

        static string Say(double v) { return v <= 0 ? "" : v.ToString("0.##", CultureInfo.InvariantCulture); }
        internal static double Number(string s) { double v; return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0; }

        public void Draw()
        {
            JewelItem it = Search.Item;
            var p = new StackPanel();
            p.Children.Add(Ui.Split(Ui.Col(Ui.Text(it.Name.Length > 0 ? it.Name : it.Base, 20, null, true),
                Ui.Hint((it.Name.Length > 0 ? it.Base + ", " : "") + (it.Level > 0 ? "item level " + it.Level : it.Rarity))), Ui.Icon(Ui.Cross, "Close (Esc)", Close).Top()).At(4, 0, -8, 10));
            if (Search.Rows.Count > 0 || Search.Total != null || Search.Values.Count > 0)
            {
                p.Children.Add(Ui.Split(Ui.Hint("Set all to at least").At(4), Ui.Seg(AllWay(), v => { Search.SetAll(v); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 tier lower", PriceSearch.ThisRoll, "This roll", PriceSearch.AnyRoll, "Any roll")).At(0, 0, 0, 8));
                var rows = new StackPanel();
                if (Search.Values.Count > 0)
                {
                    foreach (PriceValue v in Search.Values) rows.Children.Add(Value(v));
                    rows.Children.Add(Ui.Hint("Counted at 20% quality, without runes.").At(12, 0, 0, 8));
                }
                if (Search.Total != null) rows.Children.Add(Resistances());
                foreach (PriceRow r in Search.Rows.Where(x => !Search.InTotal(x))) rows.Children.Add(Row(r));
                list.Content = null;
                var was = list.Parent as Panel;
                if (was != null) was.Children.Remove(list);
                list.Content = rows;
                p.Children.Add(list);
            }
            else p.Children.Add(Ui.Text(Search.Unique ? "A unique item is searched by its name." : "This item has no modifiers to search for.", 16, Ui.Dim).At(4, 0, 0, 8));
            if (Search.Unknown > 0) p.Children.Add(Ui.Hint(Search.Unknown == 1 ? "1 modifier is left out: the trade site has no filter for it, or it is not revealed." : Search.Unknown + " modifiers are left out: the trade site has no filter for them, or they are not revealed.").At(4, 4));
            string name = Search.Base != null ? Search.Base.Name : it.Base;
            if (Search.AnyBase && (Search.Base != null || it.Rarity != "Magic"))
                p.Children.Add(Ui.Row(Ui.Hint("Base").At(4, 0, 14), Ui.Seg(Search.SameBase, v => { Search.SameBase = v; Draw(); }, false, "Any " + Kind(it.ItemClass), true, name)).At(0, 12));

            string league = League();
            Button go = league.Length > 0 ? Ui.Primary("Open trade search", () => { Open(); Opened = true; Draw(); }) : Ui.Primary("Choose your league first", () => { PickLeague(); Close(); });
            go.HorizontalAlignment = HorizontalAlignment.Stretch;
            p.Children.Add(go.At(0, 16));
            if (Opened)
            {
                TextBox price = Ui.Input(typed, v => typed = v);
                price.Width = 90;
                System.Windows.Automation.AutomationProperties.SetName(price, "Price you found");
                Action keep = () => { if (Number(typed) <= 0) return; Keep(Number(typed), coin); typed = ""; Draw(); };
                price.KeyDown += (o, e) => { if (e.Key == Key.Enter) keep(); };
                p.Children.Add(Ui.Split(Ui.Row(Ui.Hint("Price found").At(4, 0, 12), price, Ui.Seg(coin, v => { coin = v; Draw(); }, "exalted", "ex", "chaos", "chaos", "divine", "div").At(10)), Ui.Second("Save", keep)).At(0, 12));
            }
            PriceNote last = Last();
            if (last != null) p.Children.Add(Ui.Row(Ui.Hint("Your last price for this search: ").At(4), Ui.Text(last.Say(), 14, null, true), Ui.Hint(", " + last.Day() + (last.League == league ? "" : ", " + last.League))).At(0, 12));
            box.Child = p;
        }

        // "Two Hand Swords" -> "two hand sword"
        static string Kind(string itemClass)
        {
            string s = itemClass.ToLowerInvariant();
            return s == "staves" ? "staff" : s == "quarterstaves" ? "quarterstaff" : s == "foci" ? "focus" : s == "gloves" || s == "boots" ? s : s.TrimEnd('s');
        }

        FrameworkElement Row(PriceRow r)
        {
            string tier = (r.Roll.Tier > 0 ? "T" + r.Roll.Tier + " " : "") + (r.Roll.IsPrefix ? "prefix" : "suffix");
            var note = Ui.Row(Ui.Text(r.Roll.Tier > 0 ? tier : char.ToUpperInvariant(tier[0]) + tier.Substring(1), 13, Ui.Dim), r.Roll.Kind.Length > 0 ? Ui.Text(", " + r.Roll.Kind, 13, r.Roll.Kind.Contains("fractured") ? Ui.Amber : Ui.Dim) : null);
            PriceValue inside = Search.Inside(r);
            if (inside != null) note.Children.Add(Ui.Text(", part of " + inside.Name, 13, Ui.Dim));
            else if (Search.AsElement(r)) note.Children.Add(Ui.Text(", counts for the total", 13, Ui.Dim));
            Button left = Ticked(r.On, Ui.Text(r.Roll.Text, 15, r.On ? Ui.Ink : Ui.Dim), note, () => { r.On = !r.On; Draw(); });
            System.Windows.Automation.AutomationProperties.SetName(left, r.Roll.Text + (r.On ? ", on" : ", off"));
            StackPanel all = Ui.Col(Ui.Split(left, r.On ? Least(r) : null));
            if (r.On)
            {
                WrapPanel how = Ui.Wrap();
                var quick = new Border();
                Action ways = () => quick.Child = r.CanTier ? r.Similar && r.ByTier
                    ? Small(r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisTier, "T" + r.OwnTier, PriceSearch.OneLower, "T" + r.Lower, PriceSearch.AnyRoll, "Any")
                    : Small(r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisTier, "T" + r.OwnTier, PriceSearch.OneLower, "T" + r.Lower, PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any")
                    : Small(r.Way == PriceSearch.ThisTier || r.Way == PriceSearch.OneLower ? PriceSearch.ThisRoll : r.Way, v => { r.Set(v); Draw(); }, PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
                ways(); typedNow[r] = ways;
                if (r.Lines.Any(l => l.Value > 0)) how.Children.Add(quick);
                if (r.Family.Count > 1) how.Children.Add(Small(r.Similar, v => { r.Similar = v; Chose(r); Draw(); }, true, r.Any, false, "Only " + r.Word));
                if (r.CanFracture) how.Children.Add(Small(r.OnlyFractured, v => { r.OnlyFractured = v; Draw(); }, true, "Fractured", false, "Or not"));
                all.Children.Add(how.At(42, 0, 0, 4));
            }
            return Boxed(all, r.On);
        }

        // Redraws only the quick choices of a modifier, so typing a number does not lose the cursor.
        readonly Dictionary<PriceRow, Action> typedNow = new Dictionary<PriceRow, Action>();

        static int WayOf(PriceRow r) { return r.Tier == r.OwnTier ? PriceSearch.ThisTier : r.Tier == r.Lower ? PriceSearch.OneLower : r.Tier == r.Roll.Mod.Tiers.Count ? PriceSearch.AnyRoll : PriceSearch.Typed; }

        // The choice that all of them have now, or none.
        int AllWay()
        {
            List<int> l = Search.Rows.Where(r => !Search.InTotal(r)).Select(r => r.Way).Concat(Search.Values.Select(v => v.Way)).Concat(Search.Total != null && Search.AsTotal ? new[] { Search.Total.Way } : new int[0]).Distinct().ToList();
            return l.Count == 1 ? l[0] : PriceSearch.Typed;
        }

        // Armour or damage per second, as one number.
        FrameworkElement Value(PriceValue v)
        {
            Button left = Ticked(v.On, Ui.Text(v.Name, 15, v.On ? Ui.Ink : Ui.Dim), Ui.Text(v.Say() + " on this item", 13, Ui.Dim), () => { v.On = !v.On; Draw(); });
            System.Windows.Automation.AutomationProperties.SetName(left, v.Name + (v.On ? ", on" : ", off"));
            if (!v.On) return Boxed(left, false);
            var quick = new Border();
            Action ways = () => quick.Child = Small(v.Way, x => { v.Set(x); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 lower", PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
            ways();
            TextBox b = Box(v.Min, "At least, " + v.Name, x => { if (x == v.Min) return; v.Min = x; v.Way = PriceSearch.Typed; ways(); });
            return Boxed(Ui.Col(Ui.Split(left, b.At(6)), quick.At(42, 0, 0, 4)), true);
        }

        // Elemental resistance: one total, or each modifier by itself.
        FrameworkElement Resistances()
        {
            PriceTotal t = Search.Total;
            FrameworkElement which = Small(Search.AsTotal, v => { Search.AsTotal = v; ChoseTotal(); Draw(); }, true, "Total", false, "One by one");
            if (!Search.AsTotal) return Ui.Split(Ui.Hint("Elemental resistance").At(12), which).At(0, 0, 4, 4);
            Button left = Ticked(t.On, Ui.Text("+" + Say(t.Of(PriceSearch.ThisRoll)) + "% total elemental resistance", 15, t.On ? Ui.Ink : Ui.Dim),
                Ui.Text(t.From.Count == 0 ? "Only from the implicit and runes" : t.Fixed > 0 ? "Modifiers " + Say(t.Of(PriceSearch.ThisRoll) - (t.WithImplicit ? t.Fixed : 0)) + "%, implicit and runes " + Say(t.Fixed) + "%" : "All its fire, cold and lightning resistance", 13, Ui.Dim), () => { t.On = !t.On; Draw(); });
            System.Windows.Automation.AutomationProperties.SetName(left, "Total elemental resistance" + (t.On ? ", on" : ", off"));
            var quick = new Border();
            Action ways = () => quick.Child = Small(t.Way, v => { t.Set(v); Draw(); }, PriceSearch.ThisTier, "This tier", PriceSearch.OneLower, "1 lower", PriceSearch.ThisRoll, "Roll", PriceSearch.AnyRoll, "Any");
            ways();
            TextBox b = Box(t.Min, "At least, total elemental resistance", v => { if (v == t.Min) return; t.Min = v; t.Way = PriceSearch.Typed; ways(); });
            StackPanel all = Ui.Col(Ui.Split(left, t.On ? b.At(6) : null));
            if (t.On) all.Children.Add(Ui.Wrap(quick, Small(t.WithImplicit, v => { t.WithImplicit = v; if (t.Way != PriceSearch.Typed) t.Set(t.Way); ChoseTotal(); Draw(); }, true, "With implicit", false, "Without")).At(42, 0, 0, 0));
            all.Children.Add(which.At(42, 0, 0, 4));
            return Boxed(all, t.On);
        }

        static Border Boxed(UIElement child, bool on) { return new Border { Background = on ? Ui.Raised : Ui.None, CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 3, 8, 3), Margin = new Thickness(0, 0, 0, 4), Child = child }; }

        // The whole text switches it on and off, not only the small box.
        static Button Ticked(bool on, UIElement text, UIElement note, Action click)
        {
            var tick = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7), Background = on ? Ui.Main : Ui.Track, Child = on ? Ui.Line(Ui.Check, 16, Brushes.White) : null, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            Button left = Ui.Raw(Ui.Columns(new double[] { 36, 0 }, tick, Ui.Col(text, note)), click, Ui.None, Ui.Hover, Ui.Picked, 10, 48, 8);
            left.HorizontalAlignment = HorizontalAlignment.Stretch; left.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return left;
        }

        static TextBox Box(double min, string name, Action<double> changed)
        {
            TextBox b = Ui.Input(Say(min), v => changed(Number(v)), 15, false, Ui.Panel);
            b.Width = 74; b.Height = 38; b.TextAlignment = TextAlignment.Center;
            b.ToolTip = "At least. Empty = any roll";
            b.GotKeyboardFocus += delegate { b.Dispatcher.BeginInvoke((Action)b.SelectAll); }; // type over it at once
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        static FrameworkElement Small<T>(T now, Action<T> pick, params object[] valuesAndNames)
        {
            var s = (Border)Ui.Seg(now, pick, valuesAndNames);
            s.Background = Ui.Panel;
            foreach (Button b in ((Panel)s.Child).Children) { b.MinHeight = 32; ((TextBlock)b.Content).FontSize = 14; }
            return s.At(0, 0, 8, 4);
        }

        // The lowest roll or tier that is still good.
        FrameworkElement Least(PriceRow r)
        {
            if (r.Similar && r.ByTier)
            {
                int worst = r.Roll.Mod.Tiers.Count;
                Button less = Ui.Icon(Ui.Down, "Also a lower tier", () => { r.Tier = Math.Min(worst, r.Tier + 1); r.Way = WayOf(r); Draw(); }), more = Ui.Icon(Ui.Up, "Only a higher tier", () => { r.Tier = Math.Max(1, r.Tier - 1); r.Way = WayOf(r); Draw(); });
                foreach (Button b in new[] { less, more }) b.Width = 36;
                less.IsEnabled = r.Tier < worst; more.IsEnabled = r.Tier > 1;
                TextBlock t = Ui.Text(r.Tier == 1 ? "T1" : "T" + r.Tier + " or better", 15, null, true);
                t.Width = 98; t.TextAlignment = TextAlignment.Center;
                return Ui.Row(less, t, more);
            }
            StackPanel p = Ui.Row();
            foreach (PriceLine l in r.Lines)
            {
                PriceLine line = l;
                if (line.Value <= 0) continue; // a modifier without a number
                TextBox b = Box(line.Min, "At least, " + line.Text, v => { if (v == line.Min) return; line.Min = v; r.Way = PriceSearch.Typed; Action a; if (typedNow.TryGetValue(r, out a)) a(); });
                if (line.Text.StartsWith("Adds ")) b.ToolTip = "At least, the middle of both numbers";
                p.Children.Add(b.At(6));
            }
            return p;
        }
    }

    public partial class Hub
    {
        TradeStats tradeStats = new TradeStats(new Dictionary<string, string>());
        List<PriceNote> priceNotes = new List<PriceNote>();
        PriceWindow priceWindow;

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
                s = PriceSearch.Of(text, jewelMods, tradeStats, app.PriceExact).With(tradeStats);
                if (s.Category.Length == 0 && s.Item.Kind.Length == 0) problem = "Only gear and jewels for now";
                else if (s.Item.Unidentified) problem = "Identify the item first";
                else if (s.Rows.Count == 0 && s.Unknown == 0 && !s.Unique && s.Item.Rarity != "Normal") problem = "No modifiers in the copied text";
            }
            if (problem != null) { Flash(problem, "", Ui.Amber); return; }
            if (priceWindow != null) priceWindow.Close();
            PriceWindow w = PriceWindowFor(s, System.Windows.Forms.Screen.FromPoint(at).Bounds, at);
            w.Closed += delegate { if (priceWindow == w) priceWindow = null; };
            priceWindow = w;
            w.Show(); w.Activate();
        }

        PriceWindow PriceWindowFor(PriceSearch s, Rect_ screen, System.Drawing.Point at)
        {
            var w = new PriceWindow(s, screen, at);
            w.League = () => app.League;
            w.Last = () => priceNotes.LastOrDefault(n => n.Key == s.Key());
            w.Open = () => OpenLink(TradeSite.Link(app.League, s.Query()));
            w.PickLeague = () => { settingsAt = "league"; if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Go("settings"); Activate(); };
            w.Chose = r =>
            {
                app.PriceExact.Remove(r.Group);
                if (r.Similar == r.Chaos) app.PriceExact.Add(r.Group);
                if (!demo) Save();
            };
            s.AsTotal = app.PriceTotal;
            if (s.Total != null) { s.Total.WithImplicit = app.PriceImplicit; s.Total.Set(PriceSearch.ThisTier); }
            w.ChoseTotal = () => { app.PriceTotal = s.AsTotal; if (s.Total != null) app.PriceImplicit = s.Total.WithImplicit; if (!demo) Save(); };
            w.Keep = (price, coin) =>
            {
                priceNotes.Add(new PriceNote { Time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League, Key = s.Key(), Item = (s.Item.Name.Length > 0 ? s.Item.Name + ", " : "") + (s.Base != null ? s.Base.Name : s.Item.Base), Asked = s.Asked(), Price = price, Coin = coin });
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

        // The page in the hub: how it works, and the prices that were saved.
        FrameworkElement PricePage()
        {
            Func<string, string, FrameworkElement> step = (n, s) => Ui.Columns(new double[] { 34, 0 }, Ui.Text(n, 16, Ui.Ember, true).Top(), Ui.Text(s)).At(0, 0, 0, 14);
            Button league = Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { settingsAt = "league"; Go("settings"); });
            var how = Ui.Box(Ui.Col(Ui.Text("Check an item", 20, null, true).At(0, 0, 0, 18),
                step("1", "Hover the item in the game and press " + K("price") + "."), step("2", "Tick what makes it valuable."), step("3", "Open the search, it is filled in for you."), step("4", "Type the price you found, to see it next time."),
                Ui.Hint("Your browser must be signed in on the trade site.").At(0, 4, 0, 20), Ui.Hint("League").At(0, 0, 0, 6), league, Ui.Hint("Key").At(0, 16, 0, 6), Ui.Second(K("price"), () => { settingsAt = "keys"; Go("settings"); })), 24).Top();
            FrameworkElement saved;
            if (priceNotes.Count == 0) saved = Ui.Text("No saved prices yet.", 16, Ui.Dim);
            else
            {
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
                saved = Keep("price", l);
            }
            return TwoParts(how, Ui.Box(Page(Ui.Text("Your saved prices", 20, null, true).At(0, 0, 0, 16), saved), 24));
        }

        // Made-up items, only for the pictures and as a check that the window can draw them.
        void DemoPrice(Action<string> take, Action<string, Window> shot, string sword)
        {
            const string ring = "Item Class: Rings\r\nRarity: Rare\r\nGloom Loop\r\nSapphire Ring\r\n--------\r\nItem Level: 82\r\n--------\r\n{ Implicit Modifier }\r\n+25(20-30)% to Cold Resistance\r\n--------\r\n{ Prefix Modifier \"Flaming\" (Tier: 3) }\r\nAdds 15(13-19) to 30(27-32) Fire damage to Attacks\r\n"
                + "{ Suffix Modifier \"of the Magma\" (Tier: 1) }\r\n+45(41-45)% to Fire Resistance\r\n{ Fractured Suffix Modifier \"of the Test\" (Tier: 5) }\r\n+22(21-25)% to Cold Resistance\r\n";
            const string boots = "Item Class: Boots\r\nRarity: Rare\r\nVengeance Track\r\nVaal Greaves\r\n--------\r\nArmour: 584 (augmented)\r\n--------\r\nItem Level: 80\r\n--------\r\n+12% to Fire Resistance (rune)\r\n20% increased Armour, Evasion and Energy Shield (rune)\r\n--------\r\n{ Fractured Prefix Modifier \"x\" (Tier: 1) }\r\n98(92-100)% increased Armour\r\n{ Prefix Modifier \"x\" (Tier: 2) }\r\n+139(120-149) to maximum Life\r\n{ Suffix Modifier \"x\" (Tier: 1) }\r\n+26(24-27)% to Chaos Resistance\r\n";
            foreach (string text in new[] { ring, sword, boots })
            {
                PriceSearch s = PriceSearch.Of(text, jewelMods, tradeStats, app.PriceExact).With(tradeStats);
                if (s.Rows.Count == 0 || s.Unknown > 0) throw new Exception("the price check does not know a modifier of " + s.Item.Base);
                PriceWindow w = PriceWindowFor(s, new Rect_(0, 0, 1920, 1080), new System.Drawing.Point(300, 500));
                string name = text == ring ? "ring" : text == boots ? "boots" : "sword";
                if (text == boots) s.Rows.Last().Similar = true;
                w.Draw(); w.Show(); shot("80-price-" + name, w);
                w.Opened = true; w.Keep(text == ring ? 3 : 12.5, "divine"); w.Draw(); shot("81-price-" + name + "-saved", w);
                s.SetAll(PriceSearch.OneLower); s.AsTotal = false; w.Draw(); shot("82-price-" + name + "-lower", w); s.AsTotal = true;
                s.Rows[0].On = false; s.SetAll(PriceSearch.AnyRoll); w.Draw(); shot("82-price-" + name + "-any", w);
                w.Close();
            }
            page = "price"; take("83-price-page");
            var keep = priceNotes; priceNotes = new List<PriceNote>(); take("83-price-page-empty"); priceNotes = keep;
            page = "jewel";
        }
    }
}
