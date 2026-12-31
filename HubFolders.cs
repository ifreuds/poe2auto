// The first page of the crafting log: folders on the left, the items of the open one on the right.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        const string AllItems = "all";
        const string FolderShape = "M3.5,6 H9.5 L11.5,8.5 H20.5 V18.5 H3.5 Z", GridShape = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z", MoveShape = "M3.5,6 H9.5 L11.5,8.5 H20.5 V18.5 H3.5 Z M8.5,13.5 H15.5 M12.8,10.8 L15.5,13.5 L12.8,16.2";
        List<CraftFolder> craftFolders = new List<CraftFolder>();
        string craftFilter;  // CraftRecord.Status, null = all
        bool craftsAll;      // more than the newest 200
        int modColumns = 1;  // of the last row, so that the next page starts right

        // ---------- which folder ----------

        // null = all items
        CraftFolder FolderNow() { return app.CraftFolder == AllItems ? null : craftFolders.FirstOrDefault(f => f.Id == app.CraftFolder) ?? CraftFolder.Of(app.League, craftFolders); }

        CraftFolder FolderOf(CraftRecord r) { return CraftFolder.Of(r, craftFolders); }

        // Without the empty folders of other leagues.
        List<CraftFolder> Folders()
        {
            var used = new HashSet<CraftFolder>(crafts.Select(FolderOf));
            return CraftFolder.Sorted(craftFolders, app.League).Where(f => !f.IsHome() || f.League == app.League || used.Contains(f)).ToList();
        }

        // A new item goes into the open folder, but never into the one of another league by itself.
        void PutAway(CraftRecord r)
        {
            CraftFolder f = FolderNow();
            r.Folder = f != null && !f.IsHome() ? f.Id : "";
            FolderFollows(r);
        }

        // Going back from an item leads to the folder it is in.
        void FolderFollows(CraftRecord r) { if (app.CraftFolder != AllItems && crafts.Contains(r)) app.CraftFolder = FolderOf(r).Id; }

        void OpenFolder(string id) { app.CraftFolder = id; craftFilter = null; craftsAll = false; Changed(); }

        void MoveItem(CraftRecord r, CraftFolder to)
        {
            if (FolderOf(r) == to) return;
            string was = r.Folder;
            r.Folder = to.Id;
            Changed();
            Toast(OwnName(r) + " moved to " + to.Name, "Undo", () => { r.Folder = was; Changed(); });
        }

        Button BackToList()
        {
            CraftFolder f = FolderNow();
            Button b = Ui.Second("", ToCrafts);
            b.Content = Ui.Limit(Ui.Text("\u2039  " + (f == null ? "All items" : f.Name)), 170);
            AutomationProperties.SetName(b, "Back to the list");
            return b;
        }

        // ---------- what an item is ----------

        static Brush StatusInk(string s) { return Ui.Hex(s == CraftRecord.ForSale ? "#efb955" : s == CraftRecord.Sold ? "#86d69a" : s == CraftRecord.Kept ? "#8fc4ff" : s == CraftRecord.Failed ? "#c9b8b9" : "#ff9a85"); }
        static string StatusBack(string s) { return s == CraftRecord.ForSale ? "#362812" : s == CraftRecord.Sold ? "#17301f" : s == CraftRecord.Kept ? "#16283a" : s == CraftRecord.Failed ? "#302a2b" : "#3a1a14"; }

        static FrameworkElement SmallDot(Brush color, double size = 7) { return new Ellipse { Width = size, Height = size, Fill = color, VerticalAlignment = VerticalAlignment.Center }; }

        static FrameworkElement StatusTag(string status)
        {
            var name = Ui.Text(StatusName(status), 14, StatusInk(status), true); name.TextWrapping = TextWrapping.NoWrap;
            return new Border { Background = Ui.Hex(StatusBack(status)), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = Ui.Row(SmallDot(StatusInk(status)).At(0, 1, 8), name) };
        }

        class Look { public string Name = ""; public List<JewelRoll> Mods = new List<JewelRoll>(); }
        readonly ConditionalWeakTable<CraftShot, Look> looks = new ConditionalWeakTable<CraftShot, Look>(); // reading an item text takes a while, and it never changes

        Look LookOf(CraftRecord r)
        {
            CraftShot s = r.Now();
            Look l;
            if (s == null) return new Look { Name = CraftName(r) };
            if (looks.TryGetValue(s, out l)) return l;
            l = new Look { Name = CraftName(r), Mods = RollsOf(s).OrderBy(m => m.Tier > 0 ? m.Tier : 99).ToList() };
            if (s.Text.Length == 0) return l; // from the rolling log, which may still go on
            string[] lines = s.Text.Split('\n').Select(x => x.Trim()).ToArray();
            int at = Array.FindIndex(lines, x => x.StartsWith("Rarity: "));
            if (at >= 0 && at + 1 < lines.Length && !lines[at + 1].StartsWith("--")) l.Name = lines[at + 1];
            looks.Add(s, l);
            return l;
        }

        // "Dusk Loop", or the base when the item has no name of its own
        string OwnName(CraftRecord r) { return LookOf(r).Name; }

        void OpenItem(CraftRecord r) { if (r.Status != CraftRecord.Crafting && Story.Worth(r)) OpenStory(r, true); else OpenCraft(r); }

        // ---------- the page ----------

        FrameworkElement CraftList()
        {
            CraftFolder.Of(app.League, craftFolders); // also there without an item
            CraftFolder now = FolderNow();
            List<CraftRecord> mine = now == null ? crafts : crafts.Where(r => FolderOf(r) == now).ToList();
            if (craftFilter != null && !mine.Any(r => r.Status == craftFilter)) craftFilter = null;

            var targets = new Dictionary<Rectangle, CraftFolder>();
            var rows = new Dictionary<Button, CraftRecord>();

            // left: the folders
            var left = Ui.Col(FolderRow(null, now == null, crafts, targets));
            foreach (CraftFolder f in Folders()) { CraftFolder x = f; left.Children.Add(FolderRow(x, now == x, crafts.Where(r => FolderOf(r) == x).ToList(), targets)); }
            left.Children.Add(new Border { Height = 1, Background = Ui.Track, Opacity = 0.6 }.At(14, 12, 14, 8));
            left.Children.Add(Ui.Ghost("Open a shared craft", OpenShared));
            left.Children.Add(Ui.Hint("The log is only on this PC, in craft-log.json next to AutoCraft.exe.").At(14, 6, 8, 8));
            var leftTop = Ui.Split(Ui.Text("Folders", 18, null, true).At(14), Ui.Add("New folder", () => ShowFolder(null)));
            var side = Page(leftTop.At(0, 0, 0, 8), Keep("craft-folders", left.At(0, 0, 4)));

            // right: the open folder
            var name = Ui.Row(Ui.Limit(Ui.Text(now == null ? "All items" : now.Name, 26, null, true), 400));
            if (now != null)
            {
                name.Children.Add(Ui.Icon(Pen, "Change this folder", () => ShowFolder(now)).At(8));
                if (now.League.Length > 0 && now.League != now.Name) name.Children.Add(Ui.Limit(Ui.Hint(now.League), 170).At(8));
            }
            bool can = Rolled().Count > 0;
            var buttons = Ui.Row(can ? Ui.Second("From a rolled item", ShowRolled).At(0, 0, 10).Middle() : null, Ui.Primary("New item", NewCraft));
            var p = new StackPanel();
            if (mine.Count > 0)
            {
                p.Children.Add(Totals(mine));
                p.Children.Add(Filters(mine));
                List<CraftRecord> shown = Enumerable.Reverse(mine).Where(r => craftFilter == null || r.Status == craftFilter).ToList();
                var list = new StackPanel();
                FillRows(list, "crafts-" + app.CraftFolder, 116, shown.Take(craftsAll ? int.MaxValue : 200).Select(r => (Func<UIElement>)(() => ItemRow(r, rows))));
                p.Children.Add(list);
                if (shown.Count > 200 && !craftsAll) p.Children.Add(Ui.Row(Ui.Hint("These are the newest 200 of " + shown.Count + "."), Ui.Ghost("Show all", () => { craftsAll = true; Render(); }).At(8)).At(14, 4));
            }
            else p.Children.Add(Ui.Box(crafts.Count == 0 ?
                Ui.Col(Ui.Text("What does your craft really cost?", 24, null, true), Ui.Text("Start with a new item" + (can ? ", or go on with one you rolled" : "") + ". Press " + K("item") + " on it in the game after every step: the app sees what changed, asks what you used and adds up the cost.", 16, Ui.Dim).At(0, 8)) :
                Ui.Col(Ui.Text("Nothing in this folder yet", 20, null, true), Ui.Text("New items go here while it is open. You can also drag an item from another folder onto it.", 16, Ui.Dim).At(0, 6)), 28));
            var right = Page(Ui.Split(name, buttons).At(0, 0, 0, 14), Keep("crafts-" + app.CraftFolder, p.At(0, 0, 6)));
            return DragItems(Ui.Columns(new double[] { 268, 22, 0 }, side, null, right).At(24, 2, 18, 16), rows, targets);
        }

        FrameworkElement FolderRow(CraftFolder f, bool on, List<CraftRecord> items, Dictionary<Rectangle, CraftFolder> targets)
        {
            CraftTotals t = CraftTotals.Of(items);
            string name = f == null ? "All items" : f.Name;
            var gain = f != null && t.SpentDone > 0 ? Ui.Text(Money(t.Profit, true), 14, Gain(t.Profit), true) : null;
            if (gain != null) gain.TextWrapping = TextWrapping.NoWrap;
            string count = items.Count + (items.Count == 1 ? " item" : " items") + (f != null && f.League != app.League ? ", old league" : "");
            var words = Ui.Col(Ui.Limit(Ui.Text(name, 15, null, true), 202), Ui.Split(Ui.Hint(count), gain));
            Brush back = on ? new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#30efb955"), (Color)ColorConverter.ConvertFromString("#0defb955"), 0) : Ui.None;
            Button b = Ui.Raw(Ui.Columns(new double[] { 34, 0 }, Ui.Line(f == null ? GridShape : FolderShape, 21, on ? Ui.Amber : Ui.Dim).At(-14), words), () => OpenFolder(f == null ? AllItems : f.Id), back, on ? back : Ui.Panel, Ui.Hover, 14, 62, 12);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(b, "Folder " + name + (on ? ", selected" : ""));
            var g = new Grid();
            g.Children.Add(b);
            if (f != null)
            {
                var edge = new Rectangle { RadiusX = 14, RadiusY = 14, Stroke = Ui.Hex("#6b572f"), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false, Visibility = Visibility.Hidden };
                g.Children.Add(edge);
                targets[edge] = f;
            }
            return g.At(0, 0, 0, 4);
        }

        // One slim line. A divine is not worth the same in every league, so every league has its own.
        FrameworkElement Totals(List<CraftRecord> items)
        {
            List<IGrouping<string, CraftRecord>> leagues = items.GroupBy(r => r.League ?? "").OrderBy(g => g.Key == app.League ? 0 : 1).ThenByDescending(g => g.Max(r => r.Start), StringComparer.Ordinal).ToList();
            var all = new StackPanel();
            foreach (IGrouping<string, CraftRecord> g in leagues)
            {
                CraftTotals t = CraftTotals.Of(g);
                var line = new WrapPanel();
                Action<string, string, Brush, string> cell = (name, value, ink, after) =>
                {
                    var v = Ui.Text(value, 18, ink, true); v.TextWrapping = TextWrapping.NoWrap;
                    line.Children.Add(Ui.Row(Ui.Hint(name).At(0, 1, 8), v, after == null ? null : Ui.Hint(after).At(8, 1)).At(0, 3, 30, 3));
                };
                if (leagues.Count > 1) line.Children.Add(Ui.Limit(Ui.Text(g.Key.Length > 0 ? g.Key : "Unknown league", 14, null, true), 210).At(0, 0, 26));
                if (t.SpentDone > 0) cell(t.Profit < -0.005 ? "Loss" : "Profit", Money(t.Profit, true), Gain(t.Profit), "sold and failed");
                cell("Spent", Money(t.Spent), null, null);
                if (t.SpentOpen > 0) cell("Not earned back", Money(t.SpentOpen), null, null);
                if (t.Asking > 0) cell("For sale at", Money(t.Asking), null, null);
                if (t.NoWorth > 0) line.Children.Add(Ui.Row(SmallDot(Ui.Amber).At(0, 0, 8), Ui.Text(t.NoWorth + " sold without a price, not counted", 14, Ui.Amber)).At(0, 3));
                var box = Ui.Box(line, 0, null, 14); box.Padding = new Thickness(20, 9, 8, 9);
                all.Children.Add(box.At(0, 0, 0, 6));
            }
            if (leagues.Count > 1) all.Children.Add(Ui.Hint("A divine is not worth the same in every league, so leagues are not added up.").At(20, 0, 0, 4));
            return all;
        }

        FrameworkElement Filters(List<CraftRecord> items)
        {
            var p = new WrapPanel();
            foreach (string s in new[] { null, CraftRecord.Crafting, CraftRecord.ForSale, CraftRecord.Sold, CraftRecord.Kept, CraftRecord.Failed })
            {
                string x = s;
                int n = s == null ? items.Count : items.Count(r => r.Status == s);
                if (n == 0) continue;
                bool on = craftFilter == s;
                string name = s == null ? "All" : StatusName(s);
                Button b = Ui.Raw(Ui.Row(s == null ? null : SmallDot(StatusInk(s), 9).At(0, 0, 9), Ui.Text(name, 16, on ? Ui.Ink : Ui.Hex("#cfc8c9")), Ui.Hint(n.ToString()).At(9)), () => { craftFilter = x; Render(); }, on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Raised, Ui.Hover, 12, 42, 14);
                AutomationProperties.SetName(b, name + (on ? ", selected" : ""));
                p.Children.Add(b.At(0, 0, 6, 0));
            }
            return p.At(0, 4, 0, 10);
        }

        FrameworkElement ItemRow(CraftRecord r, Dictionary<Button, CraftRecord> rows)
        {
            Look look = LookOf(r);
            CraftShot shot = r.Now();
            Brush rarity = shot == null ? Ui.Ink : shot.Rarity == "Rare" ? Gold : shot.Rarity == "Magic" ? Blue : shot.Rarity == "Unique" ? Ui.Amber : Ui.Ink;
            var c = (Color)ColorConverter.ConvertFromString(StatusBack(r.Status));
            var glow = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { RadiusX = 0.75, RadiusY = 0.75 };
            var picture = new Border { Width = 84, Height = 84, CornerRadius = new CornerRadius(12), Background = Ui.Bg, HorizontalAlignment = HorizontalAlignment.Left, Child = new Border { CornerRadius = new CornerRadius(12), Background = glow, Child = Icons.Gear(CraftArt(r.Name, r.Kind), TypeOf(r.Kind), 72).Center() } };

            string based = r.Name;
            var words = Ui.Col(Ui.Limit(Ui.Text(look.Name, 18, rarity, true), 196), based.Length > 0 && based != look.Name ? Ui.Limit(Ui.Text(based, 14, Ui.Hex("#cfc8c9")), 196) : null, Ui.Row(StatusTag(r.Status), Ui.Hint(StepCount(r)).At(9)).At(0, 6));
            words.VerticalAlignment = VerticalAlignment.Center;

            FrameworkElement mods;
            if (look.Mods.Count == 0) mods = Ui.Hint(shot == null ? "Not saved yet. Press " + K("item") + " on it in the game." : "No modifiers");
            else
            {
                var g = new UniformGrid { Columns = modColumns, VerticalAlignment = VerticalAlignment.Center };
                foreach (JewelRoll m in look.Mods)
                {
                    var text = Ui.Text(m.Seen.Replace(" / ", ", "), 14, Blue); text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis; text.ToolTip = text.Text;
                    g.Children.Add(Ui.Columns(new double[] { 32, 0 }, Ui.Text(m.Tier > 0 ? "T" + m.Tier : "T?", 13, m.Tier == 1 ? Ui.Amber : Ui.Dim, true), text).At(0, 2, 10, 2));
                }
                g.SizeChanged += (o, e) => { int n = g.ActualWidth >= 520 ? 2 : 1; if (g.Columns != n) { modColumns = n; g.Columns = n; } };
                mods = g;
            }

            bool sold = r.Status == CraftRecord.Sold, sale = r.Status == CraftRecord.ForSale, failed = r.Status == CraftRecord.Failed, priced = r.Worth > 0 && (sold || sale);
            string cost = "cost " + Money(r.Spent());
            var big = Ui.Text(failed ? Money(-r.Spent()) : sold && priced ? Money(r.Profit(), true) : sale && priced ? Money(r.Worth) : Money(r.Spent()), 20, failed ? Ui.Amber : sold && priced ? Gain(r.Profit()) : null, true);
            var money = Ui.Col(big, Ui.Hint(failed ? "lost" : priced ? (sold ? "sold for " + Money(r.Worth) : Money(r.Profit(), true) + " if it sells") : sold || sale ? "cost, no price yet" : r.Status == CraftRecord.Kept ? "cost" : "spent so far"), priced ? Ui.Hint(cost) : null);
            foreach (TextBlock t in money.Children) { t.HorizontalAlignment = HorizontalAlignment.Right; t.TextWrapping = TextWrapping.NoWrap; }
            money.VerticalAlignment = VerticalAlignment.Center;

            Button b = Ui.Raw(Ui.Columns(new double[] { 98, 206, 0, 132, 46 }, picture, words, mods, money, null).At(0, 10, 0, 10), () => OpenItem(r), Ui.Panel, Ui.Raised, Ui.Hover, 16, 108, 12);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(b, look.Name + ", " + StatusName(r.Status));
            rows[b] = r;
            // not inside the row: a click on it would open the item too
            Button move = null;
            move = Ui.Icon(MoveShape, "Move to a folder", () => MoveMenu(move, r));
            move.HorizontalAlignment = HorizontalAlignment.Right; move.VerticalAlignment = VerticalAlignment.Center;
            var all = new Grid();
            all.Children.Add(b); all.Children.Add(move.At(0, 0, 8));
            return all.At(0, 0, 0, 8);
        }

        void MoveMenu(Button at, CraftRecord r)
        {
            List<CraftFolder> to = Folders().Where(f => f != FolderOf(r)).ToList();
            PopupList(at, to.Select(f => f.Name).Concat(new[] { "New folder" }).ToList(), -1, i => { if (i < to.Count) MoveItem(r, to[i]); else ShowFolder(null, r); });
        }

        // ---------- dragging an item onto a folder ----------

        FrameworkElement DragItems(FrameworkElement page, Dictionary<Button, CraftRecord> rows, Dictionary<Rectangle, CraftFolder> targets)
        {
            var g = new Grid { Background = Ui.None };
            var label = new Border { Background = Ui.Picked, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 8, 14, 9), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Hidden };
            g.Children.Add(page); g.Children.Add(label);
            Button from = null;
            bool dragging = false;
            Rectangle over = null;
            var down = new Point();
            Action end = () =>
            {
                if (from != null) from.Opacity = 1;
                foreach (Rectangle t in targets.Keys) t.Visibility = Visibility.Hidden;
                label.Visibility = Visibility.Hidden; g.Cursor = null;
                dragging = false; from = null; over = null;
            };
            g.PreviewMouseLeftButtonDown += (s, e) => { Button b = Above<Button>(e.OriginalSource); from = b != null && rows.ContainsKey(b) ? b : null; down = e.GetPosition(g); };
            g.PreviewMouseMove += (s, e) =>
            {
                if (from == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { end(); return; }
                Point at = e.GetPosition(g);
                if (!dragging)
                {
                    if (Math.Abs(at.X - down.X) + Math.Abs(at.Y - down.Y) < 9) return;
                    dragging = true;
                    g.CaptureMouse(); // the row loses the mouse, so this is no click any more
                    from.Opacity = 0.45; g.Cursor = Cursors.SizeAll;
                    label.Child = Ui.Text(OwnName(rows[from]), 16, null, true);
                    label.Visibility = Visibility.Visible;
                }
                CraftFolder home = FolderOf(rows[from]);
                over = null;
                foreach (KeyValuePair<Rectangle, CraftFolder> t in targets)
                {
                    if (t.Value == home) continue;
                    Point p = e.GetPosition(t.Key);
                    bool on = p.X >= 0 && p.Y >= 0 && p.X <= t.Key.ActualWidth && p.Y <= t.Key.ActualHeight;
                    if (on) over = t.Key;
                    t.Key.Visibility = Visibility.Visible;
                    t.Key.Stroke = on ? Ui.Amber : Ui.Hex("#6b572f");
                    t.Key.Fill = on ? Ui.Hex("#30efb955") : null;
                }
                label.Margin = new Thickness(Math.Max(0, at.X + 14), Math.Max(0, at.Y + 10), 0, 0);
                e.Handled = true;
            };
            g.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) { from = null; return; }
                CraftRecord r = rows[from];
                CraftFolder to = over == null ? null : targets[over];
                end();
                g.ReleaseMouseCapture();
                e.Handled = true;
                if (to != null) MoveItem(r, to);
            };
            g.LostMouseCapture += (s, e) => { if (dragging && e.OriginalSource == g) end(); };
            return g;
        }

        // ---------- cards ----------

        void ShowCard(UIElement content, double width)
        {
            var card = Ui.Box(content, 24, Ui.Raised, 22);
            card.Width = width; card.VerticalAlignment = VerticalAlignment.Center; card.HorizontalAlignment = HorizontalAlignment.Center;
            finishAt = null;
            finish.Background = Ui.Hex("#d9000000"); finish.Child = card; finish.Visibility = Visibility.Visible;
        }

        // f = null: a new folder, which can take an item at once
        void ShowFolder(CraftFolder f, CraftRecord item = null)
        {
            string name = f == null ? "" : f.Name, league = f == null ? app.League : f.League;
            TextBox box = null;
            Action save = () =>
            {
                string n = name.Trim().Length > 0 ? name.Trim() : f == null ? "New folder" : f.Name;
                CloseFinish();
                if (f != null) { f.Name = n; f.League = league; Changed(); return; }
                CraftFolder made = CraftFolder.Make(n, league, craftFolders);
                if (item != null) MoveItem(item, made); else OpenFolder(made.Id);
            };
            box = Ui.Input(name, x => name = x, 18, false, Ui.Panel);
            box.MaxLength = 60; box.Height = 48;
            box.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; save(); } };
            box.Loaded += delegate { box.Focus(); box.SelectAll(); };
            AutomationProperties.SetName(box, "Folder name");
            var p = Ui.Col(Ui.Split(Ui.Text(f == null ? "New folder" : "Change folder", 24, null, true), Ui.Icon(Ui.Cross, "Close", CloseFinish)).At(0, 0, 0, 14), Ui.Hint("Name").At(4, 0, 0, 6), box);
            if (f == null)
            {
                var quick = new WrapPanel();
                foreach (string s in new[] { "Session " + DateTime.Now.ToString("d MMM", CultureInfo.InvariantCulture), "For my own character" })
                {
                    string x = s;
                    quick.Children.Add(Ui.Raw(Ui.Text(x, 14), () => { box.Text = x; box.Focus(); box.CaretIndex = x.Length; }, Ui.Hover, Ui.Picked, Ui.Picked, 10, 34, 12).At(0, 0, 8, 0));
                }
                p.Children.Add(quick.At(0, 10));
            }
            if (f != null && !f.IsHome() && f.League != app.League && app.League.Length > 0)
            {
                p.Children.Add(Ui.Hint("League").At(4, 16, 0, 6));
                p.Children.Add(Ui.Seg(league, v => { f.League = v; if (name.Trim().Length > 0) f.Name = name.Trim(); CloseFinish(); Changed(); ShowFolder(f); }, f.League, f.League.Length > 0 ? f.League : "None", app.League, app.League));
            }
            else p.Children.Add(Ui.Hint(league.Length > 0 ? "League: " + league : "No league is set. You can choose one in Settings.").At(4, 14));

            FrameworkElement bin = null;
            int inside = f == null ? 0 : crafts.Count(r => FolderOf(r) == f);
            if (f != null && !f.IsHome())
            {
                bin = Ui.Ghost("Delete folder", () =>
                {
                    int at = craftFolders.IndexOf(f);
                    CloseFinish();
                    craftFolders.Remove(f);
                    OpenFolder("");
                    Toast("Folder deleted: " + f.Name, "Undo", () => { craftFolders.Insert(Math.Min(at, craftFolders.Count), f); OpenFolder(f.Id); });
                });
                if (inside > 0) p.Children.Add(Ui.Hint("If you delete it, its " + (inside == 1 ? "item goes" : inside + " items go") + " to the folder of the league.").At(4, 8));
            }
            var ok = Ui.Row(Ui.Ghost("Cancel", CloseFinish).At(0, 0, 8).Middle(), Ui.Primary(f == null ? "Create folder" : "Save", save));
            p.Children.Add(Ui.Split(bin ?? new Grid(), ok).At(0, 22, 0, 0));
            ShowCard(p, 520);
        }

        // ---------- the pictures for the build, and a check with the real mouse ----------

        void DemoFolders(Action<string> take, Action<string> press, Action<string, Window> shot)
        {
            const string old = "Rise of the Abyssal";
            Func<string, int, string, string> mod = (side, tier, line) => "{ " + side + " Modifier \"x\" (Tier: " + tier + ") }\n" + line + "\n";
            Action<string, string, string, string, double, double, string, int, string[]> add = (day, name, based, cls, cost, worth, status, steps, mods) =>
            {
                string text = "Item Class: " + cls + "\nRarity: Rare\n" + name + "\n" + based + "\n--------\nItem Level: 82\n--------\n" + string.Join("", mods.Select(m => mod(m[0] == 'P' ? "Prefix" : "Suffix", m[1] - '0', m.Substring(3))).ToArray());
                CraftShot s = CraftShot.Read(text, jewelMods, DateTime.Now);
                var r = new CraftRecord { Start = day + "T12:00:00", Name = s.Base, Kind = s.Kind, League = day.StartsWith("2026-10") ? old : app.League, Cost = cost / 2, Worth = worth, Status = status, First = s };
                for (int i = 0; i < steps; i++) r.Steps.Add(new CraftStep { After = s, Uses = { new CraftUse { Id = materials.Named("Orb of Annulment").Id, Name = "Orb of Annulment", Count = 1, Each = cost / 2 / steps } } });
                crafts.Add(r);
            };
            foreach (CraftRecord r in crafts) r.League = app.League;
            add("2026-10-02", "Beast Idol", "Solar Amulet", "Amulets", 22, 65, CraftRecord.Sold, 11, new[] { "P1 +49 to Spirit", "S1 +3 to Level of all Spell Skills", "S2 22% increased Cast Speed" });
            add("2026-10-05", "Honour Knot", "Prismatic Ring", "Rings", 9, 0, CraftRecord.Sold, 4, new[] { "P1 +115 to maximum Life", "S3 +31% to Cold Resistance" });
            add("2026-12-30", "Storm Lash", "Heavy Belt", "Belts", 2.1, 0, CraftRecord.Kept, 3, new[] { "P1 +174 to maximum Life", "S2 +34% to Fire Resistance", "S2 +30 to Strength" });
            add("2026-12-30", "Rapture Razor", "Greatsword", "Two Hand Swords", 16.5, 0, CraftRecord.Crafting, 2, new[] { "P1 Adds 38 to 83 Physical Damage", "P3 146% increased Physical Damage", "S1 +3 to Level of all Attack Skills" });
            add("2026-12-31", "Kraken Clasp", "Amber Amulet", "Amulets", 80.9, 165, CraftRecord.ForSale, 9, new[] { "P1 +50 to Spirit", "P2 43% increased Armour", "P3 +118 to maximum Life", "S1 +3 to Level of all Melee Skills", "S1 +31 to Strength", "S2 34% increased Critical Damage Bonus" });
            add("2026-12-31", "Gloom Heart", "Bloodstone Amulet", "Amulets", 59, 90, CraftRecord.Sold, 15, new[] { "P1 +155 to maximum Life", "P1 8% increased maximum Life", "P3 +38 to Spirit", "S1 +4 to Level of all Melee Skills", "S2 +37% to Fire Resistance", "S1 +27% to Chaos Resistance" });
            Action<bool, string> must = (ok, what) => { if (!ok) throw new Exception("crafting log folders: " + what); };
            CraftRecord belt = crafts.First(r => OwnName(r) == "Storm Lash"), clasp = crafts.First(r => OwnName(r) == "Kraken Clasp");
            app.CraftFolder = ""; take("90-folders");
            must(Folders().Count == 2 && FolderOf(belt).Name == app.League && FolderOf(crafts.First(r => r.League == old)).Name == old, "the items are not in the folder of their league");
            press("New folder"); take("91-folder-new"); press("Session " + DateTime.Now.ToString("d MMM", CultureInfo.InvariantCulture)); press("Create folder");
            CraftFolder made = FolderNow();
            must(Folders().Count == 3 && made != null && !made.IsHome(), "the new folder is not open"); take("91-folder-empty");
            NewCraft(); must(FolderOf(craftAt) == made, "a new item is not in the open folder"); take("92-item-in-folder"); crafts.Remove(craftAt); craftAt = null; Render();
            MoveItem(belt, made); must(FolderOf(belt) == made, "an item did not move"); press("Undo"); must(FolderOf(belt).IsHome(), "Undo did not bring the item back");
            MoveItem(belt, made); OpenCraft(clasp); must(FolderNow() == FolderOf(clasp), "going back from an item leads to another folder"); take("92-item-levels"); press("Back to the list"); toast.Child = null;
            press("Folder All items"); must(FolderNow() == null, "All items did not open"); take("93-folders-all"); press("Sold"); must(craftFilter == CraftRecord.Sold, "the filter did not work"); take("93-folders-sold"); press("All");
            root.Width = 1920; root.Height = 1009; OpenFolder(""); take("94-folders-big"); take("94-folders-big"); root.Width = FoldedWidth + SmallPage; root.Height = 600; take("94-folders-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            OpenFolder(made.Id); ShowFolder(made); take("95-folder-change"); press("Delete folder"); must(Folders().Count == 2 && FolderOf(belt).IsHome(), "deleting a folder lost an item"); press("Undo"); must(FolderOf(belt) == made, "Undo did not bring the folder back"); toast.Child = null;
            if (Rolled().Count > 0) { ShowRolled(); take("95-folder-rolled"); CloseFinish(); }
            OpenFolder(""); Render(); UpdateLayout();
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
            Action settle = () => { for (int i = 0; i < 4; i++) { System.Threading.Thread.Sleep(30); Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); } };
            Action<string> go = name => { Button b = Buttons(this).First(x => AutomationProperties.GetName(x).StartsWith(name)); Point p = b.PointToScreen(new Point(50, 30)); SetCursorPos((int)p.X, (int)p.Y); settle(); };
            settle(); go("Kraken Clasp"); mouse_event(2, 0, 0, 0, IntPtr.Zero); settle();
            go("Folder Session"); shot("96-folders-drag", this); mouse_event(4, 0, 0, 0, IntPtr.Zero); settle();
            must(FolderOf(clasp) == made && craftAt == null && story == null, "dragging an item onto a folder did not move it"); shot("96-folders-moved", this);
            press("Undo"); must(FolderOf(clasp).IsHome(), "Undo after dragging");
            settle(); go("Kraken Clasp"); mouse_event(2, 0, 0, 0, IntPtr.Zero); settle(); mouse_event(4, 0, 0, 0, IntPtr.Zero); settle();
            must(story != null && story.Craft == clasp, "a click on an item does not open it"); CloseStory(); craftAt = null;
        }

        List<JewelRecord> Rolled() { return rolled.Where(r => !r.Done() && CraftOf(r) == null).Reverse().Take(40).ToList(); }

        void ShowRolled()
        {
            var list = new StackPanel();
            foreach (JewelRecord x in Rolled())
            {
                JewelRecord r = x;
                var words = Ui.Col(Ui.Text(r.Base, 16, null, true), Ui.Limit(Ui.Hint(Ended(r) + ", " + r.Time().ToString("d MMM HH:mm", CultureInfo.InvariantCulture)), 360));
                words.VerticalAlignment = VerticalAlignment.Center;
                Button b = Ui.Raw(Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Gear(ArtOf(r), TypeOf(r.Kind), 32).At(-8), words), Ui.Text(prices.Say(r.Cost + r.SpentDivine), 16, Ui.Dim, true)).At(0, 8, 0, 8), () => { CloseFinish(); CraftFrom(r); }, Ui.Panel, Ui.Hover, Ui.Picked, 14, 58, 14);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                list.Children.Add(b.At(0, 0, 6, 6));
            }
            ScrollViewer all = Ui.Scroll(list); all.MaxHeight = 420;
            ShowCard(Ui.Col(Ui.Split(Ui.Text("Go on with a rolled item", 24, null, true), Ui.Icon(Ui.Cross, "Close", CloseFinish)), Ui.Hint("Its cost and its orbs come along.").At(0, 2, 0, 14), all), 580);
        }
    }
}
