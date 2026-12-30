// The menu on every page and the home page. A new feature gets one entry in Places().
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AutoCraft
{
    // A page as the menu and the home page show it.
    class Place
    {
        public string Id = "", Group = "", Name = "", Icon = "";
        public Action Open;
        public Func<string> Line;               // one short line on the card
        public Func<FrameworkElement> Picture;  // the item on the card
    }

    // One finished run, for the numbers on the home page.
    public class RunNote
    {
        public string When { get; set; }
        public string What { get; set; }        // "way" or "tab"
        public int Count { get; set; }
        public int Orbs { get; set; }

        public DateTime Time() { DateTime t; return DateTime.TryParse(When, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }

        public static string Ago(DateTime t, DateTime now)
        {
            int days = (now.Date - t.Date).Days;
            return days <= 0 ? "today" : days == 1 ? "yesterday" : days < 7 ? days + " days ago" : "on " + t.ToString("d MMM", CultureInfo.InvariantCulture);
        }

        // Scrolls are not orbs. Only the newest runs are kept, so the settings stay small.
        public static void Add(List<RunNote> all, string what, int count, IDictionary<string, int> used, DateTime now)
        {
            all.Add(new RunNote { When = now.ToString("yyyy-MM-ddTHH:mm:ss"), What = what, Count = count, Orbs = used.Where(u => !u.Key.StartsWith("Scroll")).Sum(u => u.Value) });
            if (all.Count > 200) all.RemoveRange(0, all.Count - 200);
        }
    }

    public partial class Hub
    {
        const string HomeIcon = "M4,11 L12,4.5 L20,11 M6.5,9.5 V19.5 H17.5 V9.5", WayIcon = "M12,4 A8,8 0 1 1 11.99,4 M12,8.5 A3.5,3.5 0 1 1 11.99,8.5 M12,4 V8.5 M12,15.5 V20 M4,12 H8.5 M15.5,12 H20",
            MenuTabletIcon = "M5,6 L7,4 H17 L19,6 V18 L17,20 H7 L5,18 Z M12,8 L15,12 L12,16 L9,12 Z", RollIcon = "M19,8 A8,8 0 1 0 20,13 M19.5,4 V8.5 H15", BookIcon = "M5,5 H11 L12,6.5 L13,5 H19 V18.5 H13 L12,20 L11,18.5 H5 Z M12,6.5 V20",
            LogIcon = "M6,4 H18 V20 H6 Z M9,8.5 H15 M9,12 H15 M9,15.5 H12.5", OddsIcon = "M5,19 V12 M10,19 V6 M15,19 V14 M20,19 V9", FoldIcon = "M13.5,6 L7.5,12 L13.5,18 M19.5,6 L13.5,12 L19.5,18", UnfoldIcon = "M4.5,6 L10.5,12 L4.5,18 M10.5,6 L16.5,12 L10.5,18";

        internal const double MenuWidth = 232, FoldedWidth = 72, PageWidth = 1180, SmallPage = 1120;

        // The shelves of the home page: name, what it is for, colour.
        static readonly string[][] Shelves = { new[] { "Craft", "Change items with orbs.", "#ff7a61" }, new[] { "Track", "What you spent and got.", "#efb955" }, new[] { "Market", "What things are worth.", "#6fd0c0" } };

        List<Place> Places()
        {
            return new List<Place>
            {
                new Place { Id = "way", Group = "Craft", Name = "Waystones", Icon = WayIcon, Open = () => OpenCrafter("way", "craft"), Line = () => LastOf("way", "Craft a full tab, then sort it"), Picture = () => Icons.Get(Icons.Waystone(15), 108, true) },
                new Place { Id = "tab", Group = "Craft", Name = "Tablets", Icon = MenuTabletIcon, Open = () => OpenCrafter("tab", "craft"), Line = () => LastOf("tab", "Craft and sort by price"), Picture = () => Icons.Get("Ritual Tablet", 104, true) },
                new Place { Id = "roll", Group = "Craft", Name = "Gear rolling", Icon = RollIcon, Open = OpenJewel, Line = () => rolled.Count == 0 ? "Roll one item until it hits" : rolled[rolled.Count - 1].Base + (rolled[rolled.Count - 1].IsHit() ? ", hit" : ", no hit"), Picture = SwordPicture },
                new Place { Id = "mods", Group = "Craft", Name = "Mod book", Icon = BookIcon, Open = OpenModBook, Line = () => "Every modifier for " + jewelMods.Kinds.Count + " item types", Picture = () => ArtOfBase("Wyrmscale Coat", 150) },
                new Place { Id = "log", Group = "Track", Name = "Crafting log", Icon = LogIcon, Open = () => OpenLog(), Line = LogLine, Picture = () => ArtOfBase("Gold Amulet", 108) },
                new Place { Id = "odds", Group = "Track", Name = "Tablet chances", Icon = OddsIcon, Open = () => OpenCrafter("tab", "odds"), Line = () => { int n = tabRolls.Used.Sum(o => o.Count); return n == 0 ? "What tablets really roll" : n.ToString("N0", CultureInfo.InvariantCulture) + " rolls counted"; }, Picture = () => Icons.Get("Breach Tablet", 104, true) }
            };
        }

        // The menu entry of the open page.
        string PlaceNow()
        {
            if (page == "craft") return !Tablets ? "way" : view == "odds" ? "odds" : "tab";
            if (page == "jewel") return jewelView == "craft" ? "log" : jewelView == "mods" ? "mods" : "roll";
            return page;
        }

        void OpenCrafter(string which, string where)
        {
            CommitName();
            if (kind != which) { kind = which; picked = 0; last = null; setupAt = "source"; }
            Go("craft", where);
        }

        void OpenModBook()
        {
            if (jewelMods.Kinds.Count == 0) { OpenJewel(); return; } // says what is missing
            result = null; resultText = ""; jewelPick = null; jewelView = "mods";
            Go("jewel");
        }

        void OpenLog()
        {
            if (jewelMods.Kinds.Count == 0) { OpenJewel(); return; }
            result = null; resultText = ""; jewelPick = null; jewelView = "craft";
            UseRates();
            Go("jewel");
        }

        string LastOf(string what, string none)
        {
            RunNote n = app.Runs.LastOrDefault(r => r.What == what && r.Count > 0);
            return n == null ? none : n.Count + " done " + RunNote.Ago(n.Time(), DateTime.Now);
        }

        string LogLine()
        {
            if (crafts.Count == 0) return "What an item really cost";
            int sale = crafts.Count(c => c.Status == CraftRecord.ForSale), open = crafts.Count(c => c.Status == CraftRecord.Crafting);
            return sale > 0 ? sale + (sale == 1 ? " item" : " items") + " not sold yet" : open > 0 ? open + (open == 1 ? " item" : " items") + " in work" : crafts.Count + (crafts.Count == 1 ? " item" : " items");
        }

        // ---------- the menu ----------

        double Wide() { return double.IsNaN(root.Width) ? root.ActualWidth : root.Width; }

        // A small window has no room for the names next to a page.
        bool TooSmall() { double w = Wide(); return w > 0 && w < MenuWidth + SmallPage; }
        bool Folded() { return app.MenuHidden || TooSmall(); }
        bool wasSmall;

        void MenuFits() { if (loaded && TooSmall() != wasSmall) Render(); }

        FrameworkElement WithMenu(UIElement content)
        {
            wasSmall = TooSmall();
            return Ui.Columns(new double[] { Folded() ? FoldedWidth : MenuWidth, 0 }, Menu(Folded()), content);
        }

        FrameworkElement Menu(bool folded)
        {
            string at = PlaceNow();
            var top = new StackPanel();
            if (!folded) top.Children.Add(Ui.Text("AutoCraft", 18, null, true).At(14, 8, 0, 14));
            top.Children.Add(MenuRow(HomeIcon, "Home", at == "home", folded, () => Go("home")));
            string group = "";
            foreach (Place p in Places())
            {
                if (p.Group != group) top.Children.Add(folded ? (UIElement)new Border { Height = 1, Background = Ui.Hover, Margin = new Thickness(8, 7, 8, 7) } : Ui.Hint(p.Group).At(14, 14, 0, 4));
                group = p.Group;
                top.Children.Add(MenuRow(p.Icon, p.Name, at == p.Id, folded, p.Open));
            }
            var low = new StackPanel();
            FrameworkElement pins = Pinned(folded);
            if (pins != null) low.Children.Add(pins);
            if (HasUpdate) low.Children.Add(MenuRow(UpdateIcon, updating ? "Updating" : "Update to " + newest.Version, false, folded, () => { settingsAt = "update"; Go("settings"); }, Ui.Ember));
            low.Children.Add(MenuRow(Ui.Sliders, "Settings", at == "settings", folded, () => { slotAt = null; Go("settings"); }));
            if (!TooSmall())
            {
                Button fold = MenuRow(folded ? UnfoldIcon : FoldIcon, folded ? "Show menu" : "Hide menu", false, folded, () => { app.MenuHidden = !app.MenuHidden; Changed(); });
                fold.Background = Ui.Raised; fold.Foreground = Ui.Ink; fold.IsEnabled = true;
                low.Children.Add(fold.At(0, 4));
            }
            DockPanel.SetDock(low, Dock.Bottom);
            var all = new DockPanel { Margin = new Thickness(12, 12, 12, 12) };
            all.Children.Add(low); all.Children.Add(Ui.Scroll(top));
            var bar = new Border { Background = Ui.Panel, Child = all };
            AutomationProperties.SetName(bar, "Menu");
            return bar;
        }

        // Filled by the market page, when there is one.
        FrameworkElement Pinned(bool folded) { return null; }

        Button MenuRow(string icon, string name, bool on, bool folded, Action open, Brush color = null)
        {
            Brush c = color ?? (on ? Ui.Ink : Ui.Dim);
            FrameworkElement line = Ui.Line(icon, 22, c);
            TextBlock text = folded ? null : Ui.Text(name, 16, c);
            if (text != null) text.TextWrapping = TextWrapping.NoWrap;
            Button b = Ui.Raw(folded ? line : (UIElement)Ui.Row(line.At(0, 0, 14), text), open, on ? Ui.Hover : Ui.None, on ? Ui.Hover : Ui.Raised, Ui.Hover, 12, 42, folded ? 0 : 12);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = folded ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            b.IsEnabled = !running; // a run needs its own page
            if (folded) { b.ToolTip = name; ToolTipService.SetPlacement(b, System.Windows.Controls.Primitives.PlacementMode.Right); }
            AutomationProperties.SetName(b, name + (on ? ", open" : ""));
            return b.At(0, 0, 0, 2);
        }

        // ---------- the home page ----------

        FrameworkElement Home()
        {
            var g = new Grid { Margin = new Thickness(36, 20, 36, 16), MaxWidth = 1560 };
            foreach (GridLength h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            var top = Ui.Split(Ui.Text("Home", 30, null, true), Ui.Row(UpdateButton(), LastSession()));
            FrameworkElement numbers = app.Currency.Tab.Set ? Numbers() : FirstStep();
            List<Place> all = Places();
            var shelves = new Grid();
            foreach (string[] s in Shelves)
            {
                List<Place> here = all.Where(p => p.Group == s[0]).ToList();
                if (here.Count == 0) continue;
                shelves.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 128, MaxHeight = 212 });
                FrameworkElement row = Shelf(s, here).At(0, 0, 0, 14);
                Grid.SetRow(row, shelves.RowDefinitions.Count - 1);
                shelves.Children.Add(row);
            }
            bool bag = app.Currency.Tab.Set;
            var ready = new TextBlock { FontSize = 14, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center };
            ready.Inlines.Add(new System.Windows.Documents.Run(bag ? "Ready. " : "") { Foreground = Green });
            ready.Inlines.Add(new System.Windows.Documents.Run((bag ? "The currency tab is set. " : "") + "League: " + (app.League.Length > 0 ? app.League : "not set") + "."));
            var foot = Ui.Split(ready, Ui.Hint("This product isn't affiliated with or endorsed by Grinding Gear Games in any way."));
            Grid.SetRow(numbers, 1); Grid.SetRow(shelves, 2); Grid.SetRow(foot, 3);
            g.Children.Add(top); g.Children.Add(numbers.At(0, 14, 0, 18)); g.Children.Add(shelves); g.Children.Add(foot);
            return g;
        }

        UIElement LastSession()
        {
            if (string.IsNullOrEmpty(app.LastRun)) return null;
            string at = app.LastAt;
            Place p = Places().FirstOrDefault(x => x.Id == at);
            var words = Ui.Row(Ui.Text("Last session:", 16, Ui.Dim).At(0, 0, 8), Ui.Limit(Ui.Text(app.LastRun), 420), Ui.Line(Ui.Next, 18, Ui.Ember).At(8));
            Button b = Ui.Raw(words, () => { if (p != null) p.Open(); else Go("home"); }, Ui.None, Ui.Raised, Ui.Hover, 12, 44, 12);
            b.IsEnabled = p != null;
            AutomationProperties.SetName(b, "Last session: " + app.LastRun);
            return b;
        }

        FrameworkElement FirstStep()
        {
            return Message(Ui.Amber, "First, show the app your currency tab", "Every crafter needs it. You do it once.", Ui.Primary("Set it", () => { settingsAt = "currency"; slotAt = null; Go("settings"); }).At(24));
        }

        FrameworkElement Numbers()
        {
            DateTime from = DateTime.Now.Date.AddDays(-6);
            List<JewelRecord> r = rolled.Where(x => x.Time() >= from).ToList();
            JewelTotals t = JewelTotals.Of(r, x => CraftOf(x) != null);
            DateTime at;
            CraftTotals c = CraftTotals.Of(crafts.Where(x => DateTime.TryParse(x.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out at) && at >= from));
            List<RunNote> runs = app.Runs.Where(x => x.Time() >= from).ToList();
            double profit = t.Profit + c.Profit;
            int sold = t.Done + c.Sold - c.NoWorth + c.Failed, sale = t.Unsold + c.ForSale, orbs = t.Spent + runs.Sum(x => x.Orbs), done = runs.Sum(x => x.Count);
            Func<string, string, Brush, FrameworkElement> cell = (big, small, color) => { TextBlock b = Ui.Text(big, 24, color, true); b.TextWrapping = TextWrapping.NoWrap; return Ui.Col(b, Ui.Hint(small)); };
            return ShelfRow(Ui.Text("Your last 7 days", 16, Ui.Dim), new UIElement[]
            {
                cell(sold == 0 ? "-" : Money(profit, true), sold == 0 ? "nothing sold yet" : "profit from sold items", sold == 0 ? Ui.Dim : Gain(profit)),
                cell(sale + (sale == 1 ? " item" : " items"), "not sold yet", sale == 0 ? Ui.Dim : Ui.Ink),
                cell(orbs.ToString("N0", CultureInfo.InvariantCulture) + (orbs == 1 ? " orb" : " orbs"), "used by the app", orbs == 0 ? Ui.Dim : Ui.Ink),
                cell(done.ToString("N0", CultureInfo.InvariantCulture), "waystones and tablets done", done == 0 ? Ui.Dim : Ui.Ink)
            });
        }

        // A name on the left and four equal columns.
        static Grid ShelfRow(UIElement name, IList<UIElement> cells)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            g.Children.Add(name);
            for (int i = 0; i < 4; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition());
                if (i >= cells.Count) continue;
                var box = new Border { Child = cells[i], Margin = new Thickness(i == 0 ? 0 : 7, 0, i == 3 ? 0 : 7, 0) };
                Grid.SetColumn(box, i + 1);
                g.Children.Add(box);
            }
            return g;
        }

        FrameworkElement Shelf(string[] s, List<Place> places)
        {
            var words = Ui.Col(Ui.Text(s[0], 24, null, true), Ui.Hint(s[1]).At(0, 2));
            words.VerticalAlignment = VerticalAlignment.Center;
            var name = new Border { BorderBrush = Ui.Hex(s[2]), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(14, 10, 12, 10), Child = words, VerticalAlignment = VerticalAlignment.Center };
            return ShelfRow(name, places.Select(p => (UIElement)SceneCard(p)).ToList());
        }

        static readonly Dictionary<string, BitmapSource> Scenes = new Dictionary<string, BitmapSource>();

        static BitmapSource Scene(string id)
        {
            BitmapSource b;
            if (Scenes.TryGetValue(id, out b)) return b;
            using (Stream s = typeof(Hub).Assembly.GetManifestResourceStream("scene-" + id + ".jpg"))
                if (s != null) { b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); b.Freeze(); }
            return Scenes[id] = b;
        }

        // A drawn scene, the item on it, and the name in the corner.
        Button SceneCard(Place p)
        {
            var g = new Grid();
            var zoom = new ScaleTransform(1, 1, 0.7, 0.5);
            var back = new Border { CornerRadius = new CornerRadius(16), Background = Ui.Panel };
            if (Scene(p.Id) != null) back.Background = new ImageBrush(Scene(p.Id)) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right, RelativeTransform = zoom };
            var light = new Border { CornerRadius = new CornerRadius(16), Background = Ui.Hex("#ffd9c9"), Opacity = 0, IsHitTestVisible = false };
            var lift = new TranslateTransform();
            FrameworkElement item = p.Picture();
            var place = new Border { Child = item, RenderTransform = lift, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            if (p.Id == "roll") { place.Margin = new Thickness(0, -14, -92, -160); place.VerticalAlignment = VerticalAlignment.Top; } // only the hilt, so it is easy to recognise
            TextBlock name = Ui.Text(p.Name, 20, null, true), line = Ui.Text(p.Line(), 14, Ui.Hex("#d3cbcc"));
            var words = Ui.Col(name, line);
            words.VerticalAlignment = VerticalAlignment.Bottom; words.HorizontalAlignment = HorizontalAlignment.Left;
            words.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Color = Colors.Black, Opacity = 1 };
            g.Children.Add(back); g.Children.Add(light); g.Children.Add(place); g.Children.Add(words.At(18, 0, 18, 14));
            g.SizeChanged += delegate { g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 16, 16); line.MaxWidth = Math.Max(90, g.ActualWidth * 0.62); };
            Button b = Ui.Raw(g, p.Open, Ui.Panel, Ui.Panel, Ui.Raised, 18, 0, 0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.VerticalAlignment = VerticalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
            b.IsEnabled = !running;
            AutomationProperties.SetName(b, p.Name);
            Action<bool> hover = on =>
            {
                Func<double, DoubleAnimation> to = v => new DoubleAnimation(v, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 220 : 0)) { EasingFunction = new QuadraticEase() };
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, to(on ? 1.05 : 1)); zoom.BeginAnimation(ScaleTransform.ScaleYProperty, to(on ? 1.05 : 1));
                lift.BeginAnimation(TranslateTransform.YProperty, to(on ? -5 : 0));
                light.BeginAnimation(OpacityProperty, to(on ? 0.07 : 0));
            };
            b.MouseEnter += delegate { hover(true); };
            b.MouseLeave += delegate { hover(false); };
            return b;
        }

        FrameworkElement ArtOfBase(string name, double height)
        {
            GearBase b = jewelMods.Base(name);
            return b == null ? new Border() : (FrameworkElement)Icons.Art(b.Art, height, true);
        }

        // The sword is dark, so it gets more light.
        FrameworkElement SwordPicture()
        {
            GearBase b = jewelMods.Base("Greatsword");
            if (b == null) return new Border();
            Image i = Icons.Art(b.Art, 330);
            var src = i.Source as BitmapSource;
            if (src != null) i.Source = Brighter(src, 1.5);
            i.RenderTransformOrigin = new Point(0.5, 0.5);
            i.RenderTransform = new RotateTransform(16);
            return i;
        }

        static BitmapSource Brighter(BitmapSource s, double by)
        {
            var f = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int row = f.PixelWidth * 4;
            var px = new byte[row * f.PixelHeight];
            f.CopyPixels(px, row, 0);
            for (int i = 0; i < px.Length; i++) if (i % 4 != 3) px[i] = (byte)Math.Min(255, px[i] * by);
            BitmapSource b = BitmapSource.Create(f.PixelWidth, f.PixelHeight, 96, 96, PixelFormats.Bgra32, null, px, row);
            b.Freeze();
            return b;
        }
    }
}
