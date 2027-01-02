// Sharing the tablet prices with a friend: one click copies them as text, the friend's app shows what is in it before anything is added.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        const string ShareIcon = "M12,15 V4 M8,8 L12,4 L16,8 M5,13 V19 H19 V13";
        TabletBook gift;   // the one that was opened, null = none
        int bookTo = -1;  // the list it goes into, -1 = a new one

        void ShareBook(TabletList l)
        {
            CommitName(); Save();
            List<TabletPrice> all = tab.PricesOf(l, tabMods); // the shared ones are part of it
            TabletBook b = TabletBook.Of(l, app.League, all);
            if (b.Empty) { Toast("There is nothing to share yet. Mark modifiers or type prices first.", null, null); return; }
            try { Clipboard.SetText(b.Message()); }
            catch (Exception) { Toast("The clipboard is busy, please try again.", "Try again", () => ShareBook(l)); return; }
            int old = all.Count(p => p.Price > 0) - b.Prices.Count;
            Toast("Copied. Paste it to your friend: " + Many(b.Marks.Count, "mark") + " and " + Many(b.Prices.Count, "combination") + " for " + l.Type + ", nothing else." + (old > 0 ? " " + Many(old, "price") + " from another league " + (old == 1 ? "is" : "are") + " not in it." : ""), null, null);
        }

        void OpenGift()
        {
            string text = null;
            // another program can hold the clipboard for a moment
            for (int i = 0; i < 5; i++) try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; break; } catch (Exception) { System.Threading.Thread.Sleep(40); }
            if (string.IsNullOrEmpty(text)) try { text = ClipboardUtil.GetText(); } catch (Exception) { }
            TabletBook b = TabletBook.Read(text, tabMods);
            if (b != null) { OpenGift(b); return; }
            gift = null;
            // what was copied for something else is not shown
            giftText = text != null && text.Contains("ACP") && text.Length < 20000 ? text : "";
            Go("craft", "book");
        }

        string giftText = ""; // the text in the box

        // A box for the text, and what is wrong with it.
        FrameworkElement GiftBox()
        {
            TextBlock say = Ui.Text("", 15, Ui.Amber);
            TextBox box = null;
            Action read = () =>
            {
                string why;
                TabletBook b = TabletBook.Read(giftText, tabMods, out why);
                if (b != null) { OpenGift(b); return; }
                say.Text = why; say.Foreground = giftText.Trim().Length == 0 ? Ui.Dim : Ui.Amber;
            };
            box = Ui.Input(giftText, s => { giftText = s; if (box != null) read(); }, 14);
            box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.MaxLength = 0; box.Height = 200; box.MaxHeight = 200; box.VerticalContentAlignment = VerticalAlignment.Top; box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            AutomationProperties.SetName(box, "The text from your friend");
            box.Loaded += delegate { box.Focus(); };
            read();
            var p = Ui.Col(Ui.Text("Paste the text from your friend", 26, null, true), Ui.Text("Copy the whole message, click into the box and press Ctrl+V. You see everything before it is added.", 16, Ui.Dim).At(0, 4, 0, 18), box, say.At(2, 10, 0, 0));
            p.MaxWidth = 760; p.HorizontalAlignment = HorizontalAlignment.Left;
            return Ui.Box(p, 28).At(28, 4, 24, 24).Top();
        }

        void OpenGift(TabletBook b) { gift = b; bookTo = -1; Go("craft", "book"); }

        static string Day(string date)
        {
            DateTime d;
            return DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("d MMM", CultureInfo.InvariantCulture) : "?";
        }

        FrameworkElement GiftPage()
        {
            TabletBook b = gift;
            TabletList mine = bookTo >= 0 && bookTo < tab.Lists.Count ? tab.Lists[bookTo] : null;
            var rows = Ui.Col();
            Func<TabletPrice, double> chaos = p => tab.InChaos(p);
            foreach (TabletPrice p in b.Prices.OrderByDescending(chaos))
            {
                TabletPrice own = mine == null ? null : TabletBook.Mine(mine, p);
                var price = Right(Ui.Text(SayPrice(p), 15, own == null ? Ui.Ink : Ui.Quiet, true));
                FrameworkElement chips = Chips(p.Mods);
                chips.Opacity = own == null ? 1 : 0.55;
                rows.Children.Add(new Border { BorderBrush = Ui.Raised, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4, 0, 4), Child = Ui.Columns(new double[] { 0, 170, 110 }, p.Magic ? Ui.Row(Rarity(true).At(0, 0, 8), chips) : chips, own == null ? new Border() : (UIElement)Right(Ui.Text("yours stays: " + SayPrice(own), 13, Ui.Amber)), price) });
            }
            if (b.Prices.Count == 0) rows.Children.Add(Ui.Text("No combinations, only marks and base prices.", 16, Ui.Dim).At(0, 6));
            string days = b.From == b.To ? "from " + Day(b.To) : "from " + Day(b.From) + " to " + Day(b.To);
            var head = Ui.Col(Ui.Text(Many(b.Prices.Count, "combination") + " for " + b.Type + " tablets", 24, null, true), Ui.Text((b.League.Length > 0 ? b.League + ", " : "") + "prices " + days, 15, Ui.Dim).At(0, 3, 0, 0));
            if (b.League != app.League) head.Children.Add(Ui.Text("These prices are from another league than yours" + (app.League.Length > 0 ? " (" + app.League + ")" : "") + ", so they may be wrong.", 14, Ui.Amber).At(0, 6, 0, 0));
            if (b.Skipped > 0) head.Children.Add(Ui.Text(Many(b.Skipped, "price") + " left out: your app does not know the modifiers. Update both apps to the same version.", 14, Ui.Amber).At(0, 6, 0, 0));
            var left = new DockPanel();
            var top = head.At(0, 0, 0, 12);
            DockPanel.SetDock(top, Dock.Top);
            left.Children.Add(top); left.Children.Add(Keep("bookrows", rows.At(0, 0, 8)));

            var side = Ui.Col(Ui.Text("Where to", 18, null, true).At(0, 0, 0, 8));
            Action<int, string, string> way = (to, name, hint) =>
            {
                bool on = bookTo == to;
                Button x = Ui.Raw(Ui.Row(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = on ? Ui.Ember : Ui.None, BorderBrush = on ? Ui.Ember : Ui.Quiet, BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center }.At(0, 0, 12), Ui.Col(Cut(Ui.Text(name, 16, null, on)), Ui.Hint(hint)).At(0, 7, 0, 7)), () => { bookTo = to; Render(); }, on ? Ui.Picked : Ui.Raised, Ui.Hover, Ui.Picked, 11, 52, 14);
                x.HorizontalAlignment = HorizontalAlignment.Stretch; x.HorizontalContentAlignment = HorizontalAlignment.Left;
                AutomationProperties.SetName(x, name);
                side.Children.Add(x.At(0, 0, 0, 8));
            };
            way(-1, "A new list", "Your lists stay as they are.");
            for (int i = 0; i < tab.Lists.Count; i++) if (tab.Lists[i].Type == b.Type) way(i, "Into " + tab.Lists[i].Name, "Your own prices stay.");
            side.Children.Add(ThinLine().At(0, 8, 0, 8));
            Action<string, TabletPrice> floor = (name, p) => { if (p.Price > 0) side.Children.Add(Ui.Split(Ui.Text(name, 14, Ui.Dim), Ui.Text(SayPrice(p), 14)).At(0, 2, 0, 2)); };
            floor("Normal tablet", b.Normal); floor("Magic tablet", b.Magic); floor("Rare tablet", b.Nothing);
            if (b.Alone.Count > 0) side.Children.Add(Ui.Split(Ui.Text("Single modifiers", 14, Ui.Dim), Ui.Text(Many(b.Alone.Count, "price"), 14)).At(0, 2, 0, 2));
            if (b.Marks.Count > 0)
            {
                side.Children.Add(Ui.Text(Many(b.Marks.Count, "mark"), 14, Ui.Dim).At(0, 8, 0, 4));
                foreach (TabletMark m in b.Marks.OrderByDescending(m => m.Level))
                {
                    TextBlock t = Cut(Ui.Text(tabMods.Get(m.Mod).Short, 14, LevelInk(m.Level)));
                    t.ToolTip = m.Mod + "\n" + LevelName(m.Level);
                    side.Children.Add(Ui.Row(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = LevelInk(m.Level), VerticalAlignment = VerticalAlignment.Center }.At(0, 1, 8), t).At(0, 1));
                }
            }
            Button add = Ui.Primary(mine == null ? "Add as a new list" : "Add what I don't have", () =>
            {
                string before = ser.Serialize(tab.Lists); int was = tab.ListAt;
                TabletList to = mine;
                if (to == null)
                {
                    string name = b.Type + " from a friend"; int same = tab.Lists.Count(l => l.Name.StartsWith(name));
                    to = new TabletList { Type = b.Type, Name = name + (same > 0 ? " " + (same + 1) : "") };
                    tab.Lists.Add(to);
                }
                b.Into(to);
                gift = null; tab.ListAt = tab.Lists.IndexOf(to); last = null; mix = null;
                Save(); Go("craft", "prices");
                Toast("Added to " + to.Name + ".", "Undo", () => { tab.Lists = ser.Deserialize<List<TabletList>>(before); tab.ListAt = was; Save(); Go("craft", "lists"); });
            });
            add.HorizontalAlignment = HorizontalAlignment.Stretch;
            var right = new DockPanel();
            var foot = add.At(0, 12, 0, 0);
            DockPanel.SetDock(foot, Dock.Bottom);
            right.Children.Add(foot); right.Children.Add(Keep("bookside", side.At(0, 0, 6)));
            return Ui.Columns(new double[] { 0, 16, 340 }, Ui.Box(left, 22), null, Ui.Box(right, 22)).At(28, 4, 24, 24);
        }
    }
}
