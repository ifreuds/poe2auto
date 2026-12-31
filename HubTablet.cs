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
        static string Chaos(double v) { return (Math.Abs(v) >= 100 ? v.ToString("#,0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture)) + " chaos"; }
        static string TabletIcon(string type) { return type + " Tablet"; }
        static string Many(int n, string one) { return n.ToString("#,0", CultureInfo.InvariantCulture) + " " + one + (n == 1 ? "" : "s"); }

        // "Omens 60%+": a modifier in two or three words.
        string Brief(WantedMod w)
        {
            TabletMod m = tabMods.Get(w.Mod);
            if (m == null) return w.Mod;
            return m.Short + (m.HasRange && w.Min > m.Lowest ? " " + w.Min + (m.Text.Contains(")%") ? "%" : "") + "+" : "");
        }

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

        void NewDraft() { draft = new TabletPrice { Coin = tab.PriceIn }; changing = null; }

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
            var cards = new UniformGrid { Columns = 3, Margin = new Thickness(-9, 0, -9, 9) };
            for (int i = 0; i < tab.Lists.Count; i++) cards.Children.Add(ListCard(i));
            var types = Ui.Wrap();
            foreach (string t in TabletMods.Types)
            {
                string type = t;
                Button b = Ui.Raw(Ui.Row(Icons.Get(TabletIcon(type), 34).At(0, 0, 12), Ui.Text(type).Center()), () =>
                {
                    int same = tab.Lists.Count(l => l.Type == type);
                    tab.Lists.Add(new TabletList { Type = type, Name = type + (same > 0 ? " " + (same + 1) : ""), Normal = new TabletPrice { Coin = tab.PriceIn }, Nothing = new TabletPrice { Coin = tab.PriceIn } });
                    OpenList(tab.Lists.Count - 1);
                }, Ui.Raised, Ui.Hover, Ui.Picked, 12, 48, 14);
                AutomationProperties.SetName(b, "New " + type + " list");
                types.Children.Add(b.At(0, 0, 10, 10));
            }
            var p = Ui.Col(Ui.Text("What do you craft today?", 32, null, true), Ui.Text("One list for one kind of tablet. A run uses only the list you open.", 16, Ui.Dim).At(2, 4, 0, 22),
                cards, Ui.Box(Ui.Col(Ui.Text("New list", 18, null, true), Ui.Hint("Click the tablet you craft. The name is filled in, you can change it later.").At(0, 4, 0, 14), types), 24));
            return Keep("tablists", p.At(28, 10, 24, 24));
        }

        FrameworkElement ListCard(int at)
        {
            TabletList l = tab.Lists[at];
            TabletPrice best = l.Prices.OrderByDescending(p => tab.InChaos(p)).FirstOrDefault();
            int old = l.Prices.Count(p => p.Old(app.League, DateTime.Now));
            string state = old > 0 ? Many(old, "price") + (old == 1 ? " is" : " are") + " older than a week or from another league."
                : l.Last != null && l.Last.Crafted > 0 ? "Last run: " + Many(l.Last.Crafted, "tablet") + (l.Last.Normal > 0 ? ", " + Chaos(Math.Abs(l.Last.More())) + (l.Last.More() < 0 ? " less" : " more") + " than selling them as normal." : ".")
                : l.Prices.Count == 0 ? "No prices yet." : "Not crafted yet.";
            var words = Ui.Col(Cut(Ui.Text(l.Name, 18, null, true)), Cut(Ui.Hint(l.Type + (best == null ? "" : ", " + Many(l.Prices.Count, "price") + ", best " + SayPrice(best)))));
            words.VerticalAlignment = VerticalAlignment.Center;
            TextBlock line = Ui.Text(state, 14, old > 0 ? Ui.Amber : Ui.Dim).At(0, 12, 0, 12);
            line.MinHeight = 40;
            Button open = at == tab.ListAt ? Ui.Primary("Open", () => OpenList(at)) : Ui.Second("Open", () => OpenList(at));
            AutomationProperties.SetName(open, "Open " + l.Name);
            var foot = Ui.Split(Ui.Row(open, Ui.Ghost("Copy", () =>
            {
                TabletList copy = ser.Deserialize<TabletList>(ser.Serialize(l));
                copy.Name = l.Name + " copy"; copy.Last = null;
                tab.Lists.Insert(at + 1, copy);
                if (tab.ListAt > at) tab.ListAt++;
                Changed();
            }).At(6)), Ui.Icon(Ui.Bin, "Delete " + l.Name, () =>
            {
                int was = tab.ListAt;
                tab.Lists.RemoveAt(at);
                if (tab.ListAt > at || tab.ListAt >= tab.Lists.Count) tab.ListAt = Math.Max(0, tab.ListAt - 1);
                Changed();
                Toast("List deleted: " + l.Name, "Undo", () => { tab.Lists.Insert(Math.Min(at, tab.Lists.Count), l); tab.ListAt = was; Changed(); });
            }));
            return Ui.Box(Ui.Col(Ui.Columns(new double[] { 58, 0 }, Icons.Get(TabletIcon(l.Type), 46).At(-4), words), line, foot), 22, at == tab.ListAt ? Ui.Raised : null).At(9, 0, 9, 18);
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
            var head = Ui.Col(Ui.Text(changing == null ? "Tick what you want to price" : "Change this price", 18, null, true), Ui.Hint("1 to 4 modifiers. Tick them, look at the trade site, type the price, add. Then the next one.").At(0, 2, 0, 10));
            FrameworkElement foot = PriceBox(all);
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot);
            g.Children.Add(Keep("ticks", Halves(TickSide(true, all), TickSide(false, all)).At(0, 0, 8)));
            return g;
        }

        FrameworkElement TickSide(bool prefix, Action all)
        {
            double total = tabOdds == null ? 0 : tabOdds.Total(tabMods, tab.List.Type, prefix);
            var p = Ui.Col(Ui.Split(Ui.Text(prefix ? "Prefix" : "Suffix", 16, SideColor(prefix), true), total > 0 ? Ui.Hint("chance") : null).At(10, 0, 10, 6));
            foreach (TabletMod x in tabMods.For(tab.List.Type).Where(m => m.IsPrefix == prefix).OrderBy(m => m.Types.Contains("Any")).ThenByDescending(m => total > 0 ? tabOdds.Weight(m) : 0))
            {
                TabletMod m = x;
                WantedMod on = draft.Mods.FirstOrDefault(w => w.Mod == m.Text);
                FrameworkElement tick = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), Background = on != null ? Ui.Main : Ui.None, BorderBrush = on != null ? Ui.Main : Ui.Quiet, BorderThickness = new Thickness(1.5), Child = on != null ? Ui.Line(Ui.Check, 14, Brushes.White) : null, HorizontalAlignment = HorizontalAlignment.Left };
                TextBlock name = Cut(Ui.Text(m.Short + (m.HasRange ? "  " + m.Lowest + "-" + m.Highest + (m.Text.Contains(")%") ? "%" : "") : "")));
                name.VerticalAlignment = VerticalAlignment.Center;
                Button b = Ui.ListRow(Ui.Columns(new double[] { 32, 0, 54 }, tick, name, total > 0 ? Right(Ui.Hint(Percent(tabOdds.Weight(m) / total))) : null), on != null, () => { Toggle(m); all(); }, 38);
                b.ToolTip = m.Text;
                AutomationProperties.SetName(b, m.Short + (on != null ? ", ticked" : ""));
                p.Children.Add(b);
                if (on == null) continue;
                p.Children.Add(Ui.Hint(m.Text).At(44, 2, 10, m.HasRange ? 2 : 8));
                if (!m.HasRange) continue;
                Func<int, string> say = v => v <= m.Lowest ? "any roll" : v + " or more";
                TextBlock least = Right(Ui.Hint(say(Math.Max(m.Lowest, on.Min))));
                var bar = new Bar("Lowest roll of " + m.Short, m.Lowest, m.Highest, 1, Math.Max(m.Lowest, on.Min), v => { on.Min = v <= m.Lowest ? 0 : v; least.Text = say(v); if (draftName != null) draftName.Text = Brief(draft.Mods); });
                p.Children.Add(Ui.Columns(new double[] { 0, 84 }, bar, least).At(42, 0, 10, 8));
            }
            return p;
        }

        TextBlock draftName;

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

        FrameworkElement PriceBox(Action all)
        {
            draftName = Cut(Ui.Text(draft.Mods.Count == 0 ? "Nothing ticked yet" : Brief(draft.Mods), 16, draft.Mods.Count == 0 ? Ui.Dim : Ui.Ink, true));
            draftName.VerticalAlignment = VerticalAlignment.Center;
            var kinds = Ui.Seg(draft.Magic, v =>
            {
                draft.Magic = v;
                string problem = draft.Mods.Count == 0 ? "" : draft.Problem(tabMods);
                if (problem.Length > 0) { draft.Magic = !v; Toast(problem, null, null); }
                all();
            }, true, "Magic", false, "Rare");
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
            TextBox price = Ui.Input(draft.Price > 0 ? Num(draft.Price).Replace(",", "") : "", s => draft.Price = Typed(s));
            AutomationProperties.SetName(price, "Price");
            price.Width = 84;
            price.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) add(); };
            var coin = Ui.Seg(draft.Coin, v => { draft.Coin = v; all(); }, TabletConfig.Chaos, "Chaos", TabletConfig.Exalted, "Exalted", TabletConfig.Divine, "Divine");
            Button look = Ui.Second("Trade search", () => CheckPrice(draft.Mods, draft.Magic ? "magic" : "rare"));
            var line = Ui.Wrap(look.At(0, 0, 12), price.At(0, 0, 8), coin.At(0, 0, 12), Ui.Primary(changing == null ? "Add to list" : "Save", add), changing == null ? null : Ui.Ghost("Cancel", () => { NewDraft(); all(); }).At(4));
            return Ui.Box(Ui.Col(Ui.Split(draftName, kinds), line.At(0, 12)), 16, Ui.Bg, 16).At(0, 12);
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
            Button ok = Ui.Primary("Confirm the list", () => { if (!Priced()) return; Go("craft", l.Seen == l.Stamp() ? "craft" : "plan"); });
            ok.HorizontalAlignment = HorizontalAlignment.Stretch;
            var foot = Ui.Col(ok.At(0, 14, 0, 6), league.Center());
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            g.Children.Add(head); g.Children.Add(foot);
            var rows = new StackPanel();
            if (l.Prices.Count == 0) rows.Children.Add(Ui.Text("Nothing here yet. Start with the modifier you look for most.", 16, Ui.Dim).At(0, 4, 0, 14));
            foreach (TabletPrice x in l.Prices.OrderByDescending(p => tab.InChaos(p)))
            {
                TabletPrice p = x;
                bool old = p.Old(app.League, DateTime.Now), twin = p.Magic && l.Prices.Any(o => !o.Magic && o.Key() == p.Key());
                string info = (p.Magic ? "Magic" : "Rare") + (p.Magic && !twin ? ", a rare counts the same" : "") + (old ? ", old price" : "");
                var words = Ui.Col(Ui.Text(Brief(p.Mods)), Ui.Text(info, 14, old ? Ui.Amber : Ui.Dim));
                Button row = Ui.ListRow(Ui.Columns(new double[] { 0, 104 }, words, Right(Ui.Text(SayPrice(p), 16, changing == p ? Ui.Ember : null, true))).At(0, 7, 0, 7), changing == p, () =>
                {
                    changing = p;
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
            TextBox box = Ui.Input(p.Price > 0 ? Num(p.Price).Replace(",", "") : "", s => { p.Price = Typed(s); Date(p); });
            AutomationProperties.SetName(box, "Price of a " + name);
            // the picture of the currency is the button that changes it
            string[] coins = { TabletConfig.Chaos, TabletConfig.Exalted, TabletConfig.Divine };
            var pic = new ContentControl { Focusable = false, Content = Icons.Get(p.Coin, 26) };
            Button coin = null;
            coin = Ui.Raw(pic, () => { p.Coin = coins[(Array.IndexOf(coins, p.Coin) + 1) % 3]; pic.Content = Icons.Get(p.Coin, 26); coin.ToolTip = p.Coin + ". Click for another currency"; }, Ui.None, Ui.Raised, Ui.Hover, 10, 40, 6);
            coin.ToolTip = p.Coin + ". Click for another currency";
            AutomationProperties.SetName(coin, "Currency: " + p.Coin);
            var look = Ui.Raw(Ui.Text(rarity == "normal" ? "Open trade search" : hint, 14, rarity == "normal" ? Ui.Ember : Ui.Dim), () => CheckPrice(new List<WantedMod>(), rarity), Ui.None, Ui.Raised, Ui.Hover, 8, 26, 4);
            look.HorizontalAlignment = HorizontalAlignment.Left;
            look.ToolTip = hint;
            return Ui.Columns(new double[] { 0, 68, 42 }, Ui.Col(Ui.Text(name), look.At(-4)), box, coin.At(2)).At(0, 4, 0, 4);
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
            var left = Ui.Col(Ui.Text("Your prices", 18, null, true), Ui.Hint("In chaos, 1 divine = " + Num(tab.ChaosPerDivine) + ". Change one and watch the plan.").At(0, 2, 0, 10));
            Action<string, string, TabletPrice> row = (name, hint, p) =>
            {
                TextBox box = Ui.Input(p.Price > 0 ? Num(Math.Round(tab.InChaos(p), 2)).Replace(",", "") : "", s => { p.Price = Typed(s); p.Coin = TabletConfig.Chaos; Date(p); fill(); });
                box.TextAlignment = TextAlignment.Right;
                AutomationProperties.SetName(box, name + ", chaos");
                left.Children.Add(Ui.Columns(new double[] { 0, 78 }, Ui.Col(Ui.Text(name), Ui.Hint(hint)), box).At(0, 5, 0, 5));
            };
            foreach (TabletPrice p in l.Prices.OrderByDescending(p => tab.InChaos(p)).ToList()) row(Brief(p.Mods), (p.Magic ? "Magic" : "Rare") + (p.Coin == TabletConfig.Chaos ? "" : ", " + SayPrice(p)), p);
            row("Normal tablet", tab.MinUses + " uses", l.Normal);
            row("Nothing good", "Rare", l.Nothing);
            return Ui.Columns(new double[] { 310, 18, 0 }, Ui.Box(Keep("planprices", left.At(0, 0, 8)), 22), null, right).At(28, 4, 24, 24);
        }

        FrameworkElement PlanPanel(TabletPlan plan, Action refresh)
        {
            TabletList l = tab.List;
            double more = plan.CraftWorth - plan.NormalWorth;
            Func<string, string, FrameworkElement> number = (name, text) => Ui.Col(Ui.Hint(name), Ui.Text(text, 26, null, true)).At(0, 0, 34);
            string verdict = plan.NormalWorth <= 0 ? "Compare it" : more > 0 ? "Crafting is better" : "Selling them as normal is better";
            TextBlock big = Right(Ui.Text(verdict, 20, more > 0 || plan.NormalWorth <= 0 ? Ui.Ink : Ui.Amber, true)), small = Right(Ui.Hint(plan.NormalWorth <= 0 ? "Type the price of a normal tablet on the left." : "100 tablets: about " + Num(Math.Round(Math.Abs(more) * 100)) + " chaos " + (more > 0 ? "more" : "less")));
            var verdicts = Ui.Col(big, small); verdicts.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Box(Ui.Split(Ui.Row(number("Sell it as normal", plan.NormalWorth > 0 ? Chaos(plan.NormalWorth) : "?"), number("Craft it, on average", Chaos(plan.CraftWorth))), verdicts), 22);

            var rows = Ui.Col(Ui.Text("What the app does with each tablet", 18, null, true),
                Ui.Hint("The number is what the tablet is worth on average after that choice, orbs already paid. The highest one wins. Click another one to decide yourself.").At(0, 2, 0, 12),
                Ui.Box(Ui.Split(Ui.Col(Ui.Text("Allow stopping at magic"), Ui.Hint("Off: a good magic tablet always gets more modifiers. On: it stays magic if that is worth more.")), Ui.Switch("Allow stopping at magic", l.StopMagic, v => { l.StopMagic = v; refresh(); }).At(16)), 14, Ui.Raised, 14).At(0, 0, 0, 14));
            foreach (TabletPlan.Row x in plan.Rows)
            {
                TabletPlan.Row r = x;
                var words = Ui.Col(Ui.Text(r.Mods.Count == 0 ? "Nothing good" : Brief(r.Mods), 16, null, true), Ui.Hint(r.Choice != r.Best ? "Your own choice" : r.Mods.Count == 0 ? "Two modifiers you did not price" : SayShare(r.Share)));
                words.VerticalAlignment = VerticalAlignment.Center;
                var choices = new UniformGrid { Rows = 1 };
                foreach (string c in new[] { TabletPlan.Keep, TabletPlan.Regal, TabletPlan.Alchemy })
                {
                    string choice = c;
                    double worth;
                    if (!r.Worth.TryGetValue(choice, out worth)) continue;
                    bool on = r.Choice == choice;
                    string name = choice == TabletPlan.Keep ? "Keep it magic" : choice == TabletPlan.Regal ? "Regal and exalt" : "Alchemy";
                    var text = Ui.Col(Ui.Text(name, 14, on ? Brushes.White : Ui.Dim), Ui.Text(Chaos(worth), 17, on ? Brushes.White : Ui.Dim, true));
                    Button b = Ui.Raw(text, () => { if (choice == r.Best) l.Own.Remove(r.Key); else l.Own[r.Key] = choice; refresh(); }, on ? Ui.Main : Ui.Raised, on ? Ui.Main : Ui.Hover, Ui.Picked, 12, 58, 14);
                    b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left;
                    AutomationProperties.SetName(b, (r.Mods.Count == 0 ? "Nothing good" : Brief(r.Mods)) + ": " + name + ", " + Chaos(worth) + (on ? ", chosen" : ""));
                    choices.Children.Add(b.At(0, 0, 8));
                }
                rows.Children.Add(Ui.Columns(new double[] { 210, 0 }, words.At(0, 0, 10), choices).At(0, 5, 0, 5));
            }
            bool rough = TabletOdds.Rough(l.Type, true) || TabletOdds.Rough(l.Type, false);
            string source = plan.Guess ? (oddsState == "loading" ? "Getting the chances..." : "The chances are not available right now, so every modifier counts as equally likely. The numbers are rough.")
                : "Chances: estimates of POE2_HTC by Dboire9, roll counts by Morce Faster. Not official." + (rough ? " For " + l.Type + " they are rough." : "");
            TextBlock credit = Ui.Text(source, 14, plan.Guess ? Ui.Amber : Ui.Dim);
            credit.VerticalAlignment = VerticalAlignment.Center;
            Button go = Ui.Primary("Looks good, craft", () => { l.Seen = l.Stamp(); Go("craft", "craft"); });
            var body = new DockPanel();
            var foot = Ui.Split(credit.At(0, 0, 18), go).At(0, 14);
            DockPanel.SetDock(foot, Dock.Bottom);
            body.Children.Add(foot); body.Children.Add(Keep("plan", rows.At(0, 0, 8)));
            var g = Page(top, Ui.Box(body, 22).At(0, 18));
            return g;
        }

        static string SayShare(double share)
        {
            return share <= 0 ? "" : share > 0.1 ? "About " + Math.Round(share * 100) + " of 100 tablets" : "About 1 of " + Num(Math.Round(1 / share)) + " tablets";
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
            var amount = new List<object> { 0, "Whole tab", 3, "Try 3 first" };
            if (tab.StoneLimit != 0 && tab.StoneLimit != 3) { amount.Add(tab.StoneLimit); amount.Add("First " + tab.StoneLimit); }
            var how = Ui.Box(Ui.Col(Ui.Text("How", 18, null, true).At(0, 0, 0, 10),
                Ui.Wrap(Ui.Seg(mode, v => { mode = v; Render(); }, 0, "Craft and sort", 1, "Craft only", 2, "Sort only").At(0, 0, 12, 10), Ui.Seg(tab.StoneLimit, v => { tab.StoneLimit = v; Changed(); }, amount.ToArray()).At(0, 0, 0, 10)),
                Ui.Text("Space between groups", 16).At(0, 8, 0, 8), Ui.Seg(l.Gaps, v => { l.Gaps = v; Changed(); }, TabletLayout.Auto, "Automatic", TabletLayout.One, "One empty slot", TabletLayout.None, "No gaps"),
                Ui.Hint(l.Gaps == TabletLayout.Auto ? "A new column for each group. When the tab gets full, one empty slot between them. When even that is too much, the cheapest groups lose their gap first."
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
            var where = Ui.Col(Ui.Text(real ? "Where they are" : "Where they will be", 18, null, true), Ui.Hint("The best price first, from the top left.").At(0, 2, 0, 8));
            for (int i = 0; i < groups.Count; i++)
            {
                TabletGroup x = groups[i];
                var name = Ui.Col(Ui.Text(NameOf(x)), real ? Ui.Hint("from column " + (x.Start / rows + 1) + ", row " + (x.Start % rows + 1) + ", " + Many(x.Count, "tablet")) : null);
                where.Children.Add(Ui.Columns(new double[] { 28, 0, 110 }, new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = ColorOf(x, i), HorizontalAlignment = HorizontalAlignment.Left }, name, x.Chaos > 0 ? Right(Ui.Text(Chaos(x.Chaos), 16, null, true)) : null).At(0, 5, 0, 5));
            }
            var draw = Ui.Col(Ui.Split(Ui.Text(real ? "Your tab after the last run" : "Your tab after the run", 18, null, true), Ui.Hint(real ? RunNote.Ago(When(l.Last), DateTime.Now) : "An example")).At(0, 0, 0, 12), TabPicture(groups, rows),
                Ui.Hint("Everything stays in this one tab. Tablets swap places, so it also works when the tab is almost full. Put new ones in any empty slot.").At(0, 14));
            var left = Keep("tabcraft", Ui.Col(top, how.At(0, 18), Ui.Box(where, 22).At(0, 18)).At(0, 0, 8));
            return Ui.Columns(new double[] { 0, 12, 420 }, left, null, Ui.Box(draw, 22).Top()).At(28, 4, 24, 24);
        }

        static DateTime When(TabletOutcome o) { DateTime d; return DateTime.TryParse(o.When, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.Now; }

        static Brush ColorOf(TabletGroup g, int i) { return g.Name == TabletGroup.Nothing ? NothingColor : g.Name == TabletGroup.Rest ? RestColor : GroupColors[i % GroupColors.Length]; }

        static FrameworkElement TabPicture(List<TabletGroup> groups, int rows)
        {
            var g = new UniformGrid { Rows = rows, Columns = rows, Width = 376, Height = 376 };
            double gap = rows > 12 ? 1 : 2;
            for (int i = 0; i < rows * rows; i++)
            {
                int slot = i % rows * rows + i / rows; // the grid is filled row by row, the tab column by column
                int at = groups.FindIndex(x => slot >= x.Start && slot < x.Start + x.Count);
                g.Children.Add(new Border { Margin = new Thickness(gap), CornerRadius = new CornerRadius(rows > 12 ? 2 : 4), Background = at < 0 ? Ui.Bg : ColorOf(groups[at], at) });
            }
            return g;
        }

        // The result: was it better than selling them as they were?
        FrameworkElement Better(TabletOutcome o)
        {
            double more = o.More();
            string title = o.Normal <= 0 ? "Worth " + Chaos(o.Worth() - o.Orbs) + " now" : Chaos(Math.Abs(more)) + (more < 0 ? " less" : " better") + " than selling them as normal";
            var p = Ui.Col(Ui.Text(title, 36, null, true), Ui.Text(Many(o.Crafted, tab.List.Type + " tablet") + " in " + o.Time + ", with your prices of today", 16, Ui.Dim).At(2, 4, 0, 20));
            double most = Math.Max(1, Math.Max(o.Normal, Math.Max(o.Worth(), o.Orbs)));
            var bars = Ui.Col(Ui.Text(Many(o.Crafted, "tablet"), 18, null, true).At(0, 0, 0, 8));
            Action<string, double, Brush> bar = (name, v, color) => bars.Children.Add(Ui.Columns(new double[] { 140, 0 }, Ui.Text(name).Top().At(0, 3),
                Ui.Row(new Border { Width = Math.Max(5, 300 * v / most), Height = 28, CornerRadius = new CornerRadius(7), Background = color }, Ui.Text(Chaos(v), 16, null, true).At(12, 3))).At(0, 7, 0, 7));
            if (o.Normal > 0) bar("Sold as normal", o.Normal, Ui.Quiet);
            bar("Crafted", o.Worth(), Ui.Fill);
            bar("Orbs used", o.Orbs, Ui.Amber);
            if (o.Expected > 0) bars.Children.Add(Ui.Hint("The plan expected about " + Chaos(o.Expected) + ". A few good tablets decide the result, so one run can be far above or below it.").At(0, 10));
            var got = Ui.Col(Ui.Text("What you got", 18, null, true).At(0, 0, 0, 6));
            foreach (TabletGroup x in o.Groups.Where(g => g.Made > 0 && g.Name != TabletGroup.Rest))
            {
                got.Children.Add(Ui.Columns(new double[] { 0, 96 }, Ui.Text(x.Made + " × " + NameOf(x)), Right(Ui.Text(Chaos(x.Made * x.Chaos), 16, null, true))));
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
                Orbs = x.UsedBy.Sum(u => u.Value * (cost.ContainsKey(u.Key) ? cost[u.Key] : 0)), Groups = x.Groups, Rows = c.GridSize
            };
        }
    }
}
