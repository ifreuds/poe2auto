// The quick wheel and its shortcuts, without windows: what is in it, which name the mouse points at, how a text gets into the game, and mouse buttons as keys.
// The wheel over the game and its page are in HubWheel.cs. TestSearch.cs checks the parts without Windows calls.
//
// One choice does one thing: it fills in one search, or it sends one line to the chat. It never does anything by itself.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace AutoCraft
{
    // One name in the wheel, saved in settings.json.
    public class WheelItem
    {
        public const string Search = "search", Text = "text", Chat = "chat";

        public string Name { get; set; }
        public string Icon { get; set; }  // "line:star", "base:Gold Ring", or the name of a game picture
        public string Kind { get; set; }  // a saved search, a search text of its own, or a line for the chat
        public string Line { get; set; }  // the text, not for a saved search
        public string Id { get; set; }    // StashSearch.Id, only for a saved search

        public string Key { get; set; }   // a key of its own that does this at once, or ""
        public bool KeyOnly { get; set; } // not in the wheel

        public WheelItem() { Name = ""; Icon = ""; Kind = Chat; Line = ""; Id = ""; Key = ""; }

        public HotKey Own() { HotKey k = HotKey.Parse(Key); return k != null && k.Problem() == null ? k : null; }

        // One line. A chat line without / or @ would be read by everybody, so it becomes a command.
        public static string Clean(string kind, string s)
        {
            s = new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return kind == Chat && s.Length > 0 && s[0] != '/' && s[0] != '@' ? "/" + s : s;
        }
    }

    public static class WheelShape
    {
        // The name in the direction of the mouse, clockwise from the top. -1 = still in the middle.
        // There is no outer edge, so a fast and long move works too.
        public static int At(double x, double y, int count, double middle)
        {
            if (count < 1 || Math.Sqrt(x * x + y * y) < middle) return -1;
            double turn = Math.Atan2(x, -y) / (2 * Math.PI); // 0 = up, 0.25 = right
            return (int)Math.Floor((turn + 1 + 0.5 / count) % 1 * count) % count;
        }

        // It gets larger with more names, and then the names get less room.
        public static double Outer(int count) { return count <= 8 ? 250 : Math.Min(350, 250 + (count - 8) * 10); }
        public const double Inner = 104;
    }

    // Types into the game. The text is on the clipboard already.
    public static class GameText
    {
        const ushort Enter = 0x0D, F = 0x46, V = 0x56;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);

        public static string TitleOf(IntPtr w) { var s = new StringBuilder(200); GetWindowText(w, s, 200); return s.ToString().Trim(); }
        public static bool IsGame(IntPtr w) { string t = TitleOf(w); return t == "Path of Exile 2" || t == "Path of Exile"; }

        // Says what went wrong, or null. Keys only ever go to the game window that was in front.
        public static string Send(IntPtr game, bool chat, Func<bool> held)
        {
            // the player still holds the keys that opened the wheel, and Ctrl or Shift would change ours
            for (int i = 0; i < 150 && (held() || HotKey.Held(Inp.VK_CONTROL) || HotKey.Held(Inp.VK_SHIFT) || HotKey.Held(Inp.VK_MENU)); i++) Thread.Sleep(10);
            if (Native.GetForegroundWindow() != game) return "The game is not in front";
            var none = new ushort[0];
            var ctrl = new[] { Inp.VK_CONTROL };
            Thread.Sleep(20);
            if (chat) Inp.SendCombo(none, Enter); else Inp.SendCombo(ctrl, F);
            Thread.Sleep(50); // the box needs a moment to open
            if (Native.GetForegroundWindow() != game) return "The game is not in front";
            Inp.SendCombo(ctrl, V);
            Thread.Sleep(40);
            Inp.SendCombo(none, Enter);
            return null;
        }
    }

    // Mouse buttons as keys. Windows has no hotkeys for them, so this listens to the mouse on its own thread and only while such a key is set.
    // A chosen button does not reach the game. Everywhere else it works as always.
    public static class MouseKeys
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public POINT At; public uint Data, Flags, Time; public IntPtr Extra; }
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, Proc p, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static readonly bool[] down = new bool[7];          // held and kept from the game, by key number
        static volatile KeyValuePair<int, HotKey>[] keys = new KeyValuePair<int, HotKey>[0];
        static volatile Action<int> pressed;
        internal static Func<bool> InGame = () => GameText.IsGame(Native.GetForegroundWindow());
        static readonly Proc proc = Seen;                   // kept here, or else it is cleaned up while Windows still uses it
        static Dispatcher loop;

        public static bool Held(int vk) { return vk > 0 && vk < down.Length && Volatile.Read(ref down[vk]); }

        // An empty list stops listening.
        public static void Set(IEnumerable<KeyValuePair<int, HotKey>> list, Action<int> act)
        {
            keys = list.ToArray();
            pressed = act;
            if (keys.Length > 0 && loop == null)
            {
                var ready = new ManualResetEvent(false);
                var t = new Thread(() =>
                {
                    loop = Dispatcher.CurrentDispatcher;
                    IntPtr h = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0);
                    ready.Set();
                    Dispatcher.Run();
                    if (h != IntPtr.Zero) UnhookWindowsHookEx(h);
                }) { IsBackground = true, Name = "Mouse buttons", Priority = ThreadPriority.AboveNormal };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                ready.WaitOne(3000);
            }
            else if (keys.Length == 0 && loop != null)
            {
                loop.BeginInvokeShutdown(DispatcherPriority.Send);
                loop = null;
                Array.Clear(down, 0, down.Length);
            }
        }

        static IntPtr Seen(int code, IntPtr w, IntPtr l)
        {
            int m = w.ToInt32();
            if (code == 0 && (m == 0x207 || m == 0x208 || m == 0x20B || m == 0x20C)) // middle down, up, side button down, up
            {
                int vk = m < 0x20B ? 4 : 4 + (int)(((Info)Marshal.PtrToStructure(l, typeof(Info))).Data >> 16);
                if (vk < down.Length)
                {
                    if (m == 0x208 || m == 0x20C) { if (down[vk]) { Volatile.Write(ref down[vk], false); return new IntPtr(1); } }
                    else
                        foreach (KeyValuePair<int, HotKey> k in keys)
                            if (k.Value.Vk == vk && k.Value.Ctrl == HotKey.Held(Inp.VK_CONTROL) && k.Value.Alt == HotKey.Held(Inp.VK_MENU) && k.Value.Shift == HotKey.Held(Inp.VK_SHIFT) && InGame())
                            {
                                Volatile.Write(ref down[vk], true);
                                Action<int> act = pressed;
                                if (act != null) act(k.Key);
                                return new IntPtr(1);
                            }
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
    }
}
