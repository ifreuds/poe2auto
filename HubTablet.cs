// The quick setup for tablets: tick suffixes, type what a magic tablet with each one costs, and the app fills
// the good modifiers and the sorting filters. The lists themselves are made in TabletConfig.Submit.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        Button StartButton()
        {
            return Ui.Second("Quick setup with prices", () =>
            {
                CommitName();
                if (view == "sort" && tab.Filters.Count > 0 && !lowOpen && tab.Filters[picked].Type != "Any") goalType = tab.Filters[picked].Type;
                Go("craft", "goals");
                StartOf(goalType);
                picking = "start";
                Render();
            });
        }

        // The first time it begins with the suffixes that are good already.
        TabletStart StartOf(string type)
        {
            TabletStart s = tab.Starts.FirstOrDefault(x => x.Type == type);
            if (s != null) return s;
            TabletGoal g = tab.Goal(type);
            s = new TabletStart { Type = type, Coin = tab.PriceIn };
            if (g != null) s.Mods.AddRange(g.Good.Where(w => !IsPrefix(w)).Select(w => new StartMod { Mod = w.Mod, Min = w.Min }));
            tab.Starts.Add(s);
            return s;
        }

        FrameworkElement QuickPage()
        {
            if (picking == "startleague") return PickPage(Ui.Scroll(LeaguePanel(() => { picking = "start"; Changed(); })));
            TabletStart s = StartOf(goalType);
            if (app.Leagues.Count == 0) FetchMarket(false);
            var types = new List<object>();
            foreach (string t in TabletMods.Types) { types.Add(t); types.Add(t); }
            var sum = Ui.Hint("");
            Action count = () =>
            {
                int pairs = s.Pairs(tabMods).Count, open = s.Mods.Count(m => m.Price <= 0);
                sum.Text = s.Mods.Count == 0 ? "Tick at least one suffix."
                    : "Makes " + s.Mods.Count + (s.Mods.Count == 1 ? " filter" : " filters") + (pairs > 0 ? " and " + pairs + (pairs == 1 ? " pair" : " pairs") + ". Pair prices are only a guess: both prices added up." : ".")
                    + (open > 0 ? " " + open + " without a price." : "");
            };
            count();

            var rows = new StackPanel();
            string head = "";
            foreach (TabletMod x in tabMods.For(s.Type).Where(m => !m.IsPrefix).OrderBy(m => m.Types.Contains("Any")))
            {
                TabletMod m = x;
                string group = m.Types.Contains("Any") ? "On every tablet" : "Only on " + s.Type + " tablets";
                if (group != head) rows.Children.Add(Ui.Hint(head = group).At(14, rows.Children.Count > 0 ? 16 : 0, 0, 6));
                rows.Children.Add(QuickRow(s, m, count).At(0, 0, 0, 2));
            }
            Button fill = Ui.Primary("Fill in my lists", () => SubmitStart(s));
            fill.IsEnabled = s.Mods.Count > 0; fill.Opacity = fill.IsEnabled ? 1 : 0.45;
            var top = Ui.Col(
                Ui.Split(Ui.Text("Quick setup", 24, null, true), Ui.Row(Ui.Ghost("Back", () => { picking = null; Render(); }).At(0, 0, 8), fill)),
                Ui.Hint("Tick the suffixes that are worth something. Then type what a magic tablet with it costs today.").At(0, 2, 0, 14),
                Ui.Seg(s.Type, v => { goalType = v; scrolled.Remove("start"); Render(); }, types.ToArray()),
                Ui.Wrap(Ui.Row(Ui.Text("Prices in", 16, Ui.Dim).At(2, 9, 12), Ui.Seg(s.Coin, v => { s.Coin = tab.PriceIn = v; Changed(); }, TabletConfig.Chaos, "Chaos", TabletConfig.Exalted, "Exalted", TabletConfig.Divine, "Divine")).At(0, 0, 14),
                    Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { picking = "startleague"; Render(); })).At(0, 12, 0, 12));
            var page = new DockPanel();
            DockPanel.SetDock(top, Dock.Top); page.Children.Add(top);
            FrameworkElement foot = Ui.Col(sum, Ui.Hint("Good prefixes are few: add them by hand afterwards.")).At(0, 12);
            DockPanel.SetDock(foot, Dock.Bottom); page.Children.Add(foot);
            page.Children.Add(Keep("start", rows.At(0, 0, 10)));
            return PickPage(page);
        }

        // An open row is one click. A ticked one also has the lowest roll, the price and the search for it.
        FrameworkElement QuickRow(TabletStart s, TabletMod m, Action count)
        {
            StartMod now = s.Mods.FirstOrDefault(x => x.Mod == m.Text);
            Action toggle = () => { if (now != null) s.Mods.Remove(now); else s.Mods.Add(new StartMod { Mod = m.Text }); Changed(); };
            var text = Ui.Text(m.Text); text.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement tick = now != null ? Ui.Line(Ui.Check, 20, Ui.Ember) : new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), BorderBrush = Ui.Quiet, HorizontalAlignment = HorizontalAlignment.Left };
            Button name = Ui.ListRow(Ui.Columns(new double[] { 34, 0 }, tick, text.At(0, 6, 0, 6)), false, toggle, 46);
            System.Windows.Automation.AutomationProperties.SetName(name, m.Text + (now != null ? ", ticked" : ""));
            if (now == null) return name;

            UIElement roll = null;
            if (m.HasRange)
            {
                Func<int, string> say = v => v > 0 ? v + " or more" : "Any roll";
                var t = Ui.Text(say(now.Min), 14, now.Min > 0 ? Ui.Ink : Ui.Dim);
                roll = Ui.Columns(new double[] { 0, 10, 80 }, new Bar("Lowest roll", m.Lowest, m.Highest, 1, now.Min, v => { now.Min = v <= m.Lowest ? 0 : v; t.Text = say(now.Min); t.Foreground = now.Min > 0 ? Ui.Ink : Ui.Dim; }), null, t);
                ((FrameworkElement)roll).VerticalAlignment = VerticalAlignment.Center;
            }
            var age = Ui.Hint("");
            Action see = () =>
            {
                DateTime d;
                bool there = now.Price > 0 && DateTime.TryParseExact(now.PriceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
                d = there ? DateTime.ParseExact(now.PriceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture) : DateTime.Now;
                bool old = there && ((DateTime.Now.Date - d).TotalDays > 7 || now.League != tab.League);
                age.Text = there ? (old ? "Old, " : "") + d.ToString("d MMM", CultureInfo.InvariantCulture) : "No price";
                age.Foreground = old ? Ui.Amber : Ui.Dim;
            };
            see();
            TextBox price = Ui.Input(now.Price > 0 ? Num(now.Price) : "", v =>
            {
                double n;
                if (!double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n)) n = 0;
                now.Price = n; now.PriceDate = n > 0 ? DateTime.Now.ToString("yyyy-MM-dd") : ""; now.League = n > 0 ? tab.League : "";
                see(); count();
            }, fill: Ui.Bg);
            System.Windows.Automation.AutomationProperties.SetName(price, "Price of a magic tablet with " + m.Text);
            age.VerticalAlignment = VerticalAlignment.Center;
            Button look = Ui.Ghost("Look up", () => CheckPrice(new TabletFilter { Type = s.Type, Wanted = { new WantedMod { Mod = now.Mod, Min = now.Min } } }, true));
            look.ToolTip = "Opens the trade site: magic " + s.Type + " tablets with this suffix";
            var g = Ui.Columns(new double[] { 0, 10, 210, 14, 80, 10, 72, 100 }, name, null, roll, null, price, null, age, look);
            return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(14), Child = g, Padding = new Thickness(0, 3, 6, 3) };
        }

        void SubmitStart(TabletStart s)
        {
            string goals = ser.Serialize(tab.Goals), filters = ser.Serialize(tab.Filters);
            tab.Submit(s, tabMods);
            TabletFilter first = tab.Filters.Where(f => f.Type == s.Type).OrderByDescending(f => tab.InChaos(f)).FirstOrDefault();
            picked = first == null ? 0 : tab.Filters.IndexOf(first);
            picking = null; lowOpen = false; scrolled.Remove("filters"); scrolled.Remove("filter");
            Save();
            Go("craft", "sort");
            Toast("Your good modifiers and filters for " + s.Type + " are filled in.", "Undo", () =>
            {
                tab.Goals = ser.Deserialize<List<TabletGoal>>(goals); tab.Filters = ser.Deserialize<List<TabletFilter>>(filters);
                picked = 0; picking = null; Changed();
            });
        }
    }
}
