// The page Market prices, and the pinned prices that stay in the menu. The rules are in MarketList.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AutoCraft
{
    // A price over time: small in the table, big and with a mouse-over beside it.
    public class MarketLine : FrameworkElement
    {
        static readonly Brush Teal = Ui.Hex("#6fd0c0"), Under = Ui.Hex("#8c143f3c"), Edge = Ui.Hex("#2b2526");
        readonly double?[] days;
        readonly bool big;
        readonly Action<int> over; // point under the mouse, -1 = none
        int at = -1;

        public MarketLine(double?[] days, bool big = false, Action<int> over = null) { this.days = days; this.big = big; this.over = over; if (big) ClipToBounds = false; }

        Point Place(int i, double low, double high)
        {
            double pad = big ? 14 : 4, h = ActualHeight - 2 * pad, x = days.Length < 2 ? ActualWidth : ActualWidth * i / (days.Length - 1);
            return new Point(x, high - low <= high * 0.004 ? ActualHeight / 2 : pad + h * (high - days[i].Value) / (high - low));
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            List<int> known = Enumerable.Range(0, days.Length).Where(i => days[i].HasValue).ToList();
            if (known.Count == 0) return;
            double low = known.Min(i => days[i].Value), high = known.Max(i => days[i].Value);
            List<Point> p = known.Select(i => Place(i, low, high)).ToList();
            if (p.Count == 1) p.Insert(0, new Point(0, p[0].Y)); // only today is known
            var line = new StreamGeometry();
            using (StreamGeometryContext c = line.Open()) { c.BeginFigure(p[0], false, false); c.PolyLineTo(p.Skip(1).ToList(), true, true); }
            line.Freeze();
            if (big)
            {
                var area = new StreamGeometry();
                using (StreamGeometryContext c = area.Open()) { c.BeginFigure(new Point(p[0].X, ActualHeight), true, true); c.PolyLineTo(p.Concat(new[] { new Point(p[p.Count - 1].X, ActualHeight) }).ToList(), true, false); }
                area.Freeze();
                d.DrawLine(new Pen(Edge, 1), new Point(0, 0.5), new Point(ActualWidth, 0.5));
                d.DrawGeometry(Under, null, area);
            }
            d.DrawGeometry(null, new Pen(Teal, big ? 2 : 1.7) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
            if (!big) return;
            Point dot = at >= 0 && days[at].HasValue ? Place(at, low, high) : p[p.Count - 1];
            if (at >= 0) d.DrawLine(new Pen(Ui.Dim, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) }, new Point(dot.X, 0), new Point(dot.X, ActualHeight));
            d.DrawEllipse(Teal, new Pen(Ui.Panel, 2), dot, 5.5, 5.5);
        }

        internal void Show(int i) { if (i == at) return; at = i; InvalidateVisual(); if (over != null) over(i); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!big || ActualWidth < 1) return;
            double x = e.GetPosition(this).X;
            List<int> known = Enumerable.Range(0, days.Length).Where(i => days[i].HasValue).ToList();
            if (known.Count > 0) Show(known.OrderBy(i => Math.Abs(ActualWidth * i / Math.Max(1, days.Length - 1) - x)).First());
        }

        protected override void OnMouseLeave(MouseEventArgs e) { if (big) Show(-1); }
    }

    public partial class Hub : Window
    {
        const string PinStar = "M12,3.8 L14.5,9 L20.2,9.7 L16,13.6 L17.1,19.3 L12,16.5 L6.9,19.3 L8,13.6 L3.8,9.7 L9.5,9 Z", Pinned = "Pinned", Everything = "All";
        const int PinsInMenu = 5;

        // Kind and its picture
        static readonly string[,] MarketKinds =
        {
            { "Currency", "Currency/CurrencyRerollRare" }, { "Omens", "Currency/Omens/VoodooOmens1Dark" }, { "Essences", "Currency/Essence/LifeEssencePerfect" }, { "Runes", "Currency/Runes/PerfectRuneIntelligence" },
            { "Soul cores", "Currency/SoulCores/GreaterSoulCoreCold" }, { "Idols", "Currency/TormentedSpiritSocketables/AzmeriSocketableWolf" }, { "Gems", "Gems/UncutSkillGem" }, { "Fragments", "Currency/Breach/Breachstone" },
            { "Emotions", "Currency/DistilledEmotions/DistilledEnvy" }, { "Bones", "Currency/Abyss/PreservedRibs" }, { MarketList.Tablets, "Currency/PrecursorTablets/PrecursorTabletRitual" }, { MarketList.Uniques, "Belts/Uniques/Headhunter" }
        };
        static readonly string[,] UniqueKinds =
        {
            { "Weapons", "Weapons/TwoHandWeapons/Bows/Uniques/Widowhail" }, { "Armour", "Armours/BodyArmours/Uniques/PilgrimsImage" }, { "Jewellery", "Belts/Uniques/Mageblood" }, { "Jewels", "Jewels/Uniques/Voices" },
            { "Flasks", "Flasks/Uniques/CradleOfBlood" }, { "Charms", "Charms/Uniques/GoldenUniqueCharm" }, { "Relics", "Relics/RelicUnique4x1" }, { "Tablets", "Currency/PrecursorTablets/PrecursorTabletGenericUnique1" }
        };

        MarketList list;                 // null = not here yet
        bool listLoading;
        string listProblem = "";
        DateTime listTried = DateTime.MinValue;
        DispatcherTimer listTimer;
        string mktKind = Everything, mktSub = "", mktSort = "traded", mktFind = "", mktAt = "";
        bool mktUp;
        int mktShow = 40;
        Action mktFill;                  // fills the open page again and leaves the search box alone

        // ---------- the file ----------

        // The last list is on the disk, so prices are there at once, even without internet.
        static MarketList SavedList()
        {
            string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, MarketList.File);
            try { return File.Exists(f) ? MarketList.Read(File.ReadAllBytes(f)) : null; } catch { return null; }
        }

        void LoadList()
        {
            // reading it takes a moment, and the window does not wait for that
            Task<MarketList> saved = earlyList ?? Task.Run((Func<MarketList>)SavedList);
            earlyList = null;
            if (saved.IsCompleted) { list = saved.Result; FetchList(false); }
            else
            {
                listLoading = true;
                saved.ContinueWith(t => OnUi(delegate
                {
                    listLoading = false;
                    list = t.Result;
                    FetchList(false);
                    if (page == "market" && mktFill != null) mktFill();
                    PinsChanged();
                }), TaskScheduler.Default);
            }
            listTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            listTimer.Tick += delegate { if (!running) FetchList(false); };
            listTimer.Start();
        }

        // By itself: only when a new list can be out, and at most every 10 minutes.
        void FetchList(bool now)
        {
            if (demo || listLoading || !now && (list != null && !list.Old(DateTime.UtcNow) || (DateTime.Now - listTried).TotalMinutes < 10)) return;
            listLoading = true; listTried = DateTime.Now;
            new Thread(() =>
            {
                MarketList got = null;
                string problem = "";
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var web = new WebClient())
                    {
                        web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                        byte[] data = web.DownloadData(MarketList.Url);
                        got = MarketList.Read(data);
                        try { File.WriteAllBytes(FilePath(MarketList.File), data); } catch { }
                    }
                }
                catch (Exception ex) { problem = ex.Message; }
                // the file can be some hours old, or out of reach
                try
                {
                    if (got == null && File.Exists(FilePath(MarketList.File))) got = MarketList.Read(File.ReadAllBytes(FilePath(MarketList.File)));
                    if (got != null && got.Old(DateTime.UtcNow)) RenewList(got);
                    if (got != null && problem.Length > 0 && got.Old(DateTime.UtcNow)) got = null; // nothing new at all
                }
                catch (Exception ex) { if (problem.Length == 0) problem = ex.Message; }
                OnUi(delegate
                {
                    listLoading = false;
                    listProblem = got != null ? "" : problem;
                    if (got != null) list = got;
                    if (page == "market" && mktFill != null) mktFill();
                    PinsChanged();
                });
            }) { IsBackground = true }.Start();
        }

        static readonly Dictionary<long, List<Market.Rates>> feed = new Dictionary<long, List<Market.Rates>>(); // closed hours never change

        // Three hours, because a busy hour leaves some items out. Runs in the background.
        static void RenewList(MarketList l)
        {
            var hours = new List<List<Market.Rates>>();
            long end = 0;
            for (int back = 1; back <= 4 && hours.Count < 3; back++)
            {
                long hour = Market.Hour(DateTime.UtcNow, back);
                List<Market.Rates> x;
                if (!feed.TryGetValue(hour, out x))
                    try
                    {
                        using (var web = new WebClient { Encoding = Encoding.UTF8 })
                        {
                            web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                            x = Market.Read(web.DownloadString(Market.Url(hour)));
                            if (x.Count > 0) feed[hour] = x;
                        }
                    }
                    catch (WebException) { continue; }
                if (x.Count == 0) continue;
                if (end == 0) end = hour + 3600;
                hours.Add(x);
            }
            foreach (long old in feed.Keys.Where(k => k < end - 6 * 3600).ToList()) feed.Remove(old);
            l.Renew(hours, end);
        }

        MarketLeague Prices() { return list == null ? null : list.For(app.League); }
        string Unit { get { return MarketList.Units.Contains(app.PriceUnit) ? app.PriceUnit : MarketList.Chaos; } }

        // ---------- pinned prices ----------

        readonly ContentControl pinsHere = new ContentControl { Focusable = false };
        bool pinsThin;

        // For the menu: up to 5 pinned prices, with their change, or only picture and price when the menu is folded.
        FrameworkElement MarketPins(bool thin)
        {
            pinsThin = thin;
            PinsChanged();
            var old = pinsHere.Parent as Panel;
            if (old != null) old.Children.Remove(pinsHere);
            return pinsHere;
        }

        static readonly Brush PinsBack = Ui.Hex("#0f0d0e");

        void PinsChanged()
        {
            MarketLeague l = Prices();
            var p = new StackPanel();
            var rows = new List<Button>();
            List<string> ids = l == null ? new List<string>() : app.Pins.Where(x => l.Get(x) != null).Take(PinsInMenu).ToList();
            foreach (string x in ids)
            {
                string id = x;
                MarketItem i = l.Get(id);
                var q = new Quote(l, i, PinUnit(i));
                Image pic = Icons.Art(i.Art, pinsThin ? 22 : 24);
                TextBlock price = NoWrap(Ui.Text(pinsThin ? q.Tiny : q.Price, pinsThin ? 12 : 15));
                UIElement face = pinsThin ? (UIElement)Ui.Col(pic.Center(), price.Center()) : Ui.Split(Ui.Row(pic.At(0, 0, 12), price), ChangeText(q, 14));
                Button b = Ui.Raw(face, () => { mktAt = id; Go("market"); }, Ui.None, Ui.Raised, Ui.Hover, 10, pinsThin ? 38 : 27, pinsThin ? 0 : 8);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (!pinsThin) b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.ToolTip = FullName(i) + "\n" + (q.Unit == MarketList.PerDivine ? MarketList.Number(q.Now) + " for 1 Divine Orb" : q.Price) + (q.Moved.Length > 0 ? ", " + q.Moved + " in 24 hours" : "") + "\nDrag to move it. Right-click to change the currency.";
                b.MouseRightButtonUp += (o, e) => { e.Handled = true; PickUnit(id, b); };
                AutomationProperties.SetName(b, FullName(i) + ", " + q.Price);
                rows.Add(b);
                p.Children.Add(b);
            }
            // the narrow menu has little room beside the picture, so the prices may use its edges
            pinsHere.Margin = pinsThin ? new Thickness(-9, 0, -9, 0) : new Thickness(0);
            if (rows.Count == 0) { pinsHere.Content = null; return; }
            FrameworkElement all = Draggable(p, rows, (a, b) => MovePin(ids[a], ids[b]));
            if (pinsThin) pinsHere.Content = Ui.Col(new Border { Height = 1, Background = Ui.Hover, Margin = new Thickness(19, 6, 19, 5) }, all);
            else pinsHere.Content = new Border { Background = PinsBack, CornerRadius = new CornerRadius(12), Padding = new Thickness(2, 4, 2, 4), Margin = new Thickness(0, 6, 0, 10), Child = all };
        }

        void MovePin(string id, string to)
        {
            MarketList.Move(app.Pins, id, to);
            PinsSaved();
        }

        void PinsSaved()
        {
            Save();
            PinsChanged();
            if (mktFill != null) mktFill();
        }

        // Every pin can have its own unit; without a choice the app takes the one that reads best.
        string PinUnit(MarketItem i)
        {
            string u;
            return app.PinUnits.TryGetValue(i.Id, out u) && (u == MarketList.PerDivine || MarketList.Units.Contains(u)) ? u : MarketList.AutoUnit(i);
        }

        static readonly string[,] PinUnitNames = { { "", "Automatic" }, { MarketList.Chaos, "Chaos" }, { MarketList.Divine, "Divine" }, { MarketList.Exalted, "Exalted" }, { MarketList.PerDivine, "Per divine" } };

        string PinUnitName(string id)
        {
            string u;
            if (!app.PinUnits.TryGetValue(id, out u)) u = "";
            for (int k = 0; k < PinUnitNames.GetLength(0); k++) if (PinUnitNames[k, 0] == u) return PinUnitNames[k, 1];
            return PinUnitNames[0, 1];
        }

        // The five choices, each with the price as it would look.
        FrameworkElement UnitChoices(string id, Action done)
        {
            MarketLeague l = Prices();
            MarketItem i = l.Get(id);
            var p = Ui.Col(Ui.Hint("Show " + i.Name + " in").At(12, 4, 12, 6));
            for (int k = 0; k < PinUnitNames.GetLength(0); k++)
            {
                string unit = PinUnitNames[k, 0], name = PinUnitNames[k, 1];
                TextBlock price = NoWrap(Ui.Text(new Quote(l, i, unit.Length > 0 ? unit : MarketList.AutoUnit(i)).Price, 15, Ui.Dim)); price.VerticalAlignment = VerticalAlignment.Center;
                TextBlock text = NoWrap(Ui.Text(name)); text.VerticalAlignment = VerticalAlignment.Center;
                bool on = PinUnitName(id) == name;
                Button b = Ui.ListRow(Ui.Split(text, price.At(28)), on, () =>
                {
                    if (unit.Length > 0) app.PinUnits[id] = unit; else app.PinUnits.Remove(id);
                    done();
                    PinsSaved();
                }, 40);
                AutomationProperties.SetName(b, name + (on ? ", selected" : ""));
                p.Children.Add(b);
            }
            var box = Ui.Box(p, 8, null, 14);
            box.BorderBrush = Ui.Picked; box.BorderThickness = new Thickness(1); box.MinWidth = 240;
            System.Windows.Documents.TextElement.SetFontFamily(box, Ui.Font);
            System.Windows.Documents.TextElement.SetForeground(box, Ui.Ink);
            return box;
        }

        void PickUnit(string id, UIElement at)
        {
            if (Prices() == null || Prices().Get(id) == null) return;
            var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            pop.Child = UnitChoices(id, () => pop.IsOpen = false);
            if (!demo) pop.IsOpen = true;
        }

        Button UnitButton(MarketItem i)
        {
            Button b = null;
            b = Ui.Raw(Ui.Row(NoWrap(Ui.Text(PinUnitName(i.Id), 14)), Ui.Line("M7,10 L12,15 L17,10", 16, Ui.Dim).At(4)), () => PickUnit(i.Id, b), Ui.Raised, Ui.Hover, Ui.Picked, 9, 32, 8);
            b.ToolTip = "Currency of this price in the menu";
            AutomationProperties.SetName(b, "Currency for " + FullName(i) + ": " + PinUnitName(i.Id));
            return b;
        }

        void Pin(string id)
        {
            if (!app.Pins.Remove(id)) app.Pins.Add(id);
            PinsSaved();
        }

        static string FullName(MarketItem i) { return i.Name + (i.Base.Length > 0 ? ", " + i.Base : ""); }
        static TextBlock NoWrap(TextBlock t) { t.TextWrapping = TextWrapping.NoWrap; return t; }
        static TextBlock ChangeText(Quote q, double size) { return NoWrap(Ui.Text(q.Moved, size, q.Way > 0 ? Ui.Hex("#86d69a") : q.Way < 0 ? Ui.Amber : Ui.Dim)); }

        static FrameworkElement StarIcon(bool on, double size)
        {
            Brush c = on ? Ui.Amber : Ui.Dim;
            var p = new System.Windows.Shapes.Path { Data = Ui.Drawn(PinStar), Stroke = c, Fill = on ? c : null, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
            var box = new Canvas { Width = 24, Height = 24 };
            box.Children.Add(p);
            return new Viewbox { Width = size, Height = size, Child = box, VerticalAlignment = VerticalAlignment.Center };
        }

        // ---------- the page ----------

        // Only what is under the title. The menu and the title belong to the frame around every page.
        FrameworkElement MarketPage()
        {
            FetchList(false);
            var state = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            var units = new ContentControl { Focusable = false };
            var kinds = new ContentControl { Focusable = false };
            var table = new ContentControl { Focusable = false };
            var detail = new ContentControl { Focusable = false };
            var foot = new ContentControl { Focusable = false };
            var g = new Grid { Margin = new Thickness(24, 4, 24, 16) };
            for (int i = 0; i < 4; i++) g.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            bool? narrow = null;

            Action fill = null;
            fill = () =>
            {
                state.Content = ListState();
                units.Content = Ui.Seg(Unit, u => { app.PriceUnit = u; Save(); PinsChanged(); fill(); }, MarketList.Chaos, "Chaos", MarketList.Divine, "Divine", MarketList.Exalted, "Exalted");
                kinds.Content = KindChips(fill);
                MarketLeague l = Prices();
                if (l == null)
                {
                    detail.Content = null; foot.Content = null;
                    table.Content = Ui.Box(Ui.Text(listProblem.Length > 0 ? "The prices could not be loaded. " + listProblem : "Loading the prices.", 16, listProblem.Length > 0 ? Ui.Amber : Ui.Dim).Center());
                    return;
                }
                int found;
                List<Quote> rows = Shown(l, out found);
                if (l.Get(mktAt) == null) mktAt = rows.Count > 0 ? rows[0].Item.Id : l.Items[0].Id;
                table.Content = PriceTable(rows, found, narrow == true, fill);
                detail.Content = PriceDetail(new Quote(l, l.Get(mktAt), Unit), l);
                foot.Content = Ui.Hint("Exchange prices: public trade history of the game. Uniques and tablets: poe.ninja, asking prices" + (list.Made() < list.Until() ? ", from " + list.Made().ToLocalTime().ToString((list.Until() - list.Made()).TotalHours > 20 ? "d MMM HH:mm" : "HH:mm", CultureInfo.InvariantCulture) : "") + ".");
            };
            mktFill = fill;

            TextBox find = Ui.Input(mktFind, s => { mktFind = s; mktShow = 40; scrolled.Remove("market"); fill(); }).Renews();
            AutomationProperties.SetName(find, "Search all prices");
            var hint = Ui.Text("Search all prices", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            find.TextChanged += delegate { see(); }; see();
            var search = new Grid();
            search.Children.Add(find); search.Children.Add(hint);
            clearFind = () => { if (find.Text.Length > 0) find.Text = ""; };

            // the search box takes the free space, but not more than 420
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 420 });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 2; i++) head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(state, 2); Grid.SetColumn(units, 3);
            head.Children.Add(search); head.Children.Add(state.At(14, 0, 14)); head.Children.Add(units);
            var parts = Ui.Columns(new double[] { 0, 16, 340 }, table, null, detail);
            Grid.SetRow(kinds, 1); Grid.SetRow(parts, 2); Grid.SetRow(foot, 3);
            g.Children.Add(head); g.Children.Add(kinds.At(0, 12, 0, 4)); g.Children.Add(parts); g.Children.Add(foot.At(4, 10));
            fill();
            // with the menu open on a small window the table has no room for every column
            g.SizeChanged += (s, e) => { bool n = e.NewSize.Width < 1040; if (n == narrow) return; narrow = n; fill(); };
            return g;
        }

        Action clearFind;

        FrameworkElement ListState()
        {
            string league = Prices() == null ? "" : Prices().Name + (app.League.Length > 0 && Prices().Name != app.League && !demo ? ", yours has no list" : "") + ", until " + list.Until().ToLocalTime().ToString((DateTime.UtcNow - list.Until()).TotalHours > 20 ? "d MMM HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
            string text = listLoading ? "Loading" : list != null && listProblem.Length > 0 ? league + ". No new list" : league;
            TextBlock t = NoWrap(Ui.Text(text, 14, listProblem.Length > 0 && !listLoading ? Ui.Amber : Ui.Dim));
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.ToolTip = listProblem.Length > 0 ? listProblem : "A new list comes out every hour.";
            return Ui.Row(t, Ui.Icon(Again, "Look for new prices", () => { FetchList(true); if (mktFill != null) mktFill(); }).At(4));
        }

        FrameworkElement KindChips(Action fill)
        {
            var all = Ui.Wrap();
            Action<Panel, string, FrameworkElement, bool, Action> add = (to, name, icon, on, pick) =>
            {
                Button b = Ui.Raw(Ui.Row(icon.At(0, 0, 8), NoWrap(Ui.Text(name, 15, on ? Brushes.White : Ui.Ink))), () => { pick(); mktAt = ""; mktShow = 40; scrolled.Remove("market"); if (mktFind.Length > 0) clearFind(); else fill(); }, on ? Ui.Picked : Ui.Panel, on ? Ui.Picked : Ui.Raised, Ui.Hover, 12, 42, 10);
                AutomationProperties.SetName(b, name + (on ? ", selected" : ""));
                to.Children.Add(b.At(0, 0, 6, 6));
            };
            Action<string, FrameworkElement> kind = (name, icon) => add(all, name, icon, mktFind.Length == 0 && mktKind == name, () =>
            {
                // uniques are not traded on the exchange, so the most expensive ones come first
                if (name == MarketList.Uniques) { mktSort = "price"; mktUp = false; } else if (mktKind == MarketList.Uniques) { mktSort = "traded"; mktUp = false; }
                mktKind = name; mktSub = "";
            });
            kind(Pinned, StarIcon(true, 22));
            kind(Everything, Ui.Line(GridIcon, 22, Ui.Dim));
            for (int i = 0; i < MarketKinds.GetLength(0); i++) kind(MarketKinds[i, 0], Icons.Art("Art/2DItems/" + MarketKinds[i, 1], 28));
            if (mktKind != MarketList.Uniques || mktFind.Length > 0) return all;
            var subs = Ui.Wrap();
            add(subs, "All uniques", Ui.Line(GridIcon, 22, Ui.Dim), mktSub.Length == 0, () => mktSub = "");
            for (int i = 0; i < UniqueKinds.GetLength(0); i++) { string sub = UniqueKinds[i, 0]; add(subs, sub, Icons.Art("Art/2DItems/" + UniqueKinds[i, 1], 28), mktSub == sub, () => mktSub = sub); }
            return Ui.Col(all, subs);
        }

        // The pins stand in the order of the menu, each in its own unit.
        bool OwnOrder { get { return mktKind == Pinned && mktFind.Length == 0; } }

        List<Quote> Shown(MarketLeague l, out int found)
        {
            string[] words = mktFind.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            IEnumerable<MarketItem> items = words.Length > 0 ? l.Items.Where(i => i.Has(words)) : mktKind == Everything ? l.Items : mktKind == Pinned ? l.Items.Where(i => app.Pins.Contains(i.Id))
                : l.Items.Where(i => i.Kind == mktKind && (mktSub.Length == 0 || i.Sub == mktSub));
            if (OwnOrder)
            {
                List<MarketItem> mine = app.Pins.Select(l.Get).Where(i => i != null).ToList();
                found = mine.Count;
                return mine.Select(i => new Quote(l, i, PinUnit(i))).ToList();
            }
            List<Quote> rows = MarketList.Sorted(items.Select(i => new Quote(l, i, Unit)), mktSort, mktUp);
            found = rows.Count;
            return rows.Take(mktShow).ToList();
        }

        FrameworkElement PriceTable(List<Quote> rows, int found, bool narrow, Action fill)
        {
            bool own = OwnOrder;
            double[] cols = own && narrow ? new double[] { 44, 0, 96, 122 } : own ? new double[] { 44, 0, 102, 84, 118, 132 } : narrow ? new double[] { 44, 0, 100, 84 } : new double[] { 44, 0, 102, 84, 118, 100 };
            Func<string, string, bool, FrameworkElement> title = (name, sort, right) =>
            {
                if (own) { TextBlock plain = Ui.Hint(name); if (right) plain.HorizontalAlignment = HorizontalAlignment.Right; plain.VerticalAlignment = VerticalAlignment.Center; return plain; }
                bool on = mktSort == sort;
                Button b = Ui.Raw(NoWrap(Ui.Text(name + (on ? mktUp ? " \u2191" : " \u2193" : ""), 14, on ? Ui.Ink : Ui.Dim)), () => { mktUp = on && !mktUp; mktSort = sort; scrolled.Remove("market"); fill(); }, Ui.None, Ui.Raised, Ui.Hover, 8, 34, 4);
                AutomationProperties.SetName(b, "Sort by " + name.ToLowerInvariant());
                if (right) { b.HorizontalAlignment = HorizontalAlignment.Right; b.Margin = new Thickness(0, 0, -4, 0); }
                return b;
            };
            bool ninja = mktFind.Length == 0 && (mktKind == MarketList.Uniques || mktKind == MarketList.Tablets);
            var heads = new List<UIElement> { Ui.Hint("Pin").At(8), title("Item", "name", false), title("Price", "price", true), own && narrow ? title("Currency", "", true) : title("24 hours", "change", true) };
            if (!narrow) { TextBlock t = Ui.Hint("7 days"); t.HorizontalAlignment = HorizontalAlignment.Right; heads.Add(t); heads.Add(own ? title("Currency", "", true) : title(ninja ? "On sale" : "Traded", "traded", true)); }
            FrameworkElement top = Ui.Columns(cols, heads.ToArray()).At(4, 0, 18, 6);
            top.MinHeight = 34;

            Func<TextBlock, TextBlock> right_ = t => { t.HorizontalAlignment = HorizontalAlignment.Right; return NoWrap(t); };
            var p = new StackPanel();
            var drag = new List<Button>();
            Func<Quote, UIElement> line = q =>
            {
                MarketItem i = q.Item;
                bool pinned = app.Pins.Contains(i.Id);
                var star = Ui.Raw(StarIcon(pinned, 20), () => Pin(i.Id), Ui.None, Ui.Hover, Ui.Picked, 10, 40, 0);
                star.Width = 40;
                AutomationProperties.SetName(star, (pinned ? "Unpin " : "Pin ") + FullName(i));
                TextBlock name = NoWrap(Ui.Text(i.Name)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.ToolTip = i.Name;
                UIElement words = name;
                if (i.Base.Length > 0) { TextBlock b = NoWrap(Ui.Text(i.Base, 13, Ui.Dim)); b.TextTrimming = TextTrimming.CharacterEllipsis; StackPanel two = Ui.Col(name, b); two.VerticalAlignment = VerticalAlignment.Center; words = two; }
                var cells = new List<UIElement> { null, Ui.Columns(new double[] { 46, 0 }, Icons.Art(i.Art, 32).At(-8), words), right_(Ui.Text(q.Price, 16, null, true)), own && narrow ? null : right_(ChangeText(q, 15)) };
                if (!narrow) { cells.Add(new MarketLine(q.Days) { Width = 98, Height = 32, HorizontalAlignment = HorizontalAlignment.Right }); cells.Add(own ? null : right_(Ui.Text(MarketList.Volume(i), 14, i.Unsure ? Ui.Amber : Ui.Dim))); }
                Button row = Ui.ListRow(Ui.Columns(cols, cells.ToArray()), i.Id == mktAt, () => { mktAt = i.Id; fill(); }, 48);
                row.Padding = new Thickness(2, 0, 10, 0);
                AutomationProperties.SetName(row, FullName(i) + ", " + q.Price);
                // the star lies on top of the row, because a button inside a button would press both
                var both = new Grid();
                star.VerticalAlignment = VerticalAlignment.Center;
                both.Children.Add(row); both.Children.Add(star.At(4));
                if (own) { Button unit = UnitButton(i); unit.HorizontalAlignment = HorizontalAlignment.Right; unit.VerticalAlignment = VerticalAlignment.Center; both.Children.Add(unit.At(0, 0, 10)); }
                drag.Add(row);
                return both.At(0, 0, 0, 2);
            };
            if (own) foreach (Quote q in rows) p.Children.Add(line(q)); // all at once, they can be dragged
            else FillRows(p, "market", 50, rows.Select(q => (Func<UIElement>)(() => line(q))));
            if (own && rows.Count > 0)
            {
                List<string> ids = rows.Select(q => q.Item.Id).ToList();
                p = Ui.Col(Draggable(p, drag, (a, b) => MovePin(ids[a], ids[b])), Ui.Hint("Drag a row to change the order." + (rows.Count > PinsInMenu ? " The first " + PinsInMenu + " are in the menu." : "")).At(12, 8, 0, 4));
            }
            else if (rows.Count == 0)
                p.Children.Add(Ui.Text(mktFind.Length > 0 ? "Nothing with that name has a price right now." : mktKind == Pinned ? "Nothing pinned yet. Click a star to keep a price in the menu." : "No prices in this league right now.", 16, Ui.Dim).Center().At(0, 40, 0, 40));
            else
            {
                TextBlock count = Ui.Hint(found == 1 ? "1 item" : rows.Count < found ? rows.Count + " of " + found + " items" : found + " items");
                p.Children.Add(Ui.Row(count, rows.Count < found ? Ui.Ghost("Show more", () => { mktShow += 60; fill(); }).At(8) : null).At(12, 6, 0, 4));
            }
            var all = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            ScrollViewer rolls = Keep("market", p.At(0, 0, 8));
            // the titles stay above their columns, with and without a scroll bar
            rolls.ScrollChanged += delegate { top.Margin = new Thickness(2, 0, 18 + Math.Max(0, rolls.ActualWidth - rolls.ViewportWidth), 6); };
            all.Children.Add(top); all.Children.Add(rolls);
            return Ui.Box(all, 12);
        }

        FrameworkElement PriceDetail(Quote q, MarketLeague l)
        {
            MarketItem i = q.Item;
            bool pinned = app.Pins.Contains(i.Id);
            TextBlock name = Ui.Text(i.Name, 20, null, true);
            var words = Ui.Col(name, Ui.Hint((i.Base.Length > 0 ? i.Base + ", " : "") + (i.Kind == MarketList.Uniques ? "unique" : i.Kind.ToLowerInvariant())));
            words.VerticalAlignment = VerticalAlignment.Center;
            var slot = new Border { Width = 60, Height = 60, CornerRadius = new CornerRadius(10), Background = Ui.Bg, BorderBrush = Ui.Picked, BorderThickness = new Thickness(1), Child = Icons.Art(i.Art, 46), VerticalAlignment = VerticalAlignment.Top };
            var p = Ui.Col(Ui.Columns(new double[] { 74, 0 }, slot.TopLeft_(), words), Ui.Text(q.Price, 30, null, true).At(0, 8, 0, 0));
            if (q.Moved.Length > 0) p.Children.Add(Ui.Row(ChangeText(q, 16), Ui.Text(" in 24 hours", 16, Ui.Dim)));

            string rest = "Last 7 days";
            TextBlock when = Ui.Text(rest, 15, null, true), then = Ui.Text("", 15);
            int points = q.Days.Length;
            var line = new MarketLine(q.Days, true, at =>
            {
                int hours = at < 0 ? 0 : (points - 1 - at) * q.Hours;
                when.Text = at < 0 ? rest : hours == 0 ? "Now" : hours < 24 ? hours + " hours ago" : hours / 24 + (hours < 48 ? " day" : " days") + (hours % 24 > 0 ? " " + hours % 24 + " h" : "") + " ago";
                then.Text = at < 0 || !q.Days[at].HasValue ? "" : MarketList.Number(q.Days[at].Value) + " " + MarketList.Short(q.Unit);
            }) { Height = 88 };
            AutomationProperties.SetName(line, "Price of the last 7 days");
            p.Children.Add(Ui.Split(when, then).At(0, 8, 0, 6));
            p.Children.Add(line);
            List<double> known = q.Days.Where(d => d.HasValue).Select(d => d.Value).ToList();
            if (known.Count > 0) p.Children.Add(Ui.Split(Ui.Hint("Low " + MarketList.Number(known.Min())), Ui.Hint("High " + MarketList.Number(known.Max()))).At(0, 4, 0, 6));

            foreach (string u in MarketList.Units.Where(u => u != q.Unit)) p.Children.Add(Ui.Split(Ui.Text("In " + u, 16, Ui.Dim), Ui.Text(new Quote(l, i, u).Price, 16, null, true)).At(0, 2, 0, 2));
            p.Children.Add(Ui.Split(Ui.Text(i.Exchange ? "Traded in 24 hours" : "On sale", 16, Ui.Dim), Ui.Text(i.Exchange ? MarketList.Volume(i) : i.Listed.ToString("#,0", CultureInfo.InvariantCulture), 16, null, true)).At(0, 2, 0, 2));
            if (i.Unsure) p.Children.Add(Ui.Text(i.Exchange ? "Few trades, so the price can be off." : "Few on sale, so the price can be off.", 14, Ui.Amber).At(0, 6));

            Button pin = Ui.Raw(Ui.Row(StarIcon(pinned, 20).At(0, 0, 10), NoWrap(Ui.Text(pinned ? "Unpin" : i.Kind == MarketList.Uniques ? "Pin" : "Pin to the menu", 16, Brushes.White, true))), () => Pin(i.Id), pinned ? Ui.Picked : Ui.Main, pinned ? Ui.Track : Ui.MainHover, Ui.MainDown, 12, 46, 16);
            pin.HorizontalAlignment = HorizontalAlignment.Stretch;
            FrameworkElement foot = pin;
            if (i.Kind == MarketList.Uniques)
            {
                Button open = Ui.Second("Trade site", () => { if (!demo) try { Process.Start(new ProcessStartInfo(TradeSite.Link(app.League.Length > 0 ? app.League : l.Name, TradeSite.Unique(i.Name, i.Base))) { UseShellExecute = true }); } catch { } });
                open.HorizontalAlignment = HorizontalAlignment.Stretch; open.ToolTip = "Search for this unique in the browser"; open.Padding = new Thickness(6, 0, 6, 0);
                foot = Ui.Columns(new double[] { 0, 8, 0 }, open, null, pin);
            }
            var all = new DockPanel();
            DockPanel.SetDock(foot, Dock.Bottom);
            all.Children.Add(foot.At(0, 12)); all.Children.Add(Ui.Scroll(p.At(0, 0, 4)));
            return Ui.Box(all, 20);
        }
    }

    static class MarketLook
    {
        public static T TopLeft_<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Top; e.HorizontalAlignment = HorizontalAlignment.Left; return e; }
    }
}
