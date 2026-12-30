// Parts of the hub that several crafters share: the modifier picker (prefixes left, suffixes right),
// a list whose rows can be dragged, and the league.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AutoCraft
{
    public class ModChoice
    {
        public string Id = "", Text = "", Small = "", Group = "", Tip = "", Off = "", Mark = ""; // Off = why it can't be used: the row is muted. Mark = something good to know
        // // Small = second line, Group = heading above
        public bool Prefix;
        public Func<FrameworkElement> Look, Right, More; // a picture on the left, something at the right end, and what opens below with the arrow
    }

    public partial class Hub : Window
    {
        // ---------- the modifier picker ----------

        // head: what stands left of the search, for example a title. taken: a short text when the modifier is
        // already used elsewhere, or "". A click calls toggle. The choices are shown in their order, by group.
        FrameworkElement ModPicker(UIElement head, List<ModChoice> all, Func<string, bool> isOn, Func<string, string> taken, Action<string> toggle, Action done)
        {
            var sides = new[] { new StackPanel(), new StackPanel() };
            var counts = new[] { Ui.Hint(""), Ui.Hint("") };
            Action fill = null;
            fill = () =>
            {
                for (int i = 0; i < 2; i++)
                {
                    bool prefix = i == 0;
                    StackPanel p = sides[i];
                    p.Children.Clear();
                    int n = all.Count(c => c.Prefix == prefix && isOn(c.Id));
                    counts[i].Text = n > 0 ? n + " picked" : "";
                    string[] words = find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (IGrouping<string, ModChoice> g in all.Where(c => c.Prefix == prefix && words.All(w => (c.Text + " " + c.Small + " " + c.Tip + " " + c.Group).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).GroupBy(c => c.Group))
                    {
                        if (g.Key.Length > 0) p.Children.Add(Ui.Hint(g.Key).At(14, p.Children.Count > 0 ? 16 : 0, 0, 6));
                        foreach (ModChoice x in g)
                        {
                            ModChoice c = x;
                            bool on = isOn(c.Id);
                            string used = taken(c.Id);
                            bool rich = c.Look != null;
                            var words2 = Ui.Col(Ui.Text(c.Text, 16, c.Off.Length > 0 ? Ui.Quiet : Ui.Ink), c.Off.Length > 0 ? Ui.Text(c.Off, 14, Ui.Amber) : null, c.Mark.Length > 0 ? Ui.Text(c.Mark, 14, Ui.Ember) : null, c.Off.Length > 0 ? null : used.Length > 0 ? Ui.Text(used, 14, Ui.Amber) : c.Small.Length > 0 ? Ui.Hint(c.Small) : null);
                            words2.VerticalAlignment = VerticalAlignment.Center;
                            FrameworkElement look = rich ? c.Look() : null;
                            if (look != null && c.Off.Length > 0) look.Opacity = 0.4;
                            FrameworkElement tick = on ? Ui.Line(Ui.Check, 20, Ui.Ember).At(8) : null;
                            Button b = Ui.ListRow(rich ? Ui.Columns(new double[] { 44, 0, 78, 28 }, look, words2.At(0, 6, 0, 6), c.Off.Length > 0 || c.Right == null ? null : c.Right(), tick) : Ui.Columns(new double[] { 0, 28 }, words2.At(0, 6, 0, 6), tick), on, () => { if (c.Off.Length > 0 && !isOn(c.Id)) return; toggle(c.Id); Save(); fill(); }, 46);
                            if (c.Tip.Length > 0) b.ToolTip = c.Tip;
                            System.Windows.Automation.AutomationProperties.SetName(b, c.Text + (on ? ", picked" : ""));
                            if (c.More == null) { p.Children.Add(b.At(0, 0, 0, 2)); continue; }
                            bool open = modsOpen.Contains(c.Id);
                            p.Children.Add(Ui.Split(b, Ui.Icon(open ? "M6,14.5 L12,8.5 L18,14.5" : "M6,9.5 L12,15.5 L18,9.5", (open ? "Hide" : "Show") + " the tiers of " + c.Text, () => { if (!modsOpen.Remove(c.Id)) modsOpen.Add(c.Id); fill(); })).At(0, 0, 0, 2));
                            if (open) p.Children.Add(c.More().At(56, 0, 52, 10));
                        }
                    }
                    if (p.Children.Count == 0) p.Children.Add(Ui.Text(find.Trim().Length > 0 ? "Nothing found" : "None", 16, Ui.Dim).At(14, 6));
                }
            };
            fill();
            TextBox box = Ui.Input(find, s => { find = s; fill(); });
            System.Windows.Automation.AutomationProperties.SetName(box, "Search modifiers");
            box.Loaded += delegate { box.Focus(); };
            var search = new Grid();
            search.Children.Add(box);
            var hint = Ui.Text("Search", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            search.Children.Add(hint);
            var line = new DockPanel();
            Button ok = Ui.Primary("Done", done).At(16);
            DockPanel.SetDock(ok, Dock.Right); DockPanel.SetDock(head, Dock.Left);
            line.Children.Add(ok); line.Children.Add(head); line.Children.Add(search.At(20));
            Func<int, string, FrameworkElement> title = (i, name) => Ui.Row(Ui.Text(name, 18, SideColor(i == 0), true), counts[i].At(12)).At(14);
            return Page(Ui.Col(line, Halves(title(0, "Prefix"), title(1, "Suffix")).At(0, 18, 10, 10)), Ui.Scroll(Halves(sides[0], sides[1]).At(0, 0, 10)));
        }

        // Prefixes left, suffixes right.
        static Grid Halves(UIElement prefix, UIElement suffix) { return Ui.Columns(new double[] { 0, 20, 0 }, prefix, null, suffix); }

        // ---------- a list with rows that can be dragged ----------

        static T Above<T>(object at) where T : DependencyObject
        {
            var d = at as DependencyObject;
            while (d != null && !(d is T)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        // rows are buttons somewhere inside list, in order. A click still works as before.
        static FrameworkElement Draggable(StackPanel list, List<Button> rows, Action<int, int> drop)
        {
            var line = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Ember, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden, IsHitTestVisible = false };
            var g = new Grid { Background = Ui.None };
            g.Children.Add(list); g.Children.Add(line);
            int from = -1, to = -1;
            bool dragging = false;
            Point down = new Point();
            Func<int, double> top = i => rows[i].TranslatePoint(new Point(0, 0), g).Y;
            Action end = () =>
            {
                if (from >= 0 && from < rows.Count) rows[from].Opacity = 1;
                line.Visibility = Visibility.Hidden;
                g.Cursor = null;
                dragging = false; from = -1;
            };
            g.PreviewMouseLeftButtonDown += (s, e) =>
            {
                from = rows.IndexOf(Above<Button>(e.OriginalSource));
                down = e.GetPosition(g);
            };
            g.PreviewMouseMove += (s, e) =>
            {
                if (from < 0) return;
                if (e.LeftButton != MouseButtonState.Pressed) { end(); return; }
                double y = e.GetPosition(g).Y;
                if (!dragging)
                {
                    if (Math.Abs(y - down.Y) < 7) return;
                    dragging = true;
                    g.CaptureMouse(); // the row loses the mouse, so this is no click any more
                    rows[from].Opacity = 0.45;
                    g.Cursor = Cursors.SizeNS;
                }
                int slot = 0;
                while (slot < rows.Count && y > top(slot) + rows[slot].ActualHeight / 2) slot++;
                to = slot > from ? slot - 1 : slot;
                line.Margin = new Thickness(8, Math.Max(0, slot < rows.Count ? top(slot) - 3 : top(slot - 1) + rows[slot - 1].ActualHeight - 1), 8, 0);
                line.Visibility = to != from ? Visibility.Visible : Visibility.Hidden;
                rows[Math.Min(slot, rows.Count - 1)].BringIntoView();
                e.Handled = true;
            };
            g.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) { from = -1; return; }
                int a = from, b = to;
                end();
                g.ReleaseMouseCapture();
                e.Handled = true;
                if (a != b) drop(a, b);
            };
            g.LostMouseCapture += (s, e) => { if (dragging && e.OriginalSource == g) end(); };
            return g;
        }

        // ---------- the league ----------

        List<Market.Rates> market;               // of the last hour, the league with the most trades first
        bool fetching;
        string marketProblem = "";
        DateTime fetched = DateTime.MinValue, marketTime = DateTime.MinValue; // last try, last success

        // At most once per hour, because the feed has one file per hour.
        void FetchMarket(bool again)
        {
            if (demo || fetching || !again && (DateTime.Now - fetched).TotalMinutes < 60) return;
            fetching = true;
            var t = new Thread(() =>
            {
                List<Market.Rates> got = null;
                string problem = "";
                for (int back = 1; back <= 3 && got == null; back++)
                    try
                    {
                        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                        using (var web = new WebClient { Encoding = Encoding.UTF8 })
                        {
                            web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                            List<Market.Rates> x = Market.Read(web.DownloadString(Market.Url(Market.Hour(DateTime.UtcNow, back))));
                            if (x.Count > 0) got = x;
                        }
                    }
                    catch (Exception ex) { problem = ex.Message; }
                OnUi(delegate
                {
                    fetching = false;
                    fetched = DateTime.Now; // also after a failure, so that a page does not try again and again
                    marketProblem = got != null ? "" : "Could not load the list. " + problem;
                    if (got != null) { marketTime = fetched; MarketHere(got); }
                    // a page that is being typed in must not be built again
                    if (!running && !(Keyboard.FocusedElement is TextBox)) Render();
                });
            }) { IsBackground = true };
            t.Start();
        }

        void MarketHere(List<Market.Rates> got)
        {
            market = got;
            app.Leagues = got.Select(r => r.League).ToList();
            if (!app.Leagues.Contains("Standard")) app.Leagues.Add("Standard"); // too few trades some hours
            if (app.League.Length == 0) app.League = app.Leagues[0];
            UseRates();
            TakePrices(true);
            Save();
        }

        FrameworkElement LeaguePanel(Action done)
        {
            FetchMarket(false);
            var rows = new StackPanel();
            TextBox own = null;
            Action fill = null;
            fill = () =>
            {
                rows.Children.Clear();
                foreach (string n in app.Leagues.Count > 0 ? app.Leagues : new List<string> { "Standard", "Hardcore" })
                {
                    string league = n;
                    bool on = app.League == league;
                    rows.Children.Add(Ui.ListRow(Ui.Columns(new double[] { 0, 28 }, Ui.Text(league), on ? Ui.Line(Ui.Check, 20, Ui.Ember).At(8) : null), on, () => { app.League = league; Save(); own.Text = ""; fill(); }, 48).At(0, 0, 0, 2));
                }
            };
            own = Ui.Input(app.Leagues.Contains(app.League) || app.Leagues.Count == 0 && (app.League == "Standard" || app.League == "Hardcore") ? "" : app.League, s => { if (s.Trim().Length == 0) return; app.League = s.Trim(); fill(); });
            own.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(own, "Private league");
            own.MaxWidth = 420; own.HorizontalAlignment = HorizontalAlignment.Stretch;
            fill();
            rows.MaxWidth = 420; rows.HorizontalAlignment = HorizontalAlignment.Left; rows.MinWidth = 420;
            var title = Ui.Text("League", 24, null, true);
            return Ui.Col(done == null ? (UIElement)title : Ui.Split(title, Ui.Primary("Done", done)),
                Ui.Hint("Used for prices in every crafter.").At(0, 6, 0, 18), rows,
                Ui.Row(Ui.Ghost(fetching ? "Loading the list" : "Refresh the list", () => { FetchMarket(true); Render(); }), marketProblem.Length > 0 ? Ui.Limit(Ui.Text(marketProblem, 14, Ui.Amber), 420).At(8) : null).At(0, 4, 0, 22),
                Ui.Text("Private league"), Ui.Hint("Type its name exactly as on the trade site.").At(0, 0, 0, 8), Wide(own, 420));
        }

        static FrameworkElement Wide(FrameworkElement e, double width) { e.Width = width; e.HorizontalAlignment = HorizontalAlignment.Left; return e; }
    }
}
