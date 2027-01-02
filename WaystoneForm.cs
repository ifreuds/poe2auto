// Waystone crafter window, plus the IGame implementation that drives the real game.
// Hotkeys arrive from MainForm while this window is open:
//   F6 = save the selected position   F8 = start   F9 = STOP

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AutoCraft
{
    // Mouse, keyboard and clipboard. Every wait checks for a stop request.
    public class RealGame : IGame
    {
        public static volatile HotKey StopKey = HotKey.Parse("F9"); // the hub sets the key that was chosen
        readonly WaystoneConfig cfg;
        readonly Func<bool> stopRequested;
        readonly ushort[] copyMods;
        readonly Stopwatch clock = Stopwatch.StartNew();
        IntPtr gameWindow = IntPtr.Zero;

        public RealGame(WaystoneConfig cfg, Func<bool> stopRequested)
        {
            this.cfg = cfg;
            this.stopRequested = stopRequested;
            copyMods = cfg.CopyHotkey == "Ctrl+C" ? new ushort[] { Inp.VK_CONTROL }
                : cfg.CopyHotkey == "Ctrl+Alt+C" ? new ushort[] { Inp.VK_CONTROL, Inp.VK_MENU }
                : new ushort[] { Inp.VK_CONTROL, Inp.VK_SHIFT };
        }

        public long NowMs { get { return clock.ElapsedMilliseconds; } }

        void CheckStop()
        {
            if (stopRequested() || StopKey.Down()) throw new StopRun("Stopped by you.", false);
        }

        public void Pause(int ms)
        {
            long end = NowMs + ms;
            do
            {
                CheckStop();
                Thread.Sleep((int)Math.Max(1, Math.Min(5, end - NowMs)));
            } while (NowMs < end);
        }

        static IntPtr WindowAt(Point p)
        {
            IntPtr h = Native.WindowFromPoint(new POINT { X = p.X, Y = p.Y });
            if (h == IntPtr.Zero) return h;
            IntPtr root = Native.GetAncestor(h, 2); // GA_ROOT
            return root == IntPtr.Zero ? h : root;
        }

        // Remembers which window is the game and gives it the focus.
        public void Attach(Point p, IntPtr ownWindow, IntPtr mainWindow)
        {
            gameWindow = WindowAt(p);
            if (gameWindow == IntPtr.Zero || gameWindow == ownWindow || gameWindow == mainWindow)
                throw new StopRun("An AutoCraft window covers the stash. Move it away and start again.", true);
            if (Native.GetForegroundWindow() != gameWindow)
            {
                Native.SetForegroundWindow(gameWindow);
                Pause(300);
            }
        }

        // Input must only ever reach the game, not another window that popped up.
        void CheckTarget(Point p)
        {
            CheckStop();
            if (Native.GetForegroundWindow() != gameWindow) throw new StopRun("The game lost focus.", true);
            if (WindowAt(p) != gameWindow) throw new StopRun("Another window covers the position " + p.X + ", " + p.Y + ".", true);
        }

        int slowest = 50;  // ms the game recently needed to answer a copy
        bool shiftDown;
        long clicked = -1000; // when the last click was sent
        public void HoldShift(bool down)
        {
            if (down == shiftDown) return;
            // the game handles a click a little later. Without Shift by then, it would pick the item up instead of using the orb
            if (!down) while (NowMs - clicked < 200) Thread.Sleep(5);
            if (down) Inp.KeyDown(Inp.VK_SHIFT); else Inp.KeyUp(Inp.VK_SHIFT);
            shiftDown = down;
            Thread.Sleep(20);
        }

        public void Click(Point p, ClickKind kind)
        {
            CheckTarget(p);
            Inp.HoverAt(p.X, p.Y);
            Pause(cfg.ActionDelayMs);
            clicked = NowMs;
            switch (kind)
            {
                case ClickKind.Right: Inp.Click(true); break;
                case ClickKind.Left: Inp.Click(false); break;
                case ClickKind.Ctrl: Inp.ClickWithModifier(Inp.VK_CONTROL); break;
                default:
                    Inp.KeyDown(Inp.VK_SHIFT);
                    try { Thread.Sleep(15); Inp.ClickWithModifier(Inp.VK_CONTROL); }
                    finally { Inp.KeyUp(Inp.VK_SHIFT); }
                    break;
            }
            Pause(cfg.ActionDelayMs);
        }

        // The end of a run: the mouse only points at the name of the tab, so it rests on no item. No click.
        public void Rest(Point p)
        {
            if (stopRequested() || Native.GetForegroundWindow() != gameWindow || WindowAt(p) != gameWindow) return;
            while (NowMs - clicked < 200) Thread.Sleep(5);
            Inp.HoverAt(p.X, p.Y);
        }

        public string Read(Point p, ReadMode mode)
        {
            CheckTarget(p);
            Inp.HoverAt(p.X, p.Y);
            Pause(cfg.ActionDelayMs);
            int tries = mode == ReadMode.Sure ? 5 : mode == ReadMode.Quick ? 1 : 2;
            // An empty slot never answers, so wait only a little longer than the slowest recent answer.
            int wait = mode == ReadMode.Sure ? 600 : Math.Min(cfg.EmptyWaitMs, Math.Max(80, slowest * 2 + 30));
            for (int i = 0; i < tries; i++)
            {
                CheckTarget(p);
                uint before = Native.GetClipboardSequenceNumber();
                // With Shift already down, Ctrl alone makes it Ctrl+Shift+C, which copies the same text.
                if (shiftDown) Inp.SendCombo(new ushort[] { Inp.VK_CONTROL }, Inp.VK_C);
                else Inp.SendCombo(copyMods, Inp.VK_C);
                long sent = NowMs, end = sent + wait;
                while (NowMs < end)
                {
                    if (Native.GetClipboardSequenceNumber() != before)
                    {
                        string t = ClipboardUtil.GetText();
                        if (!string.IsNullOrEmpty(t) && t.Trim().Length > 0)
                        {
                            slowest = (int)Math.Max(NowMs - sent, slowest * 0.95);
                            return t;
                        }
                    }
                    Pause(3);
                }
            }
            return null;
        }

        // For a single item the player points at, in the stash, worn, on the ground or in a shop. The mouse stays still at first,
        // because moving it can close the text of the item. "how" says what worked, for the log.
        public string ReadOne(Point p, out string how)
        {
            how = "";
            var ways = new List<ushort[]> { copyMods };
            foreach (ushort[] m in new[] { new ushort[] { Inp.VK_CONTROL, Inp.VK_MENU }, new ushort[] { Inp.VK_CONTROL } })
                if (!m.SequenceEqual(copyMods)) ways.Add(m);
            // Keys the player still holds would change the copy.
            var held = new ushort[] { Inp.VK_CONTROL, Inp.VK_MENU, Inp.VK_SHIFT };
            long until = NowMs + 600;
            while (NowMs < until && held.Any(k => HotKey.Held(k))) Pause(10);
            foreach (ushort k in held) if (HotKey.Held(k)) Inp.KeyUp(k);

            string plain = null, plainHow = "";
            for (int round = 0; round < 2; round++)
            {
                if (round > 0)
                {
                    CheckTarget(p);
                    Inp.HoverAt(p.X, p.Y);
                    Pause(150);
                }
                foreach (ushort[] mods in ways)
                {
                    CheckTarget(p);
                    uint before = Native.GetClipboardSequenceNumber();
                    long sent = NowMs;
                    Inp.SendCombo(mods, Inp.VK_C);
                    string t = null;
                    for (long end = NowMs + (round == 0 ? 200 : 350); NowMs < end && string.IsNullOrWhiteSpace(t); Pause(5))
                        if (Native.GetClipboardSequenceNumber() != before) t = ClipboardUtil.GetText();
                    if (string.IsNullOrWhiteSpace(t)) continue;
                    string way = string.Join("+", mods.Select(m => m == Inp.VK_CONTROL ? "Ctrl" : m == Inp.VK_MENU ? "Alt" : "Shift").ToArray()) + "+C, " + (NowMs - sent) + " ms, round " + (round + 1);
                    if (HasTiers(t)) { how = way; return t; }
                    if (plain == null) { plain = t; plainHow = way + ", without tiers"; }
                }
                if (plain != null) break;
            }
            how = plainHow;
            return plain;
        }

        // Some keys copy magic and rare items without the lines that name the tier of each modifier.
        public static bool HasTiers(string text)
        {
            return text.Contains("{ ") || !text.Contains("Rarity: Rare") && !text.Contains("Rarity: Magic");
        }
    }

    // Draws the saved slots over the game, so a wrong grid is visible before a run. Clicks pass through.
    public class GridOverlay : Form
    {
        readonly Func<WaystoneConfig> cfg;

        public GridOverlay(Func<WaystoneConfig> cfg)
        {
            this.cfg = cfg;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x20 | 0x80 | 0x80000 | 0x08000000; // transparent, tool window, layered, no activate
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            WaystoneConfig c = cfg();
            if (c.GridFirst.Set && c.GridLast.Set) Draw(e.Graphics, Color.Lime, c.GridFirst, c.GridLast, c.GridSize, c.GridSize, c.GridSlot);
            if (c.InvFirst.Set && c.InvLast.Set) Draw(e.Graphics, Color.Cyan, c.InvFirst, c.InvLast, WaystoneConfig.InvCols, WaystoneConfig.InvRows, c.InvSlot);
        }

        void Draw(Graphics g, Color color, Pt a, Pt b, int cols, int rows, Func<int, Point> slot)
        {
            int w = Math.Max(4, Math.Abs(b.X - a.X) / (cols - 1) - 3), h = Math.Max(4, Math.Abs(b.Y - a.Y) / (rows - 1) - 3);
            using (var pen = new Pen(color))
            using (var brush = new SolidBrush(color))
                for (int i = 0; i < cols * rows; i++)
                {
                    Point p = slot(i);
                    int x = p.X - Left, y = p.Y - Top;
                    g.DrawRectangle(pen, x - w / 2, y - h / 2, w, h);
                    g.FillRectangle(brush, x - 1, y - 1, 3, 3);
                }
        }
    }

    // A small line at the top of the screen, because the main windows are minimized during a run.
    public class StatusStrip : Form
    {
        readonly Label label;

        public StatusStrip(Point near)
        {
            Rectangle s = Screen.FromPoint(near).Bounds;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(s.Left + s.Width / 2 - 280, s.Top, 560, 26);
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = 0.85;
            BackColor = Color.FromArgb(25, 22, 18);
            label = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(230, 200, 130), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            Controls.Add(label);
        }

        public void Say(string s) { label.Text = s + "   (F9 = stop)"; }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x20 | 0x80 | 0x80000 | 0x08000000; // same as the grid: clicks pass through
                return p;
            }
        }
    }

    // one line in waystones.jsonl per Vaal Orb, to learn the real corruption odds
    public class VaalRecord
    {
        public string Time { get; set; }
        public string Outcome { get; set; }
        public int ModsBefore { get; set; }
        public int ModsAfter { get; set; }
        public int Tier { get; set; }
        public int Drop { get; set; }
        public int Effectiveness { get; set; }
    }

    public class WaystoneForm : Form
    {
        // a position the user can capture with F6
        class Spot { public string Name; public Func<Pt> Get; public Action<Pt> Set; public bool Optional; }

        readonly Form main;
        readonly Func<bool> otherRunBusy;
        readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        WaystoneConfig cfg = new WaystoneConfig();
        bool loading;

        Thread worker;
        volatile bool stopFlag, running;

        GridOverlay overlay;
        StatusStrip strip;
        ListView lvSpots;
        DataGridView grid;
        NumericUpDown numTier, numSkipVaal, numDelay, numTabWait, numLimit;
        ComboBox cmbSize, cmbDeposit, cmbCopy;
        CheckBox chkGap, chkClose;
        Button btnBoth, btnCraft, btnSort, btnStop, btnGrid;
        Label lblStatus;
        TextBox txtLog;

        string ConfigFile { get { return Path.Combine(dir, "waystone.json"); } }
        public bool Running { get { return running; } }

        public WaystoneForm(Form main, Func<bool> otherRunBusy)
        {
            this.main = main;
            this.otherRunBusy = otherRunBusy;
            BuildUi();
            LoadConfig();
        }

        // ---------- UI ----------

        static Label Lbl(string text, int x, int y) { return new Label { Text = text, Location = new Point(x, y), AutoSize = true }; }

        void BuildUi()
        {
            Text = "AutoCraft - waystones, version 11"; // raise with every build that is handed out
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ShowInTaskbar = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new Size(990, 700);
            StartPosition = FormStartPosition.CenterScreen;

            var g1 = new GroupBox { Text = "1) Positions: select a row, hover the spot in game, press F6", Bounds = new Rectangle(10, 8, 470, 330) };
            lvSpots = new ListView { Bounds = new Rectangle(10, 22, 450, 266), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            lvSpots.Columns.Add("Position", 300);
            lvSpots.Columns.Add("Saved", 120);
            g1.Controls.Add(lvSpots);
            var btnClear = new Button { Text = "Clear selected", Bounds = new Rectangle(10, 294, 110, 26) };
            btnClear.Click += delegate { SetSelected(new Pt()); };
            g1.Controls.Add(btnClear);
            btnGrid = new Button { Text = "Show grid", Bounds = new Rectangle(126, 294, 90, 26) };
            btnGrid.Click += delegate { ShowGrid(overlay == null); };
            g1.Controls.Add(btnGrid);
            g1.Controls.Add(new Label { Text = "Folder: only if the tab is inside one.", Location = new Point(224, 299), AutoSize = true, ForeColor = Color.Gray });
            Controls.Add(g1);

            var g2 = new GroupBox { Text = "2) Options", Bounds = new Rectangle(490, 8, 490, 330) };
            g2.Controls.Add(Lbl("Stone tier to craft:", 10, 30));
            numTier = Num(200, 26, 1, 16, 15); g2.Controls.Add(numTier);
            g2.Controls.Add(Lbl("Source tab size:", 10, 62));
            cmbSize = Combo(200, 58, "Quad (24 x 24)", "Normal (12 x 12)");
            cmbSize.SelectedIndexChanged += delegate { if (!loading) { PullUi(); FillSpots(); } }; g2.Controls.Add(cmbSize);
            g2.Controls.Add(Lbl("Move stones with:", 10, 94));
            cmbDeposit = Combo(200, 90, "Ctrl+Shift", "Ctrl"); g2.Controls.Add(cmbDeposit);
            g2.Controls.Add(Lbl("Copy hotkey:", 10, 126));
            cmbCopy = Combo(200, 122, "Ctrl+Shift+C", "Ctrl+C", "Ctrl+Alt+C"); g2.Controls.Add(cmbCopy);
            g2.Controls.Add(Lbl("Delay around clicks (ms):", 10, 158));
            numDelay = Num(200, 154, 0, 1000, 30); g2.Controls.Add(numDelay);
            g2.Controls.Add(Lbl("Wait after opening a tab (ms):", 10, 190));
            numTabWait = Num(200, 186, 100, 5000, 500); g2.Controls.Add(numTabWait);
            g2.Controls.Add(Lbl("Only the first stones:", 10, 222));
            numLimit = Num(200, 218, 0, 576, 0); g2.Controls.Add(numLimit);
            g2.Controls.Add(new Label { Text = "0 = all stones, try 3 first", Location = new Point(290, 222), AutoSize = true, ForeColor = Color.Gray });
            g2.Controls.Add(Lbl("Skip the Vaal at effectiveness:", 10, 254));
            numSkipVaal = Num(200, 250, 0, 200, 0); g2.Controls.Add(numSkipVaal);
            g2.Controls.Add(new Label { Text = "0 = always corrupt", Location = new Point(290, 254), AutoSize = true, ForeColor = Color.Gray });
            chkGap = new CheckBox { Text = "Read the whole tab, skip gaps (off = stop at first empty slot)", Location = new Point(13, 278), AutoSize = true };
            g2.Controls.Add(chkGap);
            chkClose = new CheckBox { Text = "Close gaps after sorting (last stones fill the empty slots)", Location = new Point(13, 302), AutoSize = true, Checked = true };
            g2.Controls.Add(chkClose);
            Controls.Add(g2);

            var g3 = new GroupBox { Text = "3) Sorting: the first matching row decides the tab (0 = ignore a limit)", Bounds = new Rectangle(10, 344, 970, 196) };
            grid = new DataGridView
            {
                Bounds = new Rectangle(10, 22, 860, 164),
                RowHeadersWidth = 28,
                AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                BackgroundColor = Color.White
            };
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "On", HeaderText = "On", Width = 34 });
            AddText("Target", "Goes to tab", 120);
            AddText("Tier", "Tier", 44);
            AddText("Drop", "Drop %", 60);
            AddText("Eff", "Effect. %", 66);
            AddText("Rarity", "Rarity %", 62);
            AddText("Pack", "Pack %", 58);
            AddText("Mods", "Mods", 48);
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "All", HeaderText = "Need all", Width = 60 });
            var cc = new DataGridViewComboBoxColumn { Name = "Corr", HeaderText = "Corrupted", Width = 76 };
            cc.Items.AddRange("Any", "Yes", "No");
            grid.Columns.Add(cc);
            AddText("Avoid", "Never with these modifiers ( ; )", 196);
            grid.DefaultValuesNeeded += delegate(object s, DataGridViewRowEventArgs e)
            {
                e.Row.Cells["On"].Value = true; e.Row.Cells["All"].Value = false; e.Row.Cells["Corr"].Value = "Any";
            };
            grid.DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
            grid.CellEndEdit += delegate { PullUi(); FillSpots(); };
            grid.UserDeletedRow += delegate { PullUi(); FillSpots(); };
            g3.Controls.Add(grid);
            var up = new Button { Text = "Up", Bounds = new Rectangle(880, 22, 80, 28) };
            up.Click += delegate { MoveRow(-1); };
            var down = new Button { Text = "Down", Bounds = new Rectangle(880, 54, 80, 28) };
            down.Click += delegate { MoveRow(1); };
            var del = new Button { Text = "Delete", Bounds = new Rectangle(880, 86, 80, 28) };
            del.Click += delegate
            {
                if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
                grid.Rows.Remove(grid.CurrentRow); PullUi(); FillSpots();
            };
            g3.Controls.Add(up); g3.Controls.Add(down); g3.Controls.Add(del);
            Controls.Add(g3);

            btnBoth = Btn("Craft and sort  (F8)", 10, Color.FromArgb(215, 240, 215)); btnBoth.Click += delegate { Start(true, true); };
            btnCraft = Btn("Craft only", 180, SystemColors.Control); btnCraft.Click += delegate { Start(true, false); };
            btnSort = Btn("Sort only", 350, SystemColors.Control); btnSort.Click += delegate { Start(false, true); };
            btnStop = Btn("STOP  (F9)", 520, Color.FromArgb(245, 205, 205)); btnStop.Enabled = false; btnStop.Click += delegate { RequestStop(); };
            lblStatus = new Label { Text = "Idle", Location = new Point(696, 556), AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            Controls.Add(lblStatus);

            txtLog = new TextBox { Bounds = new Rectangle(10, 590, 970, 100), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f), BackColor = Color.White };
            Controls.Add(txtLog);
        }

        void AddText(string name, string header, int width) { grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, Width = width }); }

        static NumericUpDown Num(int x, int y, int min, int max, int v) { return new NumericUpDown { Bounds = new Rectangle(x, y, 80, 24), Minimum = min, Maximum = max, Value = v }; }

        static ComboBox Combo(int x, int y, params object[] items)
        {
            var c = new ComboBox { Bounds = new Rectangle(x, y, 150, 24), DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        Button Btn(string text, int x, Color back)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, 546, 160, 36), BackColor = back };
            Controls.Add(b);
            return b;
        }

        void MoveRow(int by)
        {
            if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
            int from = grid.CurrentRow.Index, to = from + by;
            if (to < 0 || to >= grid.Rows.Count - 1) return;
            DataGridViewRow row = grid.Rows[from];
            grid.Rows.RemoveAt(from);
            grid.Rows.Insert(to, row);
            grid.CurrentCell = row.Cells["Target"];
            PullUi(); FillSpots();
        }

        // ---------- positions ----------

        List<Spot> Spots()
        {
            var l = new List<Spot>();
            AddTab(l, "Source tab", cfg.Source);
            l.Add(new Spot { Name = "First stone slot (top left)", Get = () => cfg.GridFirst, Set = p => cfg.GridFirst = p });
            l.Add(new Spot { Name = "Last stone slot (bottom right)", Get = () => cfg.GridLast, Set = p => cfg.GridLast = p });
            l.Add(new Spot { Name = "First inventory slot (top left)", Get = () => cfg.InvFirst, Set = p => cfg.InvFirst = p });
            l.Add(new Spot { Name = "Last inventory slot (bottom right)", Get = () => cfg.InvLast, Set = p => cfg.InvLast = p });
            AddTab(l, "Currency tab", cfg.Currency);
            foreach (string o in Orbs.All)
            {
                string orb = o;
                l.Add(new Spot
                {
                    Name = "In the currency tab: " + orb, Optional = orb == Orbs.Alchemy,
                    Get = () => cfg.OrbSlots.ContainsKey(orb) ? cfg.OrbSlots[orb] : new Pt(),
                    Set = p => cfg.OrbSlots[orb] = p
                });
            }
            foreach (string t in cfg.Rules.Where(r => r.Enabled && r.Target.Length > 0).Select(r => r.Target).Distinct())
            {
                if (!cfg.Targets.ContainsKey(t)) cfg.Targets[t] = new TabRef();
                AddTab(l, "Tab \"" + t + "\"", cfg.Targets[t]);
            }
            return l;
        }

        static void AddTab(List<Spot> l, string name, TabRef t)
        {
            l.Add(new Spot { Name = name + ": folder", Optional = true, Get = () => t.Folder, Set = p => t.Folder = p });
            l.Add(new Spot { Name = name, Get = () => t.Tab, Set = p => t.Tab = p });
        }

        void FillSpots()
        {
            int sel = lvSpots.SelectedIndices.Count > 0 ? lvSpots.SelectedIndices[0] : 0;
            lvSpots.BeginUpdate();
            lvSpots.Items.Clear();
            foreach (Spot s in Spots())
            {
                Pt p = s.Get();
                var it = new ListViewItem(s.Name) { Tag = s };
                it.SubItems.Add(p.Set ? p.ToString() : s.Optional ? "optional" : "NOT SET");
                it.ForeColor = p.Set ? Color.DarkGreen : s.Optional ? Color.Gray : Color.Firebrick;
                lvSpots.Items.Add(it);
            }
            lvSpots.EndUpdate();
            if (lvSpots.Items.Count > 0) Select(Math.Min(sel, lvSpots.Items.Count - 1));
            if (overlay != null) overlay.Invalidate();
        }

        void ShowGrid(bool show)
        {
            if (show == (overlay != null)) return;
            if (show) { overlay = new GridOverlay(() => cfg); overlay.Show(); }
            else { overlay.Close(); overlay = null; }
            btnGrid.Text = show ? "Hide grid" : "Show grid";
        }

        void Select(int i)
        {
            lvSpots.Items[i].Selected = true;
            lvSpots.Items[i].EnsureVisible();
        }

        void SetSelected(Pt p)
        {
            if (running || lvSpots.SelectedItems.Count == 0) return;
            ((Spot)lvSpots.SelectedItems[0].Tag).Set(p);
            FillSpots();
            SaveConfig();
        }

        // F6: save the cursor position, then move on to the next row
        public void CaptureSelected()
        {
            POINT c;
            if (running || lvSpots.SelectedItems.Count == 0 || !Native.GetCursorPos(out c)) return;
            string name = lvSpots.SelectedItems[0].Text;
            int next = lvSpots.SelectedIndices[0] + 1;
            SetSelected(new Pt(c.X, c.Y));
            if (next < lvSpots.Items.Count) Select(next);
            try { Console.Beep(1200, 80); } catch { }
            Log(name + " saved at " + c.X + ", " + c.Y);
        }

        // ---------- settings ----------

        void LoadConfig()
        {
            loading = true;
            try
            {
                if (File.Exists(ConfigFile)) cfg = ser.Deserialize<WaystoneConfig>(File.ReadAllText(ConfigFile, Encoding.UTF8)) ?? new WaystoneConfig();
                else cfg.Rules = WaystoneConfig.DefaultRules();
            }
            catch (Exception ex)
            {
                Log("Could not read waystone.json, using defaults: " + ex.Message);
                try { File.Copy(ConfigFile, ConfigFile + ".bad", true); } catch { }
                cfg = new WaystoneConfig { Rules = WaystoneConfig.DefaultRules() };
            }
            SetNum(numTier, cfg.StartTier); SetNum(numSkipVaal, cfg.SkipVaalAtEffectiveness);
            SetNum(numDelay, cfg.ActionDelayMs); SetNum(numTabWait, cfg.TabWaitMs); SetNum(numLimit, cfg.StoneLimit);
            cmbSize.SelectedIndex = cfg.GridSize == 12 ? 1 : 0;
            cmbDeposit.SelectedItem = cfg.DepositClick;
            cmbCopy.SelectedItem = cfg.CopyHotkey;
            chkGap.Checked = cfg.SkipGaps;
            chkClose.Checked = cfg.CloseGaps;
            foreach (SortRule r in cfg.Rules)
                grid.Rows.Add(r.Enabled, r.Target, r.Tier, r.MinDrop, r.MinEffectiveness, r.MinRarity, r.MinPackSize, r.MinMods, r.NeedAll, r.Corrupted, r.Avoid);
            loading = false;
            FillSpots();
        }

        static void SetNum(NumericUpDown n, int v) { n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }

        static int Int(DataGridViewRow r, string col)
        {
            int v;
            return int.TryParse(Convert.ToString(r.Cells[col].Value), out v) && v > 0 ? v : 0;
        }

        static bool Bool(DataGridViewRow r, string col) { object v = r.Cells[col].Value; return v is bool && (bool)v; }

        // copies what is on screen into cfg
        void PullUi()
        {
            if (loading) return;
            cfg.StartTier = (int)numTier.Value;
            cfg.SkipVaalAtEffectiveness = (int)numSkipVaal.Value;
            cfg.ActionDelayMs = (int)numDelay.Value;
            cfg.TabWaitMs = (int)numTabWait.Value;
            cfg.StoneLimit = (int)numLimit.Value;
            cfg.ChangeGridSize(cmbSize.SelectedIndex == 1 ? 12 : 24);
            cfg.DepositClick = (string)cmbDeposit.SelectedItem ?? "Ctrl+Shift";
            cfg.CopyHotkey = (string)cmbCopy.SelectedItem ?? "Ctrl+Shift+C";
            cfg.SkipGaps = chkGap.Checked;
            cfg.CloseGaps = chkClose.Checked;
            cfg.Rules = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => new SortRule
            {
                Enabled = Bool(r, "On"),
                Target = Convert.ToString(r.Cells["Target"].Value).Trim(),
                Tier = Int(r, "Tier"), MinDrop = Int(r, "Drop"), MinEffectiveness = Int(r, "Eff"),
                MinRarity = Int(r, "Rarity"), MinPackSize = Int(r, "Pack"), MinMods = Int(r, "Mods"),
                NeedAll = Bool(r, "All"),
                Corrupted = Convert.ToString(r.Cells["Corr"].Value),
                Avoid = Convert.ToString(r.Cells["Avoid"].Value)
            }).ToList();
        }

        public void SaveConfig()
        {
            PullUi();
            try { File.WriteAllText(ConfigFile, ser.Serialize(cfg), Encoding.UTF8); }
            catch (Exception ex) { Log("Could not save waystone.json: " + ex.Message); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            RequestStop();
            ShowGrid(false);
            SaveConfig();
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        // ---------- run ----------

        public void RequestStop() { if (running) stopFlag = true; }

        public void StopAndWait()
        {
            stopFlag = true;
            Thread w = worker;
            if (w != null && w.IsAlive) { try { w.Join(2500); } catch { } }
        }

        public void Start(bool craft, bool sort)
        {
            if (running) return;
            if (otherRunBusy()) { Log("The mod crafter is still running. Stop it first."); return; }
            grid.EndEdit();
            SaveConfig();
            FillSpots();
            List<string> missing = cfg.Missing(craft, sort);
            if (missing.Count > 0)
            {
                Log("Set these first: " + string.Join(", ", missing.ToArray()));
                Status("Setup is not complete", Color.Firebrick);
                return;
            }
            // the worker gets its own copy, so edits during a run cannot affect it
            WaystoneConfig run = ser.Deserialize<WaystoneConfig>(ser.Serialize(cfg));
            ShowGrid(false);
            stopFlag = false;
            running = true;
            Buttons(false);
            var std = new WaystoneConfig();
            if (!cfg.Source.Folder.Set && cfg.GridSize == 24 && cfg.GridFirst.Y == std.GridFirst.Y && cfg.GridLast.Y == std.GridLast.Y)
                Log("Note: the stone grid still has the start values for a tab inside a folder, but no source folder is set. Without a folder the grid sits higher. Check it with \"Show grid\".");
            Log("=== START: " + (craft && sort ? "craft and sort" : craft ? "craft only" : "sort only") + " ===");
            IntPtr own = Handle, mainWindow = main.Handle;
            // both windows would cover the stash, so they get out of the way until the run ends
            main.WindowState = FormWindowState.Minimized;
            WindowState = FormWindowState.Minimized;
            strip = new StatusStrip(run.Source.Tab.P);
            strip.Show();
            worker = new Thread(() => Work(run, craft, sort, own, mainWindow)) { IsBackground = true };
            worker.Start();
        }

        void Work(WaystoneConfig run, bool craft, bool sort, IntPtr own, IntPtr mainWindow)
        {
            var game = new RealGame(run, () => stopFlag);
            var runner = new WaystoneRunner(run, game, Log);
            runner.OnProgress = s => Status(s, Color.DarkOrange);
            runner.OnVaal = SaveVaal;
            runner.OnSortUntil = slot => OnUi(delegate { cfg.SortUntil = slot; SaveConfig(); });
            string end = "Finished";
            bool error = false;
            bool period = false;
            var watch = Stopwatch.StartNew();
            // exact positions and fixed key holds: this loop only waits for the game to answer
            Inp.Humanize = false;
            try
            {
                try { period = Native.timeBeginPeriod(1) == 0; } catch { }
                for (int i = 3; i >= 1; i--) { Status("Starting in " + i + "...", Color.DarkOrange); game.Pause(1000); }
                game.Attach(run.GridSlot(0), own, mainWindow);
                runner.Run(craft, sort);
            }
            catch (StopRun s) { end = s.Message; error = s.IsError; }
            catch (Exception ex) { end = "Unexpected problem: " + ex.Message; error = true; }
            finally
            {
                Inp.ReleaseAllInputs();
                if (period) { try { Native.timeEndPeriod(1); } catch { } }
            }
            Log("=== END: " + end + " ===");
            Log("Total: " + runner.Totals() + "; " + (int)watch.Elapsed.TotalMinutes + " min " + watch.Elapsed.Seconds + " s");
            if (end != "Finished") Log("Check your cursor and inventory before starting again.");
            try { Console.Beep(error ? 400 : 1200, 400); } catch { }
            OnUi(delegate { running = false; Buttons(true); strip.Close(); strip = null; WindowState = FormWindowState.Normal; });
            Status(error ? "Stopped, see the log" : end, error ? Color.Firebrick : Color.DarkGreen);
        }

        void SaveVaal(WaystoneItem before, WaystoneItem after, string outcome)
        {
            var r = new VaalRecord
            {
                Time = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), Outcome = outcome, ModsBefore = before.ModCount,
                ModsAfter = after.ModCount, Tier = after.Tier, Drop = after.Drop, Effectiveness = after.Effectiveness
            };
            try { File.AppendAllText(Path.Combine(dir, "waystones.jsonl"), ser.Serialize(r) + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        void Buttons(bool idle)
        {
            btnBoth.Enabled = btnCraft.Enabled = btnSort.Enabled = idle;
            btnStop.Enabled = !idle;
        }

        void OnUi(Action a)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed && InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }

        void Status(string s, Color c) { OnUi(delegate { lblStatus.Text = s; lblStatus.ForeColor = c; if (strip != null) strip.Say(s); }); }

        void Log(string s)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s;
            try { File.AppendAllText(Path.Combine(dir, "waystone.log"), DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8); } catch { }
            OnUi(delegate { txtLog.AppendText(line + Environment.NewLine); });
        }
    }
}
