// Settings > Keys and speed: a key for every action. The keys themselves are in Keys.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AutoCraft
{
    public partial class Hub
    {
        string keyAsk; // the action that waits for its new key, or "own" for the shortcut keyFor
        WheelItem keyFor;
        string K(string id) { return KeyAction.KeyOf(app.Keys, id).ToString(); }

        FrameworkElement KeyRows()
        {
            Func<KeyAction, FrameworkElement> row = a =>
            {
                Button b = keyAsk == a.Id ? Ui.Primary("Press a key", () => AskKey(a.Id)) : Ui.Second(K(a.Id), () => AskKey(a.Id));
                b.MinWidth = 130;
                b.ToolTip = "Change the key for: " + a.Name;
                FrameworkElement line = Ui.Split(Ui.Text(a.Name), b);
                line.Margin = new Thickness(0, 0, 40, 8);
                return line;
            };
            int half = (KeyAction.All.Length + 1) / 2;
            var left = Ui.Col(KeyAction.All.Take(half).Select(a => (UIElement)row(a)).ToArray());
            var right = Ui.Col(KeyAction.All.Skip(half).Select(a => (UIElement)row(a)).ToArray());
            Button reset = app.Keys.Count == 0 ? null : Ui.Second("Use the pre-set keys", () => { EndKeyAsk(null); app.Keys = new Dictionary<string, string>(); foreach (WheelItem x in Wheel_()) if (x.Own() != null && KeyAction.Taken(app.Keys, x.Own()) != null) x.Key = ""; Hotkeys(true); Changed(); });
            if (reset != null) right.Children.Add(reset);
            return Ui.Col(Ui.Hint(keyAsk != null ? "Press the new key or mouse button now, alone or with Ctrl, Alt or Shift. Esc cancels." : "Click a key to change it.").At(0, 0, 0, 10), Ui.Columns(new double[] { 0, 0 }, left, right), Ui.Row(Link("A key for one shortcut, like /hideout", () => Go("wheel"))).At(-12)).At(0, 0, 0, 18);
        }

        // The keys must reach this window while it waits, so they do nothing else until then.
        void AskKey(string id, WheelItem x = null)
        {
            if (running || demo) return;
            keyAsk = keyAsk == id && keyFor == x ? null : id;
            keyFor = x;
            Hotkeys(keyAsk == null);
            Render();
            Focus();
        }

        // The keys work again once the new one is let go, or else it would act at once.
        void EndKeyAsk(HotKey pressed)
        {
            keyAsk = null; keyFor = null;
            if (pressed != null && pressed.Down()) After(50, () => { if (keyAsk == null) EndKeyAsk(pressed); });
            else Hotkeys(true);
        }

        void KeyPressed(object sender, KeyEventArgs e)
        {
            if (keyAsk == null) return;
            e.Handled = true;
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key; // F10 and everything with Alt
            if (key == System.Windows.Input.Key.Escape) { EndKeyAsk(null); Render(); return; }
            int vk = KeyInterop.VirtualKeyFromKey(key);
            if (vk == 0 || vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C) return; // Shift, Ctrl, Alt or Windows alone
            TakeKey(vk);
        }

        // The left and the right button are needed for clicking.
        void MousePressed(object sender, MouseButtonEventArgs e)
        {
            int vk = e.ChangedButton == MouseButton.Middle ? 4 : e.ChangedButton == MouseButton.XButton1 ? 5 : e.ChangedButton == MouseButton.XButton2 ? 6 : 0;
            if (keyAsk == null || vk == 0) return;
            e.Handled = true;
            TakeKey(vk);
        }

        void TakeKey(int vk)
        {
            ModifierKeys m = Keyboard.Modifiers;
            var k = new HotKey(vk, (m & ModifierKeys.Control) != 0, (m & ModifierKeys.Alt) != 0, (m & ModifierKeys.Shift) != 0);
            string id = keyAsk;
            WheelItem mine = keyFor, other = Wheel_().FirstOrDefault(x => x != keyFor && x.Own() != null && (x.Own().Same(k) || id == "stop" && x.Own().Vk == k.Vk));
            if (other != null) { Toast(other.Own() + " is the key for: " + other.Name + ".", null, null); return; }
            if (id == "own")
            {
                string no = k.Problem() ?? KeyAction.Taken(app.Keys, k) ?? (mine.Key == k.ToString() || Free(k) ? null : "Another program already uses " + k + ". Press another key.");
                if (no != null) { Toast(no, null, null); return; }
                mine.Key = k.ToString();
                EndKeyAsk(k);
                Changed();
                return;
            }
            bool same = k.Same(KeyAction.KeyOf(app.Keys, id));
            if (!same && k.Problem() == null && !Free(k)) { Toast("Another program already uses " + k + ". Press another key.", null, null); return; }
            var before = new Dictionary<string, string>(app.Keys);
            KeyAction swapped = null;
            string problem = same ? null : KeyAction.Choose(app.Keys, id, k, out swapped);
            if (problem != null) { Toast(problem, null, null); return; }
            EndKeyAsk(k);
            Changed();
            if (swapped != null) Toast(k + " was the key for: " + swapped.Name + ". That is " + K(swapped.Id) + " now.", "Undo", () => { app.Keys = before; Hotkeys(true); Changed(); });
        }
    }
}
