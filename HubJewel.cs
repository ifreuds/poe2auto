// The jewellery pages of the hub: Roll, the result of a run, and the Log. The loop itself is in Jewel.cs.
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
        JewelMods jewelMods = new JewelMods(new List<JewelMod>());
        List<JewelRecord> rolled = new List<JewelRecord>(); // the log, oldest first
        string jewelView = "roll", jewelPick;   // roll / log; "prefix", "suffix" or "rate" while that panel is open
        JewelRecord result;                     // of the last run, until the player goes on
        string resultText = "";
        JewelRecord logAt;                      // picked in the log, null = totals
        int logDays;                            // 0 = all
        string logKind = "";
        int rolls;                              // of the run right now
        List<Market.Rates> market;
        bool fetching, openedJewel;
        string marketProblem = "";
        DateTime fetched = DateTime.MinValue;

        static string JewelIcon(string kind) { return kind == "Ring" ? "Prismatic Ring" : kind == "Belt" ? "Heavy Belt" : "Solar Amulet"; }
        static string Div(double v) { return Math.Abs(v) < 0.005 ? "0" : v.ToString(Math.Abs(v) >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture); }
        static string Signed(double v) { return (v > 0.005 ? "+" : "") + Div(v); }
        static string A(string kind) { return (kind == "Amulet" ? "an " : "a ") + kind.ToLowerInvariant(); }
        static string OrbName(string orb, int n) { return n == 1 ? orb : orb + "s"; }

        void OpenJewel()
        {
            jewelPick = null; result = null; resultText = "";
            Go("jewel");
            if (!openedJewel) { openedJewel = true; FetchRates(false); }
        }

        FrameworkElement Jewellery()
        {
            var tabs = Ui.Seg(jewelView, v => { jewelView = v; jewelPick = null; find = ""; result = null; resultText = ""; Go("jewel"); }, "roll", "Roll", "log", "Log").Center();
            tabs.IsEnabled = !running;
            Button rate = Ui.Ghost(RateText(), () => { jewelView = "roll"; result = null; resultText = ""; jewelPick = jewelPick == "rate" ? null : "rate"; find = ""; Go("jewel"); FetchRates(false); });
            rate.HorizontalAlignment = HorizontalAlignment.Right;
            rate.IsEnabled = !running;
            return Page(TopBar("Jewellery rolling", tabs, rate), running ? Rolling() : jewelView == "log" ? LogPage() : result != null || resultText.Length > 0 ? JewelResult() : RollPage());
        }

        // ---------- roll ----------

        FrameworkElement RollPage()
        {
            string kind = jewel.Kind;
            double rate = jewel.Rate();
            var left = Ui.Col(
                Ui.Seg(kind, v => { jewel.Kind = v; jewelPick = null; find = ""; Changed(); }, "Amulet", "Amulet", "Ring", "Ring", "Belt", "Belt").Center().At(0, 4),
                Icons.Get(JewelIcon(kind), 104, true).At(0, 14, 0, 14),
                Ui.Hint("Roll with").At(6, 0, 0, 6),
                Ui.Seg(jewel.Orb, v => { jewel.Orb = v; Changed(); }, ChaosOrbs.Normal, "Chaos", ChaosOrbs.Greater, "Greater", ChaosOrbs.Perfect, "Perfect"),
                Ui.Hint("Stop after").At(6, 14, 0, 6),
                Ui.Seg(jewel.Limit, v => { jewel.Limit = v; Changed(); }, 20, "20", 100, "100", 500, "500", 0, "No limit"),
                Ui.Hint(jewel.Limit == 0 ? "It rolls until it hits or the orbs are out." : rate > 0 ? jewel.Limit + " orbs cost about " + Div(jewel.Limit / rate) + " divine." : jewel.Limit + " orbs at most, then it asks you.").At(6, 6),
                Ui.Row(Ui.Hint("One " + kind.ToLowerInvariant() + " costs"), DivineField("Cost of one " + kind.ToLowerInvariant(), jewel.CostNow(), v => jewel.Cost[kind] = v).At(10)).At(6, 12, 0, 16));
            List<string> missing = JewelMissing();
            Button start = missing.Count == 0 ? Ui.Primary("Start (F8)", StartJewel) : Ui.Primary(missing[0], () => JewelFix(missing[0]));
            start.HorizontalAlignment = HorizontalAlignment.Stretch;
            left.Children.Add(start);
            left.Children.Add(Ui.Hint("Put " + A(kind) + " in the middle slot of the currency tab first. It must be rare.").At(6, 10));
            return TwoParts(Keep("jewel-left", left), Ui.Box(jewelPick == "rate" ? Keep("rate", RatePanel()) : jewelPick != null ? JewelPicker() : Targets(), 28));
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
            jewelView = "roll"; result = null; resultText = ""; jewelPick = "suffix"; find = "";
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
                p.Children.Add(Ui.Add("Add " + affix, () => { jewelPick = affix; find = ""; Render(); }));
                return p;
            };
            var top = Ui.Col(Ui.Text("Stop when one of these lands", 24, null, true), Ui.Hint("One hit is enough. Move the slider to ask for a better tier, T1 is the best.").At(0, 4, 0, 20));
            return Keep("targets-" + jewel.Kind, Ui.Col(top, Ui.Columns(new double[] { 0, 16, 0 }, side("prefix"), null, side("suffix"))).At(0, 0, 8));
        }

        FrameworkElement TargetCard(JewelWanted w, JewelMod m)
        {
            int n = m.Tiers.Count;
            var tier = Ui.Text("", 14, null, true);
            var range = Ui.Hint("");
            Action see = () =>
            {
                int low = w.Lowest(m);
                tier.Text = low == n && n > 1 ? "Any tier" : low == 1 ? "Only T1" : "T" + low + " or better";
                JewelTier t = m.Tiers[low - 1];
                range.Text = (low > 1 ? "From " : "") + t.Text + ". Needs item level " + t.Level + ".";
            };
            see();
            UIElement slide = n < 2 ? null : new Bar("Tier", 0, n - 1, 1, n - w.Lowest(m), v => { w.MaxTier = v == 0 ? 0 : n - v; see(); }).At(0, 2, 8);
            var worth = Ui.Row(Ui.Hint("Sells for"), DivineField("Price with " + m.Text, w.Worth, v => w.Worth = v).At(10));
            var card = Ui.Box(Ui.Col(Ui.Split(Ui.Text(m.Text), Ui.Icon(Ui.Cross, "Remove", () => { jewel.Now().Remove(w); Changed(); })), tier, slide, range.At(0, 0, 8, 8), worth), 0, Ui.Raised, 14);
            card.Padding = new Thickness(16, 4, 6, 12);
            return card.At(0, 0, 0, 10);
        }

        // A price in Divine Orbs. Empty = 0.
        FrameworkElement DivineField(string name, double value, Action<double> set)
        {
            TextBox b = Ui.Input(value > 0 ? value.ToString("0.###", CultureInfo.InvariantCulture) : "", s =>
            {
                double v;
                set(double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0);
            });
            b.Width = 84; b.Height = 38;
            b.Background = Ui.Hover;
            b.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return Ui.Row(b, Icons.Get(ChaosOrbs.Divine, 26).At(8));
        }

        FrameworkElement JewelPicker()
        {
            string affix = jewelPick;
            List<JewelWanted> now = jewel.Now();
            List<Choice> all = jewelMods.For(jewel.Kind).Where(m => m.Affix == affix).Select(m => new Choice
            {
                Id = m.Id(), Text = m.Text, Side = m.Tiers.Count == 1 ? "1 tier" : m.Tiers.Count + " tiers", Small = "Best: " + m.Tiers[0].Text
            }).ToList();
            List<string> mine = now.Select(w => w.Mod).ToList();
            return Picker(all, mine, new List<string>(), (id, on) =>
            {
                if (on) { mine.Add(id); now.Add(new JewelWanted { Mod = id }); }
                else { mine.Remove(id); now.RemoveAll(w => w.Mod == id); }
            }, affix == "prefix" ? "Prefixes" : "Suffixes", () => { jewelPick = null; Changed(); });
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
            p.Children.Add(Ui.Field("Source", Ui.Seg(jewel.RateByHand, v => { jewel.RateByHand = v; if (!v) UseRates(); Changed(); if (!v) FetchRates(true); }, false, "Live market", true, "My own")));
            if (!jewel.RateByHand)
            {
                var names = new List<string>();
                if (market != null) names.AddRange(market.Select(m => m.League));
                if (jewel.League.Length > 0 && !names.Contains(jewel.League)) names.Insert(0, jewel.League);
                var list = new List<object>();
                foreach (string n in names.Take(6)) { list.Add(n); list.Add(n); }
                if (list.Count > 0) p.Children.Add(Ui.Field("League", Ui.Seg(jewel.League, v => { jewel.League = v; UseRates(); Changed(); }, list.ToArray())));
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
                p.Children.Add(Ui.Row(Ui.Second(fetching ? "Loading" : "Refresh", () => FetchRates(true)), Ui.Hint(marketProblem.Length > 0 ? marketProblem : when).At(14)).At(116, 6));
            return p;
        }

        void UseRates()
        {
            if (market == null || market.Count == 0 || jewel.RateByHand) return;
            Market.Rates r = market.FirstOrDefault(m => m.League == jewel.League);
            if (r == null && jewel.League.Length == 0) r = market.FirstOrDefault(m => m.League == tab.League) ?? market[0];
            if (r == null) { marketProblem = "No trades in " + jewel.League + " in the last hours. The old rate is kept."; return; }
            marketProblem = "";
            jewel.League = r.League;
            jewel.PerDivine = new Dictionary<string, double>(r.PerDivine);
            jewel.RateTime = fetched.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        // At most once per hour, because the feed has one file per hour.
        void FetchRates(bool now)
        {
            if (demo || fetching || jewel.RateByHand || !now && (DateTime.Now - fetched).TotalMinutes < 60) return;
            fetching = true;
            if (page == "jewel" && jewelPick == "rate") Render();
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
                    if (got != null) { market = got; fetched = DateTime.Now; UseRates(); }
                    else marketProblem = "Could not load the market data" + (jewel.Rate() > 0 ? ", the old rate is kept. " : ". ") + problem;
                    // a page that is being typed in must not be built again
                    if (page == "jewel" && !running && !(System.Windows.Input.Keyboard.FocusedElement is TextBox)) Render();
                });
            }) { IsBackground = true };
            t.Start();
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
            Rect_ screen = GameScreen();
            var c = new WaystoneConfig();
            app.Apply(c, ChaosOrbs.All, screen);
            TabRef tabAt = ser.Deserialize<TabRef>(ser.Serialize(app.Currency));
            System.Drawing.Point orbAt = app.Slot(run.Orb, screen).P, itemAt = app.Slot(Layout.Item.Name, screen).P;
            logFile = "jewel.log";
            lock (log) log.Clear();
            Log("=== START: " + run.Kind + ", " + run.Orb + ", limit " + run.Limit + " (AutoCraft " + Version + ") ===");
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
            var p = Ui.Col(Icons.Get(JewelIcon(jewel.Kind), 96, true), Ui.Text("Rolling", 18, Ui.Ember, true).Center().At(0, 14), Ui.Text(rolls.ToString(), 72, null, true).Center(),
                Ui.Text(jewel.Limit > 0 ? "of " + jewel.Limit + " orbs" : "orbs", 16, Ui.Dim).Center(), Ui.Second("Stop (F9)", () => stopFlag = true).Center().At(0, 30));
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }

        FrameworkElement JewelResult()
        {
            JewelRecord r = result;
            bool hit = r != null && r.IsHit() && resultText.Length == 0;
            string kind = jewel.Kind.ToLowerInvariant();
            var p = new StackPanel { MaxWidth = 780 };
            if (hit)
            {
                p.Children.Add(Ui.Columns(new double[] { 120, 0 }, Icons.Get(JewelIcon(r.Kind), 100, true).At(-8), Ui.Col(Ui.Text("Hit after " + r.Spent + " " + OrbName(r.Orb, r.Spent), 32, null, true), Ui.Text(r.Hit, 20, Ui.Ember, true).At(0, 6))));
                p.Children.Add(Ui.Row(Ui.Primary("Roll the next " + kind + " (F8)", StartJewel), Ui.Second("Change what to stop on", LeaveResult).At(12)).At(0, 24, 0, 4));
                p.Children.Add(Ui.Hint("Take this one out and put the next one in the middle slot first.").At(2, 6, 0, 22));
            }
            else
            {
                p.Children.Add(Message(Ui.Amber, resultText, r != null ? "Continue goes on with the same " + kind + " and the same entry in the log." : "", Ui.Primary(r != null ? "Continue (F8)" : "Try again (F8)", StartJewel).At(24)).At(0, 0, 0, 14));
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
            if (!inLog) return p;
            TextBox note = Ui.Input(r.Note, s => r.Note = s);
            note.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(note, "Note");
            p.Children.Add(Ui.Field("Note", note.At(0, 0, 10)));
            if (r.Wanted.Count > 0) p.Children.Add(Ui.Field("Looked for", Ui.Text(string.Join("\n", r.Wanted.ToArray()), 14)));
            p.Children.Add(Ui.Field("Rate", Ui.Text(r.PerDivine > 0 ? "1 divine = " + Div(r.PerDivine) + " " + r.Orb + (r.League.Length > 0 ? ", " + r.League : "") : "Unknown", 14)));
            return p;
        }

        static string Ended(JewelRecord r) { return r.IsHit() ? r.Hit : r.Result == "out" ? "Out of orbs" : r.Result == "limit" ? "Limit reached" : r.Result == "error" ? "Stopped by a problem" : "Stopped by you"; }

        FrameworkElement LogPage()
        {
            List<JewelRecord> shown = rolled.Where(r => (logKind.Length == 0 || r.Kind == logKind) && (logDays == 0 || r.Time() >= DateTime.Now.Date.AddDays(1 - logDays))).Reverse().ToList();
            if (logAt != null && !shown.Contains(logAt)) logAt = null;
            var list = Ui.Col(
                Ui.Seg(logDays, v => { logDays = v; Render(); }, 1, "Today", 7, "7 days", 0, "All time").At(0, 4, 0, 8),
                Ui.Seg(logKind, v => { logKind = v; Render(); }, "", "All", "Amulet", "Amulets", "Ring", "Rings", "Belt", "Belts").At(0, 0, 0, 14),
                Ui.ListRow(Ui.Text("Total", 16, null, true), logAt == null, () => { logAt = null; Render(); }, 44).At(0, 0, 0, 6));
            foreach (JewelRecord x in shown.Take(200)) // more would make the page slow
            {
                JewelRecord r = x;
                var words = Ui.Col(Ui.Limit(Ui.Text(r.Base, 16, null, true), 176), Ui.Limit(Ui.Hint(Ended(r)), 176));
                words.VerticalAlignment = VerticalAlignment.Center;
                var g = Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Get(JewelIcon(r.Kind), 34).At(-8), words), Ui.Text(r.NoPrice() || r.NoRate() ? "?" : Signed(r.Profit()), 16, r.NoPrice() || r.NoRate() ? Ui.Dim : Gain(r.Profit()), true)).At(0, 8, 0, 8);
                list.Children.Add(Ui.ListRow(g, r == logAt, () => { logAt = r; Render(); }).At(0, 0, 0, 2));
            }
            if (shown.Count > 200) list.Children.Add(Ui.Hint("Only the newest 200 are listed. The total counts all.").At(14, 8));
            return TwoParts(Keep("jewel-log", list), Ui.Box(logAt != null ? Keep("record", RecordPage(logAt)) : TotalPage(shown), 28));
        }

        FrameworkElement RecordPage(JewelRecord r)
        {
            string when = r.Time().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
            var top = Ui.Split(Ui.Col(Ui.Text(r.Base, 24, null, true), Ui.Hint(when + ", item level " + r.Level + ", " + Ended(r))), Ui.Icon(Ui.Bin, "Delete this entry", () =>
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
