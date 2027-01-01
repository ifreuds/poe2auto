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
        public string Id = "", Group = "", Name = "", Icon = "", Also = ""; // Also = another word for it that players know
        public string Full { get { return Also.Length > 0 ? Name + " (" + Also + ")" : Name; } }
        public Action Open;
        public Func<string> Line;               // one short line on the card
        public Func<FrameworkElement> Picture;  // the item on the card
    }

    public partial class Hub
    {
        const string HomeIcon = "M4,11 L12,4.5 L20,11 M6.5,9.5 V19.5 H17.5 V9.5", WayIcon = "M12,4 A8,8 0 1 1 11.99,4 M12,8.5 A3.5,3.5 0 1 1 11.99,8.5 M12,4 V8.5 M12,15.5 V20 M4,12 H8.5 M15.5,12 H20",
            MenuTabletIcon = "M5,6 L7,4 H17 L19,6 V18 L17,20 H7 L5,18 Z M12,8 L15,12 L12,16 L9,12 Z", RollIcon = "M19,8 A8,8 0 1 0 20,13 M19.5,4 V8.5 H15", BookIcon = "M5,5 H11 L12,6.5 L13,5 H19 V18.5 H13 L12,20 L11,18.5 H5 Z M12,6.5 V20",
            LogIcon = "M6,4 H18 V20 H6 Z M9,8.5 H15 M9,12 H15 M9,15.5 H12.5", OddsIcon = "M5,19 V12 M10,19 V6 M15,19 V14 M20,19 V9", PriceIcon = "M12,4 H19.5 V11.5 L11.5,19.5 L4.5,12.5 Z M15.5,8 H15.51", MarketIcon = "M4,17 L9.5,11 L13.5,14.5 L20,7.5 M15.5,7.5 H20 V12";

        const string MenuIcon = "M4,5.5 H20 V18.5 H4 Z M9.5,5.5 V18.5", GearIcon = "M10.32,5.93 L10.49,3.23 L13.51,3.23 L13.68,5.93 L15.11,6.52 L17.14,4.73 L19.27,6.86 L17.48,8.89 L18.07,10.32 L20.77,10.49 L20.77,13.51 L18.07,13.68 L17.48,15.11 L19.27,17.14 L17.14,19.27 L15.11,17.48 L13.68,18.07 L13.51,20.77 L10.49,20.77 L10.32,18.07 L8.89,17.48 L6.86,19.27 L4.73,17.14 L6.52,15.11 L5.93,13.68 L3.23,13.51 L3.23,10.49 L5.93,10.32 L6.52,8.89 L4.73,6.86 L6.86,4.73 L8.89,6.52 Z M12,9.2 A2.8,2.8 0 1 1 11.99,9.2";

        internal const double MenuWidth = 232, FoldedWidth = 72, PageWidth = 1180, SmallPage = 1120;

        // The shelves of the home page: name, what it is for, colour.
        static readonly string[][] Shelves = { new[] { "Craft", "Change items with orbs.", "#ff7a61" }, new[] { "Track", "What you spent and got.", "#efb955" }, new[] { "Tools", "Prices, searches, shortcuts.", "#6fd0c0" } };

        List<Place> Places()
        {
            return new List<Place>
            {
                new Place { Id = "way", Group = "Craft", Name = "Waystones", Icon = WayIcon, Open = () => OpenCrafter("way", "craft"), Line = () => LastOf("way", "Craft a full tab, then sort it"), Picture = () => Icons.Get(Icons.Waystone(15), 108, true) },
                new Place { Id = "tab", Group = "Craft", Name = "Tablets", Icon = MenuTabletIcon, Open = () => OpenCrafter("tab", "lists"), Line = () => LastOf("tab", "Craft and sort by price"), Picture = () => Icons.Get("Ritual Tablet", 104, true) },
                new Place { Id = "roll", Group = "Craft", Name = "Chaos rolling", Icon = RollIcon, Open = OpenJewel, Line = () => rolled.Count == 0 ? "Roll one item until it hits" : rolled[rolled.Count - 1].Base + (rolled[rolled.Count - 1].IsHit() ? ", hit" : ", no hit"), Picture = SwordPicture },
                new Place { Id = "mods", Group = "Craft", Name = "Mod book", Icon = BookIcon, Open = OpenBook, Line = () => "Every modifier for " + jewelMods.Kinds.Count + " item types", Picture = () => ArtOfBase("Wyrmscale Coat", 150) },
                new Place { Id = "log", Group = "Track", Name = "Crafting log", Icon = LogIcon, Open = () => OpenLog(), Line = LogLine, Picture = () => ArtOfBase("Gold Amulet", 108) },
                new Place { Id = "odds", Group = "Track", Name = "Tablet chances", Icon = OddsIcon, Open = () => OpenCrafter("tab", "odds"), Line = () => { int n = tabRolls.Used.Sum(o => o.Count); return n == 0 ? "What tablets really roll" : n.ToString("N0", CultureInfo.InvariantCulture) + " rolls counted"; }, Picture = () => Icons.Get("Breach Tablet", 104, true) },
                new Place { Id = "price", Group = "Tools", Name = "Price check", Icon = PriceIcon, Open = () => Go("price"), Line = () => priceNotes.Count == 0 ? "Hover an item, press " + K("price") : priceNotes.Count + (priceNotes.Count == 1 ? " price" : " prices") + " saved", Picture = () => ArtOfBase("Gold Ring", 92) },
                new Place { Id = "market", Group = "Tools", Name = "Market prices", Icon = MarketIcon, Open = () => Go("market"), Line = () => "Currency, uniques and more", Picture = () => Icons.Get("Divine Orb", 96, true) },
                new Place { Id = "search", Group = "Tools", Name = "Stash search", Also = "Regex", Icon = SearchIcon, Open = () => Go("search"), Line = () => searches.Count == 0 ? "Find items in your stash" : searches.Count + (searches.Count == 1 ? " search" : " searches") + " saved", Picture = () => new Border() },
                new Place { Id = "wheel", Group = "Tools", Name = "Quick wheel", Icon = WheelIcon_, Open = () => Go("wheel"), Line = () => "Press " + K("wheel") + " in the game", Picture = () => new Border() }
            };
        }

        // The menu entry of the open page.
        string PlaceNow()
        {
            if (page == "craft") return !Tablets ? "way" : view == "odds" ? "odds" : "tab";
            if (page == "jewel") return jewelView == "craft" ? "log" : "roll";
            return page;
        }

        void OpenCrafter(string which, string where)
        {
            CommitName(); Leave();
            if (kind != which) { kind = which; picked = 0; last = null; setupAt = "source"; }
            Go("craft", where);
        }

        void OpenLog()
        {
            if (jewelMods.Kinds.Count == 0) { OpenJewel(); return; }
            Leave(); CloseStory();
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
        // A higher window has room for more air between the names.
        bool Roomy() { double h = double.IsNaN(root.Height) ? root.ActualHeight : root.Height; return h > 850; }
        bool wasSmall, wasRoomy;

        void MenuFits() { if (loaded && (TooSmall() != wasSmall || Roomy() != wasRoomy)) Render(); }

        Grid WithMenu(UIElement content)
        {
            wasSmall = TooSmall(); wasRoomy = Roomy();
            return Ui.Columns(new double[] { Folded() ? FoldedWidth : MenuWidth, 0 }, Menu(Folded()), content);
        }

        static Brush Soft_(string color, byte from, byte to)
        {
            Color c = (Color)ColorConverter.ConvertFromString(color);
            var b = new LinearGradientBrush(Color.FromArgb(from, c.R, c.G, c.B), Color.FromArgb(to, c.R, c.G, c.B), 0);
            b.Freeze();
            return b;
        }

        static readonly Dictionary<string, Brush[]> SectionBrushes = Shelves.ToDictionary(s => s[0], s => new[] { Ui.Hex(s[2]), Soft_(s[2], 62, 14), Soft_(s[2], 90, 0) }); // the colour, behind the open page, the line beside the name

        FrameworkElement Menu(bool folded)
        {
            string at = PlaceNow();
            bool roomy = Roomy();
            var top = new StackPanel();
            if (!TooSmall())
            {
                string say = folded ? "Show menu" : "Hide menu";
                Button fold = Ui.Raw(Ui.Line(MenuIcon, 22, NameInk), () => { app.MenuHidden = !app.MenuHidden; Changed(); }, Ui.Raised, Ui.Hover, Ui.Picked, 10, 38, 0);
                fold.Width = 38; fold.ToolTip = say; fold.IsEnabled = !running;
                AutomationProperties.SetName(fold, say);
                if (folded) fold.HorizontalAlignment = HorizontalAlignment.Center;
                top.Children.Add((folded ? fold : (FrameworkElement)Ui.Split(Ui.Text("AutoCraft", 18, null, true), fold).At(12)).At(folded ? 0 : 12, 0, 0, 8));
            }
            top.Children.Add(MenuRow(HomeIcon, "Home", at == "home", folded, () => Go("home")));
            string group = "";
            foreach (Place each in Places())
            {
                Place p = each;
                if (p.Group != group)
                {
                    Brush[] c = SectionBrushes[p.Group];
                    if (folded) top.Children.Add(new Border { Height = 1, Background = c[0], Opacity = 0.35, Margin = new Thickness(10, roomy ? 9 : 6, 10, roomy ? 9 : 6) });
                    else
                    {
                        TextBlock name = Ui.Text(p.Group, 13, c[0], true);
                        top.Children.Add(Ui.Columns(new double[] { 0, 0 }, name, new Border { Height = 1, Background = c[2], Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center }).At(12, roomy ? 14 : 9, 12, roomy ? 5 : 3));
                        ((Grid)top.Children[top.Children.Count - 1]).ColumnDefinitions[0].Width = GridLength.Auto;
                    }
                }
                group = p.Group;
                top.Children.Add(MenuRow(p.Icon, p.Name, at == p.Id, folded, () => Visit(p), p.Group, p.Also));
            }
            FrameworkElement pins = MarketPins(folded);
            // prices are no section, so they stay apart from the tools, next to what is always at the bottom
            var low = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (pins != null) low.Children.Add(pins);
            if (HasUpdate)
            {
                Button up = MenuRow(UpdateIcon, updating ? "Updating" : "Update to " + newest.Version, false, folded, () => { if (updating) { settingsAt = "update"; Go("settings"); } else UpdateNow(); });
                up.Background = SectionBrushes["Craft"][1];
                low.Children.Add(up.At(0, 0, 0, 6));
            }
            // alone at the bottom, so that it is found at once
            Button set = MenuRow(GearIcon, "Settings", at == "settings", folded, () => { slotAt = null; Go("settings"); });
            set.Background = at == "settings" ? Ui.Picked : Ui.Raised; set.MinHeight = 42;
            low.Children.Add(set);
            DockPanel.SetDock(low, Dock.Bottom);
            var all = new DockPanel { Margin = new Thickness(12, 12, 12, 12) };
            all.Children.Add(low); all.Children.Add(Keep("menu", top));
            var bar = new Border { Background = Ui.Panel, Child = all };
            AutomationProperties.SetName(bar, "Menu");
            return bar;
        }

        static readonly Brush NameInk = Ui.Hex("#cfc8c9");

        Button MenuRow(string icon, string name, bool on, bool folded, Action open, string section = "", string also = "")
        {
            Brush[] c;
            if (!SectionBrushes.TryGetValue(section, out c)) c = new[] { Ui.Ink, Ui.Hover, Ui.None };
            bool roomy = Roomy();
            FrameworkElement line = Ui.Line(icon, 22, c[0]);
            if (!on) line.Opacity = 0.82;
            TextBlock text = folded ? null : Ui.Text(name, 16, on ? Ui.Ink : NameInk, on);
            if (text != null) text.TextWrapping = TextWrapping.NoWrap;
            FrameworkElement face = folded ? line : Ui.Row(line.At(0, 0, 13), text, also.Length > 0 ? Ui.Hint(also).At(7, 1) : null);
            var g = new Grid { MinHeight = folded ? (roomy ? 42 : 34) : (roomy ? 34 : 30) };
            face.HorizontalAlignment = folded ? HorizontalAlignment.Center : HorizontalAlignment.Left; face.VerticalAlignment = VerticalAlignment.Center;
            if (!folded) face.Margin = new Thickness(10, 0, 0, 0);
            if (on && section.Length > 0) g.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = c[0], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-2, 5, 0, 5) });
            g.Children.Add(face);
            Button b = Ui.Raw(g, open, on ? c[1] : Ui.None, on ? c[1] : Ui.Raised, Ui.Hover, 10, 0, 0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.IsEnabled = !running; // a run needs its own page
            if (on && section.Length > 0) b.ToolTip = "Back to the first page of " + name;
            if (folded) { if (b.ToolTip == null) b.ToolTip = also.Length > 0 ? name + " (" + also + ")" : name; ToolTipService.SetPlacement(b, System.Windows.Controls.Primitives.PlacementMode.Right); }
            AutomationProperties.SetName(b, name + (on ? ", open" : ""));
            return b;
        }

        // ---------- the home page ----------

        FrameworkElement Home()
        {
            var g = new Grid { Margin = new Thickness(36, 20, 36, 16), MaxWidth = 1560 };
            foreach (GridLength h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.RowDefinitions.Add(new RowDefinition { Height = h });
            var top = Ui.Split(Ui.Text("Home", 30, null, true), LastSession());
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
            Button b = Ui.Raw(words, () => { if (p != null) Visit(p); else Go("home"); }, Ui.None, Ui.Raised, Ui.Hover, 12, 44, 12);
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
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(156) });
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

        static readonly Brush DarkEdge = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#e6100e0f"), (Color)ColorConverter.ConvertFromString("#00100e0f"), new Point(0.1, 1), new Point(0.62, 0.3));

        // A drawn scene, the item on it, and the name in the corner.
        Button SceneCard(Place p)
        {
            var g = new Grid();
            var zoom = new ScaleTransform(1, 1, 0.7, 0.5);
            var back = new Border { CornerRadius = new CornerRadius(16), Background = Ui.Panel };
            if (Scene(p.Id) != null) back.Background = new ImageBrush(Scene(p.Id)) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right, RelativeTransform = zoom };
            var light = new Border { CornerRadius = new CornerRadius(16), Background = Ui.Hex("#ffd9c9"), Opacity = 0, IsHitTestVisible = false };
            var lift = new TranslateTransform();
            var size = new ScaleTransform(); // the item gets smaller with the card
            FrameworkElement item = p.Picture();
            var place = new Border { Child = item, RenderTransform = lift, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, p.Id == "mods" ? 8 : p.Id == "roll" ? 14 : 20, p.Id == "roll" ? 0 : 14, 0), LayoutTransform = size };
            TextBlock name = Ui.Text(p.Full, 20, null, true), line = Ui.Text(p.Line(), 14, Ui.Hex("#d3cbcc"));
            line.HorizontalAlignment = HorizontalAlignment.Left;
            var words = Ui.Col(name, line);
            words.VerticalAlignment = VerticalAlignment.Bottom; words.HorizontalAlignment = HorizontalAlignment.Left;
            words.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Color = Colors.Black, Opacity = 1 };
            var dark = new Border { CornerRadius = new CornerRadius(16), Background = DarkEdge, IsHitTestVisible = false }; // keeps the words readable
            g.Children.Add(back); g.Children.Add(light); g.Children.Add(place); g.Children.Add(dark); g.Children.Add(words.At(18, 0, 18, 14));
            g.SizeChanged += delegate { g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 16, 16); line.MaxWidth = Math.Max(120, g.ActualWidth * 0.66); size.ScaleX = size.ScaleY = Math.Max(0.76, Math.Min(1, Math.Min(g.ActualWidth / 320, g.ActualHeight / 176))); };
            Button b = Ui.Raw(g, () => Visit(p), Ui.Panel, Ui.Panel, Ui.Raised, 18, 0, 0);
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

        // The whole sword, as large as the items on the other cards.
        FrameworkElement SwordPicture()
        {
            GearBase b = jewelMods.Base("Greatsword");
            if (b == null) return new Border();
            Image i = Icons.Gear(b.Art, "Two-hand sword", 116);
            i.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0.7 };
            return i;
        }
    }
}
