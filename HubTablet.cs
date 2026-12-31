// The tablet pages, in the order they are used: lists, prices, plan, craft and sort, result.
// What is worth crafting is worked out in TabletPlan.cs, the run is in Tablet.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        TabletPrice draft = new TabletPrice(); // what is ticked right now
        TabletPrice changing;                   // the price of the list it came from, or null

        // One colour for each group of finished tablets, the best first. Grey = nothing good.
        static readonly Brush[] GroupColors = new[] { "#ff7a61", "#efb955", "#8cc4f2", "#6fd0c0", "#b79cf0", "#a5cf7c", "#e795b9", "#d8c9a4" }.Select(c => Ui.Hex(c)).ToArray();
        static readonly Brush NothingColor = Ui.Hex("#5a5152"), RestColor = Ui.Hex("#2f2a2b");

        // ---------- small words ----------

        static string Num(double v) { return v.ToString(Math.Abs(v) >= 100 ? "#,0" : "0.##", CultureInfo.InvariantCulture); }
        static string CoinWord(string orb) { return orb.Split(' ')[0].ToLowerInvariant(); }
        static string SayPrice(TabletPrice p) { return p.Price <= 0 ? "no price" : Num(p.Price) + " " + CoinWord(p.Coin); }
        static string TabletIcon(string type) { return type + " Tablet"; }
        static string Many(int n, string one) { return n.ToString("#,0", CultureInfo.InvariantCulture) + " " + one + (n == 1 ? "" : "s"); }

        // "Omens 60%+": a modifier in two or three words.
        string Brief(WantedMod w)
        {
            TabletMod m = tabMods.Get(w.Mod);
            if (m == null) return w.Mod;
            return m.Short + (m.HasRange && w.Min > m.Lowest ? " " + w.Min + (m.Text.Contains(")%") ? "%" : "") + "+" : "");
        }

        // Colours of the game: magic is blue, rare is yellow.
        static readonly Brush MagicInk = Ui.Hex("#9aa2ff"), MagicBack = Ui.Hex("#24264a"), RareInk = Ui.Hex("#f0e27a"), RareBack = Ui.Hex("#3a361b"), ChipBack = Ui.Hex("#2a2526");

        // One modifier as a small label. The bar on the left says prefix or suffix, like in the list.
        FrameworkElement ModChip(WantedMod w, double size = 14)
        {
            TabletMod m = tabMods.Get(w.Mod);
            TextBlock name = Ui.Text(Brief(w), size);
            name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center;
            var bar = new Border { Width = 3, Height = 14, CornerRadius = new CornerRadius(2), Background = m == null ? Ui.Quiet : SideColor(m.IsPrefix), VerticalAlignment = VerticalAlignment.Center }.At(0, 0, 7);
            var c = new Border { Background = ChipBack, CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 3, 9, 3), Child = Ui.Columns(new double[] { 10, 0 }, bar, name), HorizontalAlignment = HorizontalAlignment.Left };
            c.ToolTip = m == null ? w.Mod : m.Text + (w.Min > m.Lowest ? "\nAt least " + w.Min : "");
            return c.At(0, 2, 6, 2);
        }

        FrameworkElement Chips(IEnumerable<WantedMod> l, string none = "Nothing good")
        {
            var p = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            // prefixes first, so the same combination always looks the same
            foreach (WantedMod w in l.OrderBy(w => { TabletMod m = tabMods.Get(w.Mod); return m != null && m.IsPrefix ? 0 : 1; })) p.Children.Add(ModChip(w));
            if (p.Children.Count == 0) p.Children.Add(Ui.Text(none, 15, Ui.Dim).At(0, 3, 0, 3));
            return p;
        }

        FrameworkElement ChipsOf(TabletGroup g) { return g.Name.Length > 0 ? Chips(new WantedMod[0], g.Name) : Chips(g.Mods); }

        static FrameworkElement Rarity(bool magic, string more = "")
        {
            var t = new Border { Background = magic ? MagicBack : RareBack, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 1, 8, 2), Child = Ui.Text(magic ? "Magic" : "Rare", 13, magic ? MagicInk : RareInk, true), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            return more.Length == 0 ? (FrameworkElement)t : Ui.Row(t, Ui.Hint(more).At(8, 1));
        }

        static FrameworkElement RaritySwitch(bool magic, Action<bool> pick)
        {
            var p = Ui.Row();
            foreach (bool x in new[] { true, false })
            {
                bool v = x, on = v == magic;
                Brush ink = v ? MagicInk : RareInk, back = v ? MagicBack : RareBack;
                TextBlock name = Ui.Text(v ? "Magic" : "Rare", 15, on ? ink : Ui.Dim, on);
                Button b = Ui.Raw(Ui.Row(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = ink, Opacity = on ? 1 : 0.5, VerticalAlignment = VerticalAlignment.Center }.At(0, 1, 8), name), () => { if (!on) pick(v); }, on ? back : Ui.None, on ? back : Ui.Hover, back, 9, 32, 14).At(1, 0, 1);
                AutomationProperties.SetName(b, (v ? "Magic" : "Rare") + (on ? ", selected" : ""));
                p.Children.Add(b);
            }
            return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Child = p, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        }

        // Averages and sums are shown in one currency: the one of the normal tablet, or what the player picked.
        string CoinOf(TabletList l) { return l.ShowIn.Length > 0 ? l.ShowIn : l.Normal.Price > 0 ? l.Normal.Coin : TabletConfig.Chaos; }
        double In(string coin, double chaos) { return chaos / tab.InChaos(new TabletPrice { Price = 1, Coin = coin }); }
        static string Amount(double v) { return Math.Abs(v) >= 100 ? v.ToString("#,0", CultureInfo.InvariantCulture) : v.ToString(Math.Abs(v) >= 10 ? "0.#" : Math.Abs(v) >= 1 ? "0.##" : "0.###", CultureInfo.InvariantCulture); }
        string Cash(double chaos, TabletList l = null) { string u = CoinOf(l ?? tab.List); return Amount(In(u, chaos)) + " " + CoinWord(u); }

        string Brief(IEnumerable<WantedMod> l) { return string.Join(", ", l.Select(w => Brief(w)).ToArray()); }
        string NameOf(TabletGroup g) { return g.Name.Length > 0 ? g.Name : Brief(g.Mods); }

        static TextBlock Cut(TextBlock t) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = t.Text; return t; }
        static T Right<T>(T e) where T : FrameworkElement { e.HorizontalAlignment = HorizontalAlignment.Right; e.VerticalAlignment = VerticalAlignment.Center; return e; }
        static Border ThinLine() { return new Border { Height = 1, Background = Ui.Hover, Margin = new Thickness(0, 8, 0, 8) }; }

        static double Typed(string s)
        {
            double v;
            return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        void Date(TabletPrice p) { p.Date = p.Price > 0 ? DateTime.Now.ToString("yyyy-MM-dd") : ""; p.League = p.Price > 0 ? app.League : ""; }

        // What the orbs cost right now. Without a price from the exchange the fallback of the plan stays.
        Dictionary<string, double> OrbCost()
        {
            Dictionary<string, double> cost = TabletPlan.OrbCost();
            foreach (string orb in TabletOrbs.Passes.Where(o => o != Orbs.Wisdom))
            {
                Material m = materials.All.FirstOrDefault(x => x.Name == orb);
                double div = m == null ? 0 : prices.Of(m.Id);
                if (div > 0) cost[orb] = div * tab.ChaosPerDivine;
            }
            return cost;
        }

        TabletPlan MakePlan(TabletConfig c) { return new TabletPlan(c.List, tabMods, tabOdds, c.InChaos, OrbCost()); }

        // ---------- the pages ----------

        void OpenList(int at)
        {
            tab.ListAt = at; last = null;
            NewDraft();
            // the plan is shown again only when a price has changed
            Go("craft", tab.List.Prices.Count > 0 && tab.List.Seen == tab.List.Stamp() ? "craft" : "prices");
        }

        void NewDraft() { draft = new TabletPrice { Coin = tab.PriceIn }; changing = null; looked = false; }

        bool looked; // the trade search was opened for what is ticked now

        FrameworkElement TabletPages()
        {
            if (view == "odds") return Page(TopBar("Tablet chances", null, Link("Go to Tablets", () => OpenCrafter("tab", "lists"))), OddsPage());
            Action lists = () => Go("craft", "lists");
            int open = Spots().Count(s => !s.Ok) + (app.Currency.Tab.Set ? 0 : 1);
            if (view == "setup") return Page(TopBar("Tablet setup", null, Link(tab.List == null ? "Tablet lists" : "Back to " + tab.List.Name, () => { if (tab.List == null) lists(); else OpenList(tab.ListAt); })), Setup());
            if (tab.List == null || view == "lists" && !running)
                return Page(TopBar("Tablets", null, Right(Ui.Row(Link(open > 0 ? "Setup (" + open + ")" : "Setup", () => Go("craft", "setup")), Link("Tablet chances", () => OpenCrafter("tab", "odds"))))), ListsPage());
            if (oddsState == "" && (tabOdds == null || tabOdds.Old())) FetchOdds();
            if (view != "prices" && view != "plan") view = "craft";
            var steps = Ui.Seg(view, v => { if (v == "plan" && !Priced()) return; last = null; Go("craft", v); }, "prices", "1. Prices", "plan", "2. Plan", "craft", "3. Craft and sort").Center();
            return Page(TopBar(tab.List.Name, steps, Link("All lists", lists)), running ? Craft() : view == "prices" ? PricesPage() : view == "plan" ? PlanPage() : TabletCraft());
        }

        bool Priced()
        {
            if (tab.List.Prices.Any(p => p.Price > 0)) return true;
            Toast("Add at least one price first.", null, null);
            return false;
        }

        // ---------- lists ----------

        FrameworkElement ListsPage()
        {
            var cards = new UniformGrid { Columns = Math.Max(2, Math.Min(tab.Lists.Count, Wide() > 1500 ? 3 : 2)), Margin = new Thickness(-9, 0, -9, 9) };
            for (int i = 0; i < tab.Lists.Count; i++) cards.Children.Add(ListCard(i));
            var types = new UniformGrid { Columns = Wide() > 1400 || TabletMods.Types.Length < 5 ? TabletMods.Types.Length : 4, Margin = new Thickness(-6, 0, -6, 0) };
            foreach (string t in TabletMods.Types)
            {
                string type = t;
                Button b = Ui.Raw(Ui.Col(Icons.Get(TabletIcon(type), 72, true).Center(), Ui.Text(type).Center().At(0, 10)), () =>
                {
                    int same = tab.Lists.Count(l => l.Type == type);
                    tab.Lists.Add(new TabletList { Type = type, Name = type + (same > 0 ? " " + (same + 1) : ""), Normal = new TabletPrice { Coin = tab.PriceIn }, Nothing = new TabletPrice { Coin = tab.PriceIn } });
                    OpenList(tab.Lists.Count - 1);
                }, Ui.Panel, Ui.Raised, Ui.Hover, 16, 136, 8);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetName(b, "New " + type + " list");
                types.Children.Add(b.At(6, 0, 6, 12));
            }
            var p = Ui.Col(Ui.Text("What do you craft today?", 32, null, true), Ui.Text("One list for one kind of tablet. A run uses only the list you open.", 16, Ui.Dim).At(2, 4, 0, 22),
                tab.Lists.Count > 0 ? cards : null, Ui.Row(Ui.Text(tab.Lists.Count > 0 ? "Start a new list" : "Start your first list", 18, null, true), Ui.Hint("Click the tablet you craft.").At(12, 2)).At(0, 4, 0, 12), types);
            p.MaxWidth = 1500;
            return Keep("tablists", p.At(28, 10, 24, 24));
        }

        FrameworkElement ListCard(int at)
        {
            TabletList l = tab.Lists[at];
            TabletPrice best = l.Prices.OrderByDescending(p => tab.InChaos(p)).FirstOrDefault();
            int old = l.Prices.Count(p => p.Old(app.League, DateTime.Now));
            string state = old > 0 ? Many(old, "price") + (old == 1 ? " is" : " are") + " older than a week or from another league."
                : l.Last != null && l.Last.Crafted > 0 ? "Last run: " + Many(l.Last.Crafted, "tablet") + (l.Last.Normal > 0 ? ", " + Cash(Math.Abs(l.Last.More()), l) + (l.Last.More() < 0 ? " less" : " more") + " than selling them as normal." : ".")
                : l.Prices.Count == 0 ? "No prices yet." : "Not crafted yet.";
            // the whole card opens the list; the small buttons lie on top, because a button inside a button is hard to hit
            Border open = new Border { Background = at == tab.ListAt ? Ui.Main : Ui.Picked, CornerRadius = new CornerRadius(12), Padding = new Thickness(24, 11, 24, 11), Margin = new Thickness(16, 0, 0, 0), Child = Ui.Text("Open", 16, Brushes.White, true), VerticalAlignment = VerticalAlignment.Bottom };
            var words = Ui.Col(Cut(Ui.Text(l.Name, 24, null, true)), Cut(Ui.Text((l.Name.StartsWith(l.Type) ? "" : l.Type + ", ") + (best == null ? "no prices yet" : Many(l.Prices.Count, "price") + ", best " + SayPrice(best)), 16, NameInk)),
                l.Prices.Count == 0 ? null : Ui.Text(state, 14, old > 0 ? Ui.Amber : l.Last != null && l.Last.Crafted > 0 && l.Last.More() > 0 ? Green : Ui.Dim).At(0, 6));
            var foot = Ui.Split(words, open).At(22, 0, 22, 20);
            foot.VerticalAlignment = VerticalAlignment.Bottom;
            FrameworkElement art = Icons.Get(TabletIcon(l.Type), 132, true);
            art.HorizontalAlignment = HorizontalAlignment.Right; art.VerticalAlignment = VerticalAlignment.Top;
            Button card = Ui.Raw(OnScene("tab", 18, art.At(0, 24, 32), foot), () => OpenList(at), Ui.Panel, Ui.Raised, Ui.Hover, 20, 250, 0);
            card.HorizontalAlignment = HorizontalAlignment.Stretch; card.HorizontalContentAlignment = HorizontalAlignment.Stretch; card.VerticalContentAlignment = VerticalAlignment.Stretch;
            AutomationProperties.SetName(card, "Open " + l.Name);
            Button copyIt = Ui.Icon(Ui.Copy, "Copy " + l.Name, () =>
            {
                TabletList copy = ser.Deserialize<TabletList>(ser.Serialize(l));
                copy.Name = l.Name + " copy"; copy.Last = null;
                tab.Lists.Insert(at + 1, copy);
                if (tab.ListAt > at) tab.ListAt++;
                Changed();
            }, NameInk), binIt = Ui.Icon(Ui.Bin, "Delete " + l.Name, () =>
            {
                int was = tab.ListAt;
                tab.Lists.RemoveAt(at);
                if (tab.ListAt > at || tab.ListAt >= tab.Lists.Count) tab.ListAt = Math.Max(0, tab.ListAt - 1);
                Changed();
                Toast("List deleted: " + l.Name, "Undo", () => { tab.Lists.Insert(Math.Min(at, tab.Lists.Count), l); tab.ListAt = was; Changed(); });
            }, NameInk);
            var small = Ui.Row(copyIt, binIt.At(2));
            small.HorizontalAlignment = HorizontalAlignment.Left; small.VerticalAlignment = VerticalAlignment.Top;
            var both = new Grid();
            both.Children.Add(card); both.Children.Add(small.At(14, 14));
            return both.At(9, 0, 9, 18);
        }

        // ---------- prices ----------

        FrameworkElement PricesPage()
        {
            if (picking == "league") return PickPage(Ui.Scroll(LeaguePanel(() => { picking = null; Changed(); })));
            var left = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            var right = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            Action all = null;
            all = () => { left.Content = Ticks(all); right.Content = YourList(all); };
            all();
            return Ui.Columns(new double[] { 0, 18, 332 }, Ui.Box(left, 22), null, Ui.Box(right, 22)).At(28, 4, 24, 24);
        }

        // The left side: tick, look, type, add.
        FrameworkElement Ticks(Action all)
        {
            var g = new DockPanel();
            var kinds = RaritySwitch(draft.Magic, v =>
            {
                draft.Magic = v; looked = false;
                string problem = draft.Mods.Count == 0 ? "" : draft.Problem(tabMods);
                if (problem.Length > 0) { draft.Magic = !v; Toast(problem, null, null); }
                all();
            });
            var words = Ui.Col(Ui.Text(changing == null ? "Tick what you want to price" : "Change this price", 18, null, true), Cut(Ui.Hint("1 to 4 modifiers, then look at the trade site and type the price.")));
            var head = Ui.Split(words, kinds).At(0, 0, 0, 8);
            FrameworkElement foot = PriceBox(all);
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot);
            // three short columns, so everything is seen at once
            List<TabletMod> mods = tabMods.For(tab.List.Type);
            List<TabletMod> own = mods.Where(m => !m.IsPrefix && !m.Types.Contains("Any")).ToList(), any = mods.Where(m => !m.IsPrefix && m.Types.Contains("Any")).ToList();
            var cols = new List<UIElement> { TickSide("Prefix", mods.Where(m => m.IsPrefix), true, all), null };
            if (own.Count > 0) { cols.Add(TickSide("Suffix, only " + tab.List.Type, own, false, all)); cols.Add(null); }
            cols.Add(TickSide(own.Count > 0 ? "Suffix, any tablet" : "Suffix", any, false, all));
            g.Children.Add(Keep("ticks", Ui.Columns(own.Count > 0 ? new double[] { 0, 12, 0, 12, 0 } : new double[] { 0, 12, 0 }, cols.ToArray()).At(-8, 0, 4)));
            return g;
        }

        FrameworkElement TickSide(string title, IEnumerable<TabletMod> mods, bool prefix, Action all)
        {
            double total = tabOdds == null ? 0 : tabOdds.Total(tabMods, tab.List.Type, prefix);
            var p = Ui.Col(Ui.Split(Cut(Ui.Text(title, 14, SideColor(prefix), true)), total > 0 ? Ui.Text("chance", 12, Ui.Quiet) : null).At(8, 0, 8, 4));
            foreach (TabletMod x in mods.OrderByDescending(m => total > 0 ? tabOdds.Weight(m) : 0))
            {
                TabletMod m = x;
                bool on = draft.Mods.Any(w => w.Mod == m.Text);
                FrameworkElement tick = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(5), Background = on ? Ui.Main : Ui.None, BorderBrush = on ? Ui.Main : Ui.Quiet, BorderThickness = new Thickness(1.5), Child = on ? Ui.Line(Ui.Check, 11, Brushes.White) : null, HorizontalAlignment = HorizontalAlignment.Left };
                TextBlock word = Ui.Text(m.Short, 14);
                word.TextWrapping = TextWrapping.NoWrap; word.TextTrimming = TextTrimming.CharacterEllipsis;
                // a range that does not fit goes to a second line, which is cut off
                var name = new WrapPanel { Height = 20, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(word);
                if (m.HasRange) { TextBlock range = Ui.Text(m.Lowest + "-" + m.Highest + (m.Text.Contains(")%") ? "%" : ""), 12, Ui.Dim).At(7, 2); range.TextWrapping = TextWrapping.NoWrap; name.Children.Add(range); }
                Button b = Ui.Raw(Ui.Columns(new double[] { 23, 0, 34 }, tick, name, total > 0 ? Right(Ui.Text(Percent(tabOdds.Weight(m) / total), 12, Ui.Quiet)) : null), () => { Toggle(m); looked = false; all(); }, on ? Ui.Hover : Ui.None, Ui.Raised, Ui.Hover, 8, 28, 8);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.ToolTip = m.Text;
                AutomationProperties.SetName(b, m.Short + (on ? ", ticked" : ""));
                p.Children.Add(b);
            }
            return p;
        }

        void Toggle(TabletMod m)
        {
            if (draft.Mods.RemoveAll(w => w.Mod == m.Text) > 0) return;
            var with = new TabletPrice { Magic = draft.Magic, Mods = draft.Mods.Concat(new[] { new WantedMod { Mod = m.Text } }).ToList() };
            // two of one side fit on a rare tablet only
            if (with.Magic && with.Problem(tabMods).Length > 0) with.Magic = false;
            string problem = with.Problem(tabMods);
            if (problem.Length > 0) { Toast(problem, null, null); return; }
            draft.Mods = with.Mods; draft.Magic = with.Magic;
        }

        // One ticked modifier, with the lowest roll that counts.
        FrameworkElement TickedCard(WantedMod w, Action all)
        {
            TabletMod m = tabMods.Get(w.Mod);
            TextBlock name = Cut(Ui.Text(m.Short, 14, null, true));
            name.VerticalAlignment = VerticalAlignment.Center; name.ToolTip = m.Text;
            Button off = Ui.Raw(Ui.Line(Ui.Cross, 13, Ui.Dim), () => { draft.Mods.Remove(w); looked = false; all(); }, Ui.None, Ui.Hover, Ui.Picked, 7, 24, 5);
            AutomationProperties.SetName(off, "Untick " + m.Short);
            FrameworkElement low;
            if (m.HasRange)
            {
                Func<int, string> say = v => v <= m.Lowest ? "any roll" : v + "+";
                TextBlock least = Right(Ui.Text(say(w.Min), 13, Ui.Dim));
                var bar = new Bar("Lowest roll of " + m.Short, m.Lowest, m.Highest, 1, Math.Max(m.Lowest, w.Min), v => { w.Min = v <= m.Lowest ? 0 : v; least.Text = say(v); looked = false; if (light != null) light(); });
                low = Ui.Columns(new double[] { 0, 52 }, bar.At(-5), least);
            }
            else low = new Border { Height = 30, Child = Ui.Text("no roll", 13, Ui.Quiet).At(0, 5) };
            return new Border { Background = ChipBack, CornerRadius = new CornerRadius(12), BorderBrush = SideColor(m.IsPrefix), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 4, 8, 1), Child = Ui.Col(Ui.Split(name, off), low) }.At(0, 0, 8);
        }

        Action light; // shows which button is next: the search, then the price, then adding

        FrameworkElement PriceBox(Action all)
        {
            FrameworkElement what;
            if (draft.Mods.Count == 0) what = new Border { Height = 59, Child = Ui.Text("Nothing ticked yet", 16, Ui.Dim).Center() };
            else
            {
                var cards = new UniformGrid { Rows = 1, Columns = Math.Max(3, draft.Mods.Count), Height = 59 };
                foreach (WantedMod w in draft.Mods) cards.Children.Add(TickedCard(w, all));
                what = cards.At(0, 0, -8);
            }
            Action add = () =>
            {
                string problem = draft.Problem(tabMods);
                if (problem.Length == 0 && draft.Price <= 0) problem = "Type the price first.";
                if (problem.Length > 0) { Toast(problem, null, null); return; }
                if (changing != null) tab.List.Prices.Remove(changing);
                Date(draft);
                tab.List.Put(draft);
                bool magic = draft.Magic;
                tab.PriceIn = draft.Coin;
                NewDraft(); draft.Magic = magic;
                Save(); all();
            };
            Action look = () => { CheckPrice(draft.Mods, draft.Magic ? "magic" : "rare"); looked = true; light(); };
            var lookAt = new ContentControl { Focusable = false }; var addAt = new ContentControl { Focusable = false };
            light = () =>
            {
                bool some = draft.Mods.Count > 0, priced = draft.Price > 0;
                string name = changing == null ? "Add to list" : "Save";
                lookAt.Content = some && !priced && !looked ? Ui.Primary("Trade search", look) : Ui.Second("Trade search", look);
                addAt.Content = some && priced ? Ui.Primary(name, add) : Ui.Second(name, add);
                ((Button)lookAt.Content).Height = ((Button)addAt.Content).Height = 44;
                ((Button)lookAt.Content).Opacity = some ? 1 : 0.5; ((Button)addAt.Content).Opacity = some && priced ? 1 : 0.5;
            };
            light();
            TextBox price = Ui.Input(draft.Price > 0 ? Num(draft.Price).Replace(",", "") : "", s => { bool was = draft.Price > 0; draft.Price = Typed(s); if (was != draft.Price > 0) light(); });
            AutomationProperties.SetName(price, "Price");
            price.Width = 84;
            price.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) add(); };
            var coin = Ui.Seg(draft.Coin, v => { draft.Coin = v; all(); }, TabletConfig.Chaos, "Chaos", TabletConfig.Exalted, "Exalted", TabletConfig.Divine, "Divine");
            var line = Ui.Wrap(lookAt.At(0, 0, 12), price.At(0, 0, 8), coin.At(0, 0, 12), addAt, changing == null ? null : Ui.Ghost("Cancel", () => { NewDraft(); all(); }).At(4));
            return Ui.Box(Ui.Col(what, line.At(0, 10)), 14, Ui.Bg, 16).At(0, 8);
        }

        // The right side: every price so far, the best first.
        FrameworkElement YourList(Action all)
        {
            TabletList l = tab.List;
            var g = new DockPanel();
            var name = Ui.Input(l.Name, s => { if (s.Trim().Length > 0) l.Name = s.Trim(); }, 20, true);
            AutomationProperties.SetName(name, "Name of the list");
            name.ToolTip = "Click to change the name";
            var head = Ui.Col(name.At(-8), Ui.Hint("The highest price is always first.").At(0, 0, 0, 10));
            var league = Ui.Raw(Ui.Hint("League: " + (app.League.Length > 0 ? app.League : "not chosen")), () => { picking = "league"; Render(); }, Ui.None, Ui.Raised, Ui.Hover, 10, 34, 8);
            Action confirm = () => { if (!Priced()) return; Go("craft", l.Seen == l.Stamp() ? "craft" : "plan"); };
            // one red button at a time: while something is ticked, the next step is on the left
            Button ok = l.Prices.Count > 0 && draft.Mods.Count == 0 ? Ui.Primary("Confirm the list", confirm) : Ui.Second("Confirm the list", confirm);
            ok.Height = 48; ok.HorizontalAlignment = HorizontalAlignment.Stretch;
            var foot = Ui.Col(ok.At(0, 14, 0, 6), league.Center());
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot);
            var rows = new StackPanel();
            if (l.Prices.Count == 0) rows.Children.Add(Ui.Text("Nothing here yet. Start with the modifier you look for most.", 16, Ui.Dim).At(0, 4, 0, 14));
            foreach (TabletPrice x in l.Prices.OrderByDescending(p => tab.InChaos(p)))
            {
                TabletPrice p = x;
                bool old = p.Old(app.League, DateTime.Now), twin = p.Magic && l.Prices.Any(o => !o.Magic && o.Key() == p.Key());
                string info = p.Magic && !twin ? "also for rare" : "";
                if (old) info = "old price";
                var top = Ui.Split(Rarity(p.Magic, info), Right(Ui.Text(SayPrice(p), 16, changing == p ? Ui.Ember : null, true)));
                if (old) ((TextBlock)((StackPanel)top.Children[1]).Children[1]).Foreground = Ui.Amber;
                Button row = Ui.ListRow(Ui.Col(top, Chips(p.Mods).At(0, 5)).At(0, 8, 0, 6), changing == p, () =>
                {
                    changing = p; looked = false;
                    draft = ser.Deserialize<TabletPrice>(ser.Serialize(p));
                    all();
                }, 40);
                AutomationProperties.SetName(row, "Change " + Brief(p.Mods));
                rows.Children.Add(Ui.Columns(new double[] { 0, 36 }, row, Ui.Icon(Ui.Cross, "Remove " + Brief(p.Mods), () =>
                {
                    l.Prices.Remove(p);
                    if (changing == p) NewDraft();
                    Save(); all();
                    Toast("Price removed: " + Brief(p.Mods), "Undo", () => { l.Put(p); Changed(); });
                })).At(-12, 0, -8, 2));
            }
            rows.Children.Add(Ui.Text("To compare with", 16, null, true).At(0, 10, 0, 6));
            rows.Children.Add(Compare("Normal tablet", tab.MinUses + " uses, not crafted", l.Normal, "normal"));
            rows.Children.Add(Compare("Rare, nothing good", "None of the modifiers above", l.Nothing, "rare"));
            g.Children.Add(Keep("yourlist", rows.At(0, 0, 6)));
            return g;
        }

        FrameworkElement Compare(string name, string hint, TabletPrice p, string rarity)
        {
            var look = Ui.Raw(Ui.Text(rarity == "normal" ? "Open trade search" : hint, 14, rarity == "normal" ? Ui.Ember : Ui.Dim), () => CheckPrice(new List<WantedMod>(), rarity), Ui.None, Ui.Raised, Ui.Hover, 8, 26, 4);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            look.ToolTip = hint;
            return PriceField(Ui.Col(Ui.Text(name), look.At(-4)), name, p, null);
        }

        // A typed price in its own currency. The picture of the currency is the button that changes it.
        FrameworkElement PriceField(FrameworkElement what, string name, TabletPrice p, Action changed)
        {
            TextBox box = Ui.Input(p.Price > 0 ? Num(p.Price).Replace(",", "") : "", s => { p.Price = Typed(s); Date(p); if (changed != null) changed(); });
            box.TextAlignment = TextAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(box, "Price of a " + name);
            string[] coins = { TabletConfig.Chaos, TabletConfig.Exalted, TabletConfig.Divine };
            var pic = new ContentControl { Focusable = false, Content = Icons.Get(p.Coin, 26) };
            Button coin = null;
            coin = Ui.Raw(pic, () => { p.Coin = coins[(Array.IndexOf(coins, p.Coin) + 1) % 3]; pic.Content = Icons.Get(p.Coin, 26); coin.ToolTip = p.Coin + ". Click for another currency"; if (changed != null) changed(); }, Ui.None, Ui.Raised, Ui.Hover, 10, 40, 6);
            coin.ToolTip = p.Coin + ". Click for another currency";
            coin.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(coin, "Currency: " + p.Coin);
            what.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Columns(new double[] { 0, 74, 42 }, what, box, coin.At(2)).At(0, 5, 0, 5);
        }

        // Opens the trade site with this search filled in. Nothing is read from the site.
        void CheckPrice(List<WantedMod> wanted, string rarity)
        {
            if (rarity == "magic" && wanted.Count == 0) { Toast("Tick a modifier first.", null, null); return; }
            if (app.League.Length == 0) { picking = "league"; Render(); return; }
            // the text helps when the site has changed how it reads links
            string list = string.Join(Environment.NewLine, wanted.Select(w => w.Mod + (w.Min > 0 ? "  min " + w.Min : "")).ToArray());
            try { if (list.Length > 0) Clipboard.SetText(list); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo(TradeSite.Link(app.League, TradeSite.Tablets(tab.List.Type, wanted, tabMods, tab.MinUses, rarity))) { UseShellExecute = true });
                Toast("The trade site opens in your browser with this search filled in.", null, null);
            }
            catch (Exception ex) { Toast("Could not open the trade site: " + ex.Message, null, null); }
        }

        // ---------- plan ----------

        FrameworkElement PlanPage()
        {
            TabletList l = tab.List;
            var right = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            Action fill = null;
            fill = () => right.Content = PlanPanel(MakePlan(tab), fill);
            fill();
            var left = Ui.Col(Ui.Text("Your prices", 18, null, true), Ui.Hint("What you typed on page 1. Change one here and the plan follows.").At(0, 2, 0, 8));
            foreach (TabletPrice p in l.Prices.OrderByDescending(p => tab.InChaos(p)).ToList())
            {
                left.Children.Add(PriceField(Ui.Col(Rarity(p.Magic), Chips(p.Mods).At(0, 4)), Brief(p.Mods), p, fill));
                left.Children.Add(new Border { Height = 1, Background = Ui.Raised, Margin = new Thickness(0, 3, 0, 3) });
            }
            left.Children.Add(PriceField(Ui.Col(Ui.Text("Normal tablet"), Ui.Hint(tab.MinUses + " uses")), "Normal tablet", l.Normal, fill));
            left.Children.Add(PriceField(Ui.Col(Ui.Text("Nothing good"), Ui.Hint("Rare")), "Nothing good", l.Nothing, fill));
            left.Children.Add(Ui.Hint("1 divine = " + Num(Math.Round(tab.ChaosPerDivine, 1)) + " chaos = " + Num(Math.Round(tab.ExaltedPerDivine)) + " exalted").At(0, 10));
            return Ui.Columns(new double[] { 330, 18, 0 }, Ui.Box(Keep("planprices", left.At(0, 0, 8)), 20), null, right).At(28, 4, 24, 24);
        }

        string planOpen;  // the row that shows where its numbers come from
        bool planAll;     // also the rows that get an alchemy

        FrameworkElement PlanPanel(TabletPlan plan, Action refresh)
        {
            TabletList l = tab.List;
            double more = plan.CraftWorth - plan.NormalWorth;
            Func<string, string, FrameworkElement> number = (name, text) => Ui.Col(Ui.Hint(name), Ui.Text(text, 24, null, true)).At(0, 0, 30);
            string verdict = plan.NormalWorth <= 0 ? "Compare it" : more > 0 ? "Crafting is better" : "Selling them as normal is better";
            TextBlock big = Right(Ui.Text(verdict, 18, more > 0 || plan.NormalWorth <= 0 ? Ui.Ink : Ui.Amber, true)), small = Right(Ui.Hint(plan.NormalWorth <= 0 ? "Type the price of a normal tablet on the left." : "100 tablets: about " + Cash(Math.Abs(more) * 100) + (more > 0 ? " more" : " less")));
            var verdicts = Ui.Col(big, small); verdicts.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Box(Ui.Split(Ui.Row(number("Sell it as normal", plan.NormalWorth > 0 ? Cash(plan.NormalWorth) : "?"), number("Craft it, on average", Cash(plan.CraftWorth))), verdicts), 18);

            // the table: what a magic tablet has, how often, and what each way brings
            double wide = l.StopMagic ? 104 : 124;
            double[] cols = l.StopMagic ? new[] { 0, 92, wide, wide, wide, 34 } : new[] { 0, 92, wide, wide, 34 };
            Func<string, FrameworkElement> title = t => { TextBlock x = Ui.Text(t, 13, Ui.Dim); x.HorizontalAlignment = HorizontalAlignment.Center; x.TextWrapping = TextWrapping.NoWrap; return x; };
            var heads = new List<UIElement> { Ui.Text("A magic tablet with", 13, Ui.Dim), Ui.Text("How often", 13, Ui.Dim) };
            if (l.StopMagic) heads.Add(title("Keep it magic"));
            heads.Add(title("Regal and exalt")); heads.Add(title("Alchemy"));
            var rows = Ui.Col();
            List<TabletPlan.Row> main = plan.Rows.Where(r => r.Choice != TabletPlan.Alchemy || r.Choice != r.Best).ToList(), rest = plan.Rows.Except(main).ToList();
            foreach (TabletPlan.Row x in planAll ? main.Concat(rest) : main)
            {
                TabletPlan.Row r = x;
                string named = r.Mods.Count == 0 ? "Nothing good" : Brief(r.Mods);
                var cells = new List<UIElement> { Chips(r.Mods, "None of your modifiers") };
                TextBlock often = Ui.Text(SayShare(r.Share), 14, Ui.Dim); often.VerticalAlignment = VerticalAlignment.Center;
                cells.Add(often);
                foreach (string c in new[] { TabletPlan.Keep, TabletPlan.Regal, TabletPlan.Alchemy })
                {
                    string choice = c;
                    if (choice == TabletPlan.Keep && !l.StopMagic) continue;
                    double worth;
                    if (!r.Worth.TryGetValue(choice, out worth)) { cells.Add(null); continue; }
                    bool on = r.Choice == choice;
                    TextBlock n = Ui.Text(Cash(worth), 14, on ? Ui.Ink : Ui.Quiet, on);
                    n.TextWrapping = TextWrapping.NoWrap;
                    Button b = Ui.Raw(n, () => { if (choice == r.Best) l.Own.Remove(r.Key); else l.Own[r.Key] = choice; refresh(); }, on ? Ui.Picked : Ui.None, on ? Ui.Picked : Ui.Raised, Ui.Picked, 9, 32, 4);
                    b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center;
                    if (on) { b.BorderBrush = Ui.Ember; }
                    string way = choice == TabletPlan.Keep ? "Keep it magic" : choice == TabletPlan.Regal ? "Regal and exalt" : "Alchemy";
                    b.ToolTip = on ? (r.Choice == r.Best ? "The app does this" : "Your own choice") : "Click to do this instead";
                    AutomationProperties.SetName(b, named + ": " + way + ", " + Cash(worth) + (on ? ", chosen" : ""));
                    cells.Add(on ? (UIElement)new Border { BorderBrush = r.Choice == r.Best ? Ui.Ember : Ui.Amber, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Child = b, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 3, 0) } : b.At(4, 0, 4));
                }
                bool open = planOpen == r.Key;
                Button why = Ui.Raw(Ui.Line(open ? "M6 15l6-6 6 6" : "M6 9l6 6 6-6", 16, Ui.Dim), () => { planOpen = open ? null : r.Key; refresh(); }, Ui.None, Ui.Raised, Ui.Hover, 8, 30, 6);
                why.VerticalAlignment = VerticalAlignment.Center; why.ToolTip = "Where these numbers come from";
                AutomationProperties.SetName(why, "Why, " + named);
                cells.Add(why);
                rows.Children.Add(new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 5), Child = Ui.Columns(cols, cells.ToArray()) });
                if (open) rows.Children.Add(Why(plan, r));
            }
            if (rest.Count > 0)
            {
                Button more2 = Ui.Raw(Ui.Row(Ui.Text((planAll ? "Hide the ones that get an alchemy" : "Everything else gets an alchemy: " + Many(rest.Count, "more kind")), 14, Ui.Dim), Ui.Line(planAll ? "M6 15l6-6 6 6" : "M6 9l6 6 6-6", 16, Ui.Dim).At(8)), () => { planAll = !planAll; refresh(); }, Ui.None, Ui.Raised, Ui.Hover, 10, 38, 8);
                more2.HorizontalAlignment = HorizontalAlignment.Left;
                AutomationProperties.SetName(more2, planAll ? "Hide the rest" : "Show the rest");
                rows.Children.Add(more2.At(-8, 4));
            }
            var unit = Ui.Seg(CoinOf(l), v => { l.ShowIn = v; Save(); refresh(); }, TabletConfig.Chaos, "Chaos", TabletConfig.Exalted, "Exalted", TabletConfig.Divine, "Divine");
            var stop = Ui.Row(Ui.Hint("Allow stopping at magic"), Ui.Switch("Allow stopping at magic", l.StopMagic, v => { l.StopMagic = v; refresh(); }).At(6));
            stop.ToolTip = "Off: a good magic tablet always gets more modifiers. On: it stays magic if that is worth more.";
            ((FrameworkElement)stop.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            var intro = Ui.Col(Ui.Split(Ui.Col(Ui.Text("What the app does with each tablet", 18, null, true)), stop),
                Ui.Split(Ui.Hint("Each number is an average: most tablets turn out bad, a few hit your prices, and the orbs are paid. The framed one is what the app does. Click another one to change it, or the arrow to see the math.").At(0, 0, 16), unit.Top()).At(0, 2, 0, 12),
                Ui.Columns(cols, heads.ToArray()).At(0, 0, 0, 5));
            bool rough = TabletOdds.Rough(l.Type, true) || TabletOdds.Rough(l.Type, false);
            string source = plan.Guess ? (oddsState == "loading" ? "Getting the chances..." : "The chances are not available right now, so every modifier counts as equally likely. The numbers are rough.")
                : "Chances: estimates of POE2_HTC by Dboire9, roll counts by Morce Faster. Not official." + (rough ? " For " + l.Type + " they are rough." : "");
            TextBlock credit = Ui.Text(source, 14, plan.Guess ? Ui.Amber : Ui.Dim);
            credit.VerticalAlignment = VerticalAlignment.Center;
            Button go = Ui.Primary("Looks good, craft", () => { l.Seen = l.Stamp(); Go("craft", "craft"); });
            var body = new DockPanel();
            var foot = Ui.Split(credit.At(0, 0, 18), go).At(0, 14);
            DockPanel.SetDock(foot, Dock.Bottom); DockPanel.SetDock(intro, Dock.Top);
            body.Children.Add(foot); body.Children.Add(intro); body.Children.Add(Keep("plan", rows));
            return Page(top, Ui.Box(body, 20).At(0, 14));
        }

        static string SayShare(double share)
        {
            return share <= 0 ? "" : share > 0.1 ? Math.Round(share * 100) + " of 100" : "1 of " + Num(Math.Round(1 / share));
        }

        // The arithmetic behind one row: what 100 such tablets become, and what that makes on average.
        FrameworkElement Why(TabletPlan plan, TabletPlan.Row r)
        {
            string unit = CoinOf(tab.List);
            Func<string, Dictionary<int, double>, double, double, FrameworkElement> side = (title, ends, cost, worth) =>
            {
                var p = Ui.Col(Ui.Text(title, 14, null, true).At(0, 0, 0, 4));
                foreach (KeyValuePair<int, double> e in ends.Where(e => e.Value > 0).OrderByDescending(e => plan.PriceAt(e.Key)))
                {
                    double of = e.Value * 100;
                    TextBlock n = Ui.Text(of >= 99.95 ? "100" : of >= 10 && of <= 90 ? of.ToString("0", CultureInfo.InvariantCulture) : of >= 0.1 ? of.ToString("0.#", CultureInfo.InvariantCulture) : "< 0.1", 14, Ui.Dim);
                    n.VerticalAlignment = VerticalAlignment.Center;
                    string each = e.Key < 0 ? (tab.List.Nothing.Price > 0 ? SayPrice(tab.List.Nothing) : "0") : SayPrice(plan.Prices[e.Key]);
                    p.Children.Add(Ui.Columns(new double[] { 44, 0, 92 }, n, e.Key < 0 ? Chips(new WantedMod[0]) : Chips(plan.Prices[e.Key].Mods), Right(Ui.Text(each, 14))));
                }
                p.Children.Add(new Border { Height = 1, Background = Ui.Hover, Margin = new Thickness(0, 5, 0, 5) });
                p.Children.Add(Ui.Split(Ui.Hint("Average sale"), Right(Ui.Text(Cash(worth + cost), 14, Ui.Dim))));
                p.Children.Add(Ui.Split(Ui.Hint("Orbs"), Right(Ui.Text("\u2212" + Cash(cost), 14, Ui.Dim))));
                p.Children.Add(Ui.Split(Ui.Text("Left on average", 14, null, true), Right(Ui.Text(Cash(worth), 14, null, true))));
                return p;
            };
            double regal = plan.Cost(TabletOrbs.Regal) + plan.Cost(Orbs.Exalted);
            return Ui.Box(Ui.Columns(new double[] { 0, 28, 0 }, side("100 of them after regal and exalt", r.Ends, regal, r.Worth[TabletPlan.Regal]), null, side("100 of them after alchemy", plan.AlchemyEnds, plan.Cost(Orbs.Alchemy), plan.AlchemyWorth)), 14, Ui.Bg, 14).At(0, 2, 0, 8);
        }

        // ---------- craft and sort ----------

        FrameworkElement TabletCraft()
        {
            if (last != null && last.Tablets) return last.Finished && last.Outcome != null && last.Outcome.Crafted > 0 ? Better(last.Outcome) : Result();
            TabletList l = tab.List;
            List<string> missing = tab.MissingSetup(mode != 2, mode != 1, tabMods);
            FrameworkElement start;
            if (missing.Count > 0) start = Ui.Primary("Set it", Problem(missing[0]).Item2);
            else if (l.Seen != l.Stamp()) start = Ui.Primary("See the plan", () => Go("craft", "plan"));
            else start = Ui.Primary("Start (" + K("start") + ")", () => Start(mode != 2, mode != 1));
            string say = missing.Count > 0 ? Problem(missing[0]).Item1 + "." : l.Seen != l.Stamp() ? "A price has changed. Look at the plan once, then start." : "Open your stash in the game first. Don't touch the mouse during a run.";
            var words = Ui.Col(Ui.Text(missing.Count > 0 ? "Almost ready" : "Ready to craft", 24, null, true), Ui.Text(say, 16, missing.Count > 0 || l.Seen != l.Stamp() ? Ui.Amber : Ui.Dim));
            words.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Box(Ui.Columns(new double[] { 84, 0 }, Icons.Get(TabletIcon(l.Type), 66, true).At(-8), Ui.Split(words, start.At(14))), 22);
            var how = Ui.Box(Ui.Col(Ui.Text("How", 18, null, true).At(0, 0, 0, 10),
                Ui.Wrap(Ui.Seg(mode, v => { mode = v; Render(); }, 0, "Craft and sort", 1, "Craft only", 2, "Sort only").At(0, 0, 12, 10)),
                mode == 2 ? null : Amount("How many", v => v == 0 ? "All of them, then the whole tab is sorted." : "Reads only until it has " + Many(v, "tablet") + " to craft" + (mode == 0 ? ", then puts those in price order in their own slots. Choose All to sort the whole tab." : ".")),
                Ui.Text("Space between groups", 16).At(0, 8, 0, 8), Ui.Seg(l.Gaps, v => { l.Gaps = v; Changed(); }, TabletLayout.Auto, "Automatic", TabletLayout.One, "One empty slot", TabletLayout.None, "No gaps", TabletLayout.Scroll, "Scroll of Wisdom"),
                Ui.Hint(l.Gaps == TabletLayout.Auto ? "A new column for each group. When the tab gets full, one empty slot between them. When even that is too much, the cheapest groups lose their gap first."
                    : l.Gaps == TabletLayout.Scroll ? "One scroll between two groups. The tablets go through your inventory with " + app.DepositClick + "+click, so leave a few slots free. New and not tried in the game yet: try it with a few tablets in the tab first."
                    : l.Gaps == TabletLayout.One ? "One empty slot between two groups, as long as there is room." : "All tablets in one piece, the best price first.").At(0, 8)), 22);

            // the tab as the last run left it, or an example
            bool real = l.Last != null && l.Last.Groups.Any(x => x.Start >= 0 && x.Count > 0);
            int rows = tab.GridSize;
            List<TabletGroup> groups;
            if (real) { groups = l.Last.Groups.Where(x => x.Count > 0 && x.Start >= 0).ToList(); rows = l.Last.Rows; }
            else
            {
                groups = l.Prices.Where(p => p.Price > 0).OrderByDescending(p => tab.InChaos(p)).Take(6).Select((p, i) => new TabletGroup { Mods = p.Mods, Count = i + 1, Chaos = tab.InChaos(p) }).ToList();
                groups.Add(new TabletGroup { Name = TabletGroup.Nothing, Count = rows * 4 + 3, Chaos = tab.InChaos(l.Nothing) });
                int[] at = TabletLayout.Starts(groups.Select(x => x.Count).ToArray(), rows * rows, rows, l.Gaps);
                for (int i = 0; i < at.Length; i++) groups[i].Start = at[i];
            }
            var where = Ui.Col(Ui.Text(real ? "Where they are" : "Where they will be", 18, null, true), Ui.Hint("The best price first, from the top left. Inside a group, the highest rolls of your priced modifiers come first.").At(0, 2, 0, 8));
            for (int i = 0; i < groups.Count; i++)
            {
                TabletGroup x = groups[i];
                var name = Ui.Col(ChipsOf(x), real ? Ui.Hint("from column " + (x.Start / rows + 1) + ", row " + (x.Start % rows + 1) + ", " + Many(x.Count, "tablet")) : null);
                where.Children.Add(Ui.Columns(new double[] { 28, 0, 110 }, new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = ColorOf(x, i), HorizontalAlignment = HorizontalAlignment.Left }, name, x.Chaos > 0 ? Right(Ui.Text(Cash(x.Chaos), 16, null, true)) : null).At(0, 5, 0, 5));
            }
            var draw = Ui.Col(Ui.Split(Ui.Text(real ? l.Last.Few ? "The tablets of your last run" : "Your tab after the last run" : "Your tab after the run", 18, null, true), Ui.Hint(real ? RunNote.Ago(When(l.Last), DateTime.Now) : "An example")).At(0, 0, 0, 12), TabPicture(groups, rows, l.Gaps == TabletLayout.Scroll),
                Ui.Hint("Everything stays in this one tab. Tablets swap places, so it also works when the tab is almost full. Put new ones in a gap or right after the last one. The app stops reading a few empty slots after the last one.").At(0, 14));
            var left = Keep("tabcraft", Ui.Col(top, how.At(0, 18), Ui.Box(where, 22).At(0, 18)).At(0, 0, 8));
            return Ui.Columns(new double[] { 0, 12, 420 }, left, null, Ui.Box(draw, 22).Top()).At(28, 4, 24, 24);
        }

        static DateTime When(TabletOutcome o) { DateTime d; return DateTime.TryParse(o.When, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.Now; }

        static Brush ColorOf(TabletGroup g, int i) { return g.Name == TabletGroup.Nothing ? NothingColor : g.Name == TabletGroup.Rest ? RestColor : GroupColors[i % GroupColors.Length]; }

        static FrameworkElement TabPicture(List<TabletGroup> groups, int rows, bool scrolls)
        {
            List<TabletGroup> used = groups.Where(x => x.Count > 0).OrderBy(x => x.Start).ToList();
            List<int> between = scrolls ? TabletLayout.Between(used.Select(x => x.Count).ToArray(), used.Select(x => x.Start).ToArray()) : new List<int>();
            var g = new UniformGrid { Rows = rows, Columns = rows, Width = 376, Height = 376 };
            double gap = rows > 12 ? 1 : 2;
            for (int i = 0; i < rows * rows; i++)
            {
                int slot = i % rows * rows + i / rows; // the grid is filled row by row, the tab column by column
                int at = groups.FindIndex(x => slot >= x.Start && slot < x.Start + x.Count);
                g.Children.Add(new Border { Margin = new Thickness(gap), CornerRadius = new CornerRadius(rows > 12 ? 2 : 4), Background = at < 0 ? Ui.Bg : ColorOf(groups[at], at), Child = between.Contains(slot) ? Icons.Get(Orbs.Wisdom, rows > 12 ? 13 : 24).Center() : null });
            }
            return g;
        }

        // The result: was it better than selling them as they were?
        FrameworkElement Better(TabletOutcome o)
        {
            double more = o.More();
            string title = o.Normal <= 0 ? "Worth " + Cash(o.Worth() - o.Orbs) + " now" : Cash(Math.Abs(more)) + (more < 0 ? " less" : " better") + " than selling them as normal";
            var p = Ui.Col(Ui.Text(title, 36, null, true), Ui.Text(Many(o.Crafted, tab.List.Type + " tablet") + " in " + o.Time + ", with your prices of today", 16, Ui.Dim).At(2, 4, 0, 20));
            double most = Math.Max(1, Math.Max(o.Normal, Math.Max(o.Worth(), o.Orbs)));
            var bars = Ui.Col(Ui.Text(Many(o.Crafted, "tablet"), 18, null, true).At(0, 0, 0, 8));
            Action<string, double, Brush> bar = (name, v, color) => bars.Children.Add(Ui.Columns(new double[] { 140, 0 }, Ui.Text(name).Top().At(0, 3),
                Ui.Row(new Border { Width = Math.Max(5, 300 * v / most), Height = 28, CornerRadius = new CornerRadius(7), Background = color }, Ui.Text(Cash(v), 16, null, true).At(12, 3))).At(0, 7, 0, 7));
            if (o.Normal > 0) bar("Sold as normal", o.Normal, Ui.Quiet);
            bar("Crafted", o.Worth(), Ui.Fill);
            bar("Orbs used", o.Orbs, Ui.Amber);
            if (!string.IsNullOrEmpty(o.Note)) p.Children.Add(Ui.Text(o.Note, 15, Ui.Amber).At(2, -10, 0, 16));
            if (o.Expected > 0) bars.Children.Add(Ui.Hint("The plan expected about " + Cash(o.Expected) + ". A few good tablets decide the result, so one run can be far above or below it.").At(0, 10));
            var got = Ui.Col(Ui.Text("What you got", 18, null, true).At(0, 0, 0, 6));
            foreach (TabletGroup x in o.Groups.Where(g => g.Made > 0 && g.Name != TabletGroup.Rest))
            {
                got.Children.Add(Ui.Columns(new double[] { 0, 104 }, Ui.Columns(new double[] { 44, 0 }, Ui.Text(x.Made + " ×", 15, null, true).At(0, 3), ChipsOf(x)), Right(Ui.Text(Cash(x.Made * x.Chaos), 16, null, true))));
                got.Children.Add(ThinLine());
            }
            p.Children.Add(Ui.Columns(new double[] { 0, 18, 390 }, Ui.Box(bars, 24), null, Ui.Box(got, 24)));
            p.Children.Add(Ui.Wrap(Ui.Primary("Craft more (" + K("start") + ")", () => Start(mode != 2, mode != 1)).At(0, 0, 10), Ui.Second("Update prices", () => { last = null; Go("craft", "prices"); }).At(0, 0, 10),
                Ui.Second("Show where they are", () => { last = null; Render(); }).At(0, 0, 10), Ui.Ghost(details ? "Hide details" : "Show details", () => { details = !details; Render(); })).At(0, 20));
            if (details) p.Children.Add(Details());
            return Ui.Scroll(p.At(32, 14, 28, 30));
        }

        FrameworkElement Details()
        {
            return Ui.Box(new TextBox { Text = log.Text(logFile), IsReadOnly = true, Background = Ui.None, Foreground = Ui.Dim, BorderThickness = new Thickness(0), FontSize = 14, TextWrapping = TextWrapping.Wrap }, 20).At(0, 12);
        }

        // What the run was worth. orbs: how many of each.
        TabletOutcome Outcome(TabletConfig c, TabletRunner x, Dictionary<string, double> cost, string time)
        {
            return new TabletOutcome
            {
                When = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Time = time, Crafted = x.Crafted, Normal = x.Crafted * c.Plan.NormalWorth, Expected = x.Crafted * c.Plan.CraftWorth,
                Orbs = x.UsedBy.Sum(u => u.Value * (cost.ContainsKey(u.Key) ? cost[u.Key] : 0)), Note = x.Note, Groups = x.Groups, Rows = c.GridSize, Few = x.Few
            };
        }
    }
}
