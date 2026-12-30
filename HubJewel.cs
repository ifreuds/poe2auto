// The gear pages of the hub: Roll, the gear type and base, the result of a run, and the Log. The loop itself is in Jewel.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Rect_ = System.Drawing.Rectangle;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        JewelConfig jewel = new JewelConfig();
        JewelMods jewelMods = new JewelMods(new GearData());
        List<JewelRecord> rolled = new List<JewelRecord>(); // the log, oldest first
        string jewelView = "roll", jewelPick;   // roll / log; "gear", "mods", "rate" or "league" while that panel is open
        JewelRecord result;                     // of the last run, until the player goes on
        string resultText = "";
        JewelRecord logAt;                      // picked in the log, null = totals
        int logDays;                            // 0 = all
        string logKind = "";
        int rolls;                              // of the run right now

        static string Div(double v) { return Math.Abs(v) < 0.005 ? "0" : v.ToString(Math.Abs(v) >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture); }
        static string Signed(double v) { return (v > 0.005 ? "+" : "") + Div(v); }
        static string OrbName(string orb, int n) { return n == 1 ? orb : orb + "s"; }

        void OpenJewel()
        {
            if (jewelMods.Kinds.Count == 0) { Toast("gear-data.json is missing. Keep the .json files next to AutoCraft.exe.", null, null); return; }
            jewelPick = null; result = null; resultText = "";
            UseRates(); // the league may have been changed on another page
            FetchRates(false);
            Go("jewel");
        }

        void FetchRates(bool again) { if (!jewel.RateByHand) FetchMarket(again); }

        void JewelPicking() { jewelView = "roll"; result = null; resultText = ""; jewelPick = "mods"; find = ""; }

        FrameworkElement Gear()
        {
            var tabs = Ui.Seg(jewelView, v => { jewelView = v; jewelPick = null; find = ""; result = null; resultText = ""; Go("jewel"); }, "roll", "Roll", "log", "Rolling log", "craft", "Crafting log").Center();
            tabs.IsEnabled = !running;
            Button rate = Ui.Ghost(RateText(), () => { jewelView = "roll"; result = null; resultText = ""; jewelPick = jewelPick == "rate" ? null : "rate"; find = ""; FetchRates(false); Go("jewel"); });
            rate.HorizontalAlignment = HorizontalAlignment.Right;
            rate.IsEnabled = !running;
            return Page(TopBar("Gear rolling", tabs, rate), running ? Rolling() : jewelView == "log" ? LogPage() : jewelView == "craft" ? CraftPage() : result != null || resultText.Length > 0 ? JewelResult() : jewelPick == "mods" ? JewelPicker() : jewelPick == "gear" ? GearPage() : RollPage());
        }

        // ---------- roll ----------

        FrameworkElement RollPage()
        {
            string kind = jewel.Kind;
            double rate = jewel.Rate();
            GearBase now = BaseNow(kind);
            var words = Ui.Col(Ui.Text(jewelMods.Name(kind), 18, null, true), Ui.Hint(now.Name), Ui.Hint(now.Needs()), Ui.Text("Change", 14, Ui.Ember).At(0, 6));
            words.VerticalAlignment = VerticalAlignment.Center;
            Button what = Ui.Raw(Ui.Columns(new double[] { 112, 0 }, Icons.Art(now.Art, 100, true).At(0, 0, 12), words), () => { jewelPick = "gear"; find = ""; Render(); }, Ui.Panel, Ui.Raised, Ui.Hover, 14, 128, 12);
            what.HorizontalAlignment = HorizontalAlignment.Stretch; what.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(what, "Change the gear type, now " + jewelMods.Name(kind));
            var left = Ui.Col(what.At(0, 4, 0, 18),
                Ui.Hint("Roll with").At(6, 0, 0, 6),
                Ui.Seg(jewel.Orb, v => { jewel.Orb = v; Changed(); }, ChaosOrbs.Normal, "Chaos", ChaosOrbs.Greater, "Greater", ChaosOrbs.Perfect, "Perfect"),
                Ui.Hint("Stop after").At(6, 14, 0, 6),
                Ui.Seg(jewel.Limit, v => { jewel.Limit = v; Changed(); }, 20, "20", 100, "100", 500, "500", 0, "No limit"),
                Ui.Hint(jewel.Limit == 0 ? "It rolls until it hits or the orbs are out." : rate > 0 ? jewel.Limit + " orbs cost about " + Div(jewel.Limit / rate) + " divine." : jewel.Limit + " orbs at most, then it asks you.").At(6, 6),
                Ui.Row(Ui.Hint("One item costs"), DivineField("Cost of one item", jewel.CostNow(), v => jewel.Cost[kind] = v).At(10)).At(6, 12, 0, 16));
            List<string> missing = JewelMissing();
            Button start = missing.Count == 0 ? Ui.Primary("Start (F8)", StartJewel) : Ui.Primary(missing[0], () => JewelFix(missing[0]));
            start.HorizontalAlignment = HorizontalAlignment.Stretch;
            left.Children.Add(start);
            left.Children.Add(Ui.Hint("Put " + jewelMods.Kind(kind).Phrase() + " in the middle slot of the currency tab first. It must be rare.").At(6, 10));
            return TwoParts(Keep("jewel-left", left), Ui.Box(jewelPick == "rate" ? Keep("rate", RatePanel()) : jewelPick == "league" ? Keep("jewel-league", LeaguePanel(() => { jewelPick = "rate"; UseRates(); Changed(); })) : Targets(), 28));
        }

        // The base that was picked or rolled last, or else the best normal one.
        GearBase BaseNow(string kind)
        {
            string name;
            GearBase b = jewel.Bases.TryGetValue(kind, out name) ? jewelMods.Base(name) : null;
            return b != null && b.Kind == kind ? b : jewelMods.Bases(kind).FirstOrDefault() ?? new GearBase();
        }

        void UseKind(string kind) { jewel.Kind = kind; Changed(); }

        // ---------- gear type and base ----------

        FrameworkElement GearPage()
        {
            GearKind now = jewelMods.Kind(jewel.Kind);
            var types = new StackPanel();
            foreach (IGrouping<string, GearKind> g in jewelMods.Kinds.GroupBy(k => k.Group))
            {
                types.Children.Add(Ui.Hint(g.Key).At(14, types.Children.Count > 0 ? 14 : 4, 0, 6));
                foreach (IGrouping<string, GearKind> t in g.GroupBy(k => k.Type))
                {
                    List<GearKind> parts = t.ToList();
                    bool on = now.Type == t.Key;
                    types.Children.Add(Ui.ListRow(Ui.Columns(new double[] { 50, 0 }, Icons.Art(BaseNow((on ? now : parts[0]).Id).Art, 38).At(-6), Ui.Text(t.Key, 16, null, on)), on,
                        () => { if (on) return; find = ""; UseKind((parts.FirstOrDefault(k => k.Variant == now.Variant) ?? parts[0]).Id); }, 48).At(0, 0, 4, 2));
                }
            }
            List<GearKind> variants = jewelMods.Kinds.Where(k => k.Type == now.Type).ToList();
            var top = new DockPanel();
            Button done = Ui.Primary("Done", () => { jewelPick = null; find = ""; Render(); }).At(16);
            DockPanel.SetDock(done, Dock.Right);
            var title = Ui.Text(now.Type, 24, null, true);
            DockPanel.SetDock(title, Dock.Left);
            top.Children.Add(done); top.Children.Add(title);
            var rows = new StackPanel();
            string mine = BaseNow(now.Id).Name;
            Action fill = () =>
            {
                rows.Children.Clear();
                string[] words = find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (IGrouping<string, GearBase> g in jewelMods.Bases(now.Id).Where(b => words.All(w => (b.Name + " " + b.Implicit).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).GroupBy(b => b.Rune()))
                {
                    if (g.Key.Length > 0) rows.Children.Add(Ui.Hint(g.Key).At(14, 16, 0, 6));
                    foreach (GearBase x in g)
                    {
                        GearBase b = x;
                        bool on = b.Name == mine;
                        var text = Ui.Col(Ui.Text(b.Name, 16, null, true), Ui.Hint(b.Needs() + (b.Stats.Length > 0 ? ". " + b.Stats : "")), b.Implicit.Length > 0 ? Ui.Text(b.Implicit, 14, Ui.Ink) : null);
                        text.VerticalAlignment = VerticalAlignment.Center;
                        Button row = Ui.ListRow(Ui.Columns(new double[] { 76, 0, 28 }, Icons.Art(b.Art, 60).At(-8), text, on ? Ui.Line(Ui.Check, 20, Ui.Ember) : null).At(0, 6, 0, 6), on, () => { jewel.Bases[now.Id] = b.Name; jewelPick = null; find = ""; Changed(); }, 72);
                        System.Windows.Automation.AutomationProperties.SetName(row, b.Name + (on ? ", picked" : ""));
                        rows.Children.Add(row.At(0, 0, 8, 2));
                    }
                }
                if (rows.Children.Count == 0) rows.Children.Add(Ui.Text("Nothing found", 16, Ui.Dim).At(14, 6));
            };
            fill();
            TextBox box = Ui.Input(find, s => { find = s; fill(); });
            System.Windows.Automation.AutomationProperties.SetName(box, "Search bases");
            var hint = Ui.Text("Search", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search = new Grid();
            search.Children.Add(box); search.Children.Add(hint);
            top.Children.Add(search.At(20));
            var head = Ui.Col(top, variants.Count < 2 ? null : Ui.Seg(now.Id, v => { find = ""; UseKind(v); }, variants.SelectMany(k => new object[] { k.Id, k.Part() }).ToArray()).At(0, 16),
                Ui.Hint("The modifiers depend on the type" + (variants.Count > 1 ? " chosen here" : "") + ", not on the base. Any of these bases works.").At(2, 12, 0, 12));
            return TwoParts(Keep("gear-types", types), Ui.Box(Page(head, Keep("bases-" + now.Id, rows)), 24));
        }

        const string NoTab = "Set the currency tab", NoMods = "Pick a modifier";

        List<string> JewelMissing()
        {
            var m = new List<string>();
            if (jewel.Now().Count == 0) m.Add(NoMods);
            if (!app.Currency.Tab.Set) m.Add(NoTab);
            return m;
        }

        void JewelFix(string missing)
        {
            if (missing == NoTab) { settingsAt = "currency"; slotAt = null; Go("settings"); return; }
            JewelPicking();
            Render();
        }

        FrameworkElement Targets()
        {
            Func<string, FrameworkElement> side = affix =>
            {
                var p = Ui.Col(Ui.Text(affix == "prefix" ? "Prefix" : "Suffix", 18, null, true).At(2, 0, 0, 10));
                foreach (JewelWanted w in jewel.Now().ToList())
                {
                    JewelMod m = jewelMods.Get(jewel.Kind, w.Mod);
                    if (m != null && m.Affix == affix) p.Children.Add(TargetCard(w, m));
                }
                p.Children.Add(Ui.Add("Add " + affix, () => { JewelPicking(); Render(); }));
                return p;
            };
            var top = Ui.Col(Ui.Text("Stop when one of these lands", 24, null, true), Ui.Hint("One hit is enough. Move the slider to ask for a better tier, T1 is the best.").At(0, 4, 0, 20));
            return Keep("targets-" + jewel.Kind, Ui.Col(top, Ui.Columns(new double[] { 0, 16, 0 }, side("prefix"), null, side("suffix"))).At(0, 0, 8));
        }

        readonly HashSet<string> tiersOpen = new HashSet<string>(); // modifiers whose tiers are all shown

        FrameworkElement TargetCard(JewelWanted w, JewelMod m)
        {
            int n = m.Tiers.Count;
            var tier = Ui.Text("", 14, null, true);
            var table = new StackPanel();
            var range = Ui.Hint("");
            Action see = () =>
            {
                int low = w.Lowest(m);
                tier.Text = low == n && n > 1 ? "Any tier" : low == 1 ? "Only T1" : "T" + low + " or better";
                JewelTier t = m.Tiers[low - 1];
                range.Text = (low > 1 ? "From " : "") + t.Text + ". Needs item level " + t.Level + ".";
                table.Children.Clear();
                if (!tiersOpen.Contains(m.Id())) return;
                for (int i = 0; i < n; i++)
                {
                    int at = i + 1;
                    JewelTier x = m.Tiers[i];
                    Brush color = at <= low ? Ui.Ink : Ui.Quiet;
                    Button row = Ui.ListRow(Ui.Columns(new double[] { 36, 0, 62 }, Ui.Text("T" + at, 14, color, true), Ui.Text(x.Text, 14, color), Ui.Text("level " + x.Level, 14, color)), at == low, () => { w.MaxTier = at == n ? 0 : at; Changed(); }, 32);
                    row.Padding = new Thickness(8, 0, 4, 0);
                    row.ToolTip = "\"" + x.Name + "\", item level " + x.Level + ". Click to stop on T" + at + (at > 1 ? " or better." : ".");
                    table.Children.Add(row);
                }
            };
            see();
            UIElement slide = n < 2 ? null : new Bar("Tier", 0, n - 1, 1, n - w.Lowest(m), v => { w.MaxTier = v == 0 ? 0 : n - v; see(); }).At(0, 2, 8);
            bool open = tiersOpen.Contains(m.Id());
            Button tiers = Ui.Ghost(open ? "Hide tiers" : "Show all " + n + " tiers", () => { if (!tiersOpen.Remove(m.Id())) tiersOpen.Add(m.Id()); Render(); });
            var worth = Ui.Row(Ui.Hint("Sells for"), DivineField("Price with " + m.Text, w.Worth, v => w.Worth = v, Ui.Picked).At(10));
            var card = Ui.Box(Ui.Col(Ui.Split(Ui.Text(m.Text), Ui.Icon(Ui.Cross, "Remove", () => { jewel.Now().Remove(w); Changed(); })), tier, slide, range.At(0, 0, 8, 4), n < 2 ? null : tiers.At(-12), table.At(-8, 0, 0, 8), worth), 0, Ui.Raised, 14);
            card.Padding = new Thickness(16, 4, 6, 12);
            return card.At(0, 0, 0, 10);
        }

        // A price in Divine Orbs. Empty = 0.
        FrameworkElement DivineField(string name, double value, Action<double> set, Brush back = null)
        {
            TextBox b = Ui.Input(value > 0 ? value.ToString("0.###", CultureInfo.InvariantCulture) : "", s =>
            {
                double v;
                set(double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0);
            }, 16, false, back);
            b.Width = 84; b.Height = 38;
            b.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return Ui.Row(b, Icons.Get(ChaosOrbs.Divine, 26).At(8));
        }

        FrameworkElement JewelPicker()
        {
            List<JewelWanted> now = jewel.Now();
            List<ModChoice> all = jewelMods.For(jewel.Kind).Select(m => new ModChoice
            {
                Id = m.Id(), Text = m.Text, Prefix = m.Affix == "prefix", Small = (m.Tiers.Count == 1 ? "1 tier" : m.Tiers.Count + " tiers") + ", best " + m.Tiers[0].Text + " from item level " + m.Tiers[0].Level,
                Tip = string.Join("\n", m.Tiers.Select((t, i) => "T" + (i + 1) + "  " + t.Text + ", item level " + t.Level).ToArray())
            }).ToList();
            return PickPage(ModPicker(Ui.Text(jewelMods.Name(jewel.Kind) + " modifiers", 24, null, true), all, id => now.Any(w => w.Mod == id), id => "",
                id => { if (now.RemoveAll(w => w.Mod == id) == 0) now.Add(new JewelWanted { Mod = id }); },
                () => { jewelPick = null; find = ""; Changed(); }));
        }

        // ---------- exchange rate ----------

        string RateText()
        {
            double r = jewel.Rate();
            return r <= 0 ? (fetching ? "Loading the rate" : "Set the exchange rate") : r >= 1 ? "1 divine = " + Div(r) + " " + ShortOrb() : "1 " + ShortOrb() + " = " + Div(1 / r) + " divine";
        }

        string ShortOrb() { return jewel.Orb.Replace(" Orb", "").ToLowerInvariant(); }

        FrameworkElement RatePanel()
        {
            string when = jewel.RateByHand ? "Typed in by you." : jewel.RateTime.Length > 0 ? "From the in-game currency exchange, " + jewel.RateTime + "." : "";
            var p = Ui.Col(
                Ui.Split(Ui.Text("Exchange rate", 24, null, true), Ui.Primary("Done", () => { jewelPick = null; Changed(); })),
                Ui.Hint("It is saved with every item, so the log knows what your orbs were worth at that time.").At(0, 6, 0, 22));
            p.Children.Add(Ui.Field("Source", Ui.Seg(jewel.RateByHand, v => { jewel.RateByHand = v; UseRates(); FetchRates(false); Changed(); }, false, "Live market", true, "My own")));
            if (!jewel.RateByHand)
            {
                Button league = Ui.Second(app.League.Length > 0 ? app.League : "Choose your league", () => { jewelPick = "league"; Render(); });
                p.Children.Add(Ui.Field("League", league));
                if (jewel.Rate() > 0 && app.League.Length > 0 && jewel.League != app.League)
                    p.Children.Add(Ui.Text("No rates for " + app.League + " yet. These are from " + jewel.League + ". For a private league, choose My own and type yours.", 14, Ui.Amber).At(116, 0, 0, 16));
            }
            foreach (string o in ChaosOrbs.All)
            {
                string orb = o;
                double r;
                jewel.PerDivine.TryGetValue(orb, out r);
                UIElement value;
                if (jewel.RateByHand)
                {
                    TextBox b = Ui.Input(r > 0 ? r.ToString("0.###", CultureInfo.InvariantCulture) : "", s =>
                    {
                        double v;
                        jewel.PerDivine[orb] = double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0;
                    });
                    b.Width = 100;
                    System.Windows.Automation.AutomationProperties.SetName(b, orb + " for 1 divine");
                    value = b;
                }
                else value = Ui.Text(r > 0 ? Div(r) : "No trades", 18, r > 0 ? Ui.Ink : Ui.Dim, true);
                p.Children.Add(Ui.Row(Icons.Get(ChaosOrbs.Divine, 34), Ui.Text("1  =", 16, Ui.Dim).At(10, 0, 14), value, Icons.Get(orb, 34).At(12, 0, 10), Ui.Text(orb, 16, Ui.Dim)).At(116, 0, 0, 14));
            }
            if (!jewel.RateByHand)
                p.Children.Add(Ui.Row(Ui.Second(fetching ? "Loading" : "Refresh", () => { FetchRates(true); Render(); }), Ui.Hint(marketProblem.Length > 0 ? marketProblem : when).At(14)).At(116, 6));
            return p;
        }

        void UseRates()
        {
            if (market == null || market.Count == 0 || jewel.RateByHand) return;
            Market.Rates r = market.FirstOrDefault(m => m.League == app.League);
            if (r == null) return; // private, or no trades: the old rate is kept
            jewel.League = r.League;
            jewel.PerDivine = new Dictionary<string, double>(r.PerDivine);
            jewel.RateTime = marketTime.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        // ---------- run ----------

        void StartJewel()
        {
            if (running || demo) return;
            Save();
            List<string> missing = JewelMissing();
            if (missing.Count > 0) { Flash(missing[0], "", Ui.Amber); JewelFix(missing[0]); return; }
            FetchRates(false);
            JewelConfig run = ser.Deserialize<JewelConfig>(ser.Serialize(jewel));
            if (run.RateByHand) run.League = app.League;
            Rect_ screen = GameScreen();
            var c = new WaystoneConfig();
            app.Apply(c, ChaosOrbs.All, screen);
            TabRef tabAt = ser.Deserialize<TabRef>(ser.Serialize(app.Currency));
            System.Drawing.Point orbAt = app.Slot(run.Orb, screen).P, itemAt = app.Slot(Layout.Item.Name, screen).P;
            logFile = "jewel.log";
            lock (log) log.Clear();
            Log("=== START: " + jewelMods.Name(run.Kind) + ", " + run.Orb + ", limit " + run.Limit + " (AutoCraft " + Version + ") ===");
            foreach (JewelWanted w in run.Now()) { JewelMod m = jewelMods.Get(run.Kind, w.Mod); if (m != null) Log("Stops on " + m.Affix + " " + w.Title(m)); }
            result = null; resultText = ""; rolls = 0; jewelPick = null; jewelView = "roll";
            JewelRunner x = null;
            DateTime start = DateTime.Now;
            Go(c, tabAt.Tab.P, game =>
            {
                x = new JewelRunner(run, jewelMods, game, Log, tabAt, orbAt, itemAt, c.TabWaitMs);
                x.OnRoll = n => OnUi(delegate
                {
                    if (!running) return;
                    rolls = n;
                    double cost = run.Rate() > 0 ? n / run.Rate() : 0;
                    if (strip != null) strip.Say(n + (run.Limit > 0 ? " of " + run.Limit : "") + " orbs" + (cost > 0 ? ", " + Div(cost) + " divine" : ""), "F9 stops", run.Orb, run.Limit > 0 ? n / (double)run.Limit : 0);
                    if (WindowState != WindowState.Minimized) Render();
                });
                x.Run();
            }, (end, error, time) =>
            {
                if (x != null)
                {
                    if (error && x.Result == "stopped") x.Result = "error";
                    if (!jewel.RateByHand) { run.PerDivine = jewel.PerDivine; run.League = jewel.League; } // it may have been refreshed during the run
                    if (x.Item != null && jewelMods.Base(x.Item.Base) != null) jewel.Bases[run.Kind] = jewelMods.Base(x.Item.Base).Name;
                    result = JewelLog.Add(rolled, x, run, jewelMods, start, (int)time.TotalSeconds, end);
                }
                bool hit = x != null && x.Result == "hit";
                resultText = hit ? "" : end ?? "Stopped";
                if (result != null) app.LastRun = result.Base + ", " + result.Spent + " " + OrbName(result.Orb, result.Spent) + (hit ? ", hit" : ", no hit");
                Save();
                Flash(hit ? x.Hit.ToString() : resultText, hit ? "Hit after " + result.Spent : "Stopped", hit ? Ui.Ember : Ui.Amber);
            });
        }

        FrameworkElement Rolling()
        {
            var p = Ui.Col(Icons.Art(BaseNow(jewel.Kind).Art, 96, true), Ui.Text("Rolling", 18, Ui.Ember, true).Center().At(0, 14), Ui.Text(rolls.ToString(), 72, null, true).Center(),
                Ui.Text(jewel.Limit > 0 ? "of " + jewel.Limit + " orbs" : "orbs", 16, Ui.Dim).Center(), Ui.Second("Stop (F9)", () => stopFlag = true).Center().At(0, 30));
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }

        FrameworkElement JewelResult()
        {
            JewelRecord r = result;
            bool hit = r != null && r.IsHit() && resultText.Length == 0;
            var p = new StackPanel { MaxWidth = 780 };
            if (hit)
            {
                p.Children.Add(Ui.Columns(new double[] { 120, 0 }, Icons.Art(ArtOf(r), 100, true).At(-8), Ui.Col(Ui.Text("Hit after " + r.Spent + " " + OrbName(r.Orb, r.Spent), 32, null, true), Ui.Text(r.Hit, 20, Ui.Ember, true).At(0, 6))));
                p.Children.Add(Ui.Row(Ui.Primary("Roll the next one (F8)", StartJewel), Ui.Second("Change what to stop on", LeaveResult).At(12)).At(0, 24, 0, 4));
                p.Children.Add(Ui.Hint("Take this one out and put the next one in the middle slot first.").At(2, 6, 0, 22));
            }
            else
            {
                p.Children.Add(Message(Ui.Amber, resultText, r != null ? "Continue goes on with the same item and the same entry in the log." : "", Ui.Primary(r != null ? "Continue (F8)" : "Try again (F8)", StartJewel).At(24)).At(0, 0, 0, 14));
                p.Children.Add(Ui.Ghost("Change what to stop on", LeaveResult).At(0, 0, 0, 14));
            }
            if (r != null) p.Children.Add(RecordView(r, false));
            p.Children.Add(Ui.Ghost(details ? "Hide details" : "Show details", () => { details = !details; Render(); }).At(0, 14));
            if (details)
            {
                string text;
                lock (log) text = log.ToString();
                p.Children.Add(Ui.Box(new TextBox { Text = text, IsReadOnly = true, Background = Ui.None, Foreground = Ui.Dim, BorderThickness = new Thickness(0), FontSize = 14, TextWrapping = TextWrapping.Wrap }, 20).At(0, 12));
            }
            return Ui.Scroll(p.At(24, 24, 24, 40));
        }

        void LeaveResult() { result = null; resultText = ""; Render(); }

        // ---------- log ----------

        static FrameworkElement Tile(string name, string value, string small, Brush color = null)
        {
            var v = Ui.Text(value, 26, color, true);
            v.TextWrapping = TextWrapping.NoWrap;
            return Ui.Box(Ui.Col(Ui.Hint(name), v.At(0, 4, 0, 2), Ui.Hint(small)), 16, Ui.Raised, 14).At(0, 0, 10, 10);
        }

        static UIElement Tiles(params FrameworkElement[] tiles)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            foreach (FrameworkElement t in tiles) g.Children.Add(t);
            return g;
        }

        static Brush Gain(double v) { return v < -0.005 ? Ui.Amber : Ui.Ink; }

        // Everything about one item. Prices can be changed later, for example after it was sold.
        FrameworkElement RecordView(JewelRecord r, bool inLog)
        {
            var tiles = new ContentControl { Focusable = false };
            Action see = () => tiles.Content = Tiles(
                Tile("Orbs used", r.Spent.ToString(), Duration(TimeSpan.FromSeconds(r.Seconds))),
                Tile("They cost", r.NoRate() ? "?" : Div(r.SpentDivine), r.NoRate() ? "no exchange rate" : "divine"),
                Tile(r.IsHit() ? "Sells for" : "Worth now", r.NoPrice() ? "?" : Div(r.Worth), r.NoPrice() ? "add a price below" : "divine"),
                Tile(r.NoPrice() ? "Break-even at" : r.Profit() < -0.005 ? "Loss" : "Profit", r.NoPrice() ? Div(r.Cost + r.SpentDivine) : Signed(r.Profit()), "divine", r.NoPrice() ? null : Gain(r.Profit())));
            see();
            var p = Ui.Col(tiles);
            p.Children.Add(Ui.Wrap(
                Ui.Row(Ui.Text("Item cost", 16, Ui.Dim), DivineField("Item cost", r.Cost, v => { r.Cost = v; see(); }).At(10)).At(0, 0, 32, 8),
                Ui.Row(Ui.Text("Sells for", 16, Ui.Dim), DivineField("Sells for", r.Worth, v => { r.Worth = v; see(); }).At(10)).At(0, 0, 0, 8)).At(2, 8, 0, 10));
            var mods = new StackPanel();
            foreach (string s in r.Mods.OrderBy(m => m))
            {
                string text = s.Length > 2 ? s.Substring(2) : s;
                bool good = r.IsHit() && text == r.Hit;
                mods.Children.Add(Ui.Columns(new double[] { 70, 0 }, Ui.Hint(s.StartsWith("P") ? "Prefix" : "Suffix"), Ui.Text(text, 16, good ? Ui.Ember : Ui.Ink, good)).At(0, 3));
            }
            p.Children.Add(Ui.Box(mods, 18, Ui.Raised, 14).At(0, 0, 10, 10));
            Button go = Ui.Second(crafts.Any(c => c.Of(r)) ? "Open in the crafting log" : "Keep crafting, log the steps", () => CraftFrom(r));
            p.Children.Add(go.At(0, 4, 0, 14));
            if (!inLog) return p;
            TextBox note = Ui.Input(r.Note, s => r.Note = s);
            note.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(note, "Note");
            p.Children.Add(Ui.Field("Note", note.At(0, 0, 10)));
            if (r.Wanted.Count > 0) p.Children.Add(Ui.Field("Looked for", Ui.Text(string.Join("\n", r.Wanted.ToArray()), 14)));
            p.Children.Add(Ui.Field("Rate", Ui.Text(r.PerDivine > 0 ? "1 divine = " + Div(r.PerDivine) + " " + r.Orb + (r.League.Length > 0 ? ", " + r.League : "") : "Unknown", 14)));
            return p;
        }

        string ArtOf(JewelRecord r) { return (jewelMods.Base(r.Base) ?? BaseNow(r.Kind)).Art; }
        string GroupOf(JewelRecord r) { GearKind k = jewelMods.Kind(r.Kind); return k == null ? "Other" : k.Group; }

        static string Ended(JewelRecord r) { return r.IsHit() ? r.Hit : r.Result == "out" ? "Out of orbs" : r.Result == "limit" ? "Limit reached" : r.Result == "error" ? "Stopped by a problem" : "Stopped by you"; }

        FrameworkElement LogPage()
        {
            List<JewelRecord> shown = rolled.Where(r => (logKind.Length == 0 || GroupOf(r) == logKind) && (logDays == 0 || r.Time() >= DateTime.Now.Date.AddDays(1 - logDays))).Reverse().ToList();
            if (logAt != null && !shown.Contains(logAt)) logAt = null;
            List<string> groups = rolled.Select(GroupOf).Distinct().OrderBy(g => jewelMods.Kinds.FindIndex(k => k.Group == g)).ToList();
            var list = Ui.Col(
                Ui.Seg(logDays, v => { logDays = v; Render(); }, 1, "Today", 7, "7 days", 0, "All time").At(0, 4, 0, 8),
                groups.Count < 2 ? null : Ui.Seg(logKind, v => { logKind = v; Render(); }, new object[] { "", "All" }.Concat(groups.SelectMany(g => new object[] { g, g })).ToArray()).At(0, 0, 0, 14),
                Ui.ListRow(Ui.Text("Total", 16, null, true), logAt == null, () => { logAt = null; Render(); }, 44).At(0, 0, 0, 6));
            foreach (JewelRecord x in shown.Take(200)) // more would make the page slow
            {
                JewelRecord r = x;
                var words = Ui.Col(Ui.Limit(Ui.Text(r.Base, 16, null, true), 176), Ui.Limit(Ui.Hint(Ended(r)), 176));
                words.VerticalAlignment = VerticalAlignment.Center;
                var g = Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Art(ArtOf(r), 34).At(-8), words), Ui.Text(r.NoPrice() || r.NoRate() ? "?" : Signed(r.Profit()), 16, r.NoPrice() || r.NoRate() ? Ui.Dim : Gain(r.Profit()), true)).At(0, 8, 0, 8);
                list.Children.Add(Ui.ListRow(g, r == logAt, () => { logAt = r; Render(); }).At(0, 0, 0, 2));
            }
            if (shown.Count > 200) list.Children.Add(Ui.Hint("Only the newest 200 are listed. The total counts all.").At(14, 8));
            return TwoParts(Keep("jewel-log", list), Ui.Box(logAt != null ? Keep("record", RecordPage(logAt)) : TotalPage(shown), 28));
        }

        FrameworkElement RecordPage(JewelRecord r)
        {
            string when = r.Time().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
            var top = Ui.Split(Ui.Col(Ui.Text(r.Base, 24, null, true), Ui.Hint(when + ", " + jewelMods.Name(r.Kind) + ", item level " + r.Level + ", " + Ended(r))), Ui.Icon(Ui.Bin, "Delete this entry", () =>
            {
                int at = rolled.IndexOf(r);
                rolled.Remove(r); logAt = null;
                Changed();
                Toast("Entry deleted: " + r.Base, "Undo", () => { rolled.Insert(Math.Min(at, rolled.Count), r); logAt = r; Changed(); });
            }));
            return Ui.Col(top.At(0, 0, 8, 18), RecordView(r, true)).At(0, 0, 4);
        }

        FrameworkElement TotalPage(List<JewelRecord> l)
        {
            if (l.Count == 0) return Ui.Text(rolled.Count == 0 ? "Nothing here yet. Every item you roll is added by itself." : "Nothing in this selection.", 16, Ui.Dim).Center();
            JewelTotals t = JewelTotals.Of(l);
            var p = Ui.Col(Ui.Text(l.Count + (l.Count == 1 ? " item" : " items"), 24, null, true).At(0, 0, 0, 18),
                Tiles(
                    Tile(t.Profit < -0.005 ? "Loss" : "Profit", Signed(t.Profit), "divine", Gain(t.Profit)),
                    Tile("Average per item", Signed(t.PerItem), "divine", Gain(t.PerItem)),
                    Tile("Hits", t.Hits + " of " + l.Count, (100 * t.Hits / l.Count) + "%"),
                    Tile("Orbs for one hit", t.Hits == 0 ? "-" : Div(Math.Round(t.Spent / (double)t.Hits, 1)), t.Hits == 0 ? "no hit yet" : "on average"),
                    Tile("Orbs used", t.Spent.ToString(), "all kinds"),
                    Tile("They cost", Div(t.SpentDivine), "divine"),
                    Tile("Items cost", Div(t.Cost), "divine"),
                    Tile("Sells for", Div(t.Worth), "divine")));
            if (t.NoPrice > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.NoPrice + (t.NoPrice == 1 ? " hit has" : " hits have") + " no price yet, so " + (t.NoPrice == 1 ? "it is" : "they are") + " left out of the divine numbers.", 14)).At(0, 10));
            if (t.NoRate > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.NoRate + (t.NoRate == 1 ? " item was" : " items were") + " rolled without an exchange rate, so the orbs count as free.", 14)).At(0, 10));
            p.Children.Add(Ui.Hint("The log is only on this PC, in jewel-log.json next to AutoCraft.exe.").At(4, 14));
            return Keep("jewel-total", p);
        }
    }
}
