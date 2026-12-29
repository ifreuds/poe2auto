// Starts the hub, or takes a picture of each of its pages with made-up settings.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AutoCraft
{
    static class HubStart
    {
        public static void Run()
        {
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
                File.WriteAllText(Path.Combine(dir, "icons.txt"), missing + " icons missing");
                var a = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var h = new Hub(true) { Left = 0, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual };
                h.Show();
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
            bool strip = w is Strip;
            var what = strip ? (FrameworkElement)w.Content : (FrameworkElement)((System.Windows.Controls.Canvas)w.Content).Children[0];
            double edge = strip ? 20 : 0;
            var v = new DrawingVisual();
            double wide = what.ActualWidth + 2 * edge, high = what.ActualHeight + 2 * edge;
            using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRectangle(w is Strip ? Ui.Track : w.Background, null, new Rect(0, 0, wide, high));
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
        // Walks through the pages the way a player would.
        internal void Demo(Action<string, Window> shot)
        {
            Action<string> take = n => { Render(); shot(n, this); };
            app = new AppSettings { LastRun = "545 waystones in 19 min" };
            way = new WaystoneConfig { Rules = WaystoneConfig.DefaultRules() };
            tab = new TabletConfig { League = "Standard" };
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
            foreach (Spot s in Spots().Where(x => !x.Ok).ToList()) s.Tab.Tab = new Pt(740, 300);
            page = "craft"; view = "craft"; take("13-craft-ready");
            view = "sort"; take("14-sorting");
            way.Rules[0].Must.Add("Infernal"); way.Rules[0].Never.AddRange(new[] { "of Smothering", "of Exposure" });
            SortRule first = way.Rules[0]; way.Rules.RemoveAt(0); way.Rules.Insert(1, first); picked = 1;
            take("15-sorting-warning");
            more = true; take("16-sorting-more"); more = false;
            picking = "must"; take("17-modifiers"); picking = null;
            MoveTo(1, 0);
            if (way.Rules[0] != first || picked != 0) throw new Exception("moving a rule lost the selection");
            running = true; now = Step.Of("Exalted Orb: 310 of 524", false); view = "craft"; take("18-running"); running = false;
            last = new RunResult { Finished = true, Count = 545, Time = "19 min", Sorted = new Dictionary<string, int> { { "T16", 49 }, { "T15 corrupt", 401 }, { "T15 bossing", 26 }, { "T14", 60 } }, Left = 9, Used = new Dictionary<string, int> { { "Scroll of Wisdom", 24 }, { "Orb of Alchemy", 276 }, { "Exalted Orb", 985 }, { "Vaal Orb", 545 } } };
            take("19-result");
            last = new RunResult { Error = true, End = "Out of currency: Exalted Orb.", Count = 310, Time = "11 min", Used = new Dictionary<string, int> { { "Exalted Orb", 620 } } };
            take("20-stopped"); last = null;
            kind = "tab"; view = "sort"; picked = 0; take("21-tablets-empty");
            Func<string, bool, string> mod = (type, any) => tabMods.All.First(m => m.Types.Contains("Any") == any && m.OnType(type)).Text;
            tab.Filters.Add(new TabletFilter { Type = "Breach", Target = "Breach good", Price = 35, PriceDate = DateTime.Now.ToString("yyyy-MM-dd"), League = "Standard", Need = 2,
                Wanted = new List<WantedMod> { new WantedMod { Mod = mod("Breach", false), Regal = true }, new WantedMod { Mod = mod("Breach", true), Min = tabMods.Get(mod("Breach", true)).Highest } } });
            tab.Filters.Add(new TabletFilter { Type = "Delirium", Target = "Delirium rest" });
            take("22-tablets-filter");
            picking = "must"; take("23-tablets-modifiers"); picking = null;
            Toast("Filter deleted: Delirium rest", "Undo", () => { }); take("24-toast"); toast.Child = null;
            view = "craft"; take("25-tablets-craft");
            view = "setup"; setupAt = "options"; take("26-tablets-options");
            // renaming keeps the position of the tab
            kind = "way"; view = "sort"; picked = 0;
            Pt was = way.Targets["T16 sell"].Tab;
            Render();
            RenameTab("T16 sell", "Sell me", new[] { "Sell me", "T16" });
            if (way.Targets["Sell me"].Tab != was || way.Targets.ContainsKey("T16 sell")) throw new Exception("renaming a tab lost its position");
            root.Width = 1120; root.Height = 600; way.Rules[0].Target = "Sell me"; page = "home"; take("27-home-small");
            page = "craft"; take("28-sorting-small");
            page = "settings"; settingsAt = "currency"; take("28-settings-small");
            root.Width = 1180; root.Height = 740;
            DemoJewel(take);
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

        void DemoJewel(Action<string> take)
        {
            app.Currency.Tab = new Pt(750, 104);
            jewel = new JewelConfig { Kind = "Ring", League = "Standard", RateTime = "29 Dec 18:14" };
            jewel.PerDivine[ChaosOrbs.Normal] = 16.6; jewel.PerDivine[ChaosOrbs.Greater] = 5.54; jewel.PerDivine[ChaosOrbs.Perfect] = 0.24;
            OpenJewel(); take("30-jewel-empty");
            JewelFix(JewelMissing()[0]); take("31-jewel-suffixes");
            Func<string, string, JewelMod> mod = (kind, text) => jewelMods.For(kind).First(m => m.Text == text);
            Action<string, string, int, double> want = (kind, text, tier, worth) => { jewel.Kind = kind; jewel.Now().Add(new JewelWanted { Mod = mod(kind, text).Id(), MaxTier = tier, Worth = worth }); };
            want("Ring", "#% increased Rarity of Items found", 1, 0);
            want("Amulet", "+# to Level of all Projectile Skills", 1, 12.5); want("Amulet", "#% increased Critical Damage Bonus", 2, 3); want("Amulet", "+# to maximum Life", 0, 0);
            want("Amulet", "+# to Spirit", 1, 4);
            jewel.Cost["Amulet"] = 0.5;
            jewelPick = null; take("32-jewel-roll");
            jewelPick = "rate"; market = new List<Market.Rates> { new Market.Rates { League = "Standard" }, new Market.Rates { League = "Hardcore" } }; take("33-jewel-rate");
            jewel.RateByHand = true; take("34-jewel-rate-own"); jewel.RateByHand = false; jewelPick = null;
            running = true; rolls = 34; take("35-jewel-running"); running = false;
            var mods = new List<string> { "P T3 +124 to maximum Life", "P T2 +45 to Spirit", "S T1 +3 to Level of all Projectile Skills", "S T4 +22% to Cold Resistance" };
            Func<string, string, string, int, double, int, JewelRecord> rec = (kind, name, end, spent, worth, ago) => new JewelRecord
            {
                Start = DateTime.Now.AddHours(-ago).ToString("yyyy-MM-ddTHH:mm:ss"), Kind = kind, Base = name, Level = 82, Orb = ChaosOrbs.Normal, Spent = spent, SpentDivine = spent / 16.6, PerDivine = 16.6, League = "Standard", Seconds = spent / 3,
                Result = end, Hit = end == "hit" ? "T1 +3 to Level of all Projectile Skills" : "", Mods = mods, Worth = worth, Cost = 0.5, Wanted = new List<string> { "+# to Level of all Projectile Skills, T1", "+# to Spirit, T1" }
            };
            rolled = new List<JewelRecord> { rec("Belt", "Heavy Belt", "limit", 100, 0.5, 60), rec("Ring", "Prismatic Ring", "hit", 21, 0, 50), rec("Amulet", "Stellar Amulet", "out", 212, 0, 3), rec("Amulet", "Solar Amulet", "hit", 74, 12.5, 1) };
            result = rolled[3]; take("36-jewel-hit");
            result = rolled[1]; take("37-jewel-hit-no-price");
            result = rolled[2]; resultText = "Out of currency: Chaos Orb."; take("38-jewel-out");
            result = null; resultText = "This item is level 60, too low for every modifier you picked. Nothing was used."; take("39-jewel-problem");
            LeaveResult();
            jewelView = "log"; take("40-jewel-log");
            logAt = rolled[3]; take("41-jewel-log-item"); logAt = null;
            logKind = "Belt"; logDays = 1; take("42-jewel-log-none"); logKind = ""; logDays = 0;
            jewelView = "roll"; root.Width = 1120; root.Height = 600; take("43-jewel-small"); root.Width = 1180; root.Height = 740;
            if (JewelMissing().Count != 0) throw new Exception("jewellery is not ready to start");
        }
    }
}
