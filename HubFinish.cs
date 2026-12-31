// The end of a craft: what happens with the item, and for how much. Opens with Done on the crafting log.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        readonly Border finish = new Border { Visibility = Visibility.Collapsed };
        CraftRecord finishAt;     // the item that is being finished
        string finishStatus = ""; // chosen, not saved yet
        double finishWorth;

        // status = what is picked at first, or null for what the item has
        void OpenFinish(CraftRecord r, string status = null)
        {
            finishAt = r; finishWorth = r.Worth;
            finishStatus = status ?? (r.Status == CraftRecord.Crafting ? CraftRecord.ForSale : r.Status);
            ShowFinish();
        }

        void CloseFinish() { finishAt = null; sharing = false; finish.Child = null; finish.Visibility = Visibility.Collapsed; }

        void SaveFinish()
        {
            CraftRecord r = finishAt;
            r.Status = finishStatus; r.Worth = finishWorth;
            CloseFinish();
            bool open = story != null && story.Craft == r; // changed from the summary, which stays where it is
            tray.Clear(); ShowNewest();
            if (Story.Worth(r)) { OpenStory(r, !open); return; } // it shows the price and the profit
            craftAt = null; Changed();
            Toast(CraftName(r) + ": " + Ending(r), "Open", () => OpenCraft(r));
        }

        // "for sale at 300 div"
        string Ending(CraftRecord r)
        {
            string s = StatusName(r.Status).ToLowerInvariant();
            return r.Worth <= 0 ? s : r.Status == CraftRecord.ForSale ? s + " at " + Money(r.Worth) : r.Status == CraftRecord.Sold ? s + " for " + Money(r.Worth) : s;
        }

        static string StepCount(CraftRecord r) { int n = r.Steps.Count + (r.RollCount > 0 ? 1 : 0); return n + (n == 1 ? " step" : " steps"); }

        static string Percent(double gain, double of) { return of > 0.005 ? "  (" + (100 * gain / of).ToString("+0;-0;0", CultureInfo.InvariantCulture) + "%)" : ""; }

        // "Item 10 + 8 steps 34 = Total cost 44"
        FrameworkElement CostSum(CraftRecord r)
        {
            Func<string, string, double, FrameworkElement> cell = (name, value, size) => { var t = Ui.Text(value, size, null, true); t.TextWrapping = TextWrapping.NoWrap; return Ui.Col(Ui.Hint(name), t); };
            Func<string, FrameworkElement> sign = s => Ui.Text(s, 20, Ui.Dim).At(16, 0, 16, 1).Bottom_();
            var total = cell("Total cost", Money(r.Spent()), 24);
            return Ui.Row(cell("Item", Money(r.Cost), 20).Bottom_(), sign("+"), cell(StepCount(r), Money(r.StepCost()), 20).Bottom_(), sign("="), total);
        }

        void ShowFinish()
        {
            CraftRecord r = finishAt;
            bool priced = finishStatus == CraftRecord.ForSale || finishStatus == CraftRecord.Sold;
            var pick = Ui.Seg(finishStatus, x => { finishStatus = x; ShowFinish(); }, new[] { CraftRecord.ForSale, CraftRecord.Sold, CraftRecord.Kept, CraftRecord.Failed }.SelectMany(x => new object[] { x, StatusName(x) }).ToArray());
            pick.HorizontalAlignment = HorizontalAlignment.Left;
            var gain = Ui.Text("", 20, null, true); var about = Ui.Hint("");
            var save = new ContentControl { Focusable = false };
            Action see = () =>
            {
                bool failed = finishStatus == CraftRecord.Failed;
                double g = failed ? -r.Spent() : finishWorth - r.Spent();
                bool known = failed || priced && finishWorth > 0;
                about.Text = failed ? "Loss" : !priced ? "Kept items do not count for the profit." : !known ? "Type a price to see the profit." : (g < -0.005 ? "Loss" : "Profit") + (finishStatus == CraftRecord.ForSale ? " if it sells at this price" : "");
                gain.Text = known ? Money(g, true) + (failed ? "" : Percent(g, r.Spent())) : " ";
                gain.Foreground = Gain(g);
                string text = priced && finishWorth <= 0 ? "Save without a price" : "Save";
                if (!(save.Content is Button) || System.Windows.Automation.AutomationProperties.GetName((Button)save.Content) != text)
                {
                    Button b = Ui.Primary(text, SaveFinish);
                    System.Windows.Automation.AutomationProperties.SetName(b, text);
                    save.Content = b;
                }
            };
            FrameworkElement price = null;
            if (priced)
            {
                var field = (StackPanel)MoneyField(finishStatus == CraftRecord.Sold ? "Sold for" : "Asking price", finishWorth, v => { finishWorth = v; see(); }, Ui.Bg);
                var box = (TextBox)field.Children[0];
                box.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { SaveFinish(); e.Handled = true; } };
                if (!demo) box.Loaded += delegate { box.Focus(); box.SelectAll(); };
                var row = Ui.Row(field);
                double k = ChaosNow() > 0 ? ChaosNow() : 1;
                if (finishStatus == CraftRecord.ForSale && r.Spent() >= 0.005)
                    foreach (int x in new[] { 50, 100, 200 })
                    {
                        double v = Nice(r.Spent() * k * (100 + x) / 100);
                        Button b = Ui.Raw(Ui.Text("+" + x + "%  " + Div(v), 14, Ui.Ink), () => { finishWorth = v / k; ShowFinish(); }, Ui.Hover, Ui.Picked, Ui.Track, 8, 34, 10);
                        System.Windows.Automation.AutomationProperties.SetName(b, "Ask " + Div(v) + ", " + x + "% more than it cost");
                        row.Children.Add(b.At(x == 50 ? 14 : 6).Middle());
                    }
                price = Ui.Col(Ui.Hint(finishStatus == CraftRecord.Sold ? "Sold for" : "Asking price"), row.At(0, 6)).At(0, 0, 0, 16);
            }
            see();
            int no = r.NoPrice();
            var head = Ui.Columns(new double[] { 58, 0, 44 }, Icons.Art(CraftArt(r.Name, r.Kind), 44).At(-8), Ui.Col(Ui.Text("Finish " + CraftName(r), 24, null, true), Ui.Hint("What happens with it now?")), Ui.Icon(Ui.Cross, "Close", CloseFinish));
            var back = r.Status == CraftRecord.Crafting ? Ui.Ghost("Keep crafting", CloseFinish) : Ui.Ghost("Craft on", () => { r.Status = CraftRecord.Crafting; CloseFinish(); OpenCraft(r); });
            var card = Ui.Box(Ui.Col(head.At(0, 0, 0, 18), pick.At(0, 0, 0, 20), price,
                Ui.Box(Ui.Col(CostSum(r), no == 0 ? null : Ui.Text(no + (no == 1 ? " material has" : " materials have") + " no price, so the real cost is higher.", 14, Ui.Amber).At(0, 8),
                    new Border { Height = 1, Background = Ui.Track }.At(0, 14, 0, 12), about, gain.At(0, 2)), 18, Ui.Panel, 16).At(0, 0, 0, 18),
                Ui.Split(back.At(-12), save)), 24, Ui.Raised, 22);
            card.Width = 600; card.VerticalAlignment = VerticalAlignment.Center; card.HorizontalAlignment = HorizontalAlignment.Center;
            finish.Background = Ui.Hex("#d9000000");
            finish.Child = card;
            finish.Visibility = Visibility.Visible;
        }

        void FinishKeys(object sender, KeyEventArgs e)
        {
            if (finish.Visibility == Visibility.Visible && e.Key == System.Windows.Input.Key.Escape) { CloseFinish(); e.Handled = true; }
        }
    }
}
