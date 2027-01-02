// The quick wheel: names around the mouse, over the game. Hold the key, move to a name, let go. The page "wheel" says what is in it.
// The parts without windows are in Wheel.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Rect_ = System.Drawing.Rectangle;

namespace AutoCraft
{
    // The drawing, for the game and for the page.
    public class WheelFace : Canvas
    {
        static readonly Brush Slice = Ui.Hex("#1c191a"), Name_ = Ui.Hex("#d6cfd0");
        readonly List<Path> slices = new List<Path>();
        readonly List<TextBlock> names = new List<TextBlock>();
        readonly IList<WheelItem> items;
        readonly TextBlock big = Ui.Text("", 17, null, true).Center(), small = Ui.Text("", 14, Ui.Dim).Center();
        readonly string hint;
        public readonly double Radius;
        public int Lit = -1;

        public WheelFace(IList<WheelItem> items, Func<WheelItem, double, FrameworkElement> icon, string hint, Action<int> click = null)
        {
            this.items = items; this.hint = hint;
            int n = items.Count;
            double R = WheelShape.Outer(n), r = WheelShape.Inner;
            Radius = R + 8;
            Width = Height = 2 * Radius;
            var back = new Ellipse { Width = 2 * Radius, Height = 2 * Radius, Fill = Ui.Hex("#f20b0a0b") };
            Children.Add(back);
            for (int i = 0; i < n; i++)
            {
                int at = i;
                double turn = 2 * Math.PI * i / n;
                var p = new Path { Data = Part(R, r, turn, Math.PI / n, n), Fill = Slice };
                if (click != null) { p.Cursor = System.Windows.Input.Cursors.Hand; p.MouseLeftButtonUp += delegate { click(at); }; }
                slices.Add(p);
                Children.Add(p);
                TextBlock name = Ui.Text(items[i].Name, 14, Name_);
                name.FontWeight = FontWeights.Medium; name.LineHeight = 17; name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextAlignment = TextAlignment.Center;
                names.Add(name);
                // with many names they stand further out, where a slice is wider
                double far = r + (R - r) * (n <= 8 ? 0.5 : 0.58), across = n < 3 ? 2 * far : 2 * far * Math.Sin(Math.PI / n) - 8, along = 2 * Math.Min(far - r, R - far) - 12, side = Math.Abs(Math.Sin(turn)), up = Math.Abs(Math.Cos(turn));
                // how wide a box of this height can be without leaving the slice
                Func<double, double> room = h => Math.Min(170, Math.Min(up < 0.01 ? 999 : (across - h * side) / up, side < 0.01 ? 999 : (along - h * up) / side));
                double size = 22, wide = 0; int lines = 0;
                foreach (double s in new double[] { 36, 28, 22 })
                {
                    for (int l = 1; l <= 3 && lines == 0; l++) { double w = room(s + 4 + 17 * l); if (w >= Need(items[i].Name, l)) { size = s; wide = w; lines = l; } }
                    if (lines > 0) break;
                }
                if (lines == 0) { wide = room(size + 21); lines = wide >= 40 ? 1 : 0; if (lines > 0) name.TextWrapping = TextWrapping.NoWrap; } // the name is cut
                FrameworkElement label = icon(items[i], size);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                if (lines > 0) { name.MaxWidth = wide; name.MaxHeight = 17 * lines; name.HorizontalAlignment = HorizontalAlignment.Center; label = Ui.Col(label, name.At(0, 4)); }
                label.VerticalAlignment = VerticalAlignment.Center;
                var box = new Grid { Width = 180, Height = 140, IsHitTestVisible = false };
                box.Children.Add(label);
                SetLeft(box, Radius + far * Math.Sin(turn) - box.Width / 2); SetTop(box, Radius - far * Math.Cos(turn) - box.Height / 2);
                Children.Add(box);
            }
            var middle = new Border { Width = 2 * r - 32, Height = 2 * r - 32, CornerRadius = new CornerRadius(r), Background = Ui.Panel, Padding = new Thickness(16, 0, 16, 0), IsHitTestVisible = false };
            var words = Ui.Col(big, small.At(0, 4)); words.VerticalAlignment = VerticalAlignment.Center;
            big.MaxHeight = 70; big.TextTrimming = TextTrimming.CharacterEllipsis;
            middle.Child = words;
            SetLeft(middle, Radius - middle.Width / 2); SetTop(middle, Radius - middle.Height / 2);
            Children.Add(middle);
            Light(-1, null);
        }

        static double Wide(string s) { TextBlock t = Ui.Text(s, 14); t.FontFamily = Ui.Font; t.FontWeight = FontWeights.Medium; t.TextWrapping = TextWrapping.NoWrap; t.Measure(new Size(9999, 9999)); return Math.Ceiling(t.DesiredSize.Width) + 1; }

        // The width that a name needs on this many lines, broken between its words.
        static double Need(string name, int lines)
        {
            string[] words = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return 0;
            foreach (double w in Enumerable.Range(0, words.Length).SelectMany(a => Enumerable.Range(1, words.Length - a).Select(c => Wide(string.Join(" ", words, a, c)))).Distinct().OrderBy(x => x))
            {
                int used = 1; string line = "";
                foreach (string x in words)
                {
                    string more = line.Length == 0 ? x : line + " " + x;
                    if (Wide(more) <= w) line = more; else if (line.Length == 0) { used = 99; break; } else { used++; line = x; if (Wide(x) > w) { used = 99; break; } }
                }
                if (used <= lines) return w;
            }
            return 9999;
        }

        // One part of the ring. The gaps have the same width inside and outside.
        static Geometry Part(double R, double r, double turn, double half, int n)
        {
            Geometry g;
            if (n == 1) g = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(), R, R), new EllipseGeometry(new Point(), r, r));
            else
            {
                double a = half - 2.5 / R, b = half - 2.5 / r;
                Func<double, double, Point> at = (far, t) => new Point(far * Math.Sin(t), -far * Math.Cos(t));
                var f = new PathFigure { StartPoint = at(R, turn - a), IsClosed = true };
                f.Segments.Add(new ArcSegment(at(R, turn + a), new Size(R, R), 0, false, SweepDirection.Clockwise, false));
                f.Segments.Add(new LineSegment(at(r, turn + b), false));
                f.Segments.Add(new ArcSegment(at(r, turn - b), new Size(r, r), 0, false, SweepDirection.Counterclockwise, false));
                g = new PathGeometry(new[] { f });
            }
            g.Transform = new TranslateTransform(R + 8, R + 8);
            return g;
        }

        public void Light(int at, string say)
        {
            if (Lit >= 0) { slices[Lit].Fill = Slice; names[Lit].Foreground = Name_; }
            Lit = at;
            if (at >= 0) { slices[at].Fill = Ui.Main; names[at].Foreground = Brushes.White; }
            big.Text = at >= 0 ? items[at].Name : "";
            big.Visibility = at >= 0 ? Visibility.Visible : Visibility.Collapsed;
            small.Text = at >= 0 ? say ?? What(items[at]) : say ?? hint;
        }

        static string What(WheelItem i) { return i.Kind == WheelItem.Chat ? i.Line.Length > 24 ? "Chat" : i.Line : "Search"; }
    }

    // Over the game, around the mouse. It never becomes the active window, so the game keeps the keyboard.
    public class WheelWindow : Window
    {
        public Action<int> Chose = i => { };
        public readonly WheelFace Face;
        readonly Func<bool> held;       // is the key that opened it still down?
        readonly Rect_ screen;
        readonly int count;
        POINT at;                       // the middle, in real pixels
        double scale = 1;
        bool holding = true, moved, done;
        readonly DispatcherTimer look = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(10) };

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);

        public WheelWindow(IList<WheelItem> items, Func<WheelItem, double, FrameworkElement> icon, Rect_ screen, POINT mouse, Func<bool> held)
        {
            this.screen = screen; this.held = held; at = mouse; count = items.Count;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; Title = "AutoCraft quick wheel"; Resources = Ui.Shared();
            FontFamily = Ui.Font; FontSize = 16; Foreground = Ui.Ink; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = screen.Left; Top = screen.Top;
            Face = new WheelFace(items, icon, "Move to a name");
            Width = Face.Width; Height = Face.Height;
            Content = Face;
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Win32.SetWindowLong(h, -20, Win32.GetWindowLong(h, -20) | 0x80 | 0x08000000); // no taskbar, never active
                Place();
            };
            Loaded += delegate { Place(); look.Start(); };
            Closed += delegate { done = true; look.Stop(); };
            MouseLeftButtonUp += delegate { if (!holding) Take(); };
            MouseRightButtonUp += delegate { Finish(-1); };
            look.Tick += delegate { Look(); };
        }

        // All of it stays on the screen. At an edge the wheel moves in, and the mouse goes with it.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.RECT r;
            if (h == IntPtr.Zero || !Win32.GetWindowRect(h, out r)) return;
            int half = (r.Right - r.Left) / 2;
            scale = half / Face.Radius;
            int x = Math.Max(screen.Left + half, Math.Min(at.X, screen.Right - half)), y = Math.Max(screen.Top + half, Math.Min(at.Y, screen.Bottom - half));
            if (x != at.X || y != at.Y)
            {
                POINT now;
                if (Native.GetCursorPos(out now)) SetCursorPos(now.X + x - at.X, now.Y + y - at.Y);
                at.X = x; at.Y = y;
            }
            Win32.SetWindowPos(h, IntPtr.Zero, x - half, y - half, 0, 0, 0x1 | 0x4 | 0x10);
        }

        void Look()
        {
            POINT c;
            if (done || !Native.GetCursorPos(out c)) return;
            double x = c.X - at.X, y = c.Y - at.Y;
            int i = WheelShape.At(x, y, count, 36 * scale);
            if (i >= 0) moved = true;
            if (i != Face.Lit) Face.Light(i, i < 0 && !holding ? "Click a name" : null);
            if (holding)
            {
                if (held()) return;
                holding = false;
                // a short press leaves it open for a click, a move back to the middle closes it
                if (i >= 0) Finish(i); else if (moved) Finish(-1); else Face.Light(-1, "Click a name");
                return;
            }
            bool outside = x * x + y * y > Math.Pow(Face.Radius * scale, 2);
            if (HotKey.Held(0x1B) || outside && (HotKey.Held(1) || HotKey.Held(2))) Finish(-1);
        }

        void Take() { Finish(Face.Lit); }

        // The key was pressed once more while it is open.
        public void Again() { if (!holding) Take(); }

        void Finish(int i)
        {
            if (done) return;
            done = true;
            Close();
            if (i >= 0) Chose(i);
        }
    }

    public partial class Hub
    {
        const string WheelIcon_ = "M12,4 A8,8 0 1 1 11.99,4 M12,9 A3,3 0 1 1 11.99,9 M12,4 V9 M14.6,13.5 L18.9,16 M9.4,13.5 L5.1,16";

        // Own drawings for the wheel, by the name that is saved.
        static readonly string[,] WheelLines =
        {
            { "home", HomeIcon }, { "search", SearchIcon }, { "chat", "M4,5 H20 V16 H11 L7,20 V16 H4 Z" }, { "star", "M12,4 L14.4,9.3 L20,10 L15.8,13.8 L17,19.5 L12,16.6 L7,19.5 L8.2,13.8 L4,10 L9.6,9.3 Z" }, { "heart", "M12,19.5 L5,12 A4,4 0 0 1 12,7.5 A4,4 0 0 1 19,12 Z" },
            { "bolt", "M13,4 L6,13.5 H11.5 L10.5,20 L18,10.5 H12.5 Z" }, { "flag", "M6,20 V4.5 H18 L15,9 L18,13.5 H6" }, { "door", "M7,20 V4.5 H17 V20 M4.5,20 H19.5 M13.8,12 V12.01" }, { "person", "M12,4.5 A3.7,3.7 0 1 1 11.99,4.5 M5,20 A7,7 0 0 1 19,20" }, { "group", "M9,5.5 A3,3 0 1 1 8.99,5.5 M3.5,19 A5.5,5.5 0 0 1 14.5,19 M16.5,7 A2.5,2.5 0 1 1 16.49,7 M17,14 A4.5,4.5 0 0 1 20.5,18.5" },
            { "bag", "M5,8.5 H19 L18,20 H6 Z M9,8.5 V7 A3,3 0 0 1 15,7 V8.5" }, { "coin", "M12,4.5 A7.5,7.5 0 1 1 11.99,4.5 M12,8 V16 M14.5,9.7 H11 A1.6,1.6 0 0 0 11,12 H13 A1.6,1.6 0 0 1 13,14.4 H9.5" }, { "skull", "M12,4 A7,7 0 0 0 7.5,16.2 V19.5 H16.5 V16.2 A7,7 0 0 0 12,4 M9.5,11 V11.6 M14.5,11 V11.6 M12,16.5 V19.5" }, { "clock", "M12,4.5 A7.5,7.5 0 1 1 11.99,4.5 M12,8 V12.3 L15,14" },
            { "check", Ui.Check }, { "cross", Ui.Cross }
        };

        int wheelAt;
        WheelWindow wheel;

        List<WheelItem> Wheel_() { return app.Wheel ?? (app.Wheel = new List<WheelItem>()); }

        // The first start: home, and the first saved searches.
        void FirstWheel()
        {
            if (app.Wheel != null) return;
            app.Wheel = new List<WheelItem> { new WheelItem { Name = "Hideout", Icon = "line:home", Kind = WheelItem.Chat, Line = "/hideout" } };
            foreach (StashSearch s in searches.Take(5)) app.Wheel.Add(OfSearch(s));
        }

        // Once: the old examples go. Always: shortcuts of searches that were deleted go too.
        void TidyWheel()
        {
            if (!searchesRead) return; // no file, or it could not be read
            if (app.Examples < 1)
            {
                app.Examples = 1;
                if (StashSearch.DropOld(searches, searchBook))
                {
                    StashSearch first = searches[0];
                    if (string.IsNullOrEmpty(first.Id)) { first.Id = NewId(); app.Wheel.Insert(Math.Min(1, app.Wheel.Count), OfSearch(first)); }
                    SaveSearches();
                }
            }
            app.Wheel.RemoveAll(x => x.Kind == WheelItem.Search && SearchOf(x) == null);
        }

        void SaveApp()
        {
            if (demo) return;
            try { Write("settings.json", app); } catch (Exception ex) { Toast("Could not save your settings: " + ex.Message, null, null); }
        }

        // Shortcuts came or went, and so did their keys.
        void WheelChanged()
        {
            if (keyAsk == null) Hotkeys(true); else EndKeyAsk(null);
            SaveApp();
            if (page == "search" && !searchNaming) searchMark(); else Render();
        }

        WheelItem OfSearch(StashSearch s) { return new WheelItem { Name = s.Name, Kind = WheelItem.Search, Id = s.Id, Icon = IconOf(s) }; }

        string IconOf(StashSearch s)
        {
            if (s.Kind == StashSearch.Way) return Icons.Waystone(s.Tiers.Count > 0 ? s.Tiers.Max() : 15);
            if (s.Kind == StashSearch.Tab) return (s.Type.Length > 0 ? s.Type : "Ritual") + " Tablet";
            GearKind k = jewelMods.Kinds.FirstOrDefault(x => x.Class == s.Type);
            return k == null ? "line:search" : "base:" + Book.Face(jewelMods, k.Id).Name;
        }

        FrameworkElement IconFor(string icon, double size)
        {
            if (icon.StartsWith("line:"))
                for (int i = 0; i < WheelLines.GetLength(0); i++) if (WheelLines[i, 0] == icon.Substring(5)) return Ui.Line(WheelLines[i, 1], size * 0.86);
            GearBase b = icon.StartsWith("base:") ? jewelMods.Base(icon.Substring(5)) : null;
            if (b != null) return Icons.Art(b.Art, size);
            return icon.Length == 0 || icon.Contains(":") ? Ui.Line(SearchIcon, size * 0.86) : Icons.Get(icon, size);
        }

        FrameworkElement IconFor(WheelItem i, double size) { return IconFor(i.Icon, size); }

        StashSearch SearchOf(WheelItem i) { return i.Kind == WheelItem.Search ? searches.FirstOrDefault(s => s.Id == i.Id) : null; }

        string TextOf(WheelItem i)
        {
            if (i.Kind != WheelItem.Search) return WheelItem.Clean(i.Kind, i.Line);
            StashSearch s = SearchOf(i);
            return s == null ? "" : s.Build(searchBook);
        }

        // ---------- over the game ----------

        void OpenWheel()
        {
            if (running || demo || snapping) return;
            if (wheel != null) { wheel.Again(); return; }
            IntPtr game = Native.GetForegroundWindow();
            POINT c;
            if (!GameText.IsGame(game)) { Flash("Click the game first, then press " + K("wheel"), "", Ui.Amber); return; }
            List<WheelItem> items = Wheel_().Where(x => !x.KeyOnly).ToList();
            if (items.Count == 0) { Flash("Your quick wheel is empty", "", Ui.Amber); return; }
            if (!Native.GetCursorPos(out c)) return;
            HotKey key = KeyAction.KeyOf(app.Keys, "wheel");
            var w = new WheelWindow(items, IconFor, System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).Bounds, c, () => HotKey.Held(key.Vk));
            w.Chose = i => UseWheel(items[i], game, key);
            w.Closed += delegate { if (wheel == w) wheel = null; };
            wheel = w;
            w.Show();
        }

        // The key of one shortcut.
        void UseOwn(WheelItem x)
        {
            if (running || demo || snapping || wheel != null) return;
            IntPtr game = Native.GetForegroundWindow();
            if (GameText.IsGame(game)) UseWheel(x, game, x.Own()); else Flash("Click the game first, then press " + x.Key, "", Ui.Amber);
        }

        void UseWheel(WheelItem i, IntPtr game, HotKey key)
        {
            string text = TextOf(i);
            if (text.Length == 0) { Flash(i.Kind == WheelItem.Search ? "This search was deleted" : "Nothing is set for " + i.Name, "", Ui.Amber); return; }
            if (!PutText(text)) { Flash("Another program is using the clipboard", "", Ui.Amber); return; }
            snapping = true;
            new Thread(() =>
            {
                string problem;
                Inp.Humanize = false;
                try { problem = GameText.Send(game, i.Kind == WheelItem.Chat, () => HotKey.Held(key.Vk)); } catch (Exception ex) { problem = ex.Message; }
                OnUi(delegate { snapping = false; if (problem != null) Flash(problem, "", Ui.Amber); });
            }) { IsBackground = true }.Start();
        }

        // ---------- the page ----------

        FrameworkElement WheelPage()
        {
            List<WheelItem> items = Wheel_();
            wheelAt = Math.Max(0, Math.Min(wheelAt, items.Count - 1));
            WheelItem now = items.Count > 0 ? items[wheelAt] : null;
            var list = new StackPanel();
            var rows = new List<Button>();
            var face = new Viewbox { Stretch = Stretch.Uniform, MaxHeight = 560 };
            Action draw = () =>
            {
                list.Children.Clear(); rows.Clear();
                for (int i = 0; i < items.Count; i++)
                {
                    int at = i;
                    WheelItem x = items[i];
                    StashSearch s = SearchOf(x);
                    bool lost = TextOf(x).Length == 0;
                    TextBlock what = Ui.Hint(lost ? x.Kind == WheelItem.Search ? "This search is gone" : "Nothing to send yet" : (x.Kind == WheelItem.Chat ? "Chat: " + TextOf(x) : s != null && s.Name != x.Name ? "Search: " + s.Name : "Search") + (x.KeyOnly ? ", not in the wheel" : ""));
                    if (lost) what.Foreground = Ui.Amber;
                    var words = Ui.Col(Ui.Limit(Ui.Text(x.Name.Length > 0 ? x.Name : "No name", 16, x.KeyOnly ? Ui.Dim : null, true), 220), Ui.Limit(what, 220));
                    if (x.Own() != null) foreach (TextBlock t in words.Children) t.MaxWidth = Math.Max(90, 196 - 9 * x.Key.Length);
                    words.VerticalAlignment = VerticalAlignment.Center;
                    Button b = Ui.ListRow(Ui.Columns(new double[] { 16, 46, 0 }, Ui.Line(Ui.Grip, 22, Ui.Dim).At(-8), IconFor(x, 32).At(-6), Ui.Split(words, x.Own() == null ? null : new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(x.Key, 14) })).At(0, 6, 0, 6), i == wheelAt, () => { if (keyAsk != null) EndKeyAsk(null); wheelAt = at; Render(); }, 52);
                    AutomationProperties.SetName(b, x.Name + (i == wheelAt ? ", selected" : ""));
                    rows.Add(b);
                    list.Children.Add(b.At(0, 0, 0, 2));
                }
                if (items.Count == 0) list.Children.Add(Ui.Text("Nothing here yet. Add something below.", 16, Ui.Dim).At(14, 8));
                List<WheelItem> shown = items.Where(x => !x.KeyOnly).ToList();
                var f = new WheelFace(shown, IconFor, shown.Count == 0 ? "Empty" : "Move to a name", at => { if (keyAsk != null) EndKeyAsk(null); wheelAt = items.IndexOf(shown[at]); Render(); });
                if (items.Count > 0) f.Light(shown.IndexOf(items[wheelAt]), null);
                face.Child = f;
            };
            draw();
            Action<WheelItem> add = x => { items.Add(x); wheelAt = items.Count - 1; scrolled["wheel"] = 1e6; Changed(); };
            Button saved = null;
            saved = Ui.Add("Saved search", () => SearchMenu(saved, add));
            saved.IsEnabled = searches.Any(s => ShortcutOf(s) == null);
            var left = Page(Ui.Hint("The first one is at the top. Drag to move.").At(14, 6, 0, 10), Keep("wheel", Draggable(list, rows, (from, to) =>
            {
                WheelItem x = items[from]; items.RemoveAt(from); items.Insert(to, x); wheelAt = to; Changed();
            })));
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var adds = Ui.Col(saved, Ui.Add("Chat command", () => add(new WheelItem { Name = "New command", Icon = "line:chat", Kind = WheelItem.Chat, Line = "" })), Ui.Add("Regex from somewhere else", () => add(new WheelItem { Name = "New search", Icon = "line:search", Kind = WheelItem.Text, Line = "" }))).At(4, 8, 0, 0);
            Grid.SetRow(adds, 2); left.Children.Add(adds);

            bool ask = keyAsk == "wheel";
            Button key = ask ? Ui.Primary("Press a key or a mouse button", () => AskKey("wheel")) : Ui.Second(K("wheel"), () => AskKey("wheel"));
            key.ToolTip = "Change the key of the wheel";
            AutomationProperties.SetName(key, "Key of the wheel: " + K("wheel"));
            var how = Ui.Col(Ui.Row(Ui.Text("Key", 16, Ui.Dim).At(0, 0, 14).Middle(), key).Center(),
                Ui.Hint(ask ? "Middle mouse and side buttons work too. Esc cancels." : "Hold it, move to a name and let go. Or press it once and click a name.").Center().At(0, 12, 0, 0),
                !ask && KeyAction.KeyOf(app.Keys, "wheel").Mouse ? Ui.Hint("The game does not get this button while AutoCraft is open.").Center().At(0, 4) : null);
            var right = Page(new Border(), face);
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(how, 2); right.Children.Add(how.At(0, 14, 0, 6));
            return Ui.Columns(new double[] { 310, 16, 0, 16, Wide() > 1500 ? 620 : 400 }, left, null, now == null ? null : WheelEditor(now, draw), null, Ui.Box(right, 18)).At(24, 4, 24, 24);
        }

        FrameworkElement WheelEditor(WheelItem x, Action draw)
        {
            Func<string, UIElement, FrameworkElement> field = (name, what) => Ui.Col(Ui.Hint(name).At(4, 0, 0, 5), what).At(0, 0, 0, 14);
            TextBox name_ = Ui.Input(x.Name, s => { x.Name = s; draw(); });
            name_.MaxLength = 40;
            AutomationProperties.SetName(name_, "Nickname");
            name_.LostFocus += delegate { Save(); };
            FrameworkElement does;
            StashSearch from = SearchOf(x);
            if (x.Kind == WheelItem.Search)
                does = field("Fills in the saved search", from == null ? (UIElement)Ui.Text("It was deleted. Remove this name, or save the search again.", 16, Ui.Amber).At(4) : Ui.Split(Ui.Text(from.Name).At(4).Middle(), Ui.Second("Change it", () => { page = "search"; ShowSearch(from); })));
            else
            {
                TextBlock size = Ui.Hint("");
                Action say = () =>
                {
                    int n = WheelItem.Clean(x.Kind, x.Line).Length;
                    bool over = x.Kind == WheelItem.Text && n > StashSearch.Most;
                    size.Text = x.Kind == WheelItem.Chat ? "One line, for example /hideout. It is sent at once." : over ? "Too long by " + (n - StashSearch.Most) + ". The game takes " + StashSearch.Most + " characters." : n + " of " + StashSearch.Most + " characters. Paste a text from poe2.re or a friend.";
                    size.Foreground = over ? Ui.Amber : Ui.Dim;
                };
                TextBox line = Ui.Input(x.Line, s => { x.Line = s; say(); draw(); });
                AutomationProperties.SetName(line, x.Kind == WheelItem.Chat ? "Chat command" : "Search text");
                line.LostFocus += delegate { Save(); };
                say();
                does = field(x.Kind == WheelItem.Chat ? "Sends this chat command" : "Fills in this search text", Ui.Col(line, size.At(4, 6)));
            }
            var icons = Ui.Wrap();
            foreach (string id in WheelIcons())
            {
                string icon = id;
                bool on = x.Icon == id;
                Button b = Ui.Raw(IconFor(id, 32), () => { x.Icon = icon; Changed(); }, on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Hover, Ui.Picked, 12, 48, 0);
                b.Width = 48;
                string say = id.Substring(id.IndexOf(':') + 1);
                b.ToolTip = say;
                AutomationProperties.SetName(b, "Icon " + say + (on ? ", picked" : ""));
                icons.Children.Add(b.At(0, 0, 3, 3));
            }
            bool ask = keyAsk == "own" && keyFor == x;
            Button key = ask ? Ui.Primary("Press a key", () => AskKey("own", x)) : Ui.Second(x.Own() != null ? x.Key : "Choose a key", () => AskKey("own", x));
            key.MinHeight = 44; key.ToolTip = "One press does this at once, without the wheel";
            AutomationProperties.SetName(key, "Own key: " + (x.Own() != null ? x.Key : "none"));
            var own = Ui.Split(Ui.Col(Ui.Hint("Own key, without the wheel").At(4, 0, 0, 5), Ui.Row(key, x.Own() == null || ask ? null : Ui.Icon(Ui.Cross, "Remove the key", () => { x.Key = ""; WheelChanged(); }).At(4))),
                Ui.Col(Ui.Hint("In the wheel").At(0, 0, 0, 9), Ui.Switch("In the wheel", !x.KeyOnly, v => { x.KeyOnly = !v; Changed(); }))).At(0, 0, 0, 14);
            var remove = Ui.Second("Delete this shortcut", () => TakeOut(x));
            var all = Page(Ui.Col(field("Nickname", name_), does, own, Ui.Hint("Icon").At(4, 0, 0, 5)), Keep("wheel-icons", icons));
            all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(remove, 2); all.Children.Add(remove.At(0, 12));
            return Ui.Box(all, 18);
        }

        void TakeOut(WheelItem x)
        {
            List<WheelItem> items = Wheel_();
            int at = items.IndexOf(x);
            if (at < 0) return;
            items.RemoveAt(at); WheelChanged();
            Toast((page == "wheel" ? "Deleted: " : "Not in the quick wheel any more: ") + x.Name, "Undo", () => { Wheel_().Insert(Math.Min(at, Wheel_().Count), x); wheelAt = at; WheelChanged(); });
        }

        // Drawings, waystones, tablets, orbs, and one item of every type.
        IEnumerable<string> WheelIcons()
        {
            return Enumerable.Range(0, WheelLines.GetLength(0)).Select(i => "line:" + WheelLines[i, 0])
                .Concat(new[] { 14, 15, 16 }.Select(Icons.Waystone)).Concat(TabletMods.Types.Select(t => t + " Tablet")).Concat(new[] { "Divine Orb", "Exalted Orb", "Chaos Orb", "Vaal Orb" })
                .Concat(jewelMods.Kinds.GroupBy(k => k.Class).Select(g => "base:" + Book.Face(jewelMods, g.First().Id).Name)).Distinct();
        }

        void SearchMenu(Button at, Action<WheelItem> add)
        {
            List<StashSearch> left = searches.Where(s => ShortcutOf(s) == null).ToList();
            PopupList(at, left.Select(s => s.Name).ToList(), -1, i => add(OfSearch(left[i])));
        }

        WheelItem ShortcutOf(StashSearch s) { return Wheel_().FirstOrDefault(x => x.Kind == WheelItem.Search && x.Id == s.Id); }
        bool InWheel(StashSearch s) { WheelItem x = ShortcutOf(s); return x != null && !x.KeyOnly; }

        // A shortcut with a key of its own keeps it when it leaves the wheel.
        void PutInWheel(StashSearch s, bool on)
        {
            WheelItem x = ShortcutOf(s);
            if (x == null) { if (on) Wheel_().Add(OfSearch(s)); }
            else if (on || x.Own() != null) x.KeyOnly = !on;
            else Wheel_().Remove(x);
        }

        // One click on the Stash search page puts a search in the wheel, or takes it out again.
        void WheelToggle(StashSearch s)
        {
            bool on = !InWheel(s);
            if (!on && ShortcutOf(s).Own() == null) { TakeOut(ShortcutOf(s)); return; }
            PutInWheel(s, on); WheelChanged();
            Toast(on ? s.Name + " is in the quick wheel." : s.Name + " is not in the wheel any more. Its key still works.", "Open the wheel", () => { wheelAt = Wheel_().IndexOf(ShortcutOf(s)); Go("wheel"); });
        }

        // For the pictures and as a check. The mouse is only moved on the build machine.
        void DemoWheel(Action<string> take, Action<string, Window> shot)
        {
            Action settle = () => { for (int i = 0; i < 6; i++) { Thread.Sleep(25); Dispatcher.Invoke((Action)(() => { }), DispatcherPriority.ApplicationIdle); } };
            page = "wheel"; wheelAt = 0; take("69-wheel");
            app.Wheel[0].Key = "F5"; app.Wheel[2].Key = "Ctrl+Mouse 4"; app.Wheel[2].KeyOnly = true; take("69-wheel-own-key");
            keyAsk = "own"; keyFor = app.Wheel[0]; take("69-wheel-own-key-asking"); keyAsk = null; keyFor = null;
            if (InWheel(searches[1]) || ShortcutOf(searches[1]) != app.Wheel[2]) throw new Exception("a shortcut with only a key counts as in the wheel");
            app.Wheel[0].Key = ""; app.Wheel[2].Key = ""; app.Wheel[2].KeyOnly = false;
            keyAsk = "wheel"; take("69-wheel-key"); keyAsk = null;
            root.Width = 1920; root.Height = 1009; wheelAt = 1; take("69-wheel-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            app.Keys["wheel"] = "Middle mouse";
            if (K("wheel") != "Middle mouse") throw new Exception("the middle mouse button is no key");
            app.Wheel.Add(new WheelItem { Name = "From a friend", Icon = "Divine Orb", Kind = WheelItem.Text, Line = "\"o maximum lif\"" }); wheelAt = app.Wheel.Count - 1; take("69-wheel-text");
            app.Keys.Remove("wheel");
            List<WheelItem> normal = app.Wheel.ToList();
            string[] icons = WheelIcons().ToArray();
            foreach (int n in new[] { 1, 2, 3, 12, 24 })
            {
                var some = Enumerable.Range(0, n).Select(i => i < normal.Count ? normal[i] : new WheelItem { Name = "Shortcut number " + (i + 1), Icon = icons[i * 3 % icons.Length], Line = "/hideout" }).ToList();
                var w = new WheelWindow(some, IconFor, new Rect_(0, 0, 1920, 1080), new POINT { X = 500, Y = 500 }, () => true);
                w.Show(); w.Face.Light(n / 3, null); shot("69-wheel-of-" + n, w); w.Close();
            }
            app.Wheel = new List<WheelItem>(); take("69-wheel-empty"); app.Wheel = normal; wheelAt = 0;
            root.Width = FoldedWidth + SmallPage; root.Height = 600; take("69-wheel-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            page = "search"; int before = normal.Count;
            WheelToggle(searches[0]); if (Wheel_().Count != before - 1) throw new Exception("the search stays in the wheel");
            WheelToggle(searches[0]); if (Wheel_().Count != before || TextOf(Wheel_().Last()) != searches[0].Build(searchBook)) throw new Exception("the search is not in the wheel");
            toast.Child = null;
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            {
                System.Drawing.Rectangle s = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                foreach (string way in new[] { "hold", "press", "back", "edge" })
                {
                    bool down = true; int got = -2;
                    var mid = way == "edge" ? new POINT { X = s.Right - 5, Y = s.Top + 5 } : new POINT { X = s.Width / 2, Y = s.Height / 2 };
                    SetCursorPos(mid.X, mid.Y);
                    var w = new WheelWindow(normal.Take(4).ToList(), IconFor, s, mid, () => down) { Chose = i => got = i };
                    w.Show(); settle();
                    POINT c; Native.GetCursorPos(out c);
                    if (way == "edge" && (s.Right - c.X < 200 || c.Y - s.Top < 200)) throw new Exception("at the edge the mouse is not in the middle of the wheel: " + c.X + ", " + c.Y);
                    if (way == "press") { down = false; settle(); if (!w.IsVisible) throw new Exception("a short press closes the wheel"); }
                    SetCursorPos(c.X + 120, c.Y); settle(); // to the right: the second of four
                    if (way == "back") { SetCursorPos(c.X, c.Y); settle(); }
                    down = false;
                    if (way == "press") w.Again();
                    settle();
                    if (w.IsVisible || got != (way == "back" ? -2 : 1)) throw new Exception("the wheel, " + way + ": chose " + got + ", still open " + w.IsVisible);
                }
                // a mouse button as a key: once for each press, and only over the game
                int hits = 0; bool game = true; Func<bool> real = MouseKeys.InGame;
                MouseKeys.InGame = () => game;
                MouseKeys.Set(new[] { new KeyValuePair<int, HotKey>(6, HotKey.Parse("Middle mouse")) }, id => { if (id == 6) Interlocked.Increment(ref hits); });
                mouse_event(0x20, 0, 0, 0, IntPtr.Zero); settle();
                if (hits != 1 || !HotKey.Held(4)) throw new Exception("the middle mouse button: " + hits + " presses, held " + HotKey.Held(4));
                mouse_event(0x40, 0, 0, 0, IntPtr.Zero); settle();
                if (HotKey.Held(4)) throw new Exception("the middle mouse button stays down");
                game = false; mouse_event(0x20, 0, 0, 0, IntPtr.Zero); mouse_event(0x40, 0, 0, 0, IntPtr.Zero); settle();
                if (hits != 1) throw new Exception("the middle mouse button acts outside the game");
                MouseKeys.Set(new KeyValuePair<int, HotKey>[0], null); MouseKeys.InGame = real;
            }
            page = "jewel";
        }
    }
}
