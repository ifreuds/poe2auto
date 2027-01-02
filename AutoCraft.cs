// AutoCraft — clipboard-based auto-crafter.
// Loops: right-click currency position -> click item position -> send copy hotkey ->
// parse item text from clipboard -> stop when a selected prefix/suffix mod lands.
//
// Target: .NET Framework 4.8 (preinstalled on Windows 10/11).
// Build:  run build.bat (uses the csc.exe that ships with Windows).
//
// Global hotkeys (work while the game has focus):
//   F6 = capture currency position   F7 = capture item position
//   F8 = start                       F9 = STOP (kill switch)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AutoCraft
{
    // ---------------- data models ----------------

    public class ModEntry
    {
        public string mod { get; set; }
        public string affix { get; set; }
        public string group { get; set; }
        public int tier { get; set; }
        public int ilvl { get; set; }
        public string values { get; set; }
    }

    public class ModRule
    {
        public string Affix { get; set; }
        public string Mod { get; set; }      // display text with '#'
        public int MaxTier { get; set; }     // 0 = any tier
        public bool Unarmed { get; set; }    // row keeps its MaxTier but isn't checked
    }

    public class AppConfig
    {
        public int CurrencyX { get; set; }
        public int CurrencyY { get; set; }
        public int ItemX { get; set; }
        public int ItemY { get; set; }
        public bool HasCurrency { get; set; }
        public bool HasItem { get; set; }
        public int ActionDelayMs { get; set; }
        public int PostCraftDelayMs { get; set; }
        public int MaxAttempts { get; set; }
        public string ClickModifier { get; set; }
        public string CopyHotkey { get; set; }
        public bool TopMost { get; set; }
        public bool ShiftHold { get; set; }
        public bool Humanize { get; set; }
        public int StallTimeoutMs { get; set; }
        public List<ModRule> Rules { get; set; }

        public AppConfig()
        {
            ActionDelayMs = 20;
            PostCraftDelayMs = 0;
            StallTimeoutMs = 2500;
            MaxAttempts = 500;
            ClickModifier = "Left click";
            CopyHotkey = "Ctrl+Shift+C";
            TopMost = true;
            ShiftHold = false;
            Humanize = true;
            Rules = new List<ModRule>();
        }
    }

    // one finished run, persisted as a single JSON line in history.jsonl
    public class RunRecord
    {
        public string Start { get; set; }       // ISO-8601 local time
        public int DurationMs { get; set; }
        public int Attempts { get; set; }
        public string Result { get; set; }      // matched / stopped / error / max
        public string Detail { get; set; }      // matched block text, or error message
        public List<string> Targets { get; set; }
        public bool ShiftHold { get; set; }
    }

    // one row in the mod picker (unique affix + mod text)
    public class ModRow
    {
        public string Affix;
        public string Mod;       // original text with '#'
        public string NormMod;   // normalized for matching
        public string Group;
        public List<int> Tiers = new List<int>();
        public bool Selected;
        public int MaxTier;      // 0 = any
    }

    public class MatchRule
    {
        public string Affix;
        public string NormMod;
        public int MaxTier;
        public string Display;
    }

    public class AffixBlock
    {
        public string Affix;   // "prefix" / "suffix"
        public string Name;    // e.g. Beryl
        public string Special = ""; // "fractured", "desecrated", "crafted", or "" for a normal one
        public int Tier;       // 0 = unknown
        public string Head = ""; // the whole "{ ... }" line; it can also name the kinds of the modifier, and what quality adds
        public List<string> Lines = new List<string>();
        public List<string> Norm = new List<string>();

        public override string ToString()
        {
            string t = Tier > 0 ? "T" + Tier : "T?";
            return Affix + "[" + t + "] " + string.Join(" / ", Lines.ToArray());
        }
    }

    // ---------------- clipboard text parsing ----------------

    public static class CraftParser
    {
        static readonly Regex HeaderRe = new Regex(
            "^\\{\\s*((?:[a-z]+\\s+)*)(Prefix|Suffix)\\s+Modifier(?:\\s+\"([^\"]*)\")?(?:\\s*\\(\\s*Tier:\\s*(\\d+)\\s*\\))?",
            RegexOptions.IgnoreCase);
        static readonly Regex TagRe = new Regex(
            "\\s*\\((augmented|desecrated|fractured|crafted|rune|enchant|implicit|unmet)\\)\\s*$",
            RegexOptions.IgnoreCase);
        static readonly Regex RangeRe = new Regex(
            "\\(\\s*-?\\d+(?:\\.\\d+)?\\s*[-–—]\\s*-?\\d+(?:\\.\\d+)?\\s*\\)");
        public static readonly Regex FixedRe = new Regex("\\s*[-\u2013\u2014]\\s*Unscalable Value\\s*$", RegexOptions.IgnoreCase); // "Greater Forgemark - Unscalable Value"
        static readonly Regex NumRe = new Regex("\\d+(?:\\.\\d+)?");
        static readonly Regex WsRe = new Regex("\\s+");

        // "+13(10-14) to maximum Mana" -> "+# to maximum mana"
        public static string Normalize(string line)
        {
            string s = (line ?? "").Trim();
            s = TagRe.Replace(s, "");
            s = FixedRe.Replace(s, "");
            s = RangeRe.Replace(s, "");
            s = NumRe.Replace(s, "#");
            s = WsRe.Replace(s, " ").Trim();
            return s.ToLowerInvariant();
        }

        // "146(135-154)% increased Physical Damage" -> "135 to 154", all ranges of the line
        public static string Ranges(string line)
        {
            var l = new List<string>();
            foreach (Match m in RangeRe.Matches(line ?? "")) l.Add(Regex.Replace(m.Value.Trim('(', ')', ' '), "(?<=\\d)\\s*[-\u2013\u2014]\\s*", " to "));
            return string.Join(", ", l.ToArray());
        }

        public static List<AffixBlock> Parse(string clipboardText)
        {
            var blocks = new List<AffixBlock>();
            if (string.IsNullOrEmpty(clipboardText)) return blocks;

            string[] lines = clipboardText.Replace("\r\n", "\n").Split('\n');
            AffixBlock cur = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("---")) { cur = null; continue; }

                Match m = HeaderRe.Match(line);
                if (m.Success)
                {
                    cur = new AffixBlock { Head = line };
                    cur.Special = m.Groups[1].Value.Trim().ToLowerInvariant();
                    cur.Affix = m.Groups[2].Value.ToLowerInvariant();
                    cur.Name = m.Groups[3].Success ? m.Groups[3].Value : "";
                    cur.Tier = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
                    blocks.Add(cur);
                    continue;
                }
                // any other "{ ... }" header (Implicit, Rune, etc.) ends the current block
                if (line.StartsWith("{")) { cur = null; continue; }

                if (cur != null)
                {
                    cur.Lines.Add(line);
                    cur.Norm.Add(Normalize(line));
                }
            }
            return blocks;
        }

        public static AffixBlock FindMatch(List<AffixBlock> blocks, List<MatchRule> rules, out MatchRule hitRule)
        {
            foreach (AffixBlock b in blocks)
            {
                foreach (MatchRule r in rules)
                {
                    if (!string.Equals(b.Affix, r.Affix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!b.Norm.Contains(r.NormMod)) continue;
                    if (r.MaxTier > 0 && (b.Tier == 0 || b.Tier > r.MaxTier)) continue;
                    hitRule = r;
                    return b;
                }
            }
            hitRule = null;
            return null;
        }
    }

    // ---------------- Win32 ----------------

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    public static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int idx);
        [DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern bool EmptyClipboard();
        [DllImport("user32.dll")] public static extern IntPtr GetClipboardData(uint fmt);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr h);
        [DllImport("user32.dll")] public static extern bool FlashWindow(IntPtr h, bool invert);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        // 1 ms scheduler resolution while a run is active; without it Thread.Sleep(5) lasts ~15 ms
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    }

    public static class Inp
    {
        const uint INPUT_MOUSE = 0;
        const uint INPUT_KEYBOARD = 1;
        const uint MOUSEEVENTF_MOVE = 0x0001;
        const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        const uint MOUSEEVENTF_LEFTUP = 0x0004;
        const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
        const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
        const uint KEYEVENTF_KEYUP = 0x0002;

        const int SM_XVIRTUALSCREEN = 76;
        const int SM_YVIRTUALSCREEN = 77;
        const int SM_CXVIRTUALSCREEN = 78;
        const int SM_CYVIRTUALSCREEN = 79;

        public const ushort VK_SHIFT = 0x10;
        public const ushort VK_CONTROL = 0x11;
        public const ushort VK_MENU = 0x12; // Alt
        public const ushort VK_C = 0x43;

        static volatile bool leftDown, rightDown; // pressed by the app and not let go yet

        static void SendMouse(int dx, int dy, uint flags)
        {
            if (flags == MOUSEEVENTF_LEFTDOWN || flags == MOUSEEVENTF_LEFTUP) leftDown = flags == MOUSEEVENTF_LEFTDOWN;
            if (flags == MOUSEEVENTF_RIGHTDOWN || flags == MOUSEEVENTF_RIGHTUP) rightDown = flags == MOUSEEVENTF_RIGHTDOWN;
            var inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].U.mi.dx = dx;
            inp[0].U.mi.dy = dy;
            inp[0].U.mi.dwFlags = flags;
            Native.SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        static void SendKey(ushort vk, bool up)
        {
            var inp = new INPUT[1];
            inp[0].type = INPUT_KEYBOARD;
            inp[0].U.ki.wVk = vk;
            inp[0].U.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
            Native.SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void MouseMove(int x, int y)
        {
            int vx = Native.GetSystemMetrics(SM_XVIRTUALSCREEN);
            int vy = Native.GetSystemMetrics(SM_YVIRTUALSCREEN);
            int vw = Native.GetSystemMetrics(SM_CXVIRTUALSCREEN);
            int vh = Native.GetSystemMetrics(SM_CYVIRTUALSCREEN);
            if (vw <= 1 || vh <= 1) return;
            int ax = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            int ay = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            SendMouse(ax, ay, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK);
        }

        // ---- timing / humanizing ----
        // Holds must span at least one game frame or the game's input polling can miss the
        // press entirely (a 10 ms C hold dropped ~1 in 6 copy hotkeys in testing).
        // With Humanize on, every hold and gap is randomized in a human-like band and the
        // cursor lands a pixel or two off the exact captured spot.
        static readonly Random Rng = new Random();
        public static volatile bool Humanize = true;

        public static int Jit(int min, int max) { lock (Rng) { return Rng.Next(min, max + 1); } }
        static int Hold(int fixedMs, int min, int max) { return Humanize ? Jit(min, max) : fixedMs; }
        static int JitPx() { return Humanize ? Jit(-2, 2) : 0; }

        // move twice with a tiny pause so the game registers the hover
        public static void HoverAt(int x, int y)
        {
            int jx = JitPx(), jy = JitPx();
            MouseMove(x + jx, y + jy);
            Thread.Sleep(Hold(8, 8, 20));
            MouseMove(x + jx, y + jy);
        }

        public static void Click(bool right)
        {
            SendMouse(0, 0, right ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN);
            Thread.Sleep(Hold(25, 30, 70));
            SendMouse(0, 0, right ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP);
        }

        public static void ClickWithModifier(ushort modifierVk)
        {
            if (modifierVk != 0) { SendKey(modifierVk, false); Thread.Sleep(Hold(15, 15, 35)); }
            Click(false);
            if (modifierVk != 0) { Thread.Sleep(Hold(15, 15, 35)); SendKey(modifierVk, true); }
        }

        public static void KeyDown(ushort vk) { SendKey(vk, false); }
        public static void KeyUp(ushort vk) { SendKey(vk, true); }

        // modifiers already physically/logically held (e.g. Shift in shift-hold mode)
        // are passed in `alreadyHeld` and neither pressed nor released here
        public static void SendCombo(ushort[] modifiers, ushort key, ushort alreadyHeld)
        {
            var mods = new List<ushort>();
            foreach (ushort m in modifiers) if (m != alreadyHeld) mods.Add(m);
            foreach (ushort m in mods) { SendKey(m, false); Thread.Sleep(Hold(15, 15, 35)); }
            SendKey(key, false);
            Thread.Sleep(Hold(30, 35, 70));
            SendKey(key, true);
            Thread.Sleep(Hold(12, 10, 25));
            for (int i = mods.Count - 1; i >= 0; i--) { SendKey(mods[i], true); Thread.Sleep(Hold(10, 10, 25)); }
        }

        public static void SendCombo(ushort[] modifiers, ushort key)
        {
            SendCombo(modifiers, key, 0);
        }

        // safety net on exit: releasing an already-released key/button is harmless
        public static void ReleaseAllInputs()
        {
            SendKey(VK_CONTROL, true);
            SendKey(VK_SHIFT, true);
            SendKey(VK_MENU, true);
            SendKey(VK_C, true);
            // only a button that is really down: the game could take a release alone for a click on the item under the mouse
            if (leftDown) SendMouse(0, 0, MOUSEEVENTF_LEFTUP);
            if (rightDown) SendMouse(0, 0, MOUSEEVENTF_RIGHTUP);
        }
    }

    public static class ClipboardUtil
    {
        const uint CF_UNICODETEXT = 13;

        public static string GetText()
        {
            for (int i = 0; i < 5; i++)
            {
                if (Native.OpenClipboard(IntPtr.Zero))
                {
                    string result = null;
                    try
                    {
                        IntPtr h = Native.GetClipboardData(CF_UNICODETEXT);
                        if (h != IntPtr.Zero)
                        {
                            IntPtr p = Native.GlobalLock(h);
                            if (p != IntPtr.Zero)
                            {
                                try { result = Marshal.PtrToStringUni(p); }
                                finally { Native.GlobalUnlock(h); }
                            }
                        }
                    }
                    finally { Native.CloseClipboard(); }
                    return result;
                }
                Thread.Sleep(20);
            }
            return null;
        }
    }

    // ---------------- main window ----------------

    public class MainForm : Form
    {
        // hotkey ids
        const int HK_CAP_CURRENCY = 1; // F6
        const int HK_CAP_ITEM = 2;     // F7
        const int HK_START = 3;        // F8
        const int HK_STOP = 4;         // F9
        const int WM_HOTKEY = 0x0312;
        const int VK_F6 = 0x75, VK_F7 = 0x76, VK_F8 = 0x77, VK_F9 = 0x78;

        readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string ConfigPath { get { return Path.Combine(baseDir, "config.json"); } }
        string ModsPath { get { return Path.Combine(baseDir, "mods.json"); } }
        string LogPath { get { return Path.Combine(baseDir, "autocraft.log"); } }
        string HistoryPath { get { return Path.Combine(baseDir, "history.jsonl"); } }

        readonly object logLock = new object();
        readonly object historyLock = new object();
        List<RunRecord> history = new List<RunRecord>(); // newest first
        readonly JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        List<ModRow> model = new List<ModRow>();
        AppConfig cfg = new AppConfig();
        // saved rules that found no matching row in mods.json (file missing, mod renamed
        // by a game patch, ...) — kept here so SaveConfig doesn't silently erase them
        List<ModRule> unmappedRules = new List<ModRule>();

        Thread worker;
        volatile bool stopFlag;
        volatile bool running;
        bool suppressCheckEvents;

        // run parameters snapshotted at start (worker thread reads these only)
        Point runCurrency, runItem;
        int runActionDelay, runPostDelay, runMaxAttempts, runStallTimeout;
        bool runShiftHold, runHumanize;
        ushort runClickModifier;
        ushort[] runCopyMods;
        List<MatchRule> runRules;
        int lastCopyRetries; // set by CopyItem: how many extra keystrokes the last read needed

        // controls
        Label lblCurrencyPos, lblItemPos, lblStatus, lblRuleCount, lblAttempts, lblHistorySummary;
        Button btnCapCurrency, btnCapItem, btnStart, btnStop, btnTestParse, btnSetTier, btnHistory, btnClearHistory;
        NumericUpDown numActionDelay, numPostDelay, numMaxAttempts, numMaxTier, numChangeTimeout;
        ComboBox cmbModifier, cmbCopy;
        CheckBox chkTopMost, chkShiftHold, chkHumanize;
        TextBox txtSearch, txtLog;
        ListView lvMods, lvHistory;
        WaystoneForm waystones;

        public MainForm()
        {
            BuildUi();
            LoadMods();
            LoadConfig();
            LoadHistory();
            RefreshModList();
            Log("AutoCraft started. Log file: " + LogPath);
            Log("Hotkeys: F6 = set currency pos, F7 = set item pos, F8 = start, F9 = STOP.");
        }

        // ---------- UI ----------

        void BuildUi()
        {
            Text = "AutoCraft — clipboard craft watcher";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(990, 752);
            StartPosition = FormStartPosition.CenterScreen;

            // 1) positions
            var grpPos = new GroupBox { Text = "1) Positions (hover in game, press hotkey)", Bounds = new Rectangle(10, 8, 470, 150) };
            grpPos.Controls.Add(new Label { Text = "Currency (right-click):", Location = new Point(10, 26), AutoSize = true });
            lblCurrencyPos = new Label { Text = "not set", Location = new Point(150, 26), AutoSize = true, ForeColor = Color.Firebrick };
            grpPos.Controls.Add(lblCurrencyPos);
            btnCapCurrency = new Button { Text = "Capture in 3s  (or F6)", Bounds = new Rectangle(300, 20, 158, 26) };
            btnCapCurrency.Click += delegate { StartCountdownCapture(true); };
            grpPos.Controls.Add(btnCapCurrency);

            grpPos.Controls.Add(new Label { Text = "Item (apply + copy):", Location = new Point(10, 58), AutoSize = true });
            lblItemPos = new Label { Text = "not set", Location = new Point(150, 58), AutoSize = true, ForeColor = Color.Firebrick };
            grpPos.Controls.Add(lblItemPos);
            btnCapItem = new Button { Text = "Capture in 3s  (or F7)", Bounds = new Rectangle(300, 52, 158, 26) };
            btnCapItem.Click += delegate { StartCountdownCapture(false); };
            grpPos.Controls.Add(btnCapItem);

            grpPos.Controls.Add(new Label
            {
                Text = "Tip: F6/F7 work anytime, even while the game is focused.",
                Location = new Point(10, 90),
                AutoSize = true,
                ForeColor = Color.Gray
            });
            chkHumanize = new CheckBox
            {
                Text = "Humanize: random think pauses, jittered delays and cursor wobble",
                Location = new Point(10, 118),
                AutoSize = true,
                Checked = true
            };
            grpPos.Controls.Add(chkHumanize);
            Controls.Add(grpPos);

            // 2) timing & input
            var grpTiming = new GroupBox { Text = "2) Timing && input", Bounds = new Rectangle(488, 8, 492, 150) };
            grpTiming.Controls.Add(new Label { Text = "Action delay (ms):", Location = new Point(10, 26), AutoSize = true });
            numActionDelay = new NumericUpDown { Bounds = new Rectangle(130, 22, 64, 24), Minimum = 0, Maximum = 3000, Value = 20, Increment = 5 };
            grpTiming.Controls.Add(numActionDelay);

            grpTiming.Controls.Add(new Label { Text = "After-craft (ms):", Location = new Point(210, 26), AutoSize = true });
            numPostDelay = new NumericUpDown { Bounds = new Rectangle(316, 22, 64, 24), Minimum = 0, Maximum = 5000, Value = 0, Increment = 10 };
            grpTiming.Controls.Add(numPostDelay);

            grpTiming.Controls.Add(new Label { Text = "Max tries (0=∞):", Location = new Point(392, 26), AutoSize = true });
            numMaxAttempts = new NumericUpDown { Bounds = new Rectangle(392, 46, 88, 24), Minimum = 0, Maximum = 1000000, Value = 500 };
            grpTiming.Controls.Add(numMaxAttempts);

            grpTiming.Controls.Add(new Label { Text = "Apply click:", Location = new Point(10, 58), AutoSize = true });
            cmbModifier = new ComboBox { Bounds = new Rectangle(85, 54, 130, 24), DropDownStyle = ComboBoxStyle.DropDownList };
            cmbModifier.Items.AddRange(new object[] { "Left click", "Shift + Left click", "Ctrl + Left click", "Alt + Left click" });
            cmbModifier.SelectedIndex = 0;
            grpTiming.Controls.Add(cmbModifier);

            grpTiming.Controls.Add(new Label { Text = "Copy hotkey:", Location = new Point(228, 58), AutoSize = true });
            cmbCopy = new ComboBox { Bounds = new Rectangle(310, 54, 118, 24), DropDownStyle = ComboBoxStyle.DropDownList };
            cmbCopy.Items.AddRange(new object[] { "Ctrl+Shift+C", "Ctrl+C", "Ctrl+Alt+C" });
            cmbCopy.SelectedIndex = 0;
            grpTiming.Controls.Add(cmbCopy);

            chkTopMost = new CheckBox { Text = "Keep this window on top", Location = new Point(10, 88), AutoSize = true, Checked = true };
            chkTopMost.CheckedChanged += delegate { TopMost = chkTopMost.Checked; };
            grpTiming.Controls.Add(chkTopMost);

            chkShiftHold = new CheckBox
            {
                Text = "Hold Shift (pick currency once, click item only)",
                Location = new Point(190, 88),
                AutoSize = true,
                Checked = false
            };
            grpTiming.Controls.Add(chkShiftHold);

            grpTiming.Controls.Add(new Label { Text = "Stall timeout (ms):", Location = new Point(10, 120), AutoSize = true });
            numChangeTimeout = new NumericUpDown { Bounds = new Rectangle(140, 116, 64, 24), Minimum = 500, Maximum = 10000, Value = 2500, Increment = 100 };
            grpTiming.Controls.Add(numChangeTimeout);
            grpTiming.Controls.Add(new Label
            {
                Text = "stop if the item hasn't changed after a click",
                Location = new Point(212, 120),
                AutoSize = true,
                ForeColor = Color.Gray
            });
            Controls.Add(grpTiming);

            // 3) mods
            var grpMods = new GroupBox { Text = "3) Stop when one of these mods lands (check them)", Bounds = new Rectangle(10, 164, 970, 316) };
            grpMods.Controls.Add(new Label { Text = "Filter:", Location = new Point(10, 26), AutoSize = true });
            txtSearch = new TextBox { Bounds = new Rectangle(52, 22, 300, 24) };
            txtSearch.TextChanged += delegate { RefreshModList(); };
            grpMods.Controls.Add(txtSearch);

            lblRuleCount = new Label { Text = "0 mod(s) armed", Location = new Point(800, 26), AutoSize = true, ForeColor = Color.DarkGreen };
            grpMods.Controls.Add(lblRuleCount);

            lvMods = new ListView
            {
                Bounds = new Rectangle(10, 52, 950, 220),
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false
            };
            lvMods.Columns.Add("Affix", 70);
            lvMods.Columns.Add("Modifier", 480);
            lvMods.Columns.Add("Group", 130);
            lvMods.Columns.Add("Tiers", 110);
            lvMods.Columns.Add("Stop tier", 90);
            lvMods.ItemChecked += LvMods_ItemChecked;
            grpMods.Controls.Add(lvMods);

            grpMods.Controls.Add(new Label { Text = "Max tier for selected rows (0 = any, T1 = best):", Location = new Point(10, 284), AutoSize = true });
            numMaxTier = new NumericUpDown { Bounds = new Rectangle(280, 280, 56, 24), Minimum = 0, Maximum = 20, Value = 0 };
            grpMods.Controls.Add(numMaxTier);
            btnSetTier = new Button { Text = "Apply to highlighted rows", Bounds = new Rectangle(348, 278, 170, 26) };
            btnSetTier.Click += BtnSetTier_Click;
            grpMods.Controls.Add(btnSetTier);
            Controls.Add(grpMods);

            // 4) run
            var grpRun = new GroupBox { Text = "4) Run", Bounds = new Rectangle(10, 486, 970, 74) };
            btnStart = new Button
            {
                Text = "▶  Start  (F8)",
                Bounds = new Rectangle(10, 24, 160, 38),
                BackColor = Color.FromArgb(215, 240, 215)
            };
            btnStart.Click += delegate { StartRun(); };
            grpRun.Controls.Add(btnStart);

            btnStop = new Button
            {
                Text = "■  STOP  (F9)",
                Bounds = new Rectangle(180, 24, 160, 38),
                BackColor = Color.FromArgb(245, 205, 205),
                Enabled = false
            };
            btnStop.Click += delegate { RequestStop("Stop button"); };
            grpRun.Controls.Add(btnStop);

            btnTestParse = new Button { Text = "Parse clipboard (test)", Bounds = new Rectangle(350, 24, 160, 38) };
            btnTestParse.Click += delegate { TestParseClipboard(); };
            grpRun.Controls.Add(btnTestParse);

            lblStatus = new Label
            {
                Text = "Idle",
                Location = new Point(524, 26),
                AutoSize = true,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            grpRun.Controls.Add(lblStatus);

            lblAttempts = new Label { Text = "", Location = new Point(524, 48), AutoSize = true, ForeColor = Color.Gray };
            grpRun.Controls.Add(lblAttempts);
            Controls.Add(grpRun);

            // bottom bar: log / run history toggle
            btnHistory = new Button { Text = "Show run history", Bounds = new Rectangle(10, 566, 130, 24) };
            btnHistory.Click += delegate { ShowHistory(!lvHistory.Visible); };
            Controls.Add(btnHistory);
            btnClearHistory = new Button { Text = "Clear history", Bounds = new Rectangle(148, 566, 100, 24), Visible = false };
            btnClearHistory.Click += delegate { ClearHistory(); };
            Controls.Add(btnClearHistory);
            lblHistorySummary = new Label { Text = "", Location = new Point(258, 570), AutoSize = true, ForeColor = Color.Gray };
            Controls.Add(lblHistorySummary);

            // waystones and tablets live in the hub now; /old still shows the waystone window
            if (!Program.GearOnly)
            {
            var btnWaystones = new Button { Text = "Waystones...", Bounds = new Rectangle(870, 566, 110, 24) };
            btnWaystones.Click += delegate { ShowWaystones(); };
            Controls.Add(btnWaystones);
            }

            // log
            txtLog = new TextBox
            {
                Bounds = new Rectangle(10, 596, 970, 146),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.5f),
                BackColor = Color.White
            };
            Controls.Add(txtLog);

            // run history (same area as the log, toggled)
            lvHistory = new ListView
            {
                Bounds = new Rectangle(10, 596, 970, 146),
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                Visible = false
            };
            lvHistory.Columns.Add("Date", 125);
            lvHistory.Columns.Add("Duration", 75);
            lvHistory.Columns.Add("Attempts", 70);
            lvHistory.Columns.Add("ms / attempt", 85);
            lvHistory.Columns.Add("Result", 65);
            lvHistory.Columns.Add("Detail", 520);
            Controls.Add(lvHistory);
        }

        // The waystone window takes over F6 and F8 while it is open.
        bool WaystonesOpen { get { return waystones != null && waystones.Visible; } }

        void ShowWaystones()
        {
            if (waystones == null) waystones = new WaystoneForm(this, () => running);
            waystones.TopMost = TopMost;
            waystones.Show();
            waystones.Activate();
        }

        void ShowHistory(bool show)
        {
            lvHistory.Visible = show;
            txtLog.Visible = !show;
            btnClearHistory.Visible = show;
            btnHistory.Text = show ? "Show log" : "Show run history";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Native.RegisterHotKey(Handle, HK_CAP_CURRENCY, 0, VK_F6)) Log("WARN: could not register F6 hotkey (already in use?)");
            if (!Native.RegisterHotKey(Handle, HK_CAP_ITEM, 0, VK_F7)) Log("WARN: could not register F7 hotkey (already in use?)");
            if (!Native.RegisterHotKey(Handle, HK_START, 0, VK_F8)) Log("WARN: could not register F8 hotkey (already in use?)");
            if (!Native.RegisterHotKey(Handle, HK_STOP, 0, VK_F9)) Log("WARN: could not register F9 hotkey (already in use?)");
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                switch (m.WParam.ToInt32())
                {
                    case HK_CAP_CURRENCY: if (WaystonesOpen) waystones.CaptureSelected(); else CapturePosition(true); break;
                    case HK_CAP_ITEM: if (!WaystonesOpen) CapturePosition(false); break;
                    case HK_START: if (WaystonesOpen) waystones.Start(true, true); else StartRun(); break;
                    case HK_STOP:
                        RequestStop("F9 hotkey");
                        if (waystones != null) waystones.RequestStop();
                        break;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            stopFlag = true;
            // wait for the worker so the process can't die mid-SendInput with an injected
            // Ctrl/Shift or mouse button left logically held down system-wide (worker only
            // uses BeginInvoke, never Invoke, so joining from the UI thread cannot deadlock)
            Thread w = worker;
            if (w != null && w.IsAlive)
            {
                try { w.Join(2500); } catch { }
            }
            if (waystones != null) { waystones.StopAndWait(); waystones.SaveConfig(); }
            Inp.ReleaseAllInputs();
            SaveConfig();
            Native.UnregisterHotKey(Handle, HK_CAP_CURRENCY);
            Native.UnregisterHotKey(Handle, HK_CAP_ITEM);
            Native.UnregisterHotKey(Handle, HK_START);
            Native.UnregisterHotKey(Handle, HK_STOP);
            base.OnFormClosing(e);
        }

        // ---------- position capture ----------

        void CapturePosition(bool currency)
        {
            POINT p;
            if (!Native.GetCursorPos(out p)) return;
            if (currency)
            {
                cfg.CurrencyX = p.X; cfg.CurrencyY = p.Y; cfg.HasCurrency = true;
                lblCurrencyPos.Text = p.X + ", " + p.Y;
                lblCurrencyPos.ForeColor = Color.DarkGreen;
                Log("Currency position set: " + p.X + ", " + p.Y);
            }
            else
            {
                cfg.ItemX = p.X; cfg.ItemY = p.Y; cfg.HasItem = true;
                lblItemPos.Text = p.X + ", " + p.Y;
                lblItemPos.ForeColor = Color.DarkGreen;
                Log("Item position set: " + p.X + ", " + p.Y);
            }
            try { Console.Beep(1200, 80); } catch { }
            SaveConfig();
        }

        void StartCountdownCapture(bool currency)
        {
            Button btn = currency ? btnCapCurrency : btnCapItem;
            string original = btn.Text;
            int remaining = 3;
            btn.Enabled = false;
            var t = new System.Windows.Forms.Timer { Interval = 1000 };
            btn.Text = "Hover target... " + remaining;
            t.Tick += delegate
            {
                remaining--;
                if (remaining <= 0)
                {
                    t.Stop();
                    t.Dispose();
                    CapturePosition(currency);
                    btn.Text = original;
                    btn.Enabled = true;
                }
                else
                {
                    btn.Text = "Hover target... " + remaining;
                }
            };
            t.Start();
        }

        // ---------- mods ----------

        void LoadMods()
        {
            model = new List<ModRow>();
            if (!File.Exists(ModsPath))
            {
                Log("ERROR: mods.json not found next to AutoCraft.exe — the mod list is empty.");
                MessageBox.Show("mods.json not found next to AutoCraft.exe.\nPut the mod list file there and restart.",
                    "AutoCraft", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                var entries = ser.Deserialize<List<ModEntry>>(File.ReadAllText(ModsPath, Encoding.UTF8));
                var byKey = new Dictionary<string, ModRow>();
                var order = new List<ModRow>();
                foreach (ModEntry e in entries)
                {
                    if (e == null || e.mod == null || e.affix == null) continue;
                    string affix = e.affix.Trim().ToLowerInvariant();
                    if (affix != "prefix" && affix != "suffix") continue; // only craftable affixes
                    string key = affix + "|" + e.mod;
                    ModRow row;
                    if (!byKey.TryGetValue(key, out row))
                    {
                        row = new ModRow
                        {
                            Affix = affix,
                            Mod = e.mod,
                            NormMod = CraftParser.Normalize(e.mod),
                            Group = e.group ?? ""
                        };
                        byKey[key] = row;
                        order.Add(row);
                    }
                    if (!row.Tiers.Contains(e.tier)) row.Tiers.Add(e.tier);
                    if (!string.IsNullOrEmpty(e.group) && !row.Group.Contains(e.group))
                        row.Group = row.Group.Length == 0 ? e.group : row.Group + "/" + e.group;
                }
                foreach (ModRow r in order) r.Tiers.Sort();
                model = order.OrderBy(r => r.Mod, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Affix).ToList();
                Log("Loaded " + entries.Count + " mod entries → " + model.Count + " unique prefix/suffix mods.");
            }
            catch (Exception ex)
            {
                Log("ERROR loading mods.json: " + ex.Message);
                MessageBox.Show("Could not read mods.json:\n" + ex.Message, "AutoCraft", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static string TiersLabel(ModRow r)
        {
            if (r.Tiers.Count == 0) return "";
            if (r.Tiers.Count == 1) return "T" + r.Tiers[0];
            return "T" + r.Tiers[0] + "–T" + r.Tiers[r.Tiers.Count - 1] + " (" + r.Tiers.Count + ")";
        }

        void RefreshModList()
        {
            suppressCheckEvents = true;
            lvMods.BeginUpdate();
            lvMods.Items.Clear();
            string q = txtSearch.Text.Trim().ToLowerInvariant();
            foreach (ModRow row in model)
            {
                if (q.Length > 0 &&
                    !row.Mod.ToLowerInvariant().Contains(q) &&
                    !row.Affix.Contains(q) &&
                    !row.Group.ToLowerInvariant().Contains(q)) continue;
                var it = new ListViewItem(row.Affix);
                it.SubItems.Add(row.Mod);
                it.SubItems.Add(row.Group);
                it.SubItems.Add(TiersLabel(row));
                it.SubItems.Add(row.MaxTier > 0 ? "≤ T" + row.MaxTier : "any");
                it.Tag = row;
                it.Checked = row.Selected;
                lvMods.Items.Add(it);
            }
            lvMods.EndUpdate();
            suppressCheckEvents = false;
            UpdateRuleCount();
        }

        void LvMods_ItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (suppressCheckEvents) return;
            var row = e.Item.Tag as ModRow;
            if (row == null) return;
            row.Selected = e.Item.Checked;
            UpdateRuleCount();
        }

        void BtnSetTier_Click(object sender, EventArgs e)
        {
            if (lvMods.SelectedItems.Count == 0)
            {
                MessageBox.Show("Highlight one or more rows first (click the row text, not the checkbox).",
                    "AutoCraft", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int tier = (int)numMaxTier.Value;
            foreach (ListViewItem it in lvMods.SelectedItems)
            {
                var row = it.Tag as ModRow;
                if (row == null) continue;
                row.MaxTier = tier;
                it.SubItems[4].Text = tier > 0 ? "≤ T" + tier : "any";
            }
            Log("Stop tier set to " + (tier > 0 ? "≤ T" + tier : "any") + " for " + lvMods.SelectedItems.Count + " row(s).");
        }

        void UpdateRuleCount()
        {
            int n = model.Count(r => r.Selected);
            lblRuleCount.Text = n + " mod(s) armed";
            lblRuleCount.ForeColor = n > 0 ? Color.DarkGreen : Color.Firebrick;
        }

        // ---------- config ----------

        void LoadConfig()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return;
                var loaded = ser.Deserialize<AppConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                if (loaded == null) return;
                cfg = loaded;
                if (cfg.Rules == null) cfg.Rules = new List<ModRule>();

                // map saved rules onto the mod list FIRST, so a later UI-settings failure
                // can never leave the rules unmapped (and wiped on the next save)
                unmappedRules = new List<ModRule>();
                foreach (ModRule rule in cfg.Rules)
                {
                    ModRow row = model.FirstOrDefault(r =>
                        r.Affix == (rule.Affix ?? "").ToLowerInvariant() && r.Mod == rule.Mod);
                    if (row != null)
                    {
                        row.Selected = !rule.Unarmed;
                        row.MaxTier = rule.MaxTier;
                    }
                    else
                    {
                        unmappedRules.Add(rule);
                    }
                }
                if (unmappedRules.Count > 0)
                    Log("WARN: " + unmappedRules.Count + " saved rule(s) not found in mods.json — kept in config but not shown.");

                if (cfg.HasCurrency)
                {
                    lblCurrencyPos.Text = cfg.CurrencyX + ", " + cfg.CurrencyY;
                    lblCurrencyPos.ForeColor = Color.DarkGreen;
                }
                if (cfg.HasItem)
                {
                    lblItemPos.Text = cfg.ItemX + ", " + cfg.ItemY;
                    lblItemPos.ForeColor = Color.DarkGreen;
                }
                numActionDelay.Value = Clamp(cfg.ActionDelayMs, (int)numActionDelay.Minimum, (int)numActionDelay.Maximum);
                numPostDelay.Value = Clamp(cfg.PostCraftDelayMs, (int)numPostDelay.Minimum, (int)numPostDelay.Maximum);
                numMaxAttempts.Value = Clamp(cfg.MaxAttempts, 0, (int)numMaxAttempts.Maximum);
                numChangeTimeout.Value = Clamp(cfg.StallTimeoutMs, (int)numChangeTimeout.Minimum, (int)numChangeTimeout.Maximum);
                if (cfg.ClickModifier != null && cmbModifier.Items.Contains(cfg.ClickModifier)) cmbModifier.SelectedItem = cfg.ClickModifier;
                if (cfg.CopyHotkey != null && cmbCopy.Items.Contains(cfg.CopyHotkey)) cmbCopy.SelectedItem = cfg.CopyHotkey;
                chkTopMost.Checked = cfg.TopMost;
                TopMost = cfg.TopMost;
                chkShiftHold.Checked = cfg.ShiftHold;
                chkHumanize.Checked = cfg.Humanize;
                Log("Config loaded from config.json.");
            }
            catch (Exception ex)
            {
                Log("WARN: could not load config.json: " + ex.Message);
            }
        }

        static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }

        void SaveConfig()
        {
            try
            {
                cfg.ActionDelayMs = (int)numActionDelay.Value;
                cfg.PostCraftDelayMs = (int)numPostDelay.Value;
                cfg.MaxAttempts = (int)numMaxAttempts.Value;
                cfg.StallTimeoutMs = (int)numChangeTimeout.Value;
                cfg.ClickModifier = (string)cmbModifier.SelectedItem;
                cfg.CopyHotkey = (string)cmbCopy.SelectedItem;
                cfg.TopMost = chkTopMost.Checked;
                cfg.ShiftHold = chkShiftHold.Checked;
                cfg.Humanize = chkHumanize.Checked;
                // keep tiers set on unchecked rows (Unarmed) and rules that didn't map
                // onto the current mods.json, so neither is silently lost on save
                var rules = model.Where(r => r.Selected || r.MaxTier > 0)
                    .Select(r => new ModRule { Affix = r.Affix, Mod = r.Mod, MaxTier = r.MaxTier, Unarmed = !r.Selected })
                    .ToList();
                rules.AddRange(unmappedRules);
                cfg.Rules = rules;
                File.WriteAllText(ConfigPath, ser.Serialize(cfg), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Log("WARN: could not save config.json: " + ex.Message);
            }
        }

        // ---------- run control ----------

        ushort ClickModifierVk()
        {
            switch ((string)cmbModifier.SelectedItem)
            {
                case "Shift + Left click": return Inp.VK_SHIFT;
                case "Ctrl + Left click": return Inp.VK_CONTROL;
                case "Alt + Left click": return Inp.VK_MENU;
                default: return 0;
            }
        }

        ushort[] CopyModifierVks()
        {
            switch ((string)cmbCopy.SelectedItem)
            {
                case "Ctrl+C": return new ushort[] { Inp.VK_CONTROL };
                case "Ctrl+Alt+C": return new ushort[] { Inp.VK_CONTROL, Inp.VK_MENU };
                default: return new ushort[] { Inp.VK_CONTROL, Inp.VK_SHIFT };
            }
        }

        void StartRun()
        {
            if (waystones != null && waystones.Running) { Log("The waystone run is still active. Stop it first (F9)."); return; }
            if (running) { Log("Already running — press F9 to stop."); return; }
            // no MessageBox on hotkey-reachable failure paths: a modal dialog pumps messages,
            // so repeated F8 presses (often with the game covering the dialog) would stack
            // duplicate dialogs. Status label + log + beep instead.
            if (!cfg.HasCurrency || !cfg.HasItem)
            {
                Log("Cannot start: set both positions first (F6 currency, F7 item).");
                SetStatusDirect("Set positions first: F6 currency, F7 item", Color.Firebrick);
                ErrorBeep();
                return;
            }
            var rules = model.Where(r => r.Selected)
                .Select(r => new MatchRule
                {
                    Affix = r.Affix,
                    NormMod = r.NormMod,
                    MaxTier = r.MaxTier,
                    Display = r.Affix + " \"" + r.Mod + "\"" + (r.MaxTier > 0 ? " (≤ T" + r.MaxTier + ")" : "")
                }).ToList();
            if (rules.Count == 0)
            {
                Log("Cannot start: no target mods checked.");
                SetStatusDirect("Check at least one target mod first", Color.Firebrick);
                ErrorBeep();
                return;
            }

            SaveConfig();

            runCurrency = new Point(cfg.CurrencyX, cfg.CurrencyY);
            runItem = new Point(cfg.ItemX, cfg.ItemY);
            runActionDelay = (int)numActionDelay.Value;
            runPostDelay = (int)numPostDelay.Value;
            runMaxAttempts = (int)numMaxAttempts.Value;
            runStallTimeout = (int)numChangeTimeout.Value;
            runShiftHold = chkShiftHold.Checked;
            runHumanize = chkHumanize.Checked;
            Inp.Humanize = runHumanize;
            runClickModifier = ClickModifierVk();
            runCopyMods = CopyModifierVks();
            runRules = rules;

            stopFlag = false;
            running = true;
            btnStart.Enabled = false;
            btnStop.Enabled = true;
            SetStatus("Starting...", Color.DarkOrange);

            Log("=== RUN START ===");
            Log("Currency: " + runCurrency.X + "," + runCurrency.Y + "  Item: " + runItem.X + "," + runItem.Y +
                "  click: " + (runShiftHold ? "Shift-hold (currency picked once)" : (string)cmbModifier.SelectedItem) +
                "  copy: " + (string)cmbCopy.SelectedItem +
                "  delays: " + runActionDelay + "/" + runPostDelay + " ms, stall timeout " + runStallTimeout + " ms" +
                "  humanize: " + (runHumanize ? "on" : "off") +
                "  max tries: " + (runMaxAttempts == 0 ? "∞" : runMaxAttempts.ToString()));
            foreach (MatchRule r in rules) Log("  target: " + r.Display);

            worker = new Thread(RunLoop) { IsBackground = true };
            worker.Start();
        }

        public void RequestStop(string source)
        {
            if (!running) return;
            stopFlag = true;
            Log("STOP requested (" + source + ").");
        }

        // returns true if stop was requested during the sleep
        bool SleepChecked(int ms)
        {
            // wall-clock based: Thread.Sleep(n) can overshoot (15 ms scheduler slices when
            // no timeBeginPeriod is active), so never count requested ms as elapsed ms
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                if (stopFlag) return true;
                if ((Native.GetAsyncKeyState(VK_F9) & 0x8000) != 0) { stopFlag = true; return true; }
                long left = ms - sw.ElapsedMilliseconds;
                Thread.Sleep((int)Math.Max(1, Math.Min(5, left)));
            }
            return stopFlag;
        }

        // only accepts text once the clipboard sequence number has changed, i.e. the game
        // actually wrote something after our copy keystroke — never stale pre-craft text
        string WaitForCopiedText(int timeoutMs, uint seqBefore)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (Native.GetClipboardSequenceNumber() != seqBefore)
                {
                    string t = ClipboardUtil.GetText();
                    if (!string.IsNullOrEmpty(t)) return t;
                }
                if (SleepChecked(3)) return null;
            }
            return null;
        }

        // The copy hotkey only works when the game window has keyboard focus. Clicking the
        // game focuses it as a side effect, but the pre-craft read sends keys before any
        // click, so focus whatever window sits under the item position explicitly.
        void FocusWindowAt(Point p)
        {
            try
            {
                var pt = new POINT { X = p.X, Y = p.Y };
                IntPtr h = Native.WindowFromPoint(pt);
                if (h == IntPtr.Zero) return;
                IntPtr root = Native.GetAncestor(h, 2); // GA_ROOT
                if (root == IntPtr.Zero) root = h;
                if (root == Handle)
                {
                    Log("WARN: the item position is over the AutoCraft window itself — move this window or re-capture the item position.");
                    return;
                }
                if (Native.GetForegroundWindow() == root) return;
                Log("Game window was not focused — activating it.");
                if (!Native.SetForegroundWindow(root))
                {
                    // Windows only lets the current foreground process hand focus over; a
                    // quick Alt tap is the documented way to earn that right
                    Inp.KeyDown(Inp.VK_MENU); Thread.Sleep(20); Inp.KeyUp(Inp.VK_MENU); Thread.Sleep(20);
                    Native.SetForegroundWindow(root);
                }
                SleepChecked(300);
            }
            catch { }
        }

        // Sends the copy hotkey and returns the clipboard text. Retries ONLY the copy
        // (never clicks) when the game drops the keystroke. null = gave up or stop requested.
        string CopyItem(bool shiftHeld, string label)
        {
            int fails = 0;
            lastCopyRetries = 0;
            while (!stopFlag)
            {
                uint seqBefore = Native.GetClipboardSequenceNumber();
                Inp.SendCombo(runCopyMods, Inp.VK_C, shiftHeld ? Inp.VK_SHIFT : (ushort)0);
                // The game normally answers within ~100 ms, but while it is still applying a
                // click the reply can arrive several hundred ms late; waiting for it is far
                // cheaper than sending another keystroke and catching the late reply by luck.
                string t = WaitForCopiedText(600, seqBefore);
                if (stopFlag) return null;
                if (!string.IsNullOrEmpty(t) && t.Trim().Length > 0) return t;
                fails++;
                lastCopyRetries = fails;
                if (fails >= 5) return null;
                Log(label + ": no fresh item text, retrying copy (" + fails + "/5).");
                Inp.HoverAt(runItem.X, runItem.Y);
                if (SleepChecked(30)) return null;
            }
            return null;
        }

        static string Describe(string itemText)
        {
            List<AffixBlock> blocks = CraftParser.Parse(itemText);
            if (blocks.Count == 0) return "no prefix/suffix modifiers";
            var parts = new List<string>();
            foreach (AffixBlock b in blocks) parts.Add(b.ToString());
            return string.Join("  |  ", parts.ToArray());
        }

        void RunLoop()
        {
            bool matched = false;
            string finishReason = "stopped";
            string detail = "";
            bool shiftDown = false;
            bool periodSet = false;
            int attempt = 0;
            DateTime loopStart = DateTime.MinValue;
            // adaptive pre-copy wait: grows when the first copy after a click still shows
            // the previous roll (game applied the click slower than it answered the copy),
            // shrinks again while first copies come back fresh
            int adaptive = 0, recopied = 0;
            try
            {
                // countdown so the user can focus the game window
                for (int i = 3; i >= 1; i--)
                {
                    SetStatus("Starting in " + i + "...", Color.DarkOrange);
                    if (SleepChecked(1000)) { Finish("stopped before start", false, null); return; }
                }

                loopStart = DateTime.Now;
                try { if (Native.timeBeginPeriod(1) == 0) periodSet = true; } catch { }
                int readPauseIn = Inp.Jit(35, 50); // attempts until the next longer "reading" pause

                // Read the item BEFORE the first click. Every later read must differ from the
                // previous one before another click is allowed, so at most one click is ever
                // in flight and a logged result is always the item's true current state.
                // Without this seed, a slow first apply would make every logged line one
                // click behind, and the loop would stop one roll too late.
                FocusWindowAt(runItem);
                if (stopFlag) { Finish("stopped before start", false, null); return; }
                Inp.HoverAt(runItem.X, runItem.Y);
                if (SleepChecked(runActionDelay)) { Finish("stopped before start", false, null); return; }
                string lastText = CopyItem(false, "Pre-craft read");
                if (lastText == null)
                {
                    if (stopFlag) { Finish("stopped before start", false, null); return; }
                    finishReason = "ERROR — could not read the item before the first click. Check the item position and the copy hotkey. Nothing was crafted.";
                    ErrorBeep();
                    Finish(finishReason, false, null);
                    return;
                }
                Log("Pre-craft item: " + Describe(lastText));

                if (runShiftHold)
                {
                    // pick the currency up once; Shift stays held for the whole run so the
                    // game keeps it on the cursor after each apply
                    Inp.HoverAt(runCurrency.X, runCurrency.Y);
                    if (!SleepChecked(runActionDelay))
                    {
                        Inp.Click(true);
                        if (!SleepChecked(runActionDelay))
                        {
                            Inp.KeyDown(Inp.VK_SHIFT);
                            shiftDown = true;
                            SleepChecked(10);
                        }
                    }
                }

                while (!stopFlag)
                {
                    if (runMaxAttempts > 0 && attempt >= runMaxAttempts)
                    {
                        finishReason = "max attempts (" + runMaxAttempts + ") reached";
                        break;
                    }
                    attempt++;
                    DateTime attemptStart = DateTime.Now;
                    SetStatus("Attempt " + attempt + " — crafting...", Color.DarkOrange);
                    SetAttempts("attempts: " + attempt);

                    // a human doesn't click on a metronome: a short random think time each
                    // attempt, and now and then a longer pause as if re-reading the item
                    int actionDelay = runActionDelay, postDelay = runPostDelay;
                    if (runHumanize)
                    {
                        int think = Inp.Jit(40, 180);
                        if (--readPauseIn <= 0) { think += Inp.Jit(400, 900); readPauseIn = Inp.Jit(35, 50); }
                        if (SleepChecked(think)) break;
                        actionDelay = runActionDelay * Inp.Jit(70, 150) / 100;
                        postDelay = runPostDelay * Inp.Jit(70, 150) / 100;
                    }

                    if (!runShiftHold)
                    {
                        // 1) right-click the currency
                        Inp.HoverAt(runCurrency.X, runCurrency.Y);
                        if (SleepChecked(actionDelay)) break;
                        Inp.Click(true);
                        if (SleepChecked(actionDelay)) break;
                    }

                    // 2) apply on the item
                    Inp.HoverAt(runItem.X, runItem.Y);
                    if (SleepChecked(actionDelay)) break;
                    if (runShiftHold) Inp.Click(false);
                    else Inp.ClickWithModifier(runClickModifier);
                    if (SleepChecked(postDelay + adaptive)) break;

                    // 3) copy item text (cursor is still on the item).
                    // - If the read fails, retry ONLY the copy — never apply more currency
                    //   to an item whose result we haven't verified.
                    // - If the text is identical to the previous attempt, the tooltip most
                    //   likely hasn't updated yet: re-copy until it changes or the change
                    //   timeout elapses. Only a timeout counts as a real "unchanged".
                    // Wait until the item text differs from what it was BEFORE this click.
                    // Nothing is clicked again until that happens: a stall means out of
                    // currency, wrong positions or a lagging game, and the only safe move
                    // is to stop and leave the item exactly as it is.
                    string text = null;
                    bool stalled = false;
                    int copies = 0, retries = 0;
                    var changeSw = System.Diagnostics.Stopwatch.StartNew();
                    while (!stopFlag)
                    {
                        copies++;
                        string t = CopyItem(shiftDown, "Attempt " + attempt);
                        retries += lastCopyRetries;
                        if (t == null) break; // copy gave up, or stop requested
                        if (t != lastText) { text = t; break; }
                        if (changeSw.ElapsedMilliseconds >= runStallTimeout) { stalled = true; break; }
                        if (SleepChecked(10)) break;
                    }
                    if (stopFlag) break;

                    if (stalled)
                    {
                        finishReason = "ERROR — item did not change within " + runStallTimeout + " ms after the click. Out of currency, wrong positions, or the game is lagging. No further clicks were sent; the item is unchanged.";
                        detail = finishReason.Substring(8);
                        ErrorBeep();
                        break;
                    }
                    if (text == null)
                    {
                        finishReason = "ERROR — could not read item text after 5 copy tries (the game did not answer the copy hotkey). Check the item position, the copy hotkey, and that the game window has focus. NOT crafting again on an unverified item.";
                        detail = finishReason.Substring(8);
                        ErrorBeep();
                        break;
                    }
                    lastText = text;

                    // Both a stale first copy and a late reply mean the copy went out before
                    // the game had finished applying the click. Grow the pre-copy wait fast,
                    // shrink it slowly, so it settles where the first copy usually succeeds.
                    if (copies > 1 || retries > 0) { recopied++; adaptive = Math.Min(adaptive + 20, 400); }
                    else adaptive = Math.Max(adaptive - 2, 0);

                    // 4) parse & check
                    List<AffixBlock> blocks = CraftParser.Parse(text);
                    string tag = "Attempt " + attempt + " (" + (int)(DateTime.Now - attemptStart).TotalMilliseconds + " ms" +
                                 (copies > 1 ? ", " + copies + " copies" : "") +
                                 (retries > 0 ? ", late reply" : "") + ")";
                    if (blocks.Count == 0)
                    {
                        Log(tag + ": no prefix/suffix modifiers found in item text.");
                    }
                    else
                    {
                        var parts = new List<string>();
                        foreach (AffixBlock b in blocks) parts.Add(b.ToString());
                        Log(tag + ": " + string.Join("  |  ", parts.ToArray()));
                    }

                    MatchRule hit;
                    AffixBlock hitBlock = CraftParser.FindMatch(blocks, runRules, out hit);
                    if (hitBlock != null)
                    {
                        // belt and braces: re-read the item after a short pause and make sure
                        // the match is really what is on the item right now
                        if (SleepChecked(200)) break;
                        string again = CopyItem(shiftDown, "Verify");
                        if (again != null && again != text)
                        {
                            MatchRule hit2;
                            AffixBlock hb2 = CraftParser.FindMatch(CraftParser.Parse(again), runRules, out hit2);
                            if (hb2 == null)
                            {
                                finishReason = "ERROR — the match did NOT survive verification. The item now reads: " + Describe(again) +
                                               ". No further clicks were sent. Please check the item in game and report this log.";
                                detail = finishReason.Substring(8);
                                ErrorBeep();
                                break;
                            }
                            hitBlock = hb2;
                            hit = hit2;
                        }
                        matched = true;
                        detail = hitBlock + "   [rule: " + hit.Display + "]";
                        finishReason = "MATCHED after " + attempt + " attempt(s), verified by a second read: " + detail;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                finishReason = "ERROR — " + ex.Message;
                detail = ex.Message;
            }
            finally
            {
                if (shiftDown) { try { Inp.KeyUp(Inp.VK_SHIFT); } catch { } }
                if (periodSet) { try { Native.timeEndPeriod(1); } catch { } }
            }

            RunRecord rec = null;
            if (attempt > 0)
            {
                int durationMs = (int)(DateTime.Now - loopStart).TotalMilliseconds;
                string result = matched ? "matched"
                    : finishReason.StartsWith("ERROR") ? "error"
                    : finishReason.StartsWith("max attempts") ? "max"
                    : "stopped";
                rec = new RunRecord
                {
                    Start = loopStart.ToString("yyyy-MM-ddTHH:mm:ss"),
                    DurationMs = durationMs,
                    Attempts = attempt,
                    Result = result,
                    Detail = detail,
                    Targets = runRules.Select(r => r.Display).ToList(),
                    ShiftHold = runShiftHold
                };
                finishReason += "   (" + FormatDuration(durationMs) + ", " + attempt + " attempt(s), " +
                                (durationMs / attempt) + " ms/attempt, " + recopied + " needed a re-copy, adaptive wait ended at " +
                                adaptive + " ms)";
            }
            Finish(finishReason, matched, rec);
        }

        void Finish(string reason, bool matched, RunRecord rec)
        {
            Log("=== RUN END: " + reason + " ===");
            if (rec != null) AppendHistory(rec);
            // 'running' is cleared on the UI thread so StartRun (also UI thread) can never
            // see a half-finished run: F8 pressed before this delegate executes is rejected
            // by the running-guard instead of racing the button/status updates.
            bool posted = false;
            try
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke((Action)(delegate
                    {
                        try
                        {
                            running = false;
                            btnStart.Enabled = true;
                            btnStop.Enabled = false;
                            if (matched)
                            {
                                SetStatusDirect("MATCHED — stopped. Check your item!", Color.Green);
                                Native.FlashWindow(Handle, true);
                            }
                            else if (reason.StartsWith("ERROR"))
                            {
                                SetStatusDirect("Stopped with error — see log.", Color.Firebrick);
                            }
                            else
                            {
                                SetStatusDirect("Stopped.", Color.Black);
                            }
                        }
                        catch { running = false; }
                    }));
                    posted = true;
                }
            }
            catch { }
            if (!posted) running = false;
            if (matched) SuccessBeep();
        }

        static void SuccessBeep()
        {
            try
            {
                Console.Beep(880, 150);
                Console.Beep(1100, 150);
                Console.Beep(1320, 300);
            }
            catch { }
        }

        static void ErrorBeep()
        {
            try { Console.Beep(300, 400); } catch { }
        }

        // ---------- run history ----------

        static string FormatDuration(int ms)
        {
            if (ms < 1000) return ms + " ms";
            int s = ms / 1000;
            if (s < 60) return s + "." + ((ms % 1000) / 100) + " s";
            int m = s / 60;
            if (m < 60) return m + "m " + (s % 60).ToString("00") + "s";
            return (m / 60) + "h " + (m % 60).ToString("00") + "m";
        }

        void LoadHistory()
        {
            history = new List<RunRecord>();
            try
            {
                if (!File.Exists(HistoryPath)) { UpdateHistorySummary(); return; }
                int bad = 0;
                foreach (string line in File.ReadAllLines(HistoryPath, Encoding.UTF8))
                {
                    if (line.Trim().Length == 0) continue;
                    try
                    {
                        RunRecord r = ser.Deserialize<RunRecord>(line);
                        if (r != null) history.Insert(0, r); // file is oldest-first; list is newest-first
                    }
                    catch { bad++; }
                }
                if (bad > 0) Log("WARN: " + bad + " unreadable line(s) in history.jsonl were skipped.");
                lvHistory.BeginUpdate();
                foreach (RunRecord r in history) lvHistory.Items.Add(HistoryItem(r));
                lvHistory.EndUpdate();
                UpdateHistorySummary();
            }
            catch (Exception ex)
            {
                Log("WARN: could not load history.jsonl: " + ex.Message);
            }
        }

        static ListViewItem HistoryItem(RunRecord r)
        {
            string date = r.Start ?? "";
            DateTime dt;
            if (DateTime.TryParse(r.Start, out dt)) date = dt.ToString("yyyy-MM-dd HH:mm");
            var it = new ListViewItem(date);
            it.SubItems.Add(FormatDuration(r.DurationMs));
            it.SubItems.Add(r.Attempts.ToString());
            it.SubItems.Add(r.Attempts > 0 ? (r.DurationMs / r.Attempts).ToString() : "");
            it.SubItems.Add(r.Result ?? "");
            string detail = r.Detail ?? "";
            if (detail.Length == 0 && r.Targets != null && r.Targets.Count > 0)
                detail = "targets: " + string.Join(", ", r.Targets.ToArray());
            it.SubItems.Add(detail);
            switch (r.Result)
            {
                case "matched": it.ForeColor = Color.Green; break;
                case "error": it.ForeColor = Color.Firebrick; break;
                default: it.ForeColor = Color.Black; break;
            }
            it.Tag = r;
            return it;
        }

        // called from the worker thread
        void AppendHistory(RunRecord rec)
        {
            try
            {
                string json = ser.Serialize(rec);
                lock (historyLock) { File.AppendAllText(HistoryPath, json + Environment.NewLine, Encoding.UTF8); }
            }
            catch (Exception ex)
            {
                Log("WARN: could not write history.jsonl: " + ex.Message);
            }
            SafeBeginInvoke(delegate
            {
                history.Insert(0, rec);
                lvHistory.Items.Insert(0, HistoryItem(rec));
                UpdateHistorySummary();
            });
        }

        void UpdateHistorySummary()
        {
            if (history.Count == 0) { lblHistorySummary.Text = "no runs recorded yet"; return; }
            int matched = history.Count(r => r.Result == "matched");
            long attempts = history.Sum(r => (long)r.Attempts);
            long ms = history.Sum(r => (long)r.DurationMs);
            lblHistorySummary.Text = history.Count + " run(s), " + matched + " matched, " + attempts +
                " attempts total" + (attempts > 0 ? ", avg " + (ms / attempts) + " ms/attempt" : "");
        }

        void ClearHistory()
        {
            if (MessageBox.Show("Delete all recorded runs from history.jsonl?", "AutoCraft",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                lock (historyLock) { if (File.Exists(HistoryPath)) File.Delete(HistoryPath); }
                history.Clear();
                lvHistory.Items.Clear();
                UpdateHistorySummary();
                Log("Run history cleared.");
            }
            catch (Exception ex)
            {
                Log("WARN: could not clear history.jsonl: " + ex.Message);
            }
        }

        // ---------- test parse ----------

        void TestParseClipboard()
        {
            string text = ClipboardUtil.GetText();
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                Log("Test parse: clipboard is empty. Hover an item in game, press your copy hotkey, then click this again.");
                return;
            }
            List<AffixBlock> blocks = CraftParser.Parse(text);
            Log("Test parse: " + blocks.Count + " affix block(s) found.");
            foreach (AffixBlock b in blocks)
            {
                Log("  " + b + "   [normalized: " + string.Join(" / ", b.Norm.ToArray()) + "]");
            }
            var rules = model.Where(r => r.Selected)
                .Select(r => new MatchRule
                {
                    Affix = r.Affix,
                    NormMod = r.NormMod,
                    MaxTier = r.MaxTier,
                    Display = r.Affix + " \"" + r.Mod + "\"" + (r.MaxTier > 0 ? " (≤ T" + r.MaxTier + ")" : "")
                }).ToList();
            if (rules.Count > 0)
            {
                MatchRule hit;
                AffixBlock hb = CraftParser.FindMatch(blocks, rules, out hit);
                Log(hb != null
                    ? "  → WOULD MATCH: " + hit.Display
                    : "  → no armed mod matches this item.");
            }
            else
            {
                Log("  (no mods armed — check some in the list to test matching)");
            }
        }

        // ---------- status / logging ----------

        void SafeBeginInvoke(Action a)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(delegate { try { a(); } catch { } }));
            }
            catch { }
        }

        void SetStatus(string text, Color color)
        {
            SafeBeginInvoke(delegate { SetStatusDirect(text, color); });
        }

        void SetStatusDirect(string text, Color color)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = color;
        }

        void SetAttempts(string text)
        {
            SafeBeginInvoke(delegate { lblAttempts.Text = text; });
        }

        void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg;
            try
            {
                lock (logLock) { File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8); }
            }
            catch { }
            if (IsHandleCreated)
            {
                try
                {
                    txtLog.BeginInvoke((Action)(delegate
                    {
                        if (txtLog.TextLength > 400000) txtLog.Clear();
                        txtLog.AppendText(line + Environment.NewLine);
                    }));
                }
                catch { }
            }
            else if (txtLog != null && !txtLog.IsDisposed && !txtLog.InvokeRequired)
            {
                // constructor-time logging on the UI thread only; a worker logging after
                // handle destruction must not touch the disposed control
                try
                {
                    if (txtLog.TextLength > 400000) txtLog.Clear();
                    txtLog.AppendText(line + Environment.NewLine);
                }
                catch { }
            }
        }
    }

    public static class Program
    {
        public static bool GearOnly; // the gear window, opened from the hub

        // No argument = the hub. /gear = the gear crafter, /old = the old windows for everything,
        // /shots <folder> = saves a picture of every page of the hub (used by the Windows check on GitHub).
        [STAThread]
        public static int Main(string[] args)
        {
            // a Thai or Arabic Windows counts other years. The app writes down dates, so it needs the same ones everywhere
            var words = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.CurrentCulture.Clone();
            if (!(words.DateTimeFormat.Calendar is System.Globalization.GregorianCalendar)) try { words.DateTimeFormat.Calendar = new System.Globalization.GregorianCalendar(); System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture = words; } catch (ArgumentException) { }
            // Per-monitor-v2 DPI awareness: on mixed-DPI multi-monitor setups, plain
            // system-DPI awareness makes GetCursorPos return virtualized coordinates that
            // don't match SendInput's physical coordinate space — clicks would land at the
            // wrong pixel. -4 = PER_MONITOR_AWARE_V2, -3 = PER_MONITOR_AWARE; fall back to
            // SetProcessDPIAware on very old Windows 10 builds.
            bool dpiOk = false;
            try { dpiOk = Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            if (!dpiOk) { try { dpiOk = Native.SetProcessDpiAwarenessContext(new IntPtr(-3)); } catch { } }
            if (!dpiOk) { try { Native.SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (mode == "/shots") return HubShots.Run(args.Length > 1 ? args[1] : "shots");
            if (mode == "/times" && args.Length > 1) return HubTimes.Run(args[1]);
            if (mode == "/updated" && args.Length > 1) // started by the version before, see HubUpdate.cs
            {
                try { System.Diagnostics.Process.GetProcessById(int.Parse(args[1])).WaitForExit(15000); } catch { } // already closed
            }
            Updater.CleanUp(AppDomain.CurrentDomain.BaseDirectory);
            GearOnly = mode == "/gear";
            if (GearOnly || mode == "/old") Application.Run(new MainForm());
            else HubStart.Run();
            return 0;
        }
    }
}
