// The hub without its pages: settings files, hotkeys, runs, and the things shown over the game.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Rect_ = System.Drawing.Rectangle;

namespace AutoCraft
{
    static class Win32
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

        public static void DarkTitle(IntPtr h)
        {
            int on = 1, color = 0x0b0a0b;
            try { DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref color, 4); } catch { } // older Windows: normal title bar
        }
    }

    // What a progress line of the crafters means for the strip and the Craft page.
    public class Step
    {
        public string Title = "", Icon = "";
        public int Done, Total, Index = -1; // Index in Names
        public static readonly string[] Way = { "Identify", "Alchemy", "Exalt", "Corrupt", "Sort" };
        public static readonly string[] Tab = { "Identify", "Transmute", "Augment", "Regal", "Exalt", "Alchemy", "Sort" };

        static readonly Regex Count = new Regex(@"(\d+) of (\d+)");

        public static Step Of(string s, bool tablets)
        {
            var x = new Step();
            Match m = Count.Match(s);
            if (m.Success) { x.Done = int.Parse(m.Groups[1].Value); x.Total = int.Parse(m.Groups[2].Value); }
            string[] orbs = tablets ? TabletOrbs.Passes : Orbs.Passes, doing = tablets
                ? new[] { "Identifying", "Transmuting", "Augmenting", "Using regals", "Exalting", "Using alchemy" } : new[] { "Identifying", "Using alchemy", "Exalting", "Corrupting" };
            for (int i = 0; i < orbs.Length; i++)
                if (s.StartsWith(orbs[i])) { x.Index = i; x.Icon = orbs[i]; x.Title = doing[i]; return x; }
            if (s.StartsWith("Moving")) { x.Index = orbs.Length; x.Title = "Sorting"; }
            else if (s.StartsWith("Closing")) { x.Index = orbs.Length; x.Title = "Closing gaps"; }
            else if (s.StartsWith("Reading the source")) x.Title = "Reading the tab" + (tablets ? s.Substring(s.IndexOf(',')) : "");
            else if (s.StartsWith("Empty slots") || s.StartsWith("Checking the gaps")) x.Title = s;
            else if (s.StartsWith("Counting")) x.Title = "Counting currency";
            else { int cut = s.IndexOf(m.Success ? m.Value : ","); x.Title = (cut > 0 ? s.Substring(0, cut) : s).TrimEnd(' ', ',', ':'); }
            return x;
        }
    }

    public class RunResult
    {
        public bool Tablets, Finished, Error;
        public string End = "", Time = "";
        public int Count, Left;
        public TabletOutcome Outcome; // tablets only
        public Dictionary<string, int> Sorted = new Dictionary<string, int>(), Used = new Dictionary<string, int>();
        public string Text() { return Count + (Tablets ? " tablet" : " waystone") + (Count == 1 ? "" : "s") + " in " + Time; }
    }

    // The small line at the top of the game. Clicks go through it.
    public class Strip : Window
    {
        readonly Border iconBox = new Border { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock title = Ui.Text("", 16, null, true), side = Ui.Text("", 14, Ui.Dim);
        readonly Border fill = new Border { Height = 3, Background = Ui.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2) };
        readonly Rect_ screen;
        const double W = 460;

        public Strip(Rect_ screen)
        {
            this.screen = screen;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false; Title = "AutoCraft status";
            FontFamily = Ui.Font; Width = W + 40; Height = 90; WindowStartupLocation = WindowStartupLocation.Manual;
            Left = screen.Left; Top = screen.Top;
            title.TextWrapping = TextWrapping.NoWrap; title.TextTrimming = TextTrimming.CharacterEllipsis;
            var g = new Grid();
            g.Children.Add(Ui.Split(Ui.Columns(new double[] { 46, 0 }, iconBox, title), side.At(12)).At(10, 0, 18));
            g.Children.Add(fill.At(12, 0, 12));
            Content = new Border { Width = W, Height = 52, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(16), Background = Ui.Hex("#f2151314"), Child = g, Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.6 } };
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Win32.SetWindowLong(h, -20, Win32.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x80000 | 0x08000000); // click-through, no taskbar, never active
            };
            Loaded += delegate { Place(); };
        }

        // In real pixels, because screens can have different scaling.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.RECT r;
            if (h == IntPtr.Zero || !Win32.GetWindowRect(h, out r)) return;
            Win32.SetWindowPos(h, IntPtr.Zero, screen.Left + (screen.Width - (r.Right - r.Left)) / 2, screen.Top, 0, 0, 0x1 | 0x4 | 0x10);
        }

        public void Say(string text, string right, string icon = null, double part = 0, Brush dot = null)
        {
            title.Text = text; side.Text = right;
            iconBox.Child = string.IsNullOrEmpty(icon) ? Ui.Dot(dot ?? Ui.Ember).Center() : (FrameworkElement)Icons.Get(icon, 34);
            fill.Width = Math.Max(0, Math.Min(1, part)) * (W - 24);
        }
    }

    // Draws saved positions over the game. A Windows Forms window, because it needs real pixels.
    public class MarkOverlay : Forms.Form
    {
        public class Mark { public System.Drawing.Point At; public int W, H; public bool Strong; }
        readonly List<Mark> marks;

        public MarkOverlay(List<Mark> marks)
        {
            this.marks = marks;
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            Bounds = Forms.SystemInformation.VirtualScreen;
            ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
            BackColor = System.Drawing.Color.Magenta; TransparencyKey = System.Drawing.Color.Magenta;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override Forms.CreateParams CreateParams
        {
            get { Forms.CreateParams p = base.CreateParams; p.ExStyle |= 0x20 | 0x80 | 0x80000 | 0x08000000; return p; }
        }

        protected override void OnPaint(Forms.PaintEventArgs e)
        {
            using (var normal = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 122, 97), 2))
            using (var strong = new System.Drawing.Pen(System.Drawing.Color.White, 3))
                foreach (Mark m in marks)
                    e.Graphics.DrawRectangle(m.Strong ? strong : normal, m.At.X - Left - m.W / 2, m.At.Y - Top - m.H / 2, m.W, m.H);
        }
    }

    public partial class Hub : Window
    {
        const int WM_HOTKEY = 0x0312;
        readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        AppSettings app = new AppSettings();
        WaystoneConfig way = new WaystoneConfig();
        TabletConfig tab = new TabletConfig();
        List<WaystoneMod> wayMods = new List<WaystoneMod>();
        TabletMods tabMods = new TabletMods(new List<TabletMod>());
        readonly bool demo; // for pictures: nothing is loaded or saved
        IntPtr handle;
        Thread worker;
        volatile bool stopFlag, running;
        Strip strip;
        DispatcherTimer stripTimer;
        Step now = new Step();
        RunResult last;
        readonly LogTail log = new LogTail();

        // ---------- files ----------

        string FilePath(string name) { return System.IO.Path.Combine(dir, name); }

        // The large files are read on other threads from the first moment on, while Windows still prepares the window.
        static readonly Dictionary<string, Task<Tuple<object, long>>> early = new Dictionary<string, Task<Tuple<object, long>>>();
        static Task<MarketList> earlyList;

        static void Early<T>(string name) where T : class
        {
            string f = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            early[name] = Task.Run(() => Parse<T>(f));
        }

        internal static void ReadEarly()
        {
            Early<GearData>("gear-data.json"); Early<GearLibrary>("gear-library.json"); Early<Dictionary<string, string>>("trade-stats.json"); Early<List<Material>>("materials.json"); Early<Dictionary<string, List<string>>>("anoints.json"); Early<SearchBook>("search-mods.json");
            Early<List<CraftRecord>>("craft-log.json"); Early<List<JewelRecord>>("jewel-log.json");
            earlyList = Task.Run((Func<MarketList>)SavedList);
        }

        static Tuple<object, long> Parse<T>(string f) where T : class
        {
            if (!File.Exists(f)) return Tuple.Create((object)null, 0L);
            string text = File.ReadAllText(f, Encoding.UTF8);
            return Tuple.Create((object)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(text), SumOf(text, First));
        }

        T Read<T>(string name, ref string problem) where T : class
        {
            try
            {
                Task<Tuple<object, long>> t;
                Tuple<object, long> r = early.TryGetValue(name, out t) ? t.GetAwaiter().GetResult() : Parse<T>(FilePath(name));
                early.Remove(name);
                if (r.Item1 != null) lock (written) written[name] = r.Item2;
                return (T)r.Item1;
            }
            catch (Exception ex)
            {
                early.Remove(name);
                problem = "Could not read " + name + ". A copy is kept as " + name + ".bad. " + ex.Message;
                try { File.Copy(FilePath(name), FilePath(name) + ".bad", true); } catch { }
                return null;
            }
        }

        string Load()
        {
            string problem = null;
            wayMods = Read<List<WaystoneMod>>("waystone-mods.json", ref problem) ?? wayMods;
            List<TabletMod> t = Read<List<TabletMod>>("tablet-mods.json", ref problem);
            if (t != null) tabMods = new TabletMods(t);
            if (wayMods.Count == 0 || t == null) problem = "The modifier lists are missing. Keep the .json files next to AutoCraft.exe.";
            GearData j = Read<GearData>("gear-data.json", ref problem);
            if (j != null) jewelMods = new JewelMods(j);
            else if (problem == null) problem = "gear-data.json is missing. Keep the .json files next to AutoCraft.exe.";
            List<Material> mt = Read<List<Material>>("materials.json", ref problem);
            if (mt != null) materials = new Materials(mt);
            else if (problem == null) problem = "materials.json is missing. Keep the .json files next to AutoCraft.exe.";
            Dictionary<string, List<string>> an = Read<Dictionary<string, List<string>>>("anoints.json", ref problem);
            if (an != null) materials.Anoints = an;
            else if (problem == null) problem = "anoints.json is missing. Keep the .json files next to AutoCraft.exe.";
            library = Read<GearLibrary>("gear-library.json", ref problem) ?? library;
            Dictionary<string, string> ts = Read<Dictionary<string, string>>("trade-stats.json", ref problem);
            if (ts != null) tradeStats = new TradeStats(ts);
            else if (problem == null) problem = "trade-stats.json is missing. Keep the .json files next to AutoCraft.exe.";
            LoadSearches(ref problem);
            if (demo) { FirstWheel(); return problem; }
            priceNotes = Read<List<PriceNote>>("price-notes.json", ref problem) ?? priceNotes;
            pastRuns = Read<List<TabletPast>>("tablet-runs.json", ref problem) ?? pastRuns;
            JewelConfig jc = Read<JewelConfig>("jewel.json", ref problem);
            if (jc != null) jewel = jc;
            else { string old_ = null; jewel.TakeOver(Read<AppConfig>("config.json", ref old_), jewelMods); }
            if (jewelMods.Kind(jewel.Kind) == null) jewel.Kind = "Amulet";
            rolled = Read<List<JewelRecord>>("jewel-log.json", ref problem) ?? rolled;
            crafts = Read<List<CraftRecord>>("craft-log.json", ref problem) ?? crafts;
            craftFolders = Read<List<CraftFolder>>("craft-folders.json", ref problem) ?? craftFolders;
            prices = Read<PriceBook>("prices.json", ref problem) ?? prices;
            var old = new List<WaystoneConfig>();
            WaystoneConfig w = Read<WaystoneConfig>("waystone.json", ref problem);
            if (w != null) { way = w; old.Add(w); }
            if (way.Rules.Count == 0) way.Rules = WaystoneConfig.DefaultRules();
            TabletConfig c = Read<TabletConfig>("tablet.json", ref problem);
            if (c != null) { tab = c; old.Add(c); }
            tab.Upgrade(tabMods);
            LoadRolls(ref problem);
            tabOdds = Read<TabletOdds>(OddsFile, ref problem);
            app = Read<AppSettings>("settings.json", ref problem);
            if (app != null)
            {
                KeyAction.MakeRoom(app.Keys, "wheel");
                FirstWheel();
                TidyWheel();
                if (app.League.Length == 0) app.League = tab.League.Length > 0 ? tab.League : jewel.League; // from version 1.0 or 1.1
                return problem;
            }
            // first start of this app: keep the old files, then take their positions over
            foreach (string n in new[] { "waystone.json", "tablet.json" })
                try { if (File.Exists(FilePath(n)) && !File.Exists(FilePath(n) + ".old")) File.Copy(FilePath(n), FilePath(n) + ".old"); } catch { }
            app = AppSettings.TakeOver(old, GameScreen(old.SelectMany(o => new[] { o.Currency.Tab, o.Source.Tab })));
            app.League = tab.League; app.Examples = 1;
            FirstWheel();
            return problem;
        }

        // ---------- saving ----------

        // What is in every file, as a number: a file that would stay the same is left alone.
        readonly Dictionary<string, long> written = new Dictionary<string, long>();
        Task writing = Task.FromResult(0);  // the files are written one after another on another thread, because a virus scanner can hold each one for a while
        DispatcherTimer saveTimer;
        IEnumerator<int> saving;            // the save that goes on in small steps

        const long First = unchecked((long)14695981039346656037);
        static long SumOf(string text, long before) { unchecked { foreach (char c in text) before = (before ^ c) * 1099511628211; } return before; }

        void Write(string name, object what)
        {
            string text = ser.Serialize(what);
            Put(name, SumOf(text, First), () => text);
        }

        void Put(string name, long mark, Func<string> text)
        {
            string f = FilePath(name);
            lock (written)
            {
                long before;
                if (written.TryGetValue(name, out before) && before == mark && File.Exists(f)) return;
                written[name] = mark;
                string all = text();
                writing = writing.ContinueWith(t =>
                {
                    try
                    {
                        // through a second file, so a crash cannot leave half a settings file
                        File.WriteAllText(f + ".new", all, Encoding.UTF8);
                        if (File.Exists(f)) File.Replace(f + ".new", f, null); else File.Move(f + ".new", f);
                    }
                    catch (Exception ex)
                    {
                        lock (written) written.Remove(name); // the next save tries again
                        OnUi(() => Toast("Could not save " + name + ": " + ex.Message, null, null));
                    }
                }, TaskScheduler.Default);
            }
        }

        // The logs grow for a whole league, so they are put together entry by entry.
        IEnumerable<int> WriteList<T>(string name, List<T> list)
        {
            var all = new StringBuilder("[");
            long mark = SumOf("[", First);
            foreach (T x in list.ToList())
            {
                string one = (all.Length > 1 ? "," : "") + ser.Serialize(x);
                all.Append(one); mark = SumOf(one, mark);
                yield return 0;
            }
            all.Append(']');
            Put(name, SumOf("]", mark), all.ToString);
        }

        IEnumerable<int> SaveSteps()
        {
            Write("settings.json", app); yield return 0;
            Write("waystone.json", way); yield return 0;
            Write("tablet.json", tab); yield return 0;
            SaveRolls(); yield return 0;
            Write("jewel.json", jewel); yield return 0;
            if (prices.Time.Length > 0) Write("prices.json", prices);
            if (craftFolders.Count > 0) Write("craft-folders.json", craftFolders);
            foreach (int i in WriteList("jewel-log.json", rolled)) yield return i;
            foreach (int i in WriteList("craft-log.json", crafts)) yield return i;
        }

        // Every click comes here, so the files follow half a second later, a little at a time between the clicks.
        void Save()
        {
            CommitName();
            ApplyShared();
            if (demo) return;
            if (saveTimer == null)
            {
                saveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
                saveTimer.Tick += delegate
                {
                    if (saving != null) return; // the one before is not done yet
                    saveTimer.Stop();
                    saving = SaveSteps().GetEnumerator();
                    SaveNext();
                };
            }
            saveTimer.Start();
        }

        void SaveNext()
        {
            if (saving == null) return;
            var w = System.Diagnostics.Stopwatch.StartNew();
            try { while (w.ElapsedMilliseconds < 5) if (!saving.MoveNext()) { saving = null; return; } }
            catch (Exception ex) { saving = null; Toast("Could not save your settings: " + ex.Message, null, null); return; }
            Dispatcher.BeginInvoke((Action)SaveNext, DispatcherPriority.Background);
        }

        // Before the app closes or is replaced: everything is in the files when this returns.
        void SaveNow()
        {
            CommitName();
            ApplyShared();
            if (demo) return;
            if (saveTimer != null) saveTimer.Stop();
            saving = null;
            try { foreach (int i in SaveSteps()) { } }
            catch (Exception ex) { Toast("Could not save your settings: " + ex.Message, null, null); }
            Task all;
            lock (written) all = writing;
            all.Wait(20000);
        }

        void ApplyShared()
        {
            // to compare prices in different currencies; a private league uses the biggest one
            Market.Rates rates = market == null ? null : market.FirstOrDefault(x => x.League == app.League) ?? market.FirstOrDefault();
            double chaos;
            if (rates != null && rates.Exalted > 0 && rates.PerDivine.TryGetValue(ChaosOrbs.Normal, out chaos)) { tab.ChaosPerDivine = chaos; tab.ExaltedPerDivine = rates.Exalted; }
            Rect_ s = GameScreen();
            app.Apply(way, Orbs.All, s);
            app.Apply(tab, TabletOrbs.Passes, s);
        }

        // The screen the game is on: where the saved tabs are, or else the main screen.
        Rect_ GameScreen(IEnumerable<Pt> known = null)
        {
            if (demo) return new Rect_(0, 0, 1920, 1080);
            Pt p = (known ?? new[] { app.Currency.Tab, way.Source.Tab, tab.Source.Tab }).FirstOrDefault(x => x.Set);
            return p == null ? Forms.Screen.PrimaryScreen.Bounds : Forms.Screen.FromPoint(p.P).Bounds;
        }

        // ---------- hotkeys ----------

        void Hotkeys(bool on)
        {
            RealGame.StopKey = KeyAction.KeyOf(app.Keys, "stop");
            if (handle == IntPtr.Zero) return;
            for (int i = 0; i < HotkeyIds.Length; i++) Native.UnregisterHotKey(handle, i + 1);
            for (int i = 0; i < ownKeys.Count; i++) Native.UnregisterHotKey(handle, OwnId + i);
            ownKeys = on ? Wheel_().Where(x => x.Own() != null && KeyAction.Taken(app.Keys, x.Own()) == null).ToList() : new List<WheelItem>();
            if (!on) { MouseKeys.Set(new KeyValuePair<int, HotKey>[0], null); return; }
            string taken = "", own = "";
            var mouse = new List<KeyValuePair<int, HotKey>>();
            for (int i = 0; i < HotkeyIds.Length; i++)
            {
                HotKey k = KeyAction.KeyOf(app.Keys, HotkeyIds[i]);
                if (k.Mouse) { mouse.Add(new KeyValuePair<int, HotKey>(i + 1, k)); continue; }
                uint once = HotkeyIds[i] == "wheel" ? 0x4000u : 0; // it is held, so the key must not repeat
                if (!Native.RegisterHotKey(handle, i + 1, k.Mods | once, (uint)k.Vk)) taken += (taken.Length > 0 ? ", " : "") + k;
            }
            for (int i = 0; i < ownKeys.Count; i++)
            {
                HotKey k = ownKeys[i].Own();
                if (k.Mouse) mouse.Add(new KeyValuePair<int, HotKey>(OwnId + i, k));
                else if (!Native.RegisterHotKey(handle, OwnId + i, k.Mods | 0x4000u, (uint)k.Vk)) own += (own.Length > 0 ? ", " : "") + k;
            }
            if (!demo) MouseKeys.Set(mouse, id => Dispatcher.BeginInvoke((Action)(() => Pressed(id)), DispatcherPriority.Input));
            if (taken.Length > 0) Toast("Another program already uses " + taken + ".", "Choose another key", () => { settingsAt = "keys"; Go("settings"); });
            else if (own.Length > 0) Toast("Another program already uses " + own + ".", "Choose another key", () => Go("wheel"));
        }

        const int OwnId = 100;                              // the first id for the keys of single shortcuts, up to here they are actions
        List<WheelItem> ownKeys = new List<WheelItem>();    // the shortcuts whose keys are on, in the order of their ids
        static readonly string[] HotkeyIds = { "save", "start", "stop", "item", "price", "wheel" }; // the place + 1 is the id in Pressed

        // No other program has this key. Only while the own keys are off.
        bool Free(HotKey k)
        {
            if (k.Mouse) return true;
            if (handle == IntPtr.Zero || !Native.RegisterHotKey(handle, 99, k.Mods, (uint)k.Vk)) return false;
            Native.UnregisterHotKey(handle, 99);
            return true;
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != WM_HOTKEY) return IntPtr.Zero;
            handled = true;
            Pressed(w.ToInt32());
            return IntPtr.Zero;
        }

        void Pressed(int id)
        {
            if (id >= OwnId) { if (id - OwnId < ownKeys.Count) UseOwn(ownKeys[id - OwnId]); }
            else if (id == 1) CaptureNow();
            else if (id == 3) stopFlag = true;
            else if (id == 4) Snapshot();
            else if (id == 5) PriceCheck();
            else if (id == 6) OpenWheel();
            else if (id == 2 && !running)
            {
                if (page == "craft" && view != "odds" && !(Tablets && (tab.List == null || view == "lists"))) Start(mode != 2, mode != 1); else if (page == "jewel") StartJewel(); else if (page == "mods") ReadItem(); else Flash("Open a crafter first", "", Ui.Amber);
            }
        }

        // ---------- over the game ----------

        void Flash(string text, string right, Brush dot, string icon = null)
        {
            if (running || demo) return;
            CloseStrip();
            strip = new Strip(GameScreen());
            strip.Say(text, right, icon, 0, dot);
            strip.Show();
            stripTimer = After(2500, CloseStrip);
        }

        void CloseStrip()
        {
            if (stripTimer != null) { stripTimer.Stop(); stripTimer = null; }
            if (strip != null) { strip.Close(); strip = null; }
        }

        DispatcherTimer After(int ms, Action what)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); what(); };
            t.Start();
            return t;
        }

        // Gets out of the way for a few seconds and draws the positions over the game.
        void ShowMarks(List<MarkOverlay.Mark> marks)
        {
            if (running) return;
            var o = new MarkOverlay(marks);
            WindowState = WindowState.Minimized;
            o.Show();
            Flash("Do the boxes sit on the slots?", "Back in 6 seconds", Ui.Ember);
            if (stripTimer != null) stripTimer.Stop();
            After(6000, () => { o.Close(); if (!running) { CloseStrip(); WindowState = WindowState.Normal; Activate(); } });
        }

        // ---------- runs ----------

        void OnUi(Action a) { try { Dispatcher.BeginInvoke(a); } catch { } }

        void Log(string s)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s;
            try { File.AppendAllText(FilePath(logFile), DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8); } catch { }
            log.AppendLine(line);
        }

        string logFile = "waystone.log";

        static string Duration(TimeSpan t) { return t.TotalSeconds < 60 ? Math.Max(1, (int)t.TotalSeconds) + " s" : (int)Math.Round(t.TotalMinutes) + " min"; }

        // limit: how many, -1 = as set on the page
        void Start(bool craft, bool sort, int limit = -1)
        {
            if (running || demo) return;
            Save();
            bool tablets = kind == "tab";
            List<string> missing = tablets ? tab.MissingSetup(craft, sort, tabMods) : way.Missing(craft, sort);
            if (missing.Count > 0) { view = "craft"; last = null; Render(); Flash(Problem(missing[0]).Item1, "", Ui.Amber); return; }
            // the worker gets its own copy, so edits during a run cannot affect it
            WaystoneConfig run = tablets ? ser.Deserialize<TabletConfig>(ser.Serialize(tab)) : ser.Deserialize<WaystoneConfig>(ser.Serialize(way));
            if (limit >= 0) run.StoneLimit = limit;
            TrimLogs();
            logFile = tablets ? "tablet.log" : "waystone.log";
            log.Clear();
            Log("=== START: " + (craft && sort ? "craft and sort" : craft ? "craft only" : "sort only") + " (AutoCraft " + Version + ") ===");
            last = null;
            var r = new RunResult { Tablets = tablets };
            WaystoneConfig keepWay = way;
            TabletConfig keepTab = tab;
            TabletList list = tablets ? tab.List : null;
            TabletRunner tr = null;
            Dictionary<string, double> cost = tablets ? OrbCost() : null;
            if (tablets) { ((TabletConfig)run).Plan = MakePlan((TabletConfig)run); view = "craft"; }
            Go(run, run.GridSlot(0), game =>
            {
                if (tablets)
                {
                    TabletRunner x = tr = new TabletRunner((TabletConfig)run, tabMods, game, Log);
                    x.OnProgress = s => Progress(s, true);
                    x.OnRoll = KeepRoll;
                    x.OnFilled = l => OnUi(delegate { keepTab.Filled = l; keepTab.SortUntil = 0; Save(); });
                    x.OnNormalTab = () => OnUi(delegate { keepTab.ChangeGridSize(12); Save(); });
                    try { x.Run(craft, sort); }
                    finally { r.Count = craft ? x.Crafted : x.Sorted; r.Left = x.Left; r.Used = x.UsedBy; Log("Total: " + x.Totals()); }
                }
                else
                {
                    var x = new WaystoneRunner(run, game, Log);
                    x.OnProgress = s => Progress(s, false);
                    x.OnVaal = SaveVaal;
                    x.OnSortUntil = slot => OnUi(delegate { keepWay.SortUntil = slot; Save(); });
                    try { x.Run(craft, sort); }
                    finally { r.Count = craft ? x.Crafted : x.Sorted; r.Left = x.Left; r.Sorted = x.SortedTo; r.Used = x.UsedBy; Log("Total: " + x.Totals()); }
                }
            }, (end, error, time) =>
            {
                r.End = end ?? "All done"; r.Finished = end == null; r.Error = error; r.Time = Duration(time);
                if (tr != null && tr.Holding) r.End += (r.End.EndsWith(".") ? "" : ".") + " Your cursor may hold a tablet or scrolls: put what it holds in an empty slot.";
                if (tr != null && !r.Finished && tr.InInventory > 0) r.End += (r.End.EndsWith(".") ? "" : ".") + " " + Many(tr.InInventory, "tablet") + (tr.InInventory == 1 ? " is" : " are") + " in your inventory: put " + (tr.InInventory == 1 ? "it" : "them") + " back in the tab.";
                if (tr != null && r.Finished) { bool kept = KeepPast(list); list.Last = r.Outcome = Outcome((TabletConfig)run, tr, cost, r.Time, list.Last); if (KeepPast(list) || kept) SavePast(); }
                last = r;
                // the prices are next
                if (tablets && r.Finished && list.Last.Found.Count > 0) { view = "found"; last = null; }
                if (r.Count > 0) { app.LastRun = r.Text(); app.LastAt = tablets ? "tab" : "way"; }
                if (r.Count > 0 || r.Used.Count > 0) RunNote.Add(app.Runs, tablets ? "tab" : "way", craft ? r.Count : 0, r.Used, DateTime.Now);
                Save();
                if (r.Finished && tr != null && tr.Note.Length > 0) Toast(tr.Note, null, null);
                Flash(r.Finished ? "All done, " + r.Count + (tablets ? " tablets" : " waystones") : r.End, r.Finished ? r.Time : "Stopped", r.Finished ? Ui.Ember : Ui.Amber);
            }, 3, run.Source);
        }

        void CheckSlots()
        {
            if (running || demo) return;
            if (!app.Currency.Tab.Set) { Toast("Set the currency tab first.", null, null); return; }
            Save();
            logFile = "waystone.log";
            Rect_ screen = GameScreen();
            AppSettings s = ser.Deserialize<AppSettings>(ser.Serialize(app));
            var c = new WaystoneConfig();
            s.Apply(c, Orbs.All, screen);
            List<SlotCheck.Answer> found = null;
            Go(c, s.Currency.Tab.P, game => { found = SlotCheck.Run(s, screen, game, x => Progress(x, false)); }, (end, error, time) =>
            {
                if (found == null) { Toast(end ?? "The check did not finish.", null, null); return; }
                foreach (SlotCheck.Answer a in found) if (!a.Ok && a.Found != null) Log("Slot check: " + a.Name + " shows " + a.Found);
                answers = found.ToDictionary(a => a.Name);
            });
        }

        // Everything a run has in common: countdown, keys, errors, and the window that gets out of the way.
        // aim: where the game must be. rest: the open tab, its name is where the mouse points at the end.
        void Go(WaystoneConfig cfg, System.Drawing.Point aim, Action<RealGame> work, Action<string, bool, TimeSpan> done, int wait = 3, TabRef rest = null)
        {
            stopFlag = false;
            running = true;
            now = new Step { Title = "Starting" };
            CloseStrip();
            Render();
            strip = new Strip(GameScreen());
            strip.Say("Starting in " + wait, K("stop") + " cancels");
            strip.Show();
            WindowState = WindowState.Minimized;
            IntPtr own = handle;
            worker = new Thread(() =>
            {
                var game = new RealGame(cfg, () => stopFlag);
                string end = null;
                bool error = false, period = false;
                var watch = Stopwatch.StartNew();
                // exact positions and fixed key holds: this loop only waits for the game to answer
                Inp.Humanize = false;
                try
                {
                    try { period = Native.timeBeginPeriod(1) == 0; } catch { }
                    for (int i = wait; i >= 1; i--) { int n = i; OnUi(delegate { if (strip != null) strip.Say("Starting in " + n, K("stop") + " cancels"); }); game.Pause(1000); }
                    watch.Restart();
                    game.Attach(aim, own, own);
                    work(game);
                }
                catch (StopRun s) { end = s.Message; error = s.IsError; }
                catch (Exception ex) { end = "Unexpected problem: " + ex.Message; error = true; Log(ex.ToString()); }
                finally
                {
                    try { if (end == null || end != "Stopped by you.") game.Rest(rest != null && rest.Tab.Set ? rest.Tab.P : aim); } catch { }
                    Inp.ReleaseAllInputs();
                    if (period) { try { Native.timeEndPeriod(1); } catch { } }
                }
                Log("=== END: " + (end ?? "Finished") + " === " + (int)watch.Elapsed.TotalMinutes + " min " + watch.Elapsed.Seconds + " s");
                try { Console.Beep(error ? 400 : 1200, 400); } catch { }
                TimeSpan time = watch.Elapsed;
                OnUi(delegate
                {
                    running = false;
                    CloseStrip();
                    done(end, error, time);
                    WindowState = WindowState.Normal;
                    Render();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void Progress(string s, bool tablets)
        {
            Step x = Step.Of(s, tablets);
            OnUi(delegate
            {
                if (!running) return;
                now = x;
                if (strip != null) strip.Say(x.Total > 0 ? x.Title + ", " + x.Done + " of " + x.Total : x.Title, K("stop") + " stops", x.Icon, x.Total > 0 ? x.Done / (double)x.Total : 0);
                if (WindowState != WindowState.Minimized) Render();
            });
        }

        void SaveVaal(WaystoneItem before, WaystoneItem after, string outcome)
        {
            var r = new VaalRecord
            {
                Time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Outcome = outcome, ModsBefore = before.ModCount,
                ModsAfter = after.ModCount, Tier = after.Tier, Drop = after.Drop, Effectiveness = after.Effectiveness
            };
            try { File.AppendAllText(FilePath("waystones.jsonl"), ser.Serialize(r) + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        void Quit(object sender, System.ComponentModel.CancelEventArgs e)
        {
            stopFlag = true;
            // the worker must not die with a key or mouse button held down
            if (worker != null && worker.IsAlive) { try { worker.Join(2500); } catch { } }
            Inp.ReleaseAllInputs();
            CloseStrip();
            if (loaded) SaveNow();
            Hotkeys(false);
        }
    }
}
