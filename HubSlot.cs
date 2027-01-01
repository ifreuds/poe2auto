// One tablet in the picture of the tab: what is on it, its trade search, and the way to add its price.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        string mixFrom; // the page that a combination of a real tablet was started from, null = none

        static Dictionary<int, TabletSeen> SeenAt(IEnumerable<Came> all)
        {
            var at = new Dictionary<int, TabletSeen>();
            foreach (Came x in all) foreach (TabletSeen t in x.All) at[t.Slot] = t;
            return at;
        }

        void CanOpen(Border b, TabletSeen t)
        {
            b.Cursor = Cursors.Hand;
            // made when it is needed, a tab has hundreds of them
            b.ToolTip = "";
            b.ToolTipOpening += delegate { b.ToolTip = string.Join("\n", Lines(t.Item).ToArray()) + "\n" + Value(t.Item) + ". Click for more"; };
            b.MouseEnter += delegate { b.BorderBrush = Brushes.White; b.BorderThickness = new Thickness(1.5); };
            b.MouseLeave += delegate { b.BorderThickness = new Thickness(0); };
            b.MouseLeftButtonUp += delegate
            {
                var pop = new Popup { PlacementTarget = b, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 6 };
                pop.Child = TabletCard(t, () => pop.IsOpen = false);
                ((FrameworkElement)pop.Child).Resources = Ui.Shared();
                System.Windows.Documents.TextElement.SetFontFamily(pop.Child, Ui.Font);
                pop.IsOpen = true;
            };
        }

        static IEnumerable<RolledMod> InRow(TabletItem it) { return it.Mods.Where(m => m.Mod != null).OrderBy(m => m.Mod.IsPrefix ? 0 : 1); }

        // The words of the game with the roll of this tablet.
        static IEnumerable<string> Lines(TabletItem it)
        {
            return InRow(it).Select(m => Line(m));
        }

        static string Line(RolledMod m) { return m.Mod.HasRange ? System.Text.RegularExpressions.Regex.Replace(m.Mod.Text, "\\(\\d+-\\d+\\)", Num(m.Roll)) : m.Mod.Text; }

        string Value(TabletItem it)
        {
            TabletKind k = MakePlan(tab).Kind(it);
            return k.Own != null ? SayPrice(k.Own) + ", " + Seen(k.Own) : !k.Good ? "Nothing good by your marks and prices" : k.Low != null ? "At least " + SayPrice(k.Low) : "No price yet";
        }

        FrameworkElement TabletCard(TabletSeen t, Action close)
        {
            TabletItem it = t.Item;
            bool magic = it.Rarity == "Magic";
            List<WantedMod> any = InRow(it).Select(m => new WantedMod { Mod = m.Mod.Text }).ToList(), rolls = InRow(it).Select(m => new WantedMod { Mod = m.Mod.Text, Min = m.Mod.HasRange ? (int)m.Roll : 0 }).ToList();
            var p = Ui.Col(Ui.Split(Rarity(magic), Ui.Text(Value(it), 14, TopInk, true).At(14, 0, 0)).At(0, 0, 0, 8));
            foreach (RolledMod m in InRow(it))
            {
                TabletMod mod = m.Mod;
                p.Children.Add(Ui.Columns(new double[] { 14, 0 }, new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = LevelInk(tab.List.LevelOf(mod.Text)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) },
                    Ui.Text(Line(m), 14)).At(0, 1));
            }
            Button search = Ui.Second("Trade search", () => { close(); CheckPrice(any, magic ? "magic" : "rare"); }), better = Ui.Second("With these rolls", () => { close(); CheckPrice(rolls, magic ? "magic" : "rare"); }), add = Ui.Primary("Add price", () => { close(); MixOf(it); });
            search.ToolTip = "Tablets with exactly these modifiers and any roll"; better.ToolTip = "The same modifiers, with these rolls or higher";
            p.Children.Add(Ui.Row(search.At(0, 0, 8), better.At(0, 0, 8), add).At(0, 14, 0, 0));
            return new Border { Background = Ui.Panel, BorderBrush = Ui.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 14), MaxWidth = 470, Child = p };
        }

        // The page "Add a combination" with the modifiers of this tablet.
        void MixOf(TabletItem it)
        {
            string from = view;
            StartMix();
            mixFrom = from;
            mix.Magic = it.Rarity == "Magic";
            mix.Mods.AddRange(InRow(it).Select(m => new WantedMod { Mod = m.Mod.Text }));
            TabletPrice has = tab.PricesOf(tab.List, tabMods).FirstOrDefault(p => p.Magic == mix.Magic && p.Key() == mix.Key());
            if (has != null) { mix.Price = has.Price; mix.Coin = has.Coin; mix.Date = has.Date; mix.League = has.League; }
            Render();
        }

        // Back to the picture, when the combination came from there.
        void MixDone(Action stay)
        {
            string to = mixFrom; mixFrom = null;
            Save();
            if (to != null) Go("craft", to); else stay();
        }
    }
}
