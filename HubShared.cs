// Combinations of modifiers that every tablet can have: typed in once, used by all tablet lists.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        bool mixAll; // the combination that is being put together is for every tablet type

        void StartShared() { CommitName(); mix = new TabletPrice { ByHand = true, Coin = tab.PriceIn }; mixFrom = null; Save(); Go("craft", "shared"); }

        // On the page with all lists.
        FrameworkElement SharedBar()
        {
            List<TabletPrice> l = tab.Shared.Where(p => p.Price > 0).ToList();
            int more = tab.ToShare(tabMods, p => !IsOld(p)).Count;
            string say = l.Count == 0 ? "Some combinations sell well on any tablet. Add them once, and every list looks for them." : Many(l.Count, "combination") + ", best " + SayPrice(l.OrderByDescending(p => tab.InChaos(p)).First()) + ". Every list looks for them.";
            var words = Ui.Col(Ui.Text("Shared combinations", 18, null, true), Ui.Text(say, 15, Ui.Dim).At(0, 2, 0, 0), more > 0 ? Ui.Text(Many(more, "more") + " of your prices could work on every tablet.".Replace("mores", "more"), 14, GoodInk).At(0, 4, 0, 0) : null);
            Button open = Ui.Second(l.Count == 0 && more == 0 ? "Add one" : "Open", () => { if (l.Count == 0 && more == 0) StartShared(); else Go("craft", "shared"); });
            open.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(open, "Open shared combinations");
            return Ui.Box(Ui.Split(words, open), 20).At(0, 0, 0, 22);
        }

        FrameworkElement SharedPage()
        {
            if (mix != null)
            {
                var all = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
                Action fill = null;
                fill = () => { if (mix == null) Render(); else all.Content = MixPage(fill); };
                fill();
                return Ui.Box(all, 22).At(28, 4, 24, 24);
            }
            var rows = Ui.Col();
            foreach (TabletPrice x in tab.Shared.OrderByDescending(p => tab.InChaos(p)).ToList())
            {
                TabletPrice p = x;
                List<TabletList> own = tab.Lists.Where(l => l.Prices.Any(o => o.Price > 0 && o.Magic == p.Magic && o.Key() == p.Key())).ToList();
                Button look = SearchAll(p), bin = Ui.Icon(Ui.Bin, "Delete " + Brief(p.Mods), () => { tab.Shared.Remove(p); Changed(); Toast("Deleted. No list looks for it any more.", "Undo", () => { tab.Shared.Add(p); Changed(); }); });
                look.VerticalAlignment = VerticalAlignment.Center; bin.VerticalAlignment = VerticalAlignment.Center;
                string say = (p.Price <= 0 ? "Type a price, without one it does not count. " : Seen(p, true) + ". ")
                    + string.Join(" ", own.Select(l => l.Name + " has its own price: " + SayPrice(l.Prices.First(o => o.Price > 0 && o.Magic == p.Magic && o.Key() == p.Key())) + ".").ToArray());
                var words = Ui.Col(Chips(p.Mods), TypeRow(p), say.Length > 0 ? Ui.Text(say, 13, p.Price <= 0 || IsOld(p) ? Ui.Amber : Ui.Dim).At(0, 3, 0, 0) : null, IsOld(p) ? AtLeft(StillRight(Brief(p.Mods), new[] { p })).At(-6, 0, 0, 0) : null);
                words.VerticalAlignment = VerticalAlignment.Center;
                rows.Children.Add(new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 7, 8, 7), Margin = new Thickness(0, 0, 0, 7), Child = Ui.Columns(new double[] { 0, 142, 126, 42 }, words, look, PriceField(new Border(), Brief(p.Mods), p, Save, Save), bin) });
            }
            if (tab.Shared.Count == 0) rows.Children.Add(Ui.Text("None yet. Add one, or take one from your prices on the right.", 16, Ui.Dim).At(0, 10));
            var head = Ui.Split(Ui.Col(Ui.Text("They count on every tablet type", 20, null, true), Ui.Hint("Use the lowest price of any type. A price you type in a list wins on that list.")), Ui.Second("Add a combination", StartShared)).At(0, 0, 0, 14);
            var left = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            left.Children.Add(head); left.Children.Add(Keep("shared", rows.At(0, 0, 6)));

            var side = Ui.Col(Ui.Text("From your prices", 18, null, true), Ui.Hint("These sell above a normal tablet on one type, and every type can have them. Check the price on the others first.").At(0, 4, 0, 10));
            List<KeyValuePair<TabletPrice, TabletList>> can = tab.ToShare(tabMods, p => !IsOld(p));
            foreach (KeyValuePair<TabletPrice, TabletList> x in can.Take(12))
            {
                TabletPrice p = x.Key; TabletList l = x.Value;
                Button add = Ui.Raw(Ui.Text("Add", 14, null, true), () => ShareOne(p, l), Ui.Hover, Ui.Picked, Ui.Picked, 9, 34, 14);
                AutomationProperties.SetName(add, "Use on every tablet, " + Brief(p.Mods));
                side.Children.Add(new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 10, 10), Margin = new Thickness(0, 0, 0, 8), Child = Ui.Col(Chips(p.Mods), Ui.Text(SayPrice(p) + " in " + l.Name + ", " + Seen(p), 14, GoodInk).At(0, 3, 0, 0), TypeRow(p), Ui.Row(SearchAll(p), add.At(8)).At(0, 4, 0, 0)) });
            }
            if (can.Count == 0) side.Children.Add(Ui.Text("Nothing right now. When a combination with only general modifiers sells well, it shows up here.", 15, Ui.Dim).At(0, 4));
            return Ui.Columns(new double[] { 0, 16, 360 }, Ui.Box(left, 22), null, Ui.Box(Keep("sharedside", side.At(0, 0, 6)), 22)).At(28, 4, 24, 24);
        }

        Button SearchAll(TabletPrice p)
        {
            Button b = Ui.Raw(Ui.Text("Search all types", 14), () => CheckPrice(p.Mods.ToList(), p.Magic ? "magic" : "rare", ""), Ui.Hover, Ui.Picked, Ui.Picked, 9, 34, 10);
            b.ToolTip = "Trade search for any tablet type with this combination, at least " + tab.MinUses + " uses";
            AutomationProperties.SetName(b, "Search all types, " + Brief(p.Mods));
            return b;
        }

        // One small picture for each type: a click searches the combination on that type.
        FrameworkElement TypeRow(TabletPrice p)
        {
            var row = new WrapPanel();
            TextBlock one = Ui.Text("Search on", 13, Ui.Dim); one.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(one.At(0, 2, 4, 0));
            foreach (string t in TabletMods.Types)
            {
                string type = t;
                Button b = Ui.Raw(Icons.Get(TabletIcon(type), 26), () => CheckPrice(p.Mods.ToList(), p.Magic ? "magic" : "rare", type), Ui.None, Ui.Hover, Ui.Picked, 7, 30, 3);
                b.ToolTip = "Trade search on " + type + " tablets";
                AutomationProperties.SetName(b, "Search on " + type + ", " + Brief(p.Mods));
                row.Children.Add(b.At(0, 2, 2, 0));
            }
            return row;
        }

        // Moves a price from a list to the shared ones. It keeps counting there, like everywhere else.
        void ShareOne(TabletPrice p, TabletList l)
        {
            CommitName();
            TabletPrice mine = l.Prices.FirstOrDefault(x => x.Magic == p.Magic && x.Key() == p.Key());
            if (mine == null) return;
            TabletPrice copy = ser.Deserialize<TabletPrice>(ser.Serialize(mine));
            l.Prices.Remove(mine); tab.Share(copy);
            Changed();
            Toast("Now it counts on every tablet, with " + SayPrice(copy) + ".", "Undo", () => { tab.Shared.Remove(copy); l.Put(mine); Changed(); });
        }
    }
}
