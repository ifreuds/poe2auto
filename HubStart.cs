// Starts the hub, or takes a picture of each of its pages with made-up settings.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoCraft
{
    static class HubStart
    {
        public static void Run()
        {
            Hub.ReadEarly();
            var a = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            a.DispatcherUnhandledException += (s, e) =>
            {
                try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"), DateTime.Now + " " + e.Exception + Environment.NewLine); } catch { }
                MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n\nIt is written to error.log next to AutoCraft.exe.", "AutoCraft");
                e.Handled = true;
            };
            a.Run(new Hub());
        }
    }

    static class HubShots
    {
        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            try
            {
                int missing = Icons.Download(n => { });
                missing += Icons.ArtNow(Hub.DemoArts().Concat(Hub.DemoMarketArts()));
                File.WriteAllText(Path.Combine(dir, "icons.txt"), missing + " icons missing, " + Hub.OddsCheck());
                var a = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var h = new Hub(true) { Left = 0, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual };
                h.Show();
                Hub.ShotDir = dir;
                h.Demo((name, w) => Save(w, Path.Combine(dir, name + ".png")));
                h.Close();
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); return 1; }
        }

        static void Save(Window w, string file)
        {
            w.UpdateLayout();
            w.Dispatcher.Invoke((Action)(() => { }), DispatcherPriority.ApplicationIdle);
            bool strip = w is Strip || w is OverGame || w is WheelWindow;
            var what = strip ? (FrameworkElement)w.Content : (FrameworkElement)((Canvas)w.Content).Children[0];
            double edge = strip ? 20 : 0;
            var v = new DrawingVisual();
            double wide = what.ActualWidth + 2 * edge, high = what.ActualHeight + 2 * edge;
            using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRectangle(strip ? Ui.Track : w.Background, null, new Rect(0, 0, wide, high));
                d.DrawRectangle(new VisualBrush(what) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(-edge, -edge, wide, high) }, null, new Rect(0, 0, wide, high));
            }
            var b = new RenderTargetBitmap((int)wide, (int)high, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            var p = new PngBitmapEncoder();
            p.Frames.Add(BitmapFrame.Create(b));
            using (FileStream f = File.Create(file)) p.Save(f);
        }
    }

    public partial class Hub
    {
        // Is the page with the tablet estimates still there and readable? Says only how many it found.
        internal static string OddsCheck()
        {
            try { return TabletOdds.Download(TabletMods.Load(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tablet-mods.json")))).Weights.Count + " tablet estimates found"; }
            catch (Exception e) { return "tablet estimates not available: " + e.Message; }
        }

        internal static string ShotDir = "";

        // Walks through the pages the way a player would.
        internal void Demo(Action<string, Window> shot)
        {
            Action<string> take = n => { Render(); shot(n, this); };
            app = new AppSettings { LastRun = "545 waystones in 19 min", LastAt = "way" }; FirstWheel();
            way = new WaystoneConfig { Rules = WaystoneConfig.DefaultRules() };
            tab = new TabletConfig { League = "Standard" };
            app.League = "Conquerors of Wraeclast"; app.Leagues = new List<string> { "Conquerors of Wraeclast", "HC Conquerors of Wraeclast", "Early Access", "Standard" };
            take("01-home");
            page = "craft"; take("02-craft-not-ready");
            view = "setup"; take("03-setup-first");
            inFolder = true; take("04-setup-folder");
            Capture(Current(), new Pt(300, 104)); Capture(Current(), new Pt(746, 200));
            foreach (Spot s in Spots().Skip(1).Take(4).ToList()) { setupAt = s.Id; Capture(Current(), new Pt(740, 220)); }
            take("05-setup-some");
            setupAt = "slots"; take("06-setup-slots");
            setupAt = "options"; way.SkipVaalAtEffectiveness = 40; take("07-setup-options");
            page = "settings"; take("08-settings-currency");
            Capture(Current(), new Pt(750, 104));
            slotAt = "Chaos Orb"; Capture(Current(), new Pt(70, 440)); take("09-settings-slot");
            slotAt = null;
            answers = Layout.Currency.ToDictionary(c => c.Name, c => new SlotCheck.Answer { Name = c.Name, Ok = c.Name != "Regal Orb" && c.Name != "Mirror of Kalandra", Found = c.Name == "Mirror of Kalandra" ? null : c.Name == "Regal Orb" ? "Chaos Orb" : c.Name });
            take("10-settings-checked");
            settingsAt = "bag"; take("11-settings-bag");
            settingsAt = "keys"; take("12-settings-keys");
            app.Keys["price"] = "Ctrl+D"; app.Keys["item"] = "Ctrl+Shift+F7"; keyAsk = "start"; take("12-settings-keys-asking"); keyAsk = null; app.Keys.Clear();
            settingsAt = "league"; take("12-settings-league");
            newest = new Release { Version = Version }; settingsAt = "update"; take("12-settings-updated");
            newest = new Release { Version = "99.0", Notes = new List<string> { "Updates inside the app, no more unzipping.", "Rules can be dragged." } }; take("12-settings-update");
            updateProblem = "The download is damaged or not the right file."; take("12-settings-update-failed"); updateProblem = "";
            page = "home"; take("01-home-update"); newest = null; take("01-home-ready"); app.MenuHidden = true; take("01-home-folded"); app.MenuHidden = false; page = "settings";
            foreach (Spot s in Spots().Where(x => !x.Ok).ToList()) s.Tab.Tab = new Pt(740, 300);
            page = "craft"; view = "craft"; take("13-craft-ready");
            view = "sort"; take("14-sorting-start");
            way.Rules = new List<SortRule>
            {
                new SortRule { Target = "T16 sell", Tier = 16, MinDrop = 140, MinEffectiveness = 40 }, new SortRule { Target = "T16", Tier = 16 }, new SortRule { Target = "T14", Tier = 14 },
                new SortRule { Target = "T15 bossing", Tier = 15, MinDrop = 140 }, new SortRule { Target = "T15 juiced", Tier = 15, MinEffectiveness = 40 }, new SortRule { Target = "T15 corrupt", Tier = 15 }
            };
            foreach (Spot s in Spots().Where(x => !x.Ok).ToList()) s.Tab.Tab = new Pt(740, 300);
            take("14-sorting");
            DragTest(shot);
            way.Rules[0].Must.Add("Infernal"); way.Rules[0].Never.AddRange(new[] { "of Smothering", "of Exposure" });
            SortRule first = way.Rules[0]; way.Rules.RemoveAt(0); way.Rules.Insert(1, first); picked = 1;
            take("15-sorting-warning");
            more = true; take("16-sorting-more"); more = false;
            picking = "must"; take("17-modifiers"); picking = "never"; find = "resist"; take("17-modifiers-search"); picking = null; find = "";
            MoveTo(1, 0);
            if (way.Rules[0] != first || picked != 0) throw new Exception("moving a rule lost the selection");
            running = true; now = Step.Of("Exalted Orb: 310 of 524", false); view = "craft"; take("18-running"); running = false;
            last = new RunResult { Finished = true, Count = 545, Time = "19 min", Sorted = new Dictionary<string, int> { { "T16", 49 }, { "T15 corrupt", 401 }, { "T15 bossing", 26 }, { "T14", 60 } }, Left = 9, Used = new Dictionary<string, int> { { "Scroll of Wisdom", 24 }, { "Orb of Alchemy", 276 }, { "Exalted Orb", 985 }, { "Vaal Orb", 545 } } };
            take("19-result");
            last = new RunResult { Error = true, End = "Out of currency: Exalted Orb.", Count = 310, Time = "11 min", Used = new Dictionary<string, int> { { "Exalted Orb", 620 } } };
            take("20-stopped"); last = null;
            kind = "tab"; view = "lists"; take("21-tab-lists-empty");
            const string omens = "Ritual Favours in Map have (35-70)% increased chance to be Omens", again = "Ritual Altars in Map allow rerolling Favours (1-3) additional times", tribute = "Monsters Sacrificed at Ritual Altars in Map grant (18-30)% increased Tribute";
            Press(this, "New Ritual list");
            if (tab.Lists.Count != 1 || view != "prices" || tab.List.Type != "Ritual") throw new Exception("a click on a tablet does not make its list");
            take("21-tab-marks-empty");
            // made-up rolls and estimates, only for the picture
            view = "odds"; oddsState = "failed"; take("22-odds-none");
            var dice = new Random(5);
            foreach (string t in new[] { "Ritual", "Breach" })
                for (int i = 0; i < (t == "Ritual" ? 180 : 40); i++)
                {
                    List<TabletMod> side = tabMods.For(t).Where(m => m.IsPrefix == (i % 2 == 0)).ToList();
                    tabRolls.Add(new TabletRoll { Type = t, Orb = TabletOrbs.Transmute, Got = new List<RollGot> { new RollGot { Mod = side[Math.Min(dice.Next(side.Count), dice.Next(side.Count))].Text, Prefix = i % 2 == 0 } } });
                }
            tabOdds = new TabletOdds { Patch = "sample", Read = "2026-12-01" };
            foreach (TabletMod m in tabMods.All) tabOdds.Weights[m.Text] = 100 * dice.Next(1, 10);
            take("22-odds-rolls"); goalType = "Breach"; take("22-odds-rough"); rollWay = TabletRolls.Later; take("22-odds-later");
            log.Clear(); for (int i = 1; i <= 3000; i++) log.AppendLine("[10:00:00] " + i + ": +25(20-29) to maximum Life; +12(10-15)% to Fire Resistance; +31(28-33) to Strength; Adds 2 to 5 Fire Damage; +8 to Spirit");
            view = "craft"; details = true; last = new RunResult { Tablets = true, Finished = true, Count = 200, Time = "21 min" };
            var clock = System.Diagnostics.Stopwatch.StartNew(); take("22-odds-details"); Console.WriteLine("details of 3000 lines: " + clock.ElapsedMilliseconds + " ms");
            if (clock.ElapsedMilliseconds > 4000) throw new Exception("the details of a long run are slow: " + clock.ElapsedMilliseconds + " ms");
            details = false; last = null; log.Clear();
            rollWay = TabletRolls.First; goalType = "Ritual"; tabOdds = null; tabRolls = new TabletRolls(); view = "sort";
            // the tablet flow, by pressing what the player presses
            view = "prices"; Render(); UpdateLayout();
            foreach (TabletMod m in tabMods.All) { if (tabOdds == null) tabOdds = new TabletOdds { Patch = "sample", Read = "2026-12-01" }; tabOdds.Weights[m.Text] = 100 * dice.Next(1, 10); }
            tabOdds.Weights[again] = 40;
            Render(); UpdateLayout();
            Action<string, string> mark = (mod, level) => Press(this, tabMods.Get(mod).Short + ": " + level);
            Press(this, "Craft with these");
            if (view != "prices") throw new Exception("crafting starts without a good modifier");
            const string rareMobs = "Map has (25-35)% increased number of Rare Monsters";
            mark(again, "Top"); mark(omens, "Good"); mark(tribute, "With others"); mark(rareMobs, "With others"); mark("Map contains an additional Shrine", "Good"); mark("Map contains an additional Shrine", "Good, marked");
            toast.Child = null;
            if (tab.List.Marks.Count != 4 || tab.List.LevelOf(omens) != TabletMark.Good) throw new Exception("marking made " + tab.List.Marks.Count);
            take("22-tab-marks");
            if (Inside<Border>(this).Count(x => (x.ToolTip as string) == omens) != 1) throw new Exception("a line does not show the words of the game");
            Press(this, "High rolls of " + tabMods.Get(omens).Short); tab.List.Marks.First(m => m.Mod == omens).High = 60; take("22-tab-marks-high");
            root.Width = 1920; root.Height = 1010; take("22-tab-marks-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            Press(this, "Craft with these");
            if (view != "craft") throw new Exception("the marks open " + view);
            take("24-tab-craft-setup");
            foreach (Spot s in Spots().Where(x => !x.Ok).ToList()) s.Tab.Tab = new Pt(740, 300);
            tab.ChangeGridSize(24); take("24-tab-craft"); Press(this, "Exact amount"); take("24-tab-craft-exact"); if (tab.StoneLimit != 20) throw new Exception("exact amount starts with " + tab.StoneLimit); Press(this, "Test 10"); if (tab.StoneLimit != 10) throw new Exception("test 10 is " + tab.StoneLimit); Press(this, "Space between prices"); take("24-tab-craft-gaps"); Press(this, "Space between prices"); Press(this, "Auto detect"); if (tab.StoneLimit != 0) throw new Exception("auto detect is " + tab.StoneLimit);
            running = true; now = Step.Of("Regal Orb: 12 of 38", true); take("24-tab-running"); running = false;
            view = "found"; take("25-tab-found-none");
            // a run with made-up tablets, sorted the way the app sorts them
            var o = new TabletOutcome { When = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Time = "4 min", Crafted = 60, Orbs = 5, Rows = 24 };
            var rolled = new List<TabletItem>();
            for (int i = 0; i < 60; i++)
            {
                var it = new TabletItem { IsTablet = true, Type = "Ritual", Rarity = "Rare", UsesLeft = 10 };
                while (it.Mods.Count < 4)
                {
                    bool pre = it.Mods.Count % 2 == 0;
                    string[] often = pre ? new[] { rareMobs } : new[] { omens, tribute, again };
                    List<TabletMod> side = tabMods.For("Ritual").Where(m => m.IsPrefix == pre && it.Has(m) == null && !it.Mods.Any(y => m.Group.Length > 0 && y.Mod.Group == m.Group)).ToList();
                    TabletMod got = side.FirstOrDefault(m => often.Contains(m.Text) && dice.Next(6) == 0) ?? side[dice.Next(side.Count)];
                    it.Mods.Add(new RolledMod { Mod = got, IsPrefix = pre, Roll = got.HasRange ? dice.Next(got.Lowest, got.Highest + 1) : 0 });
                }
                rolled.Add(it);
            }
            TabletPlan plan = MakePlan(tab);
            int at = 0;
            foreach (TabletKind k in plan.InOrder(rolled.Select(x => plan.Kind(x)))) { foreach (TabletItem it in rolled.Where(x => plan.Kind(x) == k)) o.Add(it, at++, o.Found.Count < 40 ? "n" : o.Found.Count < 52 ? "m" : "r", true); at = (at + 23) / 24 * 24; }
            tab.List.Last = o;
            take("25-tab-found");
            List<Came> came = CameOut(plan);
            if (came.Sum(x => x.All.Count) != 60 || came.Count < 6) throw new Exception("the tablets of the last run make " + came.Count + " groups");
            // the price is typed into the field of the row
            string best = Brief(came[0].Kind.Mods);
            TextBox field = Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Price of a " + best);
            field.Focus(); field.Text = "10"; field.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, field, null) { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });
            if (tab.List.Prices.Count != 1 || tab.List.Prices[0].Price != 10 || MakePlan(tab).Kind(came[0].All[0].Item).Own == null) throw new Exception("typing a price saved " + tab.List.Prices.Count);
            Action<string[], bool, double, string> price = (mods, magic, amount, coin) => tab.List.Put(new TabletPrice { Mods = mods.Select(m => new WantedMod { Mod = m, Min = 0 }).ToList(), Magic = magic, Price = amount, Coin = coin, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League });
            price(new[] { again }, true, 10, TabletConfig.Divine); price(new[] { omens }, false, 20, TabletConfig.Chaos); price(new[] { omens, tribute }, false, 30, TabletConfig.Chaos); price(new[] { again, omens }, false, 20, TabletConfig.Divine);
            tab.List.Normal.Price = 3; tab.List.Nothing.Price = 2; tab.List.Magic.Price = 3;
            // prices that say something about the marks: a good one that never pays without a top one, and a combination below normal
            foreach (Came x in CameOut(MakePlan(tab)).Where(x => x.Kind.Good && x.Kind.Own == null && x.Kind.Mods.All(m => tab.List.LevelOf(m.Mod) < TabletMark.Top)).Take(4)) tab.List.Put(new TabletPrice { Mods = x.Kind.Mods, Price = 1, Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League });
            TabletTotal sum = MakePlan(tab).Total(o);
            if (sum.Count != 60 || !sum.Counted || sum.Normal + sum.Magic + sum.Rare != 60 || sum.Magic != 12 || sum.Start <= 0 || sum.Now <= 0) throw new Exception("the total counts " + sum.Count + ", " + sum.Normal + ", " + sum.Magic + ", " + sum.Rare);
            take("25-tab-found-priced"); root.Width = 1920; root.Height = 1010; take("25-tab-found-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            Render(); UpdateLayout();
            if (Buttons(this).Any(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Show the rest")) { Press(this, "Show the rest"); take("25-tab-found-rest"); seenRest = false; }
            int better = MakePlan(tab).Advice(o.Read("Ritual", tabMods).Select(t => t.Item), p => true).Count(a => !a.Few);
            Console.WriteLine("marks to change: " + better);
            if (better > 0)
            {
                Press(this, "Why?"); take("25-tab-found-why");
                string marks = string.Join(",", tab.List.Marks.Select(m => m.Level.ToString()).ToArray());
                Press(this, better == 1 ? "Change this mark" : "Change " + better + " marks"); take("25-tab-found-changed");
                if (string.Join(",", tab.List.Marks.Select(m => m.Level.ToString()).ToArray()) == marks) throw new Exception("the marks did not change");
                if (Math.Abs(MakePlan(tab).Total(o).Now - sum.Now) > 0.01) throw new Exception("other marks change the total");
                Press(this, "Undo"); toast.Child = null;
                if (string.Join(",", tab.List.Marks.Select(m => m.Level.ToString()).ToArray()) != marks) throw new Exception("undo keeps the new marks");
            }
            int made = o.Crafted; o.Crafted = 0; take("25-tab-found-sorted"); o.Crafted = made;
            tab.List.Alone.Add(new TabletPrice { Magic = true, Price = 12, Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League, Mods = { new WantedMod { Mod = omens } } });
            view = "prices"; asked = omens; take("22-tab-marks-alone"); asked = "";
            // a price typed on the first page is the one of step 3, and the colours follow without a new page
            Render(); UpdateLayout();
            TextBox low = Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Price of a Normal tablet");
            low.Focus(); low.Text = "14"; low.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, low, null) { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });
            Button cell = Buttons(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Price alone, ") && (x.ToolTip + "").Contains("alone on a magic"));
            if (tab.List.Normal.Price != 14 || !(cell.ToolTip + "").Contains("not more than")) throw new Exception("the base price: " + tab.List.Normal.Price + ", " + cell.ToolTip);
            tab.List.Normal.Price = 3;
            // a combination of modifiers that were never marked
            int prices = tab.List.Prices.Count;
            List<TabletMod> free = tabMods.For("Ritual").Where(m => tab.List.LevelOf(m.Text) == 0).ToList();
            TabletMod one = free.First(m => m.IsPrefix), two = free.First(m => !m.IsPrefix && m.HasRange);
            Press(this, "Add a combination");
            Press(this, "Pick " + one.Short); Press(this, "Pick " + two.Short); UpdateLayout();
            TextBox sum2 = Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Price of a combination");
            sum2.Text = "90"; take("22-tab-marks-add");
            sum2 = Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Price of a combination"); if (sum2.Text != "90") throw new Exception("the price is lost");
            Press(this, "Add it");
            if (tab.List.Prices.Count != prices + 1 || !MakePlan(tab).Prices.Any(x => x.ByHand && x.Mods.Count == 2)) throw new Exception("the combination is not used");
            take("22-tab-marks-added"); toast.Child = null; view = "plan"; take("23-tab-plan-added"); view = "prices";
            tab.List.Prices.RemoveAll(x => x.ByHand);
            // the same modifiers with a split roll are one entry
            tab.List.Marks.First(m => m.Mod == omens).High = 50;
            List<TabletPrice> keepPrices = tab.List.Prices.ToList();
            tab.List.Prices.RemoveAll(x => x.Mods.Any(m => m.Mod == omens));
            view = "found"; take("25-tab-found-split");
            Came two2 = CameOut(MakePlan(tab)).First(x => x.Kind.Mods.Any(m => m.Mod == omens && m.Min == 50));
            Action<int> both = min => tab.List.Put(new TabletPrice { Mods = two2.Kind.Mods.Select(m => new WantedMod { Mod = m.Mod, Min = m.Mod == omens ? min : m.Min }).ToList(), Price = 25, Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League });
            both(0); both(50); take("25-tab-found-same"); Press(this, "Split by roll");
            if (tab.List.Prices.Count(x => x.Price == 25) != 1) throw new Exception("split by roll keeps both prices");
            tab.List.Prices = keepPrices; tab.List.Marks.First(m => m.Mod == omens).High = 0;
            // the price book of a friend
            foreach (TabletPrice x in new[] { tab.List.Normal, tab.List.Magic, tab.List.Nothing }) { x.Date = DateTime.Now.ToString("yyyy-MM-dd"); x.League = app.League; }
            TabletBook present = TabletBook.Read(TabletBook.Of(tab.List, app.League).Message(), tabMods);
            if (present == null || present.Prices.Count != tab.List.Prices.Count) throw new Exception("the price book is not complete");
            int listsBefore = tab.Lists.Count;
            gift = null; giftText = ""; view = "book"; take("26-tab-book-box"); giftText = TabletBook.Of(tab.List, app.League).Message().Replace("_", "").Replace("-", "").Replace("ACP1:", "ACP1:x"); take("26-tab-book-damaged"); giftText = "";
            // what a friend without any list does, with the real clipboard
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            {
                List<TabletList> ownLists = tab.Lists; var big = new TabletList { Type = "Abyss" }; var luck = new Random(3); List<TabletMod> can = tabMods.For("Abyss");
                while (big.Prices.Count < 50) { var x = new TabletPrice { Price = luck.Next(1, 90), Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League, Mods = can.OrderBy(m => luck.Next()).Take(3).Select(m => new WantedMod { Mod = m.Text }).ToList() }; if (x.Problem(tabMods).Length == 0) big.Put(x); }
                tab.Lists = new List<TabletList>();
                foreach (string end in new[] { "", "\r\nhave fun" })
                {
                    Clipboard.SetText(TabletBook.Of(big, app.League).Message() + end);
                    view = "lists"; Render(); UpdateLayout(); Press(this, "Add a friend's prices"); UpdateLayout();
                    if (gift == null || gift.Prices.Count != 50) throw new Exception("the copied prices were not found");
                    Press(this, "Add as a new list"); toast.Child = null;
                    if (tab.Lists.Count != 1 || tab.Lists[0].Prices.Count != 50) throw new Exception("the copied prices were not added");
                    tab.Lists.Clear();
                }
                Clipboard.SetText("something else"); view = "lists"; Render(); UpdateLayout(); Press(this, "Add a friend's prices"); UpdateLayout();
                Inside<TextBox>(this).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "The text from your friend").Text = TabletBook.Of(big, app.League).Message(); UpdateLayout();
                if (gift == null || gift.Prices.Count != 50) throw new Exception("the pasted prices were not found");
                gift = null; tab.Lists = ownLists; tab.ListAt = 0; Console.WriteLine("price book through the clipboard: ok");
            }
            OpenGift(present); take("26-tab-book"); Press(this, "Into " + tab.List.Name); take("26-tab-book-into"); Press(this, "A new list"); Press(this, "Add as a new list");
            if (tab.Lists.Count != listsBefore + 1 || tab.List.Prices.Count != present.Prices.Count) throw new Exception("the price book is not a new list");
            Press(this, "Undo"); toast.Child = null;
            if (tab.Lists.Count != listsBefore) throw new Exception("undo keeps the list of the friend");
            o = tab.List.Last;
            // the list follows the tab, whatever the prices are by now
            view = "found"; Render(); UpdateLayout();
            List<Came> lie = CameOut(MakePlan(tab)).Where(x => x.Kind.Good).ToList();
            if (!asInTab || !lie.Select(x => x.All.Min(t => t.Slot)).SequenceEqual(lie.Select(x => x.All.Min(t => t.Slot)).OrderBy(s => s))) throw new Exception("the list is not in the order of the tab");
            List<TabletPrice> beforeStack = tab.List.Prices.Select(p => ser.Deserialize<TabletPrice>(ser.Serialize(p))).ToList();
            foreach (Came x in lie.Take(3)) tab.List.Put(new TabletPrice { Mods = x.Kind.Mods, Magic = x.Kind.Magic, Price = 30, Coin = TabletConfig.Chaos, Date = DateTime.Now.ToString("yyyy-MM-dd"), League = app.League });
            take("29-tab-found-stack"); tab.List.Prices = beforeStack;
            // one tablet of the picture
            view = "found"; Render(); UpdateLayout();
            TabletSeen square = CameOut(MakePlan(tab)).First(x => x.Kind.Good).All[0];
            toast.Child = TabletCard(square, () => { }); take("27-tab-slot"); Press(this, "Add price");
            if (mix == null || mix.Mods.Count != square.Item.Mods.Count || mixFrom != "found") throw new Exception("the tablet is not on the combination page");
            toast.Child = null; take("27-tab-slot-add"); Press(this, "Cancel");
            if (view != "found" || mix != null) throw new Exception("cancel does not go back to the picture");
            // shared combinations
            string eff = tabMods.All.First(m => m.Short == "Monster Effectiveness").Text, exp = tabMods.All.First(m => m.Short == "Experience").Text, shr = tabMods.All.First(m => m.Short == "Extra Shrine").Text;
            List<TabletPrice> ownPrices = tab.List.Prices.ToList();
            view = "lists"; take("27-tab-lists-shared");
            StartShared(); mix.Mods.AddRange(new[] { eff, exp, shr }.Select(m => new WantedMod { Mod = m })); mix.Price = 90; Date(mix); take("27-tab-shared-add"); Press(this, "Add it");
            if (tab.Shared.Count != 1 || mix != null) throw new Exception("the shared combination was not added");
            TabletPrice general = new TabletPrice { Mods = { new WantedMod { Mod = eff }, new WantedMod { Mod = shr } }, Price = 25, Coin = TabletConfig.Chaos }; Date(general); tab.List.Put(general);
            toast.Child = null; take("27-tab-shared"); Press(this, "Use on every tablet, " + Brief(general.Mods));
            if (tab.Shared.Count != 2 || tab.List.Prices.Contains(general)) throw new Exception("the price was not moved to the shared ones");
            take("27-tab-shared-two"); Press(this, "Undo"); toast.Child = null;
            if (tab.Shared.Count != 1 || !tab.List.Prices.Contains(general)) throw new Exception("undo did not bring the price back");
            tab.List.Prices = ownPrices;
            StartMix(); mixAll = true; mix.Mods.AddRange(new[] { eff, shr }.Select(m => new WantedMod { Mod = m })); take("27-tab-mix-every"); mix = null; mixAll = false;
            view = "plan"; take("27-tab-plan-shared");
            TabletPrice aged = tab.List.Prices[0]; string agedDate = aged.Date, agedLeague = aged.League;
            aged.Date = "2026-11-12"; aged.League = "Old League"; tab.List.Normal.Date = ""; tab.List.Normal.League = ""; tab.Shared[0].League = "Old League"; tab.Shared[0].Date = "2026-11-12";
            take("28-tab-old-saved"); view = "found"; take("28-tab-old-found"); view = "prices"; take("28-tab-old-marks"); view = "shared"; take("28-tab-old-shared"); view = "plan"; Render(); UpdateLayout();
            Press(this, "Still right, " + Brief(aged.Mods)); toast.Child = null;
            if (aged.League != app.League || IsOld(aged)) throw new Exception("still right did not date the price");
            aged.Date = agedDate; aged.League = agedLeague; Date(tab.List.Normal); view = "lists"; take("27-tab-lists-one"); tab.Shared.Clear();
            view = "worth"; take("25-tab-result");
            var clock2 = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 10; i++) { lastPlan = null; MakePlan(tab); } Console.WriteLine("a tablet plan takes " + clock2.ElapsedMilliseconds / 10.0 + " ms");
            ManyPrices();
            // past runs
            OpenPast(tab.List.Type); take("30-tab-past-one");
            if (pastRuns.Count != 1 || pastRuns[0].Count != 60 || Math.Abs(pastRuns[0].More - MakePlan(tab).Total(tab.List.Last).More) > 0.01) throw new Exception("the run is not in the list of the past runs");
            OpenPast(tab.List.Type); if (pastRuns.Count != 1) throw new Exception("one run is listed twice");
            string[] others = { "Abyss", "Breach", "Ritual", "Abyss" };
            for (int i = 0; i < others.Length; i++)
            {
                TabletPast x = ser.Deserialize<TabletPast>(ser.Serialize(pastRuns.Last()));
                x.Type = x.Name = others[i]; x.When = DateTime.Now.AddDays(-1 - 3 * i).ToString("yyyy-MM-ddTHH:mm:ss"); x.Count = 20 + 15 * i; x.Now = i == 1 ? 60 : 300 + 90 * i; x.Start = 140 + 40 * i; x.Open = 0; x.League = app.League;
                pastRuns.Insert(0, x);
            }
            OpenPast(""); take("30-tab-past"); root.Width = 1920; root.Height = 1010; take("30-tab-past-big"); root.Width = MenuWidth + 960; root.Height = 740; take("30-tab-past-small"); root.Width = MenuWidth + PageWidth;
            Press(this, "Run of Breach, " + DayOf(pastRuns.First(x => x.Type == "Breach"))); take("30-tab-past-less");
            Press(this, "Delete this run"); if (pastRuns.Count != 4) throw new Exception("the run was not deleted"); Press(this, "Undo"); toast.Child = null;
            if (pastRuns.Count != 5) throw new Exception("undo did not bring the run back");
            pastRuns.Clear(); OpenPast("");
            view = "craft"; take("25-tab-where"); root.Width = 1920; root.Height = 1010; take("25-tab-where-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            view = "plan"; take("23-tab-saved"); root.Width = 1920; root.Height = 1010; take("23-tab-saved-big"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            int savedNow = tab.List.Prices.Count; TabletPrice firstOne = tab.List.Prices.OrderByDescending(x => tab.InChaos(x)).First();
            Press(this, "Delete the price of " + Brief(firstOne.Mods)); if (tab.List.Prices.Count != savedNow - 1) throw new Exception("the price was not deleted"); Press(this, "Undo"); toast.Child = null;
            if (tab.List.Prices.Count != savedNow) throw new Exception("undo did not bring the price back");
            Press(this, "How the app picks the orb"); take("23-tab-orbs"); tab.List.StopMagic = true; take("23-tab-orbs-magic"); tab.List.StopMagic = false; Render(); UpdateLayout();
            Press(this, "All numbers behind it");
            if (view != "numbers") throw new Exception("the numbers open " + view);
            take("23-tab-plan");
            planOpen = MakePlan(tab).Rows[0].Key; take("23-tab-plan-why"); planAll = true; planOpen = null; take("23-tab-plan-all"); root.Width = 1920; root.Height = 1010; take("23-tab-plan-big"); root.Width = MenuWidth + PageWidth; root.Height = 740; planAll = false; Render(); UpdateLayout();
            tab.List.StopMagic = true; take("23-tab-plan-magic"); tab.List.StopMagic = false;
            TabletOdds keepOdds = tabOdds; tabOdds = null; take("23-tab-plan-guess"); tabOdds = keepOdds; Render(); UpdateLayout();
            Press(this, "Back"); Press(this, "Back to saved prices");
            if (view != "plan") throw new Exception("back from the numbers opens " + view);
            view = "craft"; Render(); UpdateLayout();
            last = new RunResult { Tablets = true, Error = true, End = "Out of currency: Regal Orb.", Count = 41, Time = "6 min", Used = new Dictionary<string, int> { { "Regal Orb", 12 } } }; take("25-tab-stopped"); last = null;
            tab.Lists.Add(new TabletList { Name = "Breach hiveblood", Type = "Breach", Marks = { new TabletMark { Mod = "(30-60)% increased Quantity of Hiveblood found in Map", Level = TabletMark.Top } }, Prices = { new TabletPrice { Price = 40, Date = "2026-12-01", League = app.League, Mods = { new WantedMod { Mod = "(30-60)% increased Quantity of Hiveblood found in Map" } } } } });
            view = "lists"; take("21-tab-lists");
            Press(this, "Open " + tab.Lists[0].Name);
            if (view != "craft") throw new Exception("a list with marks opens " + view);
            root.Width = MenuWidth + 960; view = "prices"; take("22-tab-marks-small"); view = "found"; take("25-tab-found-small"); view = "plan"; take("23-tab-plan-small"); view = "craft"; take("24-tab-craft-small"); root.Width = MenuWidth + PageWidth;
            picking = "league"; view = "prices"; take("22-tab-league"); picking = null;
            Toast("List deleted: Breach hiveblood", "Undo", () => { }); take("24-toast"); toast.Child = null;
            tabOdds = null;
            view = "setup"; setupAt = "options"; take("26-tablets-options");
            // renaming keeps the position of the tab
            kind = "way"; view = "sort"; picked = 0;
            Pt was = way.Targets["T16 sell"].Tab;
            Render();
            RenameTab("T16 sell", "Sell me", new[] { "Sell me", "T16" });
            if (way.Targets["Sell me"].Tab != was || way.Targets.ContainsKey("T16 sell")) throw new Exception("renaming a tab lost its position");
            root.Width = FoldedWidth + SmallPage; root.Height = 600; way.Rules[0].Target = "Sell me"; page = "home"; take("27-home-small");
            page = "craft"; take("28-sorting-small");
            page = "settings"; settingsAt = "currency"; take("28-settings-small");
            root.Width = MenuWidth + PageWidth; root.Height = 740;
            DemoJewel(take, n => shot(n, this), shot);
            var s2 = new Strip(System.Windows.Forms.Screen.PrimaryScreen.Bounds);
            s2.Say("Exalting, 310 of 524", "F9 stops", "Exalted Orb", 0.59); s2.Show(); shot("29-strip", s2);
            // a run stops when another window covers a slot, so the strip must be invisible to the mouse
            Win32.RECT r;
            IntPtr mine = new System.Windows.Interop.WindowInteropHelper(s2).Handle;
            Win32.GetWindowRect(mine, out r);
            if (Native.WindowFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = r.Top + 30 }) == mine) throw new Exception("the strip catches the mouse");
            int middle = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / 2;
            if (Math.Abs((r.Left + r.Right) / 2 - middle) > 2 || r.Top != 0) throw new Exception("the strip is not at the top centre: " + r.Left + " to " + r.Right + ", top " + r.Top);
            s2.Close();
        }

        static GearData DemoGear() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<GearData>(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gear-data.json"))); }

        // the first base of every type, and all of the pages below
        internal static List<string> DemoArts()
        {
            var m = new JewelMods(DemoGear());
            var all = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<Material>>(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "materials.json")));
            return all.Where(x => x.Group == "Essences" || x.Group == "Alloys" || x.Name.EndsWith("Rune") || x.Name.StartsWith("Bloodvial") || x.Group == "Orbs" || x.Group == "Omens" || x.Name.Contains("Collarbone") || x.Name.EndsWith("Catalyst") || x.Name == "Void Flux" || x.Name.Contains("the Abyss")).Select(x => x.Art).Concat(m.Kinds.Select(k => m.Bases(k.Id)[0]).Concat(m.Kinds.Select(k => Book.Face(m, k.Id))).Concat(m.Bases("Gloves Str Dex")).Concat(m.Bases("Bow")).Concat(new[] { "Greatsword", "Heavy Belt", "Prismatic Ring", "Stellar Amulet", "Solar Amulet", "Amber Amulet" }.Select(n => m.Base(n))).Select(b => b.Art)).ToList();
        }

        void DemoJewel(Action<string> take, Action<string> shotAsIs, Action<string, Window> shot)
        {
            app.Currency.Tab = new Pt(750, 104);
            app.League = "Conquerors of Wraeclast";
            jewel = new JewelConfig { Kind = "Ring", League = app.League, RateTime = "29 Dec 18:14" };
            jewel.PerDivine[ChaosOrbs.Normal] = 16.6; jewel.PerDivine[ChaosOrbs.Greater] = 5.54; jewel.PerDivine[ChaosOrbs.Perfect] = 0.24;
            OpenJewel(); take("30-gear-start"); jewelPick = null; take("30-jewel-empty");
            JewelFix(JewelMissing()[0]); take("31-jewel-modifiers");
            Func<string, string, JewelMod> mod = (kind, text) => jewelMods.For(kind).First(m => m.Text == text);
            Action<string, string, int> want = (kind, text, tier) => { jewel.Kind = kind; jewel.Now().Add(new JewelWanted { Mod = mod(kind, text).Id(), MaxTier = tier }); };
            want("Ring", "#% increased Rarity of Items found", 1);
            want("Amulet", "+# to Level of all Projectile Skills", 1); want("Amulet", "#% increased Critical Damage Bonus", 2); want("Amulet", "+# to maximum Life", 0);
            want("Amulet", "+# to Spirit", 1);
            jewel.Levels["Amulet"] = 82;
            jewelPick = null; jewel.Bases["Amulet"] = "Solar Amulet"; take("32-jewel-roll"); app.InChaos = true; take("32-jewel-roll-chaos"); app.InChaos = false;
            tiersOpen.Add("suffix: #% increased Critical Damage Bonus"); take("32-jewel-tiers"); tiersOpen.Clear();
            jewelPick = "gear"; Render();
            // these pictures are not there yet, so they come the way a player gets them
            for (int i = 0; i < 100 && jewelMods.Bases("Amulet").Any(b => Icons.Picture(b.Art) == null); i++) { System.Threading.Thread.Sleep(150); Dispatcher.Invoke((Action)(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            shotAsIs("50-gear-amulet");
            UseKind("Gloves Str Dex"); jewel.Bases["Gloves Str Dex"] = "Ringmail Gauntlets"; take("51-gear-gloves");
            jewelPick = "mods"; take("52-gear-gloves-modifiers");
            want("Gloves Str Dex", "#% increased Attack Speed", 2); want("Gloves Str Dex", "+# to maximum Life", 0);
            jewelPick = null; take("53-gear-gloves-roll");
            jewelPick = "gear"; UseKind("Body armour Str Dex Int"); take("54-gear-body");
            UseKind("Bow"); take("55-gear-bow"); find = "chain"; take("56-gear-search"); find = "";
            UseKind("Staff Fire"); jewelPick = null; take("57-gear-staff");
            // an item from the game, one modifier of it fractured
            const string sword = "Item Class: Two Hand Swords\r\nRarity: Rare\r\nRapture Razor\r\nGreatsword\r\n--------\r\nPhysical Damage: 293-672 (augmented)\r\nFire Damage: 39-67 (fire)\r\nCritical Hit Chance: 5.00%\r\nAttacks per Second: 1.20\r\n--------\r\nRequires: Level 60, 98 (augmented) Str, 47 Dex\r\n--------\r\nSockets: S S \r\n--------\r\nItem Level: 70\r\n--------\r\n{ Implicit Modifier }\r\n25% increased Melee Strike Range with this weapon\r\n--------\r\n{ Fractured Prefix Modifier \"Flaring\" (Tier: 1) }\r\nAdds 38(34-51) to 83(58-86) Physical Damage\r\n{ Prefix Modifier \"Cruel\" (Tier: 3) }\r\n146(135-154)% increased Physical Damage\r\n{ Desecrated Prefix Modifier \"Scorching\" (Tier: 5) }\r\nAdds 39(36-49) to 67(54-74) Fire Damage\r\n{ Suffix Modifier \"of Devouring\" (Tier: 2) }\r\nGain 28(28-35) Mana per enemy killed\r\n{ Crafted Suffix Modifier \"of the Essence\" (Tier: 1) }\r\n+3 to Level of all Attack Skills\r\n";
            jewelView = "roll";
            if (!UseItem(JewelItem.Parse(sword, jewelMods)) || jewel.Kind != "Two-hand sword" || jewel.Level() != 70 || BaseNow(jewel.Kind).Name != "Greatsword") throw new Exception("the item that was read is not on the page");
            want("Two-hand sword", "#% increased Attack Speed", 2); want("Two-hand sword", "Adds # to # Physical Damage", 1); want("Two-hand sword", "#% increased Physical Damage", 2);
            take("60-sword-roll");
            tiersOpen.Add("suffix: #% increased Attack Speed"); take("60-sword-tiers"); tiersOpen.Clear();
            jewelPick = "mods"; modsOpen.Add("prefix: Adds # to # Fire Damage"); take("60-sword-picker"); modsOpen.Clear(); jewelPick = null;
            page = "mods"; app.BookLevel = 82;
            foreach (string big in new[] { "", "-big" })
            {
                root.Width = big.Length > 0 ? 1920 : MenuWidth + PageWidth; root.Height = big.Length > 0 ? 1010 : 740;
                bookKind = ""; take("61-book" + big); find = "life"; take("61-book-search" + big); find = "";
                bookKind = "Ring"; modsOpen.Add("prefix: +# to maximum Life"); modsOpen.Add("suffix: +#% to Fire Resistance"); take("62-book-ring" + big); modsOpen.Clear();
                app.BookSide = true; take("62-book-side" + big); app.BookSide = false;
                app.BookView = "tiers"; take("63-book-tiers" + big); app.BookView = "levels"; take("63-book-levels" + big);
                app.BookLevel = 75; bookKind = "Body armour Str"; take("63-book-levels-body" + big); app.BookLevel = 82; app.BookView = "list";
                bookKind = "One-hand axe"; take("64-book-axe" + big); bookKind = "Wand Fire"; take("64-book-wand" + big); find = "zzz"; take("64-book-none" + big); find = "";
            }
            root.Width = FoldedWidth + SmallPage; root.Height = 600; bookKind = ""; take("61-book-small"); bookKind = "Ring"; take("62-book-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            // one click on a number selects all of it, so that typing replaces it
            System.Windows.Input.Keyboard.ClearFocus();
            bookLevelBox.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = PreviewMouseDownEvent });
            if (bookLevelBox.IsKeyboardFocused && bookLevelBox.SelectedText != bookLevelBox.Text) throw new Exception("a click does not select the whole item level");
            if (!bookLevelBox.IsKeyboardFocused) throw new Exception("a click does not reach the item level");
            string levelBefore = bookLevelBox.Text; bookLevelBox.Text = "881";
            if (bookLevelBox.Text != levelBefore) throw new Exception("the item level takes 881");
            OpenBook("Two-hand sword", 70, jewelMods.Base("Greatsword"), Seen()); modsOpen.Add("prefix: Adds # to # Fire Damage"); take("65-book-item"); modsOpen.Clear();
            foreach (int at in library.For(bookKind).Select(e => BookSectionOf(e)).Distinct().ToList()) { bookSection = at; take("66-book-other-" + at); }
            app.BookLevel = 82; bookSection = library.Sections.FindIndex(s => s.Name == "Desecrated");
            foreach (string kind in new[] { "Amulet", "Body armour Grasping", "Wand Fire" })
            {
                bookKind = kind; root.Width = 1920; root.Height = 1010; take("67-lords-" + kind.Split(' ')[0] + "-big");
                root.Width = MenuWidth + PageWidth; root.Height = 740; take("67-lords-" + kind.Split(' ')[0]);
            }
            bookKind = "Amulet"; bookLord = "Kurgal"; take("67-lords-one"); bookLord = "";
            CheckBuying(take);
            bookSection = -1; app.BookLevel = 82; page = "jewel";
            UseKind("Wand Fire"); jewel.Now().Add(new JewelWanted { Mod = jewelMods.For("Wand Fire").First(m => library.Weight("Wand Fire", m, 1) == 0).Id() }); take("66-no-weight");
            jewel.Kind = "Amulet"; seen = null;
            JewelPicking(); find = "skills"; take("32-jewel-search"); find = "";
            // a private league is not in the feed: the old rate stays and says where it is from
            var feed = new List<Market.Rates> { new Market.Rates { League = "Standard" }, new Market.Rates { League = app.League } };
            feed[0].PerDivine[ChaosOrbs.Normal] = 50; feed[1].PerDivine = new Dictionary<string, double>(jewel.PerDivine);
            marketTime = new DateTime(2026, 12, 29, 18, 14, 0);
            MarketHere(feed);
            if (jewel.Rate() != 16.6) throw new Exception("the rate is not from the shared league");
            jewelPick = "rate"; take("33-jewel-rate");
            jewelPick = "league"; take("33-jewel-league");
            app.League = "Standard"; UseRates();
            if (jewel.Rate() != 50 || jewel.League != "Standard") throw new Exception("the rate does not follow the shared league");
            app.League = feed[1].League; UseRates();
            app.League = "Friends (PL123)"; UseRates();
            if (jewel.Rate() != 16.6 || jewel.League != feed[1].League) throw new Exception("a private league lost the old rate");
            jewelPick = "rate"; take("33-jewel-rate-private"); app.League = feed[1].League;
            jewel.RateByHand = true; take("34-jewel-rate-own"); jewel.RateByHand = false; jewelPick = null;
            running = true; rolls = 34; take("35-jewel-running"); running = false;
            var mods = new List<string> { "P T3 +124 to maximum Life", "P T2 +45 to Spirit", "S T1 +3 to Level of all Projectile Skills", "S T4 +22% to Cold Resistance" };
            Func<string, string, string, int, double, int, JewelRecord> rec = (kind, name, end, spent, worth, ago) => new JewelRecord
            {
                Start = DateTime.Now.AddHours(-ago).ToString("yyyy-MM-ddTHH:mm:ss"), Kind = kind, Base = name, Level = 82, Orb = ChaosOrbs.Normal, Spent = spent, SpentDivine = spent / 16.6, PerDivine = 16.6, League = app.League, Seconds = spent / 3,
                Result = end, Hit = end == "hit" ? "T1 +3 to Level of all Projectile Skills" : "", Mods = mods, Worth = worth, Cost = worth > 0 ? 0.5 : 0, Status = JewelRecord.Missing, OddsSpent = spent, OddsHits = spent / 118.0, OddsFrom = "published", Wanted = new List<string> { "+# to Level of all Projectile Skills, T1", "+# to Spirit, T1" }
            };
            rolled = new List<JewelRecord> { rec("Gloves Str Dex", "Ringmail Gauntlets", "stopped", 40, 0, 70), rec("Bow", "Warden Bow", "limit", 100, 0, 65), rec("Belt", "Heavy Belt", "limit", 100, 0.5, 60), rec("Ring", "Prismatic Ring", "hit", 21, 0, 50), rec("Amulet", "Stellar Amulet", "out", 212, 0, 3), rec("Amulet", "Solar Amulet", "hit", 74, 12.5, 1) };
            rolled[5].Status = JewelRecord.Sold; rolled[2].Status = JewelRecord.Kept; rolled[1].Status = JewelRecord.Unsold; rolled[1].Worth = 4;
            result = rolled[5]; take("36-jewel-hit");
            result = rolled[3]; take("37-jewel-hit-no-price");
            result = rolled[4]; resultText = "Out of currency: Chaos Orb."; take("38-jewel-out");
            result = null; resultText = "This item is level 60, too low for every modifier you picked. Nothing was used."; take("39-jewel-problem");
            LeaveResult();
            jewelView = "log"; take("40-jewel-log");
            app.InChaos = true; take("40-jewel-log-chaos"); logAt = rolled[5]; take("41-jewel-log-item-chaos"); app.InChaos = false; take("41-jewel-log-item"); logAt = rolled[1]; take("41-jewel-log-unsold"); logAt = null; logMissing = true; take("41-jewel-log-missing"); logMissing = false;
            logKind = "Armour"; logDays = 1; take("42-jewel-log-none"); logKind = ""; logDays = 0;
            jewelView = "roll"; root.Width = FoldedWidth + SmallPage; root.Height = 600; take("43-jewel-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            DemoCraft(take, shot);
            DemoPrice(take, shot, sword);
            DemoMarket(take, shotAsIs);
            DemoSearch(take);
            DemoWheel(take, shot);
            foreach (string id in Guide.Pages.Keys) for (int i = 0; i < Guide.Pages[id].Length; i++) { guideAt = id; slide = i; ShowSlide(); take("90-guide-" + id + "-" + (i + 1)); }
            CloseGuide();
            jewelView = "roll";
            if (JewelMissing().Count != 0) throw new Exception("jewellery is not ready to start");
        }

        const string MarketSample = "tools/market-sample.json.gz"; // part of a real list, not in the package

        internal static IEnumerable<string> DemoMarketArts()
        {
            string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, MarketSample);
            IEnumerable<string> icons = Enumerable.Range(0, MarketKinds.GetLength(0)).Select(i => "Art/2DItems/" + MarketKinds[i, 1]).Concat(Enumerable.Range(0, UniqueKinds.GetLength(0)).Select(i => "Art/2DItems/" + UniqueKinds[i, 1]));
            return File.Exists(f) ? MarketList.Read(File.ReadAllBytes(f)).Leagues[0].Items.Select(i => i.Art).Concat(icons) : icons;
        }

        void DemoMarket(Action<string> take, Action<string> asIs)
        {
            Action<string> press = name =>
            {
                Render(); UpdateLayout();
                Button b = Buttons(((Grid)body.Child).Children[1]).FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name || Texts(x).Any(t => t.Text == name));
                if (b == null) throw new Exception("no button " + name);
                b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            page = "market"; list = null; take("95-market-loading");
            listProblem = "The remote name could not be resolved."; take("95-market-no-internet"); listProblem = "";
            if (!File.Exists(FilePath(MarketSample))) return;
            list = MarketList.Read(File.ReadAllBytes(FilePath(MarketSample)));
            take("95-market");
            root.Width = 1920; root.Height = 1009; take("95-market-full"); root.Width = FoldedWidth + SmallPage; root.Height = 740; take("95-market-narrow"); root.Width = MenuWidth + PageWidth; page = "home"; take("95-home-pins"); page = "market";
            press("Omens"); press("Pin Omen of Whittling");
            if (!app.Pins.Contains(Prices().Items.First(i => i.Name == "Omen of Whittling").Id)) throw new Exception("the star does not pin");
            press("Exalted"); if (app.PriceUnit != MarketList.Exalted) throw new Exception("the unit does not change");
            press("Sort by price"); press("Sort by price"); if (mktSort != "price" || !mktUp) throw new Exception("a second click does not turn the order");
            take("96-market-omens");
            press("Divine"); press("Uniques"); if (mktSort != "price" || mktUp) throw new Exception("uniques do not start with the most expensive");
            mktAt = Prices().Items.First(i => i.Name == "Temporalis").Id; take("97-market-uniques");
            press("Armour"); take("97-market-unique-armour");
            press("Tablets"); if (mktKind != MarketList.Uniques && mktKind != MarketList.Tablets) throw new Exception("the wrong list opened");
            mktKind = "Uniques"; mktSub = ""; press("Chaos"); mktFind = "exalted"; take("98-market-search"); mktFind = "no such thing"; take("98-market-nothing"); mktFind = "";
            app.Pins.AddRange(new[] { "Mirror of Kalandra", "Hinekora's Lock", "Temporalis" }.Select(n => Prices().Items.First(i => i.Name == n).Id));
            press("Pinned"); take("98-market-pinned");
            string moved = app.Pins[3]; MovePin(moved, app.Pins[0]); if (app.Pins[0] != moved || app.Pins.Count != 6) throw new Exception("a pin does not move");
            root.Width = FoldedWidth + SmallPage; take("98-market-pinned-narrow"); root.Width = MenuWidth + PageWidth; Render(); UpdateLayout(); // the menu draws the page again when the width changes
            FrameworkElement units = UnitChoices(app.Pins[2], () => { });
            units.HorizontalAlignment = HorizontalAlignment.Left; units.VerticalAlignment = VerticalAlignment.Top;
            body.Child = units; body.UpdateLayout(); asIs("98-market-units");
            Buttons(units).First(b => Texts(b).Any(t => t.Text == "Exalted")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if (app.PinUnits[app.Pins[2]] != MarketList.Exalted) throw new Exception("a pin does not keep its currency");
            Render(); UpdateLayout();
            Inside<MarketLine>(this).Last().Show(3); asIs("99-market-line");
            foreach (bool thin in new[] { false, true })
            {
                var side = Ui.Box(MarketPins(thin), 12, null, 0); side.Width = thin ? 72 : 232; side.HorizontalAlignment = HorizontalAlignment.Left;
                body.Child = side; body.UpdateLayout(); asIs(thin ? "99-pins-folded" : "99-pins");
                side.Child = null;
            }
            mktKind = Everything; app.PriceUnit = MarketList.Chaos; page = "jewel";
        }

        // Crafts an amulet from the rolling log the way a player would, with clicks and F7.
        void DemoCraft(Action<string> take, Action<string, Window> shot)
        {
            var feed = new Market.Rates { League = app.League, Exalted = 360 };
            foreach (Material m in materials.All) feed.Prices[m.Id] = m.Group == "Orbs" ? 0.004 : 0.03;
            Action<string, double> price = (n, v) => feed.Prices[materials.Named(n).Id] = v;
            price("Perfect Exalted Orb", 1.9); price("Orb of Annulment", 0.31); price("Omen of Dextral Exaltation", 0.62); price("Omen of Sinistral Annulment", 9.4); price("Ancient Collarbone", 3.1); price("Divine Orb", 1);
            feed.Prices.Remove(materials.Named("Mirror of Kalandra").Id);
            prices.Take(feed, materials, new DateTime(2026, 12, 31, 1, 14, 0));
            jewelView = "craft"; take("70-craft-list-empty");
            Action<string> press = name => { UpdateLayout(); Button b = Buttons(this).FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name || Texts(x).Any(t => t.Text == name)); if (b == null) throw new Exception("no button " + name); b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
            rolled[5].Mods = CraftShot.Read("Item Class: Amulets\nRarity: Rare\nDusk Loop\nSolar Amulet\n--------\nItem Level: 82\n--------\n{ Prefix Modifier \"Rotund\" (Tier: 3) }\n+124 to maximum Life\n{ Prefix Modifier \"Countess'\" (Tier: 2) }\n+45 to Spirit\n{ Suffix Modifier \"of the Sharpshooter\" (Tier: 1) }\n+3 to Level of all Projectile Skills\n{ Suffix Modifier \"of the Yeti\" (Tier: 4) }\n+22% to Cold Resistance\n", jewelMods, DateTime.Now).Mods;
            CraftFrom(rolled[5]);
            if (crafts.Count != 1 || Math.Abs(craftAt.Spent() - 0.5 - 74 / 16.6) > 1e-9) throw new Exception("the rolled item did not bring its cost");
            take("71-craft-start");
            Func<string, string, string, string, string> block = (affix, name, tier, line) => "{ " + affix + " Modifier \"" + name + "\" (Tier: " + tier + ") }\n" + line + "\n";
            string head = "Item Class: Amulets\nRarity: Rare\nDusk Loop\nSolar Amulet\n--------\nItem Level: 82\n--------\n";
            string life = block("Prefix", "Rotund", "3", "+124 to maximum Life"), spirit = block("Prefix", "Countess'", "2", "+45 to Spirit"), skill = block("Suffix", "of the Sharpshooter", "1", "+3 to Level of all Projectile Skills"), cold = block("Suffix", "of the Yeti", "4", "+22% to Cold Resistance"), crit = block("Suffix", "of Destruction", "1", "39% increased Critical Damage Bonus");
            Snapped(head + life + spirit + skill + cold, null);
            if (craftAt.Steps.Count != 0 || craftAt.First.Text.Length == 0) throw new Exception("the first F7 is only a look");
            take("71-craft-first-look");
            Snapped(head + life + spirit + skill, null);
            if (craftAt.Steps.Count == 1 && craftAt.Steps[0].Auto) take("72-craft-auto");
            if (craftAt.Steps.Count != 1 || craftAt.Steps[0].Uses.Count != 1 || craftAt.Steps[0].Uses[0].Name != "Orb of Annulment") throw new Exception("F7 did not find the annulment");
            Snapped(head + life + spirit + skill + crit, null);
            if (craftAt.Steps.Count != 2 || craftAt.Steps[1].Uses.Count != 0) throw new Exception("a slam has more than one answer");
            take("72-craft-guess");
            press("Used: Perfect Exalted Orb"); take("72-craft-omens");
            press("With Omen of Dextral Exaltation"); take("73-craft-used");
            if (craftAt.Steps.Count != 2 || tray.Count != 0 || Math.Abs(craftAt.Steps[1].Cost() - 2.52) > 1e-9) throw new Exception("the slam did not get its omen");
            take("74-craft-steps");
            startAt = true; take("74-craft-at-start"); startAt = false;
            stepAt = craftAt.Steps[0]; take("74-craft-older"); stepAt = null;
            string best = block("Prefix", "Vigorous", "1", "+155 to maximum Life"), soul = block("Prefix", "Queen's", "1", "+49 to Spirit"), fire = block("Suffix", "of Tzteosh", "1", "+43% to Fire Resistance");
            Snapped(head + best + soul + skill + fire, null); take("75-craft-session");
            press("Used: 2 x Perfect Chaos Orb"); craftAt.Steps[2].Uses[0].Count = 150; take("75-craft-many");
            int before = craftAt.Steps.Count;
            press("Log again: Orb of Annulment");
            if (craftAt.Steps.Count != before + 1) throw new Exception("one click did not log the step again");
            take("76-craft-no-snapshot");
            Snapped(head.Replace("Solar", "Stellar") + life, null);
            if (craftAt.Steps.Count != before + 1) throw new Exception("another item got into the log");
            craftAt.Steps.RemoveAt(before);
            press("All materials"); take("76-craft-materials"); press("Perfect Exalted Orb"); press("With Omen of Dextral Exaltation"); take("76-craft-tray");
            press("Clear");
            matFind = "essence abyss"; take("76-craft-search"); matFind = "";
            matGroup = "Omens"; take("77-craft-group-omens"); matGroup = "Orbs";
            EditStep(craftAt.Steps[1]); take("78-craft-edit"); press("Cancel"); stepAt = null; adding = true; Render();
            press("Other cost"); tray[0].Name = "Bought the base again"; press("Mirror of Kalandra"); app.InChaos = true; take("79-craft-other-cost"); tray.Clear(); adding = false; take("80-craft-in-chaos"); app.InChaos = false;
            press("Done"); take("80-finish-no-price"); finishWorth = 20; ShowFinish(); take("80-finish"); press("Save");
            if (story == null || story.Craft != crafts[0] || crafts[0].Status != CraftRecord.ForSale || crafts[0].Worth != 20) throw new Exception("Done did not finish the item");
            take("80-finish-saved"); press("Back to the list"); if (story != null || craftAt != null) throw new Exception("Back to the list did not close the summary"); take("80-craft-list-sale"); toast.Child = null; OpenCraft(crafts[0]); take("80-craft-for-sale"); press("Sold"); take("81-finish-sold"); CloseFinish(); OpenFinish(craftAt, CraftRecord.Failed); take("81-finish-failed"); CloseFinish();
            craftAt.Status = CraftRecord.Sold;
            take("81-craft-sold");
            // a magic item from one to two modifiers: a Regal Orb is impossible
            var whiteHead = "Item Class: Amulets\nRarity: Magic\nSolar Amulet\n--------\nItem Level: 82\n--------\n";
            NewCraft(); take("82-craft-new"); Snapped(whiteHead + life, null); Snapped(whiteHead + life + crit, null); take("82-craft-magic");
            if (Buttons(this).Any(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("Regal"))) throw new Exception("a Regal Orb was offered for a magic item");
            crafts.Remove(craftAt); craftAt = crafts[0];
            { CraftRecord was = craftAt; DemoStory(take, press, (n, b) => File.WriteAllBytes(Path.Combine(ShotDir, n), b)); craftAt = was; }
            crafts.Insert(0, new CraftRecord { Start = "2026-12-30T20:00:00", Name = "Prismatic Ring", Kind = "Ring", Cost = 2.5, Status = CraftRecord.Failed });
            crafts.Insert(0, new CraftRecord { Start = "2026-12-30T19:00:00", Name = "Heavy Belt", Kind = "Belt", Cost = 0.02 });
            jewelView = "log"; take("84-log-moved"); logAt = rolled[5]; take("85-log-moved-item"); logAt = null;
            OpenCraft(craftAt); root.Width = FoldedWidth + SmallPage; root.Height = 600; take("82-craft-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            craftAt = null; tray.Clear(); take("83-craft-list");
            DemoReveal(take, press);
            DemoAnoint(take, press);
            DemoFolders(take, press, shot);
            RunNote.Add(app.Runs, "way", 96, new Dictionary<string, int> { { "Exalted Orb", 190 }, { "Orb of Alchemy", 96 } }, DateTime.Now.AddDays(-1));
            RunNote.Add(app.Runs, "tab", 130, new Dictionary<string, int> { { "Orb of Transmutation", 130 }, { "Regal Orb", 41 } }, DateTime.Now);
            app.LastRun = "130 tablets in 14 min"; app.LastAt = "tab";
            page = "home"; take("01-home-full"); root.Width = 1920; root.Height = 1009; take("01-home-wide"); root.Width = FoldedWidth + SmallPage; root.Height = 600; take("01-home-full-small"); root.Width = MenuWidth + PageWidth; root.Height = 740;
            CheckPlaces();
            page = "jewel"; jewelView = "craft";
        }

        // Drags the first rule below the third one with the real mouse, then clicks a row.
        void DragTest(Action<string, Window> shot)
        {
            Action settle = () => { for (int i = 0; i < 4; i++) { System.Threading.Thread.Sleep(30); Dispatcher.Invoke((Action)(() => { }), DispatcherPriority.ApplicationIdle); } };
            Func<string, Button> row = name => Buttons(this).First(b => Texts(b).Any(t => t.Text == name));
            Action<string, double> go = (name, part) => { Button b = row(name); Point p = b.PointToScreen(new Point(60, b.ActualHeight * part)); SetCursorPos((int)p.X, (int)p.Y); settle(); };
            // a terminal lies on top of everything on the build machine; anywhere else the mouse is left alone
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
            IntPtr mine = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            SizeToContent = SizeToContent.Manual; Width = 1000; Height = 700; settle(); // for the pictures it has no size
            Point middle = root.PointToScreen(new Point(100, 300));
            for (int i = 0; i < 5; i++)
            {
                IntPtr above = Native.WindowFromPoint(new POINT { X = (int)middle.X, Y = (int)middle.Y });
                if (above == mine) break;
                if (i == 0) ShowWindow(Native.GetAncestor(above, 2), 6);
                SetWindowPos(mine, new IntPtr(-1), 0, 0, 0, 0, 0x43);
                Activate(); settle(); settle();
            }
            string before = string.Join(", ", way.Rules.Select(r => r.Target).ToArray());
            go("T16 sell", 0.5); mouse_event(2, 0, 0, 0, IntPtr.Zero); settle();
            go("T16", 0.5); go("T14", 0.8);
            POINT at; Native.GetCursorPos(out at);
            string seen = "mouse at " + at.X + "," + at.Y + ", over this window " + (Native.WindowFromPoint(at) == new System.Windows.Interop.WindowInteropHelper(this).Handle) + " but " + NameOf(Native.WindowFromPoint(at)) + ", mine " + NameOf(mine) + " " + WindowState + ", WPF sees " + System.Windows.Input.Mouse.DirectlyOver + " " + System.Windows.Input.Mouse.LeftButton + ", key " + Native.GetAsyncKeyState(1) + ", captured " + System.Windows.Input.Mouse.Captured;
            shot("14-sorting-drag", this);
            mouse_event(4, 0, 0, 0, IntPtr.Zero); settle();
            string after = string.Join(", ", way.Rules.Select(r => r.Target).ToArray());
            if (after != "T16, T14, T16 sell, T15 bossing, T15 juiced, T15 corrupt") throw new Exception("dragging a rule: before " + before + "; after " + after + "; " + seen);
            if (way.Rules[picked].Target != "T16 sell") throw new Exception("dragging lost the selection");
            go("T15 juiced", 0.5); mouse_event(2, 0, 0, 0, IntPtr.Zero); settle(); mouse_event(4, 0, 0, 0, IntPtr.Zero); settle();
            if (way.Rules[picked].Target != "T15 juiced") throw new Exception("a click on a rule does not open it");
            MoveTo(2, 0); picked = 0;
            OnlyTiers();
            if (string.Join(", ", way.Rules.Select(r => r.Target).ToArray()) != "T15 corrupt, T16, T14") throw new Exception("only T14, T15 and T16 lost a tab name");
            Buttons(toast).First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if (way.Rules.Count != 6 || way.Rules[0].Target != "T16 sell") throw new Exception("undo does not bring the rules back");
            toast.Child = null; picked = 0;
        }

        static IEnumerable<T> Inside<T>(DependencyObject o) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(o, i);
                if (c is T) yield return (T)c;
                foreach (T x in Inside<T>(c)) yield return x;
            }
        }

        static void Press(DependencyObject at, string name)
        {
            ((Window)at).UpdateLayout();
            Button b = Buttons(at).FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name) ?? Buttons(at).FirstOrDefault(x => Texts(x).Any(t => t.Text == name));
            if (b == null) throw new Exception("there is no button \"" + name + "\"");
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        static IEnumerable<Button> Buttons(DependencyObject o) { return Inside<Button>(o); }
        static IEnumerable<TextBlock> Texts(DependencyObject o) { return Inside<TextBlock>(o); }

        static string NameOf(IntPtr w)
        {
            var c = new System.Text.StringBuilder(200); var t = new System.Text.StringBuilder(200); Win32.RECT r;
            GetClassName(w, c, 200); GetWindowText(w, t, 200); Win32.GetWindowRect(w, out r);
            return c + " \"" + t + "\" " + r.Left + "," + r.Top + " to " + r.Right + "," + r.Bottom;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr w, System.Text.StringBuilder s, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr w, System.Text.StringBuilder s, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int wide, int high, uint how);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint what, int x, int y, uint data, IntPtr extra);
    }
}
