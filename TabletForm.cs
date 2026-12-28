// Tablet crafter window. Two pages: filters (what to keep and where it goes) and setup.
// Hotkeys arrive from MainForm while this window is open:
//   F6 = save the selected position   F8 = start   F9 = STOP

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AutoCraft
{
    public class TabletForm : Form
    {
        class Spot { public string Name; public Func<Pt> Get; public Action<Pt> Set; public bool Optional; }

        readonly Form main;
        readonly Func<bool> otherRunBusy;
        readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        TabletConfig cfg = new TabletConfig();
        TabletMods mods = new TabletMods(new List<TabletMod>());
        bool loading;

        Thread worker;
        volatile bool stopFlag, running;

        GridOverlay overlay;
        StatusStrip strip;
        ListBox lstFilters;
        Panel editor;
        CheckBox chkOn, chkGap, chkClose;
        ComboBox cmbType, cmbSize, cmbDeposit, cmbCopy;
        TextBox txtTarget, txtPrice, txtLeague, txtFind, txtLog;
        Label lblPrice, lblStatus;
        NumericUpDown numNeed, numUses, numDelay, numTabWait, numLimit;
        DataGridView grid;
        ListView lvSpots;
        Button btnBoth, btnCraft, btnSort, btnStop, btnGrid;

        string ConfigFile { get { return Path.Combine(dir, "tablet.json"); } }
        public bool Running { get { return running; } }

        public TabletForm(Form main, Func<bool> otherRunBusy)
        {
            this.main = main;
            this.otherRunBusy = otherRunBusy;
            BuildUi();
            try { mods = TabletMods.Load(File.ReadAllText(Path.Combine(dir, "tablet-mods.json"), Encoding.UTF8)); }
            catch (Exception ex) { Log("Could not read tablet-mods.json. Keep it next to AutoCraft.exe. " + ex.Message); }
            LoadConfig();
        }

        // ---------- UI ----------

        static Label Lbl(string text, int x, int y) { return new Label { Text = text, Location = new Point(x, y), AutoSize = true }; }
        static Label Hint(string text, int x, int y) { return new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Color.Gray }; }

        void BuildUi()
        {
            Text = "AutoCraft - tablets, version 3"; // raise with every build that is handed out
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(1040, 730);
            StartPosition = FormStartPosition.CenterScreen;

            var pages = new TabControl { Bounds = new Rectangle(8, 8, 1024, 560) };
            var pf = new TabPage("1) Filters: what to keep");
            var ps = new TabPage("2) Setup: positions and options");
            pages.TabPages.Add(pf); pages.TabPages.Add(ps);
            Controls.Add(pages);
            BuildFilters(pf);
            BuildSetup(ps);

            btnBoth = Btn("Craft and sort  (F8)", 10, Color.FromArgb(215, 240, 215)); btnBoth.Click += delegate { Start(true, true); };
            btnCraft = Btn("Craft only", 180, SystemColors.Control); btnCraft.Click += delegate { Start(true, false); };
            btnSort = Btn("Sort only", 350, SystemColors.Control); btnSort.Click += delegate { Start(false, true); };
            btnStop = Btn("STOP  (F9)", 520, Color.FromArgb(245, 205, 205)); btnStop.Enabled = false; btnStop.Click += delegate { RequestStop(); };
            lblStatus = new Label { Text = "Idle", Location = new Point(696, 584), AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            Controls.Add(lblStatus);
            txtLog = new TextBox { Bounds = new Rectangle(10, 618, 1020, 102), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f), BackColor = Color.White };
            Controls.Add(txtLog);
        }

        void BuildFilters(TabPage p)
        {
            lstFilters = new ListBox { Bounds = new Rectangle(8, 8, 224, 436), IntegralHeight = false, HorizontalScrollbar = true };
            lstFilters.SelectedIndexChanged += delegate { if (!loading) ShowFilter(); };
            p.Controls.Add(lstFilters);
            var add = new Button { Text = "New", Bounds = new Rectangle(8, 450, 70, 28) };
            add.Click += delegate { AddFilter(new TabletFilter { Type = "Abyss" }); };
            var copy = new Button { Text = "Copy", Bounds = new Rectangle(84, 450, 70, 28) };
            copy.Click += delegate { if (Current != null) AddFilter(ser.Deserialize<TabletFilter>(ser.Serialize(Current))); };
            var del = new Button { Text = "Delete", Bounds = new Rectangle(160, 450, 70, 28) };
            del.Click += delegate
            {
                if (running || Current == null) return;
                cfg.Filters.RemoveAt(lstFilters.SelectedIndex);
                FillFilters(Math.Max(0, lstFilters.SelectedIndex - 1)); FillSpots(); SaveConfig();
            };
            p.Controls.Add(add); p.Controls.Add(copy); p.Controls.Add(del);
            p.Controls.Add(new Label { Text = "If a tablet fits several filters, the highest price wins. Order does not matter.", Bounds = new Rectangle(8, 482, 224, 48), ForeColor = Color.Gray });

            editor = new Panel { Bounds = new Rectangle(240, 4, 772, 524) };
            p.Controls.Add(editor);
            chkOn = new CheckBox { Text = "On", Location = new Point(2, 8), AutoSize = true };
            editor.Controls.Add(chkOn);
            editor.Controls.Add(Lbl("Tablet:", 58, 9));
            cmbType = Combo(106, 5, 100, new object[] { "Any" }.Concat(TabletMods.Types).ToArray());
            editor.Controls.Add(cmbType);
            editor.Controls.Add(Lbl("Goes to tab:", 220, 9));
            txtTarget = new TextBox { Bounds = new Rectangle(296, 5, 150, 24) };
            editor.Controls.Add(txtTarget);
            editor.Controls.Add(Lbl("Needs at least", 460, 9));
            numNeed = Num(546, 5, 1, 4, 1); numNeed.Width = 44;
            editor.Controls.Add(numNeed);
            editor.Controls.Add(Lbl("of the wanted", 594, 9));

            editor.Controls.Add(Lbl("Price in exalted:", 2, 41));
            txtPrice = new TextBox { Bounds = new Rectangle(98, 37, 60, 24) };
            editor.Controls.Add(txtPrice);
            lblPrice = Hint("", 164, 41);
            editor.Controls.Add(lblPrice);
            editor.Controls.Add(Lbl("League:", 400, 41));
            txtLeague = new TextBox { Bounds = new Rectangle(450, 37, 120, 24) };
            editor.Controls.Add(txtLeague);
            var check = new Button { Text = "Check price", Bounds = new Rectangle(584, 35, 106, 27) };
            check.Click += delegate { CheckPrice(); };
            editor.Controls.Add(check);

            editor.Controls.Add(Lbl("Find:", 2, 73));
            txtFind = new TextBox { Bounds = new Rectangle(40, 69, 160, 24) };
            txtFind.TextChanged += delegate { HideRows(); };
            editor.Controls.Add(txtFind);
            editor.Controls.Add(Hint("Regal = if a magic tablet has it, keep the tablet: regal and exalt. Without it: alchemy.", 208, 73));

            grid = new DataGridView
            {
                Bounds = new Rectangle(2, 98, 766, 424), RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.CellSelect, BackgroundColor = Color.White
            };
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Want", HeaderText = "Want", Width = 44 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Regal", HeaderText = "Regal", Width = 44 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Min", HeaderText = "Min roll", Width = 58 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Never", HeaderText = "Never", Width = 46 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Affix", HeaderText = "", Width = 46, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Text", HeaderText = "Modifier", Width = 406, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", Width = 100, ReadOnly = true });
            // take a tick over at once, not only after leaving the cell
            grid.CurrentCellDirtyStateChanged += delegate { if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.CellValueChanged += GridChanged;
            grid.DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
            editor.Controls.Add(grid);

            chkOn.CheckedChanged += delegate { Edit(f => f.Enabled = chkOn.Checked); };
            cmbType.SelectedIndexChanged += delegate { if (!loading && Current != null) { Edit(f => f.Type = (string)cmbType.SelectedItem); FillMods(); } };
            txtTarget.TextChanged += delegate { Edit(f => f.Target = txtTarget.Text.Trim()); };
            numNeed.ValueChanged += delegate { Edit(f => f.Need = (int)numNeed.Value); };
            txtPrice.TextChanged += delegate { Edit(SetPrice); ShowPriceAge(); };
            txtLeague.TextChanged += delegate { if (!loading) { cfg.League = txtLeague.Text.Trim(); ShowPriceAge(); } };
        }

        void BuildSetup(TabPage p)
        {
            var g1 = new GroupBox { Text = "Positions: select a row, hover the spot in game, press F6", Bounds = new Rectangle(8, 6, 500, 516) };
            lvSpots = new ListView { Bounds = new Rectangle(10, 22, 480, 450), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            lvSpots.Columns.Add("Position", 330);
            lvSpots.Columns.Add("Saved", 120);
            g1.Controls.Add(lvSpots);
            var btnClear = new Button { Text = "Clear selected", Bounds = new Rectangle(10, 480, 110, 26) };
            btnClear.Click += delegate { SetSelected(new Pt()); };
            g1.Controls.Add(btnClear);
            btnGrid = new Button { Text = "Show grid", Bounds = new Rectangle(126, 480, 90, 26) };
            btnGrid.Click += delegate { ShowGrid(overlay == null); };
            g1.Controls.Add(btnGrid);
            g1.Controls.Add(Hint("Folder: only if the tab is inside one.", 224, 485));
            p.Controls.Add(g1);

            var g2 = new GroupBox { Text = "Options", Bounds = new Rectangle(518, 6, 490, 300) };
            g2.Controls.Add(Lbl("Only the first tablets:", 10, 30));
            numLimit = Num(200, 26, 0, 576, 5); g2.Controls.Add(numLimit);
            g2.Controls.Add(Hint("0 = all tablets, try 5 first", 290, 30));
            g2.Controls.Add(Lbl("Skip tablets with fewer uses than:", 10, 62));
            numUses = Num(200, 58, 1, 100, 10); g2.Controls.Add(numUses);
            g2.Controls.Add(Hint("10 = only unused tablets", 290, 62));
            g2.Controls.Add(Lbl("Source tab size:", 10, 94));
            cmbSize = Combo(200, 90, 150, "Quad (24 x 24)", "Normal (12 x 12)");
            cmbSize.SelectedIndexChanged += delegate { if (!loading) { PullUi(); FillSpots(); } }; g2.Controls.Add(cmbSize);
            g2.Controls.Add(Lbl("Move tablets with:", 10, 126));
            cmbDeposit = Combo(200, 122, 150, "Ctrl+Shift", "Ctrl"); g2.Controls.Add(cmbDeposit);
            g2.Controls.Add(Lbl("Copy hotkey:", 10, 158));
            cmbCopy = Combo(200, 154, 150, "Ctrl+Shift+C", "Ctrl+C", "Ctrl+Alt+C"); g2.Controls.Add(cmbCopy);
            g2.Controls.Add(Lbl("Delay around clicks (ms):", 10, 190));
            numDelay = Num(200, 186, 0, 1000, 30); g2.Controls.Add(numDelay);
            g2.Controls.Add(Lbl("Wait after opening a tab (ms):", 10, 222));
            numTabWait = Num(200, 218, 100, 5000, 500); g2.Controls.Add(numTabWait);
            chkGap = new CheckBox { Text = "Read the whole tab, skip gaps (off = stop at first empty slot)", Location = new Point(13, 254), AutoSize = true };
            g2.Controls.Add(chkGap);
            chkClose = new CheckBox { Text = "Close gaps after sorting (last tablets fill the empty slots)", Location = new Point(13, 276), AutoSize = true, Checked = true };
            g2.Controls.Add(chkClose);
            p.Controls.Add(g2);
        }

        static NumericUpDown Num(int x, int y, int min, int max, int v) { return new NumericUpDown { Bounds = new Rectangle(x, y, 80, 24), Minimum = min, Maximum = max, Value = v }; }

        static ComboBox Combo(int x, int y, int width, params object[] items)
        {
            var c = new ComboBox { Bounds = new Rectangle(x, y, width, 24), DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        Button Btn(string text, int x, Color back)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, 574, 160, 36), BackColor = back };
            Controls.Add(b);
            return b;
        }

        // ---------- filters ----------

        TabletFilter Current { get { int i = lstFilters.SelectedIndex; return i >= 0 && i < cfg.Filters.Count ? cfg.Filters[i] : null; } }

        void AddFilter(TabletFilter f)
        {
            if (running) return;
            cfg.Filters.Add(f);
            FillFilters(cfg.Filters.Count - 1);
            FillSpots();
            SaveConfig();
        }

        static string Line(TabletFilter f) { return (f.Enabled ? "" : "(off) ") + f.Title(); }

        void FillFilters(int select)
        {
            loading = true;
            lstFilters.Items.Clear();
            foreach (TabletFilter f in cfg.Filters) lstFilters.Items.Add(Line(f));
            if (cfg.Filters.Count > 0) lstFilters.SelectedIndex = Math.Min(select, cfg.Filters.Count - 1);
            loading = false;
            ShowFilter();
        }

        void ShowFilter()
        {
            TabletFilter f = Current;
            editor.Enabled = f != null;
            if (f == null) { grid.Rows.Clear(); return; }
            loading = true;
            chkOn.Checked = f.Enabled;
            cmbType.SelectedItem = f.Type;
            txtTarget.Text = f.Target;
            SetNum(numNeed, f.Need);
            txtPrice.Text = f.Price > 0 ? f.Price.ToString("0.##", CultureInfo.InvariantCulture) : "";
            txtLeague.Text = cfg.League;
            loading = false;
            ShowPriceAge();
            FillMods();
        }

        void FillMods()
        {
            TabletFilter f = Current;
            if (f == null) return;
            loading = true;
            grid.Rows.Clear();
            // the modifiers of this tablet type first, they are what makes it special
            foreach (TabletMod m in mods.For(f.Type).OrderBy(m => m.Types.Contains("Any")).ThenBy(m => m.IsPrefix))
            {
                WantedMod w = f.Wanted.FirstOrDefault(x => x.Mod == m.Text);
                int i = grid.Rows.Add(w != null, w != null && w.Regal, w != null && w.Min > 0 ? w.Min.ToString() : "", f.Never.Contains(m.Text), m.Affix, m.Text, m.Name);
                grid.Rows[i].Tag = m;
                grid.Rows[i].Cells["Min"].ReadOnly = !m.HasRange;
                Tint(grid.Rows[i]);
            }
            loading = false;
            HideRows();
        }

        static void Tint(DataGridViewRow r)
        {
            r.DefaultCellStyle.BackColor = Bool(r, "Want") ? Color.FromArgb(222, 243, 222) : Bool(r, "Never") ? Color.FromArgb(250, 222, 222) : Color.White;
        }

        void HideRows()
        {
            string find = txtFind.Text.Trim();
            grid.CurrentCell = null;
            foreach (DataGridViewRow r in grid.Rows)
            {
                var m = (TabletMod)r.Tag;
                r.Visible = find.Length == 0 || (m.Text + " " + m.Name).IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        static bool Bool(DataGridViewRow r, string col) { object v = r.Cells[col].Value; return v is bool && (bool)v; }

        void GridChanged(object s, DataGridViewCellEventArgs e)
        {
            if (loading || e.RowIndex < 0 || Current == null) return;
            DataGridViewRow row = grid.Rows[e.RowIndex];
            string col = grid.Columns[e.ColumnIndex].Name;
            var m = (TabletMod)row.Tag;
            loading = true;
            if (col == "Want")
            {
                row.Cells["Regal"].Value = Bool(row, "Want");
                if (Bool(row, "Want")) row.Cells["Never"].Value = false; else row.Cells["Min"].Value = "";
            }
            if (col == "Never" && Bool(row, "Never")) { row.Cells["Want"].Value = false; row.Cells["Regal"].Value = false; row.Cells["Min"].Value = ""; }
            int min;
            int.TryParse(Convert.ToString(row.Cells["Min"].Value), out min);
            if (col == "Regal" && Bool(row, "Regal") || col == "Min" && min > 0) { row.Cells["Want"].Value = true; row.Cells["Never"].Value = false; }
            if (col == "Min")
            {
                if (min > m.Highest) { min = m.Highest; Log("The highest roll of \"" + m.Text + "\" is " + min + "."); }
                row.Cells["Min"].Value = min > 0 ? min.ToString() : "";
            }
            loading = false;
            Tint(row);
            Edit(f =>
            {
                f.Wanted.RemoveAll(w => w.Mod == m.Text);
                f.Never.Remove(m.Text);
                if (Bool(row, "Want")) f.Wanted.Add(new WantedMod { Mod = m.Text, Min = min, Regal = Bool(row, "Regal") });
                if (Bool(row, "Never")) f.Never.Add(m.Text);
            });
        }

        void Edit(Action<TabletFilter> change)
        {
            TabletFilter f = Current;
            if (loading || f == null) return;
            string target = f.Target, type = f.Type;
            change(f);
            // modifiers that the new type cannot have
            if (f.Type != type)
            {
                Func<string, bool> gone = t => { TabletMod m = mods.Get(t); return m == null || !m.OnType(f.Type); };
                f.Wanted.RemoveAll(w => gone(w.Mod));
                f.Never.RemoveAll(t => gone(t));
            }
            loading = true;
            lstFilters.Items[lstFilters.SelectedIndex] = Line(f);
            loading = false;
            if (f.Target != target) FillSpots();
        }

        void SetPrice(TabletFilter f)
        {
            double v;
            if (!double.TryParse(txtPrice.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) v = 0;
            f.Price = v;
            f.PriceDate = v > 0 ? DateTime.Now.ToString("yyyy-MM-dd") : "";
            f.League = v > 0 ? cfg.League : "";
        }

        void ShowPriceAge()
        {
            TabletFilter f = Current;
            if (f == null) return;
            DateTime d;
            if (f.Price <= 0 || !DateTime.TryParseExact(f.PriceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) { lblPrice.Text = "no price yet"; lblPrice.ForeColor = Color.Gray; return; }
            int days = (int)(DateTime.Now.Date - d).TotalDays;
            bool old = days > 7 || f.League != cfg.League;
            lblPrice.Text = "checked " + f.PriceDate + (f.League.Length > 0 ? ", " + f.League : "") + (old ? " (old)" : "");
            lblPrice.ForeColor = old ? Color.Firebrick : Color.Gray;
        }

        // Opens the trade site and puts the wanted modifiers on the clipboard. Nothing is read from the site.
        void CheckPrice()
        {
            TabletFilter f = Current;
            if (f == null) return;
            if (cfg.League.Length == 0) { Log("Type the league name first, exactly as on the trade site."); return; }
            string list = string.Join(Environment.NewLine, f.Wanted.Select(w => w.Mod + (w.Min > 0 ? "  min " + w.Min : "")).ToArray());
            Log("Search for: " + (f.Type == "Any" ? "any tablet" : f.Type + " Tablet") + ", rare, " + f.Needed + " of: " + string.Join("; ", f.Wanted.Select(w => w.Mod).ToArray()));
            try
            {
                if (list.Length > 0) Clipboard.SetText(list);
                Process.Start(new ProcessStartInfo("https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(cfg.League)) { UseShellExecute = true });
            }
            catch (Exception ex) { Log("Could not open the trade site: " + ex.Message); }
        }

        // ---------- positions ----------

        List<Spot> Spots()
        {
            var l = new List<Spot>();
            AddTab(l, "Source tab", cfg.Source);
            l.Add(new Spot { Name = "First tablet slot (top left)", Get = () => cfg.GridFirst, Set = p => cfg.GridFirst = p });
            l.Add(new Spot { Name = "Last tablet slot (bottom right)", Get = () => cfg.GridLast, Set = p => cfg.GridLast = p });
            l.Add(new Spot { Name = "First inventory slot (top left)", Get = () => cfg.InvFirst, Set = p => cfg.InvFirst = p });
            l.Add(new Spot { Name = "Last inventory slot (bottom right)", Get = () => cfg.InvLast, Set = p => cfg.InvLast = p });
            AddTab(l, "Currency tab", cfg.Currency);
            foreach (string o in TabletOrbs.Passes)
            {
                string orb = o;
                l.Add(new Spot { Name = "In the currency tab: " + orb, Get = () => cfg.OrbSlots.ContainsKey(orb) ? cfg.OrbSlots[orb] : new Pt(), Set = p => cfg.OrbSlots[orb] = p });
            }
            foreach (string t in cfg.Filters.Where(f => f.Enabled && f.Target.Length > 0).Select(f => f.Target).Distinct())
                AddTab(l, "Tab \"" + t + "\"", cfg.Targets.ContainsKey(t) ? cfg.Targets[t] : new TabRef(), t);
            return l;
        }

        // A target tab is only stored once it gets a position, because its name changes while it is typed.
        void AddTab(List<Spot> l, string name, TabRef t, string target = null)
        {
            Action keep = delegate { if (target != null) cfg.Targets[target] = t; };
            l.Add(new Spot { Name = name + ": folder", Optional = true, Get = () => t.Folder, Set = p => { t.Folder = p; keep(); } });
            l.Add(new Spot { Name = name, Get = () => t.Tab, Set = p => { t.Tab = p; keep(); } });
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
            if (lvSpots.Items.Count > 0) SelectSpot(Math.Min(sel, lvSpots.Items.Count - 1));
            if (overlay != null) overlay.Invalidate();
        }

        void SelectSpot(int i) { lvSpots.Items[i].Selected = true; lvSpots.Items[i].EnsureVisible(); }

        void ShowGrid(bool show)
        {
            if (show == (overlay != null)) return;
            if (show) { overlay = new GridOverlay(() => cfg); overlay.Show(); }
            else { overlay.Close(); overlay = null; }
            btnGrid.Text = show ? "Hide grid" : "Show grid";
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
            if (next < lvSpots.Items.Count) SelectSpot(next);
            try { Console.Beep(1200, 80); } catch { }
            Log(name + " saved at " + c.X + ", " + c.Y);
        }

        // ---------- settings ----------

        void LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigFile)) cfg = ser.Deserialize<TabletConfig>(File.ReadAllText(ConfigFile, Encoding.UTF8)) ?? new TabletConfig();
                else TakeWaystoneSetup();
            }
            catch (Exception ex)
            {
                Log("Could not read tablet.json, using defaults: " + ex.Message);
                try { File.Copy(ConfigFile, ConfigFile + ".bad", true); } catch { }
                cfg = new TabletConfig();
            }
            loading = true;
            SetNum(numDelay, cfg.ActionDelayMs); SetNum(numTabWait, cfg.TabWaitMs); SetNum(numLimit, cfg.StoneLimit); SetNum(numUses, cfg.MinUses);
            cmbSize.SelectedIndex = cfg.GridSize == 12 ? 1 : 0;
            cmbDeposit.SelectedItem = cfg.DepositClick;
            cmbCopy.SelectedItem = cfg.CopyHotkey;
            chkGap.Checked = cfg.SkipGaps;
            chkClose.Checked = cfg.CloseGaps;
            FillFilters(0);
            FillSpots();
        }

        // First start: the currency tab, the inventory and the stash grid are the same as for waystones.
        void TakeWaystoneSetup()
        {
            string file = Path.Combine(dir, "waystone.json");
            if (!File.Exists(file)) return;
            WaystoneConfig w = ser.Deserialize<WaystoneConfig>(File.ReadAllText(file, Encoding.UTF8));
            if (w == null) return;
            cfg.GridSize = w.GridSize; cfg.GridFirst = w.GridFirst; cfg.GridLast = w.GridLast;
            cfg.InvFirst = w.InvFirst; cfg.InvLast = w.InvLast;
            cfg.Currency = w.Currency;
            foreach (KeyValuePair<string, Pt> o in w.OrbSlots.Where(o => TabletOrbs.Passes.Contains(o.Key))) cfg.OrbSlots[o.Key] = o.Value;
            cfg.DepositClick = w.DepositClick; cfg.CopyHotkey = w.CopyHotkey;
            cfg.ActionDelayMs = w.ActionDelayMs; cfg.TabWaitMs = w.TabWaitMs;
            cfg.StallTimeoutMs = w.StallTimeoutMs; cfg.EmptyWaitMs = w.EmptyWaitMs;
            Log("Took the currency tab, inventory and stash grid from your waystone setup.");
        }

        static void SetNum(NumericUpDown n, int v) { n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }

        void PullUi()
        {
            if (loading) return;
            cfg.ActionDelayMs = (int)numDelay.Value;
            cfg.TabWaitMs = (int)numTabWait.Value;
            cfg.StoneLimit = (int)numLimit.Value;
            cfg.MinUses = (int)numUses.Value;
            cfg.ChangeGridSize(cmbSize.SelectedIndex == 1 ? 12 : 24);
            cfg.DepositClick = (string)cmbDeposit.SelectedItem ?? "Ctrl+Shift";
            cfg.CopyHotkey = (string)cmbCopy.SelectedItem ?? "Ctrl+Shift+C";
            cfg.SkipGaps = chkGap.Checked;
            cfg.CloseGaps = chkClose.Checked;
        }

        public void SaveConfig()
        {
            grid.EndEdit();
            PullUi();
            try { File.WriteAllText(ConfigFile, ser.Serialize(cfg), Encoding.UTF8); }
            catch (Exception ex) { Log("Could not save tablet.json: " + ex.Message); }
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
            if (otherRunBusy()) { Log("Another run is still active. Stop it first."); return; }
            SaveConfig();
            FillSpots();
            List<string> missing = cfg.MissingSetup(craft, sort, mods);
            if (missing.Count > 0)
            {
                Log("Set these first: " + string.Join(", ", missing.ToArray()));
                Status("Setup is not complete", Color.Firebrick);
                return;
            }
            // the worker gets its own copy, so edits during a run cannot affect it
            TabletConfig run = ser.Deserialize<TabletConfig>(ser.Serialize(cfg));
            ShowGrid(false);
            stopFlag = false;
            running = true;
            Buttons(false);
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

        void Work(TabletConfig run, bool craft, bool sort, IntPtr own, IntPtr mainWindow)
        {
            var game = new RealGame(run, () => stopFlag);
            var runner = new TabletRunner(run, mods, game, Log);
            runner.OnProgress = s => Status(s, Color.DarkOrange);
            runner.OnSortUntil = slot => OnUi(delegate { cfg.SortUntil = slot; SaveConfig(); });
            string end = "Finished";
            bool error = false, period = false;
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
            try { File.AppendAllText(Path.Combine(dir, "tablet.log"), DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8); } catch { }
            OnUi(delegate { txtLog.AppendText(line + Environment.NewLine); });
        }
    }
}
