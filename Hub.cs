// The hub: Home, Waystones, Tablets and Settings (HubJewel.cs: gear rolling). Pages are built in code and built again after a change.
// HubRun.cs has the files, hotkeys and runs, Ui.cs the look.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoCraft
{
    // One line of waystone-mods.json.
    public class WaystoneMod
    {
        public string Name { get; set; }
        public string Short { get; set; }
        public string Text { get; set; }
        public string Affix { get; set; }
        public string Group { get; set; }
        public int Drop { get; set; }
        public int Effect { get; set; }
        public int Rarity { get; set; }
        public int Packs { get; set; }
        public int Magic { get; set; }

        public string Gives()
        {
            var l = new List<string>();
            Action<int, string> add = (n, what) => { if (n > 0) l.Add("+" + n + "% " + what); };
            add(Drop, "drop"); add(Effect, "effect"); add(Rarity, "rarity"); add(Packs, "packs"); add(Magic, "magic and rare");
            return string.Join(", ", l.ToArray());
        }
    }

    // A position the player saves with F6: a tab, two corners, or one slot.
    class Spot
    {
        public string Id = "", Name = "", Icon = "", Where = "";
        public TabRef Tab;                     // a tab, maybe inside a folder
        public Func<Pt>[] Get;                 // or one or two points, which have a pre-set position
        public Action<Pt>[] Put;
        public string[] Ask;
        public Func<bool> ByHand = () => false;
        public Action Auto;
        public bool Ok { get { return Tab == null || Tab.Tab.Set; } }
    }

    public partial class Hub : Window
    {
        public const string Version = "1.10"; // raise with every build that is handed out

        string page = "home", kind = "way", view = "craft"; // page: home / craft / jewel / settings, see PlaceNow()
        int mode;          // 0 craft and sort, 1 craft only, 2 sort only
        int picked;        // rule or filter
        bool more, details;
        string find = "", picking;       // "must" or "never" while the modifier picker is open, "league" for that list
        string setupAt = "source", settingsAt = "currency", slotAt;
        int step;                        // which point of the current spot comes next
        bool? inFolder; bool folderAgain, setByHand;
        Pt lastFolder = new Pt();
        Dictionary<string, SlotCheck.Answer> answers;
        Action commitName;
        bool loaded;
        readonly Grid root = new Grid();
        readonly Border body = new Border(), toast = new Border { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
        DispatcherTimer toastTimer;
        readonly Dictionary<string, double> scrolled = new Dictionary<string, double>();

        WaystoneConfig Cfg { get { return kind == "tab" ? tab : way; } }
        bool Tablets { get { return kind == "tab"; } }
        string Things { get { return Tablets ? "tablets" : "waystones"; } }

        public Hub() : this(false) { }

        internal Hub(bool demo)
        {
            this.demo = demo;
            PriceBook.ChaosNow = ChaosNow;
            Title = "AutoCraft";
            Background = Ui.Bg; Foreground = Ui.Ink; FontFamily = Ui.Font; FontSize = 16;
            UseLayoutRounding = true;
            Resources = Ui.Shared();
            SizeToContent = SizeToContent.WidthAndHeight;
            root.Width = MenuWidth + PageWidth; root.Height = 740;
            root.SizeChanged += delegate { MenuFits(); };
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            root.Children.Add(body); root.Children.Add(toast); root.Children.Add(guide);
            PreviewKeyDown += GuideKeys;
            if (demo) { var free = new Canvas(); free.Children.Add(root); Content = free; } // not cut off at the edge of a small screen
            else Content = root;
            if (!demo) Icons.DownloadInBackground(Dispatcher);
            string problem = Load();
            if (app.LookForUpdates) LookForUpdate(false);
            foreach (TabRef t in new[] { app.Currency, way.Source, tab.Source }) if (t.Folder.Set) lastFolder = t.Folder;
            loaded = true;
            ApplyShared();
            Topmost = app.OnTop;
            Render();
            if (problem != null) Toast(problem, null, null);
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                Win32.DarkTitle(handle);
                HwndSource.FromHwnd(handle).AddHook(Hook);
                Hotkeys(true);
            };
            Loaded += delegate
            {
                if (demo) return; // the pictures need the full size, whatever the screen
                // from here on the window can be resized, and a small screen gets a smaller window
                Rect area = SystemParameters.WorkArea;
                SizeToContent = SizeToContent.Manual;
                root.Width = double.NaN; root.Height = double.NaN;
                MinWidth = FoldedWidth + SmallPage; MinHeight = 600;
                if (ActualHeight > area.Height) { Height = area.Height; Top = area.Top; }
                if (ActualWidth > area.Width) { Width = area.Width; Left = area.Left; }
            };
            Closing += Quit;
            BitmapSource i = Icons.Picture(Icons.Waystone(15));
            if (i != null) Icon = i;
        }

        // ---------- pages ----------

        void Render()
        {
            CommitName();
            commitName = null;
            body.Child = WithMenu(page == "home" ? Home() : page == "settings" ? Settings() : page == "jewel" ? Gear() : Crafter());
            if (loaded && !demo) Dispatcher.BeginInvoke((Action)GuideFirstTime, DispatcherPriority.Background);
        }

        void Go(string page, string view = null)
        {
            Save();
            this.page = page;
            if (view != null) this.view = view;
            picking = null; find = ""; ResetStep();
            Render();
        }

        void ResetStep() { step = 0; inFolder = null; folderAgain = false; setByHand = false; }

        void Changed() { Save(); Render(); }

        void CommitName() { Action c = commitName; if (c != null) c(); }

        // Lists keep their place when the page is built again.
        ScrollViewer Keep(string key, UIElement child)
        {
            ScrollViewer s = Ui.Scroll(child);
            double at;
            if (scrolled.TryGetValue(key, out at)) s.Loaded += delegate { s.ScrollToVerticalOffset(at); };
            s.ScrollChanged += delegate(object o, ScrollChangedEventArgs e) { if (e.VerticalChange != 0 && s.IsLoaded) scrolled[key] = s.VerticalOffset; };
            return s;
        }

        void Toast(string text, string action, Action what)
        {
            if (toastTimer != null) toastTimer.Stop();
            Action hide = () => { toast.Child = null; };
            var line = Ui.Row(Ui.Dot(action != null ? Ui.Quiet : Ui.Amber).At(0, 0, 14), Ui.Text(text));
            ((TextBlock)line.Children[1]).MaxWidth = 700;
            if (action != null) line.Children.Add(Ui.Second(action, () => { hide(); what(); }).At(20));
            line.Children.Add(Ui.Icon(Ui.Cross, "Close", hide).At(6));
            toast.Child = Ui.Box(line, 12, Ui.Hover, 16).At(20, 0, 20, 24);
            toastTimer = After(action != null ? 8000 : 7000, hide);
        }

        static Button Card(string title, string text, Action go, params UIElement[] pictures)
        {
            StackPanel p = Ui.Row(pictures);
            p.HorizontalAlignment = HorizontalAlignment.Center; p.Margin = new Thickness(0, 0, 0, 70);
            return Card(title, text, go, p);
        }

        static Button Card(string title, string text, Action go, FrameworkElement p)
        {
            var g = new Grid();
            var glow = new RadialGradientBrush { Center = new Point(0.5, 0.35), GradientOrigin = new Point(0.5, 0.35), RadiusX = 0.55, RadiusY = 0.6 };
            glow.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#4dc63a25"), 0));
            glow.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00c63a25"), 1));
            g.Children.Add(new Border { Background = glow, CornerRadius = new CornerRadius(24) });
            g.Children.Add(p);
            var words = Ui.Split(Ui.Col(Ui.Text(title, 24, null, true), Ui.Text(text, 16, Ui.Dim).At(0, 4)), Ui.Line(Ui.Next, 28, Ui.Ember));
            words.VerticalAlignment = VerticalAlignment.Bottom;
            g.Children.Add(words.At(32, 0, 28, 28));
            Button b = Ui.Raw(g, go, Ui.Panel, Ui.Raised, Ui.Hover, 24, 380, 0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(b, title);
            return b;
        }

        const string Help = "M12,3.5 A8.5,8.5 0 1 1 11.99,3.5 M9.4,9.6 A2.7,2.7 0 1 1 12,12.4 V13.8 M12,16.8 V16.81";

        FrameworkElement TopBar(string title, UIElement middle, UIElement right)
        {
            var g = Ui.Columns(new double[] { 0, 1, 0 }, Ui.Row(Ui.Text(title, 22, null, true), GuideNow() == null ? null : Ui.Icon(Help, "How this page works", () => OpenGuide(GuideNow())).At(4)), middle, right);
            g.ColumnDefinitions[1].Width = GridLength.Auto;
            g.MinHeight = 46;
            return g.At(28, 16, 24, 12);
        }

        // To a page that belongs to this one.
        Button Link(string name, Action go)
        {
            Button b = Ui.Raw(Ui.Row(Ui.Text(name, 16, Ui.Dim), Ui.Line(Ui.Next, 18, Ui.Ember).At(6)), go, Ui.None, Ui.Raised, Ui.Hover, 12, 44, 12);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.IsEnabled = !running;
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        static Grid Page(UIElement top, UIElement rest)
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(rest, 1);
            g.Children.Add(top); g.Children.Add(rest);
            return g;
        }

        // List on the left, one panel on the right.
        static Grid TwoParts(UIElement list, UIElement panel) { return Ui.Columns(new double[] { 330, 20, 0 }, list, null, panel).At(24, 4, 24, 24); }

        FrameworkElement Crafter()
        {
            if (view == "odds") return Page(TopBar("Tablet chances", null, Link("Go to Tablets", () => OpenCrafter("tab", "craft"))), OddsPage());
            int open = Spots().Count(s => !s.Ok) + (app.Currency.Tab.Set ? 0 : 1);
            var parts = new List<object> { "craft", "Craft", "sort", "Sorting", "setup", open > 0 ? "Setup (" + open + ")" : "Setup" };
            if (Tablets) { parts.InsertRange(2, new object[] { "goals", "Good modifiers" });}
            else if (view == "goals") view = "sort";
            var tabs = Ui.Seg(view, v => { if (v != view) { picking = null; find = ""; } Go("craft", v); }, parts.ToArray()).Center();
            Button swap = Tablets ? Link("Tablet chances", () => OpenCrafter("tab", "odds")) : null;
            return Page(TopBar(Tablets ? "Tablets" : "Waystones", tabs, swap), running || view == "craft" ? Craft() : view == "goals" ? Goals() : view == "sort" ? (Tablets ? Filters() : Rules()) : Setup());
        }

        // ---------- craft ----------

        // What a missing setting is called, and where it is set.
        Tuple<string, Action> Problem(string missing)
        {
            Func<string, string, Tuple<string, Action>> at = (text, id) => Tuple.Create<string, Action>(text, () => { setupAt = id; Go("craft", "setup"); });
            if (missing == "source tab") return at("The tab with your " + Things + " is not set", "source");
            if (missing == "currency tab") return Tuple.Create<string, Action>("The currency tab is not set", () => { settingsAt = "currency"; slotAt = null; Go("settings"); });
            if (missing.StartsWith("tab \"")) { string n = missing.Substring(5, missing.Length - 6); return at("The tab " + n + " is not set", "t:" + n); }
            if (missing == "a good modifier") return Tuple.Create<string, Action>("Pick your good modifiers first", () => Go("craft", "goals"));
            if (missing.StartsWith("a good prefix")) { string t = missing.Substring(missing.LastIndexOf(' ') + 1); return Tuple.Create<string, Action>(t + " needs a good prefix and a good suffix", () => { goalType = t; Go("craft", "goals"); }); }
            if (missing.StartsWith("a filter that")) return Tuple.Create<string, Action>("One filter can never fit a tablet, check what it asks for", () => Go("craft", "sort"));
            if (missing.Contains("filter")) return Tuple.Create<string, Action>(missing.StartsWith("at least") ? "Add a sorting filter, or choose Craft only" : "A filter has no tab name", () => Go("craft", "sort"));
            if (missing.Contains("rule")) return Tuple.Create<string, Action>("Add a sorting rule first", () => Go("craft", "sort"));
            return at("Not set yet: " + missing, "slots");
        }

        FrameworkElement Message(Brush dot, string title, string text, UIElement button)
        {
            return Ui.Box(Ui.Split(Ui.Columns(new double[] { 28, 0 }, Ui.Dot(dot), Ui.Col(Ui.Text(title, 16, null, true), text.Length > 0 ? Ui.Text(text, 16, Ui.Dim) : null)), button), 20, null, 18);
        }

        FrameworkElement Craft()
        {
            string icon = Tablets ? "Breach Tablet" : Icons.Waystone(way.StartTier);
            StackPanel p;
            if (running)
            {
                p = Ui.Col(Icons.Get(now.Icon.Length > 0 ? now.Icon : icon, 96, true), Ui.Text(now.Title, 18, Ui.Ember, true).Center().At(0, 14),
                    now.Total > 0 ? Ui.Text(now.Done.ToString(), 72, null, true).Center() : null, now.Total > 0 ? Ui.Text("of " + now.Total, 16, Ui.Dim).Center() : null);
                string[] names = Tablets ? Step.Tab : Step.Way;
                var bars = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Width = 640, Margin = new Thickness(0, 30, 0, 30) };
                for (int i = 0; i < names.Length; i++)
                {
                    // tablets jump between currencies, so only the current one is certain
                    double part = i == now.Index ? (now.Total > 0 ? now.Done / (double)now.Total : 0) : !Tablets && i < now.Index ? 1 : 0;
                    var line = new Grid { Height = 5, Margin = new Thickness(4, 0, 4, 8) };
                    line.Children.Add(new Border { Background = Ui.Track, CornerRadius = new CornerRadius(2.5) });
                    line.Children.Add(new Border { Background = Ui.Fill, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, (640.0 / names.Length - 8) * part) });
                    bars.Children.Add(Ui.Col(line, Ui.Text(names[i], 14, i == now.Index ? Ui.Ink : Ui.Dim).Center()));
                }
                p.Children.Add(bars);
                p.Children.Add(Ui.Second("Stop (F9)", () => stopFlag = true).Center());
                p.VerticalAlignment = VerticalAlignment.Center; p.HorizontalAlignment = HorizontalAlignment.Center;
                return p;
            }
            if (last != null && last.Tablets == Tablets) return Result();

            List<string> missing = Tablets ? tab.MissingSetup(mode != 2, mode != 1, tabMods) : way.Missing(mode != 2, mode != 1);
            FrameworkElement start;
            if (missing.Count > 0)
            {
                Tuple<string, Action> first = Problem(missing[0]);
                start = Message(Ui.Amber, first.Item1, missing.Count == 1 ? "Then you are ready." : missing.Count + " things to set before you can start.", Ui.Primary("Set it", first.Item2).At(24));
                start.MinWidth = 560;
            }
            else start = Ui.Primary("Start (F8)", () => Start(mode != 2, mode != 1)).At(0, 4);
            var amount = new List<object> { 0, "Whole tab", 3, "Try 3 first" };
            if (Cfg.StoneLimit != 0 && Cfg.StoneLimit != 3) { amount.Add(Cfg.StoneLimit); amount.Add("First " + Cfg.StoneLimit); }
            p = Ui.Col(Icons.Get(icon, 124, true), Ui.Text(missing.Count > 0 ? "Almost ready" : "Ready to craft", 34, null, true).Center().At(0, 24),
                Ui.Text("Open your stash in the game first. Don't touch the mouse during a run.", 16, Ui.Dim).Center().At(0, 8, 0, 30),
                Ui.Row(Ui.Seg(mode, v => { mode = v; Render(); }, 0, "Craft and sort", 1, "Craft only", 2, "Sort only"), Ui.Seg(Cfg.StoneLimit, v => { Cfg.StoneLimit = v; Changed(); }, amount.ToArray()).At(14)).Center(),
                start.Center().At(0, 32));
            p.VerticalAlignment = VerticalAlignment.Center;
            return p.At(0, 0, 0, 30);
        }

        FrameworkElement Result()
        {
            RunResult r = last;
            var p = new StackPanel { MaxWidth = 760 };
            Button again = Ui.Primary(r.Finished ? "Run again (F8)" : "Continue (F8)", () => Start(mode != 2, mode != 1));
            if (!r.Finished) p.Children.Add(Message(Ui.Amber, r.End, r.End.StartsWith("Out of currency") ? "Refill the tab, then continue. Finished " + Things + " are skipped." : r.Error ? "Check your cursor and your inventory, then continue. Finished " + Things + " are skipped." : "You can go on where it stopped.", again.At(24)).At(0, 0, 0, 28));
            var count = new TextBlock { VerticalAlignment = VerticalAlignment.Bottom };
            count.Inlines.Add(new Run(r.Count.ToString()) { FontSize = 64, FontWeight = FontWeights.SemiBold });
            count.Inlines.Add(new Run("   " + r.Text().Substring(r.Count.ToString().Length + 1)) { FontSize = 18, Foreground = Ui.Dim });
            p.Children.Add(count);
            var rows = r.Sorted.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
            if (r.Left > 0) rows.Add(new KeyValuePair<string, int>("Stayed", r.Left));
            int most = rows.Count == 0 ? 1 : rows.Max(x => x.Value);
            foreach (KeyValuePair<string, int> x in rows)
            {
                var line = new Grid { Height = 12, VerticalAlignment = VerticalAlignment.Center };
                line.Children.Add(new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(6) });
                line.Children.Add(new Border { Background = x.Key == "Stayed" ? Ui.Quiet : Ui.Fill, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(12, 520.0 * x.Value / most) });
                line.Width = 520; line.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(Ui.Columns(new double[] { 160, 540, 0 }, Ui.Limit(Ui.Text(x.Key, 16, null, true), 150), line, Ui.Text(x.Value.ToString(), 16, null, true)).At(0, 8));
            }
            var used = Ui.Wrap();
            foreach (KeyValuePair<string, int> x in r.Used.Where(x => x.Value > 0))
                used.Children.Add(Ui.Row(Icons.Get(x.Key, 40).At(0, 0, 12), Ui.Col(Ui.Text(x.Value.ToString(), 16, null, true), Ui.Hint(x.Key))).At(0, 0, 30));
            if (used.Children.Count > 0) p.Children.Add(Ui.Box(used, 20).At(0, 24));
            var foot = Ui.Row(Ui.Ghost(details ? "Hide details" : "Show details", () => { details = !details; Render(); }), Ui.Ghost("Back to start", () => { last = null; Render(); }));
            if (r.Finished) foot.Children.Insert(0, again.At(0, 0, 12));
            p.Children.Add(foot.At(0, 20));
            if (details)
            {
                string text = log.Text(logFile);
                p.Children.Add(Ui.Box(new TextBox { Text = text, IsReadOnly = true, Background = Ui.None, Foreground = Ui.Dim, BorderThickness = new Thickness(0), FontSize = 14, TextWrapping = TextWrapping.Wrap }, 20).At(0, 12));
            }
            return Ui.Scroll(p.At(24, 24, 24, 40));
        }

        // ---------- waystone rules ----------

        string Say(SortRule r)
        {
            if (!r.Enabled) return "Off";
            var limits = new List<string>();
            Action<int, string, string> add = (n, name, unit) => { if (n > 0) limits.Add(name + n + unit); };
            add(r.MinDrop, "drop chance from ", "%"); add(r.MinEffectiveness, "effectiveness from ", "%"); add(r.MinRarity, "item rarity from ", "%"); add(r.MinPackSize, "pack size from ", "%"); add(r.MinMods, "", "+ modifiers");
            int mods = r.Must.Count + r.Never.Count;
            if (limits.Count == 0 && mods == 0 && r.Corrupted == "Any" && (r.Avoid ?? "").Length == 0) return r.Tier > 0 ? "Every T" + r.Tier : "Every stone";
            var all = new List<string> { r.Tier > 0 ? "T" + r.Tier : "Any tier" };
            if (r.Corrupted != "Any") all.Add(r.Corrupted == "Yes" ? "corrupted" : "not corrupted");
            if (limits.Count > 0) all.Add(string.Join(r.NeedAll ? " and " : " or ", limits.ToArray()));
            if (r.Must.Count > 0) all.Add(r.Must.Count + " must have");
            if (r.Never.Count > 0) all.Add(r.Never.Count + " never");
            return string.Join(", ", all.ToArray());
        }

        // A tab keeps its position when its name changes.
        void RenameTab(string from, string to, IEnumerable<string> names)
        {
            if (from == to || from.Length == 0 || to.Length == 0 || !Cfg.Targets.ContainsKey(from) || Cfg.Targets.ContainsKey(to) && Cfg.Targets[to].Tab.Set) return;
            Cfg.Targets[to] = Cfg.Targets[from];
            if (!names.Contains(from)) Cfg.Targets.Remove(from);
            else Cfg.Targets[to] = new TabRef { Folder = Cfg.Targets[from].Folder };
        }

        FrameworkElement NameField(string value, Action<string> set, Func<IEnumerable<string>> names, Action refresh)
        {
            string from = value;
            Action commit = () => { string to = value; if (to != from) { RenameTab(from, to, names()); from = to; } };
            var box = Ui.Input(value, s => { value = s.Trim(); set(value); refresh(); }, 24, true);
            box.LostFocus += delegate { commit(); };
            commitName = commit;
            return Ui.Col(Ui.Hint("Goes to tab").At(8), box);
        }

        FrameworkElement Rules()
        {
            picked = Math.Max(0, Math.Min(picked, way.Rules.Count - 1));
            if (picking != null && way.Rules.Count > 0) return WayPicker(way.Rules[picked]);
            var list = new StackPanel();
            var rows = new List<Button>();
            Action fill = () =>
            {
                list.Children.Clear(); rows.Clear();
                for (int i = 0; i < way.Rules.Count; i++)
                {
                    int at = i;
                    SortRule r = way.Rules[i];
                    bool on = i == picked;
                    int above = way.Rules.FindIndex(a => a.Covers(r));
                    var words = Ui.Col(Ui.Limit(Ui.Text(r.Target.Length > 0 ? r.Target : "No name", 16, null, true), on ? 124 : 214), Ui.Hint(Say(r)));
                    words.VerticalAlignment = VerticalAlignment.Center;
                    var g = Ui.Columns(new double[] { 16, 46, 0 }, Ui.Line(Ui.Grip, 22, Ui.Dim).At(-8), Icons.Get(Icons.Waystone(r.Tier), 36).At(-6), words).At(0, 8, 0, 8);
                    if (!r.Enabled) g.Opacity = 0.45;
                    Button button = Ui.ListRow(g, on, () => { picked = at; picking = null; find = ""; Render(); });
                    rows.Add(button);
                    FrameworkElement row = button;
                    if (on && way.Rules.Count > 1)
                    {
                        // the arrows lie on top, because a button inside a button is hard to hit
                        var arrows = Ui.Row(Ui.Icon(Ui.Up, "Move up", () => Move(at, -1)), Ui.Icon(Ui.Down, "Move down", () => Move(at, 1)));
                        arrows.HorizontalAlignment = HorizontalAlignment.Right; arrows.VerticalAlignment = VerticalAlignment.Top; arrows.Margin = new Thickness(0, 8, 4, 0);
                        g.Margin = new Thickness(0, 8, 92, 8);
                        var both = new Grid(); both.Children.Add(row); both.Children.Add(arrows); row = both;
                    }
                    list.Children.Add(row.At(0, 0, 0, 2));
                    if (above >= 0 && above < i)
                        list.Children.Add(Ui.Split(Ui.Text("Never used: " + way.Rules[above].Target + " is above it.", 14, Ui.Amber), Ui.Raw(Ui.Text("Fix", 14, Ui.Amber, true), () => MoveTo(at, above), Ui.None, Ui.Hover, Ui.Picked, 8, 32, 10)).At(14, 0, 8, 6));
                }
            };
            fill();
            var left = Ui.Col(Ui.Hint("A stone goes to the first rule it fits. Drag a rule to change the order.").At(14, 6, 0, 10), Draggable(list, rows, MoveTo), Ui.Add("Add rule", () =>
            {
                way.Rules.Add(new SortRule { Target = "New tab", Tier = way.StartTier });
                picked = way.Rules.Count - 1; picking = null;
                Changed();
            }).At(6, 8));
            if (way.Rules.Count != 3 || !SimpleTiers().All(t => way.Rules.Any(r => Plain(r, t)))) left.Children.Add(Ui.Ghost("Use only T14, T15 and T16", OnlyTiers).At(6));
            if (way.Rules.Count == 0) return TwoParts(left, Ui.Box(Ui.Text("Add a rule to say which stones go to which tab.", 16, Ui.Dim).Center()));
            SortRule now = way.Rules[picked];
            return TwoParts(Keep("rules", left), Ui.Box(Keep("rule", RuleEditor(now, fill))));
        }

        static int[] SimpleTiers() { return new[] { 15, 16, 14 }; }

        static bool Plain(SortRule r, int tier) { return r.Tier == tier && r.Covers(new SortRule { Target = "x", Tier = tier }); }

        // One rule per tier. A plain rule that is there already keeps its name and so its tab.
        void OnlyTiers()
        {
            CommitName();
            List<SortRule> old = way.Rules;
            int was = picked;
            way.Rules = SimpleTiers().Select(t => old.FirstOrDefault(r => Plain(r, t)) ?? new SortRule { Target = "T" + t, Tier = t }).ToList();
            picked = 0;
            Changed();
            Toast("One rule per tier now.", "Undo", () => { way.Rules = old; picked = was; Changed(); });
        }

        void Move(int from, int by)
        {
            int to = from + by;
            if (to < 0 || to >= way.Rules.Count) return;
            MoveTo(from, to);
        }

        void MoveTo(int from, int to)
        {
            CommitName();
            SortRule sel = way.Rules[picked], r = way.Rules[from];
            way.Rules.RemoveAt(from);
            way.Rules.Insert(to, r);
            picked = way.Rules.IndexOf(sel);
            Changed();
        }

        FrameworkElement Limit(string name, int value, int max, int step, string unit, Action<int> set)
        {
            Func<int, string> say = v => v > 0 ? v + unit : "Any";
            var t = Ui.Text(say(value), 16, value > 0 ? Ui.Ink : Ui.Dim, true);
            var bar = new Bar(name, 0, max, step, value, v => { t.Text = say(v); t.Foreground = v > 0 ? Ui.Ink : Ui.Dim; set(v); });
            return Ui.Col(Ui.Split(Ui.Text(name), t), bar.At(0, 4)).At(0, 0, 0, 18);
        }

        static Grid Pair(UIElement a, UIElement b) { return Ui.Columns(new double[] { 0, 36, 0 }, a, null, b); }

        FrameworkElement RuleEditor(SortRule r, Action refresh)
        {
            Action soft = () => refresh(); // the list only, so a slider keeps the mouse
            var needs = Ui.Seg(r.NeedAll, v => { r.NeedAll = v; Changed(); }, false, "Any of these", true, "All of these");
            Action limits = () => { needs.IsEnabled = new[] { r.MinDrop, r.MinEffectiveness, r.MinRarity, r.MinPackSize, r.MinMods }.Count(x => x > 0) > 1; needs.Opacity = needs.IsEnabled ? 1 : 0.45; soft(); };
            Func<string, int, int, int, string, Action<int>, FrameworkElement> limit = (n, v, max, st, unit, set) => Limit(n, v, max, st, unit, x => { set(x); limits(); });
            var p = Ui.Col(
                Ui.Split(NameField(r.Target, s => r.Target = s, () => way.Rules.Select(x => x.Target), refresh), Ui.Row(Ui.Switch("Rule", r.Enabled, v => { r.Enabled = v; Changed(); }).At(12, 0, 4), Ui.Icon(Ui.Bin, "Delete rule", () =>
                {
                    CommitName();
                    int at = way.Rules.IndexOf(r);
                    way.Rules.Remove(r);
                    Changed();
                    Toast("Rule deleted: " + r.Target, "Undo", () => { way.Rules.Insert(Math.Min(at, way.Rules.Count), r); picked = at; Changed(); });
                }))).At(-8, 0, 0, 20),
                Ui.Field("Tier", Ui.Seg(r.Tier, v => { r.Tier = v; Changed(); }, TierChoices(r.Tier))),
                Pair(limit("Drop chance", r.MinDrop, 200, 5, "%+", v => r.MinDrop = v), limit("Effectiveness", r.MinEffectiveness, 100, 5, "%+", v => r.MinEffectiveness = v)));
            bool extra = more || r.MinRarity + r.MinPackSize + r.MinMods > 0 || r.Corrupted != "Any" || (r.Avoid ?? "").Length > 0;
            if (extra)
            {
                p.Children.Add(Pair(limit("Item rarity", r.MinRarity, 100, 5, "%+", v => r.MinRarity = v), limit("Pack size", r.MinPackSize, 60, 1, "%+", v => r.MinPackSize = v)));
                p.Children.Add(Pair(limit("Modifiers", r.MinMods, 8, 1, " or more", v => r.MinMods = v), null));
            }
            p.Children.Add(Ui.Field("Needs", needs));
            p.Children.Add(Ui.Field("Must have", Chips(r.Must, "must", ShortName, n => r.Must.Remove(n))));
            if (r.Must.Count > 1) p.Children.Add(Ui.Field("", Ui.Seg(r.MustAll, v => { r.MustAll = v; Changed(); }, false, "Any one", true, "All of them")));
            p.Children.Add(Ui.Field("Never", Chips(r.Never, "never", ShortName, n => r.Never.Remove(n))));
            if (extra) p.Children.Add(Ui.Field("Corrupted", Ui.Seg(r.Corrupted, v => { r.Corrupted = v; Changed(); }, "Any", "Either", "Yes", "Yes", "No", "No")));
            if ((r.Avoid ?? "").Length > 0) p.Children.Add(Ui.Field("Never text", Ui.Chip(r.Avoid, () => { r.Avoid = ""; Changed(); })));
            if (!extra || more) p.Children.Add(Ui.Ghost(more ? "Fewer options" : "More options", () => { more = !more; Render(); }).At(-12));
            limits();
            return p.At(0, 0, 10);
        }

        object[] TierChoices(int now)
        {
            var l = new List<object> { 0, "Any" };
            foreach (int t in new[] { 14, 15, 16, way.StartTier - 1, way.StartTier, way.StartTier + 1, now }.Where(t => t > 0 && t <= 16).Distinct().OrderBy(t => t)) { l.Add(t); l.Add(t.ToString()); }
            return l.ToArray();
        }

        string ShortName(string name) { WaystoneMod m = wayMods.FirstOrDefault(x => x.Name == name); return m == null ? name : m.Short; }

        FrameworkElement Chips(IEnumerable<string> list, string which, Func<string, string> name, Action<string> remove)
        {
            var w = Ui.Wrap();
            foreach (string x in list) { string id = x; w.Children.Add(Ui.Chip(name(id), () => { remove(id); Changed(); })); }
            w.Children.Add(Ui.Add("Add", () => { CommitName(); picking = which; find = ""; Render(); }).At(0, 0, 0, 8));
            return w;
        }

        // ---------- the modifier picker ----------

        FrameworkElement Head(string must) { return Ui.Seg(picking, v => { picking = v; Render(); }, "must", must, "never", "Never"); }

        FrameworkElement PickPage(FrameworkElement picker) { return Ui.Box(picker, 24).At(24, 4, 24, 24); }

        // A modifier is on one of the two lists. Picking it on the other list moves it.
        FrameworkElement WayPicker(SortRule r)
        {
            bool must = picking == "must";
            List<string> mine = must ? r.Must : r.Never, other = must ? r.Never : r.Must;
            return PickPage(ModPicker(Head("Must have"), wayMods.OrderBy(m => m.Affix).Select(m => new ModChoice { Id = m.Name, Text = m.Short, Small = m.Gives(), Tip = "\"" + m.Name + "\": " + m.Text, Group = m.Group ?? "", Prefix = m.Affix == "prefix" }).ToList(),
                id => mine.Contains(id), id => other.Contains(id) ? (must ? "Now in Never" : "Now in Must have") : "",
                id => { if (!mine.Remove(id)) { mine.Add(id); other.Remove(id); } }, () => { picking = null; Render(); }));
        }

        // The modifiers of this tablet type first, they are what makes it special.
        List<ModChoice> TabletChoices(string type)
        {
            return tabMods.For(type).OrderBy(m => m.Types.Contains("Any")).Select(m => new ModChoice { Id = m.Text, Text = m.Text, Tip = m.Name, Prefix = m.IsPrefix, Group = m.Types.Contains("Any") ? "On every tablet" : "Only on " + m.Types[0] + " tablets" }).ToList();
        }

        FrameworkElement TabPicker(TabletFilter f)
        {
            if (picking == "league") return PickPage(Ui.Scroll(LeaguePanel(() => { picking = null; Changed(); })));
            bool must = picking == "must";
            return PickPage(ModPicker(Head("Wanted"), TabletChoices(f.Type),
                id => must ? f.Wanted.Any(w => w.Mod == id) : f.Never.Contains(id),
                id => must ? (f.Never.Contains(id) ? "Now in Never" : "") : f.Wanted.Any(w => w.Mod == id) ? "Now in Wanted" : "",
                id =>
                {
                    bool wanted = f.Wanted.Any(w => w.Mod == id), never = f.Never.Contains(id);
                    f.Wanted.RemoveAll(w => w.Mod == id); f.Never.Remove(id);
                    if (must && !wanted) f.Wanted.Add(new WantedMod { Mod = id });
                    if (!must && !never) f.Never.Add(id);
                }, () => { picking = null; Render(); }));
        }

        // ---------- tablet filters ----------

        static string Num(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        // A modifier in few words: "Ritual Favours have 60+% increased chance to be Omens".
        static string Brief(WantedMod w)
        {
            string s = System.Text.RegularExpressions.Regex.Replace(w.Mod, "\\+?\\(\\d+-\\d+\\)(%?) ?", m => w.Min > 0 ? w.Min + "+" + m.Groups[1].Value + " " : "");
            return s.Replace(" in Map", "").Replace(" at Ritual Altars", "").Replace("Ritual Altars allow", "Allow").Trim();
        }

        string Say(TabletFilter f)
        {
            if (!f.Enabled) return "Off";
            // with one or two modifiers there is room for what they are
            bool brief = f.Wanted.Count > 0 && f.Wanted.Count < 3 && f.Needed == f.Wanted.Count;
            string s = brief ? string.Join("\n+ ", f.Wanted.Select(w => Brief(w)).ToArray()) : f.Type == "Any" ? "Any tablet" : f.Type;
            if (!brief) s += f.Wanted.Count == 0 ? ", any modifiers" : f.Pair ? ", prefix and suffix" : ", " + f.Needed + " of " + f.Wanted.Count + " wanted";
            return s + (f.Never.Count > 0 ? ", " + f.Never.Count + " never" : "");
        }

        // The price of a filter in the list. About = worked out, nobody looked it up.
        string SayPrice(TabletFilter f) { return f.Price <= 0 ? "" : (f.PriceFrom == TabletFilter.Sum ? "about " : "") + Num(f.Price) + " " + CoinWord(tab.CoinOf(f)); }

        static string CoinWord(string orb) { return orb.Split(' ')[0].ToLowerInvariant(); }

        static string TabletIcon(string type) { return (type == "Any" ? "Irradiated" : type) + " Tablet"; }

        FrameworkElement Filters()
        {
            picked = Math.Max(0, Math.Min(picked, tab.Filters.Count - 1));
            if (picking != null && !lowOpen && tab.Filters.Count > 0) return TabPicker(tab.Filters[picked]);
            if (app.Leagues.Count == 0) FetchMarket(false);
            var list = new StackPanel();
            Action fill = () =>
            {
                list.Children.Clear();
                // in the order that counts
                foreach (TabletFilter x in tab.Filters.OrderByDescending(f => tab.InChaos(f)).ToList())
                {
                    TabletFilter f = x;
                    int i = tab.Filters.IndexOf(f), at = i;
                    var words = Ui.Col(Ui.Split(Ui.Limit(Ui.Text(f.Target.Length > 0 ? f.Target : "No name", 16, null, true), f.Price > 0 ? 130 : 230), Ui.Text(SayPrice(f), 14, f.PriceFrom == TabletFilter.Sum ? Ui.Amber : Ui.Ink)), Ui.Hint(Say(f)));
                    words.VerticalAlignment = VerticalAlignment.Center;
                    var g = Ui.Columns(new double[] { 46, 0 }, Icons.Get(TabletIcon(f.Type), 36).At(-6), words).At(0, 8, 0, 8);
                    if (!f.Enabled) g.Opacity = 0.45;
                    list.Children.Add(Ui.ListRow(g, i == picked && !lowOpen, () => { picked = at; lowOpen = false; picking = null; find = ""; Render(); }).At(0, 0, 0, 2));
                }
            };
            fill();
            var left = Ui.Col(Ui.Hint("Only for finished tablets. They go to the tab of the filter they fit. The highest price comes first.").At(14, 6, 0, 10), list, Ui.Add("Add filter", () =>
            {
                tab.Filters.Add(new TabletFilter { Type = tab.Filters.Count > 0 ? tab.Filters[picked].Type : "Breach", Target = "New tab" });
                picked = tab.Filters.Count - 1; picking = null; lowOpen = false;
                Changed();
            }).At(6, 8), StartButton().At(0, 4));
            var low = Ui.Col(Ui.Text(TabletConfig.LowTab, 16, null, true), Ui.Hint("Under " + tab.MinUses + (tab.MoveLow ? ": to their own tab" : ": stay in the tablet tab")));
            low.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(Ui.ListRow(low.At(6, 8, 0, 8), lowOpen, () => { CommitName(); lowOpen = true; picking = null; Render(); }).At(0, 14, 0, 0));
            if (lowOpen) return TwoParts(Keep("filters", left), Ui.Box(LowPanel()));
            if (tab.Filters.Count == 0) return TwoParts(left, Ui.Box(Ui.Text("A filter collects finished tablets for one price, in one tab.\nThe quick setup makes them for you, or add one yourself.", 16, Ui.Dim).Center()));
            TabletFilter now = tab.Filters[picked];
            return TwoParts(Keep("filters", left), Ui.Box(Keep("filter", FilterEditor(now, fill))));
        }

        // Used tablets are worth less, so they are neither crafted nor sorted with the others.
        FrameworkElement LowPanel()
        {
            var p = Ui.Col(Ui.Text(TabletConfig.LowTab, 24, null, true).At(0, 0, 0, 20),
                Number("Craft and sort tablets with", "Tablets with fewer uses left get no currency.", tab.MinUses, 1, 10, 1, v => v + (v == 10 ? " uses left" : " or more uses left"), v => tab.MinUses = v).At(0, 0, 0, 24),
                Ui.Text("What happens to the others when you sort?").At(0, 0, 0, 10),
                Ui.Row(Ui.Seg(tab.MoveLow, v => { tab.MoveLow = v; Changed(); }, false, "They stay in the tablet tab", true, "They go to a junk tab")));
            if (tab.MoveLow) p.Children.Add(!Spots().First(s => s.Id == "t:" + TabletConfig.LowTab).Ok
                ? (UIElement)Ui.Row(Ui.Dot(Ui.Amber).At(0, 0, 10), Ui.Text("The app does not know this tab yet.", 16, Ui.Amber), Ui.Second("Set it", () => { setupAt = "t:" + TabletConfig.LowTab; Go("craft", "setup"); }).At(16)).At(0, 18)
                : Ui.Hint("The tab is set. You find it in Setup as \"" + TabletConfig.LowTab + "\".").At(0, 14));
            return p;
        }

        FrameworkElement FilterEditor(TabletFilter f, Action refresh)
        {
            var types = new List<object> { "Any", "Any" };
            foreach (string t in TabletMods.Types) { types.Add(t); types.Add(t); }
            var p = Ui.Col(
                Ui.Split(NameField(f.Target, s => f.Target = s, () => tab.Filters.Select(x => x.Target), refresh), Ui.Row(Ui.Switch("Filter", f.Enabled, v => { f.Enabled = v; Changed(); }).At(12, 0, 4), Ui.Icon(Ui.Copy, "Copy filter", () =>
                {
                    CommitName();
                    tab.Filters.Insert(picked + 1, ser.Deserialize<TabletFilter>(ser.Serialize(f)));
                    tab.Filters[picked + 1].StartKey = ""; // the copy is the player's own
                    picked++;
                    Changed();
                }), Ui.Icon(Ui.Bin, "Delete filter", () =>
                {
                    CommitName();
                    int at = tab.Filters.IndexOf(f);
                    tab.Filters.Remove(f);
                    Changed();
                    Toast("Filter deleted: " + f.Target, "Undo", () => { tab.Filters.Insert(Math.Min(at, tab.Filters.Count), f); picked = at; Changed(); });
                }))).At(-8, 0, 0, 20),
                Ui.Field("Tablet", Ui.Seg(f.Type, v =>
                {
                    f.Type = v;
                    // modifiers that the new type cannot have
                    Func<string, bool> gone = t => { TabletMod m = tabMods.Get(t); return m == null || !m.OnType(v); };
                    int n = f.Wanted.RemoveAll(w => gone(w.Mod)) + f.Never.RemoveAll(t => gone(t));
                    Changed();
                    if (n > 0) Toast(n + (n == 1 ? " modifier was" : " modifiers were") + " removed, because " + v + " tablets can't have " + (n == 1 ? "it." : "them."), null, null);
                }, types.ToArray())));
            p.Children.Add(Ui.Text("Wanted modifiers", 18, null, true).At(0, 6, 0, 10));
            TabletGoal goal = tab.Goal(f.Type);
            if (f.Wanted.Count == 0)
            {
                p.Children.Add(Ui.Hint("Without any, this filter takes every finished " + (f.Type == "Any" ? "tablet" : f.Type + " tablet") + " that fits no better filter.").At(0, 0, 0, 10));
                if (goal != null && goal.Good.Count > 0) p.Children.Add(Ui.Second("Use my good modifiers from crafting", () =>
                {
                    f.Wanted = goal.Good.Select(w => new WantedMod { Mod = w.Mod, Min = w.Min }).ToList();
                    f.Never.RemoveAll(n => f.Wanted.Any(w => w.Mod == n));
                    f.Pair = goal.Pair; f.Need = goal.Pair ? 2 : 1;
                    Changed();
                }).At(0, 0, 0, 14));
            }
            p.Children.Add(Halves(ModSide(f.Wanted, true, "must"), ModSide(f.Wanted, false, "must")).At(0, 0, 0, 16));
            bool pre = f.Wanted.Any(w => IsPrefix(w)), suf = f.Wanted.Any(w => !IsPrefix(w));
            if (f.Wanted.Count > 1 || f.Pair)
            {
                bool two = f.Wanted.Count == 2 && pre && suf; // then "both" is the pair
                var n = new List<object> { 1, "Any one" };
                if (pre && suf || f.Pair) n.AddRange(new object[] { 0, "A prefix and a suffix" });
                if (!two) for (int i = 2; i <= Math.Min(4, f.Wanted.Count); i++) { n.Add(i); n.Add(i == f.Wanted.Count ? (i == 2 ? "Both" : "All " + i) : "Any " + i); }
                p.Children.Add(Ui.Field("Needs", Ui.Col(Ui.Row(Ui.Seg(f.Pair || two && f.Needed == 2 ? 0 : f.Needed, v => { f.Pair = v == 0; f.Need = v == 0 ? 2 : v; Changed(); }, n.ToArray())),
                    f.Pair && !(pre && suf) ? Ui.Text("Add a wanted " + (pre ? "suffix" : "prefix") + " too, or no tablet can fit.", 14, Ui.Amber).At(0, 8) : null)));
            }
            p.Children.Add(Ui.Field("Never", Ui.Col(Chips(f.Never, "never", s => s, s => f.Never.Remove(s)), Ui.Hint("A tablet with one of these does not fit."))));
            p.Children.Add(Ui.Field("Price", PriceRow(f, refresh)));
            return p.At(0, 0, 10);
        }

        bool IsPrefix(WantedMod w) { TabletMod m = tabMods.Get(w.Mod); return m != null && m.IsPrefix; }

        // The picked prefixes or suffixes with their lowest rolls. pick: which list the picker opens for.
        FrameworkElement ModSide(List<WantedMod> list, bool prefix, string pick)
        {
            var p = Ui.Col(Ui.Text(prefix ? "Prefix" : "Suffix", 16, Ui.Dim).At(2, 0, 0, 8));
            foreach (WantedMod x in list.Where(w => IsPrefix(w) == prefix).ToList())
            {
                WantedMod w = x;
                TabletMod m = tabMods.Get(w.Mod);
                Func<int, string> say = v => v > 0 ? v + " or more" : "Any roll";
                UIElement roll = null;
                if (m != null && m.HasRange)
                {
                    var t = Ui.Text(say(w.Min), 14, w.Min > 0 ? Ui.Ink : Ui.Dim);
                    roll = Ui.Columns(new double[] { 0, 14, 84 }, new Bar("Lowest roll", m.Lowest, m.Highest, 1, w.Min, v => { w.Min = v <= m.Lowest ? 0 : v; t.Text = say(w.Min); t.Foreground = w.Min > 0 ? Ui.Ink : Ui.Dim; }), null, t).At(0, 0, 6, 4);
                }
                Border card = Ui.Box(Ui.Col(Ui.Split(Ui.Text(w.Mod), Ui.Icon(Ui.Cross, "Remove", () => { list.Remove(w); Changed(); })), roll), 0, Ui.Raised, 14).At(0, 0, 0, 8);
                card.Padding = new Thickness(16, 4, 6, 4);
                p.Children.Add(card);
            }
            p.Children.Add(Ui.Add(prefix ? "Add prefix" : "Add suffix", () => { CommitName(); picking = pick; find = ""; Render(); }));
            return p;
        }

        // ---------- tablet goals: what is worth a regal ----------

        string goalType = "";
        bool lowOpen; // on the sorting page: the row for used tablets instead of a filter

        string Say(TabletGoal g)
        {
            if (g == null || g.Mode == TabletGoal.Check && g.Good.Count == 0) return "Not crafted";
            if (g.Mode == TabletGoal.Off) return "Not crafted, switched off";
            if (g.Mode == TabletGoal.Alchemy) return "Alchemy on every tablet";
            return g.Good.Count + (g.Good.Count == 1 ? " good modifier" : " good modifiers") + (g.Pair ? ", needs a pair" : "");
        }

        FrameworkElement Goals()
        {
            if (!TabletMods.Types.Contains(goalType)) goalType = TabletMods.Types.FirstOrDefault(t => tab.Goal(t) != null && tab.Goal(t).Crafts) ?? "Breach";
            TabletGoal now = tab.Goal(goalType);
            if (now == null) tab.Goals.Add(now = new TabletGoal { Type = goalType });
            if (picking == "start" || picking == "startleague") return QuickPage();
            if (picking != null)
                return PickPage(ModPicker(Ui.Text("Good modifiers for " + goalType, 20, null, true), TabletChoices(goalType), id => now.Good.Any(w => w.Mod == id), id => "",
                    id => { if (now.Good.RemoveAll(w => w.Mod == id) == 0) now.Good.Add(new WantedMod { Mod = id }); }, () => { picking = null; Render(); }));
            var left = Ui.Col(Ui.Hint("For each tablet type: which modifiers are worth a Regal Orb?").At(14, 6, 0, 10));
            foreach (string t in TabletMods.Types)
            {
                string type = t;
                TabletGoal g = tab.Goal(type);
                var words = Ui.Col(Ui.Text(type, 16, null, true), Ui.Hint(Say(g)));
                words.VerticalAlignment = VerticalAlignment.Center;
                var row = Ui.Columns(new double[] { 46, 0 }, Icons.Get(TabletIcon(type), 36).At(-6), words).At(0, 8, 0, 8);
                if (g == null || !g.Crafts) row.Opacity = 0.6;
                left.Children.Add(Ui.ListRow(row, type == goalType, () => { goalType = type; Render(); }).At(0, 0, 0, 2));
            }
            left.Children.Add(Ui.Ghost("Only tablets with " + tab.MinUses + (tab.MinUses == 10 ? "" : "+") + " uses left. Change", () => { lowOpen = true; Go("craft", "sort"); }).At(2, 8));
            return TwoParts(Keep("goals", left), Ui.Box(Keep("goal", GoalEditor(now))));
        }

        FrameworkElement GoalEditor(TabletGoal g)
        {
            var p = Ui.Col(Ui.Split(Ui.Text(g.Type + " tablets", 24, null, true), StartButton()).At(0, -6, 0, 12),
                Ui.Row(Ui.Seg(g.Mode, v => { g.Mode = v; Changed(); }, TabletGoal.Check, "Keep the good ones", TabletGoal.Alchemy, "Alchemy on every one", TabletGoal.Off, "Don't craft")).At(0, 0, 0, 24));
            if (g.Mode == TabletGoal.Off) { p.Children.Add(Ui.Text(g.Type + " tablets get no currency. Finished ones are still sorted.", 16, Ui.Dim)); return p; }
            Action<string, string, string> step = (icon, title, text) => p.Children.Add(Ui.Columns(new double[] { 52, 0 }, TopLeft(Icons.Get(icon, 34)), Ui.Col(Ui.Text(title, 16, null, true), Ui.Hint(text).At(0, 4))).At(0, 0, 0, 18));
            if (g.Mode == TabletGoal.Alchemy) step(Orbs.Alchemy, "Alchemy", "Every white or magic tablet gets 4 new modifiers at once. Nothing is checked first.");
            else
            {
                bool pre = g.Good.Any(w => IsPrefix(w)), suf = g.Good.Any(w => !IsPrefix(w));
                p.Children.Add(Ui.Text("Good modifiers", 18, null, true).At(0, 0, 0, 4));
                p.Children.Add(Ui.Hint((g.Pair ? "A magic tablet with a good prefix and a good suffix is kept." : "A magic tablet with one of these is kept.") + " All others are rerolled.").At(0, 0, 0, 12));
                p.Children.Add(Halves(ModSide(g.Good, true, "good"), ModSide(g.Good, false, "good")).At(0, 0, 0, 14));
                if (g.Good.Count == 0) return p;
                if (pre && suf || g.Pair)
                    p.Children.Add(Ui.Field("Good with", Ui.Col(Ui.Row(Ui.Seg(g.Pair, v => { g.Pair = v; Changed(); }, false, "One of them", true, "A prefix and a suffix")),
                        g.Pair && !(pre && suf) ? Ui.Text("Add a good " + (pre ? "suffix" : "prefix") + " too, or no tablet can be good.", 14, Ui.Amber).At(0, 8) : null)));
                p.Children.Add(Ui.Text("What the app does", 18, null, true).At(0, 10, 0, 14));
                step(TabletOrbs.Transmute, "1. Transmutation", "Every white tablet gets its first modifier.");
                string one = pre ? "prefix" : "suffix", other = pre ? "suffix" : "prefix";
                step(TabletOrbs.Augment, "2. Augmentation, if it can help", g.Pair ? "Only when the first modifier is good. If it is bad, the tablet can't get a pair any more and goes straight to Alchemy."
                    : pre && suf ? "The second modifier can still be a good one."
                    : "A bad " + one + " goes straight to Alchemy, because a second " + one + " is not possible. With a " + other + ", a good " + one + " can still come.");
                step(TabletOrbs.Regal, "3. Good: Regal and Exalted Orb", "The tablet keeps its 2 modifiers and gets 2 more.");
                step(Orbs.Alchemy, "    Not good: Alchemy", "The tablet gets 4 new modifiers and loses the old ones.");
            }
            p.Children.Add(Ui.Row(Ui.Text("Then Sorting decides the tab and the price.", 16, Ui.Dim), Ui.Ghost("Go to Sorting", () => { lowOpen = false; Go("craft", "sort"); }).At(8)).At(0, 4));
            return p.At(0, 0, 10);
        }

        static FrameworkElement TopLeft(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Top; e.HorizontalAlignment = HorizontalAlignment.Left; return e; }

        FrameworkElement PriceRow(TabletFilter f, Action refresh)
        {
            var age = Ui.Hint("");
            Action see = () =>
            {
                DateTime d;
                if (f.Price <= 0 || !DateTime.TryParseExact(f.PriceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) { age.Text = "No price yet. Look one up and type it here."; age.Foreground = Ui.Dim; return; }
                bool old = (DateTime.Now.Date - d).TotalDays > 7 || f.League != tab.League;
                age.Text = (old ? "Old price, checked " : "Checked ") + d.ToString("d MMM", CultureInfo.InvariantCulture) + (f.League.Length > 0 ? " in " + f.League : "");
                if (f.PriceFrom == TabletFilter.Magic) age.Text += ", as a magic tablet";
                if (f.PriceFrom == TabletFilter.Sum) age.Text = "A guess: the two magic prices added up. Look it up to be sure.";
                age.Foreground = old || f.PriceFrom == TabletFilter.Sum ? Ui.Amber : Ui.Dim;
            };
            TextBox price = Ui.Input(f.Price > 0 ? Num(f.Price) : "", s =>
            {
                double v;
                if (!double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) v = 0;
                f.Price = v; f.PriceFrom = ""; f.Coin = tab.CoinOf(f); f.PriceDate = v > 0 ? DateTime.Now.ToString("yyyy-MM-dd") : ""; f.League = v > 0 ? tab.League : "";
                see(); refresh();
            });
            price.Width = 90;
            Button league = Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { CommitName(); picking = "league"; Render(); });
            league.ToolTip = "Change the league";
            see();
            string coin = tab.CoinOf(f);
            var coins = Ui.Seg(coin, v => { f.Coin = tab.PriceIn = v; Changed(); }, TabletConfig.Chaos, "Chaos", TabletConfig.Exalted, "Exalted", TabletConfig.Divine, "Divine");
            bool mixed = f.Price > 0 && tab.Filters.Where(x => x.Price > 0).Select(x => tab.CoinOf(x)).Distinct().Count() > 1;
            return Ui.Col(Ui.Row(price, Icons.Get(coin, 28).At(8, 0, 12), coins), age.At(0, 8),
                mixed ? Ui.Hint("To compare prices, 1 divine counts as " + Num(tab.ChaosPerDivine) + " chaos or " + Num(tab.ExaltedPerDivine) + " exalted.").At(0, 4) : null,
                Ui.Wrap(Ui.Second("Look up price", () => CheckPrice(f)).At(0, 0, 10), league).At(0, 12));
        }

        // Opens the trade site with this filter filled in. Nothing is read from the site.
        void CheckPrice(TabletFilter f, bool magic = false)
        {
            if (tab.League.Length == 0) { picking = magic ? "startleague" : "league"; Render(); return; }
            // the text helps when the site has changed how it reads links
            string list = string.Join(Environment.NewLine, f.Wanted.Select(w => w.Mod + (w.Min > 0 ? "  min " + w.Min : "")).ToArray());
            try { if (list.Length > 0) Clipboard.SetText(list); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo(TradeSite.Link(tab.League, TradeSite.Tablets(f, tabMods, tab.MinUses, magic))) { UseShellExecute = true });
                Toast("The trade site opens in your browser with this filter filled in.", null, null);
            }
            catch (Exception ex) { Toast("Could not open the trade site: " + ex.Message, null, null); }
        }

        // ---------- positions ----------

        IEnumerable<string> TargetNames()
        {
            return (Tablets ? tab.Filters.Where(f => f.Enabled).Select(f => f.Target).Concat(tab.MoveLow ? new[] { TabletConfig.LowTab } : new string[0]) : way.Rules.Where(r => r.Enabled).Select(r => r.Target)).Where(t => !string.IsNullOrEmpty(t)).Distinct();
        }

        List<Spot> Spots()
        {
            WaystoneConfig c = Cfg;
            var l = new List<Spot>();
            l.Add(new Spot { Id = "source", Name = Tablets ? "Tablet tab" : "Waystone tab", Icon = Tablets ? "Breach Tablet" : Icons.Waystone(way.StartTier), Tab = c.Source, Where = "The tab with the " + Things + " you want to craft." });
            foreach (string t in TargetNames())
            {
                string name = t;
                TabRef r;
                if (!c.Targets.TryGetValue(name, out r)) c.Targets[name] = r = new TabRef();
                TabletFilter f = Tablets ? tab.Filters.FirstOrDefault(x => x.Target == name) : null;
                l.Add(new Spot { Id = "t:" + name, Name = name, Icon = Tablets ? TabletIcon(f == null ? "Any" : f.Type) : Icons.Waystone(way.Rules.First(x => x.Target == name).Tier), Tab = r, Where = "Sorted " + Things + " go here." });
            }
            return l;
        }

        Spot SlotsSpot()
        {
            WaystoneConfig c = Cfg;
            return new Spot
            {
                Id = "slots", Name = "Slots in the tab", Icon = "", Ask = new[] { "Hover the first slot, top left", "Hover the last slot, bottom right" },
                Get = new Func<Pt>[] { () => c.GridFirst, () => c.GridLast }, Put = new Action<Pt>[] { p => { c.GridFirst = p; c.GridManual = true; }, p => { c.GridLast = p; c.GridManual = true; } },
                ByHand = () => c.GridManual, Auto = () => c.GridManual = false
            };
        }

        Spot CurrencyTab() { return new Spot { Id = "currency", Name = "Currency tab", Icon = "Exalted Orb", Tab = app.Currency, Where = "Every crafter uses this tab." }; }

        Spot SlotSpot(string name)
        {
            return new Spot
            {
                Id = "slot", Name = name, Icon = name == Layout.Item.Name ? "Solar Amulet" : name, Ask = new[] { name == Layout.Item.Name ? "Hover the big slot in the middle of the tab" : "Hover it in your currency tab" }, Get = new Func<Pt>[] { () => app.Slot(name, GameScreen()) },
                Put = new Action<Pt>[] { p => app.Slots[name] = p }, ByHand = () => app.ByHand(name), Auto = () => app.Slots.Remove(name)
            };
        }

        Spot BagSpot()
        {
            return new Spot
            {
                Id = "bag", Name = "Inventory", Icon = "", Ask = new[] { "Hover the first slot of your inventory, top left", "Hover the last slot of your inventory, bottom right" },
                Get = new Func<Pt>[] { () => app.First(GameScreen()), () => app.Last(GameScreen()) }, Put = new Action<Pt>[] { p => app.BagFirst = p, p => app.BagLast = p },
                ByHand = () => app.BagFirst.Set || app.BagLast.Set, Auto = () => { app.BagFirst = new Pt(); app.BagLast = new Pt(); }
            };
        }

        // The spot that F6 saves right now, or null.
        Spot Current()
        {
            if (page == "settings") return settingsAt == "currency" ? (slotAt == null ? CurrencyTab() : SlotSpot(slotAt)) : settingsAt == "bag" && setByHand ? BagSpot() : null;
            if (page != "craft" || view != "setup") return null;
            if (setupAt == "slots") return setByHand ? SlotsSpot() : null;
            return Spots().FirstOrDefault(s => s.Id == setupAt);
        }

        bool InFolder(TabRef t) { return inFolder ?? (t.Folder.Set || !t.Tab.Set && lastFolder.Set); }
        bool FolderNext(TabRef t) { return InFolder(t) && (folderAgain || !t.Folder.Set && !lastFolder.Set); }

        void CaptureNow()
        {
            POINT c;
            Spot s = Current();
            if (running || !Native.GetCursorPos(out c)) return;
            if (s == null) { Flash("Pick a position in AutoCraft first", "", Ui.Amber); return; }
            Capture(s, new Pt(c.X, c.Y));
            try { Console.Beep(1200, 80); } catch { }
        }

        void Capture(Spot s, Pt p)
        {
            string said = s.Name + " saved", next = "";
            if (s.Tab != null)
            {
                if (FolderNext(s.Tab)) { s.Tab.Folder = lastFolder = p; folderAgain = false; inFolder = true; said = "Folder saved"; next = "Now the tab " + s.Name; }
                else
                {
                    if (!InFolder(s.Tab)) s.Tab.Folder = new Pt();
                    else if (!s.Tab.Folder.Set) s.Tab.Folder = lastFolder;
                    s.Tab.Tab = p;
                    ResetStep();
                    if (page == "craft")
                    {
                        Spot open = Spots().FirstOrDefault(x => !x.Ok);
                        if (open != null) { setupAt = open.Id; next = "Next: " + open.Name; }
                    }
                }
            }
            else
            {
                s.Put[step](p);
                if (++step < s.Put.Length) { said = "First slot saved"; next = "Now the last slot"; }
                else ResetStep();
                answers = null;
            }
            Changed();
            Flash(said, next, Ui.Ember, s.Icon);
        }

        void CaptureSoon()
        {
            int left = 3;
            Action tick = null;
            tick = () =>
            {
                if (left == 0) { CaptureNow(); return; }
                Flash("Saving the mouse position in " + left, "Hover the spot", Ui.Ember);
                left--;
                After(1000, tick);
            };
            tick();
        }

        // The right side for every position: what to hover, F6, and the pre-set choice.
        FrameworkElement SpotPanel(Spot s, bool small)
        {
            var p = new StackPanel { VerticalAlignment = small ? VerticalAlignment.Top : VerticalAlignment.Center };
            if (s.Icon.Length > 0) p.Children.Add(Icons.Get(s.Icon, small ? 72 : 100, true));
            p.Children.Add(Ui.Text(s.Name, small ? 22 : 32, null, true).Center().At(0, 14));
            string ask;
            if (s.Tab != null)
            {
                TabRef t = s.Tab;
                if (!small) p.Children.Add(Ui.Text(s.Where, 16, Ui.Dim).Center().At(0, 6));
                p.Children.Add(Ui.Seg(InFolder(t), v =>
                {
                    inFolder = v; folderAgain = false;
                    if (!v) { t.Folder = new Pt(); Changed(); }
                    else { if (lastFolder.Set) t.Folder = lastFolder; Changed(); }
                }, false, small ? "No folder" : "Not in a folder", true, "In a folder").Center().At(0, 22));
                bool folder = FolderNext(t);
                if (InFolder(t) && !folder) p.Children.Add(Ui.Raw(Ui.Hint("Folder is saved. Change it"), () => { folderAgain = true; inFolder = true; Render(); }, Ui.None, Ui.Hover, Ui.Picked, 8, 32, 10).Center().At(0, 6));
                ask = folder ? "First hover the folder in the game, then press" : t.Tab.Set ? "Saved. To change it, hover the tab in the game and press" : "Hover the tab in the game, then press";
            }
            else ask = s.Ask[step] + ", then press";
            p.Children.Add(Ui.Text(ask, 16, Ui.Dim).Center().At(0, 20));
            p.Children.Add(new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(16), BorderBrush = Ui.Bg, BorderThickness = new Thickness(0, 0, 0, 3), Padding = new Thickness(26, small ? 10 : 16, 26, small ? 10 : 16), Child = Ui.Text("F6", small ? 24 : 32, null, true) }.Center().At(0, 14));
            p.Children.Add((small ? Ui.Ghost("Or in 3 seconds", CaptureSoon) : Ui.Second("Or save it in 3 seconds", CaptureSoon)).Center().At(0, 14));
            if (s.Auto != null && s.ByHand()) p.Children.Add(Ui.Second("Use the pre-set position", () => { s.Auto(); answers = null; ResetStep(); Changed(); }).Center().At(0, 12));
            return p;
        }

        static FrameworkElement Tick(bool ok) { return ok ? Ui.Line(Ui.Check, 18, Ui.Dim) : Ui.Text("Not set", 14, Ui.Amber); }

        Button SideRow(string icon, string name, UIElement right, bool on, Action pick)
        {
            UIElement pic = icon == null ? null : icon.StartsWith("M") && icon.Contains(",") ? Ui.Line(icon, 24, Ui.Dim) : icon.Length > 0 ? Icons.Get(icon, 28) : null;
            return Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 42, 0 }, pic is FrameworkElement ? ((FrameworkElement)pic).At(-4, 0, 6) : null, Ui.Limit(Ui.Text(name), 170)), right ?? new Border()), on, pick, 44).At(0, 0, 0, 2);
        }

        const string GridIcon = "M5,5 H10 V10 H5 Z M14,5 H19 V10 H14 Z M5,14 H10 V19 H5 Z M14,14 H19 V19 H14 Z", BagIcon = "M6,9 H18 L19,20 H5 Z M9,9 V7 A3,3 0 0 1 15,7 V9", KeysIcon = "M3,7 H21 V17 H3 Z M7,14 H17 M7,10.5 H7.01 M11,10.5 H11.01 M15,10.5 H15.01";

        FrameworkElement Setup()
        {
            List<Spot> spots = Spots();
            var left = new StackPanel();
            Action<string> pick = id => { setupAt = id; ResetStep(); Render(); };
            foreach (Spot x in spots)
            {
                Spot s = x;
                left.Children.Add(SideRow(s.Icon, s.Name, Tick(s.Ok), setupAt == s.Id, () => pick(s.Id)));
                if (s.Id != "source") continue;
                left.Children.Add(SideRow(GridIcon, "Slots in the tab", Ui.Hint(Cfg.GridManual ? "By hand" : "Pre-set"), setupAt == "slots", () => pick("slots")));
            }
            left.Children.Add(SideRow("Exalted Orb", "Currency tab", Tick(app.Currency.Tab.Set), setupAt == "currency", () => pick("currency")));
            left.Children.Add(SideRow(Ui.Sliders, "Options", null, setupAt == "options", () => pick("options")));
            Spot now = spots.FirstOrDefault(s => s.Id == setupAt);
            UIElement panel;
            if (setupAt == "slots") panel = SlotsPanel();
            else if (setupAt == "currency")
            {
                panel = Ui.Col(Icons.Get("Exalted Orb", 100, true), Ui.Text("Currency tab", 32, null, true).Center().At(0, 14),
                    Ui.Text(app.Currency.Tab.Set ? "Saved. Every crafter uses the same one, so it lives in Settings." : "Set it once in Settings. Every crafter uses it.", 16, Ui.Dim).Center().At(0, 8, 0, 24),
                    Ui.Second("Open settings", () => { settingsAt = "currency"; slotAt = null; Go("settings"); }).Center());
                ((StackPanel)panel).VerticalAlignment = VerticalAlignment.Center;
            }
            else if (setupAt == "options") panel = Options();
            else panel = SpotPanel(now ?? spots[0], false);
            if (now == null && setupAt.StartsWith("t:")) setupAt = "source";
            return TwoParts(Keep("setup", left), Ui.Box(panel));
        }

        static List<MarkOverlay.Mark> GridMarks(Pt a, Pt b, int cols, int rows)
        {
            var l = new List<MarkOverlay.Mark>();
            int w = Math.Max(4, Math.Abs(b.X - a.X) / (cols - 1) - 3), h = Math.Max(4, Math.Abs(b.Y - a.Y) / (rows - 1) - 3);
            for (int x = 0; x < cols; x++) for (int y = 0; y < rows; y++)
                l.Add(new MarkOverlay.Mark { W = w, H = h, At = new System.Drawing.Point(a.X + (int)Math.Round((b.X - a.X) * x / (double)(cols - 1)), a.Y + (int)Math.Round((b.Y - a.Y) * y / (double)(rows - 1))) });
            return l;
        }

        // For slots that are worked out from the size of the screen.
        FrameworkElement AutoPanel(Spot s, string icon, UIElement extra, Action show)
        {
            if (setByHand) return SpotPanel(s, false);
            System.Drawing.Rectangle r = GameScreen();
            var p = Ui.Col(Ui.Line(icon, 72, Ui.Dim), Ui.Text(s.Name, 32, null, true).Center().At(0, 18),
                Ui.Text(s.ByHand() ? "Set by hand." : "Worked out for your " + r.Width + " x " + r.Height + " screen. Nothing to do here.", 16, Ui.Dim).Center().At(0, 8, 0, 26), extra,
                Ui.Row(Ui.Second("Show it in the game", show), s.ByHand() ? Ui.Second("Use pre-set", () => { s.Auto(); Changed(); }).At(12) : null, Ui.Ghost("Set by hand", () => { ResetStep(); setByHand = true; Render(); }).At(12)).Center());
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }

        FrameworkElement SlotsPanel()
        {
            WaystoneConfig c = Cfg;
            return AutoPanel(SlotsSpot(), GridIcon, Ui.Seg(c.GridSize, v => { c.ChangeGridSize(v); Changed(); }, 24, "Quad tab", 12, "Normal tab").Center().At(0, 0, 0, 26), () => { Save(); ShowMarks(GridMarks(c.GridFirst, c.GridLast, c.GridSize, c.GridSize)); });
        }

        FrameworkElement SwitchRow(string name, string text, bool on, Action<bool> set)
        {
            return Ui.Split(Ui.Col(Ui.Text(name), Ui.Hint(text)), Ui.Switch(name, on, v => { set(v); Changed(); }).At(20)).At(0, 0, 0, 20);
        }

        FrameworkElement Number(string name, string text, int value, int min, int max, int step, Func<int, string> say, Action<int> set)
        {
            var t = Ui.Text(say(value), 16, null, true);
            return Ui.Col(Ui.Split(Ui.Text(name), t), text.Length > 0 ? Ui.Hint(text) : null, new Bar(name, min, max, step, value, v => { t.Text = say(v); set(v); }) .At(0, 4)).At(0, 0, 0, 20);
        }

        FrameworkElement Options()
        {
            WaystoneConfig c = Cfg;
            var p = Ui.Col(Ui.Text("Options", 24, null, true).At(0, 0, 0, 24));
            if (Tablets) p.Children.Add(Ui.Split(Ui.Col(Ui.Text("Uses left"), Ui.Hint("Craft and sort only tablets with " + tab.MinUses + (tab.MinUses == 10 ? "" : " or more") + " uses.")), Ui.Second("Change", () => { lowOpen = true; Go("craft", "sort"); })).At(0, 0, 0, 20));
            else
            {
                p.Children.Add(Number("Stones to craft", "Another tier in the tab stops the run before any currency is used.", way.StartTier, 1, 16, 1, v => "Tier " + v, v => way.StartTier = v));
                p.Children.Add(SwitchRow("Corrupt every stone", "Off: stones that are already good stay uncorrupted.", way.SkipVaalAtEffectiveness == 0, v => way.SkipVaalAtEffectiveness = v ? 0 : 40));
                if (way.SkipVaalAtEffectiveness > 0) p.Children.Add(Number("Good means effectiveness from", "", way.SkipVaalAtEffectiveness, 5, 100, 5, v => v + "%", v => way.SkipVaalAtEffectiveness = v));
            }
            p.Children.Add(SwitchRow("Look for gaps", "Off: the first empty slot ends the tab, which is faster.", c.SkipGaps, v => c.SkipGaps = v));
            p.Children.Add(SwitchRow("Close gaps after sorting", "The last " + Things + " move into the empty slots.", c.CloseGaps, v => c.CloseGaps = v));
            return Keep("options", p.At(0, 0, 10));
        }

        // ---------- settings ----------

        FrameworkElement Settings()
        {
            Action<string> pick = id => { settingsAt = id; slotAt = null; ResetStep(); Render(); };
            var left = Ui.Col(
                SideRow("Exalted Orb", "Currency tab", Tick(app.Currency.Tab.Set), settingsAt == "currency", () => pick("currency")),
                SideRow(BagIcon, "Inventory", Ui.Hint(app.BagFirst.Set ? "By hand" : "Pre-set"), settingsAt == "bag", () => pick("bag")),
                SideRow("Divine Orb", "League", Ui.Limit(Ui.Hint(app.League.Length > 0 ? app.League : "Not set"), 92), settingsAt == "league", () => pick("league")),
                SideRow(KeysIcon, "Keys and speed", null, settingsAt == "keys", () => pick("keys")),
                SideRow(UpdateIcon, "Updates", HasUpdate ? Ui.Text(newest.Version, 14, Ui.Ember, true) : Ui.Hint(Version), settingsAt == "update", () => pick("update")),
                Ui.Hint("These count for every crafter.").At(14, 16));
            UIElement panel = settingsAt == "bag" ? InventoryPanel() : settingsAt == "update" ? UpdatePanel() : settingsAt == "keys" ? Keys() : settingsAt == "league" ? Keep("league", LeaguePanel(null).At(8, 8, 18)) : CurrencyPanel();
            var g = Ui.Columns(new double[] { 260, 20, 0 }, left, null, Ui.Box(panel, 24)).At(24, 4, 24, 24);
            return Page(TopBar("Settings", null, null), g);
        }

        FrameworkElement InventoryPanel()
        {
            Spot s = BagSpot();
            if (setByHand) return SpotPanel(s, false);
            System.Drawing.Rectangle r = GameScreen();
            // a small picture of the game screen, so nobody has to guess what is meant
            const double k = 0.27;
            var map = new Canvas { Width = 1920 * k, Height = 1080 * k, HorizontalAlignment = HorizontalAlignment.Left };
            Action<double, double, double, double, Brush, string> part = (x, y, w, h, color, name) =>
            {
                var b = new Border { Width = w * k, Height = h * k, Background = color, CornerRadius = new CornerRadius(w > 1000 ? 10 : 5), Child = name.Length > 0 ? Ui.Hint(name).Center() : null };
                Canvas.SetLeft(b, x * k); Canvas.SetTop(b, y * k);
                map.Children.Add(b);
            };
            part(0, 0, 1920, 1080, Ui.Bg, "");
            part(16, 110, 630, 800, Ui.Raised, "Stash");
            part(1255, 110, 650, 460, Ui.Raised, "Your gear");
            part(1255, 575, 650, 335, Ui.Raised, "");
            for (int x = 0; x < WaystoneConfig.InvCols; x++) for (int y = 0; y < WaystoneConfig.InvRows; y++) part(1271 + x * 52.7, 591 + y * 52.5, 46, 46, Ui.Fill, "");
            var state = new TextBlock { FontSize = 16, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim };
            state.Inlines.Add(new Run(s.ByHand() ? "Set by hand. " : "Already set ") { Foreground = Green, FontWeight = FontWeights.SemiBold });
            state.Inlines.Add(new Run(s.ByHand() ? "Only change it if the app clicks beside the slots." : "for your " + r.Width + " x " + r.Height + " screen. You only need this page if the app clicks beside the slots."));
            var p = Ui.Col(Ui.Text("Inventory", 24, null, true), Ui.Text("The 60 slots of your character. When the app sorts, it carries items through them from one stash tab to another, so it must know where they are.", 16, Ui.Dim).At(0, 4, 0, 18), map, state.At(0, 18, 0, 18),
                Ui.Row(Ui.Second("Show the slots in the game", () => ShowMarks(GridMarks(app.First(r), app.Last(r), WaystoneConfig.InvCols, WaystoneConfig.InvRows))), s.ByHand() ? Ui.Second("Use pre-set", () => { s.Auto(); Changed(); }).At(12) : null, Ui.Ghost("Set by hand", () => { ResetStep(); setByHand = true; Render(); }).At(12)));
            return Keep("inventory", p.At(8, 8, 18));
        }

        FrameworkElement CurrencyPanel()
        {
            const double k = 0.8;
            const int x0 = 32, y0 = 149, wide = 602, high = 460;
            System.Drawing.Rectangle screen = GameScreen();
            var map = new Canvas { Width = wide * k, Height = high * k };
            int byHand = 0;
            foreach (CurrencySlot x in Layout.Currency)
            {
                CurrencySlot s = x;
                bool on = slotAt == s.Name, hand = app.ByHand(s.Name);
                if (hand) byHand++;
                SlotCheck.Answer a = null;
                if (answers != null) answers.TryGetValue(s.Name, out a);
                bool wrong = a != null && !a.Ok && a.Found != null;
                var g = new Grid();
                Image pic = Icons.Get(s.Name, 38);
                pic.HorizontalAlignment = HorizontalAlignment.Center;
                if (a != null && a.Found == null) pic.Opacity = 0.35;
                g.Children.Add(pic);
                g.Children.Add(new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), BorderBrush = on ? Ui.Ember : wrong ? Ui.Amber : Ui.None });
                string rank = s.Name.StartsWith("Greater ") ? "II" : s.Name.StartsWith("Perfect ") ? "III" : "";
                if (rank.Length > 0) g.Children.Add(new TextBlock { Text = rank, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 3), IsHitTestVisible = false });
                if (hand) g.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 4, 0) });
                Button b = Ui.Raw(g, () => { slotAt = on ? null : s.Name; ResetStep(); Render(); }, Ui.Raised, Ui.Picked, Ui.Picked, 8, 0, 0);
                b.Width = b.Height = 54 * k + 1;
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
                b.ToolTip = s.Name + (hand ? " (set by hand)" : "") + (wrong ? "\nThe game shows " + a.Found + " here" : a != null && a.Found == null ? "\nEmpty, so it could not be checked" : "");
                System.Windows.Automation.AutomationProperties.SetName(b, s.Name);
                Canvas.SetLeft(b, (s.X - 27 - x0) * k); Canvas.SetTop(b, (s.Y - 27 - y0) * k);
                map.Children.Add(b);
            }
            {
                // the slot for the item that is crafted
                string item = Layout.Item.Name;
                bool on = slotAt == item;
                var g = new Grid();
                g.Children.Add(Ui.Text("Item", 14, Ui.Dim).Center());
                g.Children.Add(new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), BorderBrush = on ? Ui.Ember : Ui.None });
                if (app.ByHand(item)) { byHand++; g.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0) }); }
                Button b = Ui.Raw(g, () => { slotAt = on ? null : item; ResetStep(); Render(); }, Ui.Raised, Ui.Picked, Ui.Picked, 8, 0, 0);
                b.Width = Layout.ItemWidth * k; b.Height = Layout.ItemHeight * k;
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
                b.ToolTip = "The amulet, ring or belt to roll lies here" + (app.ByHand(item) ? " (set by hand)" : "");
                System.Windows.Automation.AutomationProperties.SetName(b, item);
                Canvas.SetLeft(b, (Layout.Item.X - Layout.ItemWidth / 2 - x0) * k); Canvas.SetTop(b, (Layout.Item.Y - Layout.ItemHeight / 2 - y0) * k);
                map.Children.Add(b);
            }
            string state;
            Brush dot = Ui.Ember;
            if (answers != null)
            {
                int ok = answers.Values.Count(a => a.Ok), empty = answers.Values.Count(a => a.Found == null), wrong = answers.Count - ok - empty;
                state = ok + " of " + answers.Count + " slots are right." + (wrong > 0 ? " " + wrong + " wrong, marked in yellow." : "") + (empty > 0 ? " " + empty + " empty, so not checked." : "");
                if (wrong > 0) dot = Ui.Amber;
            }
            else state = Layout.Currency.Length + 1 - byHand + " slots are pre-set for your " + screen.Width + " x " + screen.Height + " screen" + (byHand > 0 ? ", " + byHand + " set by hand." : ".");
            var under = Ui.Wrap(Ui.Second("Check in the game", CheckSlots).At(0, 0, 10, 8), Ui.Second("Show in the game", () =>
            {
                ShowMarks(Layout.Currency.Concat(new[] { Layout.Item }).Select(c => new MarkOverlay.Mark { At = app.Slot(c.Name, screen).P, W = (c == Layout.Item ? Layout.ItemWidth : Layout.SlotSize) * screen.Height / Layout.BaseHeight, H = (c == Layout.Item ? Layout.ItemHeight : Layout.SlotSize) * screen.Height / Layout.BaseHeight, Strong = app.ByHand(c.Name) }).ToList());
            }).At(0, 0, 10, 8), byHand > 0 ? Ui.Ghost("Reset all slots", () =>
            {
                Dictionary<string, Pt> old = app.Slots;
                app.Slots = new Dictionary<string, Pt>(); answers = null;
                Changed();
                Toast("All slots are pre-set again.", "Undo", () => { app.Slots = old; Changed(); });
            }) : null);
            var a1 = Ui.Col(Ui.Text("Currency tab", 24, null, true), Ui.Hint("Click a slot only if its place is different in your game.").At(0, 4, 0, 16), map, Ui.Row(Ui.Dot(dot).At(0, 0, 10), Ui.Hint(state)).At(0, 14, 0, 14), under);
            map.HorizontalAlignment = HorizontalAlignment.Left;
            var side = Ui.Col(SpotPanel(slotAt == null ? CurrencyTab() : SlotSpot(slotAt), true));
            if (slotAt != null) side.Children.Add(Ui.Ghost("Back to the tab", () => { slotAt = null; ResetStep(); Render(); }).Center().At(0, 8));
            return Keep("currency", Ui.Columns(new double[] { wide * k + 16, 0 }, a1, side.At(8, 8)));
        }

        FrameworkElement Keys()
        {
            var p = Ui.Col(Ui.Text("Keys and speed", 24, null, true).At(0, 0, 0, 22),
                Ui.Row(Key("F6", "Save a position"), Key("F7", "Save an item to the crafting log"), Key("F8", "Start"), Key("F9", "Stop at once")).At(0, 0, 0, 26),
                Ui.Text("Copy an item with"), Ui.Hint("The keys that copy an item's text in your game.").At(0, 0, 0, 8),
                Ui.Seg(app.CopyHotkey, v => { app.CopyHotkey = v; Changed(); }, "Ctrl+Shift+C", "Ctrl+Shift+C", "Ctrl+C", "Ctrl+C", "Ctrl+Alt+C", "Ctrl+Alt+C").At(0, 0, 0, 20),
                Ui.Text("Move items with"), Ui.Hint("Ctrl+Shift moves them to the open tab, even if another tab has an affinity.").At(0, 0, 0, 8),
                Ui.Seg(app.DepositClick, v => { app.DepositClick = v; Changed(); }, "Ctrl+Shift", "Ctrl+Shift+click", "Ctrl", "Ctrl+click").At(0, 0, 0, 20),
                Number("Wait around clicks", "Higher is slower and safer.", app.ActionDelayMs, 0, 150, 5, v => v + " ms", v => app.ActionDelayMs = v),
                Number("Wait after opening a tab", "Raise it if the game is slow to show a tab.", app.TabWaitMs, 100, 2000, 50, v => v + " ms", v => app.TabWaitMs = v),
                SwitchRow("Keep AutoCraft on top", "The window stays above the game.", app.OnTop, v => { app.OnTop = v; Topmost = v; }));
            return Keep("keys", p.At(8, 8, 18));
        }

        static FrameworkElement Key(string key, string what) { return Ui.Row(Ui.Box(Ui.Text(key, 16, null, true), 10, Ui.Raised, 10).At(0, 0, 10), Ui.Text(what, 16, Ui.Dim)).At(0, 0, 28); }
    }
}
