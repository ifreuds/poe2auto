// The crafting log in the hub: the list of items, the steps of one item, and picking what was used. The rules are in Craft.cs.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoCraft
{
    public partial class Hub : Window
    {
        const string Again = "M19,12 A7,7 0 1 1 16.6,6.7 M17.2,2.8 V7 H13", Pen = "M5,19 L6,15 L16,5 L19,8 L9,18 Z";
        Materials materials = new Materials(new List<Material>());
        PriceBook prices = new PriceBook();
        List<CraftRecord> crafts = new List<CraftRecord>(); // oldest first
        CraftRecord craftAt;                                 // the open item, null = the list
        List<CraftUse> tray = new List<CraftUse>();          // picked, not written down yet
        CraftStep editing;                                   // the tray holds the materials of this step
        bool keepTray, snapping;
        string matGroup = "", matFind = "";                  // "" = used most

        void OpenCraft(CraftRecord r) { craftAt = r; tray.Clear(); ShowNewest(); matFind = ""; jewelView = "craft"; Go("jewel"); }

        void NewCraft() { var r = new CraftRecord { Start = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League }; crafts.Add(r); OpenCraft(r); }

        // Goes on with an item from the rolling log. The same item is never added twice.
        void CraftFrom(JewelRecord r)
        {
            CraftRecord c = CraftOf(r);
            if (c == null) crafts.Add(c = CraftRecord.From(r, DateTime.Now));
            result = null; resultText = "";
            OpenCraft(c);
        }

        FrameworkElement CraftPage()
        {
            FetchMarket(false);
            TakePrices(false); // the league may have been changed
            if (craftAt != null && !crafts.Contains(craftAt)) craftAt = null;
            foreach (CraftRecord c in crafts.Where(c => c.RolledStart.Length > 0)) { JewelRecord r = rolled.FirstOrDefault(c.Of); if (r != null) c.Sync(r); }
            return craftAt == null ? CraftList() : CraftOne(craftAt);
        }

        // ---------- one item: the steps, the item, what was used, and the money below ----------

        CraftStep stepAt;   // the step that is shown, null = the newest
        bool startAt;       // the start is shown
        bool adding;        // the list of all materials is open
        bool allWays;

        void ShowNewest() { stepAt = null; startAt = false; allWays = false; adding = false; editing = null; }

        FrameworkElement CraftOne(CraftRecord r)
        {
            if (stepAt != null && !r.Steps.Contains(stepAt)) stepAt = null;
            CraftStep s = startAt ? null : stepAt ?? r.Steps.LastOrDefault();
            CraftFit fit = s == null || s.After == null ? null : new CraftFit(r.Before(s), s.After, materials, jewelMods, library);
            var g = new DockPanel { Margin = new Thickness(24, 4, 24, 20) };
            FrameworkElement money = MoneyBar(r).At(0, 14);
            DockPanel.SetDock(money, Dock.Bottom);
            g.Children.Add(money);
            FrameworkElement steps = Keep("craft-" + r.Start, StepList(r, s));
            g.Children.Add(adding ? Ui.Columns(new double[] { 270, 14, 0 }, steps, null, Ui.Box(UsePanel(r), 20))
                : Ui.Columns(new double[] { 270, 14, 0, 14, 372 }, steps, null, Ui.Box(Keep("sheet-" + r.Start, ShotSheet(r, s, fit).At(0, 0, 8)), 22), null, Keep("step-" + r.Start, StepPanel(r, s, fit).At(0, 0, 4))));
            return g;
        }

        string CraftArt(string name, string kind) { GearBase b = jewelMods.Base(name) ?? (jewelMods.Kind(kind) != null ? BaseNow(kind) : null); return b == null ? "" : b.Art; }
        static string CraftName(CraftRecord r) { return r.Name.Length > 0 ? r.Name : "New item"; }
        static string StatusName(string s) { return s == CraftRecord.ForSale ? "For sale" : s == CraftRecord.Sold ? "Sold" : s == CraftRecord.Kept ? "Kept" : s == CraftRecord.Failed ? "Failed" : "Open"; }

        // ---------- all items ----------

        FrameworkElement CraftList()
        {
            Button add = Ui.Primary("New item", NewCraft);
            add.HorizontalAlignment = HorizontalAlignment.Stretch;
            var list = Ui.Col(add.At(0, 4, 0, 14));
            foreach (CraftRecord x in Enumerable.Reverse(crafts).Take(200))
            {
                CraftRecord r = x;
                bool open = r.Status == CraftRecord.Crafting;
                var words = Ui.Col(Ui.Limit(Ui.Text(CraftName(r), 16, null, true), 160), Ui.Hint(StatusName(r.Status) + ", " + r.Steps.Count + (r.Steps.Count == 1 ? " step" : " steps")));
                words.VerticalAlignment = VerticalAlignment.Center;
                var money = r.Done() ? Ui.Text(Money(r.Profit(), true), 16, Gain(r.Profit()), true) : Ui.Text(prices.Say(r.Spent()), 16, Ui.Dim, true);
                list.Children.Add(Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Gear(CraftArt(r.Name, r.Kind), TypeOf(r.Kind), 28).At(-8), words), money).At(0, 8, 0, 8), false, () => OpenCraft(r)).At(0, 0, 0, 2));
            }
            if (crafts.Count > 200) list.Children.Add(Ui.Hint("Only the newest 200 are listed. The totals count all.").At(14, 8));

            var p = new StackPanel();
            if (crafts.Count == 0)
            {
                p.Children.Add(Ui.Text("What does your craft really cost?", 24, null, true));
                p.Children.Add(Ui.Text("Start with a new item, or go on with one you rolled. Press F7 on it in the game after every step: the app sees what changed, asks what you used and adds up the cost.", 16, Ui.Dim).At(0, 8, 0, 24));
            }
            else
            {
                CraftTotals t = CraftTotals.Of(crafts);
                p.Children.Add(Ui.Text(t.Items + (t.Items == 1 ? " item" : " items"), 24, null, true).At(0, 0, 0, 18));
                p.Children.Add(Tiles(
                    Tile(t.Profit < -0.005 ? "Loss" : "Profit", Money(t.Profit, true), "sold and failed", Gain(t.Profit)),
                    Tile("Sold", t.Sold.ToString(), "for " + Money(t.Earned)),
                    Tile("Failed", t.Failed.ToString(), "their cost counts"),
                    Tile("For sale", t.ForSale.ToString(), "asking " + Money(t.Asking)),
                    Tile("Being crafted", t.Open.ToString(), "not in the profit"),
                    Tile("Not earned back", Money(t.SpentOpen), "open and for sale")));
                if (t.NoWorth > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.NoWorth + (t.NoWorth == 1 ? " sold item has" : " sold items have") + " no price yet, so " + (t.NoWorth == 1 ? "it is" : "they are") + " left out of the profit.", 14)).At(0, 6, 0, 6));
            }
            List<JewelRecord> from = rolled.Where(r => !r.Done() && CraftOf(r) == null).Reverse().Take(8).ToList();
            if (from.Count > 0)
            {
                p.Children.Add(Ui.Text("Go on with a rolled item", 18, null, true).At(0, 18, 0, 8));
                foreach (JewelRecord x in from)
                {
                    JewelRecord r = x;
                    var words = Ui.Col(Ui.Text(r.Base, 16, null, true), Ui.Limit(Ui.Hint(Ended(r) + ", " + r.Time().ToString("d MMM HH:mm", CultureInfo.InvariantCulture)), 420));
                    words.VerticalAlignment = VerticalAlignment.Center;
                    p.Children.Add(Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Gear(ArtOf(r), TypeOf(r.Kind), 28).At(-8), words), Ui.Text(prices.Say(r.Cost + r.SpentDivine), 16, Ui.Dim, true)).At(0, 8, 0, 8), false, () => CraftFrom(r)).At(-12, 0, 0, 2));
                }
            }
            p.Children.Add(Ui.Hint("The log is only on this PC, in craft-log.json next to AutoCraft.exe.").At(2, 18));
            return TwoParts(Keep("crafts", list), Ui.Box(Keep("crafts-total", p.At(0, 0, 8)), 28));
        }

        // Small on purpose: what it cost, what it sells for, and what is left.
        FrameworkElement MoneyBar(CraftRecord r)
        {
            var spent = Ui.Text("", 20, null, true); spent.TextWrapping = TextWrapping.NoWrap;
            var gain = Ui.Text("", 20, null, true); gain.TextWrapping = TextWrapping.NoWrap;
            var last = new ContentControl { Focusable = false };
            int no = r.NoPrice();
            Action see = () =>
            {
                spent.Text = Money(r.Spent());
                if (r.Worth > 0 || r.Status == CraftRecord.Failed)
                {
                    double s = r.Spent();
                    gain.Text = Money(r.Profit(), true) + (s > 0.005 && r.Status != CraftRecord.Failed ? "  (" + (100 * r.Profit() / s).ToString("+0;-0;0", CultureInfo.InvariantCulture) + "%)" : "");
                    gain.Foreground = r.Profit() < -0.005 ? Lost : Green;
                    last.Content = Ui.Col(Ui.Hint(r.Profit() < -0.005 ? "Loss" : "Profit"), gain.At(0, 7));
                    return;
                }
                // one click instead of typing a price
                var row = Ui.Row();
                double k = ChaosNow() > 0 ? ChaosNow() : 1;
                foreach (int x in new[] { 50, 100 })
                {
                    double v = Nice(r.Spent() * k * (100 + x) / 100);
                    Button b = Ui.Raw(Ui.Text("+" + x + "%  " + Div(v), 14, Ui.Ink), () => { r.Worth = v / k; Changed(); }, Ui.Raised, Ui.Hover, Ui.Picked, 8, 34, 10);
                    System.Windows.Automation.AutomationProperties.SetName(b, "Sell for " + Div(v) + ", " + x + "% more than it cost");
                    row.Children.Add(b.At(0, 0, 6));
                }
                last.Content = r.Spent() >= 0.005 ? Ui.Col(Ui.Hint("Sell it with"), row.At(0, 4)) : null;
            };
            see();
            Func<string, UIElement, FrameworkElement> cell = (name, what) => Ui.Col(Ui.Hint(name), what).At(0, 0, 24);
            var item = cell("Item cost", MoneyField("Item cost", r.Cost, v => { r.Cost = v; JewelRecord from = rolled.FirstOrDefault(r.Of); if (from != null) from.Cost = v; see(); }).At(0, 2));
            var states = new[] { CraftRecord.Crafting, CraftRecord.ForSale, CraftRecord.Sold, CraftRecord.Kept, CraftRecord.Failed };
            var state = Ui.Seg(r.Status, x => { r.Status = x; Changed(); }, states.SelectMany(x => new object[] { x, StatusName(x) }).ToArray());
            state.VerticalAlignment = VerticalAlignment.Center;
            var left = Ui.Row(item, Ui.Col(no == 0 ? Ui.Hint("Spent so far") : Ui.Text("Spent, " + no + (no == 1 ? " price" : " prices") + " missing", 14, Ui.Amber), spent.At(0, 7)).At(0, 0, 24),
                cell(r.Status == CraftRecord.Sold ? "Sold for" : "Sells for", MoneyField("Sells for", r.Worth, v => { r.Worth = v; see(); }).At(0, 2)), last);
            var box = Ui.Box(Ui.Split(left, state), 0, null, 16);
            box.Padding = new Thickness(18, 10, 14, 12);
            return box;
        }

        static readonly Brush Lost = Ui.Hex("#f08a80");

        FrameworkElement StepList(CraftRecord r, CraftStep shown)
        {
            var top = Ui.Split(Ui.Ghost("All items", () => { craftAt = null; tray.Clear(); ShowNewest(); Go("jewel"); }).At(-6), Ui.Icon(Ui.Bin, "Delete this item", () =>
            {
                int at = crafts.IndexOf(r);
                crafts.Remove(r); craftAt = null; tray.Clear(); ShowNewest();
                Changed();
                Toast("Item deleted: " + CraftName(r), "Undo", () => { crafts.Insert(Math.Min(at, crafts.Count), r); OpenCraft(r); });
            }));
            var p = Ui.Col(top.At(0, 0, 0, 6));
            for (int i = r.Steps.Count - 1; i >= 0; i--) p.Children.Add(StepRow(r, r.Steps[i], shown).At(0, 0, 4, 6));
            var start = Ui.Columns(new double[] { 36, 0 }, r.RollCount > 0 ? Icons.Get(r.RollOrb, 28).At(-6) : Icons.Art(CraftArt(r.Name, r.Kind), 28).At(-6),
                Ui.Col(Ui.Split(Ui.Text(r.RollCount > 0 ? "1  Rolling" : "Start", 16, null, true), r.RollCount > 0 ? Ui.Text(r.RollCost > 0 ? Money(r.RollCost) : "no price", 14, r.RollCost > 0 ? Ui.Ember : Ui.Amber, true) : null), Ui.Limit(Ui.Hint(r.RollCount > 0 ? r.RollCount + " x " + r.RollOrb : r.First == null ? "Not saved yet" : CraftName(r)), 190))).At(0, 8, 0, 9);
            p.Children.Add(Pickable(start, shown == null, "Start", () => { startAt = true; stepAt = null; adding = false; editing = null; Render(); }).At(0, 0, 4, 10));
            TextBox note = Ui.Input(r.Note, x => r.Note = x, 14, false, Ui.Panel);
            note.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(note, "Note");
            p.Children.Add(Ui.Col(Ui.Hint("Note").At(4, 0, 0, 4), note).At(0, 0, 4, 8));
            return p;
        }

        static Button Pickable(UIElement content, bool on, string name, Action click)
        {
            Button b = Ui.Raw(content, click, on ? Ui.Raised : Ui.Panel, Ui.Raised, Ui.Hover, 14, 0, 12);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(b, name + (on ? ", selected" : ""));
            return b;
        }

        FrameworkElement StepRow(CraftRecord r, CraftStep s, CraftStep shown)
        {
            int number = r.Number(s);
            bool open = s.Uses.Count == 0;
            var pics = new Grid { Width = 30, HorizontalAlignment = HorizontalAlignment.Left };
            if (open) pics.Children.Add(Ui.Text("?", 22, Ui.Amber, true).Center()); else pics.Children.Add(UseIcon(s.Uses[0], 28));
            var price = open ? null : Ui.Text(s.Uses.All(u => u.Free) ? "free" : s.Cost() > 0 ? Money(s.Cost()) : "no price", 14, s.Cost() > 0 ? Ui.Ember : Ui.Dim, true);
            var words = Ui.Col(Ui.Limit(Ui.Text(number + "  " + (open ? "What was it?" : CraftRecord.Say(s.Uses.Take(1))), 15, open ? Ui.Amber : null, true), 200));
            FrameworkElement change = new Grid();
            if (s.Uses.Count > 1) words.Children.Add(Ui.Limit(Ui.Hint("+ " + CraftRecord.Say(s.Uses.Skip(1))), 190));
            if (s.After != null)
            {
                var f = new CraftFit(r.Before(s), s.After, materials, jewelMods, library);
                var t = new TextBlock { FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
                foreach (string part in f.Short().Split(new[] { ", " }, StringSplitOptions.None))
                    t.Inlines.Add(new System.Windows.Documents.Run((t.Inlines.Count > 0 ? "  " : "") + part) { Foreground = part.StartsWith("+") ? Green : part.StartsWith("-") ? Lost : Blue });
                change = t;
            }
            words.Children.Add(Ui.Split(change, price));
            var row = Ui.Columns(new double[] { 36, 0 }, pics.At(-6), words).At(0, 8, 0, 9);
            return Pickable(row, s == shown, "Step " + number, () => { stepAt = s; startAt = false; allWays = false; adding = false; editing = null; Render(); });
        }

        // ---------- the item ----------

        List<JewelRoll> RollsOf(CraftShot s)
        {
            if (s.Text.Length > 0) return CraftParser.Parse(s.Text).Select(b => jewelMods.Find(s.Kind, b)).ToList();
            return s.Mods.Select(CraftFit.Line.Of).Select(l => new JewelRoll { IsPrefix = l.Prefix, Tier = l.Tier, Text = l.Text, Kind = l.Kind }).ToList();
        }

        static string Source(JewelRoll x) { return (x.IsPrefix ? "P " : "S ") + x; }

        // The item after a step like the game shows it, with what the step did to it.
        FrameworkElement ShotSheet(CraftRecord r, CraftStep s, CraftFit fit)
        {
            CraftShot shot = s == null ? r.First : s.After ?? r.Before(s);
            bool newest = s == r.Steps.LastOrDefault();
            if (shot == null)
                return Ui.Col(Ui.Text(CraftName(r), 24, null, true), Ui.Text("The app does not know the item yet. Hover it in the game and press F7: name, stats and modifiers appear here, and every step keeps its own copy.", 16, Ui.Dim).At(0, 8, 0, 20), Key("F7", "saves the item under the mouse"));
            JewelItem it = shot.Text.Length > 0 ? JewelItem.Parse(shot.Text, jewelMods) : new JewelItem();
            Brush rarity = shot.Rarity == "Rare" ? Gold : shot.Rarity == "Magic" ? Blue : shot.Rarity == "Unique" ? Ui.Amber : Ui.Ink;
            string title = it.Name.Length > 0 ? it.Name : shot.Rarity == "Magic" && it.Base.Length > 0 ? it.Base : shot.Base;
            var head = Ui.Col(Ui.Text(title, 24, rarity, true), title != shot.Base ? Ui.Text(shot.Base, 16, rarity) : null, Ui.Hint((shot.Rarity.Length > 0 ? shot.Rarity + ", item" : "Item") + " level " + shot.Level).At(0, 4, 0, 4));
            foreach (string x in it.Stats)
            {
                int at = x.IndexOf(": ");
                var line = new TextBlock { FontSize = 14, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };
                line.Inlines.Add(new System.Windows.Documents.Run(x.Substring(0, at + 2)));
                line.Inlines.Add(new System.Windows.Documents.Run(x.Substring(at + 2)) { Foreground = Ui.Ink, FontWeight = FontWeights.SemiBold });
                head.Children.Add(line.At(0, 1));
            }
            foreach (string x in it.Fixed) head.Children.Add(Ui.Text(x, 14, Blue).At(0, 3));
            if (shot.Corrupted) head.Children.Add(Ui.Text("Corrupted", 14, Lost, true).At(0, 4));
            string when = s == null ? "At the start" : s.After == null ? "Step " + r.Number(s) + " has no snapshot. This is the item before it." : "After step " + r.Number(s) + (newest ? ", now" : "");
            var p = Ui.Col(Ui.Text(when, 14, s != null && s.After == null ? Ui.Amber : Ui.Ember, true).At(0, 0, 0, 12), Ui.Columns(new double[] { 108, 0 }, Icons.Art(CraftArt(shot.Base, shot.Kind), 96, true).At(-6), head), new Border { Height = 1, Background = Ui.Track }.At(0, 14, 0, 12));
            List<JewelRoll> now = RollsOf(shot), old = fit == null || fit.Before == null ? new List<JewelRoll>() : RollsOf(fit.Before);
            var came = fit == null || fit.Before == null ? new List<string>() : fit.Came.Select(l => l.Source).ToList();
            var gone = fit == null ? new List<string>() : fit.Gone.Select(l => l.Source).ToList();
            GearBase b = jewelMods.Base(shot.Base);
            foreach (bool prefix in new[] { true, false })
            {
                List<JewelRoll> l = now.Where(x => x.IsPrefix == prefix).ToList();
                int room = shot.Rarity == "Magic" ? 1 : shot.Rarity == "Rare" && b != null ? GearOdds.Room(b, prefix) : 0;
                p.Children.Add(Ui.Text((prefix ? "Prefix" : "Suffix") + (room > 0 ? "  " + l.Count + " of " + room : ""), 14, SideColor(prefix), true).At(0, prefix ? 0 : 8, 0, 4));
                foreach (JewelRoll x in l)
                {
                    string id = Source(x);
                    CraftFit.Line was = null;
                    if (fit != null) fit.Was.TryGetValue(id, out was);
                    p.Children.Add(Marked(SheetRow(x), came.Remove(id) ? "New" : was != null ? "Was " + was.Text : "", came.Count >= 0 && was != null ? Ui.Amber : Green));
                }
                foreach (JewelRoll x in old.Where(x => x.IsPrefix == prefix)) if (gone.Remove(Source(x))) { FrameworkElement e = Marked(SheetRow(x), "Gone", Lost); e.Opacity = 0.65; p.Children.Add(e); }
                if (l.Count == 0) p.Children.Add(Ui.Text("None", 16, Ui.Quiet).At(0, 2, 0, 4));
            }
            return p;
        }

        // A coloured edge and a word on what the step did to this modifier.
        static FrameworkElement Marked(FrameworkElement row, string word, Brush color)
        {
            if (word.Length == 0) return row.At(12, 5, 0, 7);
            return new Border { BorderBrush = color, BorderThickness = new Thickness(3, 0, 0, 0), Child = Ui.Col(row.At(0, 0), Ui.Text(word, 14, color, true).At(46)).At(9) }.At(0, 5, 0, 7);
        }

        // ---------- what a step used ----------

        FrameworkElement KeyCard(CraftRecord r)
        {
            var cap = new Border { Background = Ui.Main, CornerRadius = new CornerRadius(10), Width = 54, Height = 46, Child = Ui.Text("F7", 20, Brushes.White, true).Center(), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            string what = r.Now() == null ? "Hover the item in the game and press F7 to save it." : tray.Count > 0 ? "Press F7 on the item to log what you picked." : "Use a currency, hover the item, press F7. The app finds what changed.";
            return new Border { Background = Ui.Hex("#2a1613"), BorderBrush = Ui.Ember, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(16), Padding = new Thickness(14), Child = Ui.Columns(new double[] { 70, 0 }, cap, Ui.Text(what, 16)) };
        }

        // Counts and typed numbers, for example 150 Chaos Orbs in one step.
        FrameworkElement CountField(CraftUse u, Action see, Action gone)
        {
            TextBox n = null;
            n = Ui.Input(u.Count.ToString(), x => { int v; if (int.TryParse(x.Trim(), out v) && v > 0 && v < 100000) { u.Count = v; see(); } });
            n.Width = 64; n.Height = 38; n.MaxLength = 5; n.TextAlignment = TextAlignment.Center;
            n.GotKeyboardFocus += delegate { n.SelectAll(); };
            System.Windows.Automation.AutomationProperties.SetName(n, "How many " + UseName(u));
            Action<int> by = x => { if (u.Count + x < 1) { gone(); return; } u.Count += x; n.Text = u.Count.ToString(); };
            return Ui.Row(Ui.Icon("M5.5,12 H18.5", "One less", () => by(-1)), n, Ui.Icon(Ui.Plus, "One more", () => by(1)));
        }

        FrameworkElement StepPanel(CraftRecord r, CraftStep s, CraftFit fit)
        {
            var all = Ui.Col(KeyCard(r).At(0, 0, 0, 12));
            CraftStep last = r.Steps.LastOrDefault();
            if (s != null) all.Children.Add(Ui.Box(s.Uses.Count == 0 ? Guess(r, s, fit) : Used(r, s, fit), 16, null, 16).At(0, 0, 0, 12));
            else if (r.RollCount > 0) all.Children.Add(Ui.Box(Ui.Col(Ui.Text("Step 1, rolling", 18, null, true), Ui.Split(Ui.Row(Icons.Get(r.RollOrb, 30).At(0, 0, 8), Ui.Text(r.RollCount + " x " + r.RollOrb)), Ui.Text(r.RollCost > 0 ? Money(r.RollCost) : "no price", 16, r.RollCost > 0 ? Ui.Ember : Ui.Amber, true)).At(0, 8), Ui.Hint("From the rolling log. It follows when you roll on.")), 16, null, 16).At(0, 0, 0, 12));
            if (s != last && last != null) { Button b = Ui.Second("Go to the newest step", () => { ShowNewest(); Render(); }); all.Children.Add(b.At(0, 0, 0, 12)); return all; }
            if (s != null && s.Uses.Count == 0) return all;

            // by hand, without the game
            var hand = Ui.Col(Ui.Text("Or log it by hand", 16, null, true), Ui.Hint("Everything here is optional.").At(0, 2, 0, 8));
            foreach (List<CraftUse> x in CraftLog.Recent(crafts, 4))
            {
                List<CraftUse> uses = Priced(x);
                hand.Children.Add(WayRow(uses, "", "Log again: ", () => { ShowNewest(); r.Log(uses, DateTime.Now); scrolled.Remove("craft-" + r.Start); Changed(); }));
            }
            Material chaos = materials.Named(ChaosOrbs.Normal);
            if (chaos != null) hand.Children.Add(Ui.Second("Chaos rolling, type how many", () => { ShowNewest(); r.Log(Priced(new[] { new CraftUse { Id = chaos.Id, Name = chaos.Name } }), DateTime.Now); scrolled.Remove("craft-" + r.Start); Changed(); }).At(0, 4, 0, 6));
            hand.Children.Add(Ui.Second("All materials", () => { adding = true; editing = null; Render(); }));
            hand.Children.Add(Ui.Hint(PriceNote()).At(0, 10));
            all.Children.Add(Ui.Box(hand, 16, null, 16));
            return all;
        }

        // One line to click: pictures, names and what it costs.
        FrameworkElement WayRow(List<CraftUse> uses, string why, string say, Action click)
        {
            var pics = Ui.Row(uses.Select(u => (UIElement)UseIcon(u, 28)).ToArray());
            var words = Ui.Col(Ui.Text(CraftRecord.Say(uses), 14, null, true), why.Length > 0 ? Ui.Hint(why) : null);
            words.VerticalAlignment = VerticalAlignment.Center;
            var g = new DockPanel();
            double cost = uses.Sum(u => u.Total());
            var money = Ui.Text(uses.All(u => u.Free) ? "free" : uses.Any(u => u.Each <= 0 && !u.Free) ? "no price" : Money(cost), 14, uses.All(u => u.Free) ? Green : cost > 0 ? Ui.Ember : Ui.Amber, true).At(8);
            DockPanel.SetDock(pics, Dock.Left); DockPanel.SetDock(money, Dock.Right);
            g.Children.Add(pics); g.Children.Add(money); g.Children.Add(words.At(8));
            Button b = Ui.Raw(g.At(0, 6, 0, 6), click, Ui.Raised, Ui.Hover, Ui.Picked, 12, 46, 10);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(b, say + CraftRecord.Say(uses));
            return b.At(0, 0, 0, 6);
        }

        List<CraftWay> WaysOf(CraftFit fit)
        {
            if (fit == null) return new List<CraftWay>();
            List<string> often = CraftLog.Often(crafts, 40);
            return fit.Ways.OrderBy(w => often.Contains(w.Uses[0].Id) ? 0 : 1).ToList(); // what this player uses comes first
        }

        Button BinStep(CraftRecord r, CraftStep s)
        {
            return Ui.Icon(Ui.Bin, "Delete this step", () =>
            {
                int at = r.Steps.IndexOf(s), number = r.Number(s);
                r.Steps.Remove(s); ShowNewest();
                Changed();
                Toast("Step " + number + " deleted.", "Undo", () => { r.Steps.Insert(Math.Min(at, r.Steps.Count), s); stepAt = s; Changed(); });
            });
        }

        void EditStep(CraftStep s) { editing = s; stepAt = s; startAt = false; tray = s.Uses.Select(u => u.Copy()).ToList(); adding = true; Render(); }

        // F7 saw a change: only what can do that is offered.
        FrameworkElement Guess(CraftRecord r, CraftStep s, CraftFit fit)
        {
            List<CraftWay> ways = WaysOf(fit);
            var p = Ui.Col(Ui.Split(Ui.Text("What did you use for step " + r.Number(s) + "?", 18, null, true), BinStep(r, s)),
                Ui.Hint(ways.Count == 0 ? "This is more than one step, or a change the app does not know. Pick what you used." : "Only what can make this change. You can also leave it open and choose later.").At(0, 0, 0, 10));
            foreach (CraftWay x in allWays ? ways : ways.Take(8))
            {
                CraftWay w = x;
                List<CraftUse> uses = Priced(w.Uses);
                p.Children.Add(WayRow(uses, w.Why, "Used: ", () => { s.Uses = uses; s.Auto = false; stepAt = s; Changed(); }));
            }
            if (!allWays && ways.Count > 8) p.Children.Add(Ui.Ghost("Show " + (ways.Count - 8) + " more", () => { allWays = true; Render(); }));
            p.Children.Add(Ui.Second("Something else", () => EditStep(s)).At(0, 4));
            return p;
        }

        FrameworkElement Used(CraftRecord r, CraftStep s, CraftFit fit)
        {
            var cost = Ui.Text("", 18, Ui.Ember, true);
            Action see = () => cost.Text = s.Uses.All(u => u.Free) ? "free" : Money(s.Cost());
            see();
            var p = Ui.Col(Ui.Split(Ui.Row(Ui.Text("Step " + r.Number(s), 18, null, true), cost.At(12)), Ui.Row(Ui.Icon(Pen, "Edit materials and prices", () => EditStep(s)), BinStep(r, s))));
            if (s.Auto) p.Children.Add(Ui.Hint("Filled in by the app, because only this fits.").At(0, 0, 0, 6));
            foreach (CraftUse x in s.Uses.ToList())
            {
                CraftUse u = x;
                var name = Ui.Col(Ui.Text(UseName(u), 16), u.Free ? null : Ui.Hint(u.Each > 0 ? Money(u.Each) + " each" : "no price, edit to type it"));
                name.VerticalAlignment = VerticalAlignment.Center;
                p.Children.Add(Ui.Columns(new double[] { 42, 0 }, UseIcon(u, 32).At(-6), name).At(0, 4));
                if (!u.Free) p.Children.Add(CountField(u, () => { see(); s.Auto = false; Save(); }, () => { s.Uses.Remove(u); Changed(); }).At(32, 0, 0, 4));
            }
            List<Material> omens = fit != null ? fit.Omens(s.Uses) : materials.OmensFor(s.Uses);
            if (omens.Count > 0)
            {
                p.Children.Add(Ui.Hint("With an omen?").At(0, 8, 0, 6));
                var w = Ui.Wrap();
                foreach (Material m in omens) w.Children.Add(OmenButton(m, () => { s.Uses.Add(new CraftUse { Id = m.Id, Name = m.Name, Each = PriceOf(m.Id) }); s.Auto = false; Changed(); }));
                p.Children.Add(w);
            }
            return p;
        }

        Button OmenButton(Material m, Action click)
        {
            Button b = Ui.Raw(Icons.Art(m.Art, 34), click, Ui.Raised, Ui.Hover, Ui.Picked, 10, 44, 0);
            b.Width = 50; b.ToolTip = m.Name + ": " + m.Effect() + "\n" + (PriceOf(m.Id) > 0 ? prices.Say(PriceOf(m.Id)) : "no price");
            System.Windows.Automation.AutomationProperties.SetName(b, "With " + m.Name);
            return b.At(0, 0, 6, 6);
        }

        // 12.3456 -> 12.5: a price people would type
        static double Nice(double v) { double step = v >= 100 ? 5 : v >= 20 ? 1 : v >= 5 ? 0.5 : v >= 1 ? 0.1 : 0.05; return Math.Round(Math.Ceiling(v / step - 1e-9) * step, 2); }

        static string UseName(CraftUse u) { return u.Name.Length > 0 ? u.Name : "Other cost"; }

        FrameworkElement UseIcon(CraftUse u, double size)
        {
            Material m = materials.Get(u.Id);
            return m == null ? Icons.Get(ChaosOrbs.Divine, size) : Icons.Art(m.Art, size);
        }

        // ---------- what was used ----------

        void TakePrices(bool fresh)
        {
            if (market == null || market.Count == 0) return;
            Market.Rates r = market.FirstOrDefault(m => m.League == app.League) ?? market[0]; // a private league has no prices of its own
            if (fresh || r.League != prices.League) prices.Take(r, materials, marketTime);
        }

        double PriceOf(string id) { return prices.Of(id); }

        // The same materials at today's prices.
        List<CraftUse> Priced(IEnumerable<CraftUse> uses)
        {
            return uses.Select(u => { CraftUse c = u.Copy(); double now = PriceOf(u.Id); if (now > 0) { c.Each = now; c.Typed = false; } return c; }).ToList();
        }

        void Use(Material m)
        {
            CraftUse u = tray.FirstOrDefault(x => x.Id == m.Id);
            if (u != null) u.Count++; else tray.Add(new CraftUse { Id = m.Id, Name = m.Name, Each = PriceOf(m.Id) });
            matFind = "";
            Render();
        }

        void LogTray()
        {
            if (tray.Count == 0 || craftAt == null) return;
            if (editing != null) { editing.Uses = tray.Select(u => u.Copy()).ToList(); editing.Auto = false; editing = null; tray.Clear(); adding = false; }
            else { craftAt.Log(tray, DateTime.Now); if (!keepTray) tray.Clear(); ShowNewest(); }
            scrolled.Remove("craft-" + craftAt.Start); // the newest step is at the top
            Changed();
        }

        FrameworkElement UsePanel(CraftRecord r)
        {
            // materials on top and the picked ones below, so the pictures stay in place while you click
            var tiles = new StackPanel();
            List<string> often = CraftLog.Often(crafts, 18);
            if (matGroup.Length > 0 && !materials.Groups().Contains(matGroup) || matGroup.Length == 0 && often.Count < 4) matGroup = materials.Groups().FirstOrDefault() ?? "";
            Action fill = () =>
            {
                tiles.Children.Clear();
                bool search = matFind.Trim().Length > 0;
                List<Material> show = search ? materials.Search(matFind).Take(60).ToList() : matGroup.Length == 0 ? often.Select(materials.Get).Where(m => m != null).ToList() : materials.All.Where(m => m.Group == matGroup).ToList();
                var w = Ui.Wrap();
                foreach (Material x in show)
                {
                    Material m = x;
                    var words = Ui.Text(m.Name, 13); words.TextAlignment = TextAlignment.Center; words.MaxHeight = 36; words.TextTrimming = TextTrimming.CharacterEllipsis;
                    double each = PriceOf(m.Id);
                    var face = Ui.Col(Icons.Art(m.Art, 40).At(0, 4, 0, 4), words, Ui.Text(each > 0 ? prices.Say(each) : "no price", 13, each > 0 ? Ui.Dim : Ui.Amber).Center().At(0, 2, 0, 4));
                    Button b = Ui.Raw(face, () => Use(m), Ui.Raised, Ui.Hover, Ui.Picked, 12, 112, 4);
                    b.Width = 119; b.ToolTip = m.Name + (m.Does.Length > 0 ? "\n" + m.Does : "");
                    System.Windows.Automation.AutomationProperties.SetName(b, m.Name);
                    w.Children.Add(b.At(0, 0, 7, 7));
                }
                if (show.Count == 0) tiles.Children.Add(Ui.Text("Nothing found. For anything else, use Other cost.", 16, Ui.Dim).At(4, 10));
                tiles.Children.Add(w);
            };
            fill();
            TextBox box = Ui.Input(matFind, s => { matFind = s; fill(); });
            System.Windows.Automation.AutomationProperties.SetName(box, "Search materials");
            var hint = Ui.Text("Search all materials", 16, Ui.Dim).At(16); hint.IsHitTestVisible = false;
            Action see = () => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.TextChanged += delegate { see(); }; see();
            var search_ = new Grid();
            search_.Children.Add(box); search_.Children.Add(hint);
            var groups = new List<object>();
            if (often.Count >= 4) groups.AddRange(new object[] { "", "Used most" });
            foreach (string g in materials.Groups()) { groups.Add(g); groups.Add(g); }
            var head = Ui.Col(Ui.Split(search_, Ui.Row(Ui.Second("Other cost", () => { tray.Add(new CraftUse { Id = Materials.OtherId }); Render(); }).At(10), Ui.Second("Close", () => { if (editing != null) tray.Clear(); adding = false; editing = null; Render(); }).At(8))),
                Ui.Seg(matGroup, v => { matGroup = v; matFind = ""; scrolled.Remove("materials"); Render(); }, groups.ToArray()).At(0, 10, 0, 12));
            FrameworkElement foot = tray.Count > 0 || editing != null ? Tray(r) : TrayEmpty(r);
            var all = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
            all.Children.Add(head); all.Children.Add(foot); all.Children.Add(Keep("materials", tiles));
            return all;
        }

        string PriceNote()
        {
            if (prices.Time.Length == 0) return marketProblem.Length > 0 ? "No prices: " + marketProblem : fetching ? "Loading the prices." : "No prices yet.";
            DateTime t;
            DateTime.TryParse(prices.Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
            return "Prices: in-game currency exchange, " + prices.League + ", " + t.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + "." + (app.League.Length > 0 && prices.League != app.League ? " Your league " + app.League + " has none." : "");
        }

        FrameworkElement TrayEmpty(CraftRecord r)
        {
            return Ui.Col(Ui.Text("Click what you used", 18, null, true), Ui.Hint("Then log the step here, or press F7 on the item in the game. " + PriceNote()).At(0, 2)).At(0, 14);
        }

        FrameworkElement Tray(CraftRecord r)
        {
            var rows = new StackPanel();
            Button log = null;
            Action name = null;
            foreach (CraftUse x in tray)
            {
                CraftUse u = x;
                var total = Ui.Text("", 14, Ui.Dim); total.TextAlignment = TextAlignment.Right;
                Action see = () => { total.Text = u.Each > 0 ? prices.Say(u.Total()) : "no price"; total.Foreground = u.Each > 0 ? Ui.Dim : Ui.Amber; if (name != null) name(); };
                FrameworkElement title;
                if (u.Id == Materials.OtherId)
                {
                    TextBox t = Ui.Input(u.Name, s => u.Name = s.Trim());
                    t.Height = 38; System.Windows.Automation.AutomationProperties.SetName(t, "What was it");
                    title = t.At(0, 0, 10);
                }
                else title = Ui.Limit(Ui.Text(u.Name, 16), 230);
                see();
                double k = ChaosNow() > 0 ? ChaosNow() : 1; // the price is typed in the unit of the other prices
                TextBox each = Ui.Input(u.Each > 0 ? (u.Each * k).ToString(u.Each * k >= 1 ? "0.##" : "0.#####", CultureInfo.InvariantCulture) : "", x2 =>
                {
                    double v;
                    u.Each = double.TryParse(x2.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v / k : 0;
                    u.Typed = true; see();
                });
                each.Height = 38; each.ToolTip = "Price of one, in " + (k > 1 ? "Chaos" : "Divine") + " Orbs";
                System.Windows.Automation.AutomationProperties.SetName(each, "Price of one " + UseName(u) + " in " + (k > 1 ? "Chaos" : "Divine") + " Orbs");
                rows.Children.Add(Ui.Columns(new double[] { 44, 0, 158, 96, 34, 96 }, UseIcon(u, 34).At(-8), title, CountField(u, see, () => { tray.Remove(u); Render(); }), each.At(6), Icons.Get(k > 1 ? ChaosOrbs.Normal : ChaosOrbs.Divine, 22), total).At(0, 0, 0, 4));
            }
            List<Material> omens = editing == null || tray.Count > 0 ? materials.OmensFor(tray) : new List<Material>();
            FrameworkElement with = null;
            if (omens.Count > 0)
            {
                var w = Ui.Row();
                foreach (Material x in omens) { Material m = x; w.Children.Add(OmenButton(m, () => Use(m))); }
                with = Ui.Row(Ui.Hint("With an omen?").At(0, 0, 12), w).At(0, 6, 0, 6);
            }
            log = Ui.Primary("", LogTray);
            log.IsEnabled = tray.Count > 0;
            var label = (TextBlock)log.Content;
            name = () => label.Text = (editing != null ? "Save step, " : "Log this step, ") + prices.Say(tray.Sum(u => u.Total()));
            name();
            var buttons = Ui.Row(log, Ui.Ghost(editing != null ? "Cancel" : "Clear", () => { tray.Clear(); if (editing != null) adding = false; editing = null; Render(); }).At(6));
            var foot = editing != null ? (FrameworkElement)buttons : Ui.Split(buttons, Ui.Row(Ui.Hint("Keep for the next step").At(0, 0, 6), Ui.Switch("Keep for the next step", keepTray, v => { keepTray = v; Render(); })));
            string title2 = editing != null ? "Step " + r.Number(editing) : "This step";
            var tall = Ui.Scroll(rows); tall.MaxHeight = 172;
            return Ui.Col(Ui.Row(Ui.Text(title2, 18, null, true), editing != null ? null : Ui.Hint("Pressing F7 on the item logs it too, with how the item looks now.").At(14)).At(0, 0, 0, 8), tall, with, foot.At(0, 8)).At(0, 14);
        }

        // ---------- snapshot, F7 ----------

        // One key press reads the item under the mouse once.
        void Snapshot()
        {
            if (running || demo || snapping) return;
            POINT c;
            if (!Native.GetCursorPos(out c)) return;
            snapping = true;
            var cfg = new WaystoneConfig();
            app.Apply(cfg, new string[0], GameScreen());
            IntPtr own = handle;
            var at = new System.Drawing.Point(c.X, c.Y);
            new Thread(() =>
            {
                string text = null, problem = null;
                Inp.Humanize = false;
                try
                {
                    var game = new RealGame(cfg, () => false);
                    game.Attach(at, own, own);
                    text = game.Read(at, ReadMode.Normal) ?? game.Read(at, ReadMode.Normal);
                }
                catch (StopRun) { problem = "Hover the item in the game, then press F7"; }
                catch (Exception ex) { problem = "Could not read the item: " + ex.Message; }
                OnUi(delegate { snapping = false; Snapped(text, problem); });
            }) { IsBackground = true }.Start();
        }

        void Snapped(string text, string problem)
        {
            CraftShot shot = problem == null ? CraftShot.Read(text, jewelMods, DateTime.Now) : null;
            if (shot == null) { Flash(problem ?? "No item under the mouse", "", Ui.Amber); return; }
            if (shot.Mods.Count == 0 && (shot.Rarity == "Rare" || shot.Rarity == "Magic") && !text.Contains("Unidentified")) { Flash("No modifiers in the copied text", "Settings > Keys", Ui.Amber); return; }
            bool here = page == "jewel" && jewelView == "craft" && craftAt != null;
            if (craftAt == null || !here && craftAt.Now() != null && !craftAt.Now().SameItem(shot))
            {
                // another page is open: the item may already be in the log
                CraftRecord known = crafts.LastOrDefault(x => x.Status == CraftRecord.Crafting && x.Now() != null && x.Now().SameItem(shot) && x.Now().SameState(shot));
                if (known == null) crafts.Add(known = new CraftRecord { Start = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League });
                craftAt = known; tray.Clear();
            }
            CraftRecord r = craftAt;
            bool wasEditing = editing != null;
            CraftRecord.Snap did = r.Take(shot, wasEditing ? new List<CraftUse>() : tray, DateTime.Now);
            bool ok = did != CraftRecord.Snap.Same && did != CraftRecord.Snap.OtherItem;
            if (did == CraftRecord.Snap.Logged && !keepTray || ok && wasEditing) tray.Clear();
            string what = did == CraftRecord.Snap.First ? r.Name + " saved" : did == CraftRecord.Snap.Same ? "The item has not changed" : did == CraftRecord.Snap.OtherItem ? "Another item: " + shot.Base + ". Open or add it first" : "", side = "Not logged";
            Brush dot = ok ? Ui.Ember : Ui.Amber;
            if (ok)
            {
                ShowNewest();
                side = Money(r.Spent());
                CraftStep s = r.Steps.LastOrDefault();
                if (did != CraftRecord.Snap.First)
                {
                    var fit = new CraftFit(r.Before(s), shot, materials, jewelMods, library);
                    if (did == CraftRecord.Snap.Open && fit.Ways.Count == 1 && !fit.Ways[0].Several) { s.Uses = Priced(fit.Ways[0].Uses); s.Auto = true; side = Money(r.Spent()); }
                    what = "Step " + r.Number(s) + ": " + fit.Short() + (s.Uses.Count > 0 ? ", " + s.Say() : "");
                    if (s.Uses.Count == 0) { side = fit.Ways.Count > 0 ? fit.Ways.Count + " materials fit" : "What was it?"; dot = Ui.Amber; }
                }
                foreach (string k in new[] { "craft-", "sheet-", "step-" }) scrolled.Remove(k + r.Start);
            }
            if (page != "jewel" || jewelView != "craft") { jewelView = "craft"; Go("jewel"); }
            Changed();
            Flash(what, side, dot);
        }
    }
}
