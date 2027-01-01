// Past tablet runs: when, how many, what came out, and what selling the tablets as they were would have brought.
// Each run keeps the prices it was last seen with, so later prices don't change an old result.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub
    {
        List<TabletPast> pastRuns = new List<TabletPast>(); // the newest last, tablet-runs.json
        string pastAt = "", pastType = "";                  // the open one, and the tablet type that is shown. "" = the newest, every type

        // Writes down the last run of a list, with the prices of now. The same run again replaces its entry.
        bool KeepPast(TabletList l)
        {
            if (l == null || l.Last == null || l.Last.Crafted == 0 || l.Last.Found.Count == 0) return false;
            int at = tab.Lists.IndexOf(l), was = tab.ListAt;
            if (at < 0) return false;
            tab.ListAt = at;
            try
            {
                TabletPlan plan = MakePlan(tab);
                TabletTotal t = plan.Total(l.Last);
                var p = new TabletPast
                {
                    When = l.Last.Born, Time = l.Last.Time, Name = l.Name, Type = l.Type, League = app.League, Count = l.Last.Crafted, Rows = l.Last.Rows, Coin = CoinOf(l),
                    Start = t.Start, Now = t.Now, Orbs = l.Last.Orbs, Open = t.Open, Normal = t.Normal, Magic = t.Magic, Rare = t.Rare
                };
                foreach (Came x in CameOut(plan))
                    p.Groups.Add(new TabletPastGroup { Good = x.Kind.Good, Magic = x.Kind.Magic, Mods = x.Kind.Good ? x.Kind.Mods : new List<WantedMod>(), Made = x.All.Count(s => s.Made), Slots = x.All.Select(s => s.Slot).ToList(), Chaos = x.Kind.Sure, Priced = x.Kind.Own != null });
                TabletPast old = pastRuns.FirstOrDefault(x => x.When == p.When && x.Type == p.Type);
                if (old != null) { p.League = old.League; pastRuns[pastRuns.IndexOf(old)] = p; }
                else { pastRuns.Add(p); pastRuns = pastRuns.OrderBy(x => x.When, StringComparer.Ordinal).ToList(); }
                if (pastRuns.Count > 300) pastRuns.RemoveRange(0, pastRuns.Count - 300);
                return true;
            }
            finally { tab.ListAt = was; }
        }

        void SavePast()
        {
            if (!demo) try { Write("tablet-runs.json", pastRuns); } catch (Exception ex) { Toast("Could not save the past runs: " + ex.Message, null, null); }
        }

        // type: shown first, "" = every type
        void OpenPast(string type)
        {
            CommitName();
            if (tab.Lists.ToList().Count(l => KeepPast(l)) > 0) SavePast();
            pastAt = ""; pastType = pastRuns.Any(p => p.Type == type) ? type : "";
            Save();
            Go("craft", "past");
        }

        string CashOf(TabletPast p, double chaos) { return Amount(In(p.Coin, chaos)) + " " + CoinWord(p.Coin); }
        string Gain(TabletPast p) { return !p.Known ? "?" : (p.More < 0 ? "\u2212 " : "+ ") + CashOf(p, Math.Abs(p.More)); }
        static Brush GainInk(TabletPast p) { return !p.Known ? Ui.Dim : p.More < 0 ? Ui.Amber : GoodInk; }

        FrameworkElement PastPage()
        {
            if (pastRuns.Count == 0)
                return Ui.Col(Ui.Text("No runs yet", 28, null, true).Center(), Ui.Text("Every crafting run is listed here: what came out, and what selling the tablets as they were would have brought.", 16, Ui.Dim).Center().At(0, 8, 0, 0)).At(28, 120, 24, 24);

            List<TabletPast> shown = Enumerable.Reverse(pastRuns).Where(p => pastType.Length == 0 || p.Type == pastType).ToList();
            TabletPast now = shown.FirstOrDefault(p => p.When + p.Type == pastAt) ?? shown[0];

            // all of them together
            string coin = now.Coin;
            List<TabletPast> known = shown.Where(p => p.Known).ToList();
            Func<string, double, string> sum = (sign, v) => sign + Amount(In(coin, v)) + " " + CoinWord(coin);
            Func<string, string, Brush, FrameworkElement> number = (name, value, ink) => Ui.Col(Ui.Text(name, 13, Ui.Dim), Ui.Text(value, 20, ink, true));
            double more = known.Sum(p => p.More);
            var total = Ui.Columns(new double[] { 0, 0, 0, 0 }, number(Many(shown.Count, "run"), Many(shown.Sum(p => p.Count), "tablet"), null), number("Sold as they were", sum("", known.Sum(p => p.Start)), null),
                number("Crafted, orbs paid", sum("", known.Sum(p => p.Now - p.Orbs)), null), number("Difference", sum(more < 0 ? "\u2212 " : "+ ", Math.Abs(more)), more < 0 ? Ui.Amber : GoodInk));

            var rows = Ui.Col();
            foreach (TabletPast x in shown)
            {
                TabletPast p = x;
                TextBlock gain = Right(Ui.Text(Gain(p), 15, GainInk(p), true)); gain.TextWrapping = TextWrapping.NoWrap;
                var words = Ui.Col(Cut(Ui.Text(p.Name, 16, null, true)), Ui.Hint(DayOf(p) + ", " + Many(p.Count, "tablet"))); words.VerticalAlignment = VerticalAlignment.Center;
                Button row = Ui.ListRow(Ui.Columns(new double[] { 46, 0, 128 }, Icons.Get(TabletIcon(p.Type), 36).At(-8), words, gain), p == now, () => { pastAt = p.When + p.Type; Render(); }, 60);
                AutomationProperties.SetName(row, "Run of " + p.Name + ", " + DayOf(p));
                rows.Children.Add(row.At(0, 0, 0, 4));
            }
            List<string> types = pastRuns.Select(p => p.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
            FrameworkElement pick = types.Count < 2 ? null : Ui.Seg(pastType, v => { pastType = v; pastAt = ""; Render(); }, new object[] { "", "All" }.Concat(types.SelectMany(t => new object[] { t, t })).ToArray());
            var left = Ui.Box(Page(pick == null ? new Border() : pick.At(0, 0, 0, 12), Keep("past", rows.At(0, 0, 6))), 14);
            return Page(Ui.Box(total, 18).At(28, 4, 24, 14), Ui.Columns(new double[] { 400, 16, 0 }, left, null, Keep("pastrun", PastRun(now))).At(28, 0, 24, 24));
        }

        static string DayOf(TabletPast p)
        {
            DateTime t = p.Day, n = DateTime.Now;
            return (n.Date == t.Date ? "Today" : n.Date.AddDays(-1) == t.Date ? "Yesterday" : t.ToString(t.Year == n.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture)) + ", " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        // One run: the result in a sentence, the bars, the tab as it was, and what came out.
        FrameworkElement PastRun(TabletPast p)
        {
            bool last = tab.Lists.Any(l => l.Type == p.Type && l.Last != null && l.Last.Born == p.When);
            string title = !p.Known ? "Worth " + (p.Open > 0 ? "at least " : "") + CashOf(p, p.Now - p.Orbs) : CashOf(p, Math.Abs(p.More)) + (p.More < 0 ? " less" : " better") + " than selling them as they were";
            Button bin = Ui.Icon(Ui.Bin, "Delete this run", () =>
            {
                int at = pastRuns.IndexOf(p);
                pastRuns.Remove(p); pastAt = ""; if (!pastRuns.Any(x => x.Type == pastType)) pastType = "";
                SavePast(); Render();
                Toast("Run deleted: " + p.Name + ", " + DayOf(p), "Undo", () => { pastRuns.Insert(Math.Min(at, pastRuns.Count), p); SavePast(); Render(); });
            });
            string were = string.Join(", ", new[] { new { N = p.Normal, S = "normal" }, new { N = p.Magic, S = "magic" }, new { N = p.Rare, S = "rare" } }.Where(x => x.N > 0).Select(x => x.N + " " + x.S).ToArray());
            var head = Ui.Columns(new double[] { 0, 44 }, Ui.Col(Ui.Text(title, 24, p.Known && p.More < 0 ? Ui.Amber : null, true),
                Ui.Text(Many(p.Count, p.Type + " tablet") + (p.Time.Length > 0 ? " in " + p.Time : "") + ". " + DayOf(p) + (p.League.Length > 0 ? ", " + p.League : "") + ".", 15, Ui.Dim).At(0, 3),
                p.Open > 0 ? Ui.Text(Many(p.Open, "good tablet") + " had no price of " + (p.Open == 1 ? "its" : "their") + " own, so the real value is higher.", 14, Ui.Amber).At(0, 3) : null), last ? null : bin.Top());

            double most = Math.Max(1, Math.Max(p.Start, Math.Max(p.Now, p.Orbs)));
            var bars = Ui.Col();
            Action<string, string, double, Brush> bar = (name, hint, v, color) => bars.Children.Add(Ui.Col(Ui.Split(Ui.Row(Ui.Text(name, 15), Ui.Hint(hint).At(8, 1)), Right(Ui.Text(CashOf(p, v), 16, null, true))),
                new Border { Height = 12, CornerRadius = new CornerRadius(6), Background = Ui.Raised, Child = Ui.Columns(new double[] { 0, 0 }, new Border { Background = color, CornerRadius = new CornerRadius(6) }, null) }.At(0, 6, 0, 16)));
            Action<double> width = share => { var g = (Grid)((Border)((StackPanel)bars.Children[bars.Children.Count - 1]).Children[1]).Child; g.ColumnDefinitions[0].Width = new GridLength(Math.Max(0.02, share), GridUnitType.Star); g.ColumnDefinitions[1].Width = new GridLength(Math.Max(0, 1 - share), GridUnitType.Star); };
            if (p.Known) { bar("Sold as they were", were, p.Start, Ui.Quiet); width(p.Start / most); }
            bar("Crafted", p.Open > 0 ? "at least" : "", p.Now, Ui.Fill); width(p.Now / most);
            bar("Orbs used", "", p.Orbs, Ui.Amber); width(p.Orbs / most);
            bars.Children.Add(Ui.Hint(last ? "Your last run. It follows your prices until the next run." : "With your prices of that day."));
            if (last) bars.Children.Add(AtLeft(Link("Change the prices", () => { int at = tab.Lists.FindIndex(l => l.Type == p.Type && l.Last != null && l.Last.Born == p.When); OpenList(at); Go("craft", "found"); })).At(-12, 2));

            var color2 = new Dictionary<int, Brush>();
            for (int i = 0; i < p.Groups.Count; i++) foreach (int s in p.Groups[i].Slots) color2[s] = ColorIn(p, i);
            var cells = new Dictionary<int, Border>();
            Brush of;
            FrameworkElement picture = Slots(p.Rows > 0 ? p.Rows : 24, 250, slot => color2.TryGetValue(slot, out of) ? of : Ui.Bg, cells, new Dictionary<int, TabletSeen>());

            var got = Ui.Col(Ui.Text("What you got", 18, null, true).At(0, 0, 0, 6));
            for (int i = 0; i < p.Groups.Count; i++)
            {
                TabletPastGroup g = p.Groups[i];
                if (g.Made == 0) continue;
                var line = new Border { Background = Ui.None, Padding = new Thickness(0, 5, 0, 5), Child = Ui.Columns(new double[] { 16, 44, 0, 150 }, new Border { Width = 5, CornerRadius = new CornerRadius(3), Background = ColorIn(p, i), HorizontalAlignment = HorizontalAlignment.Left },
                    Ui.Text(g.Made + " ×", 15, null, true).Middle(), g.Magic ? Ui.Row(Rarity(true).At(0, 0, 6), Chips(g.Mods)) : Chips(g.Mods), Right(Ui.Col(Right(Ui.Text(g.Chaos <= 0 ? "no price" : (g.Priced || !g.Good ? "" : "at least ") + CashOf(p, g.Made * g.Chaos), 15, g.Chaos > 0 ? null : Ui.Dim, true)),
                        g.Made > 1 && g.Chaos > 0 ? Right(Ui.Text(CashOf(p, g.Chaos) + " each", 13, Ui.Dim)) : null)).Middle()) };
                line.MouseEnter += (o, e) => { foreach (KeyValuePair<int, Border> c in cells) c.Value.Opacity = g.Slots.Contains(c.Key) ? 1 : 0.22; };
                line.MouseLeave += (o, e) => { foreach (Border c in cells.Values) c.Opacity = 1; };
                got.Children.Add(line);
            }
            return Ui.Col(Ui.Box(Ui.Col(head.At(0, 0, 0, 18), Ui.Columns(new double[] { 0, 26, 250 }, bars, null, picture)), 22), Ui.Box(got, 22).At(0, 14, 0, 0)).At(0, 0, 8);
        }

        static Brush ColorIn(TabletPast p, int i) { return p.Groups[i].Good ? GroupColors[i % GroupColors.Length] : NothingColor; }

        // Where the tablets and the currency lie, on the page where the run starts.
        FrameworkElement StashBar()
        {
            Func<FrameworkElement, string, string, bool, Action, FrameworkElement> one = (icon, name, what, ok, set) =>
            {
                var words = Ui.Col(Ui.Text(name, 15, null, true), Ui.Text(ok ? what : "Not set yet", 13, ok ? Ui.Dim : Ui.Amber)); words.VerticalAlignment = VerticalAlignment.Center;
                Button b = Ui.Raw(Ui.Columns(new double[] { 44, 0, 62 }, icon, words, Right(Ui.Text(ok ? "Change" : "Set it", 14, Ui.Ember)).Middle()), set, Ui.Raised, Ui.Hover, Ui.Picked, 12, 56, 12);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetName(b, (ok ? "Change: " : "Set: ") + name);
                return b;
            };
            string size = tab.GridSize == 24 ? "Quad tab" : "Normal tab";
            return Ui.Columns(new double[] { 0, 10, 0 }, one(Icons.Get(TabletIcon(tab.List.Type), 34).At(-8), "Tablet tab", size + ", position saved", Spots().First(s => s.Id == "source").Ok, () => { Save(); setupAt = "source"; Go("craft", "setup"); }), null,
                one(Icons.Get("Exalted Orb", 30).At(-8), "Currency tab", "Same for all crafting", app.Currency.Tab.Set, () => { Save(); settingsAt = "currency"; slotAt = null; Go("settings"); }));
        }
    }
}
