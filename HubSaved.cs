// Tablets: all saved prices of a list in plain words, and how the app picks the orb.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub
    {
        // ---------- saved prices ----------

        FrameworkElement SavedPage()
        {
            TabletList l = tab.List;
            TabletPlan plan0 = MakePlan(tab);
            List<TabletPrice> own = l.Prices.OrderByDescending(p => tab.InChaos(p)).ToList(), pool = tab.PricesOf(l, tabMods).Except(l.Prices).OrderByDescending(p => tab.InChaos(p)).ToList();
            double normal = tab.InChaos(l.Normal);
            List<TabletPrice> low = own.Where(p => normal > 0 && tab.InChaos(p) <= normal).ToList(), good = own.Except(low).ToList();
            var verdict = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            Action ended = () => { Save(); verdict.Content = Verdict(MakePlan(tab)); };
            verdict.Content = Verdict(plan0);

            var links = Ui.Row(Ui.Add("Add a combination", StartMix), Link("Share", () => ShareBook(l)), LeagueLink());
            var head = Ui.Split(Ui.Col(Ui.Text("Saved prices", 22, null, true), Ui.Hint("What you typed in for " + l.Type + " tablets. The app sorts your tab by them.")), links.Top());

            var rows = Ui.Col();
            var used = new HashSet<TabletPrice>(plan0.Prices);
            Action<string, string, Brush, List<TabletPrice>> part = (title, hint, ink, all) =>
            {
                if (all.Count == 0) return;
                rows.Children.Add(Ui.Row(Ui.Text(title, 16, ink, true), Ui.Hint(hint).At(10, 1)).At(2, rows.Children.Count == 0 ? 0 : 16, 0, 8));
                var lines = new StackPanel();
                FillRows(lines, "planprices", 56, all.Select(p => (Func<UIElement>)(() => all == pool ? SharedLine(p) : SavedLine(p, used.Contains(p), ended))).ToList());
                rows.Children.Add(lines);
            };
            if (own.Count + pool.Count == 0)
                rows.Children.Add(Ui.Col(Ui.Text("No prices yet", 20, null, true).Center(), Ui.Text("They come from step 3, after a run. You can also add a combination you know by hand.", 15, Ui.Dim).Center().At(0, 6)).At(0, 60));
            part(normal > 0 ? "Worth crafting for" : "Your prices", normal > 0 ? "more than a normal tablet" : "", GoodInk, good);
            part("Shared by every list", "set once for all tablet types", TopInk, pool);
            part("Not worth it", "a normal tablet sells for the same or more (" + SayPrice(l.Normal) + ")", Ui.Amber, low);

            var g = new DockPanel();
            FrameworkElement foot = Ui.Col(BaseStrip(ended), verdict);
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head.At(0, 0, 0, 14)); g.Children.Add(foot); g.Children.Add(Keep("planprices", rows.At(0, 0, 6)));
            return Ui.Box(g, 22).At(28, 4, 24, 24);
        }

        // One price: what is on the tablet, when it was typed in, and the field.
        FrameworkElement SavedLine(TabletPrice p, bool used, Action ended)
        {
            TabletList l = tab.List;
            bool unused = p.Mods.Any(m => l.LevelOf(m.Mod) == 0) && !used;
            var what = Ui.Col(p.Magic ? (UIElement)Ui.Columns(new double[] { 62, 0 }, Rarity(true).Middle(), Chips(p.Mods)) : Chips(p.Mods), unused ? Ui.Text("Not used: one of these is not marked as good", 13, Ui.Dim).At(1, 2) : null);
            what.VerticalAlignment = VerticalAlignment.Center;
            var when = Ui.Col(Ui.Text(Seen(p), 13, IsOld(p) ? Ui.Amber : Ui.Dim), IsOld(p) ? StillRight(Brief(p.Mods), new[] { p }).At(-6) : null);
            when.VerticalAlignment = VerticalAlignment.Center;
            Button look = Ui.Raw(Ui.Text("Trade search", 14), () => CheckPrice(p.Mods, p.Magic ? "magic" : "rare"), Ui.Hover, Ui.Picked, Ui.Picked, 9, 34, 11), bin = Ui.Icon(Ui.Bin, "Delete the price of " + Brief(p.Mods), () =>
            {
                int at = l.Prices.IndexOf(p);
                if (at < 0) return;
                l.Prices.RemoveAt(at); Save(); Render();
                Toast("Price deleted: " + Brief(p.Mods), "Undo", () => { l.Prices.Insert(Math.Min(at, l.Prices.Count), p); Save(); Render(); });
            });
            look.VerticalAlignment = bin.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(look, "Trade search, " + Brief(p.Mods));
            return Line(Ui.Columns(new double[] { 0, 150, 118, 126, 40 }, what, when, look, PriceField(new Border(), Brief(p.Mods), p, null, ended), bin));
        }

        FrameworkElement SharedLine(TabletPrice p)
        {
            return Line(Ui.Columns(new double[] { 0, 150, 118, 166 }, Chips(p.Mods).Middle(), Ui.Text(Seen(p), 13, IsOld(p) ? Ui.Amber : Ui.Dim).Middle(), Ui.Raw(Ui.Text("Change", 14), () => { Save(); Go("craft", "shared"); }, Ui.Hover, Ui.Picked, Ui.Picked, 9, 34, 11).Middle(), Right(Ui.Text(SayPrice(p), 16, null, true)).At(0, 0, 14)));
        }

        static Border Line(UIElement what) { return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 2, 4, 2), Margin = new Thickness(0, 0, 0, 6), MinHeight = 50, Child = what }; }

        // Sell or craft, for 100 tablets, in one sentence.
        FrameworkElement Verdict(TabletPlan plan)
        {
            FrameworkElement say;
            if (plan.NormalWorth <= 0) say = Ui.Text("Type the price of a normal tablet, and the app tells you here if crafting pays.", 15, Ui.Dim);
            else
            {
                double more = (plan.CraftWorth - plan.NormalWorth) * 100;
                say = Ui.Col(Ui.Text(more > 0 ? "Crafting pays: about " + Cash(more) + " more for 100 tablets" : "Selling them as they are is better: crafting 100 would lose about " + Cash(-more), 16, more > 0 ? GoodInk : Ui.Amber, true),
                    Ui.Hint("100 sold as they are bring " + Cash(plan.NormalWorth * 100) + ", 100 crafted about " + Cash(plan.CraftWorth * 100) + " after the orbs. A rough estimate from your prices."));
            }
            say.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Split(say, Link("How the app picks the orb", () => { Save(); Go("craft", "orbs"); })).At(2, 10, -12, -8);
        }

        // ---------- how the app picks the orb ----------

        // Part of the check on Windows: how long the tablet pages take with a few hundred prices.
        void ManyPrices()
        {
            List<TabletPrice> own = tab.List.Prices;
            string was = view;
            List<TabletMod> pre = tabMods.For(tab.List.Type).Where(m => m.IsPrefix).ToList(), suf = tabMods.For(tab.List.Type).Where(m => !m.IsPrefix).ToList();
            foreach (int many in new[] { 100, 300, 1000 })
            {
                var dice = new Random(5);
                tab.List.Prices = new List<TabletPrice>();
                for (int i = 0; i < many; i++)
                    tab.List.Put(new TabletPrice { Price = 5 + dice.Next(200), Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League, Mods = pre.OrderBy(m => dice.Next()).Take(2).Concat(suf.OrderBy(m => dice.Next()).Take(2)).OrderBy(m => dice.Next()).Take(2 + dice.Next(3)).Select(m => new WantedMod { Mod = m.Text, Min = m.HasRange ? m.Lowest + (m.Highest - m.Lowest) * dice.Next(4) / 4 : 0 }).ToList() });
                lastPlan = null;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int kept = MakePlan(tab).Prices.Count;
                string say = tab.List.Prices.Count + " tablet prices, " + kept + " count: plan " + clock.ElapsedMilliseconds + " ms";
                if (kept != tab.List.Prices.Count) throw new Exception(say);
                foreach (string page2 in new[] { "prices", "craft", "found", "plan", "orbs", "numbers", "worth" }) { view = page2; clock.Restart(); Render(); UpdateLayout(); say += ", " + page2 + " " + clock.ElapsedMilliseconds; }
                System.IO.File.AppendAllText(System.IO.Path.Combine(ShotDir, "times-tablets.txt"), say + " ms\r\n");
            }
            tab.List.Prices = own; view = was; Render(); UpdateLayout();
        }

        FrameworkElement OrbsPage()
        {
            TabletList l = tab.List;
            TabletPlan plan = MakePlan(tab);
            // one modifier that is enough for the better orbs, then pairs where neither is enough alone
            List<TabletPlan.Row> yes = plan.Rows.Where(r => r.Choice == TabletPlan.Regal && r.Mods.Count > 0).ToList();
            List<WantedMod> single = yes.Where(r => r.Mods.Count == 1).Select(r => r.Mods[0]).GroupBy(w => w.Mod).Select(g => g.OrderBy(w => w.Min).First()).ToList();
            List<TabletPlan.Row> pairs = yes.Where(r => r.Mods.Count > 1 && !r.Mods.Any(w => single.Any(s => s.Mod == w.Mod && s.Min <= w.Min))).ToList();
            bool keeps = l.StopMagic && plan.Rows.Any(r => r.Choice == TabletPlan.Keep);

            Func<string[], string, string, UIElement, FrameworkElement> step = (icons, title, text, more) =>
            {
                var pics = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                foreach (string i in icons) pics.Children.Add(Icons.Get(i, 40).At(-4, 0, 10));
                return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 10), Child = Ui.Columns(new double[] { 112, 0 }, pics, Ui.Col(Ui.Text(title, 17, null, true), Ui.Text(text, 15, Ui.Dim).At(0, 2), more)) };
            };
            var chips = new WrapPanel();
            foreach (WantedMod w in single) chips.Children.Add(ModChip(w).At(0, 2, 6, 2));
            var two = Ui.Col();
            foreach (TabletPlan.Row r in pairs.Take(6)) two.Children.Add(Ui.Row(Ui.Text("both", 14, Ui.Dim).Middle().At(0, 0, 8), Chips(r.Mods)));
            if (pairs.Count > 6) two.Children.Add(Ui.Hint("and " + Many(pairs.Count - 6, "other pair")));
            var p = Ui.Col(Ui.Text("How the app picks the orb", 26, null, true), Ui.Text("It happens by itself. Your marks and prices decide what counts as good.", 16, Ui.Dim).At(0, 4, 0, 18),
                step(new[] { TabletOrbs.Transmute, TabletOrbs.Augment }, "First, every normal tablet becomes magic", "Two modifiers, and the app looks at them.", null),
                step(new[] { TabletOrbs.Regal, Orbs.Exalted }, "Something good on it: it stays, and two more are added", yes.Count == 0 ? "With your prices, this never pays right now." : "That is the case with " + (single.Count > 0 ? "one of these:" : "these:"), yes.Count == 0 ? null : Ui.Col(chips.At(0, 6), two)),
                step(new[] { Orbs.Alchemy }, "Nothing good: it gets new modifiers", "An alchemy is cheaper, and gives four new chances.", null),
                keeps ? step(new[] { TabletIcon(l.Type) }, "Some stay magic", "Because your price for the magic tablet is higher than what more orbs bring.", null) : null);
            p.Children.Add(SwitchRow("Allow stopping at magic", "Off: every good tablet gets four modifiers. On: it stays magic when that sells for more.", l.StopMagic, v => l.StopMagic = v).At(2, 10, 0, 0));
            p.Children.Add(Ui.Wrap(Ui.Second("Back to saved prices", () => Go("craft", "plan")), Link("All numbers behind it", () => Go("craft", "numbers"))).At(0, 14));
            p.MaxWidth = 900; p.HorizontalAlignment = HorizontalAlignment.Left;
            return Ui.Box(Keep("orbs", p.At(0, 0, 8)), 26).At(28, 4, 24, 24);
        }

        // For players who want to check the math.
        FrameworkElement NumbersPage()
        {
            var all = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            Action fill = null;
            fill = () => all.Content = PlanPanel(MakePlan(tab), again => { if (again) Render(); else fill(); });
            fill();
            return all.At(28, 4, 24, 24);
        }

        // ---------- craft and sort: the parts of the page ----------

        // A part of a page with a round picture in front, so the eye finds it.
        FrameworkElement Section(string icon, string title, UIElement what, string hint)
        {
            var round = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = EmberBack, Child = Ui.Line(icon, 19, Ui.Ember).Center(), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            return Ui.Columns(new double[] { 54, 0 }, round, Ui.Col(Ui.Text(title, 17, null, true).At(0, 0, 0, 8), what, string.IsNullOrEmpty(hint) ? null : Ui.Hint(hint).At(1, 7)));
        }

        static readonly Brush EmberBack = Ui.Hex("#3a1f1b");

        bool gapsOpen; // the choices for the space between prices

        // How to fill the tab, and what it looks like after the run.
        FrameworkElement Example(TabletList l)
        {
            const int n = 8;
            Func<Func<int, Brush>, FrameworkElement> mini = color =>
            {
                var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = n, Columns = n, Width = 112, Height = 112 };
                for (int i = 0; i < n * n; i++) g.Children.Add(new Border { Margin = new Thickness(1), CornerRadius = new CornerRadius(2.5), Background = color(i % n * n + i / n) }); // the slots count down the columns
                return new Border { Background = Ui.Bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(5), Child = g };
            };
            int[] many = { 2, 4, 3, 1, 9 }, start = TabletLayout.Starts(many, n * n, n, l.Gaps);
            Func<int, Brush> after = slot => { for (int k = 0; k < many.Length; k++) if (slot >= start[k] && slot < start[k] + many[k]) return k == many.Length - 1 ? NothingColor : GroupColors[k]; return Ui.Raised; };
            int total = many.Sum();
            Func<FrameworkElement, string, string, FrameworkElement> with = (pic, title, text) => { var t = Ui.Col(Ui.Text(title, 15, null, true), Ui.Hint(text).At(0, 3)); t.VerticalAlignment = VerticalAlignment.Center; return Ui.Columns(new double[] { 122, 14, 0 }, pic, null, t); };
            return Ui.Box(Ui.Columns(new double[] { 0, 44, 0 }, with(mini(slot => slot < total ? Ui.Quiet : Ui.Raised), "Before", "Fill the tab from the top left, down each column, without gaps."),
                Ui.Line(Ui.Next, 22, Ui.Ember).Center(), with(mini(after), "After", l.Gaps == TabletLayout.Auto ? "One column for each price, the best on the left. Grey: nothing good." : "The best price on the left. Grey: nothing good.")), 18);
        }
    }
}
