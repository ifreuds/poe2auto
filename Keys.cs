// The keys of the app: which key does what, and which keys can be chosen. No UI here, see Settings > Keys and speed in Hub.cs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCraft
{
    // One key with Ctrl, Alt or Shift, written as "F8" or "Ctrl+Shift+D".
    public class HotKey
    {
        public readonly int Vk;
        public readonly bool Ctrl, Alt, Shift;

        public HotKey(int vk, bool ctrl, bool alt, bool shift) { Vk = vk; Ctrl = ctrl; Alt = alt; Shift = shift; }

        static readonly Dictionary<int, string> Names = AllNames();
        static Dictionary<int, string> AllNames()
        {
            var n = new Dictionary<int, string>
            {
                { 0x2D, "Insert" }, { 0x24, "Home" }, { 0x23, "End" }, { 0x21, "Page Up" }, { 0x22, "Page Down" }, { 0x13, "Pause" }, { 0x91, "Scroll Lock" }, { 4, "Middle mouse" }, { 5, "Mouse 4" }, { 6, "Mouse 5" }
            };
            for (int i = 1; i <= 24; i++) n[0x6F + i] = "F" + i;
            for (int i = 0; i <= 9; i++) { n[0x30 + i] = i.ToString(); n[0x60 + i] = "Num " + i; }
            for (char c = 'A'; c <= 'Z'; c++) n[c] = c.ToString();
            return n;
        }

        // Letters and numbers are needed for typing, so alone they are no hotkey.
        bool ForTyping { get { return Vk >= 0x30 && Vk <= 0x5A || Vk >= 0x60 && Vk <= 0x69; } }

        public static HotKey Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string[] p = s.Split('+');
            string name = p[p.Length - 1];
            KeyValuePair<int, string> found = Names.FirstOrDefault(n => n.Value == name);
            if (found.Value == null || p.Take(p.Length - 1).Any(m => m != "Ctrl" && m != "Alt" && m != "Shift")) return null;
            return new HotKey(found.Key, p.Contains("Ctrl"), p.Contains("Alt"), p.Contains("Shift"));
        }

        public override string ToString()
        {
            string name;
            if (!Names.TryGetValue(Vk, out name)) name = "?";
            return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + name;
        }

        public bool Same(HotKey o) { return ToString() == o.ToString(); }

        // For RegisterHotKey.
        public uint Mods { get { return (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0); } }

        // Why this key can't be used, or null.
        public string Problem()
        {
            if (!Names.ContainsKey(Vk)) return "This key can't be used. Try F1 to F11, or Ctrl with a letter.";
            if (ForTyping && !Ctrl && !Alt) return "You need " + this + " for typing. Hold Ctrl or Alt with it.";
            if (Vk == 0x7B) return "Windows keeps F12 for itself.";
            if (Vk == 'C') return this + " is needed to copy items.";
            if (Vk == 0x73 && Alt) return "Alt+F4 closes windows.";
            if (Ctrl && !Alt && !Shift && "AVXYZ".IndexOf((char)Vk) >= 0) return this + " is needed for typing in other programs.";
            return null;
        }

        // Pressed right now. More keys may be down too: during a run the app itself holds Shift or Ctrl.
        public bool Down()
        {
            return Held(Vk) && (!Ctrl || Held(Inp.VK_CONTROL)) && (!Alt || Held(Inp.VK_MENU)) && (!Shift || Held(Inp.VK_SHIFT));
        }

        // A mouse button that is kept from the game looks free to Windows.
        public static bool Held(int vk) { return MouseKeys.Held(vk) || (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        public bool Mouse { get { return Vk >= 4 && Vk <= 6; } }
    }

    // What the keys do.
    public class KeyAction
    {
        public string Id, Default, Name;

        public static readonly KeyAction[] All =
        {
            new KeyAction { Id = "price", Default = "F10", Name = "Check the price of an item" },
            new KeyAction { Id = "start", Default = "F8", Name = "Start" },
            new KeyAction { Id = "stop", Default = "F9", Name = "Stop at once" },
            new KeyAction { Id = "item", Default = "F7", Name = "Save to the crafting log" },
            new KeyAction { Id = "save", Default = "F6", Name = "Save a position" },
            new KeyAction { Id = "wheel", Default = "F4", Name = "Open the quick wheel" }
        };

        public static HotKey KeyOf(IDictionary<string, string> chosen, string id)
        {
            string s;
            HotKey k = chosen != null && chosen.TryGetValue(id, out s) ? HotKey.Parse(s) : null;
            return k != null && k.Problem() == null ? k : HotKey.Parse(All.First(a => a.Id == id).Default);
        }

        // Why a shortcut of the player can't have this key, or null.
        public static string Taken(IDictionary<string, string> chosen, HotKey key)
        {
            KeyAction a = All.FirstOrDefault(x => KeyOf(chosen, x.Id).Same(key));
            if (a != null) return key + " is the key for: " + a.Name + ".";
            HotKey stop = KeyOf(chosen, "stop");
            return key.Vk == stop.Vk ? key + " is too close to " + stop + ", which stops a run." : null;
        }

        // A new action must not take a key that the player gave to another one.
        public static void MakeRoom(IDictionary<string, string> chosen, string id)
        {
            if (chosen.ContainsKey(id)) return;
            var used = new HashSet<string>(All.Where(a => a.Id != id).Select(a => KeyOf(chosen, a.Id).ToString()));
            string own = All.First(a => a.Id == id).Default;
            if (used.Contains(own)) chosen[id] = new[] { "F3", "F2", "F5", "F11", "Ctrl+Q", "Ctrl+W", "Ctrl+E" }.First(k => !used.Contains(k));
        }

        // Gives an action a key. An action that had this key gets the old one in return, so no key ever does two things.
        // Says what is wrong and changes nothing, or returns null.
        public static string Choose(IDictionary<string, string> chosen, string id, HotKey key, out KeyAction swapped)
        {
            swapped = null;
            string problem = key.Problem();
            if (problem != null) return problem;
            HotKey old = KeyOf(chosen, id);
            Dictionary<string, HotKey> next = All.ToDictionary(a => a.Id, a => KeyOf(chosen, a.Id));
            KeyAction other = All.FirstOrDefault(a => a.Id != id && next[a.Id].Same(key));
            next[id] = key;
            if (other != null) next[other.Id] = old;
            // The stop key also counts while other keys are held, so Ctrl+F9 can't do something else than F9.
            HotKey stop = next["stop"];
            KeyAction close = All.FirstOrDefault(a => a.Id != "stop" && next[a.Id].Vk == stop.Vk);
            if (close != null) return next[id == "stop" ? "stop" : close.Id] + " is too close to " + next[id == "stop" ? close.Id : "stop"] + (id == "stop" ? "." : ", which stops a run.");
            chosen.Clear();
            foreach (KeyAction a in All) if (next[a.Id].ToString() != a.Default) chosen[a.Id] = next[a.Id].ToString();
            swapped = other;
            return null;
        }
    }
}
