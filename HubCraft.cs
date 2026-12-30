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

        void OpenCraft(CraftRecord r) { craftAt = r; tray.Clear(); editing = null; matFind = ""; jewelView = "craft"; Go("jewel"); }

        void NewCraft() { var r = new CraftRecord { Start = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League }; crafts.Add(r); OpenCraft(r); }

        // Goes on with an item from the rolling log. The same item is never added twice.
        void CraftFrom(JewelRecord r)
        {
            CraftRecord c = crafts.FirstOrDefault(x => x.Of(r));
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
            return craftAt == null ? CraftList() : Ui.Columns(new double[] { 400, 20, 0 }, Keep("craft-" + craftAt.Start, CraftSide(craftAt)), null, Ui.Box(UsePanel(craftAt), 20)).At(24, 4, 24, 24);
        }

        string CraftArt(string name, string kind) { GearBase b = jewelMods.Base(name) ?? (jewelMods.Kind(kind) != null ? BaseNow(kind) : null); return b == null ? "" : b.Art; }
        static string CraftName(CraftRecord r) { return r.Name.Length > 0 ? r.Name : "New item"; }
        static string StatusName(string s) { return s == CraftRecord.ForSale ? "For sale" : s == CraftRecord.Sold ? "Sold" : s == CraftRecord.Kept ? "Kept" : s == CraftRecord.Failed ? "Failed" : "Crafting"; }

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
                var money = r.Done() ? Ui.Text(Signed(r.Profit()) + " div", 16, Gain(r.Profit()), true) : Ui.Text(prices.Say(r.Spent()), 16, Ui.Dim, true);
                list.Children.Add(Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Art(CraftArt(r.Name, r.Kind), 34).At(-8), words), money).At(0, 8, 0, 8), false, () => OpenCraft(r)).At(0, 0, 0, 2));
            }
            if (crafts.Count > 200) list.Children.Add(Ui.Hint("Only the newest 200 are listed. The totals count all.").At(14, 8));

            var p = new StackPanel();
            if (crafts.Count == 0)
            {
                p.Children.Add(Ui.Text("What does your craft really cost?", 24, null, true));
                p.Children.Add(Ui.Text("Start with a new item, or go on with one you rolled. After every step click what you used: the app adds up the prices and shows what the item has to sell for.", 16, Ui.Dim).At(0, 8, 0, 24));
            }
            else
            {
                CraftTotals t = CraftTotals.Of(crafts);
                p.Children.Add(Ui.Text(t.Items + (t.Items == 1 ? " item" : " items"), 24, null, true).At(0, 0, 0, 18));
                p.Children.Add(Tiles(
                    Tile(t.Profit < -0.005 ? "Loss" : "Profit", Signed(t.Profit), "divine", Gain(t.Profit)),
                    Tile("Sold", t.Sold.ToString(), "for " + Div(t.Earned) + " divine"),
                    Tile("Failed", t.Failed.ToString(), "their cost counts"),
                    Tile("For sale", t.ForSale.ToString(), "asking " + Div(t.Asking) + " divine"),
                    Tile("Being crafted", t.Open.ToString(), "not in the profit"),
                    Tile("Not earned back", Div(t.SpentOpen), "divine")));
                if (t.NoWorth > 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(4, 0, 12), Ui.Text(t.NoWorth + (t.NoWorth == 1 ? " sold item has" : " sold items have") + " no price yet, so " + (t.NoWorth == 1 ? "it is" : "they are") + " left out of the profit.", 14)).At(0, 6, 0, 6));
            }
            List<JewelRecord> from = rolled.Where(r => !crafts.Any(c => c.Of(r))).Reverse().Take(8).ToList();
            if (from.Count > 0)
            {
                p.Children.Add(Ui.Text("Go on with a rolled item", 18, null, true).At(0, 18, 0, 8));
                foreach (JewelRecord x in from)
                {
                    JewelRecord r = x;
                    var words = Ui.Col(Ui.Text(r.Base, 16, null, true), Ui.Limit(Ui.Hint(Ended(r) + ", " + r.Time().ToString("d MMM HH:mm", CultureInfo.InvariantCulture)), 420));
                    words.VerticalAlignment = VerticalAlignment.Center;
                    p.Children.Add(Ui.ListRow(Ui.Split(Ui.Columns(new double[] { 46, 0 }, Icons.Art(ArtOf(r), 34).At(-8), words), Ui.Text(prices.Say(r.Cost + r.SpentDivine), 16, Ui.Dim, true)).At(0, 8, 0, 8), false, () => CraftFrom(r)).At(-12, 0, 0, 2));
                }
            }
            p.Children.Add(Ui.Hint("The log is only on this PC, in craft-log.json next to AutoCraft.exe.").At(2, 18));
            return TwoParts(Keep("crafts", list), Ui.Box(Keep("crafts-total", p.At(0, 0, 8)), 28));
        }

        // ---------- one item: money and steps ----------

        FrameworkElement CraftSide(CraftRecord r)
        {
            var name = Ui.Col(Ui.Limit(Ui.Text(CraftName(r), 20, null, true), 240), Ui.Hint(r.First != null && r.First.Level > 0 ? "Item level " + r.First.Level : "Started " + r.Time().ToString("d MMM HH:mm", CultureInfo.InvariantCulture)));
            name.VerticalAlignment = VerticalAlignment.Center;
            var top = Ui.Split(Ui.Row(Ui.Icon(Ui.Back, "All items", () => { craftAt = null; tray.Clear(); editing = null; Go("jewel"); }), Icons.Art(CraftArt(r.Name, r.Kind), 48).At(0, 0, 10), name), Ui.Icon(Ui.Bin, "Delete this item", () =>
            {
                int at = crafts.IndexOf(r);
                crafts.Remove(r); craftAt = null; tray.Clear(); editing = null;
                Changed();
                Toast("Item deleted: " + CraftName(r), "Undo", () => { crafts.Insert(Math.Min(at, crafts.Count), r); OpenCraft(r); });
            }));
            var p = Ui.Col(top.At(0, 0, 6, 10));

            // money, updated while a price is typed
            var spent = Ui.Text("", 30, null, true);
            var gain = Ui.Text("", 14);
            var ask = new ContentControl { Focusable = false };
            Action see = () =>
            {
                double s = r.Spent();
                spent.Text = prices.Say(s);
                bool priced = r.Worth > 0 || r.Status == CraftRecord.Failed;
                gain.Text = !priced ? "Sell it for more than this to make a profit." : (r.Profit() < -0.005 ? "Loss " : "Profit ") + Signed(r.Profit()) + " divine" + (s > 0.005 && r.Status != CraftRecord.Failed ? ", " + (100 * r.Profit() / s).ToString("+0;-0;0", CultureInfo.InvariantCulture) + "%" : "") + ".";
                gain.Foreground = !priced ? Ui.Dim : Gain(r.Profit());
            };
            Action asks = () => // one click instead of typing a price
            {
                var row = Ui.Row();
                foreach (int x in new[] { 25, 50, 100 })
                {
                    double v = Nice(r.Spent() * (100 + x) / 100);
                    Button b = Ui.Raw(Ui.Text("+" + x + "%  " + Div(v), 14, Ui.Dim), () => { r.Worth = v; Changed(); }, Ui.Hover, Ui.Picked, Ui.Picked, 8, 32, 10);
                    System.Windows.Automation.AutomationProperties.SetName(b, "Sell for " + Div(v) + " divine, " + x + "% more than it cost");
                    row.Children.Add(b.At(0, 0, 6));
                }
                ask.Content = r.Spent() >= 0.05 && r.Status == CraftRecord.Crafting ? row.At(0, 10) : null;
            };
            see(); asks();
            var sells = Ui.Row(Ui.Text(r.Status == CraftRecord.Sold ? "Sold for" : "Sells for", 16, Ui.Dim), DivineField("Sells for", r.Worth, v => { r.Worth = v; see(); }, Ui.Picked).At(10));
            sells.VerticalAlignment = VerticalAlignment.Center;
            int no = r.NoPrice();
            p.Children.Add(Ui.Box(Ui.Col(Ui.Split(Ui.Col(Ui.Hint("Spent so far"), spent), sells), gain.At(0, 6), ask,
                no == 0 ? null : Ui.Row(Ui.Dot(Ui.Amber).At(2, 0, 10), Ui.Text(no + (no == 1 ? " material has" : " materials have") + " no price. Edit the step to type it.", 14)).At(0, 10)), 18, null, 16).At(0, 0, 6, 10));
            var states = new[] { CraftRecord.Crafting, CraftRecord.ForSale, CraftRecord.Sold, CraftRecord.Kept, CraftRecord.Failed };
            p.Children.Add(Ui.Seg(r.Status, s => { r.Status = s; Changed(); }, states.SelectMany(s => new object[] { s, StatusName(s) }).ToArray()).At(0, 0, 6, 14));

            for (int i = r.Steps.Count - 1; i >= 0; i--) p.Children.Add(StepCard(r, r.Steps[i], i + 1).At(0, 0, 6, 8));

            // where it began
            var first = Ui.Col(Ui.Split(Ui.Text("Start", 16, null, true), Ui.Row(Ui.Hint("Item cost"), DivineField("Item cost", r.Cost, v => { r.Cost = v; JewelRecord from = rolled.FirstOrDefault(r.Of); if (from != null) from.Cost = v; see(); asks(); }).At(8))));
            if (r.RollCount > 0) first.Children.Add(Ui.Split(Ui.Row(Icons.Get(r.RollOrb, 26).At(0, 0, 8), Ui.Text(r.RollCount + " x " + r.RollOrb + ", rolled", 14)), Ui.Text(r.RollCost > 0 ? prices.Say(r.RollCost) : "no price", 14, r.RollCost > 0 ? Ui.Dim : Ui.Amber)).At(0, 8));
            if (r.First != null) { foreach (string m in r.First.Mods.OrderBy(m => m)) first.Children.Add(ModLine("", m, Ui.Dim)); }
            else first.Children.Add(Ui.Hint("To save the item, hover it in the game and press F7.").At(0, 6));
            p.Children.Add(Ui.Box(first, 14, Ui.Panel, 14).At(0, 0, 6, 8));

            TextBox note = Ui.Input(r.Note, s => r.Note = s, 16, false, Ui.Panel);
            note.LostFocus += delegate { Save(); };
            System.Windows.Automation.AutomationProperties.SetName(note, "Note");
            p.Children.Add(Ui.Col(Ui.Hint("Note").At(4, 4, 0, 4), note).At(0, 0, 6, 8));
            return p;
        }

        // 12.3456 -> 12.5: a price people would type
        static double Nice(double v) { double step = v >= 100 ? 5 : v >= 20 ? 1 : v >= 5 ? 0.5 : v >= 1 ? 0.1 : 0.05; return Math.Round(Math.Ceiling(v / step - 1e-9) * step, 2); }

        static FrameworkElement ModLine(string sign, string mod, Brush color, string after = null)
        {
            string text = mod.Length > 2 ? mod.Substring(2) : mod;
            var t = Ui.Text(text + (after == null ? "" : "  >  " + (after.Length > 2 ? after.Substring(2) : after)), 14, color);
            if (sign == "-") t.TextDecorations = TextDecorations.Strikethrough;
            var g = Ui.Columns(new double[] { 22, 50, 0 }, Ui.Text(sign, 14, color, true), Ui.Hint(mod.StartsWith("P") ? "Prefix" : "Suffix"), t).At(0, 3);
            return g;
        }

        FrameworkElement StepCard(CraftRecord r, CraftStep s, int number)
        {
            bool on = editing == s;
            var icons = Ui.Row(
                s.Uses.Count == 0 ? null : Ui.Icon(Again, "Used the same again", () => { r.Log(Priced(s.Uses), DateTime.Now); Changed(); }),
                Ui.Icon(Pen, "Edit this step", () => { editing = s; tray = s.Uses.Select(u => u.Copy()).ToList(); Render(); }),
                Ui.Icon(Ui.Cross, "Delete this step", () =>
                {
                    int at = r.Steps.IndexOf(s);
                    r.Steps.Remove(s); if (editing == s) { editing = null; tray.Clear(); }
                    Changed();
                    Toast("Step " + number + " deleted.", "Undo", () => { r.Steps.Insert(Math.Min(at, r.Steps.Count), s); Changed(); });
                }));
            var p = Ui.Col(Ui.Split(Ui.Row(Ui.Text("Step " + number, 16, null, true), Ui.Text(s.Uses.Count == 0 ? "" : prices.Say(s.Cost()), 16, Ui.Ember, true).At(12)), icons));
            foreach (CraftUse u in s.Uses)
                p.Children.Add(Ui.Split(Ui.Columns(new double[] { 34, 0 }, UseIcon(u, 26).At(-8), Ui.Text((u.Count > 1 ? u.Count + " x " : "") + UseName(u), 14)), Ui.Text(u.Each > 0 ? prices.Say(u.Total()) : "no price", 14, u.Each > 0 ? Ui.Dim : Ui.Amber).At(8, 0, 8)).At(0, 2));
            if (s.Uses.Count == 0) p.Children.Add(Ui.Row(Ui.Dot(Ui.Amber).At(2, 0, 10), Ui.Text("What did you use? Pick it on the right.", 14)).At(0, 2, 0, 4));
            if (s.After != null)
            {
                CraftDiff d = CraftDiff.Of(r.Before(s), s.After);
                foreach (string m in d.Gone) p.Children.Add(ModLine("-", m, Ui.Dim));
                foreach (string m in d.Came) p.Children.Add(ModLine("+", m, Ui.Ink));
                foreach (string[] m in d.Changed) p.Children.Add(ModLine("", m[0], Ui.Ink, m[1]));
                foreach (string m in d.Other) p.Children.Add(Ui.Text(m, 14, Ui.Amber).At(22, 3));
                if (d.Empty) p.Children.Add(Ui.Hint("Same modifiers as before.").At(22, 3));
            }
            var box = Ui.Box(p, 0, Ui.Raised, 14);
            box.Padding = new Thickness(14, 4, 4, 12);
            if (on) { box.BorderBrush = Ui.Ember; box.BorderThickness = new Thickness(2); }
            return box;
        }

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
            if (editing != null) { editing.Uses = tray.Select(u => u.Copy()).ToList(); editing = null; tray.Clear(); }
            else { craftAt.Log(tray, DateTime.Now); if (!keepTray) tray.Clear(); }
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
            var head = Ui.Col(Ui.Split(search_, Ui.Second("Other cost", () => { tray.Add(new CraftUse { Id = Materials.OtherId }); Render(); }).At(10)),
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

        // Nothing picked yet: what was used lately is one click away.
        FrameworkElement TrayEmpty(CraftRecord r)
        {
            var p = Ui.Col(Ui.Text(r.Steps.Count > 0 && r.Steps.Last().Uses.Count == 0 ? "What did you use for step " + r.Steps.Count + "?" : "What did you use?", 18, null, true),
                Ui.Hint("Click it above. To save how the item looks now, hover it in the game and press F7. That part is optional.").At(0, 2, 0, 8));
            List<List<CraftUse>> recent = CraftLog.Recent(crafts, 4);
            if (recent.Count > 0)
            {
                var w = Ui.Wrap();
                foreach (List<CraftUse> x in recent)
                {
                    List<CraftUse> uses = Priced(x);
                    var row = Ui.Row(uses.Select(u => (UIElement)UseIcon(u, 28)).ToArray());
                    row.Children.Add(Ui.Limit(Ui.Text(CraftRecord.Say(uses), 14), 200).At(8, 0, 10));
                    row.Children.Add(Ui.Text(prices.Say(uses.Sum(u => u.Total())), 14, Ui.Dim));
                    Button b = Ui.Raw(row, () => { r.Log(uses, DateTime.Now); scrolled.Remove("craft-" + r.Start); Changed(); }, Ui.Raised, Ui.Hover, Ui.Picked, 12, 44, 12);
                    b.ToolTip = "Log this step: " + CraftRecord.Say(uses);
                    System.Windows.Automation.AutomationProperties.SetName(b, "Log again: " + CraftRecord.Say(uses));
                    w.Children.Add(b.At(0, 0, 8, 8));
                }
                p.Children.Add(Ui.Hint("Log again with one click").At(0, 2, 0, 6));
                p.Children.Add(w);
            }
            p.Children.Add(Ui.Hint(PriceNote()));
            return p.At(0, 14);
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
                var count = Ui.Text(u.Count.ToString(), 16, null, true).Center();
                Action<int> more = by => { u.Count += by; if (u.Count < 1) { tray.Remove(u); Render(); return; } count.Text = u.Count.ToString(); see(); };
                see();
                TextBox each = Ui.Input(u.Each > 0 ? u.Each.ToString(u.Each >= 1 ? "0.##" : "0.#####", CultureInfo.InvariantCulture) : "", s =>
                {
                    double v;
                    u.Each = double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) ? v : 0;
                    u.Typed = true; see();
                });
                each.Height = 38; each.ToolTip = "Price of one, in Divine Orbs";
                System.Windows.Automation.AutomationProperties.SetName(each, "Price of one " + UseName(u) + " in Divine Orbs");
                rows.Children.Add(Ui.Columns(new double[] { 44, 0, 44, 34, 44, 96, 34, 82 }, UseIcon(u, 34).At(-8), title, Ui.Icon("M5.5,12 H18.5", "One less", () => more(-1)), count, Ui.Icon(Ui.Plus, "One more", () => more(1)), each.At(6), Icons.Get(ChaosOrbs.Divine, 22), total).At(0, 0, 0, 4));
            }
            List<Material> omens = editing == null || tray.Count > 0 ? materials.OmensFor(tray) : new List<Material>();
            FrameworkElement with = null;
            if (omens.Count > 0)
            {
                var w = Ui.Row();
                foreach (Material x in omens)
                {
                    Material m = x;
                    Button b = Ui.Raw(Icons.Art(m.Art, 34), () => Use(m), Ui.Raised, Ui.Hover, Ui.Picked, 10, 44, 0);
                    b.Width = 50; b.ToolTip = m.Name + ": " + m.Effect() + "\n" + (PriceOf(m.Id) > 0 ? prices.Say(PriceOf(m.Id)) : "no price");
                    System.Windows.Automation.AutomationProperties.SetName(b, "With " + m.Name);
                    w.Children.Add(b.At(0, 0, 6));
                }
                with = Ui.Row(Ui.Hint("With an omen?").At(0, 0, 12), w).At(0, 6, 0, 6);
            }
            log = Ui.Primary("", LogTray);
            log.IsEnabled = tray.Count > 0;
            var label = (TextBlock)log.Content;
            name = () => label.Text = (editing != null ? "Save step, " : "Log this step, ") + prices.Say(tray.Sum(u => u.Total()));
            name();
            var buttons = Ui.Row(log, Ui.Ghost(editing != null ? "Cancel" : "Clear", () => { tray.Clear(); editing = null; Render(); }).At(6));
            var foot = editing != null ? (FrameworkElement)buttons : Ui.Split(buttons, Ui.Row(Ui.Hint("Keep for the next step").At(0, 0, 6), Ui.Switch("Keep for the next step", keepTray, v => { keepTray = v; Render(); })));
            string title2 = editing != null ? "Step " + (r.Steps.IndexOf(editing) + 1) : "This step";
            var tall = Ui.Scroll(rows); tall.MaxHeight = 172;
            return Ui.Col(Ui.Row(Ui.Text(title2, 18, null, true), editing != null ? null : Ui.Hint("Pressing F7 on the item logs it too, with how the item looks now.").At(14)).At(0, 0, 0, 8), tall, with, foot.At(0, 8)).At(0, 14);
        }

        // ---------- snapshot, F7 ----------

        // One key press reads the item under the mouse once.
        void Snapshot()
        {
            if (running || demo || snapping) return;
            if (page != "jewel" || jewelView != "craft") { Flash("Open the crafting log first", "", Ui.Amber); return; }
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
            if (craftAt == null) { var fresh = new CraftRecord { Start = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"), League = app.League }; crafts.Add(fresh); craftAt = fresh; }
            CraftRecord r = craftAt;
            CraftRecord.Snap did = r.Take(shot, editing != null ? new List<CraftUse>() : tray, DateTime.Now);
            if (did == CraftRecord.Snap.Logged && !keepTray) tray.Clear();
            string what = did == CraftRecord.Snap.First ? r.Name + " saved" : did == CraftRecord.Snap.Same ? "The item has not changed" : did == CraftRecord.Snap.OtherItem ? "Another item: " + shot.Base + ". Open or add it first" : did == CraftRecord.Snap.Open ? "Step " + r.Steps.Count + " saved. What did you use?" : "Step " + r.Steps.Count + ": " + r.Steps.Last().Say();
            bool ok = did != CraftRecord.Snap.Same && did != CraftRecord.Snap.OtherItem;
            scrolled.Remove("craft-" + r.Start);
            Changed();
            Flash(what, ok ? prices.Say(r.Spent()) : "Not logged", did == CraftRecord.Snap.Open || !ok ? Ui.Amber : Ui.Ember);
        }
    }
}
