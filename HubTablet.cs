// The tablet pages, in the order they are used: lists, good modifiers, craft and sort, prices of what came out. The plan and the comparison are side pages.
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

        // When a price was typed in, and the league: always, or only when it is not the league of now. Prices of old versions can lack both.
        string Seen(TabletPrice p, bool always = false)
        {
            if (p.Price <= 0) return "";
            DateTime d;
            string day = !DateTime.TryParseExact(p.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? "no date" : d.Date == DateTime.Now.Date ? "today" : d.Date == DateTime.Now.Date.AddDays(-1) ? "yesterday" : d.ToString(d.Year == DateTime.Now.Year || (DateTime.Now - d).TotalDays < 180 ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
            return day + (always || p.League != app.League ? ", " + (string.IsNullOrEmpty(p.League) ? "league not known" : p.League) : "");
        }

        bool IsOld(TabletPrice p) { return p.Old(app.League, DateTime.Now); }

        // For an old price that has not changed: one click gives it the date and the league of now.
        Button StillRight(string name, IEnumerable<TabletPrice> l, string text = "Still right")
        {
            List<TabletPrice> all = l.ToList();
            Button b = Ui.Raw(Ui.Text(text, 13, Ui.Ember), () =>
            {
                var was = all.Select(p => new { P = p, p.Date, p.League }).ToList();
                CommitName();
                foreach (TabletPrice p in all) Date(p);
                Changed();
                Toast("Dated today, " + app.League + ".", "Undo", () => { foreach (var w in was) { w.P.Date = w.Date; w.P.League = w.League; } Changed(); });
            }, Ui.None, Ui.Hover, Ui.Picked, 7, 22, 6);
            b.ToolTip = "The price has not changed: date it today, in this league";
            AutomationProperties.SetName(b, "Still right, " + name);
            return b;
        }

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

        TabletPlan MakePlan(TabletConfig c) { return new TabletPlan(c.List, tabMods, tabOdds, c.InChaos, OrbCost(), c.PricesOf(c.List, tabMods)); }

        // ---------- the pages ----------

        void OpenList(int at)
        {
            tab.ListAt = at; last = null; mix = null; apart = ""; seenRest = false;
            Go("craft", tab.List.Ready ? "craft" : "prices");
        }

        FrameworkElement TabletPages()
        {
            if (view == "odds") return Page(TopBar("Tablet chances", null, Link("Go to Tablets", () => Visit("tab"))), OddsPage());
            Action lists = () => Go("craft", "lists");
            int open = Spots().Count(s => !s.Ok) + (app.Currency.Tab.Set ? 0 : 1);
            if (view == "setup") return Page(TopBar("Tablet setup", null, Link(tab.List == null ? "Tablet lists" : "Back to " + tab.List.Name, () => { if (tab.List == null) lists(); else OpenList(tab.ListAt); })), Setup());
            if (view == "book" && !running) return Page(TopBar("A friend's prices", null, Link("All lists", () => { gift = null; lists(); })), gift == null ? GiftBox() : GiftPage());
            if (view == "shared" && !running) return Page(TopBar("Shared combinations", null, Link("All lists", () => { mix = null; lists(); })), SharedPage());
            if (view == "past" && !running) return Page(TopBar("Past runs", null, Right(Ui.Row(tab.List == null ? null : Link("Back to " + tab.List.Name, () => Go("craft", "found")), Link("All lists", lists)))), PastPage());
            if (tab.List == null || view == "lists" && !running)
                return Page(TopBar("Tablets", null, Right(Ui.Row(Link("Past runs", () => OpenPast("")), Link(open > 0 ? "Setup (" + open + ")" : "Setup", () => Go("craft", "setup")), Link("Tablet chances", () => Visit("odds"))))), ListsPage());
            if (oddsState == "" && (tabOdds == null || tabOdds.Old())) FetchOdds();
            if (picking == "league") return Page(TopBar(tab.List.Name, null, null), PickPage(Ui.Scroll(LeaguePanel(() => { picking = null; Changed(); }))));
            if (view != "prices" && view != "plan" && view != "found" && view != "worth") view = "craft";
            var steps = Ui.Seg(view == "plan" ? "craft" : view == "worth" ? "found" : view, v => { last = null; Go("craft", v); }, "prices", "1. Good modifiers", "craft", "2. Craft and sort", "found", "3. Price what came out").Center();
            return Page(TopBar(tab.List.Name, steps, Right(Ui.Row(running || Wide() < MenuWidth + 1100 ? null : Link("Past runs", () => OpenPast(tab.List.Type)), Link("All lists", lists)))), running ? Craft() : view == "prices" ? MarksPage() : view == "plan" ? PlanPage() : view == "found" ? FoundPage() : view == "worth" ? Better(tab.List.Last) : TabletCraft());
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
                tab.Lists.Count > 0 ? cards : null, SharedBar(), Ui.Row(Ui.Text(tab.Lists.Count > 0 ? "Start a new list" : "Start your first list", 18, null, true), Ui.Hint("Click the tablet you craft.").At(12, 2)).At(0, 4, 0, 12), types, AtLeft(Ui.Add("Add a friend's prices", OpenGift)).At(-8, 4));
            p.MaxWidth = 1500;
            return Keep("tablists", p.At(28, 10, 24, 24));
        }

        FrameworkElement ListCard(int at)
        {
            TabletList l = tab.Lists[at];
            TabletPrice best = l.Prices.OrderByDescending(p => tab.InChaos(p)).FirstOrDefault();
            int old = l.Prices.Count(p => p.Old(app.League, DateTime.Now));
            int before = l.Prices.Count(p => p.Price > 0 && p.League != app.League);
            string state = old > 0 ? Many(before > 0 ? before : old, "price") + ((before > 0 ? before : old) == 1 ? " is" : " are") + (before > 0 ? " from another league. Check them again." : " older than a week.")
                : l.Last != null && l.Last.Crafted > 0 ? "Last run: " + Many(l.Last.Crafted, "tablet") + (l.Last.Normal > 0 ? ", " + Cash(Math.Abs(l.Last.More()), l) + (l.Last.More() < 0 ? " less" : " more") + " than selling them as they were." : ".")
                : !l.Ready ? "No good modifiers marked yet." : "Not crafted yet.";
            // the whole card opens the list; the small buttons lie on top, because a button inside a button is hard to hit
            Border open = new Border { Background = at == tab.ListAt ? Ui.Main : Ui.Picked, CornerRadius = new CornerRadius(12), Padding = new Thickness(24, 11, 24, 11), Margin = new Thickness(16, 0, 0, 0), Child = Ui.Text("Open", 16, Brushes.White, true), VerticalAlignment = VerticalAlignment.Bottom };
            var words = Ui.Col(Cut(Ui.Text(l.Name, 24, null, true)), Cut(Ui.Text((l.Name.StartsWith(l.Type) ? "" : l.Type + ", ") + (best == null ? Many(l.Marks.Count, "good modifier") : Many(l.Prices.Count, "price") + ", best " + SayPrice(best)), 16, NameInk)),
                Ui.Text(state, 14, old > 0 ? Ui.Amber : l.Last != null && l.Last.Crafted > 0 && l.Last.More() > 0 ? Green : Ui.Dim).At(0, 6));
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
            var small = Ui.Row(Ui.Icon(ShareIcon, "Share the prices of " + l.Name, () => ShareBook(l), NameInk), copyIt.At(2), binIt.At(2));
            small.HorizontalAlignment = HorizontalAlignment.Left; small.VerticalAlignment = VerticalAlignment.Top;
            var both = new Grid();
            both.Children.Add(card); both.Children.Add(small.At(14, 14));
            return both.At(9, 0, 9, 18);
        }

        // ---------- 1. good modifiers ----------

        bool alone = true;  // step 1 shows prices of single modifiers instead of the chances
        readonly List<Action> aloneCells = new List<Action>(); // show the price again after typing. The page itself stays, or the next click would get lost
        string asked = "";  // the modifier whose price field is open
        string apart = "";  // the modifier whose high rolls are being set
        static readonly Brush TopInk = Ui.Hex("#efb955"), GoodInk = Ui.Hex("#86d69a"), WithInk = Ui.Hex("#b7a6e8");
        static Brush LevelInk(int level) { return level == TabletMark.Top ? TopInk : level == TabletMark.Good ? GoodInk : level == TabletMark.With ? WithInk : Ui.Quiet; }
        static string LevelName(int level) { return level == TabletMark.Top ? "Top" : level == TabletMark.Good ? "Good" : "With others"; }

        FrameworkElement MarksPage()
        {
            var all = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            Action fill = null;
            fill = () => all.Content = Marks(fill);
            fill();
            return Ui.Box(all, 22).At(28, 4, 24, 24);
        }

        FrameworkElement Marks(Action all)
        {
            TabletList l = tab.List;
            if (mix != null) return MixPage(all);
            aloneCells.Clear();
            var g = new DockPanel();
            Func<int, string, FrameworkElement> say = (level, what) => Ui.Row(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = LevelInk(level), VerticalAlignment = VerticalAlignment.Center }.At(0, 1, 7),
                Ui.Text(LevelName(level), 14, LevelInk(level), true), Ui.Hint(what).At(6, 0, 22));
            var name = Ui.Input(l.Name, s => { if (s.Trim().Length > 0) l.Name = s.Trim(); }, 16, true);
            AutomationProperties.SetName(name, "Name of the list");
            name.ToolTip = "The name of this list. Click to change it"; name.Width = 190; name.TextAlignment = TextAlignment.Right; name.VerticalAlignment = VerticalAlignment.Top;
            var head = Ui.Col(Ui.Split(Ui.Col(Ui.Text("Mark what sells", 20, null, true), Ui.Hint("One click each, no combinations. The app finds those after crafting.")), name),
                Ui.Wrap(say(TabletMark.Top, "sells well alone"), say(TabletMark.Good, "worth more together"), say(TabletMark.With, "counts when a Top or Good one is there")).At(0, 10, 0, 12));
            var column = Ui.Seg(alone ? 1 : 0, v => { alone = v == 1; asked = ""; all(); }, 1, "Price alone", 0, "Chance");
            column.VerticalAlignment = VerticalAlignment.Center;
            column.ToolTip = "What the column next to the dots shows";
            var legend = head.Children[1]; head.Children.RemoveAt(1);
            head.Children.Add(Ui.Split((FrameworkElement)legend, column));
            if (alone) head.Children.Add(Ui.Row(Ui.Line(SearchIcon, 16, Ui.Ink).At(0, 1, 6), Ui.Text("What does one modifier sell for alone, on a magic tablet? Click its magnifier, then type the price.", 14), Ui.Row(Ui.Text("Green", 14, GoodInk, true), Ui.Hint("is more than a normal tablet.").At(5)).At(12)).At(0, 0, 0, 10));
            int saved = tab.PricesOf(l, tabMods).Count, shared = saved - l.Prices.Count;
            Button ok = Ui.Primary("Craft with these", () => { if (!l.Ready && shared == 0) { Toast("Mark at least one modifier as Top or Good first.", null, null); return; } Save(); Go("craft", "craft"); });
            ok.Opacity = l.Ready || shared > 0 ? 1 : 0.5;
            var links = Ui.Row(saved > 0 ? Link(Many(saved, "saved price") + (l.Prices.Any(IsOld) ? " (" + l.Prices.Count(IsOld) + " old)" : ""), () => { Save(); Go("craft", "plan"); }) : null, Link("Share", () => ShareBook(l)), LeagueLink());
            links.Children.Insert(0, Ui.Add("Add a combination", StartMix).At(0, 0, 14));
            links.VerticalAlignment = VerticalAlignment.Center;
            var foot = Ui.Split(links.At(-10), ok).At(0, 12);
            // the same prices as "To compare with" in step 3
            Action seen = () => { Save(); foreach (Action a in aloneCells) a(); };
            List<TabletPrice> oldBase = new[] { l.Normal, l.Magic, l.Nothing }.Where(IsOld).ToList();
            var title = Ui.Col(Ui.Text("Base prices", 15, null, true), oldBase.Count > 0 ? (UIElement)StillRight("base prices", oldBase, "Old, still right?").At(-6, 0) : Ui.Text("lowest, " + tab.MinUses + " uses", 12, Ui.Dim));
            title.VerticalAlignment = VerticalAlignment.Center;
            var floor = Ui.Row(title.At(0, 0, 18), Floor("Normal tablet", l.Normal, "normal", seen), Floor("Magic tablet", l.Magic, "magic", seen), Floor("Rare tablet", l.Nothing, "rare", seen));
            var floors = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 3, 10, 3), Margin = new Thickness(0, 10, 0, 0), Child = floor };
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); DockPanel.SetDock(floors, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot); g.Children.Add(floors);
            // three short columns, so everything is seen at once
            List<TabletMod> mods = tabMods.For(l.Type);
            List<TabletMod> own = mods.Where(m => !m.IsPrefix && !m.Types.Contains("Any")).ToList(), any = mods.Where(m => !m.IsPrefix && m.Types.Contains("Any")).ToList();
            var cols = new List<UIElement> { MarkSide("Prefix", mods.Where(m => m.IsPrefix), true, all), null };
            if (own.Count > 0) { cols.Add(MarkSide("Suffix, only " + l.Type, own, false, all)); cols.Add(null); }
            cols.Add(MarkSide(own.Count > 0 ? "Suffix, any tablet" : "Suffix", any, false, all));
            g.Children.Add(Keep("ticks", Ui.Columns(own.Count > 0 ? new double[] { 0, 18, 0, 18, 0 } : new double[] { 0, 18, 0 }, cols.ToArray()).At(0, 0, 4)));
            return g;
        }

        // ---------- a combination by hand ----------

        TabletPrice mix; // the one that is being put together, null = none

        void StartMix() { CommitName(); mix = new TabletPrice { ByHand = true, Coin = tab.PriceIn }; mixAll = false; mixFrom = null; Save(); Go("craft", "prices"); }

        // The same lists, but a click on a line takes the modifier. No marks here.
        FrameworkElement MixPage(Action all)
        {
            TabletList l = tab.List;
            bool only = view == "shared", every = only || mixAll && mix.Mods.All(w => tabMods.Get(w.Mod).General); // for every tablet type
            var g = new DockPanel();
            var head = Ui.Col(Ui.Text(only ? "Add a combination for every tablet" : "Add a combination", 20, null, true), Ui.Hint(mixFrom != null ? "These are the modifiers of your tablet. Click one to take it out, type the price, and the app remembers it for every run. They need no marks." : "Click the modifiers that sell well together, up to 4. They need no marks: a tablet with all of them counts when your price is above a normal tablet.")).At(0, 0, 0, 12);
            var chips = new WrapPanel();
            foreach (WantedMod x in mix.Mods)
            {
                WantedMod w = x; TabletMod m = tabMods.Get(w.Mod);
                var parts = Ui.Row(Ui.Text(m.Short, 15, null, true).At(0, 7, 8));
                if (m.HasRange)
                {
                    TextBox least = Ui.Input(w.Min > 0 ? w.Min.ToString() : "", s => { int v; int.TryParse(s.Trim(), out v); w.Min = Math.Max(0, Math.Min(m.Highest, v)); }, 14, false, Ui.Bg);
                    least.Width = 46; least.MaxLength = 3; least.TextAlignment = TextAlignment.Center;
                    least.ToolTip = "Leave it empty for any roll, " + m.Lowest + "-" + m.Highest;
                    AutomationProperties.SetName(least, "Lowest roll of " + m.Short);
                    parts.Children.Add(Ui.Hint("lowest roll").At(0, 8, 6)); parts.Children.Add(least);
                }
                Button off = Ui.Raw(Ui.Line("M7 7l10 10M17 7l-10 10", 14, Ui.Dim), () => { mix.Mods.Remove(w); all(); }, Ui.None, Ui.Hover, Ui.Picked, 8, 28, 6);
                off.VerticalAlignment = VerticalAlignment.Center; off.ToolTip = "Take it out";
                AutomationProperties.SetName(off, "Take out " + m.Short);
                parts.Children.Add(off.At(4));
                chips.Children.Add(new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 3, 5, 3), Margin = new Thickness(0, 4, 8, 4), Child = parts, ToolTip = m.Text });
            }
            bool enough = mix.Mods.Count >= 1;
            if (!enough) chips.Children.Add(Ui.Text("Nothing picked yet", 15, Ui.Dim).At(2, 12, 0, 11));
            Button look = Ui.Raw(Ui.Row(Ui.Line(SearchIcon, 15, Ui.Dim).At(0, 1, 6), Ui.Text("Trade search", 15)), () => CheckPrice(mix.Mods.ToList(), mix.Magic ? "magic" : "rare", every ? "" : null), Ui.Hover, Ui.Picked, Ui.Picked, 9, 36, 11);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            Button ok = null;
            Action can = () => ok.Opacity = enough && mix.Price > 0 ? 1 : 0.5;
            FrameworkElement price = PriceField(look, "combination", mix, () => can(), () => { });
            price.Width = 268; price.HorizontalAlignment = HorizontalAlignment.Left;
            ok = Ui.Primary("Add it", () =>
            {
                if (!enough || mix.Price <= 0) { Toast(enough ? "Type its price first." : "Pick its modifiers first.", null, null); return; }
                TabletPrice p = mix; mix = null;
                tab.PriceIn = p.Coin; Date(p);
                if (every)
                {
                    tab.Share(p); MixDone(Render);
                    Toast("Added. It counts on every tablet type from now on.", only ? null : "Shared combinations", () => { Save(); Go("craft", "shared"); });
                    return;
                }
                l.Put(p); MixDone(all);
                bool pays = l.Normal.Price <= 0 || tab.InChaos(p) > tab.InChaos(l.Normal);
                Toast(pays ? "Added. A tablet with this combination counts as good from now on." : "Added, but its price is not above a normal tablet. So it only counts when its modifiers are marked.", "Saved prices", () => { Save(); Go("craft", "plan"); });
            });
            can();
            FrameworkElement where = only ? null : Ui.Seg(every ? 1 : 0, v => { if (v == 1 && mix.Mods.Any(w => !tabMods.Get(w.Mod).General)) Toast("One of these is only on " + l.Type + " tablets, so the others can't have this combination.", null, null); else mixAll = v == 1; all(); }, 0, "Only " + l.Type, 1, "Every tablet");
            if (where != null) where.VerticalAlignment = VerticalAlignment.Center;
            var line = Ui.Split(where == null ? price : Ui.Row(price, where.At(14)), Ui.Row(Ui.Ghost("Cancel", () => { mix = null; MixDone(all); }).At(0, 0, 8), ok));
            var foot = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 8, 12, 10), Margin = new Thickness(0, 10, 0, 0), Child = Ui.Col(chips, line.At(0, 4, 0, 0)) };
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot);
            List<TabletMod> mods = only ? tabMods.All.Where(m => m.General).ToList() : tabMods.For(l.Type);
            List<TabletMod> own = mods.Where(m => !m.IsPrefix && !m.Types.Contains("Any")).ToList(), any = mods.Where(m => !m.IsPrefix && m.Types.Contains("Any")).ToList();
            var cols = new List<UIElement> { MixSide("Prefix", mods.Where(m => m.IsPrefix), true, all), null };
            if (own.Count > 0) { cols.Add(MixSide("Suffix, only " + (l == null ? "" : l.Type), own, false, all)); cols.Add(null); }
            cols.Add(MixSide(own.Count > 0 ? "Suffix, any tablet" : "Suffix", any, false, all));
            g.Children.Add(Keep("ticks", Ui.Columns(own.Count > 0 ? new double[] { 0, 18, 0, 18, 0 } : new double[] { 0, 18, 0 }, cols.ToArray()).At(0, 0, 4)));
            return g;
        }

        FrameworkElement MixSide(string title, IEnumerable<TabletMod> mods, bool prefix, Action all)
        {
            double total = tabOdds == null ? 0 : tabOdds.Total(tabMods, tab.List == null ? TabletMods.Types[0] : tab.List.Type, prefix);
            var p = Ui.Col(Cut(Ui.Text(title, 14, SideColor(prefix), true)).At(8, 0, 4, 5));
            foreach (TabletMod x in mods.OrderByDescending(m => total > 0 ? tabOdds.Weight(m) : 0))
            {
                TabletMod m = x;
                bool on = mix.Mods.Any(w => w.Mod == m.Text);
                TextBlock word = Ui.Text(m.Short, 14, null, on), range = Ui.Text(m.HasRange ? m.Lowest + "-" + m.Highest + (m.Text.Contains(")%") ? "%" : "") : "", 12, Ui.Dim);
                word.TextWrapping = range.TextWrapping = TextWrapping.NoWrap;
                var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = on ? Ui.Picked : Ui.None, BorderBrush = on ? Ui.Ember : Ui.Quiet, BorderThickness = new Thickness(1.5), Child = on ? Ui.Line("M5 12l5 5 9-10", 13, Ui.Ink) : null, VerticalAlignment = VerticalAlignment.Center };
                Button b = Ui.Raw(Ui.Row(box, word.At(10), range.At(7, 2)), () =>
                {
                    if (on) mix.Mods.RemoveAll(w => w.Mod == m.Text);
                    else
                    {
                        var w = new WantedMod { Mod = m.Text };
                        mix.Mods.Add(w);
                        string problem = mix.Problem(tabMods);
                        if (problem.Length > 0) { mix.Mods.Remove(w); Toast(problem, null, null); return; }
                    }
                    all();
                }, on ? ChipBack : Ui.None, Ui.Raised, Ui.Hover, 8, 28, 8);
                b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.ToolTip = m.Text;
                AutomationProperties.SetName(b, "Pick " + m.Short);
                p.Children.Add(b.At(0, 0, 0, 1));
            }
            return p;
        }

        FrameworkElement Floor(string name, TabletPrice p, string rarity, Action ended)
        {
            Button look = Ui.Raw(Ui.Row(Ui.Line(SearchIcon, 15, Ui.Dim).At(0, 1, 6), Ui.Text(name, 15)), () => CheckPrice(new List<WantedMod>(), rarity), Ui.Hover, Ui.Picked, Ui.Picked, 9, 36, 11);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            look.ToolTip = "Trade search: " + tab.List.Type + ", " + rarity + ", at least " + tab.MinUses + " uses";
            AutomationProperties.SetName(look, "Trade search, " + name);
            FrameworkElement field = PriceField(look, name, p, null, ended);
            field.Width = 268; field.Margin = new Thickness(0, 5, 14, 5);
            return field;
        }

        // The upper half of the range, so the price is one of a tablet worth selling.
        static WantedMod UpperHalf(TabletMod m) { return new WantedMod { Mod = m.Text, Min = m.HasRange ? (int)Math.Ceiling((m.Lowest + m.Highest) / 2.0) : 0 }; }

        // A magnifier, or the price that was found. The first click also opens the trade search.
        FrameworkElement AlonePrice(TabletMod m, Action all)
        {
            TabletList l = tab.List;
            var what = new ContentControl { Focusable = false };
            Button b = Ui.Raw(what, () => { TabletPrice now = l.AloneOf(m.Text); bool open = asked == m.Text; asked = open ? "" : m.Text; all(); if (!open && (now == null || now.Price <= 0)) CheckPrice(new List<WantedMod> { UpperHalf(m) }, "magic"); }, asked == m.Text ? Ui.Picked : Ui.None, Ui.Hover, Ui.Picked, 7, 24, 3);
            b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center;
            Action show = () =>
            {
            TabletPrice p = l.AloneOf(m.Text);
            bool has = p != null && p.Price > 0;
            double normal = l.Normal.Price > 0 ? tab.InChaos(l.Normal) : 0;
            Brush ink = !has ? Ui.Dim : IsOld(p) ? Ui.Amber : normal <= 0 ? Ui.Ink : tab.InChaos(p) > normal ? GoodInk : Ui.Dim;
            what.Content = has ? (FrameworkElement)Ui.Row(Ui.Text(Num(p.Price), 13, ink, true), Icons.Get(p.Coin, 16).At(2)) : Ui.Line(SearchIcon, 15, Ui.Dim);
            b.ToolTip = has ? SayPrice(p) + " alone on a magic tablet" + (IsOld(p) ? ", an old price" : normal > 0 ? (tab.InChaos(p) > normal ? ", more than a normal one" : ", not more than a normal one") : "") + ". " + Seen(p, true) : "Search for a magic tablet with only this";
            };
            show(); aloneCells.Add(show);
            AutomationProperties.SetName(b, "Price alone, " + m.Short);
            return b;
        }

        FrameworkElement AloneField(TabletMod m, Action all)
        {
            TabletList l = tab.List;
            WantedMod w = UpperHalf(m);
            TabletPrice p = l.AloneOf(m.Text) ?? new TabletPrice { Magic = true, Coin = tab.PriceIn, Mods = { w } };
            Button look = Ui.Raw(Ui.Text("Trade search", 14), () => CheckPrice(new List<WantedMod> { w }, "magic"), Ui.Hover, Ui.Picked, Ui.Picked, 9, 32, 10);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            Action keep = () => { l.Alone.RemoveAll(x => x.Mods.Count == 0 || x.Mods[0].Mod == m.Text); if (p.Price > 0) { l.Alone.Add(p); tab.PriceIn = p.Coin; } Save(); };
            FrameworkElement field = PriceField(look, m.Short + " alone", p, keep, () => { foreach (Action a in aloneCells) a(); });
            // back from the browser the price can be typed at once
            if (p.Price <= 0) field.Loaded += delegate { TextBox box = Inside<TextBox>(field).FirstOrDefault(); if (box != null) box.Focus(); };
            return Ui.Col(Ui.Hint("Magic, " + tab.MinUses + " uses" + (w.Min > 0 ? ", roll " + w.Min + " or more" : "")), field, p.Price > 0 ? Ui.Wrap(Ui.Text(Seen(p, true), 13, IsOld(p) ? Ui.Amber : Ui.Dim).At(0, 2), IsOld(p) ? StillRight(m.Short + " alone", new[] { p }).At(4) : null) : null).At(0, 4, 4, 6);
        }

        static Button AtLeft(Button b) { b.HorizontalAlignment = HorizontalAlignment.Left; return b; }
        Button LeagueLink() { return Link("League: " + (app.League.Length > 0 ? app.League : "not chosen"), () => { picking = "league"; Render(); }); }

        FrameworkElement MarkSide(string title, IEnumerable<TabletMod> mods, bool prefix, Action all)
        {
            TabletList l = tab.List;
            double total = tabOdds == null ? 0 : tabOdds.Total(tabMods, l.Type, prefix);
            double[] cols = { 0, 50, 28, 28, 28 };
            var heads = new List<UIElement> { Cut(Ui.Text(title, 14, SideColor(prefix), true)), alone ? Right(Ui.Text("alone", 12, Ui.Quiet)).At(0, 0, 6) : total > 0 ? Right(Ui.Text("chance", 12, Ui.Quiet)).At(0, 0, 6) : null };
            foreach (int level in new[] { 3, 2, 1 }) heads.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = LevelInk(level), ToolTip = LevelName(level), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
            var p = Ui.Col(Ui.Columns(cols, heads.ToArray()).At(8, 0, 4, 5));
            foreach (TabletMod x in mods.OrderByDescending(m => total > 0 ? tabOdds.Weight(m) : 0))
            {
                TabletMod m = x;
                TabletMark mark = l.Marks.FirstOrDefault(k => k.Mod == m.Text);
                int now = mark == null ? 0 : mark.Level;
                TextBlock word = Ui.Text(m.Short, 14, now > 0 ? LevelInk(now) : null, now > 0);
                word.TextWrapping = TextWrapping.NoWrap; word.TextTrimming = TextTrimming.CharacterEllipsis; word.VerticalAlignment = VerticalAlignment.Center;
                // a range that does not fit goes to a second line, which is cut off
                var name = new WrapPanel { Height = 24, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(word.At(0, 2));
                string unit = m.Text.Contains(")%") ? "%" : "";
                if (m.HasRange && mark == null) { TextBlock range = Ui.Text(m.Lowest + "-" + m.Highest + unit, 12, Ui.Dim).At(7, 4); range.TextWrapping = TextWrapping.NoWrap; name.Children.Add(range); }
                if (m.HasRange && mark != null)
                {
                    Button rolls = Ui.Raw(Ui.Text(mark.High > 0 ? "split at " + mark.High + unit : m.Lowest + "-" + m.Highest + unit, 12, mark.High > 0 ? Ui.Ink : Ui.Dim), () => { apart = apart == m.Text ? "" : m.Text; all(); }, apart == m.Text ? Ui.Picked : Ui.Hover, Ui.Picked, Ui.Picked, 6, 22, 6);
                    rolls.ToolTip = "Split low and high rolls into two groups, each with its own price";
                    AutomationProperties.SetName(rolls, "High rolls of " + m.Short);
                    name.Children.Add(rolls.At(7, 1));
                }
                var cells = new List<UIElement> { name, alone ? AlonePrice(m, all) : total > 0 ? Right(Ui.Text(Percent(tabOdds.Weight(m) / total), 12, Ui.Quiet)).At(0, 0, 6) : null };
                foreach (int y in new[] { 3, 2, 1 })
                {
                    int level = y; bool on = now == level;
                    Button b = Ui.Raw(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = on ? LevelInk(level) : Ui.None, BorderBrush = on ? LevelInk(level) : Ui.Quiet, BorderThickness = new Thickness(1.5) }, () => { l.Mark(m.Text, level); if (l.LevelOf(m.Text) == 0 && apart == m.Text) apart = ""; all(); }, Ui.None, Ui.Hover, Ui.Picked, 8, 26, 0);
                    b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Center;
                    b.ToolTip = LevelName(level) + ": " + m.Text;
                    AutomationProperties.SetName(b, m.Short + ": " + LevelName(level) + (on ? ", marked" : ""));
                    cells.Add(b);
                }
                var row = Ui.Columns(cols, cells.ToArray());
                FrameworkElement body = row;
                if (apart == m.Text && mark != null)
                {
                    Func<int, int, string> from = (a, b) => (a == b ? "" : a + "-") + b + unit;
                    Func<int, string> words = v => v <= m.Lowest ? "One group for all rolls. Drag to split high rolls off." : "Two groups: " + from(m.Lowest, v - 1) + " and " + from(v, m.Highest) + ". Both count, each has its own price.";
                    TextBlock least = Ui.Text(words(mark.High), 12, Ui.Dim);
                    body = Ui.Col(row, new Bar("High rolls of " + m.Short, m.Lowest, m.Highest, 1, Math.Max(m.Lowest, mark.High), v => { mark.High = v <= m.Lowest ? 0 : v; least.Text = words(v); }).At(0, 0, 8), least.At(0, 0, 0, 6));
                }
                if (alone && asked == m.Text) body = Ui.Col(body, AloneField(m, all));
                // the short names are ours, so the words of the game show anywhere on the line
                var whole = new Border { Background = now > 0 ? ChipBack : Ui.None, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 1, 4, 1), Margin = new Thickness(0, 0, 0, 1), Child = body, ToolTip = m.Text };
                whole.MouseEnter += (o, e) => whole.Background = now > 0 ? Ui.Hover : Ui.Raised;
                whole.MouseLeave += (o, e) => whole.Background = now > 0 ? ChipBack : Ui.None;
                p.Children.Add(whole);
            }
            return p;
        }

        FrameworkElement Compare(string name, string hint, TabletPrice p, string rarity, Action changed)
        {
            var look = Ui.Raw(Ui.Text("Trade search", 14, Ui.Ember), () => CheckPrice(new List<WantedMod>(), rarity), Ui.None, Ui.Raised, Ui.Hover, 8, 26, 4);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            look.ToolTip = hint;
            return PriceField(Ui.Col(Ui.Text(name), look.At(-4)), name, p, null, changed);
        }

        bool whyMarks;                                       // the reasons for the proposed marks are open
        readonly HashSet<string> leftOut = new HashSet<string>(); // proposals the player does not want
        readonly HashSet<string> takenIn = new HashSet<string>(); // and uncertain ones the player does want

        // Below the list: better marks learned from the prices, and what the tablets were worth before and now.
        FrameworkElement FoundFoot(TabletPlan plan0, List<Action<TabletPlan>> says)
        {
            TabletList l = tab.List;
            var advice = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var total = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            Action<TabletPlan> fill = null;
            fill = plan => { advice.Content = MarkAdvice(plan, () => fill(MakePlan(tab))); total.Content = TotalLine(plan.Total(l.Last), l); };
            says.Add(fill);
            fill(plan0);
            TabletTotal t = plan0.Total(l.Last);
            FrameworkElement was = null;
            if (!t.Counted)
            {
                // the app did not see the start of this one, so the player says it. Only the two that are not normal, the rest follows
                Func<string, int, Action<int>, FrameworkElement> field = (name, now, set) =>
                {
                    TextBox b = Ui.Input(now > 0 ? now.ToString() : "0", s => { int v; int.TryParse(s.Trim(), out v); set(Math.Max(0, Math.Min(576, v))); total.Content = TotalLine(MakePlan(tab).Total(l.Last), l); }, 14, false);
                    b.Width = 48; b.MaxLength = 3; b.TextAlignment = TextAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center;
                    b.LostFocus += delegate { Save(); };
                    AutomationProperties.SetName(b, "How many were " + name);
                    TextBlock w = Ui.Text(name, 14, Ui.Dim); w.VerticalAlignment = VerticalAlignment.Center;
                    return Ui.Row(b, w.At(6, 0, 14));
                };
                TextBlock ask = Ui.Text("Before crafting, how many were", 14, Ui.Dim); ask.VerticalAlignment = VerticalAlignment.Center;
                was = Ui.Row(ask.At(0, 0, 10), field("magic", l.Last.WasMagic, v => l.Last.WasMagic = v), field("rare", l.Last.WasRare, v => l.Last.WasRare = v));
                was.ToolTip = "This run was sorted only, or is from before version 1.26. The app counts them by itself in the next crafting run.";
            }
            return Ui.Col(advice, new Border { Background = Ui.Bg, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 10, 0, 0), Child = Ui.Col(total, was == null ? null : was.At(0, 8, 0, 0)) });
        }

        // Start, orbs, now, and the difference.
        FrameworkElement TotalLine(TabletTotal t, TabletList l)
        {
            if (t.Crafted) { l.Last.Normal = t.Start; l.Last.Now = t.Now; }
            Func<string, string, string, FrameworkElement> number = (name, value, hint) => { var c = Ui.Col(Ui.Text(name, 13, Ui.Dim), Ui.Text(value, 20, null, true), Ui.Text(hint, 12, Ui.Dim)); return c; };
            string start = string.Join(", ", new[] { new { N = t.Normal, S = "normal" }, new { N = t.Magic, S = "magic" }, new { N = t.Rare, S = "rare" } }.Where(x => x.N > 0).Select(x => x.N + " " + x.S).ToArray());
            var missing = new List<string>();
            if (t.Normal > 0 && l.Normal.Price <= 0) missing.Add("a normal tablet");
            if (t.Magic > 0 && l.Magic.Price <= 0) missing.Add("a magic one");
            if (l.Nothing.Price <= 0) missing.Add("a rare one with nothing good");
            bool ready = !(t.Normal > 0 && l.Normal.Price <= 0 || t.Magic > 0 && l.Magic.Price <= 0 || t.Rare > 0 && l.Nothing.Price <= 0);
            string at = t.Open > 0 || l.Nothing.Price <= 0 ? "at least " : "";
            TextBlock big = Ui.Text(!ready ? "?" : (t.More < 0 ? "- " : "+ ") + Cash(Math.Abs(t.More)), 20, !ready ? Ui.Dim : t.More < 0 ? Ui.Amber : GoodInk, true), under = Ui.Text(t.Crafted ? "after the orbs" : "without the orbs", 12, Ui.Dim);
            AutomationProperties.SetName(big, "Difference"); big.TextWrapping = TextWrapping.NoWrap;
            big.HorizontalAlignment = under.HorizontalAlignment = HorizontalAlignment.Right;
            var line = Ui.Columns(new double[] { 0, 0, t.Crafted ? 100 : 1, 170 }, number("At the start", ready ? Cash(t.Start) : "?", start), number("Now", at + Cash(t.Now), t.Open > 0 ? Many(t.Open, "good one") + " without a price" : "with your prices"),
                t.Crafted ? number("Orbs", Cash(t.Orbs), "used") : new Border(), Ui.Col(Ui.Text("Difference", 13, Ui.Dim).At(0, 0, 0, 0), big, under));
            ((FrameworkElement)((Panel)line.Children[3]).Children[0]).HorizontalAlignment = HorizontalAlignment.Right;
            return missing.Count == 0 ? line : (FrameworkElement)Ui.Col(line, Ui.Text("Type the price of " + string.Join(" and ", missing.ToArray()) + " on the right to complete it.", 13, Ui.Amber).At(0, 6, 0, 0));
        }

        // One line with a button. The reasons open on request, each one can be left out.
        FrameworkElement MarkAdvice(TabletPlan plan, Action again)
        {
            TabletList l = tab.List;
            List<TabletAdvice> all = plan.Advice(l.Last.Read(l.Type, tabMods).Where(t => t.Finished).Select(t => t.Item), p => !p.Old(app.League, DateTime.Now));
            Func<TabletAdvice, string> key = a => l.Name + "|" + a.Mod + "|" + a.To;
            Func<TabletAdvice, bool> on = a => a.Few ? takenIn.Contains(key(a)) : !leftOut.Contains(key(a));
            if (all.Count == 0) return null;
            List<TabletAdvice> use = all.Where(on).ToList();
            Button ok = Ui.Second(use.Count == 1 ? "Change this mark" : "Change " + use.Count + " marks", () =>
            {
                List<TabletMark> was = l.Marks.Select(m => new TabletMark { Mod = m.Mod, Level = m.Level, High = m.High }).ToList();
                CommitName();
                foreach (TabletAdvice a in use) l.Marks.First(m => m.Mod == a.Mod).Level = a.To;
                whyMarks = false; Save(); Render();
                Toast("Marks changed and the list grouped again. \"Sort the tab again\" does the same in the game.", "Undo", () => { l.Marks = was; Save(); Render(); });
            });
            ok.IsEnabled = use.Count > 0; ok.Opacity = use.Count > 0 ? 1 : 0.5; ok.VerticalAlignment = VerticalAlignment.Center;
            Button why = Link(whyMarks ? "Hide" : "Why?", () => { whyMarks = !whyMarks; again(); });
            why.VerticalAlignment = VerticalAlignment.Center;
            string few = all.All(a => a.Few) ? " may fit better, but it is based on very few tablets" : " would fit better";
            TextBlock say = Ui.Text("Your prices say: " + Many(all.Count, "other mark") + few, 15, null, true);
            say.VerticalAlignment = VerticalAlignment.Center;
            var p2 = Ui.Col(Ui.Split(say, Ui.Row(why, ok.At(6))));
            if (whyMarks)
            {
                var reasons = Ui.Col();
                foreach (TabletAdvice x in all)
                {
                    TabletAdvice a = x; bool yes = on(a);
                    TabletMod m = tabMods.Get(a.Mod);
                    string text = a.Magic ? "A magic tablet with only this sells for " + SayPrice(l.AloneOf(a.Mod)) + ", more than a normal one." : a.To == TabletMark.Top ? "Sells above a normal tablet without any other good modifier."
                        : a.Alone ? "Alone it sells below a normal tablet." : a.Pay == 0 ? (a.Lose == 1 ? "Its only priced combination" : "All " + a.Lose + " priced combinations") + " without a Top modifier: below a normal tablet."
                        : a.Lose + " of " + (a.Lose + a.Pay) + " priced combinations without a Top modifier: below a normal tablet. The one that pays stays good.".Replace("The one that pays stays", a.Pay == 1 ? "The one that pays stays" : "Those that pay stay");
                    if (a.Few) text += " Seen in " + (a.Tablets == 0 ? "none of these tablets" : Many(a.Tablets, "tablet")) + " only, so not sure.";
                    Button box = Ui.Raw(Ui.Row(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = yes ? Ui.Picked : Ui.None, BorderBrush = yes ? Ui.Ember : Ui.Quiet, BorderThickness = new Thickness(1.5), Child = yes ? Ui.Line("M5 12l5 5 9-10", 13, Ui.Ink) : null, VerticalAlignment = VerticalAlignment.Center },
                        Ui.Text(m.Short, 14, null, true).At(10), Ui.Text(LevelName(a.From), 14, LevelInk(a.From)).At(10), Ui.Line("M5 12h14M13 6l6 6-6 6", 13, Ui.Dim).At(6, 0, 6), Ui.Text(LevelName(a.To), 14, LevelInk(a.To), true)),
                        () => { HashSet<string> set = a.Few ? takenIn : leftOut; if (!set.Remove(key(a))) set.Add(key(a)); again(); }, Ui.None, Ui.Raised, Ui.Hover, 8, 28, 4);
                    box.HorizontalAlignment = HorizontalAlignment.Left; box.ToolTip = m.Text;
                    AutomationProperties.SetName(box, m.Short + " to " + LevelName(a.To) + (yes ? ", chosen" : ""));
                    reasons.Children.Add(Ui.Col(box, Ui.Hint(text).At(32, 0, 0, 6)));
                }
                p2.Children.Add(new ScrollViewer { MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = reasons }.At(0, 6, 0, 0));
            }
            return new Border { Background = Ui.Bg, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 7, 8, 7), Margin = new Thickness(0, 10, 0, 0), Child = p2 };
        }

        // ---------- 3. price what came out ----------

        class Came { public TabletKind Kind; public List<TabletSeen> All = new List<TabletSeen>(); public Brush Color; }

        bool seenRest; // also the groups with one good modifier and no price

        bool asInTab;  // CameOut found them in the order of the tab

        // The tablets of the last run, grouped by the marks and prices of now.
        List<Came> CameOut(TabletPlan plan)
        {
            TabletList l = tab.List;
            if (l.Last == null) return new List<Came>();
            List<TabletSeen> seen = l.Last.Read(l.Type, tabMods).Where(t => t.Finished).ToList();
            var by = seen.GroupBy(t => plan.Kind(t.Item)).ToDictionary(x => x.Key, x => x.ToList());
            // as they lie in the tab, so the list and the tab can be read side by side, also when new prices would change the order.
            // Tablets that were never sorted, or got other marks since then, lie all over the place: then the best comes first
            List<TabletKind> lie = seen.OrderBy(t => t.Slot).Select(t => plan.Kind(t.Item)).ToList();
            int pieces = lie.Where((k, n) => n == 0 || lie[n - 1] != k).Count();
            asInTab = pieces - by.Count <= Math.Max(2, by.Count / 4);
            return (asInTab ? lie.Distinct().OrderBy(k => k.Good ? 0 : 1).ToList() : plan.InOrder(by.Keys)).Select((k, i) => new Came { Kind = k, All = by[k], Color = k.Good ? GroupColors[i % GroupColors.Length] : NothingColor }).ToList();
        }

        FrameworkElement FoundPage()
        {
            TabletList l = tab.List;
            TabletPlan plan = MakePlan(tab);
            List<Came> all = CameOut(plan), good = all.Where(x => x.Kind.Good).ToList();
            if (all.Count == 0)
                return Ui.Col(Ui.Text("Nothing to price yet", 28, null, true).Center(), Ui.Text("Craft some tablets first. Then every combination you really have is listed here, the best first.", 16, Ui.Dim).Center().At(0, 8, 0, 20),
                    Ui.Primary(l.Ready ? "Craft and sort" : "Mark good modifiers", () => Go("craft", l.Ready ? "craft" : "prices")).Center()).At(28, 120, 24, 24);

            // the ones at the end: below a normal tablet, and with only one good modifier and no price
            bool inTab = asInTab;
            List<Came> first = good.ToList(), rest = Tail(first, x => plan.Part(x.Kind) == 2);
            var cells = new Dictionary<int, Border>(); var of = new Dictionary<int, Came>();
            foreach (Came x in all) foreach (TabletSeen t in x.All) of[t.Slot] = x;
            Action<Came> near = x => { foreach (KeyValuePair<int, Border> c in cells) c.Value.Opacity = x == null || of.ContainsKey(c.Key) && of[c.Key] == x ? 1 : 0.22; };
            var says = new List<Action<TabletPlan>>(); // every row says again what it is worth when a price has changed
            
            Action changed = () => { Save(); TabletPlan p = MakePlan(tab); foreach (Action<TabletPlan> say in says) say(p); };

            var rows = Ui.Col();
            List<Came> top = first.ToList(), low = Tail(top, x => plan.Part(x.Kind) == 1);
            // the same price shares a card, like it shares a column in the tab
            Action<List<Came>> put = l2 =>
            {
                for (int i = 0; i < l2.Count; )
                {
                    List<Came> together = l2.Skip(i).TakeWhile((y, n) => n == 0 || TabletPlan.SamePrice(y.Kind, l2[i].Kind)).ToList();
                    rows.Children.Add(together.Count == 1 ? CameRow(together[0], good, plan, near, says, changed) : PriceCard(together, good, plan, near, says, changed));
                    i += together.Count;
                }
            };
            put(top);
            if (low.Count > 0)
            {
                rows.Children.Add(Ui.Col(Ui.Text("Below a normal tablet (" + SayPrice(l.Normal) + ")", 16, Ui.Amber, true), Ui.Hint(Many(low.Sum(x => x.All.Count), "tablet") + " in " + Many(low.Count, "combination") + ". Crafting these lost money.")).At(4, 10, 0, 8));
                put(low);
            }
            if (rest.Count > 0)
            {
                Button more = Ui.Raw(Ui.Row(Ui.Text(seenRest ? "Hide the ones with only one good modifier" : Many(rest.Count, "more group") + " with only one good modifier (" + Many(rest.Sum(x => x.All.Count), "tablet") + ")", 14, Ui.Dim), Ui.Line(seenRest ? "M6 15l6-6 6 6" : "M6 9l6 6 6-6", 16, Ui.Dim).At(8)), () => { seenRest = !seenRest; Render(); }, Ui.None, Ui.Raised, Ui.Hover, 10, 38, 8);
                more.HorizontalAlignment = HorizontalAlignment.Left;
                AutomationProperties.SetName(more, seenRest ? "Hide the rest" : "Show the rest");
                rows.Children.Add(more.At(0, 4));
                if (seenRest) put(rest);
            }
            if (good.Count == 0) rows.Children.Add(Ui.Text("None of these tablets has a Top or Good modifier.", 16, Ui.Dim).At(0, 10));
            int some = good.Sum(x => x.All.Count), count = all.Sum(x => x.All.Count);
            FrameworkElement head = Ui.Col(Ui.Text(some + " of " + Many(count, "tablet") + (some == 1 ? " has" : " have") + " something good, in " + Many(good.Select(x => string.Join("|", x.Kind.Mods.Select(m => m.Mod).ToArray()) + x.Kind.Magic).Distinct().Count(), "combination"), 20, null, true),
                Ui.Hint((inTab ? "The same order as in your tab: top to bottom here is left to right there." : "Start at the top.") + " The app remembers every price.")).At(0, 0, 0, 12);
            // the rows stay where they are while prices are typed
            FrameworkElement order;
            if (inTab) { order = Ui.Text("New prices, new order: sort the tab again", 14, Ui.Amber); AutomationProperties.SetName(order, "New order"); }
            else order = Ui.Second("Best first again", () => { CommitName(); Save(); Render(); });
            order.VerticalAlignment = VerticalAlignment.Center;
            List<TabletItem> one = good.Select(x => x.All[0].Item).ToList();
            // before version 1.32 the same price did not share a column
            bool apartYet = inTab && Enumerable.Range(1, Math.Max(0, good.Count - 1)).Any(i => TabletPlan.SamePrice(good[i - 1].Kind, good[i].Kind) && good[i].All.Min(t => t.Slot) != good[i - 1].All.Max(t => t.Slot) + 1);
            Action<TabletPlan> turn = p => { List<TabletKind> now = one.Select(t => p.Kind(t)).Distinct().ToList(); order.Visibility = !apartYet && p.InOrder(now).SequenceEqual(now) ? Visibility.Hidden : Visibility.Visible; };
            turn(plan); says.Add(turn);
            head = Ui.Split(head, order);
            FrameworkElement foot = FoundFoot(plan, says);
            var left = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            left.Children.Add(head); left.Children.Add(foot); left.Children.Add(Keep("found", rows.At(0, 0, 6)));

            List<string> missing = tab.MissingSetup(false, true, tabMods);
            Button sort = missing.Count > 0 ? Ui.Second("Sort the tab again", Problem(missing[0]).Item2) : Ui.Primary("Sort the tab again", () => { CommitName(); Start(false, true, l.Last.Few ? l.Last.Found.Count : 0); });
            sort.HorizontalAlignment = HorizontalAlignment.Stretch;
            int size = l.Last.Rows > 0 ? l.Last.Rows : tab.GridSize;
            var right = Ui.Col(Ui.Split(Ui.Text(l.Last.Few ? "Your last few tablets" : "Your tab", 18, null, true), Ui.Hint(RunNote.Ago(When(l.Last), DateTime.Now))).At(0, 0, 0, 10), Slots(size, 276, slot => { Came x; return of.TryGetValue(slot, out x) ? x.Color : Ui.Bg; }, cells, SeenAt(all)),
                Ui.Hint("Point at a combination to see where it lies. Click a tablet for its trade search, or to add its price.").At(0, 8, 0, 14), sort, Ui.Hint(l.Last.Few ? "Only these " + Many(l.Last.Found.Count, "tablet") + ", in the order of your new prices. No orbs." : "Puts them in the order of your new prices. No orbs.").At(0, 6, 0, 0),
                ThinLine().At(0, 14, 0, 6), Ui.Text("To compare with", 16, null, true), Compare("Normal tablet", tab.MinUses + " uses, not crafted", l.Normal, "normal", changed), Compare("Magic tablet", "Magic, " + tab.MinUses + " uses", l.Magic, "magic", changed), Compare("Rare tablet", "Rare, " + tab.MinUses + " uses. The price of one with nothing good", l.Nothing, "rare", changed),
                AtLeft(Link("Past runs", () => OpenPast(l.Type))).At(-12, 6, 0, -8), l.Last.Crafted > 0 ? AtLeft(Link("Was it worth it?", () => { Save(); Go("craft", "worth"); })).At(-12, 6) : null, AtLeft(LeagueLink()).At(-12, 0, -16));
            return Ui.Columns(new double[] { 0, 16, 320 }, Ui.Box(left, 22), null, Ui.Box(Keep("foundside", right), 22)).At(28, 4, 24, 24);
        }

        // Takes the last ones off the list, as long as they fit.
        static List<Came> Tail(List<Came> l, Func<Came, bool> fits)
        {
            int n = l.Count;
            while (n > 0 && fits(l[n - 1])) n--;
            List<Came> tail = l.Skip(n).ToList();
            l.RemoveRange(n, l.Count - n);
            return tail;
        }

        static bool SameMods(TabletKind a, TabletKind b) { return a.Magic == b.Magic && a.Mods.Select(m => m.Mod).SequenceEqual(b.Mods.Select(m => m.Mod)); }

        // Which rolls a group is for, where the player split them: "Abyssal Depths 18% or more".
        string RollsOf(TabletKind k, List<Came> parts = null)
        {
            if (k.Same.Count > 0) return "";
            var l = new List<string>();
            foreach (WantedMod w in k.Mods)
            {
                TabletMark mark = tab.List.Marks.FirstOrDefault(m => m.Mod == w.Mod);
                TabletMod m2 = tabMods.Get(w.Mod);
                // the slider of step 1, or the lowest roll of a price that was added by hand
                int from = mark != null && mark.High > 0 ? mark.High : w.Min > m2.Lowest ? w.Min : parts == null ? 0 : parts.SelectMany(p => p.Kind.Mods).Where(m => m.Mod == w.Mod).Max(m => m.Min);
                if (from <= 0) continue;
                l.Add(m2.Short + (w.Min >= from ? " " + from : " below " + from) + (m2.Text.Contains(")%") ? "%" : "") + (w.Min >= from ? " or more" : ""));
            }
            return string.Join(", ", l.ToArray());
        }

        // Combinations with the same price: the price once, then one line for each.
        FrameworkElement PriceCard(List<Came> l, List<Came> good, TabletPlan plan0, Action<Came> near, List<Action<TabletPlan>> says, Action changed)
        {
            TextBlock title = Ui.Text("", 15, null, true), hint = Ui.Hint("");
            Action<TabletPlan> tell = plan =>
            {
                List<TabletKind> now = l.Select(x => plan.Kind(x.All[0].Item)).ToList();
                bool same = now.All(k => TabletPlan.SamePrice(k, now[0]));
                title.Text = same ? SayPrice(now[0].Own) + " each" : "Different prices now";
                hint.Text = Many(l.Sum(x => x.All.Count), "tablet") + " in " + Many(l.Count, "combination");
            };
            tell(plan0); says.Add(tell);
            var p = Ui.Col(Ui.Row(title, hint.At(10, 2, 0, 0)).At(14, 6, 0, 2));
            foreach (Came x in l) p.Children.Add(CameRow(x, good, plan0, near, says, changed, true));
            return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(0, 3, 0, 3), Margin = new Thickness(0, 0, 0, 7), Child = p };
        }

        // One combination: how many, what is on it, what it is worth, and the price field. good: all of them, to say which part of a split roll this is. inside: a line of a card.
        FrameworkElement CameRow(Came x, List<Came> good, TabletPlan plan0, Action<Came> near, List<Action<TabletPlan>> says, Action changed, bool inside = false)
        {
            TabletList l = tab.List;
            TabletKind k = x.Kind;
            string which = RollsOf(k, good.Where(y => SameMods(y.Kind, k)).ToList());
            // the search asks for the lowest roll of the group, so every tablet in it is at least as good
            var wanted = new List<WantedMod>();
            var chips = new WrapPanel();
            foreach (WantedMod w in k.Mods.OrderByDescending(m => l.LevelOf(m.Mod)).ThenBy(m => m.Mod, StringComparer.Ordinal))
            {
                TabletMod m = tabMods.Get(w.Mod);
                double[] rolls = x.All.Select(t => t.Item.Has(m)).Where(r => r != null).Select(r => r.Roll).ToArray();
                string range = !m.HasRange || rolls.Length == 0 ? "" : (rolls.Min() == rolls.Max() ? "" : Num(rolls.Min()) + "-") + Num(rolls.Max()) + (m.Text.Contains(")%") ? "%" : "");
                wanted.Add(new WantedMod { Mod = w.Mod, Min = range.Length == 0 || rolls.Min() <= m.Lowest ? 0 : (int)rolls.Min() });
                TextBlock name = Ui.Text(m.Short, 14); name.TextWrapping = TextWrapping.NoWrap;
                var chip = new Border { Background = ChipBack, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 3, 9, 3), ToolTip = m.Text + "\n" + (l.LevelOf(m.Text) == 0 ? "Not marked, part of a combination with your price" : LevelName(l.LevelOf(m.Text))),
                    Child = Ui.Row(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = LevelInk(l.LevelOf(m.Text)), VerticalAlignment = VerticalAlignment.Center }.At(0, 1, 7), name, range.Length > 0 ? Ui.Text(range, 14, Ui.Dim).At(6) : null) };
                chips.Children.Add(chip.At(0, 2, 6, 2));
            }
            TextBlock say = Ui.Text("", 13, Ui.Dim), n = Ui.Text(x.All.Count + " ×", 15, null, true); n.VerticalAlignment = VerticalAlignment.Center;
            Button again = StillRight(Brief(k.Mods), k.Own == null ? new TabletPrice[0] : new[] { k.Own }.Concat(k.Same));
            Action<TabletPlan> tell = plan =>
            {
                TabletKind now = plan.Kind(x.All[0].Item);
                bool under = plan.Below(now);
                n.Opacity = chips.Opacity = under ? 0.6 : 1;
                say.Text = now.Own != null ? (under ? "Below a normal tablet" : tab.Shared.Contains(now.Own) ? "Shared price, for every tablet" : "Your price") + ", " + Seen(now.Own) : now.Low != null ? "At least " + SayPrice(now.Low) + ", like " + Brief(now.Low.Mods) + (now.Low.Magic && !now.Magic ? " as magic" : "")
                    : now.High != null ? "Below " + SayPrice(now.High) + ", the price of " + Brief(now.High.Mods) : "No price yet";
                if (now.Same.Count > 0) say.Text += ", the same for all rolls";
                again.Visibility = now.Own != null && IsOld(now.Own) ? Visibility.Visible : Visibility.Collapsed;
                say.Foreground = now.Own != null ? (under || IsOld(now.Own) ? Ui.Amber : GoodInk) : now.Low != null ? TopInk : Ui.Dim;
            };
            tell(plan0);
            says.Add(tell);
            TabletPrice p = k.Own != null ? ser.Deserialize<TabletPrice>(ser.Serialize(k.Own)) : new TabletPrice { Coin = tab.PriceIn, Magic = k.Magic, Mods = k.Mods.Select(m => new WantedMod { Mod = m.Mod, Min = m.Min }).ToList() };
            string was = p.Price + p.Coin, told = was;
            Action keep = () =>
            {
                if (p.Price + p.Coin == was) return;
                was = p.Price + p.Coin;
                l.Put(p);
                // one price for all rolls stays one
                foreach (TabletPrice same in k.Same) { TabletPrice mine = l.Prices.FirstOrDefault(y => y.Magic == same.Magic && y.Key() == same.Key()); if (mine == null && p.Price > 0) l.Prices.Add(mine = ser.Deserialize<TabletPrice>(ser.Serialize(same))); if (mine != null) { mine.Price = p.Price; mine.Coin = p.Coin; mine.Date = p.Date; mine.League = p.League; if (p.Price <= 0) l.Prices.Remove(mine); } }
                if (p.Price > 0) tab.PriceIn = p.Coin; else l.Prices.Remove(p);
                Save();
            };
            Action tellAll = () => { if (was != told) { told = was; changed(); } };
            Button look = Ui.Raw(Ui.Text("Trade search", 14), () => CheckPrice(wanted, k.Magic ? "magic" : "rare"), Ui.Hover, Ui.Picked, Ui.Picked, 9, 34, 11);
            look.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(look, "Trade search, " + Brief(k.Mods));
            Button apartIt = !k.Same.Any(s => l.Prices.Contains(s)) ? null : Ui.Raw(Ui.Text("Split by roll", 13, Ui.Dim), () => { foreach (TabletPrice same in k.Same) l.Prices.RemoveAll(y => y.Magic == same.Magic && y.Key() == same.Key()); Save(); Render(); }, Ui.None, Ui.Hover, Ui.Picked, 7, 22, 6);
            // it sells well, and the other types can have it too
            Button toAll = k.Own == null || !tab.ToShare(tabMods, y => !y.Old(app.League, DateTime.Now)).Any(y => y.Key == k.Own || y.Key.Key() == k.Own.Key()) ? null : Ui.Raw(Ui.Text("Use on every tablet", 13, Ui.Ember), () => ShareOne(k.Own, l), Ui.None, Ui.Hover, Ui.Picked, 7, 22, 6);
            if (toAll != null) { toAll.ToolTip = "Every tablet type can have this combination. Check its price on the others, then it counts there too"; AutomationProperties.SetName(toAll, "Use on every tablet, " + Brief(k.Mods)); }
            var under2 = Ui.Wrap(which.Length == 0 ? null : Ui.Text("Only " + which, 13, null, true).At(1, 1, 10), say.At(1, 1), again.At(6), apartIt == null ? null : apartIt.At(6), toAll == null ? null : toAll.At(6));
            var words = Ui.Col(k.Magic ? Rarity(true) : null, chips, under2); words.VerticalAlignment = VerticalAlignment.Center;
            var line = Ui.Columns(new double[] { 5, 48, 0, 116, 126 }, new Border { Width = 5, CornerRadius = new CornerRadius(3), Background = x.Color }, n.At(12), words, look.Center(), PriceField(new Border(), Brief(k.Mods), p, keep, tellAll));
            var row = new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 5, 8, 5), Margin = new Thickness(0, 0, 0, inside ? 0 : 7), Child = line };
            row.MouseEnter += (o, e) => near(x); row.MouseLeave += (o, e) => near(null);
            return row;
        }

        // A typed price in its own currency. The picture of the currency is the button that changes it.
        FrameworkElement PriceField(FrameworkElement what, string name, TabletPrice p, Action changed, Action ended = null)
        {
            TextBox box = Ui.Input(p.Price > 0 ? Num(p.Price).Replace(",", "") : "", s => { p.Price = Typed(s); Date(p); if (changed != null) changed(); }, 16, false, ended == null ? null : Ui.Bg);
            box.ToolTip = ""; box.ToolTipOpening += (o, e) => { string when = Seen(p, true); if (when.Length == 0) e.Handled = true; else box.ToolTip = "Your price, " + when; };
            if (ended != null)
            {
                box.LostKeyboardFocus += (o, e) => ended();
                box.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { ended(); box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); } };
            }
            box.TextAlignment = TextAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(box, "Price of a " + name);
            string[] coins = { TabletConfig.Chaos, TabletConfig.Exalted, TabletConfig.Divine };
            var pic = new ContentControl { Focusable = false, Content = Icons.Get(p.Coin, 26) };
            Button coin = null;
            coin = Ui.Raw(pic, () => { p.Coin = coins[(Array.IndexOf(coins, p.Coin) + 1) % 3]; pic.Content = Icons.Get(p.Coin, 26); coin.ToolTip = p.Coin + ". Click for another currency"; if (changed != null) changed(); if (ended != null) ended(); }, Ui.None, Ui.Raised, Ui.Hover, 10, 40, 6);
            coin.ToolTip = p.Coin + ". Click for another currency";
            coin.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(coin, "Currency: " + p.Coin);
            what.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Columns(new double[] { 0, 74, 42 }, what, box, coin.At(2)).At(0, 5, 0, 5);
        }

        // Opens the trade site with this search filled in. Nothing is read from the site.
        void CheckPrice(List<WantedMod> wanted, string rarity, string type = null)
        {
            if (app.League.Length == 0) { picking = "league"; Render(); return; }
            // the text helps when the site has changed how it reads links
            string list = string.Join(Environment.NewLine, wanted.Select(w => w.Mod + (w.Min > 0 ? "  min " + w.Min : "")).ToArray());
            try { if (list.Length > 0) Clipboard.SetText(list); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo(TradeSite.Link(app.League, TradeSite.Tablets(type ?? tab.List.Type, wanted, tabMods, tab.MinUses, rarity))) { UseShellExecute = true });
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
            fill = () => right.Content = PlanPanel(MakePlan(tab), again => { if (again) Render(); else fill(); });
            fill();
            var left = Ui.Col(Ui.Text("Your saved prices", 18, null, true), Ui.Hint("Change one here and the plan follows. An empty field removes it.").At(0, 2, 0, 8));
            int before = l.Prices.Count(p => p.Price > 0 && p.League != app.League);
            if (before > 0) left.Children.Add(Ui.Text(Many(before, "price") + (before == 1 ? " is" : " are") + " from another league, listed first. " + (before == 1 ? "It still counts until you change it." : "They still count until you change them."), 14, Ui.Amber).At(0, 0, 0, 8));
            List<TabletPrice> used = MakePlan(tab).Prices;
            left.Children.Add(Ui.Row(Ui.Add("Add a combination", StartMix), Link("Share", () => ShareBook(l))).At(-10, 0, 0, 4));
            if (l.Prices.Count == 0) left.Children.Add(Ui.Text("None yet. They come from step 3, or add one by hand.", 16, Ui.Dim).At(0, 4, 0, 12));
            foreach (TabletPrice p in l.Prices.OrderByDescending(p => p.League != app.League).ThenByDescending(p => tab.InChaos(p)).ToList())
            {
                List<WantedMod> mods = p.Mods; bool magic = p.Magic;
                Button look = Ui.Raw(Ui.Text("Trade search", 13, Ui.Ember), () => CheckPrice(mods, magic ? "magic" : "rare"), Ui.None, Ui.Hover, Ui.Picked, 7, 22, 6);
                var when = Ui.Col(Ui.Text(Seen(p, true), 13, IsOld(p) ? Ui.Amber : Ui.Dim), IsOld(p) ? Ui.Wrap(look, StillRight(Brief(p.Mods), new[] { p })).At(-6, 0, 0, 0) : null);
                left.Children.Add(PriceField(Ui.Col(Rarity(p.Magic, p.Mods.Any(m => l.LevelOf(m.Mod) == 0) && !used.Contains(p) ? "not used: not marked, and not above a normal tablet" : ""), Chips(p.Mods).At(0, 4), when), Brief(p.Mods), p, fill));
                left.Children.Add(new Border { Height = 1, Background = Ui.Raised, Margin = new Thickness(0, 3, 0, 3) });
            }
            List<TabletPrice> pool = tab.PricesOf(l, tabMods).Except(l.Prices).ToList();
            if (pool.Count > 0)
            {
                left.Children.Add(Ui.Split(Ui.Text("Shared by every list", 16, null, true), Link("Change", () => { Save(); Go("craft", "shared"); })).At(0, 8, 0, 2));
                foreach (TabletPrice p in pool.OrderByDescending(p => tab.InChaos(p))) left.Children.Add(Ui.Columns(new double[] { 0, 96 }, Chips(p.Mods), Right(Ui.Text(SayPrice(p), 14, null, true))).At(0, 3));
                left.Children.Add(ThinLine());
            }
            if (l.StopMagic)
                foreach (TabletMark m in l.Marks.Where(m => m.Level == TabletMark.Top && tabMods.Get(m.Mod) != null && !l.Prices.Any(p => p.Magic && p.Mods.Count == 1 && p.Mods[0].Mod == m.Mod)).ToList())
                {
                    var p = new TabletPrice { Magic = true, Coin = tab.PriceIn, Mods = { new WantedMod { Mod = m.Mod } } };
                    left.Children.Add(PriceField(Ui.Col(Rarity(true, "no price yet"), Chips(p.Mods).At(0, 4)), "magic " + Brief(p.Mods), p, () => { l.Prices.Remove(p); if (p.Price > 0) l.Put(p); fill(); }));
                }
            left.Children.Add(PriceField(Ui.Col(Ui.Text("Normal tablet"), Ui.Hint(tab.MinUses + " uses")), "Normal tablet", l.Normal, fill));
            left.Children.Add(PriceField(Ui.Col(Ui.Text("Nothing good"), Ui.Hint("Rare")), "Nothing good", l.Nothing, fill));
            left.Children.Add(Ui.Hint("1 divine = " + Num(Math.Round(tab.ChaosPerDivine, 1)) + " chaos = " + Num(Math.Round(tab.ExaltedPerDivine)) + " exalted").At(0, 10));
            return Ui.Columns(new double[] { 330, 18, 0 }, Ui.Box(Keep("planprices", left.At(0, 0, 8)), 20), null, right).At(28, 4, 24, 24);
        }

        string planOpen;  // the row that shows where its numbers come from
        bool planAll;     // also the rows that get an alchemy

        FrameworkElement PlanPanel(TabletPlan plan, Action<bool> redo)
        {
            Action refresh = () => redo(false);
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
                var cells = new List<UIElement> { Chips(r.Mods, "No marked modifier") };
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
            var stop = Ui.Row(Ui.Hint("Allow stopping at magic"), Ui.Switch("Allow stopping at magic", l.StopMagic, v => { l.StopMagic = v; redo(true); }).At(6));
            stop.ToolTip = "Off: a good magic tablet always gets more modifiers. On: it stays magic if that is worth more.";
            ((FrameworkElement)stop.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            var intro = Ui.Col(Ui.Split(Ui.Col(Ui.Text("What the app does with each tablet", 18, null, true)), stop),
                Ui.Split(Ui.Hint("Averages, orbs already paid. Click another number to change it, or the arrow to see the math. Without your price the app guesses from the marks, so take them as rough.").At(0, 0, 16), unit.Top()).At(0, 2, 0, 12),
                Ui.Columns(cols, heads.ToArray()).At(0, 0, 0, 5));
            bool rough = TabletOdds.Rough(l.Type, true) || TabletOdds.Rough(l.Type, false);
            string source = plan.Guess ? (oddsState == "loading" ? "Getting the chances..." : "The chances are not available right now, so every modifier counts as equally likely. The numbers are rough.")
                : "Chances: estimates of POE2_HTC by Dboire9, roll counts by Morce Faster. Not official." + (rough ? " For " + l.Type + " they are rough." : "");
            TextBlock credit = Ui.Text(source, 14, plan.Guess ? Ui.Amber : Ui.Dim);
            credit.VerticalAlignment = VerticalAlignment.Center;
            Button go = Ui.Primary("Back to crafting", () => { Save(); Go("craft", "craft"); });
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
            Func<string, Dictionary<TabletKind, double>, double, double, FrameworkElement> side = (title, ends, cost, worth) =>
            {
                var p = Ui.Col(Ui.Text(title, 14, null, true).At(0, 0, 0, 4));
                Func<double, FrameworkElement> times = of => { TextBlock n = Ui.Text(of >= 99.95 ? "100" : of >= 10 && of <= 90 ? of.ToString("0", CultureInfo.InvariantCulture) : of >= 0.1 ? of.ToString("0.#", CultureInfo.InvariantCulture) : "< 0.1", 14, Ui.Dim); n.VerticalAlignment = VerticalAlignment.Center; return n; };
                // the ones that make most of the average, the others in one line
                List<KeyValuePair<TabletKind, double>> most = ends.Where(e => e.Value > 0 && e.Key.Good).OrderByDescending(e => e.Value * e.Key.Worth).ToList(), few = most.Take(6).OrderByDescending(e => e.Key.Worth).ToList(), rest = most.Skip(6).ToList();
                foreach (KeyValuePair<TabletKind, double> e in few)
                    p.Children.Add(Ui.Columns(new double[] { 44, 0, 124 }, times(e.Value * 100), Chips(e.Key.Mods), Right(Ui.Text(e.Key.Own != null ? SayPrice(e.Key.Own) : "guess " + Cash(e.Key.Worth), 14, e.Key.Own != null ? null : Ui.Dim))));
                if (rest.Count > 0) p.Children.Add(Ui.Columns(new double[] { 44, 0, 124 }, times(rest.Sum(e => e.Value) * 100), Ui.Text(Many(rest.Count, "other combination"), 14, Ui.Dim).At(0, 4, 0, 4), Right(Ui.Text("each " + Cash(rest.Sum(e => e.Value * e.Key.Worth) / rest.Sum(e => e.Value)), 14, Ui.Dim))));
                double bad = ends.Where(e => !e.Key.Good).Sum(e => e.Value);
                if (bad > 0) p.Children.Add(Ui.Columns(new double[] { 44, 0, 124 }, times(bad * 100), Chips(new WantedMod[0]), Right(Ui.Text(tab.List.Nothing.Price > 0 ? SayPrice(tab.List.Nothing) : "0", 14))));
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
            if (last != null && last.Tablets) return Result();
            TabletList l = tab.List;
            List<string> missing = tab.MissingSetup(mode != 2, mode != 1, tabMods);
            FrameworkElement start;
            if (missing.Count > 0) start = Ui.Primary("Set it", Problem(missing[0]).Item2);
            else start = Ui.Primary("Start (" + K("start") + ")", () => Start(mode != 2, mode != 1));
            string say = missing.Count > 0 ? Problem(missing[0]).Item1 + "." : "Open your stash in the game first. Don't touch the mouse during a run.";
            var words = Ui.Col(Ui.Text(missing.Count > 0 ? "Almost ready" : "Ready to craft", 24, null, true), Ui.Text(say, 16, missing.Count > 0 ? Ui.Amber : Ui.Dim));
            words.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Box(Ui.Columns(new double[] { 84, 0 }, Icons.Get(TabletIcon(l.Type), 66, true).At(-8), Ui.Split(words, start.At(14))), 22);
            var how = Ui.Box(Ui.Col(Ui.Text("How", 18, null, true).At(0, 0, 0, 10),
                Ui.Wrap(Ui.Seg(mode, v => { mode = v; Render(); }, 0, "Craft and sort", 1, "Craft only", 2, "Sort only").At(0, 0, 12, 10)),
                Amount("How many", v => v == 0 ? (mode == 0 ? "The whole tab, then all of it is sorted." : "The whole tab.") : "Reads only the first " + Many(v, "tablet") + ", finished ones count too" + (mode == 1 ? "." : ", and puts them in price order in their own slots. Choose All to sort the whole tab.")),
                Ui.Text("Space between prices", 16).At(0, 8, 0, 8), Ui.Seg(l.Gaps, v => { l.Gaps = v; Changed(); }, TabletLayout.Auto, "Automatic", TabletLayout.One, "One empty slot", TabletLayout.None, "No gaps", TabletLayout.Scroll, "Scroll of Wisdom"),
                Ui.Hint(l.Gaps == TabletLayout.Auto ? "A new column for each price. When the tab gets full, one empty slot between them. When even that is too much, the cheapest groups lose their gap first."
                    : l.Gaps == TabletLayout.Scroll ? "One scroll between two groups. The tablets go through your inventory with " + app.DepositClick + "+click, so leave a few slots free. New and not tried in the game yet: try it with a few tablets in the tab first."
                    : l.Gaps == TabletLayout.One ? "One empty slot between two groups, as long as there is room." : "All tablets in one piece, the best price first.").At(0, 8)), 22);

            var orbs = Ui.Box(Ui.Split(Ui.Col(Ui.Text("Which orb", 18, null, true), Ui.Hint("A good magic tablet gets a regal and an exalt, a bad one an alchemy. The app works it out from your marks and prices.").At(0, 2, 16)), Right(Link("See the numbers", () => { Save(); Go("craft", "plan"); }))), 22);

            // the tab as the last run left it, or an example
            List<Came> came = CameOut(MakePlan(tab));
            bool real = came.Count > 0;
            FrameworkElement draw;
            if (real)
            {
                var of = new Dictionary<int, Brush>();
                foreach (Came x in came) foreach (TabletSeen t in x.All) of[t.Slot] = x.Color;
                Brush color;
                draw = Ui.Col(Ui.Split(Ui.Text(l.Last.Few ? "The tablets of your last run" : "Your tab after the last run", 18, null, true), Ui.Hint(RunNote.Ago(When(l.Last), DateTime.Now))).At(0, 0, 0, 12), Slots(l.Last.Rows > 0 ? l.Last.Rows : tab.GridSize, 376, slot => of.TryGetValue(slot, out color) ? color : Ui.Bg, null, SeenAt(came)),
                    Ui.Wrap(Ui.Second("Price what came out", () => Go("craft", "found")), Link("Past runs", () => OpenPast(l.Type))).Center().At(0, 14, 0, 0));
            }
            else
            {
                int rows = tab.GridSize;
                int[] many = { 1, 2, 1, 4, 3, 6, rows * 2 + 5 }, at = TabletLayout.Starts(many, rows * rows, rows, l.Gaps);
                List<TabletGroup> groups = many.Select((n, i) => new TabletGroup { Name = i == many.Length - 1 ? TabletGroup.Nothing : "", Count = n, Start = at[i] }).ToList();
                draw = Ui.Col(Ui.Split(Ui.Text("Your tab after the run", 18, null, true), Ui.Hint("An example")).At(0, 0, 0, 12), TabPicture(groups, rows, l.Gaps == TabletLayout.Scroll));
            }
            var words2 = Ui.Hint("Each colour is one combination, the best first from the top left. The same price shares a column, so you can list it in one go. Inside a combination, the highest rolls come first. Grey: nothing good. Everything stays in this one tab, also when it is almost full.").At(0, 14);
            var left = Keep("tabcraft", Ui.Col(top, StashBar().At(0, 12, 0, 0), how.At(0, 12, 0, 18), orbs.At(0, 18)).At(0, 0, 8));
            return Ui.Columns(new double[] { 0, 12, 420 }, left, null, Ui.Box(Ui.Col(draw, words2), 22).Top()).At(28, 4, 24, 24);
        }

        // The slots of a tab in colour. The grid is filled row by row, the tab column by column.
        FrameworkElement Slots(int rows, double size, Func<int, Brush> color, Dictionary<int, Border> cells, Dictionary<int, TabletSeen> seen)
        {
            var g = new UniformGrid { Rows = rows, Columns = rows, Width = size, Height = size };
            for (int i = 0; i < rows * rows; i++)
            {
                int slot = i % rows * rows + i / rows;
                var b = new Border { Margin = new Thickness(rows > 12 ? 1 : 2), CornerRadius = new CornerRadius(rows > 12 ? 2 : 4), Background = color(slot) };
                if (cells != null && b.Background != Ui.Bg) cells[slot] = b;
                TabletSeen t;
                if (seen.TryGetValue(slot, out t)) CanOpen(b, t);
                g.Children.Add(b);
            }
            return g;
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
            // with the prices of now, not the ones of the run
            var came = CameOut(MakePlan(tab)).Select(x => new { x.Kind, Made = x.All.Count(t => t.Made) }).Where(x => x.Made > 0).ToList();
            o.Groups = came.Select(x => new TabletGroup { Name = x.Kind.Good ? "" : TabletGroup.Nothing, Mods = x.Kind.Mods, Count = x.Made, Made = x.Made, Chaos = x.Kind.Sure, Priced = x.Kind.Own != null }).ToList();
            TabletTotal t0 = MakePlan(tab).Total(o);
            o.Normal = t0.Start; o.Now = t0.Now;
            int open = t0.Open;
            double more = o.More();
            string title = o.Normal <= 0 ? "Worth " + (open > 0 ? "at least " : "") + Cash(o.Worth() - o.Orbs) + " now" : Cash(Math.Abs(more)) + (more < 0 ? " less" : " better") + " than selling them as they were";
            var p = Ui.Col(Ui.Text(title, 36, null, true), Ui.Text(Many(o.Crafted, tab.List.Type + " tablet") + " in " + o.Time + ", with your prices of today", 16, Ui.Dim).At(2, 4, 0, 20));
            double most = Math.Max(1, Math.Max(o.Normal, Math.Max(o.Worth(), o.Orbs)));
            var bars = Ui.Col(Ui.Text(Many(o.Crafted, "tablet"), 18, null, true).At(0, 0, 0, 8));
            Action<string, double, Brush> bar = (name, v, color) => bars.Children.Add(Ui.Columns(new double[] { 140, 0 }, Ui.Text(name).Top().At(0, 3),
                Ui.Row(new Border { Width = Math.Max(5, 300 * v / most), Height = 28, CornerRadius = new CornerRadius(7), Background = color }, Ui.Text(Cash(v), 16, null, true).At(12, 3))).At(0, 7, 0, 7));
            if (o.Normal > 0) bar("As they were", o.Normal, Ui.Quiet);
            bar("Crafted", o.Worth(), Ui.Fill);
            bar("Orbs used", o.Orbs, Ui.Amber);
            if (!string.IsNullOrEmpty(o.Note)) p.Children.Add(Ui.Text(o.Note, 15, Ui.Amber).At(2, -10, 0, 16));
            if (open > 0) p.Children.Add(Ui.Text(Many(open, "good tablet") + (open == 1 ? " has" : " have") + " no price of " + (open == 1 ? "its" : "their") + " own yet, so the real value is higher.", 15, Ui.Amber).At(2, -10, 0, 16));
            if (o.Expected > 0) bars.Children.Add(Ui.Hint("The plan expected about " + Cash(o.Expected) + ". A few good tablets decide the result, so one run can be far above or below it.").At(0, 10));
            var got = Ui.Col(Ui.Text("What you got", 18, null, true).At(0, 0, 0, 6));
            foreach (TabletGroup x in o.Groups.Where(g => g.Made > 0 && g.Name != TabletGroup.Rest))
            {
                got.Children.Add(Ui.Columns(new double[] { 0, 104 }, Ui.Columns(new double[] { 44, 0 }, Ui.Text(x.Made + " ×", 15, null, true).At(0, 3), ChipsOf(x)), Right(Ui.Text(x.Chaos <= 0 ? "no price" : (x.Priced || x.Name.Length > 0 ? "" : "≥ ") + Cash(x.Made * x.Chaos), 16, x.Chaos > 0 ? null : Ui.Dim, true))));
                got.Children.Add(ThinLine());
            }
            p.Children.Add(Ui.Columns(new double[] { 0, 18, 390 }, Ui.Box(bars, 24), null, Ui.Box(got, 24)));
            p.Children.Add(Ui.Wrap(Ui.Primary("Craft more (" + K("start") + ")", () => Start(mode != 2, mode != 1)).At(0, 0, 10), Ui.Second("Back to the prices", () => { last = null; Go("craft", "found"); }).At(0, 0, 10), Ui.Ghost(details ? "Hide details" : "Show details", () => { details = !details; Render(); })).At(0, 20));
            if (details) p.Children.Add(Details());
            return Ui.Scroll(p.At(32, 14, 28, 30));
        }

        FrameworkElement Details()
        {
            return Ui.Box(new TextBox { Text = log.Text(logFile), IsReadOnly = true, Background = Ui.None, Foreground = Ui.Dim, BorderThickness = new Thickness(0), FontSize = 14, TextWrapping = TextWrapping.Wrap }, 20).At(0, 12);
        }

        // What the run was worth. orbs: how many of each.
        TabletOutcome Outcome(TabletConfig c, TabletRunner x, Dictionary<string, double> cost, string time, TabletOutcome before)
        {
            var o = new TabletOutcome
            {
                When = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Time = time, Crafted = x.Crafted, Normal = x.Crafted * c.Plan.NormalWorth, Expected = x.Crafted * c.Plan.CraftWorth,
                Orbs = x.UsedBy.Sum(u => u.Value * (cost.ContainsKey(u.Key) ? cost[u.Key] : 0)), Note = x.Note, Groups = x.Groups, Rows = c.GridSize, Few = x.Few
            };
            x.Tell(o);
            if (x.Crafted == 0) o.SortedOnly(before);
            return o;
        }
    }
}
